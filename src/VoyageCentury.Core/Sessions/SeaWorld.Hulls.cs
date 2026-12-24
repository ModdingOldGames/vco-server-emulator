using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Ships have a size (ship-sizes.json): the distance at which a ram strikes and at which grappled ships lie alongside is
/// where the two hulls touch, and NPC ships keep clear of each other and of a captain they are not closing on.
/// </summary>
public sealed partial class SeaWorld
{
    private const long LookoutMilliseconds = 500, GiveWayMilliseconds = 2500, BackOffMilliseconds = 4000;
    private const float LookAheadSeconds = 4f;

    private ShipHulls? _hulls;

    public ShipHulls Hulls => _hulls ??= ShipHulls.Load(_context.Settings);

    /// <summary>Track point distance at which the hulls touch on the line from A to B, never less than the rule's distance.</summary>
    public float HullContact(int modelA, int headingA, float ax, float az, int modelB, int headingB, float bx, float bz, float atLeast)
    {
        float distance = Distance(ax, az, bx, bz);
        (float ux, float uz) = distance > 0.01f ? ((bx - ax) / distance, (bz - az) / distance) : (0f, 1f);
        return MathF.Max(atLeast, Hulls.Contact(modelA, headingA, modelB, headingB, ux, uz));
    }

    private float HullContact(SeaNpcState ship, ClientSession target, float atLeast)
    {
        (float x, float z) = ship.Position;
        (float tx, float tz) = target.Mover!.Now();
        return HullContact(ship.Definition.Model, ship.Mover.HeadingNow(), x, z, target.ActiveShipModel, target.Mover.HeadingNow(), tx, tz, atLeast);
    }

    private readonly record struct Neighbour(ShipHull Hull, float X, float Z, int Heading, float Speed);

    /// <summary>True while the ship keeps clear of another: she then sails her own course and takes no other. The ship with
    /// the higher number gives way early, the other only when it gets close; everybody gives way to a ship that cannot, and
    /// a captain may come as close as he likes: she only bears away when he lies across her. No hulls meet on the world map.</summary>
    private bool GivesWay(SeaNpcState ship, long now, ClientSession? closingOn = null)
    {
        if (now < ship.GivingWayUntil) return true;
        if (now < ship.NextLookoutAt || ship.ChargeUntil > now || ship.GrappleUntil > now || IsOceanScene(ship.Definition.Scene)) return false;
        ship.NextLookoutAt = now + LookoutMilliseconds;
        if (Hulls.Of(ship.Definition.Model) is not { } hull) return false;
        (float x, float z) = ship.Position;
        int heading = ship.Mover.HeadingNow();
        float speed = ship.Mover.SpeedNow;
        List<Neighbour> near = Neighbours(ship, hull, closingOn, out List<bool> early);
        bool danger = false;
        for (int i = 0; i < near.Count && !danger; i++)
        {
            Neighbour other = near[i];
            for (float t = 0f; t <= (early[i] ? LookAheadSeconds : LookAheadSeconds / 2f) && !danger; t += 1f)
                danger = Gap(hull, x, z, heading, speed * t, other, t) < (early[i] ? Combat.Ai.KeepClearDistance : 0f);
        }
        if (!danger) return false;

        // the course on which she keeps the most water, turning as she can; or hove to
        float way = Math.Max(1f, SpeedOf(ship.Definition) * 0.85f * ship.SpeedFactor), turn = Math.Clamp(Combat.Ai.TurnRate, 30, 1800);
        bool across = near.Any(other => Gap(hull, x, z, heading, 0f, other, 0f) < 0f);
        const float Astern = 0.5f;
        float best = across ? float.MinValue : Score(null, 0f);
        int? course = null;
        (float bx, float bz) = Ahead(x, z, heading, -way * Astern * GiveWayMilliseconds / 1000f);
        // bow to her side she can only back off: every turn would sweep her across the other
        bool astern = false;
        if (Score(null, -way * Astern) is var backed && backed > best + 0.5f && (GridOf(ship.Definition.Scene)?.LineOfSight(x, z, bx, bz) ?? true)) (best, astern) = (backed, true);
        NavGrid? grid = GridOf(ship.Definition.Scene);
        for (int off = -1500; off <= 1800; off += 300)
        {
            (float gx, float gz) = Ahead(x, z, heading + off, hull.Length / 2f + way * 4f);
            if (grid != null && (!grid.IsWalkable(gx, gz) || !grid.LineOfSight(x, z, gx, gz))) continue;
            float score = Score(off, way);
            if (score <= best + 0.5f) continue;
            best = score;
            course = heading + off;
            astern = false;
        }
        ship.GivingWayUntil = now + GiveWayMilliseconds;
        if (astern)
        {
            BackOff(ship, bx, bz, way * Astern);
            return true;
        }
        (float X, float Z) goal = course is { } sail ? Ahead(x, z, sail, hull.Length / 2f + way * 4f) : Ahead(x, z, heading, Math.Max(1f, speed * 0.5f));
        if (course != null || ship.Moving) MoveShip(ship, goal.X, goal.Z, way);
        return true;

        float Score(int? off, float sailing)
        {
            float px = x, pz = z, bow = heading, least = float.MaxValue, sum = 0f;
            const int Steps = 7;
            for (int t = 1; t <= Steps; t++)
            {
                if (off is { } to) bow += Math.Clamp(heading + to - bow, -turn, turn);
                if (sailing > 0f || t * 1000 <= GiveWayMilliseconds + 500) (px, pz) = Ahead(px, pz, (int)bow, sailing);
                float gap = 40f;
                foreach (Neighbour other in near) gap = MathF.Min(gap, Gap(hull, px, pz, (int)bow, 0f, other, t));
                least = MathF.Min(least, gap);
                sum += gap;
            }
            return least + sum / Steps;
        }
    }

