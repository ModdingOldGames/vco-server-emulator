using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Ship against ship: broadsides at player ships, ramming (special skill US_BUMP, needs a ram) and grappling/boarding
/// (US_HOOK, needs a grappling hook). The official 2007 guide (voyagecenturyonline.com/battle.php): sea battle is cannon,
/// grappling and ramming battle, each with its special skill; ramming damage depends on the ship's speed; in a boarding both
/// sides lose sailors and a ship whose sailors are all down is beaten. Numbers are server rules (Data/PvpRules.cs).
/// </summary>
public sealed partial class ClientSession
{
    public const string RamGoodsType = "Ram";
    public const string HookGoodsType = "Hook";
    public const int RamArmType = 2;
    public const int HookSlot = 6;
    /// <summary>SHIP-14: the second assistant cell, for a thrower beside the grappling hook.</summary>
    public const int ThrowerSlot = 7;
    private const int RamItemSlot = 2;

    // ---------------------------------------------------------------- fitting rams and hooks

    /// <summary>
    /// Right-click on a ram or grappling hook in a bag fits it to the ship (the one fitted before goes back to the bag); a
    /// right-click on the fitted ram or hook in the ship equipment window (view 10, the ram cell and the first assistant cell)
    /// takes it off again into the bag. 0.70 (IGG Ship Attribute page): the ship's equipment cells are ship armour, the two
    /// cannons, three assistant cells (grappling iron, mine, kit), the figurehead and the ram; equipment is changed in port.
    /// </summary>
    public bool FitShipArm(int view, int index)
    {
        if (view == SeaPackets.ShipEquipmentView) return UnfitShipArm(index);
        if (OwnSlots(view) is not { } slots || !slots.TryGetValue(index, out ItemStack? item)) return false;
        if (FishingNet(item.Name)) return FitShipNet(view, index, item);
        if (IsShipFitting(item.Name)) return FitShipFitting(view, index, item);
        if (SeaWeapons.Mine(item.Name) != null) return FitShipMine(view, index, item);
        string type = ItemCatalog.Text(item.Name, "GoodsType");
        if (type is not (RamGoodsType or HookGoodsType)) return FitCannons(view, index, item);
        if (AtSea)
        {
            SystemMessage("Ship equipment can only be fitted in port.");
            return true;
        }
        if (ShipArmRefusal(item.Name, "fit") is { } refusal)
        {
            SystemMessage(refusal);
            return true;
        }
        int cell = ArmSlotOf(item.Name);
        string previous = ArmName(cell);
        if (previous.Length > 0 && ArmWear(cell) > 0 && CarriesCopy(previous))
        {
            SystemMessage($"Have the worn {Context.Data.NameOf(previous)} repaired at a shipyard before you take it off.");
            return true;
        }
        if (previous.Length > 0 && FreeSlot(OwnSlots(ViewId.ShipEquip)!, ViewId.ShipEquipSlots) == 0
            && !(view == ViewId.ShipEquip && item.Amount == 1) && !HasRoomFor(previous))
        {
            SystemMessage("The ship's Equip page is full.", SystemMessageKind.Prompt);
            return true;
        }
        int wear = item.Wear;
        TakeFrom(view, index, 1, "(fitted to the ship)");
        if (previous.Length > 0) ReturnArmToBag(previous, ArmWear(cell));
        SetArmName(cell, item.Name);
        SetArmWear(cell, wear);
        ShowShipArm(cell, item.Name, ArmTypeOf(cell));
        SystemMessage(FittedMessage(item.Name, previous));
        if (cell == ThrowerSlot) OfferThrowerShortcut();
        Save();
        return true;
    }

    public static bool IsShipArm(string name) => ItemCatalog.Text(name, "GoodsType") is RamGoodsType or HookGoodsType;

