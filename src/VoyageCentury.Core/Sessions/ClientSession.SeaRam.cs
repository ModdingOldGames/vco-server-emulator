using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Ramming and grappling as ship movement. Before, the stunts only checked the distance and dealt their damage on the spot,
/// so a ram 18 units off hit without the hulls ever touching, and recordings that put the ship next to the enemy with GM
/// /tp looked like a teleport. Now:
/// <list type="bullet">
/// <item>Ramming is a charge: the ship gathers way at RamChargeSpeedPercent of her cruise speed and sails at the target
/// (re-aimed as it moves, arcs at her rate of turn, never across land or out of the scene's water), strikes when bow meets
/// side (RamContactDistance), sets her Bumping state (0.70 GameProj draws resource\models\zhuangji1.drm on the ship) and
/// plays SpecialEffect "bump" (effect 10 = specialeffectres geom11 baozha, sound 275) on the target; then she sheers off
/// and loses way. A target that gets away within RamChargeSeconds is missed.</item>
/// <item>Grappling: the hooks fly (SpecialEffect "hook": particles "hook" at Point02), the lines are drawn (SeaEvent
/// Grapple), both ships stop and are hauled together to BoardAlongsideDistance over GrapplePullSeconds, then the boarding
/// fight is fought.</item>
/// </list>
/// Every leg starts where the ship is (dead reckoning), so nothing jumps; orders given while the helm is held are sailed
/// once it is free. Numbers: Data/PvpRules.cs [estimate].
/// </summary>
public sealed partial class ClientSession
{
    private const float SeaStuntStep = 0.15f;

    private int _helmSerial;
    private long _helmHeldUntil;
    private (float X, float Z)? _heldOrder;

    /// <summary>When the ram charge under way began (0 = none). In its first seconds an order waits as in every stunt (the click
    /// that chose the target must not end it); after that it breaks the charge off [server].</summary>
    private long _ramStarted;
    private const int RamHoldMilliseconds = 3000;

    /// <summary>True while a ram charge, a grapple or boarders hauling the ship alongside hold the helm.</summary>
    public bool HelmHeld => _helmHeldUntil > GameClock.TickCount64;

    /// <summary>Ram charges and grapples started and struck (diagnostics and tests).</summary>
    public int RamCharges { get; private set; }

    public int RamStrikes { get; private set; }

    public int Grapples { get; private set; }

    /// <summary>Takes the helm for a stunt (at most seconds): the route is dropped, orders are kept for later.</summary>
    private int HoldHelm(float seconds)
    {
        _helmHeldUntil = GameClock.TickCount64 + (long)(Math.Max(0.5f, seconds) * 1000);
        _heldOrder = null;
        _ramStarted = 0;
        ClearRoute();
        return ++_helmSerial;
    }

    /// <summary>Gives the helm back; an order given meanwhile is sailed now.</summary>
    private void ReleaseHelm(int serial)
    {
        if (serial != _helmSerial) return;
        _helmHeldUntil = 0;
        _ramStarted = 0;
        if (_heldOrder is not { } order) return;
        _heldOrder = null;
        if (Mover != null && InWorld && AtSea) MoveTo(order.X, order.Z);
    }

    /// <summary>A teleport or a new scene ends whatever held the helm.</summary>
    private void BreakHelm()
    {
        if (_helmHeldUntil == 0) return;
        _helmSerial++;
        _helmHeldUntil = 0;
        _ramStarted = 0;
        _heldOrder = null;
    }

    /// <summary>A move order while the helm is held is kept and sailed afterwards (true: the caller stops here).</summary>
    private bool HoldsOrder(float x, float z)
    {
        if (!AtSea || !HelmHeld) return false;
        // a long charge can be broken off: "Right-click sea surface to cancel Ramming" (BBO)
        if (_ramStarted > 0 && GameClock.TickCount64 - _ramStarted >= RamHoldMilliseconds)
        {
            RamMissed(_helmSerial, "You break off the ram.");
            return false;
        }
        _heldOrder = (x, z);
        return true;
    }