    /// <summary>Sails astern on a straight leg, keeping her heading.</summary>
    private void BackOff(SeaNpcState ship, float gx, float gz, float speed)
    {
        (float x, float z) = ship.Position;
        int heading = ship.Mover.HeadingNow();
        ship.Chords.Clear();
        ++ship.ChordSerial;
        SailChord(ship, new ManeuverLeg(x, z, gx, gz, MathF.Max(0.5f, speed), heading, heading, 0), chained: false);
    }

    private static float Gap(ShipHull hull, float x, float z, int heading, float sailed, Neighbour other, float seconds)
    {
        (float ax, float az) = Ahead(x, z, heading, sailed);
        (float bx, float bz) = Ahead(other.X, other.Z, other.Heading, other.Speed * seconds);
        return ShipHulls.Clearance(hull, ax, az, heading, other.Hull, bx, bz, other.Heading);
    }

    /// <summary>The ships near enough to matter; early[i] = she is the one that gives way to number i.</summary>
    private List<Neighbour> Neighbours(SeaNpcState ship, ShipHull hull, ClientSession? closingOn, out List<bool> early)
    {
        long now = Now;
        (float x, float z) = ship.Position;
        var near = new List<Neighbour>();
        early = [];
        BoardingDirectory decks = BoardingDirectory.Of(_context);
        foreach (SeaNpcState other in _ships.Values)
        {
            if (other == ship || other.Dead || other.Gone || other.Definition.Scene != ship.Definition.Scene || other.Definition.Copy != ship.Definition.Copy) continue;
            (float ox, float oz) = other.Position;
            if (Hulls.Of(other.Definition.Model) is not { } size || Distance(x, z, ox, oz) > hull.Length + size.Length + 80f) continue;
            bool free = other.Definition.Sails && !IsDrifter(other.Definition) && other.HeldUntil <= now && other.ChargeUntil <= now && !decks.Holds(other);
            near.Add(new Neighbour(size, ox, oz, other.Mover.HeadingNow(), other.Mover.SpeedNow));
            early.Add(!free || other.Definition.Id < ship.Definition.Id);
        }
        foreach (ClientSession session in Sailors(ship.Definition))
        {
            // the captain she fights decides how close he comes (a boarder must not have to chase her), except after her own ram
            if (session == ship.Target && !(ship.Definition.Rams && now < ship.NextRamAt)) continue;
            if (session == closingOn || session.HelmHeld || !Fightable(session, ship.Definition) || Hulls.Of(session.ActiveShipModel) is not { } size) continue;
            (float ox, float oz) = session.Mover!.Now();
            if (ShipHulls.Clearance(hull, x, z, ship.Mover.HeadingNow(), size, ox, oz, session.Mover.HeadingNow()) >= 0f) continue;
            near.Add(new Neighbour(size, ox, oz, session.Mover.HeadingNow(), 0f));
            early.Add(false);
        }
        return near;
    }

