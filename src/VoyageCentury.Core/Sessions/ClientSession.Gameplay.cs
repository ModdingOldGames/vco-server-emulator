using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>Monster loot, gathering at resource nodes and the port market prices (data: <see cref="GameplayData"/>).</summary>
public sealed partial class ClientSession
{
    private long _nextGatherAt;

    private GameplayData Gameplay => GameplayData.For(Context.Settings);

    // ------------------------------------------------------------------ loot

    /// <summary>Rolls the monster's loot table (each drop by its chance, scaled by DropChance).</summary>
    public List<(string Item, int Amount)> RollLoot(MonsterDefinition monster)
    {
        var rolled = new List<(string, int)>();
        foreach (LootDrop drop in Gameplay.LootFor(monster))
        {
            if (drop.Item.Length == 0 || !CombatRules.Chance(DropChance(Math.Clamp(drop.ChancePercent, 0, 100)))) continue;
            if (SureTrophy(monster, drop.Item)) continue;
            if (_specimen == (monster.Id, drop.Item)) { _specimen = null; continue; } // this kill's proof is already in the bag (DiscoverCreature)
            int amount = drop.AmountMax > drop.Amount ? Random.Shared.Next(Math.Max(1, drop.Amount), drop.AmountMax + 1) : Math.Max(1, drop.Amount);
            rolled.Add((drop.Item, amount));
        }
        rolled.AddRange(RollFloorBossLoot(monster));
        // a dungeon boss's profession outfit, cut for the captain the kill belongs to (outfit-drops.json)
        if (Gameplay.OutfitsOf(monster) is { } outfits && (IsBot ? outfits.For(IsFemale, Character.WorkRoute) : outfits.For(IsFemale)) is { Count: > 0 } pieces
            && CombatRules.Chance(DropChance(Math.Clamp(outfits.ChancePercent, 0, 100)))) rolled.Add((pieces[Random.Shared.Next(pieces.Count)], 1));
        // an old pack for a pack animal (pack-animals.json)
        if (PackBook.DropOf(monster) is { Items.Count: > 0 } packs && CombatRules.Chance(DropChance(Math.Clamp(packs.ChancePercent, 0, 100))))
            rolled.Add((packs.Items[Random.Shared.Next(packs.Items.Count)], 1));
        // a treasure map piece now and then (ClientSession.Treasure)
        rolled.AddRange(TreasurePieceLoot(monster));
        return rolled;
    }

    /// <summary>The instance loot of a floor boss killed in this player's copy (InstanceDefinition.FloorBossLoot). For a team every floor
    /// boss may have it; a lone captain gets one roll, at the first floor boss of his visit, and the next one after a copy's lifetime,
    /// whatever became of the copy (owner decision 2026-12-30).</summary>
    private IEnumerable<(string Item, int Amount)> RollFloorBossLoot(MonsterDefinition monster)
    {
        if (Copy <= 0 || monster.Id == 0) yield break;
        InstanceDirectory instances = InstanceDirectory.Of(Context);
        if (instances.Copy(Copy) is not { Managed: false } copy || copy.Definition.FloorBossLoot.Count == 0
            || !copy.Definition.Has(monster.Scene) || instances.BossOf(monster.Scene)?.Id != monster.Id) yield break;
        List<ClientSession> together = instances.Companions(this, copy);
        DateTime now = GameClock.UtcNow;
        if (together.Count < 2)
        {
            if (IsBot) yield break;
            if (Character.FloorBossLootAt.TryGetValue(copy.Definition.Key, out DateTime last)
                && now >= last && now - last < TimeSpan.FromMinutes(copy.Definition.LifetimeMinutes))
            {
                SystemMessage($"The {monster.Name} leaves no Rare Gold: a lone captain gets one chance in {copy.Definition.LifetimeMinutes} minutes.");
                yield break;
            }
        }
        foreach (ClientSession captain in together.Where(m => !m.IsBot).Append(this).Where(m => !m.IsBot).Distinct())
        {
            captain.Character.FloorBossLootAt[copy.Definition.Key] = now;
            captain.Save();
        }
        foreach (LootDrop drop in copy.Definition.FloorBossLoot)
        {
            if (drop.Item.Length == 0 || !CombatRules.Chance(DropChance(Math.Clamp(drop.ChancePercent, 0, 100)))) continue;
            yield return (drop.Item, drop.AmountMax > drop.Amount ? Random.Shared.Next(Math.Max(1, drop.Amount), drop.AmountMax + 1) : Math.Max(1, drop.Amount));
        }
    }

