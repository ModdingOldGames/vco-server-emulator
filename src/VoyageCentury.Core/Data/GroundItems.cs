using System.Runtime.CompilerServices;
using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>Which model an article shows on the ground: the first rule whose words both fit.</summary>
public sealed class GroundModelRule
{
    /// <summary>GoodsType of the article ("" = any).</summary>
    public string Type { get; set; } = "";
    /// <summary>Part of the article's English name ("" = any).</summary>
    public string Name { get; set; } = "";
    public int Model { get; set; }
}

/// <summary>
/// data/game/ground-items.json: times, limits and models of articles lying on the ground (docs/ground-items.md). The models are
/// 0.70's own: folded garments, flasks, scrolls and sacks its files hold for this; weapons, hats and tools lie there as worn.
/// </summary>
public sealed class GroundItemRules
{
    public const string File = "ground-items.json";

    /// <summary>Only the one who put it down may take it for so long [design].</summary>
    public int OwnerSeconds { get; set; } = 120;
    /// <summary>Then it is gone [design].</summary>
    public int LifeSeconds { get; set; } = 600;
    /// <summary>The one who put it down is told so long before it goes [design].</summary>
    public int WarnSeconds { get; set; } = 60;
    /// <summary>Articles one captain may have lying about, and all captains in one place [design].</summary>
    public int PerCaptain { get; set; } = 10;
    public int PerPlace { get; set; } = 60;
    /// <summary>Farthest a captain reaches for an article [design].</summary>
    public float Reach { get; set; } = 3f;
    public int Default { get; set; } = 4000222;
    public int FoldedMale { get; set; } = 4000705;
    public int FoldedFemale { get; set; } = 4000706;
    public int TreasureMap { get; set; } = 4002104;
    public int TreasurePiece { get; set; } = 4002100;
    public List<GroundModelRule> Rules { get; set; } = [];
    /// <summary>Body of a garment -> the same garment folded (tools/analysis/ground_folded.py).</summary>
    public Dictionary<int, int> Folded { get; set; } = [];

    private static readonly ConditionalWeakTable<EmulatorSettings, GroundItemRules> Loaded = new();

    public static GroundItemRules For(EmulatorSettings settings) => Loaded.GetValue(settings, Load);

    private static GroundItemRules Load(EmulatorSettings settings)
    {
        string path = settings.Resolve(Path.Combine("data", "game", File));
        if (System.IO.File.Exists(path))
            return JsonSerializer.Deserialize<GroundItemRules>(System.IO.File.ReadAllText(path), EmulatorSettings.Json) ?? new GroundItemRules();
        Log.Warn("Content", $"{path} missing: articles on the ground all look like a sack");
        return new GroundItemRules();
    }

    /// <param name="english">The article's English name.</param>
    /// <param name="man">Whose cut of a garment or weapon is meant.</param>
    public int ModelOf(string key, string english, bool man)
    {
        string type = ItemCatalog.Text(key, "GoodsType");
        int worn = ItemCatalog.Number(key, man ? "WearModel" : "WearModelF");
        if (type == "Clothes")
        {
            // an odd body is a man's, the even one after it the woman's of the same garment
            if (Folded.TryGetValue(worn, out int folded) || Folded.TryGetValue(worn % 2 == 0 ? worn - 1 : worn + 1, out folded)) return folded;
            return worn % 2 == 0 ? FoldedFemale : FoldedMale;
        }
        foreach (GroundModelRule rule in Rules)
            if ((rule.Type.Length == 0 || rule.Type == type) && (rule.Name.Length == 0 || english.Contains(rule.Name, StringComparison.OrdinalIgnoreCase)))
                return rule.Model;
        return worn > 0 ? worn : Default;
    }
}
