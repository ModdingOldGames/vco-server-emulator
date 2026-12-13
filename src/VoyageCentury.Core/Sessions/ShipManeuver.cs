namespace VoyageCentury.Core.Sessions;

/// <summary>One straight leg of a ship manoeuvre, sent as one 0x2a: the original client moves the ship in a straight line
/// from (FromX, FromZ) to (ToX, ToZ) at Speed and swings its bow at |Turn| tenths of a degree per second towards the
/// leg's direction; the sign of Turn is the side the ship heels to (docs/original-client-reference.md "Ship movement").</summary>
public readonly record struct ManeuverLeg(float FromX, float FromZ, float ToX, float ToZ, float Speed, int StartHeading, int EndHeading, int Turn)
{
    public float Length => MathF.Sqrt((ToX - FromX) * (ToX - FromX) + (ToZ - FromZ) * (ToZ - FromZ));

    public float Seconds => Length / MathF.Max(0.01f, Speed);
}

/// <summary>Handling of one ship for <see cref="ShipManeuver.Plan"/>.</summary>
public sealed class ManeuverSettings
{
    /// <summary>Speed the ship sails at (units/s).</summary>
    public float CruiseSpeed { get; set; } = 10f;

    /// <summary>Rate of turn, tenths of a degree per second (the wire's TURN field).</summary>
    public int TurnRate { get; set; } = 150;

    /// <summary>Way the ship has on when the order is given (0 = at rest).</summary>
    public float StartSpeed { get; set; }

    /// <summary>Seconds from rest to (95% of) cruise speed: the way she gathers approaches the ordered speed exponentially at
    /// a rate of 3 / AccelerationSeconds per second (per-axis inertia, docs/sea-and-sky.md "Ship inertia").</summary>
    public float AccelerationSeconds { get; set; } = 4f;

    /// <summary>Seconds from cruise speed to (5% of) rest with the sails let fly: the way decays at 3 / DecelerationSeconds per
    /// second. Also the braking distance: v x DecelerationSeconds / 3.</summary>
    public float DecelerationSeconds { get; set; } = 3f;

    /// <summary>Seconds the bow takes to reach (95% of) the rate of turn once the helm is put over.</summary>
    public float TurnAccelerationSeconds { get; set; } = 1.2f;

    /// <summary>Seconds the bow's swing takes to die away (to 5%) once the helm is centred; the predicted remaining swing
    /// (rate x TurnDecelerationSeconds / 3) is what makes her meet the helm before the bow reaches the course.</summary>
    public float TurnDecelerationSeconds { get; set; } = 0.9f;

    /// <summary>Rate the bow is already swinging at when the order is given (signed tenths of a degree per second, + to
    /// starboard).</summary>
    public int StartTurn { get; set; }

    /// <summary>Arrival margin in seconds of cruise (the engine's sea AI uses 20 m): the sails are let fly once the braking
    /// distance is within 5% of this margin of the distance to go, and she coasts in on the decay.</summary>
    public float ArrivalMarginSeconds { get; set; } = 1.5f;

    /// <summary>Slowest the ship sails while turning hard (share of cruise speed): a tight turn is sailed slower, so its
    /// radius (speed / rate of turn) shrinks.</summary>
    public float SteerageShare { get; set; } = 0.25f;

    /// <summary>Speed share left when the ship arrives (she glides the last metres, she does not stop dead).</summary>
    public float ArrivalShare { get; set; } = 0.2f;

    /// <summary>Longest leg while the bow is swinging or the speed is changing (seconds); straight legs at a steady speed are
    /// one leg each.</summary>
    public float LegSeconds { get; set; } = 0.4f;

    /// <summary>Most the bow swings in one leg (degrees): a fast-turning ship (the world map) sends shorter legs, so the
    /// arc is not drawn as a polygon.</summary>
    public float LegDegrees { get; set; } = 10f;
}

/// <summary>
/// Ship kinematics shared by the server's dead reckoning and the legs it sends: the bow swings at the ship's rate of turn,
/// the ship always moves along her bow (an arc while turning, radius = speed / rate of turn), she gathers way and loses it
/// with an acceleration, and corners of a route are taken as arcs that start before the corner. The result is a chain of
/// short straight legs (chords of the arcs) which the original client draws as an arc, because it moves every object in a
/// straight line from one 0x2a to the next and only turns the bow at the TURN rate (RE of GameProj.dll, see
/// docs/original-client-reference.md "Ship movement").
/// </summary>
public static class ShipManeuver
{
    private const float Step = 0.05f;
    private const float MaxSeconds = 900f;