    /// <summary>Rolls the loot table; drops go straight into the bag (chests, playerbots; land kills of players go to the
    /// spoils window, see LootCorpse; 2007 land drops were owner-protected).</summary>
    public List<(string Item, int Amount)> DropLoot(MonsterDefinition monster, List<(string Item, int Amount)>? rolled = null)
    {
        var dropped = new List<(string, int)>();
        bool full = false;
        foreach ((string item, int amount) in rolled ?? RollLoot(monster))
        {
            if (!ReceiveFound(item, amount, "(loot)"))
            {
                // one article without room takes nothing else with it: the next one may have a stack or a page of its own
                full |= HoldRefusal(item, amount) == null;
                continue;
            }
            dropped.Add((item, amount));
            AnnounceGain(item, amount);
        }
        if (full) SystemMessage(dropped.Count > 0 ? "Your bag is full: some of the spoils are lost." : "Your bag is full: the spoils are lost.", SystemMessageKind.Prompt);
        if (dropped.Count > 0) Log.Info(Tag, $"{Name} loots {string.Join(", ", dropped.Select(d => $"{d.Item1} x{d.Item2}"))} from {monster.Name}");
        return dropped;
    }

    /// <summary>
    /// The item-gain notice: systeminfo.ini kind 5 "[Gain]" (pale yellow 253,253,102, sound SE3004, one of the [info] kinds
    /// the 0.70 client also shows in its notice box at the bottom centre). One notice per article taken into the bag or
    /// hold: kill spoils (window or auto loot), bag-direct drops, gathering, quest drops and rewards, sea salvage. The
    /// wording "You receive 2 [Crab Pincers]." is the later IGG / BBO 1.9 line (no 0.70 server capture exists); the
    /// client prefixes "[Gain]" and finds the item picture by the bracketed name.
    /// </summary>
    private void AnnounceGain(string item, int amount)
    {
        SystemMessage($"You receive {Math.Max(1, amount)} [{ItemLabel(item)}].", SystemMessageKind.Gain);
        TellLastPiece(item, Math.Max(1, amount));
    }

    // ------------------------------------------------------------------ gathering

    /// <summary>The gathering node in reach in this scene (sea nodes cover the whole offshore scene), if any.</summary>
    public ResourceNode? NodeInReach()
    {
        if (Mover == null) return null;
        (float x, float z) = Mover.Now();
        return Gameplay.Nodes.Where(node => node.Scene == Scene)
            .Select(node => (node, distance: MathF.Sqrt((node.X - x) * (node.X - x) + (node.Z - z) * (node.Z - z))))
            .Where(pair => pair.distance <= pair.node.Reach)
            .OrderBy(pair => pair.distance).Select(pair => pair.node).FirstOrDefault();
    }

    /// <summary>
    /// The "Search" action (and the "Gather" alias): in a district with the skill and its tool, roll for a local
    /// material before testing the worker's skill. False when no node is in reach (the caller falls back to plain searching).
    /// </summary>
    public bool TryGather(bool onlyIfAble = false)
    {
        // a plant a beginner's task asks for, at the player's feet (ClientSession.QuestPlants)
        if (TaskPlantInReach() is { } wanted) return OnGatherSpotClicked(wanted.Id);
        ResourceNode? node = NodeInReach();
        if (node == null) return false;
        // the magnifier of a player without the trade or its tool searches; it is no order to mine
        if (onlyIfAble && CannotGather(node) != null) return false;
        // an agricultural district: harvest a ripe plant, sow a seed, else pick wild plants for seeds (ClientSession.Farming)
        if (node.Skill == PlantingSkill && TryFarmStep(node)) return true;
        TryGatherAt(node);
        return true;
    }

