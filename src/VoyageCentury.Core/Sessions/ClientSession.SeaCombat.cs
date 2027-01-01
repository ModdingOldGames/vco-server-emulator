using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    /// <summary>This captain's cannon accuracy rating (CombatRules.CannonAccuracy, capped at the 0.70 cannon hit cap 250).</summary>
    public int CannonAccuracy(ShipRules rules)
        => CombatRules.CannonAccuracy(rules, UniqueSkillLevel("US_CANNON"), SeaStance == SeaStancePursuit ? rules.PursuitHitPenalty : 0,
            BuffEffect("ShipHitPercent") + TracerHitBonus - SmokeHitPenalty, Context.Data.Research070.Patches.CannonHitCap);

    /// <summary>The chance (0-100) that a ball of a gunner with this accuracy hits this captain's ship (her dodge bonuses off).</summary>
    public int HitPercentAgainstMe(int accuracy) => CombatRules.CannonHitPercent(accuracy, BuffEffect("ShipDodgePercent"));

    private const int SeaNoticeGap = 2500;

    private readonly long[] _seaReadyAt = new long[2];
    private readonly HashSet<int> _ammunitionShown = [];
    private readonly HashSet<int> _cannonSlotsShown = [];
    private bool _shipViewsSent;
    private long _seaNoticeAt;

    public bool SeaSunk { get; private set; }

    private SeaWorld Sea => SeaWorld.Of(Context);

    public int ShipHullMax => FleetHullMax;

    public int ShipHull => Character.ShipHull < 0 ? ShipHullMax : Math.Min(Character.ShipHull, ShipHullMax);

    public int ShipSail => Character.ShipSail < 0 ? FleetSailMax : Math.Min(Character.ShipSail, FleetSailMax);

    public AmmunitionDefinition ShipAmmunition(int side)
        => Sea.Data.FindAmmunition(side == 0 ? Character.AmmunitionLeft : Character.AmmunitionRight) ?? Sea.Data.DefaultAmmunition;

    public string ShipName => Character.ShipName.Length > 0 ? Character.ShipName : $"{Name}'s ship";

    public CannonDefinition ShipCannon => Sea.Data.FindCannon(Character.CannonName) ?? Sea.Data.DefaultCannon;

    /// <summary>The guns of one side (0 larboard, 1 starboard): each side is one stack of one type (ClientSession.ShipCannons).</summary>
    public CannonDefinition SideCannon(int side)
        => side == 1 && Character.CannonNameRight.Length > 0 ? Sea.Data.FindCannon(Character.CannonNameRight) ?? ShipCannon : ShipCannon;

    public void EnsureShipState()
    {
        SeaData data = Sea.Data;
        ShipRules rules = data.Rules;
        if (Character.CannonsLeft < 0) Character.CannonsLeft = Math.Min(rules.StartCannonsPerSide, rules.CannonsPerSide);
        if (Character.CannonsRight < 0) Character.CannonsRight = Math.Min(rules.StartCannonsPerSide, rules.CannonsPerSide);
        if (Character.ShipRulesVersion < 1)
        {
            // Sinking used to take every mounted cannon (rules.LoseCannonsOnSinking, now off as in the 2007 FAQ); a starter
            // ship left with no guns at all by that rule gets its starting battery back once.
            Character.ShipRulesVersion = 1;
            if (!rules.LoseCannonsOnSinking && Character.CannonsLeft == 0 && Character.CannonsRight == 0
                && (Character.Fleet == null || Character.ActiveShip == 0) && (Character.Fleet == null || Character.Fleet[0].Model == WorldSettings.ShipModel))
            {
                Character.CannonsLeft = Character.CannonsRight = Math.Min(rules.StartCannonsPerSide, rules.CannonsPerSide);
            }
        }
        if (Character.CannonName.Length == 0) Character.CannonName = data.DefaultCannon.Name;
        Character.Ammunition ??= new Dictionary<string, int> { [data.DefaultAmmunition.Name] = rules.StartAmmunition };
        if (!HasAmmunition(Character.AmmunitionLeft)) Character.AmmunitionLeft = FirstAmmunition();
        if (!HasAmmunition(Character.AmmunitionRight)) Character.AmmunitionRight = FirstAmmunition();
        if (Character.ShipHull < 0) Character.ShipHull = FleetHullMax;
        if (Character.ShipSail < 0) Character.ShipSail = FleetSailMax;
        // a maximum below the saved sail (a figure or fitting changed, an old save) leaves a full ship full, not over the top
        if (Character.ShipSail > FleetSailMax) Character.ShipSail = FleetSailMax;
        Character.SailorsWounded = Math.Clamp(Character.SailorsWounded, 0, FleetSailorsMax);
        Character.Sailors = Math.Clamp(Character.Sailors, 0, FleetSailorsMax - Character.SailorsWounded);
    }

    public void ApplySeaShip(PropertyBag ship)
    {
        EnsureShipState();
        CannonDefinition cannon = ShipCannon;
        var values = new PropertyBag
        {
            ["S/Name"] = ShipName,
            ["S/SailTex"] = Character.SailCloth,
            ["S/ModelCannonL"] = cannon.Model,
            ["S/ModelCannonR"] = SideCannon(1).Model,
            ["S/NumCannonL"] = Character.CannonsLeft,
            ["S/NumCannonR"] = Character.CannonsRight,
            ["RatioShipHP"] = 100 * ShipHull / Math.Max(1, ShipHullMax),
            ["RatioSailHP"] = 100 * ShipSail / Math.Max(1, FleetSailMax),
            ["RatioSailorHP"] = SailorRatio,
            ["NumSailor"] = Character.Sailors,
            ["NumSailorBad"] = Character.SailorsWounded,
            ["AmmoIndexL"] = AmmunitionIndex(Character.AmmunitionLeft),
            ["AmmoIndexR"] = AmmunitionIndex(Character.AmmunitionRight),
        };
        foreach ((string name, object value) in SeaPackets.Known(values)) ship[name] = value;
    }

    public void SendSeaObjects()
    {
        EnsureShipState();
        SendShipViews();
        SeaSunk = false;
        RecoverCrew();
        if (Character.SeaProtectUntil != 0) RefreshSeaProtect();
        if (!AtSea) return;

        Sea.EnsureTicking();
        SendGunArc();
        Sea.EnsureAfloat(Scene);
        Sea.EnsureWorldSpawns(Scene);
        Sea.EnsureDrifters(Scene);
        Sea.SendBattlefieldMarks(this);
        Sea.SendStorms(this);
        SendWorldPortMarks();
        foreach (SeaNpcState ship in Sea.SeenBy(this))
        {
            if (!ship.Gone) SendSeaNpc(ship);
        }
        Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, SeaPackets.Known(new PropertyBag
        {
            ["RatioShipHP"] = 100 * ShipHull / Math.Max(1, ShipHullMax),
        })), "(hull)");
        SendAmmunitionChoice();
    }

    public void LeaveSeaCombat()
    {
        // The time spent in the scene being left is settled at its rate (port or sea) before the scene changes.
        if (InWorld) RecoverCrew();
        RememberPort();
        _returnFireTold = _openFireTold = false;
        _seaFightsBegun.Clear();
        _seaAutoFire = 0;
        _seaAutoFirePlayer = null;
        Sea.Forget(this);
        SeaSunk = false;
        _seaReadyAt[0] = _seaReadyAt[1] = 0;
    }

    public void SendSeaNpc(SeaNpcState ship)
    {
        SeaNpcDefinition definition = ship.Definition;
        string note = $"(sea npc {definition.Name})";
        Send(ScenePackets.CreateObject(definition.Id, OnOcean ? ObjectKind.OceanNpc : ObjectKind.SeaNpc, definition.Model), note);
        Send(ScenePackets.ObjectProperties(definition.Id, SeaPackets.Known(new PropertyBag
        {
            ["Name"] = definition.Name,
            ["S/Name"] = definition.Name,
            ["Model"] = definition.Model,
            ["ShipModel"] = definition.Model,
            ["Level"] = definition.Level,
            // the cannon crosshair over a ship, the pick-up hand over a drifter or a salvage crate (MouseShape.ini [12])
            // an ally or a protected ship of a quest battle: the friendly arrow, so the client's auto fire, Tab and the bots
            // leave it out (a7c220 2026-12-26)
            ["SelectState"] = SeaWorld.IsDrifter(definition) ? PickUpSelectState : SeaWorld.SelectStateOf(definition),
            // 1 = a ship that is this captain's enemy anyway (pirates, his bounty targets, traffic hostile to him), 0 = peaceful
            // traffic and nations at peace with him: the game's auto battle hunts only the first (coordinator 2026-12-27)
            ["Notoriety"] = HostileToMe(definition) ? 1 : 0,
            // 1 = no automatic fire at her (peaceful, or a nation's ship that has not struck him), however hostile she is
            [GunsHoldProperty] = HoldsFire(ship) ? 1 : 0,
            ["Dead"] = ship.Dead ? 1 : 0,
            ["RatioShipHP"] = ship.RatioHull,
            ["RatioSailHP"] = ship.RatioSail,
            ["RatioSailorHP"] = ship.RatioSailors,
                ["S/HP"] = Math.Max(0, ship.Hull),
                ["S/MaxHP"] = ship.Definition.Hull,
                ["S/SailHP"] = Math.Max(0, ship.Sail),
                ["S/MaxSailHP"] = ship.Definition.Sail,
                ["NumSailor"] = Math.Max(0, ship.Sailors),
                ["NumSailorMax"] = ship.Definition.Sailors,
            ["RatioHP"] = ship.RatioHull,
            ["S/ModelCannonL"] = Sea.CannonOf(definition).Model,
            ["S/ModelCannonR"] = Sea.CannonOf(definition).Model,
            ["S/NumCannonL"] = definition.Cannons,
            ["S/NumCannonR"] = definition.Cannons,
            ["S/Color"] = definition.Color,
            ["S/SailTex"] = definition.SailCloth,
            ["S/Flag"] = definition.Flag,
            ["S/RandSeed"] = 1,
            ["S/Level"] = 0,
            ["S/MastFront"] = 2211101,
            ["S/MastMiddle"] = 2211401,
            ["S/MastBack"] = 2211101,
            ["S/ShipDamage"] = 0,
            ["S/FishNet"] = 0,
            ["SailState"] = 0,
            ["MarineStrategy"] = 0,
            ["Bumping"] = 0,
            // Guild task state (ship ini [Other_00000022] INCLUDEADJ HaveConsTask -> effect\<n>\5000010.ini halo, OBJSTATE.INI
            // ConsTask icon): only ships on a guild task carry it, never NPC ships [RE].
            ["HaveConsTask"] = 0,
        })), note);
        Send(ship.PlacePacket(), note);
        Send(ScenePackets.ShowObject(definition.Id), note);
    }

    public bool OnSeaObjectClicked(int objectId)
    {
        if (!AtSea || Mover == null) return false;
        // a world-map port beacon: put in at the dock directly (ClientSession.WorldPorts)
        if (OnWorldPortBeaconClicked(objectId)) return true;
        if (OnOcean && Sea.StormAt(objectId) is { } storm)
        {
            (float x, float z) = Mover.Now();
            WarnOfStorm(storm.At.X - x, storm.At.Z - z);
            return true;
        }
        SeaNpcState? ship = Sea.FindFor(this, objectId);
        if (ship == null) return false;
        // The selection event with its function list: Force Attack (6) enables the At Sea icon and the Ctrl crosshair.
        bool mayAttack = !ship.Dead && !ship.Gone && SiegeDirectory.Of(Context).MayAttack(this, ship, out _);
        SendSelection(objectId, HostileFunctions(mayAttack), $"(select {ship.Definition.Name})");
        // a floating crate of a salvage scene is fished out, not shot at (ClientSession.Salvage)
        if (OnSalvageCrateClicked(ship)) return true;
        if (OnOcean)
        {
            // World-map ships are fought offshore (SeaWorld.Ocean).
            (float mx, float mz) = Mover.Now();
            if (ship.Dead || ship.Gone) return true;
            // a drifter is broken up where it floats, not fought offshore (ClientSession.WorldPorts)
            if (OnWorldDrifterClicked(ship)) return true;
            // Soldier96 rc6 SEA-01: sail after it first; the fight moves offshore once the ships are close (ClientSession.OceanPursuit)
            if (!mayAttack) return true;
            if (SeaDistance(mx, mz, ship.X, ship.Z) <= Sea.Combat.OceanContactRadius) Sea.Engage(ship, this, byHand: true);
            else if (OceanPursuitShip != objectId) PursueShip(ship);
            return true;
        }
        // Idempotent: the client's own auto fire clicks the target again and again. A click on the ship already under fire
        // changes nothing (no extra broadside, no reset of the steering the player took over); the combat clock keeps firing.
        if (objectId == _seaAutoFire && !ship.Dead && !ship.Gone) return true;
        bool redirected = false;
        if (!SiegeDirectory.Of(Context).MayAttack(this, ship, out string refusal))
        {
            redirected = true;
            // an ally or a protected ship of a quest battle (the client's auto fire and the auto battle take the nearest ship,
            // and allies look like enemies to them: a7c220 2026-12-26): the gunners turn to the nearest enemy instead, told once
            if ((ship.Definition.BattleSide == SeaBattleSide.Ally || ship.Definition.Protected) && NearestAutoFireEnemy() is { } enemy)
            {
                if (_seaAllyRedirected != objectId)
                {
                    _seaAllyRedirected = objectId;
                    SystemMessage($"The {ship.Definition.Name} sails with you: your gunners turn to the {enemy.Definition.Name}.");
                }
                ship = enemy;
                objectId = enemy.Definition.Id;
                SendSelection(objectId, HostileFunctions(true), $"(select {ship.Definition.Name})");
                if (objectId == _seaAutoFire) return true;
            }
            else
            {
                // an ally with no enemy left: said once, the auto fire stops instead of asking again and again
                bool friend = ship.Definition.BattleSide == SeaBattleSide.Ally || ship.Definition.Protected;
                if (!friend || _seaAllyRedirected != objectId) SystemMessage(refusal, SystemMessageKind.Prompt);
                if (friend) _seaAllyRedirected = objectId;
                if (_seaAutoFire == objectId) _seaAutoFire = 0;
                return true;
            }
        }
        // a target picked by hand: the next click on an ally is told again
        if (!redirected) _seaAllyRedirected = 0;
        BreakOffCraft("fight");
        SeaTarget = objectId;
        _seaAutoFire = objectId;
        _seaAutoFirePlayer = null;
        if (!ship.Dead && !ship.Gone) ChooseByHand(ship);
        // the captain at the helm by key keeps it; the guns fire when they bear
        _seaAutoSteer = !SteeringByHand;
        _seaSteeredAt = 0;
        // opening fire while pirates wait for their bribe answer joins battle with them (their box is resolved)
        Sea.OnCaptainEngages(this);
        if (!ship.Dead && !ship.Gone && !SeaSunk) FireBroadside(ship);
        return true;
    }

    // Sea auto fire. The beta sends one 0x08 when a hostile ship is clicked (Force Attack / "Turn on fire automatically"
    // included) and leaves the rest to the server; with the target ahead or astern nothing happened in audit 3 ("The target
    // is outside the firing arc"). The ship now keeps firing whenever a loaded battery bears and, until the player steers
    // himself, turns to bring the nearer battery to bear, as the second audit saw the original do.
    private int _seaAutoFire;
    private bool _seaAutoSteer;
    private long _seaSteeredAt;
    private const long SeaSteerGap = 3000;

    /// <summary>The Command window's "Turn on fire automatically" (AutoCannon): on = engage the selected ship (the last
    /// 3DCO), off = stop firing.</summary>
    public void SetSeaAutoFire(bool on)
    {
        if (!AtSea)
        {
            SystemMessage("This function can only be used at sea.");
            return;
        }
        if (!on)
        {
            _seaAutoFire = 0;
            _seaAutoFirePlayer = null;
            SystemMessage("Close automatically fire", SystemMessageKind.Prompt);
            return;
        }
        if (_selectionSent == 0 || Sea.FindFor(this, _selectionSent) == null)
        {
            SystemMessage("Please select an object first.", SystemMessageKind.Prompt);
            return;
        }
        SystemMessage("Open automatically fire", SystemMessageKind.Prompt);
        OnSeaObjectClicked(_selectionSent);
    }

    /// <summary>The ship the player keeps firing at (0 when none).</summary>
    public int SeaAutoFireTarget => _seaAutoFire;

    public void StopSeaAutoFire()
    {
        _seaAutoFire = 0;
        _seaAutoFirePlayer = null;
    }

    /// <summary>A sailing order of the player's own: keep firing when a battery bears, but stop steering for him.</summary>
    public void OnSeaSteered()
    {
        _seaAutoSteer = false;
        StopOceanPursuit();
    }

    /// <summary>Called by the world's combat clock while a sea target is set.</summary>
    public void TickSeaAutoFire()
    {
        TickPlayerSeaFire();
        if (_seaAutoFire == 0) return;
        if (!InWorld || !AtSea || SeaSunk || Mover == null || Sea.FindFor(this, _seaAutoFire) is not { Dead: false, Gone: false } ship)
        {
            _seaAutoFire = 0;
            return;
        }
        (float x, float z) = Mover.Now();
        if (SeaDistance(x, z, ship.X, ship.Z) > CannonRange(ShipCannon) * 3f)
        {
            _seaAutoFire = 0;
            return;
        }
        FireBroadside(ship);
    }

    private bool SteerBatteryToBear(int side, float x, float z, float targetX, float targetZ)
    {
        if (!_seaAutoSteer) return false;
        long now = SeaWorld.Now;
        if (now - _seaSteeredAt < SeaSteerGap) return true;
        _seaSteeredAt = now;
        BringBatteryToBear(side, x, z, targetX, targetZ);
        return true;
    }

    public bool SelectAmmunition(int index)
    {
        EnsureShipState();
        List<AmmunitionDefinition> kinds = Sea.Data.Ammunition;
        if (index < 1 || index > kinds.Count || !HasAmmunition(kinds[index - 1].Name)) return false;
        Character.AmmunitionLeft = Character.AmmunitionRight = kinds[index - 1].Name;
        SendAmmunitionChoice();
        Save();
        return true;
    }

    public void AddAmmunition(string name, int amount)
    {
        EnsureShipState();
        Character.Ammunition![name] = Math.Max(0, Character.Ammunition.GetValueOrDefault(name) + amount);
        SendShipViews();
        RefreshAmmunition(name);
        if (!HasAmmunition(Character.AmmunitionLeft)) Character.AmmunitionLeft = FirstAmmunition();
        if (!HasAmmunition(Character.AmmunitionRight)) Character.AmmunitionRight = FirstAmmunition();
        SendAmmunitionChoice();
    }

    public void SetShipCannons(int left, int right)
    {
        EnsureShipState();
        int most = FleetCannonsPerSide;
        Character.CannonsLeft = Math.Clamp(left, 0, most);
        Character.CannonsRight = Math.Clamp(right, 0, most);
        SendShipViews();
        RefreshCannons(SeaPackets.LeftCannonSlot);
        RefreshCannons(SeaPackets.RightCannonSlot);
    }

    public void SetShipHull(int hull)
    {
        Character.ShipHull = Math.Clamp(hull, 0, ShipHullMax);
        var ratio = SeaPackets.Known(new PropertyBag { ["RatioShipHP"] = 100 * ShipHull / Math.Max(1, ShipHullMax) });
        if (AtSea)
        {
            Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, ratio), "(hull)");
            ToOthers(ScenePackets.ObjectProperties(ObjectId, ratio), $"({Name} hull)");
        }
        Send(ViewPackets.UpdateItem(ViewId.Ship, 1, SeaPackets.Known(new PropertyBag
        {
            ["S/HP"] = ShipHull,
            ["S/MaxHP"] = ShipHullMax,
        })), "(ship hull)");
    }

    public int SailorRatio => 100 * Character.Sailors / Math.Max(1, Character.Sailors + Character.SailorsWounded);

    public void SetShipSail(int sail)
    {
        Character.ShipSail = Math.Clamp(sail, 0, FleetSailMax);
        var ratio = SeaPackets.Known(new PropertyBag { ["RatioSailHP"] = 100 * ShipSail / Math.Max(1, FleetSailMax) });
        if (AtSea)
        {
            Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, ratio), "(sail)");
            ToOthers(ScenePackets.ObjectProperties(ObjectId, ratio), $"({Name} sail)");
            ReissueShipMove("sail damage");
        }
        Send(ViewPackets.UpdateItem(ViewId.Ship, 1, SeaPackets.Known(new PropertyBag
        {
            ["S/SailHP"] = ShipSail,
            ["S/MaxSailHP"] = FleetSailMax,
            ["RatioSailHP"] = 100 * ShipSail / Math.Max(1, FleetSailMax),
        })), "(ship sail)");
    }

    public void SetSailors(int healthy, int wounded)
    {
        wounded = Math.Clamp(wounded, 0, FleetSailorsMax);
        healthy = Math.Clamp(healthy, 0, FleetSailorsMax - wounded);
        Character.Sailors = healthy;
        Character.SailorsWounded = wounded;
        Send(ViewPackets.UpdateItem(ViewId.Ship, 1, SeaPackets.Known(new PropertyBag
        {
            ["NumSailor"] = healthy,
            ["NumSailorBad"] = wounded,
        })), "(sailors)");
        SetProperty("NumSailor", healthy);
        SetProperty("NumSailorBad", wounded);
        if (!AtSea) return;
        var ratio = SeaPackets.Known(new PropertyBag { ["RatioSailorHP"] = SailorRatio });
        if (ratio.Count == 0) return;
        Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, ratio), "(sailor ratio)");
        ToOthers(ScenePackets.ObjectProperties(ObjectId, ratio), $"({Name} sailor ratio)");
        ReissueShipMove("crew change");
    }

    public void TakeSeaVolley(SeaNpcState ship)
    {
        if (Mover == null || !AtSea || SeaSunk || ship.Dead) return;
        SeaNpcDefinition definition = ship.Definition;
        CannonDefinition cannon = Sea.CannonOf(definition);
        AmmunitionDefinition ammunition = Sea.Data.FindAmmunition(definition.Ammunition) ?? Sea.Data.DefaultAmmunition;
        ShipRules rules = Sea.Data.Rules;
        (float x, float z) = Mover.Now();
        (float shipX, float shipZ) = ship.Position;
        float distance = SeaDistance(shipX, shipZ, x, z);
        if (distance > Sea.CannonReach(cannon) * 1.2f) return;

        MarkAttacked();
        MarkStruckBy(ship);
        int side = BroadsideSide(ship.Heading, x - shipX, z - shipZ);
        int balls = Math.Max(1, definition.Cannons);
        // Smoke (accident) and a smoke thrower's cloud spoil her gunners' aim (SeaWorld.Weapons.cs).
        int hits = CombatRules.SeaHits(balls, HitPercentAgainstMe(definition.HitPercent - ship.HitPenalty));
        SeaDebuff(definition);
        // The ship armour (ClientSession.ShipFittings.cs) takes its reduction off, like an NPC ship's own armour.
        VolleyDamage damage = CombatRules.Volley(hits, cannon.Attack, ammunition, ArmourHullReduction, ArmourSailReduction);
        int hullPercent = SeaStance switch
        {
            SeaStanceGuard => rules.GuardHullTakenPercent,
            SeaStancePursuit => rules.PursuitHullTakenPercent,
            _ => 100,
        };
        int hull = damage.Hull <= 0 ? 0 : Math.Max(1, damage.Hull * hullPercent / 100);

        float scatter = rules.BroadsideScatter;
        int seed = Random.Shared.Next(1, 30000);
        Send(SeaPackets.Broadside(definition.Id, ProtocolConstants.SelfObjectId, side, ammunition.ShellType, balls, x, z, scatter, cannon.BallSpeed, seed),
            $"({definition.Name} fires)");
        ToOthers(SeaPackets.Broadside(definition.Id, ObjectId, side, ammunition.ShellType, balls, x, z, scatter, cannon.BallSpeed, seed),
            $"({definition.Name} fires at {Name})");

        Sea.Later(Sea.FlightSeconds(cannon, distance), () =>
        {
            if (!InWorld || !AtSea || SeaSunk || Scene != definition.Scene || Copy != definition.Copy) return;
            string text = hits > 0 ? $"-{hull}" : "Miss";
            float fraction = SeaPackets.HitChance(hits, balls);
            Send(SeaPackets.Volley(ProtocolConstants.SelfObjectId, ammunition.ShellType, balls, fraction, shipX, shipZ, text), "(volley lands)");
            ToOthers(SeaPackets.Volley(ObjectId, ammunition.ShellType, balls, fraction, shipX, shipZ), $"(volley lands on {Name})");
            if (hits <= 0) return;
            WearArmour(hull);
            if (HarmShip(hull, damage.Sail, damage.Sailors, boarding: false)) LoseShip(definition.Name, definition.Id);
            else SeaNpcAccidents(ammunition, definition);
        });
    }

    private void FireBroadside(SeaNpcState ship)
    {
        EnsureShipState();
        SeaNpcDefinition definition = ship.Definition;
        ShipRules rules = Sea.Data.Rules;
        (float x, float z) = Mover!.Now();
        (float targetX, float targetZ) = ship.Position;
        float distance = SeaDistance(x, z, targetX, targetZ);
        double relative = RelativeBearing(Mover.HeadingNow(), targetX - x, targetZ - z);
        int side = relative >= 0 ? 1 : 0;
        long now = SeaWorld.Now;
        if (now < _seaReadyAt[side]) return;
        if (!GunsManned()) return;
        if (FiringEndsFullSpeed()) return;

        CannonDefinition cannon = SideCannon(side);
        int cannons = side == 0 ? Character.CannonsLeft : Character.CannonsRight;
        string ammunitionName = side == 0 ? Character.AmmunitionLeft : Character.AmmunitionRight;
        int stock = Character.Ammunition!.GetValueOrDefault(ammunitionName);
        if (cannons <= 0)
        {
            int other = side == 0 ? Character.CannonsRight : Character.CannonsLeft;
            if (other <= 0)
            {
                SeaNotice("Your ship carries no cannons. The shipyard sells and mounts them.");
                return;
            }
            // As the original does with Force Attack / auto fire: turn the ship so that the armed side faces the target.
            // Not while the captain steers himself: this took the helm from him at every turn of the combat clock.
            if (!SteerBatteryToBear(1 - side, x, z, targetX, targetZ))
            {
                SeaNotice($"The target is outside the firing arc of your {(side == 0 ? "starboard" : "port")} battery.");
                return;
            }
            SeaNotice($"Your {(side == 0 ? "port" : "starboard")} battery is empty: turning to bring the {(side == 0 ? "starboard" : "port")} guns to bear.");
            return;
        }
        if (stock <= 0)
        {
            SeaNotice("You are out of cannonballs.");
            return;
        }
        if (distance >= CannonRange(cannon))
        {
            SeaNotice("The target is out of range.");
            return;
        }
        if (!Sea.CannonPathClear(Scene, x, z, targetX, targetZ, cannon))
        {
            SeaNotice("Land is in the way of your guns.");
            return;
        }
        if (!CombatRules.InFiringArc(relative, side, CannonFireAngle(cannon), rules.FireArcSlackDegrees))
        {
            if (SteerBatteryToBear(side, x, z, targetX, targetZ))
                SeaNotice($"Turning to bring the {(side == 0 ? "port" : "starboard")} battery to bear.");
            else
                SeaNotice($"The target is outside the firing arc of your {(side == 0 ? "port" : "starboard")} battery.");
            return;
        }

        AmmunitionDefinition ammunition = Sea.Data.FindAmmunition(ammunitionName) ?? Sea.Data.DefaultAmmunition;
        int balls = Math.Min(cannons, stock);
        int chance = CombatRules.CannonHitPercent(CannonAccuracy(rules), 0);
        int hits = CombatRules.SeaHits(balls, chance);
        // Reserving Cannon Hit spends itself on this broadside (ClientSession.SeaRouteStunts.cs)
        VolleyDamage damage = CombatRules.Volley(hits, cannon.Attack, ammunition, definition.ArmourHull, definition.ArmourSail,
            (SeaStance == SeaStanceGuard ? rules.GuardDamagePercent : 100) * SpendReservedVolley() / 100);

        int reload = (int)(Math.Max(0.5f, cannon.ReloadSeconds) * 1000 * Math.Max(25, 100 + BuffEffect("CannonReloadPercent")) / 100);
        _seaReadyAt[side] = now + reload;
        Character.Ammunition![ammunitionName] = stock - balls;
        RefreshAmmunition(ammunitionName);
        if (stock - balls <= 0)
        {
            if (side == 0) Character.AmmunitionLeft = FirstAmmunition();
            else Character.AmmunitionRight = FirstAmmunition();
            SendAmmunitionChoice();
        }

        float scatter = rules.BroadsideScatter;
        int seed = Random.Shared.Next(1, 30000);
        Send(SeaPackets.Broadside(ProtocolConstants.SelfObjectId, definition.Id, side, ammunition.ShellType, balls,
            targetX, targetZ, scatter, cannon.BallSpeed, seed), "(broadside)");
        ToOthers(SeaPackets.Broadside(ObjectId, definition.Id, side, ammunition.ShellType, balls,
            targetX, targetZ, scatter, cannon.BallSpeed, seed), $"({Name} fires a broadside)");
        Send(SeaPackets.CannonReload(side, reload), "(reload)");
        TellFirstBroadside(ship);
        Sea.Provoke(ship, this);
        Log.Debug(Tag, $"{Name} fires {balls} x {ammunitionName} at {definition.Name}: {hits} hit(s), hull {damage.Hull}, sail {damage.Sail}, sailors {damage.Sailors}");

        float range = CannonRange(cannon);
        Sea.Later(Sea.FlightSeconds(cannon, distance), () => LandBroadside(ship, ammunition, balls, hits, damage, x, z, range));
    }

    private void LandBroadside(SeaNpcState ship, AmmunitionDefinition ammunition, int balls, int hits, VolleyDamage damage, float fromX, float fromZ, float range)
    {
        if (ship.Dead) return;
        SeaNpcDefinition definition = ship.Definition;
        byte[] volley = SeaPackets.Volley(definition.Id, ammunition.ShellType, balls, SeaPackets.HitChance(hits, balls), fromX, fromZ,
            hits > 0 ? $"-{damage.Hull}" : "Miss", 0xffff00);
        byte[] plain = SeaPackets.Volley(definition.Id, ammunition.ShellType, balls, SeaPackets.HitChance(hits, balls), fromX, fromZ);
        List<ClientSession> watchers = Sea.Sailors(definition).ToList();
        // the number for the firing captain; the other ships see the balls land
        foreach (ClientSession session in watchers) session.Send(session == this ? volley : plain, "(broadside lands)");
        if (hits <= 0) return;

        ProcsOnShip(ship);
        ApplySeaNpcDamage(ship, damage.Hull, damage.Sail, damage.Sailors, watchers);
        // Special ammunition accidents, Splash Attack and Potshot (ClientSession.SeaWeapons.cs).
        if (!ship.Dead) AmmunitionAccidents(ammunition, ship, null);
        if (!InWorld) return;
        Splash(ship, damage, watchers);
        PotshotVolleys(ship, damage, fromX, fromZ, range);
    }

    /// <summary>Damages a sea NPC (broadside, ram, boarding); sinks it and pays the salvage when its hull or crew is gone.</summary>
    private void ApplySeaNpcDamage(SeaNpcState ship, int hull, int sail, int sailors, List<ClientSession>? watchers = null, bool finishing = false)
    {
        if (ship.Dead) return;
        // a ship a quest wants boarded is left afloat by fire, rams and mines; only the boarding itself finishes her
        if (!finishing) (hull, sailors) = Sea.KeepAfloat(ship, hull, sailors, this);
        // held alongside while its crew fights on the boarding deck: out of the sea battle until the fight is settled
        if (Boarding.Holds(ship) || !SeaWorld.MaySee(this, ship.Definition)) return;
        if (!SiegeDirectory.Of(Context).MayAttack(this, ship, out _)) return;
        SeaNpcDefinition definition = ship.Definition;
        watchers ??= Sea.Sailors(definition).ToList();
        // every attack on a nation's ship costs amity (and on a city fleet notoriety): ClientSession.SeaTraffic
        if (InWorld && !finishing && (hull > 0 || sail > 0 || sailors > 0)) TellToBoard(definition);
        if (InWorld && SeaWorld.IsTraffic(definition) && (hull > 0 || sail > 0 || sailors > 0)) OnTrafficAttacked(ship);
        int counted = Math.Min(hull, Math.Max(0, ship.Hull)) + Math.Min(sail, Math.Max(0, ship.Sail));
        bool drifter = SeaWorld.IsDrifter(definition);
        // wreckage teaches no sea battle
        if (InWorld && !drifter) GainSkillExperience("SKILL_SEABATTLE", (long)counted * Rule.Skills.SeaBattleExperiencePerDamage * Math.Max(0, definition.HitExperiencePercent) / 100);
        ship.Hull -= hull;
        ship.Sail = Math.Max(0, ship.Sail - sail);
        ship.Sailors = Math.Max(0, ship.Sailors - sailors);
        if (ship.Hull > 0 && ship.Sailors > 0)
        {
            byte[] state = ScenePackets.ObjectProperties(definition.Id, SeaPackets.Known(new PropertyBag
            {
                ["RatioShipHP"] = ship.RatioHull,
                ["RatioHP"] = ship.RatioHull,
                ["RatioSailHP"] = ship.RatioSail,
                ["RatioSailorHP"] = ship.RatioSailors,
                ["S/HP"] = Math.Max(0, ship.Hull),
                ["S/MaxHP"] = ship.Definition.Hull,
                ["S/SailHP"] = Math.Max(0, ship.Sail),
                ["S/MaxSailHP"] = ship.Definition.Sail,
                ["NumSailor"] = Math.Max(0, ship.Sailors),
                ["NumSailorMax"] = ship.Definition.Sailors,
            }));
            foreach (ClientSession session in watchers) session.Send(state, $"({definition.Name} damage)");
            return;
        }

        Sea.Sink(ship);
        if (drifter)
        {
            // no ship, no crew, no reputation: only what floats in it (ClientSession.Treasure)
            if (InWorld) SalvageDrifter(ship);
            return;
        }
        SiegeDirectory.Of(Context).OnShipSunk(this, ship);
        if (!InWorld) return;
        Character.ShipsSunk++;
        var party = PartyRecipients();
        var recipient = RewardRecipient(party);
        recipient.SetMoney(recipient.Money + definition.Gold);
        // a ship taken by boarding is taken, not sunk (a7c220 2026-12-27); a name with an owner ("Quint's Hired Ship") takes no "the"
        bool owned = definition.Name.Contains("'s ", StringComparison.Ordinal);
        if (finishing)
            recipient.SystemMessage(owned ? $"You take {definition.Name} and salvage {definition.Gold:N0} silver coins."
                : $"You take the {definition.Name} and salvage {definition.Gold:N0} silver coins.");
        else
            recipient.SystemMessage(owned ? $"You sank {definition.Name} and salvaged {definition.Gold:N0} silver coins."
                : $"You sank the {definition.Name} and salvaged {definition.Gold:N0} silver coins.");
        SeaEvent(definition.Id, "Sank", definition.Gold, definition.Rank, definition.Level);
        GainReputation(definition.Reputation > 0 ? definition.Reputation : Rule.Economy.PirateReputationPerLevel * definition.Level);
        foreach (var mate in party)
        {
            mate.DeedSunk(definition);
            mate.OnSeaNpcSunk(definition.Name);
            if (!finishing) mate.TellBoardingLost(definition.Name);
        }
        GrantSeaSpoils(ship, recipient, party);
        if (recipient != this) recipient.Save();
        if (SeaWorld.IsTraffic(definition)) OnTrafficSunk(ship);
        Save();
        Log.Info(Tag, $"{Name} sank {definition.Name}");
    }

    /// <summary>The own ship sinks: wreck durability, the cannon rule, reputation, the sinking screen and its Return to
    /// Homeland button (RespawnAfterSinking). A lost boarding (boarded: the captain beaten on the deck, or boarders who beat the
    /// last healthy sailor) is this same sinking [owner decision 2026-12-21: the ship is no longer "taken"]; its captain goes
    /// back to port by himself: from the deck at once (LoseShipOnDeck), at sea after SunkReturnSeconds like a bot.</summary>
    private void LoseShip(string sunkBy, int byShip = 0, bool boarded = false, bool pvp = false)
    {
        if (SeaSunk) return;
        ShipRules rules = Sea.Data.Rules;
        SeaSunk = true;
        Deed("wrecked");
        StopAtDefeat();
        RecallDiscoveryParty("Your sailors abandon the search and return.");
        _seaAutoFire = 0;
        _seaAutoFirePlayer = null;
        Sea.Forget(this);
        Character.ShipHull = Math.Clamp(rules.SunkDurability, 0, ShipHullMax);
        if (rules.LoseCannonsOnSinking)
        {
            Character.CannonsLeft = 0;
            Character.CannonsRight = 0;
        }
        // Apply once on loss, even if the captain disconnects before returning.
        if (!pvp) LoseReputation(rules.SinkReputationLossPercent); // PvP has its own reputation settlement.
        Save();
        // on the boarding deck the captain stands as his land character: no wreck on screen there, he goes to port at once
        bool onDeck = Scene == Boarding.DeckScene;
        if (!onDeck)
        {
            // Keep the salvage value in the save, but show zero in the ship view until recovered.
            Send(ViewPackets.UpdateItem(ViewId.Ship, 1, SeaPackets.Known(new PropertyBag { ["S/HP"] = 0 })), "(wreck)");
            var sinking = SeaPackets.Known(new PropertyBag { ["Dead"] = 1, ["RatioShipHP"] = 0 });
            Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, sinking), "(own ship sinks)");
            ToOthers(ScenePackets.ObjectProperties(ObjectId, sinking), $"({Name} sinks)");
        }
        SystemMessage(boarded ? $"Your crew is beaten by the boarders of the {sunkBy}: your ship goes down." : $"Your ship was sunk by the {sunkBy}.",
            SystemMessageKind.System);
        SeaEvent(byShip, "Lost", boarded, sunkBy);
        Log.Info(Tag, $"{Name} was sunk by {sunkBy}{(boarded ? " (boarding lost)" : "")}");

        int sunkIn = Scene;
        _sunkIn = sunkIn;
        if (onDeck) return;
        SystemMessage("Click Teleport Back beside the minimap to go back to your last port.");
        if (IsBot || boarded) Sea.Later(SunkReturnSeconds, () =>
        {
            if (!InWorld || !SeaSunk || Scene != sunkIn) return;
            RespawnAfterSinking(sunkIn);
        });
    }

    private int _sunkIn;

    /// <summary>Seconds a sunk bot, or a captain who lost a boarding at sea, lies on the wreck before going back to port.</summary>
    private const double SunkReturnSeconds = 4;

    /// <summary>GM /hull 0 at sea: the normal sinking (QA of the sinking screen).</summary>
    public void SinkByGm() => LoseShip("storm");

    /// <summary>
    /// The 0.70 "Teleport Back" button (wn_3dwnd: shown while the own object's Dead property is set, the control.ini template
    /// Other_00000550 at the minimap's right edge; its click word is taken to be GoHome, the string beside "Dead" in the
    /// DLL [RE, click handler not located]): a sunk captain chooses when to go back to port.
    /// </summary>
    public bool TeleportBackAfterSinking()
    {
        if (!InWorld || !SeaSunk || Scene != _sunkIn) return false;
        RespawnAfterSinking(_sunkIn);
        return true;
    }

    private void RespawnAfterSinking(int sunkIn)
    {
        ShipRules rules = Sea.Data.Rules;
        SeaSunk = false;
        // The last port the captain sailed from (remembered whichever way he went to sea), beside its Docker; else the
        // port this sea belongs to (Position.PortLanding). Before, a captain who left by the dock link had no last port
        // and woke up in rules.PortScene (Sardinia).
        (int port, float[]? at) = PortLanding(sunkIn);
        ForceLand = false;
        if (at != null) GoTo(port, at[0], at[1], at[2]);
        else Travel(port);
        SetShipHull(Character.ShipHull);
        SetShipCannons(Character.CannonsLeft, Character.CannonsRight);
        int survivors = Math.Max(1, FleetSailorsMax * Math.Clamp(rules.SurvivorPercent, 1, 100) / 100);
        if (Character.Sailors < survivors)
        {
            // Wounded men swim ashore first; a ship never comes back without a working crew.
            int fromWounded = Math.Min(Character.SailorsWounded, survivors - Character.Sailors);
            SetSailors(Math.Max(survivors, Character.Sailors + fromWounded), Character.SailorsWounded - fromWounded);
        }
        SystemMessage(rules.LoseCannonsOnSinking
            ? "You were brought back to the last port you visited. Your ship was saved but her durability dropped to 1 and her mounted cannons were lost. Have her repaired before you sail off."
            : "You were brought back to the last port you visited. Your ship was saved but her durability dropped to 1. Have her repaired before you sail off.");
        SeaEvent(0, "Respawn", Scene);
        Save();
    }

    private void SendShipViews()
    {
        if (_shipViewsSent) return;
        _shipViewsSent = true;
        KeepArmoursLastPoint();
        Send(ViewPackets.Create(SeaPackets.AmmunitionView, Math.Max(8, Sea.Data.Ammunition.Count)), "(ammunition view)");
        Send(ViewPackets.Create(SeaPackets.ShipEquipmentView, 12), "(ship equipment view)");
        foreach (string name in Character.Ammunition!.Keys.ToList()) RefreshAmmunition(name);
        RefreshCannons(SeaPackets.LeftCannonSlot);
        RefreshCannons(SeaPackets.RightCannonSlot);
        SendShipArms();
        SendShipDetails();
    }

    private void SendShipDetails() => SendFleetShip();

    private void SendAmmunitionChoice()
    {
        foreach ((string property, string ammunition) in new[] { ("AmmoIndexL", Character.AmmunitionLeft), ("AmmoIndexR", Character.AmmunitionRight) })
        {
            if (PropertyTable.Has(property)) SetProperty(property, AmmunitionIndex(ammunition));
        }
    }

    private void RefreshAmmunition(string name)
    {
        int index = AmmunitionIndex(name);
        if (index == 0) return;
        int amount = Character.Ammunition!.GetValueOrDefault(name);
        if (amount <= 0)
        {
            if (_ammunitionShown.Remove(index)) Send(ViewPackets.RemoveItem(SeaPackets.AmmunitionView, index), "(ammunition used up)");
            return;
        }
        if (_ammunitionShown.Add(index))
        {
            var item = new PropertyBag
            {
                ["Name"] = name,
                ["Index"] = index,
                ["Amount"] = amount,
                ["Photo"] = Sea.Data.FindAmmunition(name)?.Photo ?? Sea.Data.DefaultAmmunition.Photo,
                ["Kind"] = 0,
                ["ItemType"] = SeaPackets.ItemTypeAmmunition,
            };
            Send(ViewPackets.AddItem(SeaPackets.AmmunitionView, index, SeaPackets.Known(ItemCatalog.Extend(item, name))), "(ammunition)");
        }
        else
        {
            Send(ViewPackets.UpdateItem(SeaPackets.AmmunitionView, index, new PropertyBag { ["Amount"] = amount }), "(ammunition)");
        }
    }

    private void RefreshCannons(int slot)
    {
        int count = slot == SeaPackets.LeftCannonSlot ? Character.CannonsLeft : Character.CannonsRight;
        if (count <= 0)
        {
            if (_cannonSlotsShown.Remove(slot)) Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, slot), "(cannons removed)");
            return;
        }
        if (!_cannonSlotsShown.Add(slot))
        {
            var update = new PropertyBag { ["Amount"] = count };
            CannonDefinition guns = SideCannon(slot == SeaPackets.LeftCannonSlot ? 0 : 1);
            float angle = CannonFireAngle(guns) - guns.FireAngle, reach = CannonRange(guns) - Sea.CannonReach(guns);
            if (angle > 0) update["FireAngle_f"] = angle;
            if (reach > 0) update["Flight_f"] = reach;
            Send(ViewPackets.UpdateItem(SeaPackets.ShipEquipmentView, slot, SeaPackets.Known(update)), "(cannons)");
            SendCannonBonus(guns);
            return;
        }
        CannonDefinition cannon = SideCannon(slot == SeaPackets.LeftCannonSlot ? 0 : 1);
        var item = new PropertyBag
        {
            ["Name"] = cannon.Name,
            ["Index"] = slot,
            ["Amount"] = count,
            ["Photo"] = cannon.Photo,
            ["Kind"] = 0,
            ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
            ["AT"] = cannon.Attack,
            ["DFG"] = 100,
            ["DFGMax"] = 100,
            ["CoolingKind"] = 0,
            ["ShipArmType"] = SeaPackets.CannonArmType,
        };
        ItemCatalog.Extend(item, cannon.Name);
        item["ShotTime"] = (int)(cannon.ReloadSeconds * 1000);
        item["FireAngle"] = cannon.FireAngle;
        item["Flight"] = Sea.CannonReach(cannon);
        // 0.70 suspend_goods.ini "Plus Firing Angle ${FireAngle_f}" / "Plus Firing Range ${Flight_f}": the route stunts'
        // Cannon Frame Improvement / Trajectory Research bonus (CannonFireAngle / CannonRange) on the cannon's tooltip.
        float angleBonus = CannonFireAngle(cannon) - cannon.FireAngle, rangeBonus = CannonRange(cannon) - Sea.CannonReach(cannon);
        if (angleBonus > 0) item["FireAngle_f"] = angleBonus;
        if (rangeBonus > 0) item["Flight_f"] = rangeBonus;
        Send(ViewPackets.AddItem(SeaPackets.ShipEquipmentView, slot, SeaPackets.Known(item)), "(cannons)");
        SendCannonBonus(cannon);
    }

    /// <summary>Re-sends both broadsides with the current route stunt bonus (after a stunt is learned or levelled).</summary>
    public void RefreshCannonArcs()
    {
        RefreshCannons(SeaPackets.LeftCannonSlot);
        RefreshCannons(SeaPackets.RightCannonSlot);
    }

    /// <summary>The firing arc and range bonus on the player (0.70 UILogic_Main reads AddFireAngle / AddCannonFlight beside
    /// the gun's FireAngle / Flight for the minimap fans; the OpenVCO HUD and sea arcs do the same).</summary>
    private void SendCannonBonus(CannonDefinition cannon)
    {
        var bonus = SeaPackets.Known(new PropertyBag
        {
            ["AddFireAngle"] = CannonFireAngle(cannon) - cannon.FireAngle,
            ["AddCannonFlight"] = CannonRange(cannon) - Sea.CannonReach(cannon),
        });
        if (bonus.Count > 0) Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, bonus), "(cannon arc bonus)");
    }

    private bool HasAmmunition(string name)
        => name.Length > 0 && Character.Ammunition != null && Character.Ammunition.GetValueOrDefault(name) > 0 && AmmunitionIndex(name) > 0;

    private string FirstAmmunition()
        => Sea.Data.Ammunition.FirstOrDefault(kind => Character.Ammunition!.GetValueOrDefault(kind.Name) > 0)?.Name
            ?? Sea.Data.DefaultAmmunition.Name;

    private int AmmunitionIndex(string name) => Sea.Data.Ammunition.FindIndex(kind => kind.Name == name) + 1;

    private void SeaNotice(string text)
    {
        long now = SeaWorld.Now;
        if (now - _seaNoticeAt < SeaNoticeGap) return;
        _seaNoticeAt = now;
        SystemMessage(text, SystemMessageKind.Prompt);
    }

    private int _seaAllyRedirected;

    /// <summary>The nearest ship the auto fire may take (IsAutoFireEnemy), for a click on an ally.</summary>
    private SeaNpcState? NearestAutoFireEnemy()
    {
        if (Mover == null) return null;
        (float x, float z) = Mover.Now();
        return Sea.InScene(Scene, Copy).Where(IsAutoFireEnemy)
            .OrderBy(s => SeaDistance(x, z, s.Position.X, s.Position.Z)).FirstOrDefault();
    }

    private static float SeaDistance(float fromX, float fromZ, float toX, float toZ)
        => MathF.Sqrt((toX - fromX) * (toX - fromX) + (toZ - fromZ) * (toZ - fromZ));

    /// <summary>Steers the own ship onto a course that puts the target abeam on <paramref name="side"/> (0 port, 1 starboard).</summary>
    private void BringBatteryToBear(int side, float x, float z, float targetX, float targetZ)
    {
        double bearing = Math.Atan2(targetX - x, targetZ - z);
        // Starboard (side 1) is +90 degrees from the heading (headings grow clockwise, atan2(dx, dz)), so the course is the
        // bearing minus 90 degrees for starboard and plus 90 for port.
        double course = bearing + (side == 1 ? -Math.PI / 2 : Math.PI / 2);
        const float Lead = 30f;
        MoveTo(x + (float)Math.Sin(course) * Lead, z + (float)Math.Cos(course) * Lead);
    }

    private static int BroadsideSide(int headingTenths, float dx, float dz) => RelativeBearing(headingTenths, dx, dz) >= 0 ? 1 : 0;

    private static double RelativeBearing(int headingTenths, float dx, float dz)
    {
        double bearing = Math.Atan2(dx, dz) * 1800.0 / Math.PI;
        double relative = (bearing - headingTenths) % 3600.0;
        if (relative > 1800.0) relative -= 3600.0;
        if (relative <= -1800.0) relative += 3600.0;
        return relative;
    }
}
