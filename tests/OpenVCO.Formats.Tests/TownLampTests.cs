using System.Numerics;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Tests;

/// <summary>Every street lamp of the 0.70 towns has a light (docs/city-life.md "Street lamps").</summary>
public class TownLampTests
{
    // object and file names of lamps in the scene models; the posts and hooks share them, so a light within reach counts
    private static readonly Regex LampName = new("ludeng|guadeng|denglong|dengzhao|huoba", RegexOptions.IgnoreCase);

    private static List<(int Id, List<(string File, GmModel Model, bool Visible)> Models)> Towns()
    {
        var loc = ClientInstall.Locator;
        var towns = new List<(int, List<(string, GmModel, bool)>)>();
        foreach (string file in Directory.EnumerateFiles(ClientInstall.Resource("ini/scenes"), "*.ini"))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out int id) || !TownLamps.IsTown(id)) continue;
            var scene = SceneDefinition.Load(file);
            var models = new List<(string, GmModel, bool)>();
            foreach (var entry in scene.Models)
                foreach (string path in new[] { loc.FindSceneModel(entry)?.Path, loc.FindSceneModel(entry, "night")?.Path }.OfType<string>().Distinct())
                    try { models.Add((entry.FileName, GmModel.Load(path), entry.Visible)); } catch (Exception) { }
            towns.Add((id, models));
        }
        return towns;
    }

    [Client070Fact]
    public void Every_lamp_model_and_lamp_label_of_a_town_has_a_light()
    {
        using var _ = ClientInstall.Use070();
        var dark = new List<string>();
        var counts = new SortedDictionary<int, int>();
        foreach (var (id, models) in Towns())
        {
            var lamps = TownLamps.Find(id, models);
            if (lamps.Count > 0) counts[id] = lamps.Count;
            foreach (var (file, model, visible) in models)
            {
                foreach (var label in model.Labels)
                    if (label.NodeName is { } node && node.StartsWith("group_", StringComparison.OrdinalIgnoreCase) && !TownLamps.IsLightGroup(node) && !NotLights.Contains(node.ToLowerInvariant()))
                        dark.Add($"{id} label {node}");
                // Genoa's "guadeng" objects hold the goods of the whole market; its lamps are covered by the count below
                if (!visible || id == 1018001 && file == "smallmodel") continue;
                foreach (var o in model.Objects)
                {
                    if (id == 1054001 && o.Name == "denglong05") continue; // a shop banner in Seoul
                    if (o.TriangleCount <= 0 || o.BufferIndex < 0 || !LampName.IsMatch(file + "/" + o.Name)) continue;
                    foreach (var (min, max, points) in TownLamps.Pieces(model, o))
                    {
                        var middle = (min + max) / 2;
                        if (points >= 8 && !lamps.Any(l => Vector3.Distance(Vector3.Clamp(l.Position, min, max), l.Position) < 3f))
                            dark.Add(FormattableString.Invariant($"{id} {file}/{o.Name} {points} at {middle.X:0.0} {middle.Y:0.0} {middle.Z:0.0}"));
                    }
                }
            }
        }
        Assert.True(dark.Count == 0, dark.Count + " lamps without a light: " + string.Join("; ", dark.Distinct().Take(60)));
        // the counted lamps of the towns; a change of the table in TownLamps that loses a town's lamps shows here
        string found = string.Join(" ", counts.Select(c => c.Key + ":" + c.Value));
        Assert.Equal(Counted, found);
    }

    private static readonly HashSet<string> NotLights = new();
    private const string Counted = "1001001:30 1001002:16 1003001:23 1003002:16 1004001:52 1004002:21 1007001:34 1007002:15 1008001:9 1010001:17 1011001:30 1011002:17 1011999:2 1012001:57 1012002:14 1016001:25 1016002:19 1016999:1 1018001:33 1018002:10 1022001:37 1022002:18 1024001:30 1024002:10 1026001:17 1026002:6 1030001:16 1030002:7 1032001:13 1032002:9 1033001:13 1033002:5 1034001:23 1034002:19 1035001:31 1035002:6 1036001:10 1036002:5 1037001:17 1038002:7 1039002:15 1040002:27 1041002:9 1042002:5 1043002:12 1044002:9 1045002:10 1046002:15 1047002:9 1048002:13 1049002:11 1050002:47 1051002:5 1052002:12 1053002:9 1054001:33 1054007:14 1055002:28 1056002:32 1057002:26 1058001:25 1059001:5 1060001:1 1503001:8 1509011:17 1603002:76 1603003:27 1603011:23 1702004:47 1703001:1 1703002:12 1703003:22 1703004:23";
}