    /// <summary>One gathering attempt at this node (skill, tool, cooldown, SP, yield); at an agricultural district the wild
    /// plants give seeds (Crops070.WildIn), the clicked plant's own kind first.</summary>
    public void TryGatherAt(ResourceNode node, GatherSpot? spot = null)
    {
        GatheringRules rules = Gameplay.Gathering;
        int level = SkillLevel(node.Skill);
        CropKind? taskPlant = spot != null ? TaskPlant(spot) : null;
        string? why = CannotGather(node);
        if (why != null && taskPlant == null)
        {
            // said once, not at every stroke or click (Soldier96 2026-12-18 TOOL-01)
            PromptOnce(why, SystemMessageKind.System);
            StopAutoGather();
            return;
        }
        ItemStack? tool = node.Tools.Count > 0 ? WornTool(node) : null;
        // a plant above the worker's reach is refused before it costs a stroke: a fitting one can be clicked at once
        if (taskPlant == null && spot != null && node.Skill == PlantingSkill && KindOf(spot) is { } clicked && !CanPick(clicked, tool))
        {
            PromptOnce(CannotPickMessage(node, clicked, tool));
            StopAutoGather();
            return;
        }
        long now = GameClock.TickCount64;
        // A recast before the deadline can redeploy the net, never spend SP or roll early.
        if (now < _nextGatherAt)
        {
            if (AtSea && node.Skill == "SKILL_HALIEUTICS" && Sp >= rules.SpCost) ShowFishingNet();
            return;
        }
        // the catch goes into the hold (ClientSession.FishHold): a full one stops the casting before SP or the net are spent
        bool fishing = AtSea && node.Skill == "SKILL_HALIEUTICS";
        if (fishing && HoldFullForCatch(CatchableYields(node, level, tool)) is { } holdFull)
        {
            SystemMessage(holdFull, SystemMessageKind.Prompt);
            StopAutoGather();
            return;
        }
        BreakOffCraft();
        _nextGatherAt = now + rules.Interval(node.Skill);
        if (Sp < rules.SpCost)
        {
            SystemMessage("You are too tired to work. Rest a little.");
            return;
        }
        SetSp(Sp - rules.SpCost);
        // the worker faces the clicked tree, rock or plant, not the way he last walked
        if (spot != null) Mover?.Face(spot.X, spot.Z);
        // picked by hand: the plain pick-up, no hoe to swing
        int action = Context.Data.Actions.IndexOf(GatherActionCode(why == null ? node.Skill : "")) is >= 0 and int work ? work : 0;
        PlayAction(action, "(work)");
        PlanStrokes(node.Skill, action, now);
        if (tool != null) WearGatheringTool(tool, rules);
        if (AtSea && node.Skill == "SKILL_HALIEUTICS") ShowFishingNet();

        List<NodeYield> yields = node.Skill == PlantingSkill ? WildSeedYields(node, spot) : node.Yields;
        if (yields.Count == 0) return;
        int cap = tool != null && ToolLevelCap(tool.Name) is > 0 and int max ? max : int.MaxValue;
        int study = GatherStudyLevel(node.Skill);
        NodeYield yield;
        if (node.Skill == PlantingSkill)
        {
            // a clicked plant asks for the skill and a fitting hoe only; work without one goes by the Planting level
            var seeds = yields.Where(y => spot != null ? y.Level <= cap : rules.CanCollect(y.Level, level, study, cap)).ToList();
            // a task's plant the worker could not pick on his own account
            if (taskPlant != null && (why != null || !seeds.Any(y => y.Item == taskPlant.Seed))) { PickTaskPlant(spot!, taskPlant); return; }
            if (seeds.Count == 0) { SystemMessage("Nothing you find by searching here is within your Planting level. Click a wild plant to pick it."); return; }
            var best = seeds.MaxBy(y => y.Level)!;
            yield = CombatRules.Chance(25) ? seeds.Where(y => y.Level < best.Level).MaxBy(y => y.Level) ?? best : best;
        }
        else
        {
            yield = GatheringRules.Sample(yields, Random.Shared.NextDouble());
            if (!rules.CanCollect(yield.Level, level, study, cap))
            {
                SystemMessage(AdvancedResourceMessage, SystemMessageKind.Prompt);
                return;
            }
        }
        if (!CombatRules.Chance(rules.Chance(level, yield.Level, node.Skill)))
        {
            SystemMessage(node.Skill == PlantingSkill ? "You found nothing this time." : "Collection Failed", SystemMessageKind.Prompt);
            if (rules.FailureExperience(Rule.Skills.WorkExperienceAt(yield.Level)) is > 0 and int consolation) GainSkillExperience(node.Skill, consolation);
            return;
        }
        if (fishing && CatchGoesAboard(yield.Item))
        {
            if (!ReceiveCatch(yield.Item)) return;
        }
        else if (!ReceiveFound(yield.Item, 1, "(gathered)"))
        {
            if (HoldRefusal(yield.Item, 1) == null) SystemMessage("Your bag is full.");
            return;
        }
        AnnounceGain(yield.Item, 1);
        // a wild plant gives "seeds and crops" and is gone once picked (17173 guide 14; WildPlants)
        if (spot != null && WildPlants.IsWildPlant(spot))
        {
            if ((taskPlant ?? Crops070.BySeed(yield.Item)) is { } plant && ReceiveFound(plant.Crop, WildPlants.CropsPerPick, "(gathered)"))
                AnnounceGain(plant.Crop, WildPlants.CropsPerPick);
            StopAutoGather();
            WildPlants.Of(Context).Picked(spot);
        }
        if (AtSea && node.Skill == "SKILL_HALIEUTICS") NetShell();
        if (node.Skill != PlantingSkill) RecordFieldwork(node.Scene, node.Skill);
        DeedGathered(node.Skill);
        OnEventGathered();
        OnJewelMaterialFished(node);
        // a plant above the worker's level pays what the best plant of his level pays: no short cut to high levels
        int grade = node.Skill == PlantingSkill ? Math.Min(yield.Level, 1 + Math.Max(0, level - 1) / rules.LevelsPerMaterialLevel) : yield.Level;
        GainSkillExperience(node.Skill, Rule.Skills.WorkExperienceAt(grade));
        RefreshLoad();
        Save();
        Log.Info(Tag, $"{Name} gathers {yield.Item} at {node.Id}");
        return;
    }

