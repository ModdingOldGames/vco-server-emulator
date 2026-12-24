using System.Text.Json;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// OpenVCO design rule (AGENTS.md "No timed items, no cash shop, no pay-to-win"): no article expires after a set time and no
/// item-mall article (data/game/no-cash-shop.json, CashShopPolicy) can be obtained: not on any NPC shelf (hand-made,
/// generated, the Apothecary, the Pet Merchants), not in the starter kits, and not granted by any quest, loot table, treasure,
/// event, recipe or other data list.
/// </summary>
[Collection("server")]
public sealed class NoCashShopTests
{
    /// <summary>Item properties that would give an article a lifetime (the BBO "Exist Time (minutes)" kind).</summary>
    private static readonly Regex ExpiryProperty = new("^(Exist|Expire|Expiry|Limit|Valid|Life|Dead)\\w*(Time|Minutes|Seconds|Days|Hours)?$|Deadline|TimeLimit|ExpireAt",
        RegexOptions.IgnoreCase);

    /// <summary>An English name that sells a duration: "Guardian spell (1 hour)", "(for 3 hours)", "(7 days)".</summary>
    private static readonly Regex DurationName = new("\\(\\s*(for\\s+)?\\d+\\s*(hour|hours|day|days|minute|minutes)\\s*\\)|for \\d+ (hours|days)",
        RegexOptions.IgnoreCase);

    /// <summary>Data files and the paths in them that only define articles (no grant): names, item rows, buff links, sources.</summary>
    private static readonly HashSet<string> DefinitionFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "strings.json", "buffs.json", "itemprops.json", "no-cash-shop.json", "item-pictures.json", "research070.json", "summary.json", "resources.json",
        "catalog-items.json", "catalog-quests.json", "catalog-recipes.json", "catalog-ships.json", "catalog-skills.json", "catalog-tooltips.json",
    };

    private readonly ServerFixture _fixture;

    public NoCashShopTests(ServerFixture fixture) => _fixture = fixture;

    private GameData Data => _fixture.Server!.Context.Data;

    [ClientInstallFact]
    public void No_article_has_an_expiry()
    {
        Assert.NotNull(_fixture.Server);
        var timed = new List<string>();
        foreach (string item in ItemCatalog.Names)
        {
            if (ItemCatalog.Find(item) is not { } properties) continue;
            timed.AddRange(properties.Keys.Where(property => ExpiryProperty.IsMatch(property)).Select(property => $"{item}.{property}"));
        }
        Assert.True(timed.Count == 0, "articles with a lifetime: " + string.Join(", ", timed));
        // an article sold by its duration is a timed article: it must be on the no-cash-shop list
        List<string> named = ItemCatalog.Names.Where(item => DurationName.IsMatch(Data.NameOf(item)) && !Data.CashShop.IsBlocked(item))
            .Order(StringComparer.Ordinal).Select(item => $"{item} {Data.NameOf(item)}").ToList();
        Assert.True(named.Count == 0, "timed articles not on no-cash-shop.json: " + string.Join(", ", named));
    }

    [ClientInstallFact]
    public void The_list_names_item_mall_boosters_with_evidence()
    {
        Assert.NotNull(_fixture.Server);
        CashShopPolicy policy = Data.CashShop;
        Assert.True(policy.Blocked.Count >= 20, "blocked: " + policy.Blocked.Count);
        foreach (string key in new[] { "DJ003164", "DJ003167", "DJ003156", "DJ003602", "DJ003197", "petpackage001" })
            Assert.True(policy.IsBlocked(key), key + " (double EXP / guardian / practice scroll / roller / pet bag) must be blocked");
        Assert.All(policy.Blocked.Values, item => Assert.False(string.IsNullOrWhiteSpace(item.Evidence), item.Key + " has no evidence"));
    }

    [ClientInstallFact]
    public void No_item_mall_article_is_on_a_shelf_or_in_a_starter_kit()
    {
        Assert.NotNull(_fixture.Server);
        CashShopPolicy policy = Data.CashShop;
        var sold = new List<string>();
        foreach (NpcDefinition npc in Data.Npcs.Values)
        {
            if (npc.Shop == null) continue;
            sold.AddRange(npc.Shop.SelectMany(shelf => shelf.Value).Where(policy.IsBlocked).Select(item => $"{npc.Id} {npc.Name}: {item}"));
        }
        sold.AddRange(Data.Items.StarterItems.Concat(Data.Items.StarterEquipment).Where(stack => policy.IsBlocked(stack.Name)).Select(stack => "starter " + stack.Name));
        Assert.True(sold.Count == 0, "item-mall articles on offer: " + string.Join(", ", sold));
        // the Apothecary still sells its non-mall buff articles
        Assert.Contains(Data.Npcs.Values, npc => npc.Id == GameData.ApothecaryId && npc.Shop![17].Count > 0 && !npc.Shop[17].Any(policy.IsBlocked));
    }

    [ClientInstallFact]
    public void No_data_list_grants_an_item_mall_article()
    {
        Assert.NotNull(_fixture.Server);
        CashShopPolicy policy = Data.CashShop;
        string game = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game");
        var files = Directory.GetFiles(game, "*.json").Concat(Directory.GetFiles(TestEnvironment.GeneratedFolder, "*.json"))
            .Where(path => !DefinitionFiles.Contains(Path.GetFileName(path))).ToList();
        var grants = new List<string>();
        foreach (string path in files)
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            Walk(document.RootElement, Path.GetFileName(path), "", policy, grants);
        }
        Assert.True(grants.Count == 0, "data lists granting item-mall articles: " + string.Join("; ", grants.Take(40)));
    }

    /// <summary>Every place a blocked key appears, except article definitions (item rows keyed by the article, pet goods
    /// rows, provenance texts).</summary>
    private static void Walk(JsonElement element, string file, string path, CashShopPolicy policy, List<string> grants)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    string at = path + "/" + property.Name;
                    // the article's own definition: items.json Goods / ItemProps / ItemPropsResearch / Sources rows
                    if (policy.IsBlocked(property.Name) && Regex.IsMatch(path, "^/(Goods|ItemProps|ItemPropsResearch|Sources)$")) continue;
                    if (property.Name is "Source" or "Sources" or "Note" or "Notes" or "ShopSources") continue;
                    if (policy.IsBlocked(property.Name)) grants.Add($"{file}{at}");
                    Walk(property.Value, file, at, policy, grants);
                }
                break;
            case JsonValueKind.Array:
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray()) Walk(item, file, $"{path}/{index++}", policy, grants);
                break;
            case JsonValueKind.String:
                string text = element.GetString() ?? "";
                // a pet goods row ("Items/49/Key": the definition of the pet bag)
                if (file == "pets.json" && Regex.IsMatch(path, "^/Items/\\d+/Key$")) break;
                if (policy.IsBlocked(text)) grants.Add($"{file}{path} = {text}");
                break;
        }
    }
}
