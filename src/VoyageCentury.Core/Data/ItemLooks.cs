using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

public sealed class ItemLook
{
    public int Model { get; set; }
    /// <summary>The female cut, when it has one of its own.</summary>
    public int ModelF { get; set; }
    public int Color { get; set; }
    /// <summary>The number kept for a model that is not made yet; the article keeps its other look until it becomes Model.</summary>
    public int Planned { get; set; }
    public int PlannedF { get; set; }
}

/// <summary>data/game/item-looks.json: the articles that wear a model of our own (docs/models.md section 10).</summary>
public static class ItemLooks
{
    public const string File = "item-looks.json";

    private sealed class LooksFile
    {
        public Dictionary<string, ItemLook> Items { get; set; } = [];
    }

    public static Dictionary<string, ItemLook> Load(EmulatorSettings settings)
    {
        string path = settings.Resolve(Path.Combine("data", "game", File));
        return System.IO.File.Exists(path)
            ? JsonSerializer.Deserialize<LooksFile>(System.IO.File.ReadAllText(path), EmulatorSettings.Json)?.Items ?? []
            : [];
    }

    /// <summary>Weapons have no colour property on the wire, so theirs goes into the model number; hats and clothes use WearColor.</summary>
    public static void Apply(EmulatorSettings settings, Dictionary<string, Dictionary<string, object>> items)
    {
        foreach ((string key, ItemLook look) in Load(settings))
        {
            if (look.Model == 0 && look.Planned > 0) continue;
            if (look.Model == 0 || !items.TryGetValue(key, out Dictionary<string, object>? item))
            {
                Log.Warn("Content", $"{File}: no article {key}");
                continue;
            }
            int model = ItemModelFallbacks.WeaponColour(look.Model, look.Color);
            item["WearModel"] = model;
            item["WearModelF"] = look.ModelF > 0 ? look.ModelF : model;
            if (model == look.Model) item["WearColor"] = look.Color;
        }
    }
}