    /// <summary>Slowest way (share of cruise) a ship keeps while she turns onto a goal too close for her steerage circle
    /// [estimate: no 0.70 figure; the original's sea AI stops near a point and re-routes, the server must end on it].</summary>
    private const float CrawlShare = 0.05f;

    /// <summary>Most the bow may swing in one plan (degrees) before the rest is given up as one straight leg: a goal she
    /// still cannot take is not orbited (one and a half turns is more than any reachable goal needs).</summary>
    private const double MaxSwingDegrees = 540.0;

    /// <summary>Plans the legs from (x, z) with the bow on heading (tenths of a degree, 0 = +Z, clockwise) through the
    /// waypoints. With a clearance test (from x, from z, to x, to z) every leg must pass it, else null is returned.
    /// The last leg ends exactly on the last waypoint.
    /// <para>Handling follows the engine's ship rules, written from their description (docs/sea-and-sky.md "Ship
    /// inertia"): speed and rate of turn are two axes that each approach their ordered value exponentially (gathering way
    /// at the acceleration rate, losing it at the deceleration rate when nothing is ordered); the helm is scaled by how far
    /// off course the bow is (full helm from 90 degrees off, a tenth of it when nearly on course) and centred as soon as the
    /// predicted remaining swing covers the angle still to turn; a hard turn (more than about 40 degrees off) is sailed at half
    /// speed; and the sails are shortened when the braking distance reaches the distance to go, so she coasts in.</para></summary>
    public static List<ManeuverLeg>? Plan(float x, float z, int heading, IReadOnlyList<(float X, float Z)> waypoints, ManeuverSettings settings,
        Func<float, float, float, float, bool>? clear = null)
    {
        var legs = new List<ManeuverLeg>();
        if (waypoints.Count == 0) return legs;
        float cruise = MathF.Max(0.1f, settings.CruiseSpeed);
        int rate = Math.Clamp(settings.TurnRate, 1, 36000);
        double omega = rate * Math.PI / 1800.0;
        float steerage = MathF.Max(0.2f, cruise * Math.Clamp(settings.SteerageShare, 0.02f, 1f));
        float arrival = MathF.Max(0.2f, cruise * Math.Clamp(settings.ArrivalShare, 0.02f, 1f));
        // exponential approach rates (per second): 95% of the way in the given seconds
        float accel = 3f / MathF.Max(0.05f, settings.AccelerationSeconds);
        float brake = 3f / MathF.Max(0.05f, settings.DecelerationSeconds);
        double turnAccel = 3.0 / Math.Max(0.05, settings.TurnAccelerationSeconds);
        double turnBrake = 3.0 / Math.Max(0.05, settings.TurnDecelerationSeconds);
        float margin = MathF.Max(1f, cruise * MathF.Max(0.1f, settings.ArrivalMarginSeconds));
        float legSeconds = Math.Clamp(settings.LegSeconds, Step, 5f);
        // a leg while turning lasts at most LegDegrees of swing at the full rate (at least two steps)
        float turnSeconds = Math.Clamp((float)(settings.LegDegrees * Math.PI / 180.0 / omega), Step * 2f, legSeconds);

        double th = heading * Math.PI / 1800.0;
        double w = Math.Clamp(settings.StartTurn * Math.PI / 1800.0, -omega, omega);
        float v = Math.Clamp(settings.StartSpeed, 0f, cruise);
        double px = x, pz = z;
        int index = 0;

        // the leg being built
        double lx = px, lz = pz, lth = th;
        float lv = v, lt = 0f;
        int lsign = 0;

        void Close(int sign)
        {
            float length = (float)Math.Sqrt((px - lx) * (px - lx) + (pz - lz) * (pz - lz));
            if (length > 1e-3f && lt > 0f)
            {
                float speed = MathF.Max(0.05f, length / lt);
                int start = Tenths(lth), end = Tenths(th);
                int swing = Math.Abs(WrapTenths(end - start));
                int legSign = swing == 0 ? 0 : TurnSign(start, end) != 0 ? TurnSign(start, end) : sign;
                // the wire's TURN is the bow's mean rate over the chord, so the client's swing ends with the chord
                int turn = legSign == 0 ? 0 : legSign * Math.Clamp((int)Math.Round(swing / lt), 1, rate);
                legs.Add(new ManeuverLeg((float)lx, (float)lz, (float)px, (float)pz, speed, start, end, turn));
            }
            lx = px; lz = pz; lth = th; lv = v; lt = 0f; lsign = 0;
        }

        // route length still to go after waypoint i (the straight legs between the remaining waypoints)
        var after = new double[waypoints.Count];
        for (int i = waypoints.Count - 2; i >= 0; i--)
        {
            double ox = waypoints[i + 1].X - waypoints[i].X, oz = waypoints[i + 1].Z - waypoints[i].Z;
            after[i] = after[i + 1] + Math.Sqrt(ox * ox + oz * oz);
        }

        float elapsed = 0f;
        double swung = 0.0;
        while (true)
        {
            (float tx, float tz) = waypoints[index];
            bool last = index == waypoints.Count - 1;
            double dx = tx - px, dz = tz - pz;
            double d = Math.Sqrt(dx * dx + dz * dz);
            if (!last)
            {
                // a corner is cut by the lead of an arc of the current radius tangent to both legs
                (float nx, float nz) = waypoints[index + 1];
                double ox = nx - tx, oz = nz - tz;
                double outLength = Math.Sqrt(ox * ox + oz * oz);
                double corner = d > 1e-6 && outLength > 1e-6 ? Math.Abs(Wrap(Math.Atan2(ox, oz) - Math.Atan2(dx, dz))) : 0.0;
                double radius = Math.Max(v, steerage) / omega;
                double lead = Math.Min(radius * Math.Tan(Math.Min(corner, 2.97) / 2.0), outLength * 0.5);
                if (d <= Math.Max(lead, v * Step * 1.5) || outLength < 1e-6)
                {
                    index++;
                    continue;
                }
            }
            else if (d <= Math.Max(0.02, v * Step * 1.01))
            {
                px = tx; pz = tz;
                lt += (float)(d / Math.Max(0.05f, v));
                Close(lsign);
                return Validate(legs, clear);
            }

            double bearing = Math.Atan2(dx, dz);
            double diff = Wrap(bearing - th);

            // --- the helm: scaled by alignment, centred once the predicted swing covers the angle to go ---
            double dot = Math.Cos(diff);
            double helm = dot > 0 ? 1.0 - 0.9 * dot : 1.0;
            // ... but never less helm than the circle through the target needs (else she would sail past it and circle:
            // the server must end on the goal, where the engine's AI only stops near it and re-routes)
            double through = 2.0 * Math.Max(v, 0.05f) * Math.Sin(Math.Min(Math.Abs(diff), Math.PI / 2)) / Math.Max(1e-3, d);
            double rateWanted = Math.Min(omega, Math.Max(omega * helm, through * 1.25));
            double targetW;
            if (Math.Abs(diff) < 1e-3) targetW = 0;
            else if (Math.Abs(w) / turnBrake >= Math.Abs(diff) && Math.Sign(w) == Math.Sign(diff)) targetW = 0;
            else targetW = Math.Sign(diff) * rateWanted;
            double kw = Math.Min(1.0, (targetW != 0 ? turnAccel : turnBrake) * Step);
            w += (targetW - w) * kw;
            // never swing past the course in one step
            if (Math.Abs(w * Step) > Math.Abs(diff) && Math.Sign(w) == Math.Sign(diff)) w = diff / Step;

            // --- the sails: shortened when the braking distance reaches the distance to go ---
            double toGo = d + after[index];
            float braking = v / brake;
            // (the engine's AI shortens sail from braking distance + margin and lets fly within half the margin, then stops
            // near the point; the server must end on the goal, so she lets fly when the braking distance reaches the
            // distance to go and coasts in on the decay)
            float throttle = braking >= toGo - margin * 0.05f ? 0f : 1f;
            if (helm > 0.3) throttle *= 0.5f;
            float target = throttle * cruise;
            float turnCap = float.MaxValue;
            if (Math.Abs(diff) > 1e-3)
            {
                // the circle through the target tangent to the bow: sailed faster than radius * rate the ship would circle
                // round the target, so she slows down to take it (a click behind the stern turns her round at steerage way)
                double need = d / (2.0 * Math.Sin(Math.Min(Math.Abs(diff), Math.PI - 1e-3)));
                // a goal inside the turning circle at steerage way (a click close beside or behind her) is taken at a crawl:
                // she slows below steerage until the circle through it fits, instead of circling it for ever
                float crawl = MathF.Max(0.05f, cruise * CrawlShare);
                float fits = (float)(need * omega) * 0.9f;
                turnCap = fits >= steerage ? fits : MathF.Max(crawl, fits);
                target = MathF.Min(target, turnCap);
            }
            if (throttle <= 0f) v += (0f - v) * MathF.Min(1f, brake * Step);
            else v += (target - v) * MathF.Min(1f, accel * Step);
            // she glides the last metres rather than stopping short of the goal
            if (throttle < 1f && last) v = MathF.Max(v, MathF.Min(arrival, turnCap));
            // never faster than the circle through the goal allows (she backs her sails: braking at twice the coasting rate)
            if (v > turnCap) v += (turnCap - v) * MathF.Min(1f, brake * 2f * Step);
            v = Math.Clamp(v, 0.05f, cruise);

            double turn = w * Step;
            int sign = Math.Abs(turn) > 1e-6 ? Math.Sign(turn) : 0;
            if (lt > 0f && (sign != lsign || (sign != 0 && lt >= turnSeconds - Step * 0.5f) || (MathF.Abs(v - lv) > cruise * 0.12f && lt >= legSeconds)))
                Close(lsign);
            lsign = sign;
            double mid = th + turn / 2.0;
            px += Math.Sin(mid) * v * Step;
            pz += Math.Cos(mid) * v * Step;
            th += turn;
            swung += Math.Abs(turn);
            lt += Step;
            elapsed += Step;
            if (elapsed > MaxSeconds || swung * 180.0 / Math.PI > MaxSwingDegrees)
            {
                // never reached (a target the ship keeps circling): the rest is one straight leg
                Close(lsign);
                legs.Add(new ManeuverLeg((float)px, (float)pz, waypoints[^1].X, waypoints[^1].Z, cruise, Tenths(th), Tenths(th), 0));
                return Validate(legs, clear);
            }
        }
    }