    /// <summary>Sails to a point at a stunt's speed: a manoeuvre (arcs at the rate of turn, way gathered or lost from the speed
    /// she has) when manoeuvres are on and one fits the water, else one straight leg. The caller holds the helm.</summary>
    private void SailStunt(float gx, float gz, float cruise, Action<ManeuverSettings>? tune = null)
    {
        if (Mover == null) return;
        ClearRoute();
        (float x, float z) = Mover.Now();
        NavGrid? grid = MovementGrid;
        if (grid is { IsWaterLevel: true }) (gx, gz) = ClampToSea(grid, gx, gz);
        if (ShipManoeuvres && SeaDistance(x, z, gx, gz) > 0.05f)
        {
            ManeuverSettings settings = ManoeuvreSettings();
            settings.CruiseSpeed = MathF.Max(0.3f, cruise);
            tune?.Invoke(settings);
            if (PlanManoeuvre(grid, x, z, Mover.HeadingNow(), [(gx, gz)], settings) is { Count: > 0 } plan)
            {
                foreach (ManeuverLeg chord in plan.Skip(1)) _chords.Enqueue(chord);
                SailChord(plan[0], chained: false);
                if (_chords.Count > 0) FollowRoute(_routeSerial);
                return;
            }
        }
        StraightLeg(gx, gz, cruise);
    }

