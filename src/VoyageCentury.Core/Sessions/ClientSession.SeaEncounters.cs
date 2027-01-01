using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>The captain's side of NPC sea combat (docs/sea-combat.md): being hunted, rammed and boarded by sailing NPC
/// ships, being pulled into an encounter battle, and the spoils of a sinking (Sea Battle experience, salvage, loot tables,
/// boss cannons that can be fitted in port).</summary>
public sealed partial class ClientSession
{
    private long _seaAggroNoticeAt;

    /// <summary>A prompt line at sea, at most one every few seconds.</summary>
    public void SeaAlert(string text) => SeaNotice(text);

    /// <summary>A hunter has picked this captain as its prey.</summary>
    public void OnSeaNpcAggro(SeaNpcState ship)
    {
        long now = SeaWorld.Now;
        if (now - _seaAggroNoticeAt < 15000) return;
        _seaAggroNoticeAt = now;
        SystemMessage($"The {ship.Definition.Name} (level {ship.Definition.Level}) turns toward you and runs out her guns!", SystemMessageKind.System);
        SeaEvent(ship.Definition.Id, "Aggro", ship.Definition.Level, ship.Definition.Rank, ship.Definition.Name);
        MarkAttacked();
    }

    /// <summary>Hull, sail or crew damage from an NPC ship's ram or boarding party (broadsides go through TakeSeaVolley). A
    /// boarding party that beats the last healthy sailor sinks the ship (a lost boarding: LoseShip boarded).</summary>
    public void TakeSeaNpcBlow(SeaNpcState ship, int hull, int sail, int sailors, string text, bool boarding = false, int boardersLost = 0)
    {
        if (Mover == null || !AtSea || SeaSunk) return;
        // Ram Proof armour (DDBump) takes its part off an NPC's ram as off a player's (SeaRam: ArmourRamTaken)
        if (!boarding) hull = Yard.Rules.RamProofAgainstNpcRams ? ArmourRamTaken(RamTaken(hull)) : RamTaken(hull);
        MarkAttacked();
        MarkStruckBy(ship);
        SystemMessage(text, SystemMessageKind.System);
        if (boarding)
        {
            SeaEvent(ship.Definition.Id, "Boarded", sailors, boardersLost);
            MarkBoardingFight();
        }
        else if (hull > 0) SeaEvent(ship.Definition.Id, "Rammed", hull, sailors);
        (float x, float z) = ship.Position;
        if (hull > 0)
        {
            byte[] number = SeaPackets.Volley(ProtocolConstants.SelfObjectId, 1, 1, 1f, x, z, $"-{hull}", 0xff8000);
            Send(number, "(rammed)");
            ToOthers(SeaPackets.Volley(ObjectId, 1, 1, 1f, x, z), $"({Name} rammed)");
        }
        if (!boarding) WearArmour(hull);
        if (HarmShip(hull, sail, sailors, boarding)) LoseShip(ship.Definition.Name, ship.Definition.Id, boarded: boarding && ShipHull - hull > 0);
    }

    /// <summary>Damages a sea NPC as this captain (broadside, ram, boarding, tests and GM tools): sinks it and pays the
    /// spoils when its hull or crew is gone.</summary>
    public void DamageSeaNpc(SeaNpcState ship, int hull, int sail = 0, int sailors = 0) => ApplySeaNpcDamage(ship, hull, sail, sailors);

    /// <summary>The ship's crew is beaten to the last man: the prize is this captain's.</summary>
    public void SinkSeaNpcBy(SeaNpcState ship, bool finishing = false) => ApplySeaNpcDamage(ship, Math.Max(1, ship.Hull), 0, Math.Max(1, ship.Sailors), finishing: finishing);

    /// <summary>Moves an encounter on the high seas into the offshore scene of the nearest port ("it will turn into the scene
    /// in offing"); returns the port's name, or null when there is none to go to.</summary>
    /// <remarks>SEA-03: on the High Seas the battle goes into its own open-sea copy instead (SeaWorld.OpenSea); the place is
    /// then <see cref="OpenSeaPlace"/>.</remarks>
    public string? EnterSeaBattle()
    {
        if (OnOcean && Sea.OpenSeaBattlesOn && Mover != null)
            return Sea.EnterOpenSeaBattle(this, Sea.OpenSeaBattleFor(this)) ? OpenSeaPlace : null;
        return NearestOffshoreLink() is { } link ? EnterSeaBattle(link) : null;
    }

    /// <summary>The "place" an open-sea battle reports (SeaEvent Engaged / BattleMoved).</summary>
    public const string OpenSeaPlace = "the open sea";

    /// <summary>"the battle moves to the waters off Crete" or, on the open sea, "the battle is fought on the open sea".</summary>
    public static string BattleMovedText(string place)
        => place == OpenSeaPlace ? "the battle is fought on the open sea" : $"the battle moves to the waters off {place}";