    /// <summary>The prompt for a stroke that rolled a grade above the worker's Study or tool: BBO's wording (BBO live, 115 strokes,
    /// docs/research/bbo-deep/econ.md) [bbo-live].</summary>
    public const string AdvancedResourceMessage = "Your collection level is too low, and you are not able to collect any advanced resources.";

    /// <summary>
    /// The ActGroup.ini code a gathering stroke plays (resource/ini/ActGroup.ini, animation/main*.ani). Felling and mining are
    /// 302 "gather": with the felling axe's ActionSet 1 that is gather1 (the chop, "t, 63, s_weapon" chips at the blade), with
    /// the pick's ActionSet 3 gather3 (the pick stroke, "t, 129 / 62, s_weapon"). Planting with the hoe is 303 "plant" (plant3).
    /// Picking up without a tool is 301 "pickup". Code 216 (wave0_1), sent before, waved a hand.
    /// </summary>
    public static string GatherActionCode(string skill) => skill switch
    {
        "SKILL_LUMBER" or "SKILL_MINING" => "302",
        "SKILL_PLANTING" => "303",
        _ => "301",
    };

    /// <summary>The yields of a fishing ground this worker can bring up with this net (the hold must have room for each).</summary>
    private List<string> CatchableYields(ResourceNode node, int level, ItemStack? tool)
    {
        GatheringRules rules = Gameplay.Gathering;
        int cap = tool != null && ToolLevelCap(tool.Name) is > 0 and int max ? max : int.MaxValue;
        int study = GatherStudyLevel(node.Skill);
        return node.Yields.Where(y => rules.CanCollect(y.Level, level, study, cap)).Select(y => y.Item).ToList();
    }

    /// <summary>Why this node cannot be worked now for want of the skill or of a worn tool (null: it can).</summary>
    public string? CannotGather(ResourceNode node)
    {
        if (SkillLevel(node.Skill) <= 0)
            return $"You need the {Context.Data.Strings.GetValueOrDefault(node.Skill, node.Skill)} skill to work the {node.Name}. A Skill Tutor teaches it.";
        return node.Tools.Count > 0 && WornTool(node) == null ? MissingToolMessage(node) : null;
    }

    /// <summary>Why the node cannot be worked for want of a tool: the worn one is worn out, one is carried but not worn, or none.</summary>
    private string MissingToolMessage(ResourceNode node)
    {
        if (WornTools(node).FirstOrDefault().Value is { } spent)
            return $"Your {ItemLabel(spent.Name)} is worn out. Tools cannot be repaired: buy a new one.";
        if (node.Tools.FirstOrDefault(t => OwnedAnywhere(t) > 0) is { } carried)
            return FishingNet(carried)
                ? $"Fit your {ItemLabel(carried)} to your ship in port to work the {node.Name}."
                : $"Equip your {ItemLabel(carried)} to work the {node.Name}: tools are worn in the weapon hand.";
        return $"You need a {ItemLabel(node.Tools[0])} (or better) to work the {node.Name}.";
    }

