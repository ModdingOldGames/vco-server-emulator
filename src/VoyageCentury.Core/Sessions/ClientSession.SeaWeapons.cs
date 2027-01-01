using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Special ammunition accidents, splash, Potshot, sea mines and throwers (docs/sea-combat.md "Mines, throwers, special
/// ammunition") with the route passives that change them: Canister / Chain Canister / Armour Piercing Ball Knowledge (accident
/// chance +N %, stacks = level), Splash Attack (explosion radius +N), Aim (Potshot while moving), Greek Fire (Fire Thrower
/// damage +N %), Waterproof Cabin (mine damage taken -N %), Rapidly Lay Mines (lay interval -N s), Enhanced Water Mines (mine
/// damage +N %), Shock Wave (mine radius +N %).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Share of a volley the ships beside its target take inside the splash radius [server].</summary>
    public const int SplashPercent = 50;

    /// <summary>Iron Wall (work stunt TB): mine and ram damage taken -15 % a level while its buff runs (stunt tree text).</summary>
    public const int IronWallPercentPerLevel = 15;

    private long _mineReadyAt;
    private long _potshotUntil;
    private int _potshotLevel;

    // ---------------------------------------------------------------- special ammunition

    /// <summary>
    /// A volley of special ammunition that hit may cause its accidents: base AccidentPercent, +N (the ball's knowledge passive
    /// level x 10, "abnormality ratio +10 %..+50 %"), stacks = the passive level (Minor .. Severe), at least one.
    /// </summary>
    public int AccidentChance(AmmunitionDefinition ammunition)
        => ammunition.Accidents.Count == 0 ? 0 : Math.Clamp(ammunition.AccidentPercent + (int)RouteValue(ammunition.AccidentStunt) + Math.Max(0, BuffEffect(AccidentStat)), 0, 100);

    public int AccidentStacks(AmmunitionDefinition ammunition) => Math.Max(1, WorkStuntLevel(ammunition.AccidentStunt));

    /// <summary>Last accident this captain caused (tests).</summary>
    public string LastAccident { get; private set; } = "";

    public void AmmunitionAccidents(AmmunitionDefinition ammunition, SeaNpcState? ship, ClientSession? player)
    {
        if (!CombatRules.Chance(AccidentChance(ammunition))) return;
        int stacks = AccidentStacks(ammunition);
        foreach (string key in ammunition.Accidents)
        {
            LastAccident = key;
            if (ship != null) Sea.AddAccident(ship, key, stacks, SeaAccident.Seconds, this);
            else if (player != null)
            {
                for (int i = 0; i < Math.Min(stacks, MaxBuffStacks); i++) player.ApplyBuff(key, SeaAccident.Seconds, "ammunition of " + Name, stack: true, byPlayer: true);
                foreach (ClientSession sailor in Sea.Sailors(Scene, Copy))
                    sailor.SeaEvent(sailor == player ? ProtocolConstants.SelfObjectId : player.ObjectId, "Accident", key, player.BuffStacks(key), SeaAccident.Seconds);
            }
        }
    }

    /// <summary>Last accident an NPC ship's ball caused on this captain's ship (tests).</summary>
    public string LastAccidentTaken { get; private set; } = "";

    /// <summary>
    /// NPC ships that fire special balls (seacombat.json ranks: Armour Piercing, Quality AP) cause that ball's accidents on the
    /// player's ship as a player's volley does on theirs: the ball's base chance, one stack, 10 s [server]; Damage Control (the
    /// sea debuff resistance) may shrug it off. The client shows them as the own ship's buffs (icons and effects).
    /// </summary>
    public void SeaNpcAccidents(AmmunitionDefinition ammunition, SeaNpcDefinition ship)
    {
        if (ammunition.Accidents.Count == 0 || !AtSea || SeaSunk || !CombatRules.Chance(Math.Clamp(ammunition.AccidentPercent, 0, 100))) return;
        if (CombatRules.Chance(Math.Clamp(BuffEffect("SeaDebuffResistPercent"), 0, 100))) return;
        foreach (string key in ammunition.Accidents)
        {
            LastAccidentTaken = key;
            ApplyBuff(key, SeaAccident.Seconds, ship.Name, stack: true);
            foreach (ClientSession sailor in Sea.Sailors(Scene, Copy))
                sailor.SeaEvent(sailor == this ? ProtocolConstants.SelfObjectId : ObjectId, "Accident", key, BuffStacks(key), SeaAccident.Seconds);
        }
    }

    /// <summary>A second of an accident on the own ship (TickBuffs): Ignite, Chaos and Leak buffs hurt the ship [client text].</summary>
    private void SeaAccidentTick(string key, int stacks)
    {
        (int h, int s, int c) = SeaAccident.PerSecond(key);
        if (h + s + c == 0 || !AtSea || SeaSunk) return;
        float scale = SeaAccident.Scale(ShipHullMax);
        int hull = h == 0 ? 0 : Math.Max(1, (int)Math.Round(h * stacks * scale));
        int sail = s == 0 ? 0 : Math.Max(1, (int)Math.Round(s * stacks * scale));
        int sailors = c == 0 ? 0 : Math.Max(1, (int)Math.Round(c * stacks * scale));
        // the fire a thrower or a fire shot started burns the plates too; a leak is water below them
        if (key != SeaAccident.Leak) WearArmour(hull);
        if (HarmShip(hull, sail, sailors, boarding: false)) LoseShip(key == SeaAccident.Leak ? "leak" : "fire");
    }

    // ---------------------------------------------------------------- splash and Potshot

    /// <summary>Splash Attack: the cannon's explosion radius (the passive's metres, read as scene units) [server: no radius without it].</summary>
    public float SplashRadius => (float)RouteValue("WORK_USKILL_JS");

    public void Splash(SeaNpcState target, VolleyDamage damage, List<ClientSession> watchers)
    {
        float radius = SplashRadius;
        if (radius <= 0 || damage.Hull + damage.Sail <= 0) return;
        (float x, float z) = target.Position;
        foreach (ClientSession session in watchers) session.SeaEvent(target.Definition.Id, "Splash", x, z, radius);
        foreach (SeaNpcState other in Sea.ShipsNear(target.Definition.Scene, target.Definition.Copy, x, z, radius, target))
        {
            if (HoldsFire(other) || !SiegeDirectory.Of(Context).MayAttack(this, other, out _)) continue;
            Sea.Provoke(other, this);
            DamageSeaNpc(other, damage.Hull * SplashPercent / 100, damage.Sail * SplashPercent / 100, damage.Sailors * SplashPercent / 100,
                $"-{damage.Hull * SplashPercent / 100}", watchers);
        }
    }

    public bool PotshotActive => _potshotUntil > GameClock.TickCount64;

    /// <summary>The ship is under way (its mover has not reached the last ordered point).</summary>
    public bool ShipMoving
    {
        get
        {
            if (Mover == null) return false;
            if (RouteLegsLeft > 0) return true;
            (float x, float z) = Mover.Now();
            return MathF.Abs(x - Mover.DestinationX) > 0.05f || MathF.Abs(z - Mover.DestinationZ) > 0.05f;
        }
    }

    /// <summary>Aim (route passive): Potshot may be used, and goes on, while the ship moves.</summary>
    public bool PotshotWhileMoving => WorkStuntLevel("WORK_USKILL_MZJ") > 0;

    private string? PotshotRefusal() => ShipMoving && !PotshotWhileMoving ? "Potshot can only be used while your ship is not moving." : null;

    private void StartPotshot(WorkStunt stunt, int level)
    {
        _potshotLevel = level;
        _potshotUntil = GameClock.TickCount64 + Math.Max(1, stunt.DurationSeconds > 0 ? stunt.DurationSeconds : 20) * 1000L;
    }

    /// <summary>A move ends Potshot unless Aim is learned.</summary>
    private void PotshotMoved()
    {
        if (!PotshotActive || PotshotWhileMoving) return;
        _potshotUntil = 0;
        SystemMessage("Your ship moved: Potshot ends.", SystemMessageKind.Prompt);
    }

    /// <summary>Potshot: each broadside also hits up to 7 more ships within cannon range for 30-70 % (the stunt's level line).</summary>
    public void PotshotVolleys(SeaNpcState target, VolleyDamage damage, float x, float z, float range)
    {
        if (!PotshotActive || damage.Hull + damage.Sail <= 0) return;
        double percent = WorkStuntCatalog.Find("WORK_USKILL_LS")?.ValueAt(_potshotLevel) ?? 30;
        foreach (SeaNpcState other in Sea.ShipsNear(Scene, Copy, x, z, range, target).OrderBy(s => SeaDistance(x, z, s.X, s.Z)).Take(PotshotTargets - 1))
        {
            if (HoldsFire(other) || !SiegeDirectory.Of(Context).MayAttack(this, other, out _)) continue;
            Sea.Provoke(other, this);
            int hull = (int)Math.Round(damage.Hull * percent / 100), sail = (int)Math.Round(damage.Sail * percent / 100);
            DamageSeaNpc(other, hull, sail, (int)Math.Round(damage.Sailors * percent / 100), $"-{hull}");
        }
    }

    /// <summary>Potshot "fires at 8 targets simultaneously" (stunt text).</summary>
    public const int PotshotTargets = 8;

    /// <summary>Damage to an NPC ship from a mine, a burn, a splash: the number floats over her, then ApplySeaNpcDamage.</summary>
    public void DamageSeaNpc(SeaNpcState ship, int hull, int sail, int sailors, string text, List<ClientSession>? watchers = null)
    {
        if (ship.Dead || hull + sail + sailors <= 0) return;
        watchers ??= Sea.Sailors(ship.Definition).ToList();
        (float x, float z) = ship.Position;
        byte[] number = SeaPackets.Volley(ship.Definition.Id, 1, 1, 1f, x, z, text, 0xff8000);
        byte[] plain = SeaPackets.Volley(ship.Definition.Id, 1, 1, 1f, x, z);
        foreach (ClientSession session in watchers) session.Send(session == this ? number : plain, "(sea damage)");
        ApplySeaNpcDamage(ship, hull, sail, sailors, watchers);
    }

    // ---------------------------------------------------------------- mines

    public int MineLayInterval => Math.Max(1, SeaWeapons.LayIntervalSeconds - (int)RouteValue("WORK_USKILL_KSBL"));

    /// <summary>Enhanced Water Mines: +50 / 100 / 150 %; Mine Damage (TorpedoAT, BBO 203: +1 % a point) where a buff gives it.</summary>
    public int MineDamage(MineDefinition mine)
        => (int)Math.Round(mine.Damage * (100 + RouteValue("WORK_USKILL_QHSL") + MineAttackRating) / 100.0);

    /// <summary>Mine Damage rating (BBO 203 ship panel TorpedoAT, loading tip 23: one point = +1 % mine damage). Nothing in
    /// the 0.70 data grants it (no TorpedoAT / AddTorpedoAT key in the 0.70 client): 0 unless a buff adds "TorpedoAT".</summary>
    public int MineAttackRating => Math.Max(0, BuffEffect("TorpedoAT"));

    /// <summary>Mine Defense rating (BBO 203 TorpedoDF; its conversion is unknown: read as -1 % mine damage taken a point
    /// [estimate]). 0 in 0.70 content, like TorpedoAT.</summary>
    public int MineDefenseRating => Math.Max(0, BuffEffect("TorpedoDF"));

    /// <summary>Shock Wave: +10 / 30 / 50 %.</summary>
    public float MineRadius(MineDefinition mine) => mine.Radius * (float)(100 + RouteValue("WORK_USKILL_CJB")) / 100f;

    /// <summary>Mine damage this ship takes: Waterproof Cabin -N %, Iron Wall -15 % a stunt level while it runs, Mine Defense.</summary>
    public int MineTaken(int damage)
    {
        double percent = 100 - RouteValue("WORK_USKILL_SMC") - IronWallPercentPerLevel * IronWallLevel - MineDefenseRating;
        return Math.Max(0, (int)Math.Round(damage * Math.Max(0, percent) / 100.0));
    }

    /// <summary>Why this ship cannot lay the mine (null: it can): a merchant ship (ShipDefinition.Kind 1) of the mine's level.</summary>
    public string? MineRefusal(MineDefinition mine)
    {
        if (ShipTier == 0) return mine.Level <= 1 ? null : $"The {Context.Data.NameOf(mine.Key)} needs a level-{mine.Level} merchant ship.";
        if (ActiveShipType.Kind != 1) return $"Mines are merchant-ship equipment: the {Context.Data.NameOf(mine.Key)} needs a level-{mine.Level} merchant ship.";
        return ShipTier < mine.Level ? $"The {Context.Data.NameOf(mine.Key)} needs a level-{mine.Level} merchant ship." : null;
    }

    /// <summary>The placement test of BBO 203 DPutSeaBomb (GameProj 0xED8E6): inside when dx² + dz² &lt; reach², so a point
    /// exactly on the boundary is out.</summary>
    public static bool MineInReach(float dx, float dz, float reach) => dx * dx + dz * dz < reach * reach;

    /// <summary>How far from the ship a mine may be placed (seanpcs.json Rules.MineReach) [server].</summary>
    public float MineReach => Math.Max(1f, Sea.Data.Rules.MineReach);

    /// <summary>The mine the aiming disc is out for: its key and whether it comes from the mine cell (else from the bag).</summary>
    private string _mineAimKey = "";
    private bool _mineAimFromCell;

    /// <summary>The mine kind the last "scShowBombArea" was sent for ("" when none).</summary>
    public string MineAimKey => _mineAimKey;

    /// <summary>Why no mine can be laid now (null: one can), before the point is known.</summary>
    private string? MineLayRefusal(MineDefinition mine)
    {
        if (!AtSea || OnOcean || Mover == null) return "Mines can only be laid in offshore waters.";
        if (SeaSunk) return "Your ship is sinking.";
        // WikiHouse ShipItem/Mine (2007): "Level N Merchant ship" - mines are merchant-ship equipment [research high]; the
        // class-less novice boat (tier 0) may lay the level-1 mines [server].
        if (MineRefusal(mine) is { } refusal) return refusal;
        long now = GameClock.TickCount64;
        if (now < _mineReadyAt) return $"The crew is still readying the next mine ({Math.Ceiling((_mineReadyAt - now) / 1000.0)} s).";
        return null;
    }

    /// <summary>
    /// "SetupTorpedo" (0.70 wn_3dwnd / UILogic_Main command of the ship window's S/Torpedo cell; BBO 203 the same, then the
    /// server's "scShowBombArea reach" puts the client into aiming mode, README "Mine targeting"): a right-click on the mine
    /// cell, a mine used from the bag, or the command. The client shows the green placement disc under the cursor while the
    /// point is within reach; a left click sends "csPutDownBomb x z" (PutDownMine), a right click cancels.
    /// </summary>
    public bool BeginMineAim(string? key = null, bool fromCell = true)
    {
        if (key == null)
        {
            // the command alone: the mine cell's mines, else the first mine in the bag
            if (Character.ShipMine is { } loaded) (key, fromCell) = (loaded.Name, true);
            else if (Items.Values.FirstOrDefault(stack => SeaWeapons.Mine(stack.Name) != null) is { } carried) (key, fromCell) = (carried.Name, false);
            else
            {
                SystemMessage("Your ship carries no mines: the shipyard sells them and loads them into the mine cell.");
                return true;
            }
        }
        if (SeaWeapons.Mine(key) is not { } mine) return false;
        if (MineLayRefusal(mine) is { } refusal)
        {
            SystemMessage(refusal, SystemMessageKind.Prompt);
            return true;
        }
        _mineAimKey = key;
        _mineAimFromCell = fromCell;
        Send(ChatPackets.Script(0, "scShowBombArea " + MineReach.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)), "(mine aim)");
        return true;
    }

    /// <summary>Using a mine from the bag at sea starts the aiming (BeginMineAim) for that mine.</summary>
    private bool TryLayMine(int index, ItemStack item)
    {
        if (SeaWeapons.Mine(item.Name) == null) return false;
        return BeginMineAim(item.Name, fromCell: false);
    }

    /// <summary>
    /// "csPutDownBomb x z" (BBO 203 wn_3dwnd 0xEDE71 "csPutDownBomb %f %f"): lays the aimed mine at the point. The point must
    /// be strictly within reach of the ship ((dx² + dz²) &lt; reach²: a point exactly on the boundary is refused, as the client's
    /// disc hides there) and the water between clear of land. One mine is taken from the mine cell (or the bag) and the lay
    /// interval starts. Without a prior "SetupTorpedo" the mine cell's mines are laid. Returns the refusal, or null when laid.
    /// </summary>
    public string? PutDownMine(float x, float z)
    {
        string key = _mineAimKey;
        bool fromCell = _mineAimFromCell;
        if (key.Length == 0 && Character.ShipMine is { } cell) (key, fromCell) = (cell.Name, true);
        string? refusal = LayMineAt(key, fromCell, x, z);
        if (refusal != null) SystemMessage(refusal, SystemMessageKind.Prompt);
        return refusal;
    }

    private string? LayMineAt(string key, bool fromCell, float mx, float mz)
    {
        if (SeaWeapons.Mine(key) is not { } mine) return "Your ship carries no mines: the shipyard sells them and loads them into the mine cell.";
        int bagIndex = 0;
        if (fromCell)
        {
            if (Character.ShipMine is not { Amount: > 0 } loaded || loaded.Name != key) return $"The mine cell holds no {Context.Data.NameOf(key)}.";
        }
        else
        {
            bagIndex = Items.FirstOrDefault(pair => pair.Value.Name == key && pair.Value.Amount > 0).Key;
            if (bagIndex == 0) return $"You carry no {Context.Data.NameOf(key)}.";
        }
        if (MineLayRefusal(mine) is { } refusal) return refusal;
        if (!float.IsFinite(mx) || !float.IsFinite(mz)) return "The mine cannot be laid there.";
        (float x, float z) = Mover!.Now();
        float reach = MineReach;
        if (!MineInReach(mx - x, mz - z, reach)) return $"Too far: a mine can be laid within {reach:0} of your ship.";
        if (!Sea.CannonPathClear(Scene, x, z, mx, mz, ShipCannon)) return "Land is in the way: the mine cannot be laid there.";

        _mineReadyAt = GameClock.TickCount64 + MineLayInterval * 1000L;
        if (fromCell) TakeFromMineCell();
        else TakeFromBag(bagIndex, 1, "(mine laid)");
        if (fromCell ? Character.ShipMine == null : !Items.Values.Any(stack => stack.Name == key)) _mineAimKey = "";
        RefreshLoad();
        SeaMine laid = Sea.LayMine(Scene, Copy, mx, mz, mine, MineDamage(mine), MineRadius(mine), this, null);
        string label = Context.Data.NameOf(key);
        SystemMessage(mine.Contact
            ? $"You lay a {label}: it goes off when an enemy ship comes near."
            : laid.StuckTo != null || laid.StuckToPlayer != null
                ? $"Your {label} sticks to the {laid.StuckTo?.Definition.Name ?? laid.StuckToPlayer!.ShipName}: it goes off in {mine.FuseSeconds} seconds."
                : $"You lay a {label}: it goes off in {mine.FuseSeconds} seconds.");
        Save();
        Log.Info(Tag, $"{Name} lays {key} ({mine.Series} {mine.Level}) at ({mx:F1}, {mz:F1})");
        return null;
    }

    /// <summary>This captain's mine went off beside an NPC ship.</summary>
    public void MineHitsShip(SeaNpcState ship, SeaMine mine)
    {
        if (!SiegeDirectory.Of(Context).MayAttack(this, ship, out _)) return;
        Sea.Provoke(ship, this);
        DamageSeaNpc(ship, mine.Damage, 0, mine.Damage / 50, $"-{mine.Damage}");
    }

    /// <summary>A mine went off beside the own ship (another captain's in PvP, or a fleeing raider's).</summary>
    public void TakeMine(SeaMine mine)
    {
        if (!AtSea || SeaSunk || Mover == null) return;
        int hull = MineTaken(mine.Damage);
        int sailors = hull / 50;
        MarkAttacked();
        (float x, float z) = Mover.Now();
        SystemMessage($"A mine of {mine.OwnerName} explodes beside your ship (-{hull} hull).", SystemMessageKind.System);
        Send(SeaPackets.Volley(ProtocolConstants.SelfObjectId, 1, 1, 1f, x, z, $"-{hull}"), "(mine hit)");
        ToOthers(SeaPackets.Volley(ObjectId, 1, 1, 1f, x, z), $"(mine hits {Name})");
        if (mine.Owner is { } layer && layer != this)
        {
            TakeShipDamage(layer, 0, 0, 1, hull, 0, sailors, mine.X, mine.Z);
            return;
        }
        WearArmour(hull);
        if (HarmShip(hull, 0, sailors, boarding: false)) LoseShip(mine.OwnerName, mine.NpcOwner?.Definition.Id ?? 0);
    }

    // ---------------------------------------------------------------- throwers

    /// <summary>The thrower in the cell it shares with the grappling hook (6).</summary>
    public ThrowerDefinition? FittedThrower => SeaWeapons.Thrower(Character.ShipHook);

    /// <summary>A real grappling hook (not a thrower) in cell 6.</summary>
    public bool GrapplingHookFitted => Character.ShipHook.Length > 0 && SeaWeapons.Thrower(Character.ShipHook) == null;

    private bool _throwerAsked;

    /// <summary>
    /// The thrower's own action, the sea bar's Throw (ThrowerFunction) or a right-click on cell 6 at sea. It is the Grappling
    /// stunt's throw, with its level, SP and cooldown: a ship carries a thrower or a grappling hook, never both.
    /// </summary>
    public bool UseShipThrower()
    {
        if (FittedThrower == null)
        {
            SystemMessage("Your ship has no thrower fitted.");
            return true;
        }
        int row = Character.UniqueSkills.FindIndex(stunt => stunt.Key == "US_HOOK");
        if (row < 0)
        {
            SystemMessage($"You need the Grappling stunt to use the {Context.Data.NameOf(FittedThrower.Key)}.");
            return true;
        }
        _throwerAsked = true;
        try
        {
            UseUniqueSkill(row);
        }
        finally
        {
            _throwerAsked = false;
        }
        return true;
    }

    /// <summary>
    /// Versions 0.3.3 to 0.4.0 let a thrower lie in a cell of its own beside the grappling hook. They share one cell (Suspend.ini
    /// Other_000010519 "Only grappling is available. Only 1 equipment of the same type" [client]; Almanac 1.09 and BBO list throwers as grappling
    /// articles; owner 2027-01-01): in each ship of the fleet a thrower goes into the grappling cell when that is empty, else off the ship
    /// with its wear, onto the Equip page of the ship in use or into the warehouse, and the captain is told.
    /// </summary>
    private void RehomeThrowers()
    {
        bool changed = false;
        if (Character.ShipThrower is { Length: > 0 } fitted)
        {
            int wear = Character.ShipThrowerWear;
            (Character.ShipThrower, Character.ShipThrowerWear) = ("", 0);
            changed = true;
            if (Character.ShipHook.Length == 0)
            {
                (Character.ShipHook, Character.ShipHookWear) = (fitted, wear);
                ShowShipArm(HookSlot, fitted, ShipArmHook);
            }
            else StowThrower(fitted, wear);
        }
        foreach (ShipGear gear in (Character.Fleet ?? []).Select(ship => ship.Gear).OfType<ShipGear>().Where(gear => gear.Thrower is { Length: > 0 }))
        {
            (string thrower, int wear) = (gear.Thrower, gear.ThrowerWear);
            (gear.Thrower, gear.ThrowerWear) = ("", 0);
            changed = true;
            if (gear.Hook.Length == 0) (gear.Hook, gear.HookWear) = (thrower, wear);
            else StowThrower(thrower, wear);
        }
        if (changed) Save();
    }

    private void StowThrower(string name, int wear)
    {
        ItemStack piece = Piece(name, wear);
        bool aboard = HoldRefusal(name, 1, always: true) == null && !CarriesCopy(name) && PlaceStack(ViewId.ShipEquip, piece, "(thrower off the grappling cell)");
        if (aboard) RefreshDurability(ViewId.ShipEquip, ShipEquipSlotOf(piece));
        else WarehouseStore(piece, anySlot: true);
        SystemMessage(aboard
            ? $"A ship carries either a grappling hook or a thrower, in one slot. The {Context.Data.NameOf(name)} was taken off and put on your ship's Equip page."
            : $"A ship carries either a grappling hook or a thrower, in one slot. The {Context.Data.NameOf(name)} was taken off and put into your warehouse.", SystemMessageKind.Prompt);
        Log.Info(Tag, $"{Name}: {name} leaves the ship, the grappling cell is taken; aboard {aboard}");
    }

    private long _hookedUntil, _tracerUntil;
    private int _hookedPercent, _tracerPercent;

    /// <summary>Speed share a Mechanical Hook's catch leaves this ship (1 when free).</summary>
    public float HookedSpeedFactor => GameClock.TickCount64 < _hookedUntil ? (100 - _hookedPercent) / 100f : 1f;

    /// <summary>Cannon accuracy a Tracer Thrower's mark adds to this captain's guns (0 when none runs).</summary>
    public int TracerHitBonus => GameClock.TickCount64 < _tracerUntil ? _tracerPercent : 0;

    /// <summary>Cannon accuracy a smoke thrower's cloud takes from this captain's guns (0 when none hangs over his ship).</summary>
    public int SmokeHitPenalty => GameClock.TickCount64 < _smokeUntil ? _smokePercent : 0;

    private int _smokePercent;
    private long _smokeUntil;

    /// <summary>
    /// A smoke thrower's cloud over this ship: as against an NPC ship (SeaWorld.HitPenalty, the thrower's percent, 13 + 3 a
    /// level) it costs the cannons the thrower's percent for its seconds, less the figurehead's "Withstand smoke effects"; the
    /// Smoke state icon (BF2056) shows it. Before, a player took three Smoke stacks of -2 whatever the thrower's level
    /// (coordinator's decision 2026-12-26).
    /// </summary>
    public void TakeSmoke(ClientSession by, int percent, int seconds)
    {
        MarkAttacked();
        int taken = (int)Math.Round(Math.Max(0, percent) * (100 - SmokeResistPercent) / 100.0);
        if (taken <= 0) return;
        // the state icon's own stack (-2) counts toward the cloud's percent
        ApplyBuff(SeaAccident.Smoke, seconds, "smoke thrower of " + by.Name, stack: false, byPlayer: true);
        _smokePercent = Math.Max(SmokeHitPenalty, Math.Max(0, taken - 2));
        _smokeUntil = Math.Max(_smokeUntil, GameClock.TickCount64 + seconds * 1000L);
    }

    /// <summary>A Mechanical Hook catches this ship: it loses the percent of its speed for the seconds.</summary>
    public void TakeHook(ClientSession by, int percent, int seconds)
    {
        _hookedPercent = Math.Clamp(percent, 0, 90);
        _hookedUntil = GameClock.TickCount64 + seconds * 1000L;
        SystemMessage($"A mechanical hook of the {by.ShipName} catches your ship: she is slowed for {seconds} s.", SystemMessageKind.Prompt);
        if (AtSea) ReissueShipMove("mechanical hook");
        Sea.Later(seconds, () => { if (InWorld && AtSea) ReissueShipMove("mechanical hook off"); });
    }

    /// <summary>Greek Fire: the fire thrower's burn +N %; spread over its 25 seconds, at least 1 hull a second.</summary>
    public int FireBurnPerSecond(ThrowerDefinition thrower)
        => Math.Max(1, (int)Math.Round(thrower.Amount * (100 + RouteValue("WORK_USKILL_XLH")) / 100.0 / Math.Max(1, thrower.Seconds)));

    /// <summary>The Grappling stunt with a thrower in the grappling slot throws fire or smoke instead of boarding.</summary>
    public bool ThrowerStunt(ThrowerDefinition thrower)
    {
        if (Mover == null) return false;
        if (SeaTargetPosition(SeaTarget, out SeaNpcState? npc, out ClientSession? player) is not { } at)
        {
            SystemMessage($"The {Context.Data.NameOf(thrower.Key)} needs a target: attack a ship first.");
            return false;
        }
        if (player != null && !MayAttackPlayer(player, out string reason))
        {
            if (reason.Length > 0) SystemMessage(reason, SystemMessageKind.Prompt);
            return false;
        }
        (float x, float z) = Mover.Now();
        float distance = SeaDistance(x, z, at.X, at.Z);
        if (distance > thrower.Range)
        {
            SystemMessage($"The {Context.Data.NameOf(thrower.Key)} cannot reach ({distance:F0} units; it reaches {thrower.Range:F0}).");
            return false;
        }
        int targetId = npc?.Definition.Id ?? player!.ObjectId;
        foreach (ClientSession sailor in Sea.Sailors(Scene, Copy))
            sailor.SeaEvent(sailor == player ? ProtocolConstants.SelfObjectId : targetId, "Thrower", thrower.Kind, x, z, thrower.Seconds,
                sailor == this ? ProtocolConstants.SelfObjectId : ObjectId);
        string name = npc?.Definition.Name ?? player!.ShipName;
        if (thrower.Kind == "Fire")
        {
            int perSecond = FireBurnPerSecond(thrower);
            SystemMessage($"Greek fire sets the {name} ablaze ({perSecond * thrower.Seconds} hull over {thrower.Seconds} s).");
            if (npc != null)
            {
                Sea.Provoke(npc, this);
                Sea.AddAccident(npc, SeaAccident.Fire, 1, thrower.Seconds, this, perSecond);
            }
            else
            {
                player!.MarkAttacked();
                player.NoticeSeaAttacker(this);
                ClientSession burner = this, victim = player;
                int burnt = victim.BurnTaken(perSecond);
                for (int second = 1; second <= thrower.Seconds; second++)
                    Sea.Later(second, () => { if (victim.InWorld && victim.AtSea && !victim.SeaSunk) victim.TakeShipDamage(burner, 0, 0, 1, burnt, 0, 0, x, z); });
            }
        }
        else if (thrower.Kind == "Slow")
        {
            SystemMessage($"Your mechanical hook catches the {name}: she is slowed for {thrower.Seconds} s.");
            if (npc != null)
            {
                Sea.Provoke(npc, this);
                Sea.AddAccident(npc, SeaAccident.Hooked, 1, thrower.Seconds, this, thrower.Amount);
            }
            else
            {
                player!.MarkAttacked();
                player.NoticeSeaAttacker(this);
                player.TakeHook(this, thrower.Amount, thrower.Seconds);
            }
        }
        else if (thrower.Kind == "Tracer")
        {
            // the tracer marks the target: this captain's own guns hit better for a while (WikiHouse "own cannon hit rate")
            _tracerPercent = thrower.Amount;
            _tracerUntil = GameClock.TickCount64 + thrower.Seconds * 1000L;
            SystemMessage($"A tracer marks the {name}: your cannons hit {thrower.Amount} % better for {thrower.Seconds} s.");
            if (npc != null) Sea.Provoke(npc, this);
            else player!.MarkAttacked();
        }
        else
        {
            SystemMessage($"A smoke cloud covers the {name}: her gunners lose {thrower.Amount} % accuracy for {thrower.Seconds} s.");
            if (npc != null)
            {
                Sea.Provoke(npc, this);
                Sea.AddAccident(npc, SeaAccident.SmokeCloud, 1, thrower.Seconds, this, thrower.Amount);
            }
            else
            {
                player!.MarkAttacked();
                player.TakeSmoke(this, thrower.Amount, thrower.Seconds);
            }
        }
        GainSkillExperience("SKILL_SEABATTLE", (long)(thrower.Amount + 20) * Rule.Skills.SeaBattleExperiencePerDamage);
        Log.Info(Tag, $"{Name} uses {thrower.Key} ({thrower.Kind} {thrower.Level}) on {name}");
        return true;
    }
}
