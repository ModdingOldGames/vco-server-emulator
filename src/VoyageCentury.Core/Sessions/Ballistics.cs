namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Cannon-ball ballistics (docs/sea-and-sky.md "Ballistics"): a ball leaves the muzzle at height h with speed v0 and elevation
/// a and flies x = v0 t cos a, y = h + v0 t sin a - g t^2 / 2 with g = 9.81 (the engine's sea-AI rules, written from their
/// description). The range is where the ball comes down to the water (the positive root of y = 0); to hit a point at
/// distance d the gun takes the flatter of the two elevations that reach it (a mortar would take the steeper one), and the
/// ball lands after d / (v0 cos a) seconds. The server lands a volley after that time, so damage arrives when the client
/// sees the balls fall.
/// </summary>
public static class Ballistics
{
    public const float Gravity = 9.81f;

    /// <summary>Distance at which a ball fired at elevation (radians) from height h comes down to the water.</summary>
    public static float Range(float speed, float elevation, float height)
    {
        float t = FlightTimeToWater(speed, elevation, height);
        return speed * t * MathF.Cos(elevation);
    }

    /// <summary>Seconds until a ball fired at elevation from height h comes down to the water.</summary>
    public static float FlightTimeToWater(float speed, float elevation, float height)
    {
        float vy = speed * MathF.Sin(elevation);
        // h + vy t - g t^2 / 2 = 0, the positive root
        float disc = vy * vy + 2f * Gravity * MathF.Max(0f, height);
        return (vy + MathF.Sqrt(disc)) / Gravity;
    }

    /// <summary>The farthest any elevation reaches from height h (the elevation that gives it is a little under 45 degrees).</summary>
    public static float MaxRange(float speed, float height)
    {
        float best = 0f;
        for (int i = 0; i <= 900; i++)
            best = MathF.Max(best, Range(speed, i * MathF.PI / 3600f, height));
        return best;
    }

    /// <summary>The flatter elevation (radians) that lands a ball from height h at distance d on the water, or null when d is
    /// out of reach. <paramref name="steep"/> takes the other root (a mortar's lob).</summary>
    public static float? Elevation(float speed, float distance, float height, bool steep = false)
    {
        if (distance <= 0f) return 0f;
        // with T = tan a: g d^2 / (2 v^2) (1 + T^2) - d T - h = 0
        float k = Gravity * distance * distance / (2f * speed * speed);
        float a = k, b = -distance, c = k - height;
        float disc = b * b - 4f * a * c;
        if (disc < 0f || a <= 0f) return null;
        float root = MathF.Sqrt(disc);
        float t = steep ? (-b + root) / (2f * a) : (-b - root) / (2f * a);
        return MathF.Atan(t);
    }

    /// <summary>Seconds a ball takes to land at distance d (aimed at the flatter elevation), or null when out of reach.</summary>
    public static float? FlightTime(float speed, float distance, float height)
    {
        float? elevation = Elevation(speed, distance, height);
        if (elevation == null) return null;
        return distance / MathF.Max(0.01f, speed * MathF.Cos(elevation.Value));
    }

    /// <summary>Points along the flat-aim arc from a gun port at (fx, height, fz) to the water at (tx, landY, tz), for a
    /// line-of-sight test over land (the ball flies above the straight line, so a low reef does not stop it). Null when out
    /// of reach.</summary>
    public static List<System.Numerics.Vector3>? Arc(float fx, float fz, float tx, float tz, float speed, float height, float landY = 0.5f, int segments = 8)
    {
        float dx = tx - fx, dz = tz - fz;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        float? elevation = Elevation(speed, distance, height - landY);
        if (elevation == null) return null;
        float vx = speed * MathF.Cos(elevation.Value), vy = speed * MathF.Sin(elevation.Value);
        float time = distance / MathF.Max(0.01f, vx);
        var points = new List<System.Numerics.Vector3>(segments + 1);
        for (int i = 0; i <= segments; i++)
        {
            float t = time * i / segments;
            float share = distance <= 0f ? 0f : vx * t / distance;
            points.Add(new System.Numerics.Vector3(fx + dx * share, height + vy * t - Gravity * t * t / 2f, fz + dz * share));
        }
        return points;
    }

    /// <summary>The elevation (radians, at most 45 degrees) whose range is the given one, or null when the speed cannot reach
    /// it from that height.</summary>
    public static float? ElevationForRange(float speed, float range, float height) => Elevation(speed, range, height);
}