    /// <summary>Braking distance of a ship making <paramref name="speed"/> with the sails let fly (exponential decay at
    /// 3 / DecelerationSeconds per second).</summary>
    public static float BrakingDistance(float speed, ManeuverSettings settings) => speed * MathF.Max(0.05f, settings.DecelerationSeconds) / 3f;

    /// <summary>Angle (degrees) the bow still swings once the helm is centred at a rate of turn (tenths per second).</summary>
    public static float RemainingSwing(int turnTenths, ManeuverSettings settings) => MathF.Abs(turnTenths) / 10f * MathF.Max(0.05f, settings.TurnDecelerationSeconds) / 3f;

    /// <summary>The legacy straight course: one leg per waypoint, the bow swinging at the rate towards each.</summary>
    public static List<ManeuverLeg> Straight(float x, float z, int heading, IReadOnlyList<(float X, float Z)> waypoints, float speed, int rate)
    {
        var legs = new List<ManeuverLeg>();
        int current = heading;
        foreach ((float tx, float tz) in waypoints)
        {
            if (MathF.Abs(tx - x) < 1e-4f && MathF.Abs(tz - z) < 1e-4f) continue;
            int next = Tenths(Math.Atan2(tx - x, tz - z));
            legs.Add(new ManeuverLeg(x, z, tx, tz, speed, current, next, TurnSign(current, next) * rate));
            (x, z, current) = (tx, tz, next);
        }
        return legs;
    }

