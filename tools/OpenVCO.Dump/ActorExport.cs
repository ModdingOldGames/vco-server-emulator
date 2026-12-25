using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;

namespace OpenVCO.Dump;

/// <summary>
/// actor2gltf: an assembled actor (ini/objects recipe + appearance properties) in bind pose as one static glTF, rigid
/// parts placed at their labels.
/// </summary>
public static class ActorExport
{
    /// <summary>Appearance of a new female character of role 3001002 in the default look.</summary>
    public static readonly Dictionary<string, int> FemaleDefaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Face"] = 3102002, ["BodyType"] = 3402002, ["Hair"] = 0, ["HairColor"] = 0, ["TexColor"] = 0,
        ["Hat"] = 0, ["CapColor"] = 0, ["LeftHand"] = 0, ["RightHand"] = 0, ["ArmToxicLevel"] = 0,
    };

    public static int Run(ResourceLocator locator, int objectId, string output, Dictionary<string, string> opts)
    {
        var props = new Dictionary<string, int>(FemaleDefaults, StringComparer.OrdinalIgnoreCase);
        if (opts.TryGetValue("set", out string? set))
            foreach (string pair in set.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = pair.Split('=', 2);
                if (kv.Length == 2) props[kv[0].Trim()] = int.Parse(kv[1].Trim(), CultureInfo.InvariantCulture);
            }

        var recipe = new ActorResolver(locator).Resolve(objectId, props) ?? throw new FileNotFoundException("no ini/objects/" + objectId + ".ini");
        Skeleton? skeleton = null;
        if (recipe.AnPath != null)
        {
            var an = AnFile.Load(recipe.AnPath);
            var bon = recipe.BonPath != null ? BonFile.Load(recipe.BonPath) : null;
            if (bon != null && bon.BoneCount != an.BoneCount) bon = null;
            skeleton = new Skeleton(an, bon);
        }
        var models = new List<(ActorPart Part, GmModel Model)>();
        foreach (var part in recipe.Parts)
        {
            try
            {
                GmModel gm = GmModel.Load(part.ModelPath);
                HeadRepairs.Apply(part.ModelPath, gm);
                models.Add((part, gm));
            }
            catch (Exception e) when (e is IOException or FormatException) { Console.Error.WriteLine($"  {part.ModelPath}: {e.Message}"); }
        }
        var glb = new Glb();
        var exporter = new GltfExporter(glb) { Verbose = opts.ContainsKey("verbose") };
        foreach (var (part, gm) in models)
        {
            if (!part.Visible) continue;
            string name = Path.GetFileNameWithoutExtension(part.ModelPath);
            bool rigid = part.Kind == ActorPartKind.Rigid || !gm.IsSkinned;
            string folder = Path.GetDirectoryName(part.ModelPath) ?? ".";
            int mesh = exporter.AddMesh(gm, name, t => locator.FindTexture(t, part.TextureFolders, part.ModelFolder) ?? Near(folder, t), vertexColors: false, doubleSided: true);
            var node = new JsonObject { ["name"] = (part.Section.Length > 0 ? part.Section + ":" : "") + name, ["mesh"] = mesh };
            if (rigid && skeleton != null)
            {
                var label = FindLabel(models, part.Point);
                if (label != null) node["matrix"] = new JsonArray(GltfExporter.MirrorMatrix(label.Matrix).Select(f => (JsonNode)f).ToArray());
            }
            glb.AddNode(node, root: true);
            Console.WriteLine($"  {part}");
        }
        foreach (string n in recipe.Notes) Console.WriteLine("  note: " + n);
        File.WriteAllBytes(output, glb.ToBytes());
        Console.WriteLine($"actor {objectId}: missing textures {exporter.MissingTextures} -> {output}");
        return 0;
    }

    private static GmLabel? FindLabel(List<(ActorPart Part, GmModel Model)> models, string? point)
    {
        if (string.IsNullOrEmpty(point)) return null;
        foreach (var (_, gm) in models)
            foreach (var l in gm.Labels)
                if (string.Equals(l.Name, point, StringComparison.OrdinalIgnoreCase)) return l;
        return null;
    }

    private static string? Near(string folder, string texture)
    {
        string candidate = Path.Combine(folder, texture + ".tx");
        return File.Exists(candidate) ? candidate : null;
    }
}