    /// <summary>
    /// Takes the ram (cell 2) or the grappling hook / thrower (cell 6) off the ship into the bag, in port only. Its wear goes
    /// with it onto the copy in the bag, so fitting it again brings back the same durability. A worn one cannot join another
    /// copy already carried (the stack would mend it): it has to be repaired first.
    /// </summary>
    public bool UnfitShipArm(int slot)
    {
        if (slot == NetSlot) return UnfitShipNet();
        if (slot == MineSlot) return UseShipMineCell();
        if (slot is ArmourSlot or FigureheadSlot) return UnfitShipFitting(slot);
        if (slot is SeaPackets.LeftCannonSlot or SeaPackets.RightCannonSlot) return UnfitCannons(slot);
        if (slot != RamItemSlot && slot != HookSlot && slot != ThrowerSlot) return false;
        string fitted = ArmName(slot);
        if (fitted.Length == 0) return true;
        // at sea a right-click on the thrower cell throws, as one on the mine cell lays a mine
        if (AtSea && slot == ThrowerSlot) return UseShipThrower();
        if (AtSea)
        {
            SystemMessage("Ship equipment can only be taken off in port.");
            return true;
        }
        if (FreeSlot(OwnSlots(ViewId.ShipEquip)!, ViewId.ShipEquipSlots) == 0 || HoldRefusal(fitted, 1, always: true) != null)
        {
            SystemMessage(HoldRefusal(fitted, 1, always: true) ?? "The ship's Equip page is full.", SystemMessageKind.Prompt);
            return true;
        }
        if (ArmWear(slot) > 0 && CarriesCopy(fitted))
        {
            SystemMessage($"Have the worn {Context.Data.NameOf(fitted)} repaired at a shipyard before you take it off.");
            return true;
        }
        int wear = ArmWear(slot);
        SetArmName(slot, "");
        SetArmWear(slot, 0);
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, slot), "(ship arm taken off)");
        ReturnArmToBag(fitted, wear);
        RefreshLoad();
        SystemMessage($"The {Context.Data.NameOf(fitted)} was taken off your ship and put on its Equip page.");
        Save();
        Log.Info(Tag, $"{Name} takes {fitted} off the ship");
        return true;
    }

    /// <summary>
    /// Why a ram, grappling hook or thrower cannot be fitted (or bought and fitted at a shipyard), or null: a level-N ram needs
    /// the Ramming stunt (US_BUMP) at level N, a level-N hook or thrower the Grappling stunt (US_HOOK) at level N, as a
    /// grade-N cannon needs Cannon Fight N (ShipCannons). SHIP-13 (Cod 2026-12-24: "it equipped even though I didn't learn
    /// ramming"): it used to ask only for Sea Battle. Sources: 52pk "levels 1-10 need Ramming 1-10"; the BBO tooltips give rams,
    /// hooks and throwers "Usage Requirements Ramming / Grappling N", the same line as the cannons' "Cannon Fight N" [bbo].
    /// </summary>
    private string? ShipArmRefusal(string name, string verb)
    {
        bool ram = ItemCatalog.Text(name, "GoodsType") == RamGoodsType;
        string stunt = ram ? "US_BUMP" : "US_HOOK";
        int needed = Math.Max(1, ItemCatalog.Number(name, "Level", 1));
        int have = UniqueSkillLevel(stunt);
        if (have >= needed) return null;
        return $"You need the {(ram ? "Ramming" : "Grappling")} stunt at level {needed} to {verb} the {Context.Data.NameOf(name)} (yours is {(have > 0 ? "level " + have : "not learned")}).";
    }

    /// <summary>
    /// Why the fitted ram or hook cannot be used by the Ramming / Grappling stunt of <paramref name="stuntLevel"/>, or null:
    /// a level-N ram or hook needs the stunt at level N (0.70, 52pk: "levels 1-10 need Ramming 1-10"), and a worn-out one
    /// (durability 0) does nothing until a shipyard repairs it. The messages keep "no ram fitted" / "no grappling hook" so
    /// the bots' sea autopilot stops asking for the stunt in this battle.
    /// </summary>
    private string? ShipArmStuntRefusal(string name, int stuntLevel, bool ram)
    {
        string label = Context.Data.NameOf(name);
        int level = ItemCatalog.Number(name, "Level", 1);
        if (stuntLevel < level)
            return $"The {label} needs the {(ram ? "Ramming" : "Grappling")} stunt at level {level} (yours is level {stuntLevel}).";
        if (DurabilityMax(name) > 0 && ArmDurability(name, ram) <= 0)
            return ram
                ? $"Your ship has no ram fitted that can still ram: the {label} is worn out. Have it repaired at a shipyard."
                : $"Your ship has no grappling hook fitted that still holds: the {label} is worn out. Have it repaired at a shipyard.";
        return null;
    }

    /// <summary>
    /// Wears the fitted ram or hook by <paramref name="points"/> durability (0.70: a ram loses durability on each successful
    /// ram, a hook on each boarding; amounts: PvpRules.RamWearPercentOfDamage / HookWearPerBoarding [estimate]). Items without
    /// DFGMax never wear. At 20 % and at 0 the captain is warned, as for worn gear.
    /// </summary>
    private void WearShipArm(bool ram, int points)
    {
        string name = ram ? Character.ShipRam : Character.ShipHook;
        int max = DurabilityMax(name);
        if (name.Length == 0 || max <= 0 || points <= 0) return;
        int before = ArmDurability(name, ram);
        if (before <= 0) return;
        int after = Math.Max(0, before - points);
        SetArmWear(ram, max - after);
        ShowShipArm(ram ? RamItemSlot : HookSlot, name, ram ? RamArmType : ShipArmHook);
        int alert = max * Yard.Rules.WearAlertPercent / 100;
        if (after == 0)
            SystemMessage($"Your {Context.Data.NameOf(name)} is worn out. Have it repaired at a shipyard.", SystemMessageKind.Prompt);
        else if (before > alert && after <= alert)
            SystemMessage($"Your {Context.Data.NameOf(name)} is badly worn. Have it repaired at a shipyard soon.", SystemMessageKind.Prompt);
    }

    /// <summary>Durability points the fitted ram and hook have lost (the shipyard repairs them with the hull).</summary>
    public int ShipArmWear
        => (Character.ShipRam.Length > 0 && DurabilityMax(Character.ShipRam) > 0 ? DurabilityMax(Character.ShipRam) - ArmDurability(Character.ShipRam, true) : 0)
           + (Character.ShipHook.Length > 0 && DurabilityMax(Character.ShipHook) > 0 ? DurabilityMax(Character.ShipHook) - ArmDurability(Character.ShipHook, false) : 0)
           + (Character.ShipThrower.Length > 0 && DurabilityMax(Character.ShipThrower) > 0 ? DurabilityMax(Character.ShipThrower) - ArmDurability(Character.ShipThrower, ThrowerSlot) : 0)
           + ShipArmourWear;

    private int ArmWear(bool ram) => ArmWear(ram ? RamItemSlot : HookSlot);

    /// <summary>Wear of the ship arm in a cell: 2 the ram, 6 the grappling hook, 7 the thrower (SHIP-14).</summary>
    private int ArmWear(int cell) => cell switch
    {
        RamItemSlot => Character.ShipRamWear,
        ThrowerSlot => Character.ShipThrowerWear,
        _ => Character.ShipHookWear,
    };

    private string ArmName(int cell) => cell switch
    {
        RamItemSlot => Character.ShipRam,
        ThrowerSlot => Character.ShipThrower,
        _ => Character.ShipHook,
    };

    private void SetArmName(int cell, string name)
    {
        if (cell == RamItemSlot) Character.ShipRam = name;
        else if (cell == ThrowerSlot) Character.ShipThrower = name;
        else Character.ShipHook = name;
    }

    private void SetArmWear(int cell, int wear)
    {
        if (cell == RamItemSlot) Character.ShipRamWear = Math.Max(0, wear);
        else if (cell == ThrowerSlot) Character.ShipThrowerWear = Math.Max(0, wear);
        else Character.ShipHookWear = Math.Max(0, wear);
    }

    /// <summary>The cell a ram (2), grappling hook (6) or thrower (7, SHIP-14) is fitted to.</summary>
    public static int ArmSlotOf(string name)
        => ItemCatalog.Text(name, "GoodsType") == RamGoodsType ? RamItemSlot : SeaWeapons.Thrower(name) != null ? ThrowerSlot : HookSlot;

    private static int ArmTypeOf(int cell) => cell == RamItemSlot ? RamArmType : ShipArmHook;

    /// <summary>"The X is fitted to your ship", and which one was taken off for it (SHIP-14: a hook no longer pushes a
    /// thrower out, but a second hook or a second thrower still takes the first one's place).</summary>
    private string FittedMessage(string name, string previous)
        => previous.Length > 0
            ? $"The {Context.Data.NameOf(name)} is fitted to your ship; the {Context.Data.NameOf(previous)} was taken off."
            : $"The {Context.Data.NameOf(name)} is fitted to your ship.";

    /// <summary>DFG of the fitted ram (true) or hook (false).</summary>
    public int ShipArmDurability(bool ram) => ArmDurability(ram ? Character.ShipRam : Character.ShipHook, ram);

    private void SetArmWear(bool ram, int wear) => SetArmWear(ram ? RamItemSlot : HookSlot, wear);

    /// <summary>DFG of the fitted ram or hook (0 for one without durability).</summary>
    private int ArmDurability(string name, bool ram) => ArmDurability(name, ram ? RamItemSlot : HookSlot);

    private int ArmDurability(string name, int cell)
    {
        int max = DurabilityMax(name);
        return max <= 0 ? 0 : Math.Clamp(max - ArmWear(cell), 0, max);
    }

    private bool CarriesCopy(string name)
        => Items.Values.Concat(Bags.Values.SelectMany(bag => bag.Values)).Any(stack => stack.Name == name);

    /// <summary>An unfitted ram or hook back to the bag, keeping its wear on the copy (callers make sure none is carried yet
    /// when it is worn, so the copy stands alone).</summary>
    private void ReturnArmToBag(string name, int wear)
    {
        // onto the ship's Equip page with its wear (Soldier96 2026-12-18 SHIP-09), the bag only when that page is full
        var aboard = new ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = 1, Wear = Math.Max(0, wear) };
        if (PlaceStack(ViewId.ShipEquip, aboard, "(unfitted onto the ship's Equip page)"))
        {
            RefreshDurability(ViewId.ShipEquip, ShipEquipSlotOf(aboard));
            RefreshLoad();
            return;
        }
        ReceiveIntoBag(name, Context.Data.PhotoOf(name), 1, "(unfitted from the ship)");
        if (wear <= 0) return;
        ItemStack? copy = Items.Values.Concat(Bags.Values.SelectMany(bag => bag.Values)).FirstOrDefault(stack => stack.Name == name && stack.Amount == 1);
        if (copy != null) copy.Wear = wear;
    }

    /// <summary>Restores the fitted ram and hook to full durability (paid with the shipyard's hull repair).</summary>
    private void RepairShipArms()
    {
        Character.ShipRamWear = 0;
        Character.ShipHookWear = 0;
        Character.ShipThrowerWear = 0;
        RepairShipArmour();
        SendShipArms();
    }

    /// <summary>Rams and grappling hooks the shipyard boss being talked to sells (view 18 of his shop).</summary>
    private IEnumerable<string> ShipArmsSoldHere()
        => Context.Data.Npcs.TryGetValue(TalkingTo, out NpcDefinition? npc) && npc.Shop != null
            ? npc.Shop.Values.SelectMany(list => list).Where(IsShipArm).Distinct()
            : [];

    /// <summary>The shipyard sells and fits a ram or hook in one go (the old one goes back to the bag).</summary>
    private void BuyShipArm(string name)
    {
        if (ShipArmRefusal(name, "fit") is { } refusal)
        {
            SystemMessage(refusal);
            return;
        }
        if (!PayShipyard(Context.Data.PriceOf(name))) return;
        int cell = ArmSlotOf(name);
        string previous = ArmName(cell);
        // The new one is at full durability; the old one goes to the bag with its wear (repaired first if a copy is carried).
        if (previous.Length > 0 && ArmWear(cell) > 0 && CarriesCopy(previous)) SetArmWear(cell, 0);
        if (previous.Length > 0) ReturnArmToBag(previous, ArmWear(cell));
        SetArmName(cell, name);
        SetArmWear(cell, 0);
        ShowShipArm(cell, name, ArmTypeOf(cell));
        SystemMessage(previous.Length > 0
            ? $"The shipyard fits the {Context.Data.NameOf(name)} to your ship; the {Context.Data.NameOf(previous)} was taken off."
            : $"The shipyard fits the {Context.Data.NameOf(name)} to your ship.");
        if (cell == ThrowerSlot) OfferThrowerShortcut();
        Save();
        PurchaseSound();
        Log.Info(Tag, $"{Name} buys and fits {name}");
    }

    private void ShowShipArm(int slot, string name, int armType)
    {
        if (name.Length == 0) return;
        var item = new PropertyBag
        {
            ["Name"] = name,
            ["Index"] = slot,
            ["Amount"] = 1,
            ["Photo"] = Context.Data.PhotoOf(name),
            ["Kind"] = 0,
            ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
            ["ShipArmType"] = armType,
        };
        ItemCatalog.Extend(item, name);
        int max = DurabilityMax(name);
        if (max > 0)
        {
            int now = ArmDurability(name, slot);
            item["DFG"] = now;
            item["DFGMax"] = max;
            item["DFGAlert"] = 100 * now <= max * Yard.Rules.WearAlertPercent ? 1 : 0;
        }
        Send(ViewPackets.AddItem(SeaPackets.ShipEquipmentView, slot, SeaPackets.Known(item)), "(ship arm)");
    }

    private void SendShipArms()
    {
        MoveThrowerToItsCell();
        ShowShipArm(RamItemSlot, Character.ShipRam, RamArmType);
        ShowShipArm(HookSlot, Character.ShipHook, ShipArmHook);
        ShowShipArm(ThrowerSlot, Character.ShipThrower, ShipArmHook);
        ShowShipNet();
        SendShipFittings();
    }

    // ---------------------------------------------------------------- broadsides at players

    /// <summary>
    /// The other captain this ship keeps firing at (Sea Battle Arena, duel, guild war, PK). Soldier96 2026-12-18 SEA-06: a
    /// click on an enemy player's ship fired one broadside at most (none when he was not abeam: "the target is outside the
    /// firing arc"), and the auto fire only ever looked for NPC ships, so in the arena "i cant attack at all". A click now
    /// works as on an NPC ship: the ship keeps firing whenever a loaded battery bears and turns to bring one to bear until
    /// the player steers himself; the auto fire toggle also fires on enemy captains in the arcs.
    /// </summary>
    private ClientSession? _seaAutoFirePlayer;

    /// <summary>The captain this ship keeps firing at (null when none).</summary>
    public ClientSession? SeaAutoFirePlayer => _seaAutoFirePlayer;

    private void StartPlayerSeaFire(ClientSession target)
    {
        // idempotent, as on NPC ships: the client's own auto fire clicks the target again and again
        if (_seaAutoFirePlayer == target) return;
        _seaAutoFire = 0;
        _seaAutoFirePlayer = target;
        SeaTarget = target.ObjectId;
        _seaAutoSteer = true;
        _seaSteeredAt = 0;
        FirePlayerBroadside(target);
    }

    /// <summary>The combat clock's turn for the captain under fire (ClientSession.TickSeaAutoFire).</summary>
    private void TickPlayerSeaFire()
    {
        if (_seaAutoFirePlayer is not { } target) return;
        if (!InWorld || !AtSea || SeaSunk || Mover == null || !SeaEnemyInReach(target) || !MayAttackPlayer(target, out _))
        {
            _seaAutoFirePlayer = null;
            return;
        }
        (float x, float z) = Mover.Now();
        (float tx, float tz) = target.Mover!.Now();
        if (SeaDistance(x, z, tx, tz) > CannonRange(ShipCannon) * 3f)
        {
            _seaAutoFirePlayer = null;
            return;
        }
        FirePlayerBroadside(target);
    }

    private bool SeaEnemyInReach(ClientSession other)
        => other != this && other.InWorld && other.AtSea && !other.SeaSunk && other.Mover != null && other.Scene == Scene && other.Copy == Copy;

    /// <summary>An enemy captain for the auto fire toggle: the one under fire, an arena opponent, a guild-war enemy, or one
    /// firing at this ship; always one the rules let this captain attack.</summary>
    private bool IsAutoFirePlayerEnemy(ClientSession other)
        => SeaEnemyInReach(other)
            && (other == _seaAutoFirePlayer || other.SeaTarget == ObjectId || other.SeaAutoFirePlayer == this
                || ArenaDirectory.Of(Context).Opponents(this, other) || AtWarWith(other))
            && MayAttackPlayer(other, out _);

    /// <summary>The ship the grappling hook takes when none is targeted: the nearest within a generous reach (the hook's own
    /// reach is checked after) that may be boarded, a ship named by an open Board step of this captain first.</summary>
    private SeaNpcState? NearestBoardable()
    {
        if (Mover == null) return null;
        (float x, float z) = Mover.Now();
        List<string> wanted = OpenBattleTargets().ToList();
        float around = Pvp.GrappleReach * 3f;
        return Sea.InScene(Scene, Copy)
            .Where(ship => !ship.Dead && !ship.Gone && SeaDistance(x, z, ship.Position.X, ship.Position.Z) <= around && Boarding.Refusal(this, ship) == null)
            .OrderByDescending(ship => wanted.Any(name => QuestNames.Matches(name, ship.Definition.Name)))
            .ThenBy(ship => SeaDistance(x, z, ship.Position.X, ship.Position.Z))
            .FirstOrDefault();
    }

    private (float X, float Z)? SeaTargetPosition(int objectId, out SeaNpcState? npc, out ClientSession? player)
    {
        npc = Sea.FindFor(this, objectId);
        player = null;
        if (npc is { Dead: false, Gone: false }) return npc.Position;
        npc = null;
        player = Context.World.Sessions.FirstOrDefault(other => other.ObjectId == objectId && other.Scene == Scene && other.Copy == Copy && other.AtSea && other.InWorld && other != this);
        if (player?.Mover == null || player.SeaSunk) return null;
        return player.Mover.Now();
    }

    private void FirePlayerBroadside(ClientSession target)
    {
        EnsureShipState();
        if (Mover == null || target.Mover == null || SeaSunk) return;
        SeaTarget = target.ObjectId;
        ShipRules rules = Sea.Data.Rules;
        (float x, float z) = Mover.Now();
        (float tx, float tz) = target.Mover.Now();
        float distance = SeaDistance(x, z, tx, tz);
        double relative = RelativeBearing(Mover.HeadingNow(), tx - x, tz - z);
        int side = relative >= 0 ? 1 : 0;
        long now = SeaWorld.Now;
        if (now < _seaReadyAt[side] || !GunsManned() || FiringEndsFullSpeed()) return;
        CannonDefinition cannon = SideCannon(side);
        int cannons = side == 0 ? Character.CannonsLeft : Character.CannonsRight;
        string ammunitionName = side == 0 ? Character.AmmunitionLeft : Character.AmmunitionRight;
        int stock = Character.Ammunition!.GetValueOrDefault(ammunitionName);
        if (cannons <= 0)
        {
            if ((side == 0 ? Character.CannonsRight : Character.CannonsLeft) <= 0)
            {
                SeaNotice("Your ship carries no cannons. The shipyard sells and mounts them.");
                return;
            }
            BringBatteryToBear(1 - side, x, z, tx, tz);
            SeaNotice($"Your {(side == 0 ? "port" : "starboard")} battery is empty: turning to bring the {(side == 0 ? "starboard" : "port")} guns to bear.");
            return;
        }
        if (stock <= 0) { SeaNotice("You are out of cannonballs."); return; }
        if (distance >= CannonRange(cannon)) { SeaNotice("The target is out of range."); return; }
        if (!Sea.CannonPathClear(Scene, x, z, tx, tz, cannon)) { SeaNotice("Land is in the way of your guns."); return; }
        if (!CombatRules.InFiringArc(relative, side, CannonFireAngle(cannon), rules.FireArcSlackDegrees))
        {
            if (target == _seaAutoFirePlayer && SteerBatteryToBear(side, x, z, tx, tz))
                SeaNotice($"Turning to bring the {(side == 0 ? "port" : "starboard")} battery to bear.");
            else
                SeaNotice($"The target is outside the firing arc of your {(side == 0 ? "port" : "starboard")} battery.");
            return;
        }
        AmmunitionDefinition ammunition = Sea.Data.FindAmmunition(ammunitionName) ?? Sea.Data.DefaultAmmunition;
        int balls = Math.Min(cannons, stock);
        int chance = target.HitPercentAgainstMe(CannonAccuracy(rules));
        int hits = CombatRules.SeaHits(balls, chance);
        // Reserving Cannon Hit spends itself on this broadside (ClientSession.SeaRouteStunts.cs)
        VolleyDamage damage = CombatRules.Volley(hits, cannon.Attack, ammunition, target.ArmourHullReduction, target.ArmourSailReduction,
            (SeaStance == SeaStanceGuard ? rules.GuardDamagePercent : 100) * SpendReservedVolley() / 100);
        // Loading Training and Fusillade shorten the reload in PvP as against NPC ships (ClientSession.SeaCombat.cs)
        int reload = (int)(Math.Max(0.5f, cannon.ReloadSeconds) * 1000 * Math.Max(25, 100 + BuffEffect("CannonReloadPercent")) / 100);
        _seaReadyAt[side] = now + reload;
        Character.Ammunition![ammunitionName] = stock - balls;
        RefreshAmmunition(ammunitionName);
        float scatter = rules.BroadsideScatter;
        int seed = Random.Shared.Next(1, 30000);
        Send(SeaPackets.Broadside(ProtocolConstants.SelfObjectId, target.ObjectId, side, ammunition.ShellType, balls, tx, tz, scatter, cannon.BallSpeed, seed), "(broadside)");
        ToOthers(SeaPackets.Broadside(ObjectId, target.ObjectId, side, ammunition.ShellType, balls, tx, tz, scatter, cannon.BallSpeed, seed), $"({Name} fires a broadside)");
        Send(SeaPackets.CannonReload(side, reload), "(reload)");
        target.MarkAttacked();
        target.NoticeSeaAttacker(this);
        Log.Debug(Tag, $"{Name} fires {balls} x {ammunitionName} at {target.Name}: {hits} hit(s)");
        int scene = Scene;
        Sea.Later(Sea.FlightSeconds(cannon, distance), () =>
        {
            if (!target.InWorld || target.Scene != scene || target.Copy != Copy || !target.AtSea || target.SeaSunk) return;
            int counted = Math.Min(damage.Hull, target.ShipHull) + Math.Min(damage.Sail, target.ShipSail);
            if (InWorld && hits > 0) GainSkillExperience("SKILL_SEABATTLE", (long)counted * Rule.Skills.SeaBattleExperiencePerDamage);
            target.TakeShipDamage(this, ammunition.ShellType, balls, hits, damage.Hull, damage.Sail, damage.Sailors, x, z);
            if (hits > 0 && target.InWorld && target.AtSea && !target.SeaSunk) AmmunitionAccidents(ammunition, null, target);
        });
    }

    private void NoticeSeaAttacker(ClientSession attacker)
    {
        if (PvpNoticeDue(attacker)) SystemMessage($"{attacker.Name} attacks your ship!", SystemMessageKind.System);
    }

    /// <summary>Damage from another player's ship; sinking counts as a kill by that player. The armour wears by the hull
    /// damage of every blow (broadside, ram, mine, thrower fire), not by a boarding party (<paramref name="wearsArmour"/>).</summary>
    public void TakeShipDamage(ClientSession attacker, int shellType, int balls, int hits, int hull, int sail, int sailors, float fromX, float fromZ,
        bool wearsArmour = true)
    {
        if (!AtSea || SeaSunk) return;
        string text = hits > 0 ? $"-{hull}" : "Miss";
        if (balls > 0)
        {
            float fraction = SeaPackets.HitChance(hits, balls);
            Send(SeaPackets.Volley(ProtocolConstants.SelfObjectId, shellType, balls, fraction, fromX, fromZ, text), "(volley lands)");
            ToOthersHit(SeaPackets.Volley(ObjectId, shellType, balls, fraction, fromX, fromZ, text), SeaPackets.Volley(ObjectId, shellType, balls, fraction, fromX, fromZ), attacker, $"(volley lands on {Name})");
        }
        if (hits <= 0) return;
        ArenaDirectory.Of(Context).Damage(attacker, this, hull + sail + sailors);
        if (wearsArmour) WearArmour(hull);
        if (!HarmShip(hull, sail, sailors, boarding: false)) return;
        if (ArenaDirectory.Of(Context).KnockOut(attacker, this)) return;
        attacker.OnPlayerKilled(this, atSea: true);
        Character.PlayerDeaths++;
        LoseShip($"ship of {attacker.Name}", pvp: true);
    }

    // ---------------------------------------------------------------- ramming and grappling

    private bool RamStunt(int level)
    {
        if (Mover == null) return false;
        if (SeaTargetPosition(SeaTarget, out SeaNpcState? npc, out ClientSession? player) is not { } at)
        {
            SystemMessage("Ramming needs a target: attack a ship first.");
            return false;
        }
        if (player != null && !MayAttackPlayer(player, out string reason))
        {
            if (reason.Length > 0) SystemMessage(reason, SystemMessageKind.Prompt);
            return false;
        }
        if (ShipArmStuntRefusal(Character.ShipRam, level, ram: true) is { } worn)
        {
            SystemMessage(worn);
            return false;
        }
        (float x, float z) = Mover.Now();
        float distance = SeaDistance(x, z, at.X, at.Z);
        float ramReach = Pvp.RamReach + HullContact(npc, player, x, z, at, Pvp.RamContactDistance) - Pvp.RamContactDistance;
        if (distance > ramReach)
        {
            SystemMessage($"You are too far away to ram ({distance:F0} units; ramming reaches {ramReach:F0}).");
            return false;
        }
        if (HelmHeld)
        {
            SystemMessage("Your crew is still at the last manoeuvre.");
            return false;
        }
        // the ship charges and strikes when the hulls meet (ClientSession.SeaRam.cs)
        StartRamCharge(level, npc, player);
        return true;
    }

    private bool GrappleStunt(int level)
    {
        if (Mover == null) return false;
        // SHIP-14: the thrower has its own cell (7) and bar action (UseShipThrower, ClientSession.SeaWeapons.cs). The Grappling
        // stunt throws when that action asked for it, or when no grappling hook is fitted beside the thrower.
        if (FittedThrower is { } thrower && (_throwerAsked || !GrapplingHookFitted)) return ThrowerStunt(thrower);
        // no ship chosen by a broadside: the hook goes for the nearest ship alongside that may be boarded, a ship a quest of his
        // asks to board first. A boarding quest must not need a broadside at the ship it wants taken whole (quest proof
        // 2026-12-26: one broadside sank the Merry Widow before the hook could fly).
        if (SeaTargetPosition(SeaTarget, out SeaNpcState? npc, out ClientSession? player) is not { } at)
        {
            if (NearestBoardable() is not { } near)
            {
                SystemMessage("Grappling needs a target: attack a ship first.");
                return false;
            }
            SeaTarget = near.Definition.Id;
            npc = near;
            at = near.Position;
        }
        if (player != null && !MayAttackPlayer(player, out string reason))
        {
            if (reason.Length > 0) SystemMessage(reason, SystemMessageKind.Prompt);
            return false;
        }
        if (ShipArmStuntRefusal(Character.ShipHook, level, ram: false) is { } worn)
        {
            SystemMessage(worn);
            return false;
        }
        (float x, float z) = Mover.Now();
        float distance = SeaDistance(x, z, at.X, at.Z);
        // Lengthens Pothook (route passive) and Powerful Cast (active, ClientSession.SeaRouteStunts.cs): +N % reach.
        float reach = Math.Max(Pvp.GrappleReach, ItemCatalog.Number(Character.ShipHook, "GrappleRange", 0)) * (100f + (float)RouteValue("WORK_USKILL_GGZY") + GrappleReachPercent) / 100f;
        // from rail to rail: large hulls lie further apart
        reach += HullContact(npc, player, x, z, at, Pvp.BoardAlongsideDistance) - Pvp.BoardAlongsideDistance;
        if (distance > reach)
        {
            SystemMessage($"The grappling hook cannot reach ({distance:F0} units; it reaches {reach:F0}).");
            return false;
        }
        if (Character.Sailors <= 0)
        {
            SystemMessage("You have no healthy sailors to board with.");
            return false;
        }
        if (HelmHeld)
        {
            SystemMessage("Your crew is still at the last manoeuvre.");
            return false;
        }
        string enemy = npc != null ? npc.Definition.Name : player!.ShipName;
        // one boarding per ship at a time: a ship already hooked (or a captain on a deck) is refused, no SP spent
        if (Boarding.EncounterOf(this) != null || npc != null && Boarding.Holds(npc) || player != null && Boarding.EncounterOf(player) != null)
        {
            SystemMessage($"The {enemy} is already locked in a boarding.");
            return false;
        }
        // the success roll (US_HOOK "determines ... their success rate"): Protective Netting on the enemy against Powerful Cast
        if (!CombatRules.Chance(GrappleSuccessPercent(player?.GrappleResist ?? 0)))
        {
            SystemMessage($"Your grappling hooks slip off the {enemy}'s netting.", SystemMessageKind.Prompt);
            player?.SystemMessage($"The {ShipName}'s grappling hooks slip off your netting.", SystemMessageKind.Prompt);
            // an attempted throw that missed: the stunt is spent (SP, cooldown) but nothing is hauled, worn or boarded; told to
            // both captains as its own outcome (SeaEvent GrappleMiss), apart from a refusal (no SP) and an attachment (Grapple)
            int targetId = npc != null ? npc.Definition.Id : player!.ObjectId;
            SeaEvent(targetId, "GrappleMiss", 1);
            player?.SeaEvent(ObjectId, "GrappleMiss", 0);
            Log.Info(Tag, $"{Name}'s grappling hooks miss {enemy}");
            return true;
        }
        SystemMessage($"Grappling hooks fly: you board the {enemy}!", SystemMessageKind.System);
        // the boarding fight in which Urgent Repair may be used, on both ships (ClientSession.ProfessionStunts)
        MarkBoardingFight();
        player?.MarkBoardingFight();
        // the ships are hauled together first; the crews fight once they lie alongside (ClientSession.SeaRam.cs)
        StartGrapple(level, npc, player, enemy);
        return true;
    }

    /// <summary>The boarding fight once the grappled ships lie alongside: rounds in which both crews lose sailors.</summary>
    private void Board(int level, SeaNpcState? npc, ClientSession? player, string enemy, float x, float z)
    {
        int mine = Character.Sailors, theirs = npc != null ? npc.Sailors : player!.Character.Sailors;
        // Raid (+N % attack) and Tough Defense (-N % losses) of both captains [route passives].
        double myPower = (100 + 5 * SkillLevel("SKILL_SEABATTLE") + 10 * level) * BoardingAttackPercent / 100.0;
        double theirPower = npc != null ? 100 + 10 * npc.Definition.Level : (100 + 5 * player!.SkillLevel("SKILL_SEABATTLE")) * player.BoardingAttackPercent / 100.0;
        int theirTaken = player?.BoardingTakenPercent ?? 100;
        int lostMine = 0, lostTheirs = 0;
        for (int round = 0; round < Math.Max(1, Pvp.BoardingRounds) && mine > 0 && theirs > 0; round++)
        {
            int hitThem = Math.Max(1, (int)Math.Round(mine * myPower / 100.0 * (0.15 + Random.Shared.NextDouble() * 0.15) * theirTaken / 100.0));
            int hitMe = Math.Max(0, (int)Math.Round(theirs * theirPower / 100.0 * (0.10 + Random.Shared.NextDouble() * 0.15) * BoardingTakenPercent / 100.0));
            hitThem = Math.Min(hitThem, theirs);
            hitMe = Math.Min(hitMe, mine);
            theirs -= hitThem;
            mine -= hitMe;
            lostTheirs += hitThem;
            lostMine += hitMe;
        }
        if (lostMine > 0) SetSailors(Character.Sailors - lostMine, Character.SailorsWounded + lostMine);
        WearShipArm(ram: false, Pvp.HookWearPerBoarding);
        // the calculated boarding (deck fights off): a crew beaten to the last man counts as its captain beaten, so the
        // captain journal tasks (quest 760) stay playable without the deck
        if (npc != null && theirs <= 0) OnShipCaptainDefeated(Boarding.CaptainName(npc.Definition));
        GainSkillExperience("SKILL_SEABATTLE", (long)(lostTheirs * 20 + 50) * Rule.Skills.SeaBattleExperiencePerDamage);
        SystemMessage($"Boarding: {lostTheirs} of their sailors down, {lostMine} of yours wounded{(theirs <= 0 ? ". The enemy crew is beaten!" : "; the grapple breaks.")}");
        Log.Info(Tag, $"{Name} boards {enemy}: they lose {lostTheirs}, we lose {lostMine}{(theirs <= 0 ? " (captured)" : "")}");
        if (npc != null)
        {
            Sea.Provoke(npc, this);
            ApplySeaNpcDamage(npc, theirs <= 0 ? npc.Hull : 0, 0, lostTheirs, finishing: true);
        }
        else
        {
            player!.MarkAttacked();
            player.SystemMessage($"{Name} boards your ship! {lostTheirs} of your sailors are wounded.", SystemMessageKind.System);
            player.TakeShipDamage(this, 0, 0, 1, theirs <= 0 ? player.ShipHull : 0, 0, lostTheirs, x, z, wearsArmour: false);
        }
    }
}