    /// <summary>One straight leg at a given speed from where the ship is (a stop when the point is where she is).</summary>
    private void StraightLeg(float x, float z, float speed)
    {
        if (Mover == null) return;
        int previous = Mover.HeadingNow();
        Mover.TurnRate = ShipTurnRate;
        (float fromX, float fromZ) = Mover.MoveTo(x, z);
        Mover.Speed = MathF.Max(0.05f, speed);
        int heading = Mover.Heading, turn = Mover.Turn;
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, fromX, Height, fromZ, x, z, Mover.Speed, 0, previous, heading, turn), "(stunt leg)");
        ToOthers(ScenePackets.PlaceObject(ObjectId, fromX, Height, fromZ, x, z, Mover.Speed, 0, previous, heading, turn), $"({Name} stunt leg)");
    }

    /// <summary>The Bumping state (0.70: the zhuangji glow model on the ship), seen by everyone in the scene.</summary>
    private void SetBumping(int value)
    {
        if (PropertyTable.Has("Bumping")) SetProperty("Bumping", value, visibleToOthers: true);
    }

    /// <summary>A SpecialEffect.ini section played on a ship for every sailor of the scene (3DA weff).</summary>
    private void ShipEffect(int shipId, ClientSession? shipOwner, string effect, float fromX, float fromZ)
    {
        foreach (ClientSession sailor in Sea.Sailors(Scene, Copy))
            sailor.Send(ChatPackets.Effect(sailor == shipOwner ? ProtocolConstants.SelfObjectId : shipId, effect, fromX, Height, fromZ), $"({effect})");
    }

    private (float X, float Z)? StuntTargetNow(SeaNpcState? npc, ClientSession? player, int scene)
    {
        if (npc != null) return npc.Dead || npc.Gone ? null : npc.Position;
        if (player is not { InWorld: true, AtSea: true, SeaSunk: false, Mover: not null } || player.Scene != scene || player.Copy != Copy) return null;
        return player.Mover.Now();
    }

    // ---------------------------------------------------------------- ramming charge

    /// <summary>The target within 40 degrees of the bow: the charge proper. Further off and nearer than her turning circle is
    /// wide she comes round first at a share of cruise (at full speed she would circle it and never close).</summary>
    private const double RamBowOnTenths = 400;
    private const float RamTurningShare = 0.4f;

    private void StartRamCharge(int level, SeaNpcState? npc, ClientSession? player)
    {
        string enemy = npc != null ? npc.Definition.Name : player!.ShipName;
        float cruise = ShipSpeed;
        float charge = cruise * Math.Max(100, Pvp.RamChargeSpeedPercent) / 100f;
        int serial = HoldHelm(Pvp.RamChargeSeconds + Pvp.RamRecoilSeconds + 1f);
        int scene = Scene;
        long started = _ramStarted = GameClock.TickCount64;
        (float X, float Z)? aimed = null;
        int planned = -1;
        bool wasBowOn = false;
        RamCharges++;
        SystemMessage($"Ramming speed! You bear down on the {enemy}.");
        Log.Info(Tag, $"{Name} charges {enemy} at {charge:F1} (cruise {cruise:F1})");
        void Step()
        {
            if (serial != _helmSerial) return;
            if (!InWorld || !AtSea || Scene != scene || Mover == null || SeaSunk)
            {
                BreakHelm();
                return;
            }
            (float x, float z) = Mover.Now();
            if (StuntTargetNow(npc, player, scene) is not { } at)
            {
                RamMissed(serial, $"The {enemy} is gone: your ram strikes nothing.");
                return;
            }
            float distance = SeaDistance(x, z, at.X, at.Z);
            float contact = HullContact(npc, player, x, z, at, Pvp.RamContactDistance);
            if (distance <= contact + 0.75f)
            {
                RamStrike(serial, level, npc, player, x, z, at);
                return;
            }
            if ((GameClock.TickCount64 - started) / 1000f >= Pvp.RamChargeSeconds)
            {
                RamMissed(serial, $"The {enemy} slips away: your ram misses.");
                return;
            }
            float ux = (at.X - x) / distance, uz = (at.Z - z) / distance;
            (float ax, float az) = (at.X - ux * contact, at.Z - uz * contact);
            if (MovementGrid is { } grid && grid.IsWalkable(x, z) && !grid.LineOfSight(x, z, ax, az))
            {
                RamMissed(serial, $"Land lies between you and the {enemy}: the ram is broken off.");
                return;
            }
            // bow first: while the target is well off the bow she comes round under easy sail (a tight circle), and only
            // with the bow on it does she pile on all sail for the blow
            double off = Math.Abs(RelativeBearing(Mover.HeadingNow(), at.X - x, at.Z - z));
            bool bowOn = off <= RamBowOnTenths;
            float circle = 2f * cruise / (Math.Max(10, ShipTurnRate) * MathF.PI / 1800f);
            float speed = bowOn || distance > circle ? charge : MathF.Max(1.5f, cruise * RamTurningShare);
            bool arrived = RouteLegsLeft == 0 && Mover.SecondsLeft <= 0f;
            if (aimed == null || planned != _routeSerial || arrived || bowOn != wasBowOn || SeaDistance(aimed.Value.X, aimed.Value.Z, ax, az) > (bowOn ? 1.5f : 4f))
            {
                wasBowOn = bowOn;
                SailStunt(ax, az, speed, s =>
                {
                    // full way on at the blow: no braking before the goal. The bow turns no faster than on any course (BBO:
                    // the same rate in a charge; it was twice the ship's)
                    s.TurnAccelerationSeconds = 0.6f;
                    s.TurnDecelerationSeconds = 0.6f;
                    s.AccelerationSeconds = Math.Max(0.1f, Pvp.RamAccelerationSeconds);
                    s.DecelerationSeconds = 0.05f;
                    s.ArrivalShare = 1f;
                    s.ArrivalMarginSeconds = 0.1f;
                });
                aimed = (ax, az);
                planned = _routeSerial;
            }
            Sea.Later(SeaStuntStep, Step);
        }
        Step();
    }

    private void RamMissed(int serial, string message)
    {
        SystemMessage(message);
        // no new order: the leg she is on runs out and she stops
        _chords.Clear();
        _route.Clear();
        ReleaseHelm(serial);
    }

    private void RamStrike(int serial, int level, SeaNpcState? npc, ClientSession? player, float x, float z, (float X, float Z) at)
    {
        RamStrikes++;
        _ramStarted = 0;
        int force = Math.Max(1, ItemCatalog.Number(Character.ShipRam, "S/BumpPower", 20));
        // her speed over the ground at the blow and her whole hull (CombatRules.RamHull); +10 % a stunt rank above the first and
        // the power of a better ram than the first (20) as before [estimate: BBO shows rank 1 and power 20 only]
        float speed = MathF.Max(1f, Mover!.Speed);
        // Ramming (route passive): +N % ram damage.
        int hull = RoutePercent("WORK_USKILL_ZJZS", (int)Math.Round((CombatRules.RamHull(speed, ShipHullMax) + Math.Max(0, force - 20) * (1f + speed / 4f)) * (90 + 10 * Math.Max(1, level)) / 100f));
        SetBumping(1);
        Sea.Later(2, () => { if (InWorld) SetBumping(0); });
        ShipEffect(npc != null ? npc.Definition.Id : player!.ObjectId, player, "bump", x, z);
        GainSkillExperience("SKILL_SEABATTLE", (long)hull * Rule.Skills.SeaBattleExperiencePerDamage * (npc != null ? Math.Max(0, npc.Definition.HitExperiencePercent) : 100) / 100);
        WearShipArm(ram: true, (int)Math.Ceiling(hull * Pvp.RamWearPercentOfDamage / 100.0));
        SystemMessage($"You ram the {(npc != null ? npc.Definition.Name : player!.ShipName)} for {hull} hull damage.");
        Log.Info(Tag, $"{Name} rams {(npc != null ? npc.Definition.Name : player!.Name)} for {hull}");
        if (npc != null)
        {
            Sea.Provoke(npc, this);
            byte[] number = SeaPackets.Volley(npc.Definition.Id, 1, 1, 1f, x, z, $"-{hull}", 0xff8000);
            byte[] plain = SeaPackets.Volley(npc.Definition.Id, 1, 1, 1f, x, z);
            foreach (ClientSession session in Sea.Sailors(Scene, Copy)) session.Send(session == this ? number : plain, "(ram lands)");
            bool afloat = !npc.Dead;
            ApplySeaNpcDamage(npc, hull, 0, 0);
            if (afloat && npc.Dead && !SeaWorld.IsDrifter(npc.Definition)) Deed("ram");
        }
        else
        {
            player!.MarkAttacked();
            player.NoticeSeaAttacker(this);
            player.TakeShipDamage(this, 1, 1, 1, CombatRules.RamOnCaptain(player.ArmourRamTaken(player.RamTaken(hull)), player.ShipHullMax), 0, 0, x, z);
        }
        if (serial != _helmSerial || Mover == null) return;
        // the blow takes her way off: she sheers off from the target's side and coasts to a stop
        float dx = x - at.X, dz = z - at.Z;
        float length = MathF.Max(0.1f, MathF.Sqrt(dx * dx + dz * dz));
        double bow = Mover.HeadingNow() * Math.PI / 1800.0;
        (float bx, float bz) = ((float)Math.Sin(bow), (float)Math.Cos(bow));
        // half along the bow, half away from the target: a glancing rebound, not a turn on the spot
        float rx = bx * 0.5f + dx / length, rz = bz * 0.5f + dz / length;
        float rl = MathF.Max(0.1f, MathF.Sqrt(rx * rx + rz * rz));
        float gx = x + rx / rl * Pvp.RamRecoilDistance, gz = z + rz / rl * Pvp.RamRecoilDistance;
        if (MovementGrid is { } grid && grid.IsWalkable(x, z) && !grid.LineOfSight(x, z, gx, gz)) (gx, gz) = (x, z);
        float seconds = MathF.Max(0.3f, Pvp.RamRecoilSeconds);
        SailStunt(gx, gz, MathF.Max(0.5f, Pvp.RamRecoilDistance / seconds), s => s.DecelerationSeconds = seconds);
        Sea.Later(seconds, () => ReleaseHelm(serial));
    }

    // ---------------------------------------------------------------- grappling haul

    /// <summary>Hauls the ship alongside a grappler (or a grappled ship): the helm is held, she sails slowly to (gx, gz) and
    /// stops there. Returns the hold, for &lt;see cref="EndHaul"/&gt;.</summary>
    public int HaulAlongside(float gx, float gz, float seconds)
    {
        int serial = HoldHelm(seconds + 1.5f);
        if (Mover == null) return serial;
        (float x, float z) = Mover.Now();
        float distance = SeaDistance(x, z, gx, gz);
        if (distance < 0.3f || MovementGrid is { } grid && grid.IsWalkable(x, z) && !grid.LineOfSight(x, z, gx, gz))
        {
            // nothing to haul (already alongside, or land between): she lets fly her sails and stops where she is
            float speed = MathF.Max(0.5f, Mover.SpeedNow);
            double bow = Mover.HeadingNow() * Math.PI / 1800.0;
            float coast = MathF.Min(2f, speed * 0.3f);
            (gx, gz) = (x + coast * (float)Math.Sin(bow), z + coast * (float)Math.Cos(bow));
            if (MovementGrid is { } g && g.IsWalkable(x, z) && !g.LineOfSight(x, z, gx, gz)) (gx, gz) = (x, z);
            SailStunt(gx, gz, MathF.Max(0.3f, coast / MathF.Max(0.5f, seconds)), s => s.DecelerationSeconds = MathF.Max(0.3f, seconds * 0.5f));
            return serial;
        }
        Pull(gx, gz, distance / MathF.Max(0.5f, seconds));
        return serial;
    }

    /// <summary>Drawn by the grappling lines: a straight leg sideways or ahead that keeps her heading (she is hauled, she does
    /// not sail there).</summary>
    private void Pull(float gx, float gz, float speed)
    {
        if (Mover == null) return;
        ClearRoute();
        (float x, float z) = Mover.Now();
        int heading = Mover.HeadingNow();
        SailChord(new ManeuverLeg(x, z, gx, gz, MathF.Max(0.2f, speed), heading, heading, 0), chained: false);
    }

    /// <summary>The haul is over (boarding fought or the grapple broken): the helm is free again.</summary>
    public void EndHaul(int serial) => ReleaseHelm(serial);

    /// <summary>How far apart the track points are when our hull touches the target's (SeaWorld.Hulls.cs), at least atLeast.</summary>
    private float HullContact(SeaNpcState? npc, ClientSession? player, float x, float z, (float X, float Z) at, float atLeast)
        => Sea.HullContact(ActiveShipModel, Mover!.HeadingNow(), x, z, npc?.Definition.Model ?? player!.ActiveShipModel,
            npc?.Mover.HeadingNow() ?? player!.Mover!.HeadingNow(), at.X, at.Z, atLeast);

    /// <summary>Where two ships meet when hauled together: each covers half the gap down to the alongside distance. Ships that
    /// lie across each other are fended off the same way.</summary>
    public static ((float X, float Z) A, (float X, float Z) B) HaulPoints(float ax, float az, float bx, float bz, float alongside)
    {
        float dx = bx - ax, dz = bz - az;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance < 0.5f) return ((ax, az), (bx, bz));
        float half = (distance - alongside) / 2f / distance;
        return ((ax + dx * half, az + dz * half), (bx - dx * half, bz - dz * half));
    }

    private void StartGrapple(int level, SeaNpcState? npc, ClientSession? player, string enemy)
    {
        float pull = MathF.Max(0.5f, Pvp.GrapplePullSeconds);
        int scene = Scene;
        Grapples++;
        (float x, float z) = Mover!.Now();
        (float X, float Z) at = StuntTargetNow(npc, player, scene) ?? (x, z);
        ((float X, float Z) mine, (float X, float Z) theirs) = HaulPoints(x, z, at.X, at.Z, HullContact(npc, player, x, z, at, Pvp.BoardAlongsideDistance));
        int targetId = npc != null ? npc.Definition.Id : player!.ObjectId;
        // the hooks fly from our rail, the lines are drawn for both captains
        ShipEffect(ObjectId, this, "hook", at.X, at.Z);
        SeaEvent(targetId, "Grapple", 1, pull + 4f);
        player?.SeaEvent(ObjectId, "Grapple", 0, pull + 4f);
        int serial = HaulAlongside(mine.X, mine.Z, pull);
        int theirHold = player?.HaulAlongside(theirs.X, theirs.Z, pull) ?? 0;
        if (npc != null) Sea.HaulAlongside(npc, theirs.X, theirs.Z, pull);
        player?.SystemMessage($"{Name} throws grappling hooks at your ship: the {ShipName} hauls alongside!", SystemMessageKind.System);
        Sea.Later(pull, () =>
        {
            player?.EndHaul(theirHold);
            bool held = serial == _helmSerial;
            ReleaseHelm(serial);
            if (!held || !InWorld || !AtSea || Scene != scene || Mover == null || SeaSunk) return;
            if (StuntTargetNow(npc, player, scene) is not { } now)
            {
                SystemMessage($"The {enemy} is gone: the grappling lines hang slack.");
                SeaEvent(targetId, "BoardingEnd", nameof(BoardingOutcome.Aborted), 0, 0);
                return;
            }
            (float bx, float bz) = Mover.Now();
            // against an NPC ship the crews fight it out on the boarding deck (BoardingDirectory); between captains (PvP) the
            // deck is opt-in (BoardingRules.PlayerVersusPlayer, untested): the calculated crew rounds stay
            if (npc != null && Boarding.DeckAvailable)
            {
                WearShipArm(ram: false, Pvp.HookWearPerBoarding);
                Boarding.Start(this, npc, playerAttacks: true);
                return;
            }
            Board(level, npc, player, enemy, bx, bz);
        });
    }

    // ---------------------------------------------------------------- GM (QA)

    /// <summary>GM /stunt: learns a special skill (or sets its level) and resends the skill tables.</summary>
    public void GmStunt(string key, int level)
    {
        UniqueSkillEntry? entry = Character.UniqueSkills.FirstOrDefault(u => u.Key == key);
        if (entry != null)
        {
            (entry.Paid, entry.Credit) = PaidFor(entry); // the levels given here are free: the tutor refunds none of them
            entry.Level = Math.Max(1, level);
        }
        else Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = Math.Max(1, level), Paid = 0 });
        Save();
        SendSkillState();
        RefreshCannonArcs();
        SystemMessage($"{Context.Data.NameOf(key)} is now level {Math.Max(1, level)}.");
    }

    /// <summary>GM /shiparm: fits a ram or grappling hook (GoodsType Ram / Hook) wherever the ship is.</summary>
    public void GmFitShipArm(string name)
    {
        if (!IsShipArm(name))
        {
            SystemMessage($"/shiparm: {name} is no ram or grappling hook.");
            return;
        }
        int cell = ArmSlotOf(name);
        SetArmName(cell, name);
        SetArmWear(cell, 0);
        ShowShipArm(cell, name, ArmTypeOf(cell));
        Save();
        SystemMessage($"{Context.Data.NameOf(name)} fitted.");
    }
}
