using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Planting (0.70 SKILL_PLANTING, the hoe's collecting skill): wild plants of an agricultural district give seeds (gathering,
/// ClientSession.Gameplay TryGatherAt); a right-click on a seed in the item bag inside the district sows it where the player
/// stands (task.ini 8240301: "Open the item column in the region where you find jackstraws. Right-click the seeds and you can
/// start growing crops. You won't be able to grow crops if your skill level is below the level of the seeds." [high]); the
/// plant grows for 20 minutes (FarmDirectory) and a left click on the ripe plant harvests crops and seeds. The planter alone
/// may harvest it during the protection time. Sowing plays ActGroup.ini 303 "plant" (plant3 with the hoe's ActionSet 3),
/// harvesting 301 "pickup" [RE: ActGroup.ini].
/// The seed levels are opened by the Planting stunt Botany Study, not by the Planting level: a seed of level L needs Botany
/// Study L (the video's seed tooltip; task.ini's "skill level below the level of the seeds" read so) [high]. A seed is sown
/// only at the player's feet; the harvest waits in the Pick Up window (spoils view 25) [video].
/// Video reference (docs/systems-070.md, Planting, "Video reference": a Planting 46 planter sowing Sisal, IGG English
/// client): every sowing costs 5 SP and gives the experience ("Exp+21599" with each "[Lose] Succesfully planting" line);
/// a harvest costs no SP and gives no experience; a harvest gives 1-2 crops and always 1 seed; a sown seed always took.
/// The amount of experience is the crop's work experience [estimate: the video's one number is not enough for a formula];
/// the sowing chance follows the gathering chance ("Planting Skill affects the Type of Crops planted and the Success Ratio
/// of planting", Suspend.ini [SKILL_PLANTING] [high]).
/// </summary>
public sealed partial class ClientSession
{
    public const string PlantingSkill = "SKILL_PLANTING";
    public const string SowActionCode = "303", HarvestActionCode = "301";
    /// <summary>Crops a harvest gives: "[Gain] [Sisal Hemp],amount:1" or ",amount:2" in the video [high for Sisal].</summary>
    public static int HarvestCropsMin { get; set; } = 1;
    public static int HarvestCropsMax { get; set; } = 2;
    /// <summary>Seeds a harvest gives: always "[Gain] [Sisal Seed],amount:1" in the video [high for Sisal].</summary>
    public static int HarvestSeedsMin { get; set; } = 1;
    public static int HarvestSeedsMax { get; set; } = 1;
    /// <summary>SP one sowing costs: the SP bar drops by 5 with each sowing in the video (232 -&gt; 227 -&gt; 222) [high];
    /// a harvest costs none.</summary>
    public static int SowSpCost { get; set; } = Crops070.SowSpCost;

    private FarmDirectory Farm => FarmDirectory.Of(Context);

    /// <summary>The agricultural district the player stands in, if any.</summary>
    public ResourceNode? FieldInReach()
    {
        if (Mover == null || AtSea) return null;
        (float x, float z) = Mover.Now();
        return Gameplay.Nodes.Where(node => node.Scene == Scene && node.Skill == PlantingSkill)
            .Select(node => (node, distance: MathF.Sqrt((node.X - x) * (node.X - x) + (node.Z - z) * (node.Z - z))))
            .Where(pair => pair.distance <= pair.node.Reach)
            .OrderBy(pair => pair.distance).Select(pair => pair.node).FirstOrDefault();
    }

    /// <summary>The Planting stunt that opens the seed levels: Botany Study (US_PLANTING2). A seed of level L needs Botany
    /// Study L ("Special Skill requirement: Botany Study 5" on the level-5 Sisal Seed in the video reference; Suspend.ini
    /// US_PLANTING2 "upgrade the Special Skill before planting Crops of higher Levels") [high].</summary>
    public const string BotanyStudy = Crops070.BotanyStudy;

    /// <summary>Botany Study level a seed of this level needs (Crops070.StuntFor: the seed level).</summary>
    public static int BotanyStudyFor(int level) => Crops070.StuntFor(level);

    /// <summary>Seeds the wild plants of an agricultural district give: a clicked plant its own kind's and no other (Cod
    /// 2026-12-24 GATHER-01: Catnip gave Linen seeds), work without a clicked plant any of the district's.</summary>
    private static List<NodeYield> WildSeedYields(ResourceNode field, GatherSpot? spot)
    {
        IReadOnlyList<CropKind> wild = Crops070.WildIn(field.Scene);
        List<NodeYield> all = wild.Select(kind => new NodeYield { Item = kind.Seed, Level = kind.Level }).ToList();
        if (spot == null || wild.FirstOrDefault(kind => kind.Model == spot.Model) is not { } own) return all;
        return [new NodeYield { Item = own.Seed, Level = own.Level }];
    }

    /// <summary>The crops growing in the scene, to a player who enters it.</summary>
    public void SendCrops()
    {
        if (AtSea) return;
        foreach (PlantedCrop crop in Farm.InScene(Scene)) Farm.ShowTo(crop, this);
        if (!IsBot) Farm.TellWithered(this);
    }

    /// <summary>Why this seed cannot be sown here now (null: it can), and the worn hoe.</summary>
    private string? CannotSow(CropKind kind, out ResourceNode? field, out ItemStack? hoe)
    {
        hoe = null;
        field = FieldInReach();
        string seed = ItemLabel(kind.Seed);
        if (field == null)
            return "Seeds can only be sown in an agricultural district: go to the fields of a suburb, where the haystacks stand.";
        if (SkillLevel(PlantingSkill) <= 0)
            return $"You need the {Context.Data.Strings.GetValueOrDefault(PlantingSkill, "Planting")} skill to sow seeds. A Skill Tutor teaches it.";
        int need = BotanyStudyFor(kind.Level);
        if (UniqueSkillLevel(BotanyStudy) < need)
            return $"Your {Context.Data.Strings.GetValueOrDefault(BotanyStudy, "Botany Study")} is too low to grow {seed}: it needs {Context.Data.Strings.GetValueOrDefault(BotanyStudy, "Botany Study")} {need}.";
        hoe = field.Tools.Count > 0 ? WornTool(field) : null;
        if (field.Tools.Count > 0 && hoe == null) return MissingToolMessage(field);
        if (hoe != null && ToolLevelCap(hoe.Name) is > 0 and int cap && kind.Level > cap)
            return $"Your {ItemLabel(hoe.Name)} is too poor to grow {seed}: a better hoe is needed.";
        if (Farm.OwnedBy(Name).Count >= FarmDirectory.MostPerPlayer)
            return $"You already tend {FarmDirectory.MostPerPlayer} plants. Harvest some before you sow more.";
        return null;
    }

    /// <summary>
    /// The spot to sow at: the player's feet, inside the district, on walkable ground and not where a plant stands (within
    /// FarmDirectory.Spacing). Null otherwise: the original then answers "This place is planted." and sows nowhere else (video
    /// reference: repeated seed presses on the same spot give only that line) [high]; the player moves on to free ground.
    /// </summary>
    private (float X, float Z)? FreeSowingSpot(ResourceNode field)
    {
        if (Mover == null) return null;
        (float x, float z) = Mover.Now();
        if ((x - field.X) * (x - field.X) + (z - field.Z) * (z - field.Z) > field.Reach * field.Reach) return null;
        if (MovementGrid is { } grid && !grid.IsWalkable(x, z)) return null;
        if (Farm.InScene(Scene).Any(c => (c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z) < FarmDirectory.Spacing * FarmDirectory.Spacing)) return null;
        return (x, z);
    }

    /// <summary>A right-click on a seed in the item bag: sow it here. False when the article is no seed.</summary>
    public bool TryPlantSeed(int index, ItemStack item)
    {
        if (Crops070.BySeed(item.Name) is not { } kind) return false;
        if (CannotSow(kind, out ResourceNode? field, out ItemStack? hoe) is { } why)
        {
            SystemMessage(why, SystemMessageKind.Prompt);
            return true;
        }
        GatheringRules rules = Gameplay.Gathering;
        long now = GameClock.TickCount64;
        if (now < _nextGatherAt) return true;
        if (Sp < SowSpCost)
        {
            SystemMessage("You are too tired to work. Rest a little.", SystemMessageKind.Prompt);
            return true;
        }
        if (FreeSowingSpot(field!) is not { } spot)
        {
            // the original's answer to a seed used where a plant stands (video reference) [high]
            SystemMessage("This place is planted.", SystemMessageKind.Prompt);
            return true;
        }
        BreakOffCraft();
        _nextGatherAt = now + rules.Interval(PlantingSkill);
        StopAutoGather();
        SetSp(Sp - SowSpCost);
        PlayAction(Context.Data.Actions.IndexOf(SowActionCode) is >= 0 and int sow ? sow : 0, "(sow)");
        if (hoe != null) WearGatheringTool(hoe, rules);
        TakeFromBag(index, 1, "(seed sown)");
        string seed = ItemLabel(kind.Seed);
        // the gathering chance, counted from the Planting level that opens the seed's Botany Study level (6L - 5): a level-5
        // seed at Planting 46 is past the cap, as no sowing failed in the video [estimate]
        int level = SkillLevel(PlantingSkill);
        // BBO never failed a sowing (GatheringRules.MinChancePercentBySkill: 100 for Planting) [bbo-live]
        int floor = rules.MinChancePercentBySkill.TryGetValue(PlantingSkill, out int least) ? least : rules.MinChancePercent;
        int chance = Math.Max(floor, Math.Min(rules.MaxChancePercent, rules.BaseChancePercent + rules.ChancePerLevelPercent * (level - StuntSkillNeeded(Rule.Skills, BotanyStudy, BotanyStudyFor(kind.Level)))));
        if (!CombatRules.Chance(chance))
        {
            if (rules.FailureExperience(Rule.Skills.WorkExperienceAt(kind.Level)) is > 0 and int consolation) GainSkillExperience(PlantingSkill, consolation);
            SystemMessage($"The {seed} did not take root.", SystemMessageKind.Lose);
            Save();
            return true;
        }
        PlantedCrop? crop = Farm.Sow(kind, field!, Scene, spot.X, Height, spot.Z, Name, saved: !IsBot);
        if (crop == null)
        {
            SystemMessage("The fields are full.", SystemMessageKind.Prompt);
            return true;
        }
        GainSkillExperience(PlantingSkill, Rule.Skills.WorkExperienceAt(kind.Level));
        SystemMessage(SowMessage(seed, FarmDirectory.GrowSeconds), SystemMessageKind.Lose);
        RefreshLoad();
        Save();
        Log.Info(Tag, $"{Name} sows {kind.Seed} at {spot.X:F1},{spot.Z:F1} in {Scene} (crop {crop.Id})");
        return true;
    }

    /// <summary>The sowing line, a "[Lose]" notice (video reference) [high]; our wording, the original's is misspelled.</summary>
    public static string SowMessage(string seed, int growSeconds)
        => $"Successfully planted [{seed}]. Please harvest the crops in {Math.Max(1, (growSeconds + 30) / 60)} minutes, or they are overdue and lost.";

    /// <summary>The original's answer to a click on a plant that is not ripe yet, whoever owns it: whole minutes rounded up,
    /// no space before "minutes" ("needs another 1minutes" in the last minute; video reference) [high].</summary>
    public static string NotRipeMessage(int secondsLeft) => $"This type of plant needs another {Math.Max(1, (secondsLeft + 59) / 60)}minutes to become ripe.";

    /// <summary>Why this crop cannot be harvested by this player now (null: it can).</summary>
    private string? CannotHarvest(PlantedCrop crop)
    {
        long now = FarmDirectory.Now;
        string name = Context.Data.Strings.GetValueOrDefault(crop.Kind.Crop, crop.Kind.Crop);
        if (!FarmDirectory.Ripe(crop, now)) return NotRipeMessage(FarmDirectory.SecondsToRipe(crop, now));
        if (crop.Owner != Name && Farm.WaitsForOwner(crop))
            return $"This {name} belongs to {crop.Owner}, who is away: it waits for its planter.";
        if (crop.Owner != Name && FarmDirectory.ProtectionLeft(crop, now) is > 0 and int left)
        {
            int minutes = Math.Max(1, (left + 59) / 60);
            return $"This {name} belongs to {crop.Owner}. Anyone may harvest it in about {minutes} minute{(minutes == 1 ? "" : "s")}.";
        }
        if (IsBot && !HasRoomForFind(crop.Kind.Crop)) return "Your bag is full.";
        return null;
    }

    /// <summary>A click on a crop: a message while it grows, else walk over and harvest it (TickAutoGather).</summary>
    public bool OnCropClicked(int objectId)
    {
        if (!FarmDirectory.IsCropId(objectId)) return false;
        if (Farm.Find(objectId) is not { } crop || crop.Scene != Scene || AtSea) return true;
        StopAutoAttack();
        if (CannotHarvest(crop) is { } why)
        {
            StopAutoGather();
            SystemMessage(why, SystemMessageKind.Prompt);
            return true;
        }
        BreakOffCraft();
        _autoGather = new GatherSpot(crop.Id, crop.Field, crop.Kind.Model, PickUpSelectState, crop.X, crop.Y, crop.Z);
        _approachX = _approachZ = float.NaN;
        _nextAutoGatherAt = 0;
        TickAutoGather();
        return true;
    }

    /// <summary>Harvest the crop the player stands at: the plant goes, the crops and seeds wait in the Pick Up window (spoils
    /// view 25) as kill loot does; each one taken gives its "[Gain]" line (video reference 1:20-1:46: "Pick Up" with
    /// [Sisal Hemp] x2 and [Sisal Seed] x1, "[Gain] [Sisal Hemp],amount:2" when taken) [high]. Playerbots get them straight
    /// into the bag, as their kill loot.</summary>
    private void HarvestCrop(int id)
    {
        if (Farm.Find(id) is not { } crop) return;
        if (CannotHarvest(crop) is { } why)
        {
            SystemMessage(why, SystemMessageKind.Prompt);
            return;
        }
        // a harvest costs no SP and gives no experience (video reference: both come with the sowing)
        if (!Farm.Remove(crop)) return;
        PlayAction(Context.Data.Actions.IndexOf(HarvestActionCode) is >= 0 and int pick ? pick : 0, "(harvest)");
        int crops = Random.Shared.Next(HarvestCropsMin, Math.Max(HarvestCropsMin, HarvestCropsMax) + 1);
        int seeds = Random.Shared.Next(HarvestSeedsMin, Math.Max(HarvestSeedsMin, HarvestSeedsMax) + 1);
        List<(string Item, int Amount)> harvest = [(crop.Kind.Crop, crops)];
        if (seeds > 0) harvest.Add((crop.Kind.Seed, seeds));
        if (IsBot) foreach ((string item, int amount) in harvest) { if (ReceiveFound(item, amount, "(harvested)")) AnnounceGain(item, amount); }
        else OfferSpoils(harvest, "(harvest)");
        if (crop.Owner.Equals(Name, StringComparison.OrdinalIgnoreCase)) Deed("crop");
        OnEventGathered();
        RefreshLoad();
        Save();
        Log.Info(Tag, $"{Name} harvests {crop.Owner}'s {crop.Kind.Crop}: {crops} crops, {seeds} seeds");
    }

    /// <summary>
    /// "Gather" in an agricultural district (the Harvest script's work step, OpenVCO): harvest the player's ripe plant
    /// nearest by, else (playerbots) sow a seed they may grow, else pick wild plants for seeds. True when it did one of the first two.
    /// </summary>
    private bool TryFarmStep(ResourceNode field)
    {
        if (_autoGather != null) return true;
        if (Mover == null) return false;
        (float x, float z) = Mover.Now();
        long now = FarmDirectory.Now;
        PlantedCrop? ripe = Farm.InScene(Scene)
            .Where(c => c.Owner == Name && FarmDirectory.Ripe(c, now) && (c.X - field.X) * (c.X - field.X) + (c.Z - field.Z) * (c.Z - field.Z) <= field.Reach * field.Reach)
            .MinBy(c => (c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z));
        if (ripe != null && CannotHarvest(ripe) == null)
        {
            OnCropClicked(ripe.Id);
            return true;
        }
        // a player sows by using the seed (or his Planting script does): "Gather" and "Search" must not put the first seed of the
        // bag into the ground where he happens to stand (FARM-01)
        if (!IsBot) return false;
        foreach ((int slot, ItemStack stack) in Items.OrderBy(pair => pair.Key).ToList())
        {
            if (Crops070.BySeed(stack.Name) is not { } kind || CannotSow(kind, out _, out _) != null) continue;
            if (FreeSowingSpot(field) == null) break;
            return TryPlantSeed(slot, stack);
        }
        return false;
    }
}