    /// <summary>The world-map link to the offshore scene nearest the ship (null: none, or not on the world map).</summary>
    public SceneLink? NearestOffshoreLink()
    {
        if (Mover == null || !OnOcean) return null;
        (float x, float z) = Mover.Now();
        return Links.InScene(Scene)
            .Where(l => l.TargetScene > 0 && l.TargetScene / 1000 != 1000 && l.TargetScene % 1000 == 3 && Context.Data.Scenes.IsSea(l.TargetScene))
            .OrderBy(l => l.DistanceTo(x, z))
            .FirstOrDefault();
    }

    /// <summary>Moves the battle to the offshore scene behind <paramref name="link"/>; returns the port's name.</summary>
    public string? EnterSeaBattle(SceneLink link)
    {
        if (Mover == null || !OnOcean) return null;
        Log.Info(Tag, $"{Name}: encounter battle moves from scene {Scene} to scene {link.TargetScene}");
        GoTo(link.TargetScene, link.TargetX, link.TargetY, link.TargetZ);
        return SeaPlaceName(link.TargetScene);
    }

    /// <summary>"The battle moves to the waters off X": X is the port the offshore scene belongs to (economy.json place, else the
    /// name of the scene group's port scene), never the link's own caption ("To Crete" read "waters off To Crete").</summary>
    public string SeaPlaceName(int offshoreScene)
    {
        int group = offshoreScene / 1000;
        MarketPort? port = Gameplay.PortOf(offshoreScene);
        if (port != null && port.Place.Length > 0) return port.Place;
        foreach (int scene in new[] { group * 1000 + 2, group * 1000 + 1, offshoreScene })
        {
            string key = Context.Data.SceneNameKeyOf(scene);
            if (key.Length == 0) continue;
            string name = Context.Data.NameOf(key);
            if (name.Length == 0 || name == key) continue;
            foreach (string suffix in new[] { " Offshore", " Port", " Dock", " Harbour", " Harbor" })
            {
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) name = name[..^suffix.Length];
            }
            if (name.StartsWith("To ", StringComparison.Ordinal)) name = name[3..];
            if (name.Length > 0) return name;
        }
        return "the nearest port";
    }

    // ---------------------------------------------------------------- spoils

    /// <summary>
    /// What a sinking pays beyond the salvaged silver (already paid by ApplySeaNpcDamage): Sea Battle experience by the ship's
    /// hull (elite x3, boss x10), its named loot table (elites and bosses: boss cannons, drawings, treasure), trade goods of
    /// its level from smugglers, and now and then cloth of its level from raiders and armed ships.
    /// </summary>
    private void GrantSeaSpoils(SeaNpcState ship, ClientSession recipient, List<ClientSession> party)
    {
        SeaNpcDefinition definition = ship.Definition;
        SeaWorld sea = Sea;
        SeaCombatData combat = sea.Combat;
        long experience = (long)definition.Hull * Math.Max(0, combat.SinkExperiencePercentOfHull) / 100 * Math.Max(0, definition.ExperiencePercent) / 100
            * Math.Max(0, definition.HitExperiencePercent) / 100;
        if (definition.Rank > 0 && experience > 0) GainSkillExperience("SKILL_SEABATTLE", experience);

        if (definition.Rank > 0 && experience > 0)
            foreach (var mate in party.Where(m => m != this))
                mate.GainSkillExperience("SKILL_SEABATTLE", experience * Rule.Skills.PartyExperiencePercent / 100);
        recipient.ReceiveSeaSpoils(definition);
        if (definition.Boss)
            foreach (ClientSession session in Context.World.Sessions.Where(s => s.InWorld).ToList())
                session.SystemMessage($"{Name} has sunk the {definition.Name}!", SystemMessageKind.System);
    }

    private void ReceiveSeaSpoils(SeaNpcDefinition definition)
    {
        SeaWorld sea = Sea;
        SeaCombatData combat = sea.Combat;
        var spoils = new List<(string Item, int Amount, int Photo)>();
        if (definition.Loot.Length > 0 && combat.Loot.TryGetValue(definition.Loot, out List<SeaLootDrop>? table))
        {
            foreach (SeaLootDrop drop in table)
            {
                if (drop.Item.Length == 0 || sea.Random.Next(100) >= Math.Clamp(drop.ChancePercent, 0, 100)) continue;
                spoils.Add((drop.Item, Math.Max(1, drop.Amount), drop.Photo));
            }
        }
        // drawings of pirate captains and sea bosses (recipes.json DrawingDrops: woniu captain pages, 52pk boss table) [rates estimated]
        if (RollCaptainsDrawing(definition, sea.Random) is { } drawing)
            spoils.Add((drawing, 1, 0));
        if (definition.Rank > 0 && definition.CarriesCargo)
        {
            List<string> goods = SeaSpoils.GoodsOf(Context.Data, definition.Rank);
            if (goods.Count > 0) spoils.Add((goods[sea.Random.Next(goods.Count)], 1 + sea.Random.Next(SeaSpoils.GoodsMax), 0));
        }
        else if (definition.Rank > 0 && !SeaWorld.IsTraffic(definition) && sea.Random.Next(100) < combat.MaterialPercent)
        {
            spoils.Add((SeaSpoils.ClothOf(definition.Rank), 1 + sea.Random.Next(SeaSpoils.ClothMax), 0));
        }

        if (!definition.CarriesCargo && !SeaWorld.IsTraffic(definition))
            foreach (SeaSpoil find in SeaSpoils.FindsOf(combat, definition.Rank, definition.Kind))
                if (sea.Random.NextDouble() * 100 < find.ChancePercent)
                    spoils.Add((find.Items[sea.Random.Next(find.Items.Count)], sea.Random.Next(find.Min, find.Max + 1), 0));

        // treasure map pieces: "board ships, kill captain - random drop" (treasure guide 2008) [estimate: rate]
        if (definition.Rank > 0) (PieceCaptain() ?? this).MaybeDropTreasurePiece(Treasures.Rules.SeaPieceDropPercent, "(treasure map piece)");
        var shown = new List<(string Item, int Photo, int Amount, bool Lost)>();
        foreach ((string item, int amount, int given) in spoils)
        {
            if (item == ProvisionItem)
            {
                int aboard = StowFoundProvisions(amount);
                if (aboard > 0) shown.Add((item, Context.Data.PhotoOf(item), aboard, false));
                if (aboard < amount) shown.Add((item, Context.Data.PhotoOf(item), amount - aboard, true));
                continue;
            }
            bool goods = TradeGoods(item);
            // the article's own picture first: the loot rows' Photo 190101 (the cannonball) put on the captains' drawings
            // (rc10 integrity audit); a row's Photo only stands in for an article without one
            int photo = Context.Data.PhotoOf(item) is > 0 and var own ? own : sea.Data.FindCannon(item)?.Photo is > 0 and var gun ? gun : given;
            // shot goes where the guns take it from: a round in the bag cannot be loaded
            bool shot = sea.Data.FindAmmunition(item) != null;
            if (shot) AddAmmunition(item, amount);
            bool stored = shot || (goods ? AddSalvagedGoods(item, amount) : ReceiveIntoBag(item, photo, amount, "(salvage)"));
            shown.Add((item, photo, amount, !stored));
            if (!stored)
            {
                SystemMessage(goods ? "Your hold is full: the salvaged cargo is lost." : "Your bag is full: the spoils are lost.", SystemMessageKind.Prompt);
                continue;
            }
            AnnounceGain(item, amount);
        }
        ShowSeaSpoils(1, definition.Gold, shown);
        if (spoils.Count > 0) Log.Info(Tag, $"{Name} salvages {string.Join(", ", spoils.Select(s => $"{s.Item} x{s.Amount}"))} from {definition.Name}");
    }

    /// <summary>A sunk raider's provisions: as many as the ship can still carry come aboard, the rest is said and lost. Returns
    /// how many came aboard.</summary>
    private int StowFoundProvisions(int amount)
    {
        int fits = amount;
        while (fits > 0 && HoldRefusal(ProvisionItem, fits, always: true) != null) fits--;
        if (fits > 0 && !ReceiveIntoBag(ProvisionItem, Context.Data.PhotoOf(ProvisionItem), fits, "(a raider's provisions)")) fits = 0;
        if (fits > 0) AnnounceGain(ProvisionItem, fits);
        if (fits < amount) SystemMessage($"Your ship's stores are full: {amount - fits} provisions are lost.", SystemMessageKind.Prompt);
        return fits;
    }

    /// <summary>For the client's small list of spoils (UI/SeaFinds.cs): script "SeaSpoils ships silver [item photo amount lost]...",
    /// with lost 1 for what found no room. It only tells; everything is aboard, or lost, already. Ships is 0 for a find that is
    /// told apart from its sinking. [OpenVCO]</summary>
    private void ShowSeaSpoils(int ships, long silver, IReadOnlyCollection<(string Item, int Photo, int Amount, bool Lost)> finds)
    {
        if (ships == 0 && finds.Count == 0) return;
        Send(ChatPackets.Script(0, $"SeaSpoils {ships} {silver}" + string.Concat(finds.Select(f => $" {f.Item} {f.Photo} {f.Amount} {(f.Lost ? 1 : 0)}"))), "(sea spoils)");
    }

    /// <summary>Salvaged trade goods go to the hold (cost 0: no trade profit is booked on them).</summary>
    private bool AddSalvagedGoods(string name, int amount)
    {
        if (HoldRefusal(name, amount, always: true) != null) return false;
        Dictionary<int, ItemStack> cargo = Cargo;
        int slot = CabinSlotFor(name, bought: false, found: false);
        if (slot == 0) return false;
        if (cargo.ContainsKey(slot))
        {
            cargo[slot].Amount += amount;
            Send(ViewPackets.UpdateItem(ViewId.Cargo, slot, new PropertyBag { ["Amount"] = cargo[slot].Amount }), "(salvaged cargo)");
            return true;
        }
        var stack = new ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = amount, Cost = 0 };
        cargo[slot] = stack;
        Send(ViewPackets.AddItem(ViewId.Cargo, slot, ItemProperties(stack, slot)), "(salvaged cargo)");
        return true;
    }
}
