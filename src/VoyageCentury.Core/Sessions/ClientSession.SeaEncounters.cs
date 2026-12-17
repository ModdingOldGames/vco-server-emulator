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
    /// boarding party that beats the last healthy sailor takes the ship.</summary>
    public void TakeSeaNpcBlow(SeaNpcState ship, int hull, int sail, int sailors, string text, bool boarding = false, int boardersLost = 0)
    {
        if (Mover == null || !AtSea || SeaSunk) return;
        if (!boarding) hull = RamTaken(hull);
        MarkAttacked();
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
        if (HarmShip(hull, sail, sailors, boarding)) LoseShip(ship.Definition.Name, ship.Definition.Id, captured: boarding && ShipHull - hull > 0);
    }

    /// <summary>Damages a sea NPC as this captain (broadside, ram, boarding, tests and GM tools): sinks it and pays the
    /// spoils when its hull or crew is gone.</summary>
    public void DamageSeaNpc(SeaNpcState ship, int hull, int sail = 0, int sailors = 0) => ApplySeaNpcDamage(ship, hull, sail, sailors);

    /// <summary>The ship's crew is beaten to the last man: the prize is this captain's.</summary>
    public void SinkSeaNpcBy(SeaNpcState ship) => ApplySeaNpcDamage(ship, Math.Max(1, ship.Hull), 0, Math.Max(1, ship.Sailors));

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
        MarketPort? port = GameplayData.For(Context.Settings).Ports.FirstOrDefault(p => p.Groups.Contains(group));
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
        long experience = (long)definition.Hull * Math.Max(0, combat.SinkExperiencePercentOfHull) / 100 * Math.Max(0, definition.ExperiencePercent) / 100;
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
        if (Recipes.RollSeaDrawing(definition.Name, definition.Rank, SeaWorld.IsTraffic(definition), sea.Random) is { } drawing)
            spoils.Add((drawing, 1, 0));
        int level = Math.Clamp(definition.Rank, 1, 10);
        if (definition.Rank > 0 && definition.CarriesCargo)
        {
            List<string> goods = Context.Data.Items.Goods.Keys
                .Where(name => TradeGoods(name) && ItemCatalog.Number(name, "Level", 1) == level)
                .OrderBy(name => name, StringComparer.Ordinal).ToList();
            if (goods.Count > 0) spoils.Add((goods[sea.Random.Next(goods.Count)], 1 + sea.Random.Next(3), 0));
        }
        else if (definition.Rank > 0 && !SeaWorld.IsTraffic(definition) && sea.Random.Next(100) < combat.MaterialPercent)
        {
            spoils.Add(("IDName" + (3834 + level).ToString("00000000"), 1 + sea.Random.Next(2), 0));
        }

        // treasure map pieces: "board ships, kill captain - random drop" (treasure guide 2008) [estimate: rate]
        if (definition.Rank > 0) MaybeDropTreasurePiece(Treasures.Rules.SeaPieceDropPercent, "(treasure map piece)");
        foreach ((string item, int amount, int given) in spoils)
        {
            bool goods = TradeGoods(item);
            int photo = given > 0 ? given : sea.Data.FindCannon(item)?.Photo ?? Context.Data.PhotoOf(item);
            bool stored = goods ? AddSalvagedGoods(item, amount) : ReceiveIntoBag(item, photo, amount, "(salvage)");
            if (!stored)
            {
                SystemMessage(goods ? "Your hold is full: the salvaged cargo is lost." : "Your bag is full: the spoils are lost.", SystemMessageKind.Prompt);
                continue;
            }
            AnnounceGain(item, amount);
        }
        if (spoils.Count > 0) Log.Info(Tag, $"{Name} salvages {string.Join(", ", spoils.Select(s => $"{s.Item} x{s.Amount}"))} from {definition.Name}");
    }

    /// <summary>Salvaged trade goods go to the hold (cost 0: no trade profit is booked on them).</summary>
    private bool AddSalvagedGoods(string name, int amount)
    {
        Dictionary<int, ItemStack> cargo = Cargo;
        int slot = cargo.FirstOrDefault(pair => pair.Value.Name == name).Key;
        if (slot != 0)
        {
            cargo[slot].Amount += amount;
            Send(ViewPackets.UpdateItem(ViewId.Cargo, slot, new PropertyBag { ["Amount"] = cargo[slot].Amount }), "(salvaged cargo)");
            return true;
        }
        slot = FreeSlot(cargo, ViewId.CargoSlots);
        if (slot == 0) return false;
        var stack = new ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = amount, Cost = 0 };
        cargo[slot] = stack;
        Send(ViewPackets.AddItem(ViewId.Cargo, slot, ItemProperties(stack, slot)), "(salvaged cargo)");
        return true;
    }

    /// <summary>Right-click on a salvaged cannon in a bag, in port: the ship's guns are re-cast to that type (the gun ports
    /// keep their number; an unarmed ship gets one a side). The same checks as buying at a shipyard.</summary>
    private bool FitSalvagedCannon(int view, int index, ItemStack item)
    {
        if (Sea.Data.FindCannon(item.Name) is not { } cannon) return false;
        if (AtSea)
        {
            SystemMessage("Cannons can only be fitted in port.");
            return true;
        }
        if (cannon.Grade > Math.Max(1, UniqueSkillLevel("US_CANNON")))
        {
            SystemMessage($"That cannon needs Cannon Fight Level {cannon.Grade}.");
            return true;
        }
        if (cannon.Grade > Math.Max(1, ShipTier))
        {
            SystemMessage($"That cannon can only be installed on a ship of level {cannon.Grade}.");
            return true;
        }
        EnsureShipState();
        TakeFrom(view, index, 1, "(cannons fitted)");
        Character.CannonName = cannon.Name;
        int left = Math.Max(1, Character.CannonsLeft), right = Math.Max(1, Character.CannonsRight);
        _cannonSlotsShown.Clear();
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, SeaPackets.LeftCannonSlot), "(cannons re-cast)");
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, SeaPackets.RightCannonSlot), "(cannons re-cast)");
        SetShipCannons(left, right);
        SendShipDetails();
        SystemMessage($"Your guns are re-cast as {Context.Data.NameOf(cannon.Name)}: {Character.CannonsLeft} to port, {Character.CannonsRight} to starboard.");
        SendGunArc();
        Save();
        Log.Info(Tag, $"{Name} fits salvaged {cannon.Name}");
        return true;
    }
}
