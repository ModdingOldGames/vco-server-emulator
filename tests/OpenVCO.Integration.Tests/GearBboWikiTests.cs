using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Gear durability, weight and quest-gear stats from the BBO-Wiki cross-reference (Generator.GearBboWiki070,
/// data/game/research-070/items/gear_bbo_wiki_070.csv, docs/gear-progression.md).
/// </summary>
[Collection("server")]
public sealed class GearBboWikiTests
{
    private readonly ServerFixture _fixture;

    public GearBboWikiTests(ServerFixture fixture) => _fixture = fixture;

    [ClientInstallFact]
    public void Shop_gear_carries_the_2009_wiki_and_BBO_durability_and_weight()
    {
        Assert.NotNull(_fixture.Server);
        if (!File.Exists(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "items", "gear_bbo_wiki_070.csv"))) return;
        // Cutlass: 2009 wiki 750 / 20.00, BBO tooltip "Attack 4, Durability 750 / 750, Weight 20.00"
        Assert.Equal(750, ItemCatalog.Number("IDName00000347", "DFGMax"));
        Assert.Equal(750, ItemCatalog.Number("IDName00000347", "DFG"));
        Assert.Equal(20f, ItemCatalog.Weight("IDName00000347"));
        Assert.Equal(4, ItemCatalog.Number("IDName00000347", "AddAT"));
        Assert.Equal(1260, ItemCatalog.Number("IDName00000394", "DFGMax"));      // Infantry Falchion
        Assert.Equal(630, ItemCatalog.Number("IDName00000449", "DFGMax"));       // Broadax
        Assert.Equal(1500, ItemCatalog.Number("IDName00000344", "DFGMax"));      // High-Level Cutlass (wiki)
        Assert.Equal(10f, ItemCatalog.Weight("IDName00000681"));                 // Male Helmsman Uniform
        Assert.Equal(2f, ItemCatalog.Weight("IDName00000500"));                  // Male Battling Hat
        // no worn gear keeps the old DFGMax 100 placeholder
        var placeholder = ItemCatalog.Names.Where(item => ItemCatalog.Number(item, "ItemType") == 10
                && ItemCatalog.Text(item, "GoodsType") is "Sword" or "Falchion" or "Axe" or "Gun" or "Clothes" or "Hat"
                && ItemCatalog.Number(item, "DFGMax") == 100).ToList();
        Assert.True(placeholder.Count == 0, "DFGMax 100: " + string.Join(", ", placeholder));
    }

    /// <summary>The 76 better kinds (Broad, Light, High-Level, Rapid-fire, Accurate) beat the plain weapon of their line, and the more
    /// skilled recipe never makes the weaker one.</summary>
    [Client070InstallFact]
    public void The_better_kinds_of_a_weapon_beat_the_plain_one()
    {
        Assert.NotNull(_fixture.Server);
        string[][] rows = File.ReadAllLines(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "items", "made_weapon_variants_070.csv")).Skip(1).Select(l => l.Split(',')).ToArray();
        Assert.Equal(76, rows.Select(r => r[0]).Distinct().Count());
        foreach (string[] row in rows)
        {
            Assert.Equal(int.Parse(row[4]), ItemCatalog.Number(row[0], row[2]));
            Assert.True(int.Parse(row[4]) >= int.Parse(row[3]), string.Join(",", row));
        }
        // BBO's own values
        foreach ((string item, int attack, int skill) in new[] { ("IDName00000364", 75, 57), ("IDName00000415", 116, 67), ("IDName00000454", 68, 47), ("IDName00003555", 75, 47), ("IDName00003556", 65, 44) })
            Assert.Equal((attack, skill), (ItemCatalog.Number(item, "AddAT"), ItemCatalog.Number(item, "NeedSkillLevel")));
    }

    [ClientInstallFact]
    public void Quest_gear_never_exceeds_BBO_and_quest_jewellery_takes_BBO()
    {
        Assert.NotNull(_fixture.Server);
        if (!File.Exists(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "items", "gear_bbo_wiki_070.csv"))) return;
        // the Lv 1 quest falchion stays a 0.70-scale weapon (BBO 26 is the later newbie boost): never above BBO, never 25+
        Assert.InRange(ItemCatalog.Number("ZZB005001", "AddAT"), 1, 24);
        Assert.Equal(5000, ItemCatalog.Number("ZZB005001", "DFGMax"));
        Assert.True(ItemCatalog.Number("ZZB005205", "AddAT") <= 241);            // Glazed Spear: ours 256 capped at BBO 241
        Assert.Equal(1500, ItemCatalog.Number("ZZB001034", "DFGMax"));           // quest outfit
        Assert.Equal(15f, ItemCatalog.Weight("ZZB001034"));
        Assert.Equal(4, ItemCatalog.Number("EspRes001001", "AddAT"));            // Iron Ring (BBO)
        Assert.Equal(6, ItemCatalog.Number("EspRes001001", "AddDF"));
        Assert.Equal(1f, ItemCatalog.Weight("EspRes001001"));
    }
}
