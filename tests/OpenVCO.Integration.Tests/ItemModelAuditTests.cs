using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The audited icon and 3D model of every worn article against data/game/research-070/items/item_model_audit_070.csv
/// (tools/analysis/item_model_audit.py, Generator.ItemModelAudit070, docs/research/item-model-audit.md). The Captain's
/// Handbook showed weapons and clothes in the wrong model: quest and named gear wore its base article's model, whole sword
/// and falchion families shared two meshes, guns were shifted by one, tools were worn as a broad axe.
/// </summary>
[Collection("server")]
public sealed class ItemModelAuditTests
{
    internal static readonly string Table = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "items", "item_model_audit_070.csv");
    private readonly ServerFixture _fixture;

    public ItemModelAuditTests(ServerFixture fixture) => _fixture = fixture;

    internal static List<Dictionary<string, string>> Rows()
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

    /// <summary>The keys whose icon and model the audit decides (the older wearable-appearance table yields to it).</summary>
    internal static HashSet<string> RuledKeys() =>
        File.Exists(Table) ? Rows().Where(r => r["rule"].Length > 0).Select(r => r["item_key"]).ToHashSet() : [];

    private static string Served(string key) =>
        $"{ItemCatalog.Number(key, "WearModel")}/{ItemCatalog.Number(key, "WearModelF")}/{ItemCatalog.Number(key, "WearColor")}";

    [ClientInstallFact]
    public void Every_audited_icon_and_model_is_what_the_server_serves()
    {
        Assert.NotNull(_fixture.Server);
        if (!File.Exists(Table)) return;
        GameData data = _fixture.Server!.Context.Data;
        var wrong = new List<string>();
        int ruled = 0;
        foreach (var row in Rows().Where(r => r["rule"].Length > 0))
        {
            ruled++;
            string key = row["item_key"];
            if (data.PhotoOf(key).ToString() != row["photo"]) wrong.Add($"{key} {row["name"]}: icon {data.PhotoOf(key)}, table {row["photo"]} ({row["rule"]})");
            if (row["model_note"].Length > 0) continue;
            string table = $"{row["model_m"]}/{row["model_f"]}/{row["color"]}";
            if (Served(key) != table) wrong.Add($"{key} {row["name"]}: model {Served(key)}, table {table} ({row["rule"]})");
        }
        Assert.True(ruled > 500, $"only {ruled} articles carry an audit rule");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [ClientInstallFact]
    public void Known_articles_wear_the_model_and_icon_the_client_data_gives_them()
    {
        Assert.NotNull(_fixture.Server);
        GameData data = _fixture.Server!.Context.Data;
        (string Key, int Photo, string Model)[] known =
        [
            ("IDName00000347", 210001, "4000039/4000039/0"),   // Cutlass: 0.70 ini label [短剑]
            ("IDName00000351", 210005, "4000043/4000043/0"),   // Knight Cutlass: label [骑士短剑]
            ("IDName00003542", 210101, "4000160/4000160/0"),   // Short Gun: label [短火枪]
            ("IDName00003546", 210104, "4001330/4001330/0"),   // Flintlock: label [燧石枪]
            ("ZZB005020", 191782, "4003017/4003017/0"),        // Gold Falchion: quest weapon row 0, tier 6 (BBO hover icon agrees)
            ("ZZB005184", 191838, "4003073/4003073/0"),        // Basic Gun: quest weapon row 6, tier 2 (BBO hover icon agrees)
            ("IDName00003408", 140700, "4001200/4001200/0"),   // Hammer: tool series, no longer a broad axe
            ("IDName00000501", 190362, "4000877/4000877/2"),   // Male Sailor Hat: hat series, CapColor 2
            ("IDName00000518", 190451, "4000905/4000905/0"),   // Male Royal Knight Helmet: BBO hover icon, hat series
            ("ZZB001018", 191859, "3403190/3403197/0"),        // Golden Eye Ship Captain's Uniform: quest outfit look 2
            ("IDName00000689", 210484, "3402017/3402018/1"),   // Male Cannon Operator Uniform: BBO hover icon, body render
        ];
        var wrong = known.Where(k => data.PhotoOf(k.Key) != k.Photo || Served(k.Key) != k.Model)
            .Select(k => $"{k.Key}: icon {data.PhotoOf(k.Key)} model {Served(k.Key)}, want {k.Photo} {k.Model}").ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void Distinct_weapon_families_wear_distinct_models_and_quest_tiers_distinct_looks()
    {
        if (!File.Exists(Table)) return;
        var rows = Rows();
        // one shop family, one mesh; no mesh shared by two families
        var families = rows.Where(r => r["rule"].StartsWith("shop-family", StringComparison.Ordinal))
            .GroupBy(r => r["evidence"].Split(':')[0]).ToList();
        Assert.True(families.Count >= 40, $"only {families.Count} shop weapon families");
        foreach (var f in families) Assert.Single(f.Select(r => r["model_m"]).Distinct());
        var shared = families.GroupBy(f => f.First()["model_m"]).Where(g => g.Count() > 1).Select(g => g.Key + ": " + string.Join(", ", g.Select(f => f.Key))).ToList();
        Assert.True(shared.Count == 0, string.Join("\n", shared));
        // quest weapons: every (line, tier) its own model; quest outfits: the male and the female model of a look differ per look
        var quest = rows.Where(r => r["rule"] == "quest-weapon-line").GroupBy(r => r["photo"]).ToList();
        Assert.True(quest.Count >= 30);
        Assert.Equal(quest.Count, quest.Select(g => g.First()["model_m"]).Distinct().Count());
        foreach (var g in quest) Assert.Single(g.Select(r => r["model_m"]).Distinct());
        var outfits = rows.Where(r => r["rule"] == "quest-outfit-line" && r["photo"].StartsWith("1918", StringComparison.Ordinal) || r["rule"] == "quest-outfit-line" && r["photo"].StartsWith("1919", StringComparison.Ordinal))
            .GroupBy(r => r["photo"]).ToList();
        Assert.Equal(outfits.Count, outfits.Select(g => g.First()["model_m"]).Distinct().Count());
    }

    [Client070InstallFact]
    public void Every_audited_model_and_icon_exists_in_the_070_install_for_both_sexes()
    {
        if (!File.Exists(Table)) return;
        string resource = Path.Combine(TestEnvironment.ClientPath!, "resource");
        string objects = Path.Combine(resource, "ini", "objects");
        var bad = new List<string>();
        foreach (var row in Rows())
        {
            string key = row["item_key"];
            if (row["photo"].Length > 0 && !File.Exists(Path.Combine(resource, "TEXTURES", "prop", row["photo"] + ".tga.tx")))
                bad.Add($"{key}: icon {row["photo"]} not in 0.70");
            int m = int.Parse(row["model_m"]), f = int.Parse(row["model_f"]);
            foreach (int model in new[] { m, f }.Distinct())
            {
                bool exists = row["wear_prop"] is "RightHand" or "LeftHand"
                    ? File.Exists(Path.Combine(objects, "weapon", "0", model + ".ini")) || File.Exists(Path.Combine(objects, "weapon", "1", model + ".ini"))
                    : File.Exists(Path.Combine(objects, model + ".ini"));
                if (!exists) bad.Add($"{key}: {row["wear_prop"]} model {model} not in 0.70");
            }
            if (row["wear_prop"] == "BodyType" && row["rule"].Length > 0 && row["model_note"].Length == 0
                && (f == m || (!row["rule"].StartsWith("quest-outfit", StringComparison.Ordinal) && (m % 2 != 1 || f != m + 1))))
                bad.Add($"{key}: body {m}/{f}: a shop pair is male odd / female = male + 1, a quest look has its own female body");
            if (row["wear_prop"] == "Hat" && int.Parse(row["color"]) is < 0 or > 2) bad.Add($"{key}: CapColor {row["color"]} outside 0..2");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
