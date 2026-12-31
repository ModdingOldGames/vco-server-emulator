using System.Text.Json;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Item weights (property Weight, a Float since the planting video data): only quest articles, drawings, recipes and the parts
/// of monsters weigh nothing (QUEST-07, 2026-12-29); every other article weighs more than 0, so no bag, hold, shop room or
/// warehouse can take an unlimited amount of it, and the research overlay
/// (items.json ItemPropsResearch) never replaces the sourced hold weight of a trade good.
/// </summary>
[Collection("server")]
public sealed class ItemWeightTests
{
    /// <summary>Articles the original data gives weight 0, with the source. No 0.70 or 2007-2009 source shows a
    /// weightless carryable article; the two here are our own. Add one only with its source.</summary>
    private static readonly Dictionary<string, string> WeightlessBySource = new(StringComparer.Ordinal)
    {
        ["OVR321"] = "European Starter Clothes: the look of a new character, by design without weight (research-070/reborn-clothes.json)",
        ["OVR322"] = "Arabian Starter Clothes, likewise",
    };

    private readonly ServerFixture _fixture;

    public ItemWeightTests(ServerFixture fixture) => _fixture = fixture;

    [ClientInstallFact]
    public void Only_quest_articles_drawings_recipes_and_monster_parts_weigh_nothing()
    {
        Assert.NotNull(_fixture.Server);
        List<string> weightless = ItemCatalog.Names
            .Where(name => !WeightlessBySource.ContainsKey(name) && !(ItemCatalog.Weight(name) > 0) && !MayWeighNothing(name))
            .OrderBy(name => name, StringComparer.Ordinal).ToList();
        Assert.True(weightless.Count == 0, "weight 0: " + string.Join(", ", weightless));
    }

    /// <summary>The kinds BBO shows without weight, written down here once more on purpose: a change of ItemCatalog's rule alone fails.
    /// The pieces of treasure maps are quest articles too and weigh 0.1 (owner's decision).</summary>
    private static bool MayWeighNothing(string name) => ItemCatalog.Text(name, "GoodsType") switch
    {
        "Task" => !name.StartsWith("cbtsp", StringComparison.Ordinal),
        "Drawing" => true,
        "Material" => name.Length == 14 && string.CompareOrdinal(name, "IDName00000965") >= 0 && string.CompareOrdinal(name, "IDName00001054") <= 0,
        _ => false,
    };

    [ClientInstallFact]
    public void Trade_goods_keep_their_sourced_hold_weight()
    {
        Assert.NotNull(_fixture.Server);
        using JsonDocument items = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.GeneratedFolder, "items.json")));
        JsonElement research = items.RootElement.TryGetProperty("ItemPropsResearch", out JsonElement r) ? r : default;
        var wrong = new List<string>();
        int goods = 0;
        foreach (JsonProperty item in items.RootElement.GetProperty("ItemProps").EnumerateObject())
        {
            if (!item.Value.TryGetProperty("GoodsType", out JsonElement type) || type.GetString() != "Trade Goods") continue;
            goods++;
            double sourced = item.Value.GetProperty("Weight").GetDouble();
            // a bale weighs 20-160 (Sina 2005 research, fandom list); an overlay may not replace it
            if (research.ValueKind == JsonValueKind.Object && research.TryGetProperty(item.Name, out JsonElement over) && over.TryGetProperty("Weight", out _))
                wrong.Add(item.Name + " overlaid");
            if (sourced < 20 || Math.Abs(ItemCatalog.Weight(item.Name) - sourced) > 0.001)
                wrong.Add($"{item.Name} {ItemCatalog.Weight(item.Name)} (sourced {sourced})");
        }
        Assert.True(goods > 100, "trade goods: " + goods);
        Assert.True(wrong.Count == 0, string.Join(", ", wrong));
        // the crops that are trade goods (seed - 4167): Isatis Root, Coffee, Ginseng, Reishi, Pure White Lotus
        Assert.Equal(25f, ItemCatalog.Weight("IDName00000262"));
        Assert.Equal(20f, ItemCatalog.Weight("IDName00000266"));
        Assert.Equal(30f, ItemCatalog.Weight("IDName00000271"));
        Assert.Equal(25f, ItemCatalog.Weight("IDName00000273"));
        Assert.Equal(35f, ItemCatalog.Weight("IDName00000274"));
    }

    [ClientInstallFact]
    public void Farming_articles_carry_the_planting_video_decimals()
    {
        Assert.NotNull(_fixture.Server);
        Assert.Equal(5f, ItemCatalog.Weight("IDName00003404"));     // Hoe, "Weight 5.00"
        Assert.Equal(0.1f, ItemCatalog.Weight("IDName00004416"));   // Sisal Seed, "Weight 0.10"
        Assert.Equal(0.5f, ItemCatalog.Weight("IDName00000249"));   // Sisal Hemp, "Single Unit Weight 0.50"
    }
}