    /// <summary>
    /// Every attempt wears the worn tool by GatheringRules.ToolWear points of DFG. At 0 it stops working but stays where it
    /// is: tools are unrepairable, so a new one has to be bought (IGG: "durability drops with use ... cannot be repaired"
    /// [high]).
    /// </summary>
    private void WearGatheringTool(ItemStack tool, GatheringRules rules)
    {
        if (rules.ToolWear <= 0) return;
        if (ReferenceEquals(tool, Character.ShipNet))
        {
            WearShipNet(tool, rules.ToolWear);
            return;
        }
        // the weapon hand, or the bag for a fishing net (WornTools)
        foreach (int view in new[] { ViewId.Equipped, ViewId.BagItems, ViewId.BagEquip })
        {
            if (DurabilitySlots(view) is not { } bag) continue;
            int slot = bag.FirstOrDefault(pair => ReferenceEquals(pair.Value, tool)).Key;
            if (slot == 0) continue;
            if (!WearDown(slot, tool, rules.ToolWear, view)) return;
            break;
        }
        if (Durability(tool) == 0) Log.Info(Tag, $"{Name}'s {tool.Name} wore out");
    }

    private int OwnedAnywhere(string name)
    {
        int count = BagCount(name);
        foreach (int view in new[] { ViewId.BagEquip, ViewId.Equipped })
            if (Bags.TryGetValue(view, out Dictionary<int, ItemStack>? slots))
                count += slots.Values.Where(item => item.Name == name).Sum(item => item.Amount);
        return count;
    }

    // ------------------------------------------------------------------ market

    /// <summary>The port market of the current scene (null outside the generated market).</summary>
    public MarketPort? CurrentMarket => Gameplay.PortOf(Scene);

    /// <summary>Price advantage from amity with the nation of this port (docs/titles-reputation.md).</summary>
    private int AmityPercent()
    {
        MarketRules rules = Gameplay.Market;
        return Math.Min(rules.AmityMaxPercent, Math.Max(0, NationAmity(NationOfScene(Scene))) / 10 * rules.AmityPercentPer10);
    }

    /// <summary>What the local trader asks for a trade good: the local price, moved by recent purchases and amity.</summary>
    public int MarketBuyPrice(string item)
    {
        int basePrice = Context.Data.PriceOf(item);
        if (CurrentMarket is not { } port) return basePrice;
        MarketRules rules = Gameplay.Market;
        long price = port.Produces.TryGetValue(item, out int local) && local > 0 ? local : basePrice;
        price = price * Context.World.Market.FactorPermille(port.Place, item, rules) / 1000;
        price = price * (100 - AmityPercent()) / 100;
        return (int)Math.Max(1, price);
    }

    /// <summary>
    /// What the local trader pays for a trade good before eloquence and tax: a share of the local price where the good is
    /// produced; elsewhere the base price plus a premium growing with the distance from the nearest producing port,
    /// moved by recent sales and amity.
    /// </summary>
    public int MarketSellPrice(string item)
    {
        int basePrice = Context.Data.PriceOf(item);
        if (CurrentMarket is not { } port) return basePrice;
        MarketRules rules = Gameplay.Market;
        long price;
        if (port.Produces.TryGetValue(item, out int local))
        {
            price = (long)(local > 0 ? local : basePrice) * rules.SellBackPercent / 100;
        }
        else
        {
            float? distance = Gameplay.DistanceFromProducer(item, port);
            int premium = rules.PremiumPercent(distance);
            price = (long)basePrice * (100 + premium) / 100;
        }
        int factor = Context.World.Market.FactorPermille(port.Place, item, rules);
        if (!port.Produces.ContainsKey(item) && Gameplay.TrendingGood(GameClock.UtcNow) == item)
        {
            // The fashionable good: a premium, and oversupply does not lower it.
            price = price * (100 + rules.TrendBonusPercent) / 100;
            factor = Math.Max(1000, factor);
        }
        price = price * factor / 1000;
        price = price * (100 + AmityPercent()) / 100;
        return (int)Math.Max(1, price);
    }

    private long _trendSeen = -1;

    /// <summary>Announces a new fashion trend (red system line) to a captain in a port, once per trend window.</summary>
    private void TickFashion(long tick)
    {
        if (tick % 60 != 0 || CurrentMarket == null) return;
        long window = Gameplay.TrendWindow(GameClock.UtcNow);
        if (window == _trendSeen || Gameplay.TrendingGood(GameClock.UtcNow) is not { } good) return;
        _trendSeen = window;
        SystemMessage($"Fashion news: {Context.Data.NameOf(good)} is all the rage. Traders who do not produce it pay {Gameplay.Market.TrendBonusPercent}% more.", SystemMessageKind.System);
    }

    private void MarketTraded(string item, int units, bool sold)
    {
        if (CurrentMarket is not { } port || !TradeGoods(item)) return;
        Context.World.Market.Add(port.Place, item, sold ? units : -units, Gameplay.Market);
    }
}