    /// <summary>No other NPC ship lies in the water between a ship and the captain she is about to ram or board.</summary>
    private bool WayIn(SeaNpcState ship, float x, float z, float tx, float tz, float water)
    {
        float distance = Math.Max(0.1f, Distance(x, z, tx, tz));
        return water <= 0.5f || CourseClear(ship, x + (tx - x) / distance * water, z + (tz - z) / distance * water);
    }

    /// <summary>Whether a straight course would take a ship across another one that lies there now.</summary>
    private bool CourseClear(SeaNpcState ship, float gx, float gz)
    {
        if (Hulls.Of(ship.Definition.Model) is not { } hull || IsOceanScene(ship.Definition.Scene)) return true;
        (float x, float z) = ship.Position;
        float way = Distance(x, z, gx, gz);
        int course = (int)(Math.Atan2(gx - x, gz - z) * 1800.0 / Math.PI);
        // the water she sails over, as one long hull
        var track = new ShipHull(way + hull.Length, hull.Beam, way / 2f + hull.Middle);
        foreach (SeaNpcState other in _ships.Values)
        {
            if (other == ship || other.Dead || other.Gone || other.Definition.Scene != ship.Definition.Scene || other.Definition.Copy != ship.Definition.Copy) continue;
            (float ox, float oz) = other.Position;
            if (Hulls.Of(other.Definition.Model) is { } size && ShipHulls.Clearance(track, x, z, course, size, ox, oz, other.Mover.HeadingNow()) < 0f) return false;
        }
        return true;
    }

    private static (float X, float Z) Ahead(float x, float z, int heading, float distance)
    {
        double angle = heading * Math.PI / 1800.0;
        return (x + (float)Math.Sin(angle) * distance, z + (float)Math.Cos(angle) * distance);
    }

    /// <summary>Moves a ship that is about to appear across another one to the nearest free water.</summary>
    private void PlaceClear(SeaNpcDefinition definition)
    {
        if (!definition.Sails || IsDrifter(definition) || IsOceanScene(definition.Scene) || Hulls.Of(definition.Model) is not { } hull) return;
        List<SeaNpcState> others = _ships.Values.Where(s => !s.Dead && !s.Gone && s.Definition.Id != definition.Id
            && s.Definition.Scene == definition.Scene && s.Definition.Copy == definition.Copy).ToList();
        bool Free(float x, float z)
        {
            foreach (SeaNpcState other in others)
            {
                if (Hulls.Of(other.Definition.Model) is not { } size) continue;
                (float ox, float oz) = other.Position;
                if (ShipHulls.Clearance(hull, x, z, definition.Heading, size, ox, oz, other.Mover.HeadingNow()) < Combat.Ai.KeepClearDistance + hull.Beam) return false;
            }
            return true;
        }
        if (Free(definition.X, definition.Z)) return;
        NavGrid? grid = GridOf(definition.Scene);
        for (float ring = 10f; ring <= 120f; ring += 10f)
        {
            for (int i = 0; i < 12; i++)
            {
                (float x, float z) = Ahead(definition.X, definition.Z, definition.Heading + 900 + i * 300, ring);
                if (!Free(x, z) || grid != null && (!grid.IsWalkable(x, z) || !grid.LineOfSight(definition.X, definition.Z, x, z))) continue;
                definition.X = x;
                definition.Z = z;
                return;
            }
        }
    }
}