    /// <summary>-1, 0 or 1: the side the bow swings to from one heading to another (tenths), the short way round.</summary>
    public static int TurnSign(int from, int to)
    {
        int d = ((to - from) % 3600 + 3600) % 3600;
        if (d > 1800) d -= 3600;
        return Math.Abs(d) <= 2 ? 0 : Math.Sign(d);
    }

    /// <summary>Heading in tenths of a degree (0..3599) of an angle in radians.</summary>
    public static int Tenths(double radians)
    {
        int t = (int)Math.Round(radians * 1800.0 / Math.PI) % 3600;
        return t < 0 ? t + 3600 : t;
    }

    private static List<ManeuverLeg>? Validate(List<ManeuverLeg> legs, Func<float, float, float, float, bool>? clear)
    {
        if (clear == null) return legs;
        foreach (ManeuverLeg leg in legs)
            if (!clear(leg.FromX, leg.FromZ, leg.ToX, leg.ToZ)) return null;
        return legs;
    }

    private static int WrapTenths(int tenths)
    {
        tenths %= 3600;
        if (tenths > 1800) tenths -= 3600;
        if (tenths <= -1800) tenths += 3600;
        return tenths;
    }

    private static double Wrap(double radians)
    {
        while (radians > Math.PI) radians -= 2 * Math.PI;
        while (radians <= -Math.PI) radians += 2 * Math.PI;
        return radians;
    }
}
