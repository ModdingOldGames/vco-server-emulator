using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// NPC rams and boardings as ship movement, as the players' (ClientSession.SeaRam.cs): a rammer charges from RamReach and
/// strikes when the hulls meet, then bears away (Ram); a boarder throws its hooks at BoardReach, both ships are hauled
/// together, and the crews fight once they lie alongside (Board). Before, both were resolved the moment the ship came
/// within reach, 12-14 units off, and the hulls never touched.
/// </summary>
public sealed partial class SeaWorld
{
    private const double ChargeStepSeconds = 0.15;

    /// <summary>Ram charges and grapples NPC ships have begun (diagnostics and tests).</summary>
    public int NpcCharges { get; private set; }

    public int NpcGrapples { get; private set; }

    private void StartCharge(SeaNpcState ship, ClientSession target, long now)
    {
        SeaAiRules rules = Combat.Ai;
        SeaNpcDefinition definition = ship.Definition;
        ship.ChargeUntil = now + (long)(Math.Max(0.5f, rules.RamChargeSeconds) * 1000);
        float charge = SpeedOf(definition) * Math.Max(100, rules.RamChargeSpeedPercent) / 100f;
        int serial = ship.ChordSerial;
        (float X, float Z)? aimed = null;
        bool wasBowOn = false;
        NpcCharges++;
        Log.Debug("Sea", $"{definition.Name} charges {target.Name}");
        void Step()
        {
            long at = Now;
            if (ship.Dead || ship.Gone || ship.ChargeUntil == 0 || ship.Target != target) { ship.ChargeUntil = 0; return; }
            if (!Fightable(target, definition)) { ship.ChargeUntil = 0; return; }
            (float x, float z) = ship.Position;
            (float tx, float tz) = target.Mover!.Now();
            float distance = Distance(x, z, tx, tz);
            float contact = HullContact(ship, target, rules.RamContactDistance);
            if (distance <= contact + 0.75f)
            {
                ship.ChargeUntil = 0;
                Ram(ship, target, at);
                return;
            }
            if (at >= ship.ChargeUntil)
            {
                // the target got away: try again a little later
                ship.ChargeUntil = 0;
                ship.NextRamAt = at + rules.RamSeconds * 500L;
                return;
            }
            float ux = (tx - x) / distance, uz = (tz - z) / distance;
            (float ax, float az) = (tx - ux * contact, tz - uz * contact);
            NavGrid? grid = GridOf(definition.Scene);
            if (grid != null && grid.IsWalkable(x, z) && !grid.LineOfSight(x, z, ax, az))
            {
                ship.ChargeUntil = 0;
                ship.NextRamAt = at + rules.RamSeconds * 500L;
                return;
            }
            // bow first, then all sail (as the players' charge)
            double bearing = Math.Atan2(tx - x, tz - z) * 1800.0 / Math.PI;
            double off = Math.Abs(((bearing - ship.Mover.HeadingNow()) % 3600.0 + 5400.0) % 3600.0 - 1800.0);
            bool bowOn = off <= 400;
            float speed = bowOn ? charge : MathF.Max(1.5f, SpeedOf(definition) * 0.4f);
            bool arrived = ship.Chords.Count == 0 && ship.Mover.SecondsLeft <= 0f;
            if (aimed == null || serial != ship.ChordSerial || arrived || bowOn != wasBowOn || Distance(aimed.Value.X, aimed.Value.Z, ax, az) > (bowOn ? 1.5f : 4f))
            {
                wasBowOn = bowOn;
                MoveShip(ship, ax, az, speed, s =>
                {
                    s.TurnRate = Math.Clamp(s.TurnRate * Math.Max(100, rules.RamTurnPercent) / 100, 30, 3600);
                    s.TurnAccelerationSeconds = 0.2f;
                    s.TurnDecelerationSeconds = 0.2f;
                    s.AccelerationSeconds = Math.Max(0.1f, rules.RamAccelerationSeconds);
                    s.DecelerationSeconds = 0.05f;
                    s.ArrivalShare = 1f;
                    s.ArrivalMarginSeconds = 0.1f;
                });
                aimed = (ax, az);
                serial = ship.ChordSerial;
            }
            Later(ChargeStepSeconds, Step);
        }
        Step();
    }

    /// <summary>The Bumping state of an NPC ship (0.70 draws the zhuangji glow on it) for every sailor of the scene.</summary>
    private void NpcBumping(SeaNpcState ship, int value)
    {
        byte[] state = ScenePackets.ObjectProperties(ship.Definition.Id, SeaPackets.Known(new PropertyBag { ["Bumping"] = value }));
        foreach (ClientSession session in Sailors(ship.Definition)) session.Send(state, $"({ship.Definition.Name} Bumping)");
    }

