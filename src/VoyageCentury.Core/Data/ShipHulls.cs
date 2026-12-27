using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>The size of a ship's hull at the water: a rounded bar along her heading, Middle units ahead of her track point.</summary>
public readonly record struct ShipHull(float Length, float Beam, float Middle);

/// <summary>
/// data/game/ship-sizes.json: how large each ship model is at the water, so that rams strike and boarders lie alongside where
/// the drawn hulls touch, and NPC ships keep clear of each other (docs/sea-combat.md, Hull sizes). A model that is not
/// listed has no size: the fixed distances of the rules apply to it.
/// </summary>
public sealed class ShipHulls
{
    public const string File = "ship-sizes.json";

    private sealed class SizesFile
    {
        public Dictionary<int, float[]> Hulls { get; set; } = [];
    }

    private readonly Dictionary<int, ShipHull> _hulls;

    public ShipHulls(Dictionary<int, ShipHull> hulls) => _hulls = hulls;

    public static ShipHulls Load(EmulatorSettings settings)
    {
        var hulls = new Dictionary<int, ShipHull>();
        string path = settings.Resolve(Path.Combine("data", "game", File));
        try
        {
            if (System.IO.File.Exists(path))
                foreach ((int model, float[] size) in JsonSerializer.Deserialize<SizesFile>(System.IO.File.ReadAllText(path), EmulatorSettings.Json)?.Hulls ?? [])
                    if (size.Length == 3 && size[1] > 0 && size[0] >= size[1]) hulls[model] = new ShipHull(size[0], size[1], size[2]);
                    else Log.Warn("Sea", $"{File}: bad size of {model}");
        }
        catch (Exception exception)
        {
            Log.Warn("Sea", $"{File} unreadable: {exception.Message}");
        }
        // a company ship whose model has not been measured yet is as large as the 0.70 hull that stands in for it
        foreach (CompanyShipLine line in CompanyShipBook.For(settings).Lines)
            foreach ((int model, int stock) in line.Hulls.Zip(line.Stock))
                if (!hulls.ContainsKey(model) && hulls.TryGetValue(stock, out ShipHull size)) hulls[model] = size;
        return new ShipHulls(hulls);
    }

    public ShipHull? Of(int model) => _hulls.TryGetValue(model, out ShipHull hull) ? hull : null;

    /// <summary>The distance between the track points at which hull B, lying from A in the direction (ux, uz), just touches A.
    /// Headings in tenths of a degree. 0 when a size is unknown.</summary>
    public float Contact(int modelA, int headingA, int modelB, int headingB, float ux, float uz)
    {
        if (Of(modelA) is not { } a || Of(modelB) is not { } b) return 0f;
        float far = (a.Length + b.Length) / 2f + Math.Abs(a.Middle) + Math.Abs(b.Middle);
        float Gap(float d) => Clearance(a, 0f, 0f, headingA, b, ux * d, uz * d, headingB);
        const float Step = 1f;
        for (float d = far; d > 0f; d -= Step)
        {
            if (Gap(d) > 0f) continue;
            float touching = d, clear = d + Step;
            for (int i = 0; i < 6; i++)
            {
                float middle = (touching + clear) / 2f;
                if (Gap(middle) > 0f) clear = middle;
                else touching = middle;
            }
            return clear;
        }
        return 0f;
    }

    /// <summary>Open water between two hulls; negative when they overlap.</summary>
    public static float Clearance(ShipHull a, float ax, float az, int headingA, ShipHull b, float bx, float bz, int headingB)
    {
        (float X, float Z, float DX, float DZ) one = Keel(a, ax, az, headingA), two = Keel(b, bx, bz, headingB);
        return Between(one, two) - (a.Beam + b.Beam) / 2f;
    }

    /// <summary>The line inside the hull that keeps half a beam from her sides and ends: start and extent.</summary>
    private static (float X, float Z, float DX, float DZ) Keel(ShipHull hull, float x, float z, int heading)
    {
        double angle = heading * Math.PI / 1800.0;
        float sin = (float)Math.Sin(angle), cos = (float)Math.Cos(angle), line = hull.Length - hull.Beam;
        float aft = hull.Middle - line / 2f;
        return (x + sin * aft, z + cos * aft, sin * line, cos * line);
    }

    private static float Between((float X, float Z, float DX, float DZ) a, (float X, float Z, float DX, float DZ) b)
    {
        float cross = a.DX * b.DZ - a.DZ * b.DX, ox = b.X - a.X, oz = b.Z - a.Z;
        if (Math.Abs(cross) > 1e-4f)
        {
            float s = (ox * b.DZ - oz * b.DX) / cross, t = (ox * a.DZ - oz * a.DX) / cross;
            if (s is >= 0f and <= 1f && t is >= 0f and <= 1f) return 0f;
        }
        return MathF.Min(
            MathF.Min(ToLine(a.X, a.Z, b), ToLine(a.X + a.DX, a.Z + a.DZ, b)),
            MathF.Min(ToLine(b.X, b.Z, a), ToLine(b.X + b.DX, b.Z + b.DZ, a)));
    }

    private static float ToLine(float x, float z, (float X, float Z, float DX, float DZ) line)
    {
        float square = line.DX * line.DX + line.DZ * line.DZ;
        float t = square < 1e-6f ? 0f : Math.Clamp(((x - line.X) * line.DX + (z - line.Z) * line.DZ) / square, 0f, 1f);
        float dx = x - line.X - t * line.DX, dz = z - line.Z - t * line.DZ;
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
