using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Formats;

namespace VoyageCentury.Core.Data;

/// <summary>Everybody an expedition shows must have a body: 0.70 names some figures in an ini whose model was never delivered, and such a person
/// would be a name in the air. Needs the player's own 0.70 files, so it is asked by the map tool and a test, not by the server.</summary>
public static class OverlandModels
{
    /// <summary>Animals of our own that are made: donkey, mule, horse, camel, ox, bull, buffalo, two hyenas, monkey, Barbary ape, baboon.</summary>
    public static bool Ours(int model) => model is >= 4998191 and <= 4998197 or >= 4998901 and <= 4998905;

    /// <summary>The model is there, by its own number or by the one its ini names; "01" is the body where the first is only a block.</summary>
    public static bool Has(ResourceLocator game, int model)
    {
        if (Ours(model)) return true;
        string ini = game.Find($"ini/objects/{model}.ini") is { } path ? File.ReadAllText(path, Encoding.Latin1) : "";
        string named = Regex.Match(ini, @"^MODEL\s*=\s*(\S+)", RegexOptions.Multiline).Groups[1].Value.Replace('\\', '/').Trim('/');
        string name = "MODELS/" + (named.Length > 0 ? named : "object/" + model);
        return game.Find(name + "01.gm") != null || game.Find(name + ".gm") != null;
    }

    /// <summary>"accra, The Old One, foe: 3203010" for each number under data/game/overland that has no body: people, enemies, animals, Waymasters.</summary>
    public static IEnumerable<string> Missing(ResourceLocator game, string overland)
    {
        var known = new Dictionary<int, bool>();
        foreach (string file in Directory.EnumerateFiles(overland, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            using JsonDocument all = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            foreach ((string where, int model) in Of(all.RootElement, Path.GetFileNameWithoutExtension(file)))
            {
                if (!known.TryGetValue(model, out bool there)) known[model] = there = Has(game, model);
                if (!there) yield return $"{where}: there is no model {model}";
            }
        }
    }

    private static IEnumerable<(string Where, int Model)> Of(JsonElement e, string where)
    {
        if (e.ValueKind == JsonValueKind.Array) { foreach (JsonElement x in e.EnumerateArray()) foreach (var m in Of(x, where)) yield return m; yield break; }
        if (e.ValueKind != JsonValueKind.Object) yield break;
        string here = e.TryGetProperty("Name", out JsonElement name) && name.ValueKind == JsonValueKind.String ? where + ", " + name.GetString() : where;
        foreach (JsonProperty p in e.EnumerateObject())
            if (p.Name is "Model" or "Mount" && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int model) && model > 0) yield return (here, model);
            else foreach (var m in Of(p.Value, here)) yield return m;
    }
}
