using System.Numerics;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Models;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sea map ship size (owner 2026-12-24: high-tier ships too big on the sea map): every small world-map ship model of the 0.70
/// install (models/object/6011NNN.gm) drawn through OceanShipScale stays within the longest and tallest ship of the launch
/// block scene 1000001 preloads first, and the ships already within it keep their 0.70 size.
/// </summary>
public sealed class OceanShipScaleTests
{
    private static Dictionary<int, Vector3> Models()
    {
        string dir = Path.Combine(TestEnvironment.ClientPath!, "resource", "MODELS", "object");
        if (!Directory.Exists(dir)) dir = Path.Combine(TestEnvironment.ClientPath!, "resource", "models", "object");
        var found = new Dictionary<int, Vector3>();
        foreach (string file in Directory.GetFiles(dir, "6011*.gm", SearchOption.TopDirectoryOnly))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out int model) || !OceanShipScale.IsWorldMapShip(model)) continue;
            found[model] = GmModel.Load(file).BoundsSize;
        }
        return found;
    }

    [Client070InstallFact]
    public void The_ceiling_is_the_longest_and_tallest_ship_of_the_launch_block()
    {
        string ini = File.ReadAllText(Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "scenes", "1000001.ini"));
        // premodel2 .. premodel24: the ships scene 1000001 preloads first (premodel25 is the battlefield marker 6011099)
        var launch = Regex.Matches(ini, @"premodel(\d+)\s*=\s*object\\(6011\d{3});", RegexOptions.IgnoreCase)
            .Where(m => int.Parse(m.Groups[1].Value) is >= 2 and <= 24).Select(m => int.Parse(m.Groups[2].Value)).ToList();
        Assert.Equal(23, launch.Count);
        var models = Models();
        Assert.Equal(OceanShipScale.MaxLength, launch.Max(m => models[m].Z), 3);
        Assert.Equal(OceanShipScale.MaxHeight, launch.Max(m => models[m].Y), 2);
    }

    [Client070InstallFact]
    public void Every_world_map_ship_fits_under_the_ceiling_and_smaller_ones_keep_their_size()
    {
        var models = Models();
        Assert.True(models.Count >= 50, $"only {models.Count} world-map ship models found");
        foreach ((int model, Vector3 size) in models)
        {
            float f = OceanShipScale.Factor(size);
            Assert.True(size.Z * f <= OceanShipScale.MaxLength + 1e-3f, $"{model} drawn {size.Z * f} long");
            Assert.True(size.Y * f <= OceanShipScale.MaxHeight + 1e-3f, $"{model} drawn {size.Y * f} high");
            if (size.Z <= OceanShipScale.MaxLength && size.Y <= OceanShipScale.MaxHeight) Assert.Equal(1f, f);
            else Assert.True(f < 1f && (size.Z * f >= OceanShipScale.MaxLength - 1e-3f || size.Y * f >= OceanShipScale.MaxHeight - 1e-3f),
                $"{model} shrunk more than needed ({f})");
        }
        // the owner's examples: the tier 11-12 multi-masts and the rank 11-13 pirates' 6011016 come down, the starter stays
        foreach (int big in new[] { 6011016, 6011021, 6011027, 6011045, 6011062, 6011063, 6011064, 6011066 })
            Assert.True(OceanShipScale.Factor(models[big]) < 1f, $"{big} not scaled");
        Assert.Equal(1f, OceanShipScale.Factor(models[6011001]));
        Assert.Equal(1f, OceanShipScale.Factor(models[6011029]));
    }
}