    /// <summary>A SpecialEffect.ini section on a ship (NPC id, or a player's ship: SelfObjectId for its captain).</summary>
    private void ShipEffect(SeaNpcDefinition at, int shipId, ClientSession? owner, string effect, float fromX, float fromZ)
    {
        foreach (ClientSession session in Sailors(at))
            session.Send(ChatPackets.Effect(session == owner ? ProtocolConstants.SelfObjectId : shipId, effect, fromX, 0f, fromZ), $"({effect})");
    }

    /// <summary>Hauls a grappled NPC ship slowly to (gx, gz) and keeps it from steering meanwhile.</summary>
    public void HaulAlongside(SeaNpcState ship, float gx, float gz, float seconds)
    {
        long until = Now + (long)(Math.Max(0.5f, seconds) * 1000) + 500;
        ship.HeldUntil = Math.Max(ship.HeldUntil, until);
        ship.GrappleUntil = Math.Max(ship.GrappleUntil, until);
        ship.ChargeUntil = 0;
        (float x, float z) = ship.Position;
        float distance = Distance(x, z, gx, gz);
        NavGrid? grid = GridOf(ship.Definition.Scene);
        if (grid != null && grid.IsWalkable(x, z) && !grid.LineOfSight(x, z, gx, gz)) (gx, gz) = (x, z);
        if (distance < 0.3f)
        {
            // already alongside: she lets fly her sails and stops where she is
            double bow = ship.Mover.HeadingNow() * Math.PI / 1800.0;
            float coast = MathF.Min(2f, ship.Mover.SpeedNow * 0.3f);
            (gx, gz) = (x + coast * (float)Math.Sin(bow), z + coast * (float)Math.Cos(bow));
            if (grid != null && grid.IsWalkable(x, z) && !grid.LineOfSight(x, z, gx, gz)) (gx, gz) = (x, z);
            distance = coast;
        }
        float hold = Math.Max(0.5f, seconds);
        // drawn by the lines: a straight leg that keeps her heading
        ship.Chords.Clear();
        ++ship.ChordSerial;
        int heading = ship.Mover.HeadingNow();
        SailChord(ship, new ManeuverLeg(x, z, gx, gz, MathF.Max(0.2f, distance / hold), heading, heading, 0), chained: false);
    }

    /// <summary>A raider throws its grappling hooks: both ships are hauled together, then the crews fight (Board).</summary>
    private void StartGrapple(SeaNpcState ship, ClientSession target, long now)
    {
        SeaAiRules rules = Combat.Ai;
        SeaNpcDefinition definition = ship.Definition;
        float pull = Math.Max(0.5f, rules.GrapplePullSeconds);
        ship.NextBoardAt = now + rules.BoardSeconds * 1000L;
        NpcGrapples++;
        (float x, float z) = ship.Position;
        (float tx, float tz) = target.Mover!.Now();
        (var theirs, var mine) = ClientSession.HaulPoints(x, z, tx, tz, HullContact(ship, target, rules.BoardAlongsideDistance));
        ShipEffect(definition, definition.Id, null, "hook", tx, tz);
        // Protective Netting (route stunt FHW) may throw the hooks off (ClientSession.SeaRouteStunts.cs)
        if (target.GrappleResist > 0 && Random.Next(100) < target.GrappleResist)
        {
            target.SystemMessage($"The {definition.Name}'s grappling hooks slip off your netting.", SystemMessageKind.Prompt);
            target.SeaEvent(definition.Id, "GrappleMiss", 0);
            return;
        }
        // the boarding fight in which Urgent Repair may be used starts when the hooks fly, as for the player's own grapple
        target.MarkBoardingFight();
        target.SeaEvent(definition.Id, "Grapple", 0, pull + 4f);
        target.SystemMessage($"The {definition.Name} throws grappling hooks at your ship and hauls alongside!", SystemMessageKind.System);
        HaulAlongside(ship, theirs.X, theirs.Z, pull);
        int hold = target.HaulAlongside(mine.X, mine.Z, pull);
        Log.Info("Sea", $"{definition.Name} grapples {target.Name}");
        Later(pull, () =>
        {
            target.EndHaul(hold);
            ship.GrappleUntil = 0;
            if (ship.Dead || ship.Gone || !Fightable(target, definition)) return;
            Board(ship, target, Now);
        });
    }
}
