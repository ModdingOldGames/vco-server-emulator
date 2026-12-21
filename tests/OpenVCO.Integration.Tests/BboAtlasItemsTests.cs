using System.Globalization;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The gaps filled from the BBO Atlas item catalogue (data/game/research-070/bbo/bbo_atlas_items_070.csv, made by
/// tools/research/bbo_atlas_items.py, applied by Generator.BboAtlas070; docs/research/bbo-atlas-items.md): every "apply" row is
/// what the server serves, no BBO price or stat is ever applied, and the Vessel / High-level Vessel wear the models the BBO
/// server sends for them (the one swap in the tool model run).
/// </summary>
[Collection("server")]
public sealed class BboAtlasItemsTests
{
    private static readonly string Table = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "bbo", "bbo_atlas_items_070.csv");
    private readonly ServerFixture _fixture;

    public BboAtlasItemsTests(ServerFixture fixture) => _fixture = fixture;

    private static List<Dictionary<string, string>> Rows()
    {
        string[] lines = File.ReadAllLines(Table);
        string[] head = lines[0].Split(',');
        return lines.Skip(1).Where(l => l.Length > 0).Select(l =>
        {
            var cells = new List<string>();
            var cell = new System.Text.StringBuilder();
            bool quoted = false;
            foreach (char c in l)
            {
                if (c == '"') quoted = !quoted;
                else if (c == ',' && !quoted) { cells.Add(cell.ToString()); cell.Clear(); }
                else cell.Append(c);
            }
            cells.Add(cell.ToString());
            return head.Select((h, i) => (h, v: i < cells.Count ? cells[i] : "")).ToDictionary(x => x.h, x => x.v);
        }).ToList();
    }

    [ClientInstallFact]
    public void Every_applied_value_is_what_the_server_serves()
    {
        Assert.NotNull(_fixture.Server);
        GameData data = _fixture.Server!.Context.Data;
        var wrong = new List<string>();
        int applied = 0;
        foreach (var row in Rows().Where(r => r["decision"] == "apply"))
        {
            applied++;
            string key = row["key"], property = row["property"], want = row["bbo"];
            string served = property switch
            {
                "Photo" => data.PhotoOf(key).ToString(CultureInfo.InvariantCulture),
                "NeedSkill" => ItemCatalog.Text(key, "NeedSkill"),
                "Weight" => ItemCatalog.Weight(key).ToString("0.##", CultureInfo.InvariantCulture),
                _ => ItemCatalog.Number(key, property).ToString(CultureInfo.InvariantCulture),
            };
            if (property == "Weight") want = double.Parse(want, CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture);
            if (served != want) wrong.Add($"{key} {row["name"]} {property}: serves {served}, table {want}");
        }
        Assert.True(applied >= 100, $"only {applied} applied rows");
        Assert.Empty(wrong);
    }

    [Fact]
    public void No_BBO_price_stat_or_zero_is_applied()
    {
        string[] never = ["Price", "AddAT", "AddDF", "AddMaxHP", "AddMaxSP", "AddHitRatio", "AddDodgeRatio", "AddMaxLoad", "WearModel", "WearModelF"];
        var rows = Rows().Where(r => r["decision"] == "apply").ToList();
        Assert.DoesNotContain(rows, r => never.Contains(r["property"]));
        Assert.DoesNotContain(rows, r => r["bbo"] is "0" or "");
    }

    [ClientInstallFact]
    public void The_vessels_wear_the_flask_their_icon_draws()
    {
        Assert.NotNull(_fixture.Server);
        Assert.Equal((4001030, 4001030), (ItemCatalog.Number("IDName00003687", "WearModel"), ItemCatalog.Number("IDName00003687", "WearModelF")));
        Assert.Equal((4001020, 4001020), (ItemCatalog.Number("IDName00003689", "WearModel"), ItemCatalog.Number("IDName00003689", "WearModelF")));
        Assert.Equal(4001010, ItemCatalog.Number("IDName00003685", "WearModel"));
    }

    [ClientInstallFact]
    public void Gathering_tool_tiers_ask_for_the_skill_of_their_tier()
    {
        Assert.NotNull(_fixture.Server);
        foreach ((string key, string skill, int level) in new[]
        {
            ("IDName00003398", "SKILL_MINING", 31), ("IDName00003399", "SKILL_MINING", 61),
            ("IDName00003401", "SKILL_LUMBER", 31), ("IDName00003402", "SKILL_LUMBER", 61),
        })
            Assert.Equal((skill, level), (ItemCatalog.Text(key, "NeedSkill"), ItemCatalog.Number(key, "NeedSkillLevel")));
        // the first tier needs no learned skill (novices gather with it)
        Assert.Equal("", ItemCatalog.Text("IDName00003397", "NeedSkill"));
        Assert.Equal("", ItemCatalog.Text("IDName00003400", "NeedSkill"));
    }
}
