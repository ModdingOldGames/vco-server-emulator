using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The icon and the 3D model of worn articles against the evidence table data/game/research-070/items/wearable_appearance_070.csv
/// (tools/analysis/wearable_appearance.py, Generator.WearableAppearance070, docs/research/bbo-wiki-crossref-appearance.md).
/// Testers saw recycled icons (whole weapon families on one icon) and wrong models; every row with evidence must be what the
/// server serves.
/// </summary>
[Collection("server")]
public sealed class WearableAppearanceTests
{
    private static readonly string Table = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "items", "wearable_appearance_070.csv");
    private readonly ServerFixture _fixture;

    public WearableAppearanceTests(ServerFixture fixture) => _fixture = fixture;

    private static List<Dictionary<string, string>> Rows()
    {
        string[] lines = File.ReadAllLines(Table);
        string[] head = lines[0].Split(',');
        // the table's free-text columns may hold commas inside quotes: read the leading plain columns only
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
    public void Every_evidenced_icon_and_model_is_what_the_server_serves()
    {
        Assert.NotNull(_fixture.Server);
        if (!File.Exists(Table)) return;
        GameData data = _fixture.Server!.Context.Data;
        var wrong = new List<string>();
        int photos = 0, models = 0;
        HashSet<string> audited = ItemModelAuditTests.RuledKeys();   // the item-model audit decides these (ItemModelAuditTests)
        foreach (var row in Rows())
        {
            string key = row["item_key"];
            if (audited.Contains(key)) continue;
            if (row["photo_source"] != "current")
            {
                photos++;
                if (data.PhotoOf(key).ToString() != row["photo"]) wrong.Add($"{key} {row["name"]}: icon {data.PhotoOf(key)}, table {row["photo"]} ({row["photo_source"]})");
            }
            if (row["model_source"] != "current")
            {
                models++;
                string served = $"{ItemCatalog.Number(key, "WearModel")}/{ItemCatalog.Number(key, "WearModelF")}/{ItemCatalog.Number(key, "WearColor")}";
                string table = $"{row["model_m"]}/{row["model_f"]}/{row["color"]}";
                if (served != table) wrong.Add($"{key} {row["name"]}: model {served}, table {table} ({row["model_source"]})");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));

        // the families testers reported: each shop weapon wears its own icon again (BBO live shop slots, IGG wiki)
        Assert.Equal(210001, data.PhotoOf("IDName00000347"));   // Cutlass (was 210002)
        Assert.Equal(210005, data.PhotoOf("IDName00000351"));   // Knight Cutlass
        Assert.Equal(210010, data.PhotoOf("IDName00000394"));   // Infantry Falchion
        Assert.Equal(210151, data.PhotoOf("IDName00000445"));   // Hatchet
        Assert.Equal(210101, data.PhotoOf("IDName00003542"));   // Short Gun
        Assert.Equal(210104, data.PhotoOf("IDName00003546"));   // Flintlock
        Assert.Equal(210001, data.PhotoOf("IDName00000344"));   // High-level Cutlass: quality variants wear the base icon
        Assert.Equal(3401017, ItemCatalog.Number("IDName00000659", "WearModel"));   // European Male Sailor Uniform
        Assert.Equal(1, ItemCatalog.Number("IDName00000659", "WearColor"));
    }

    [Client070InstallFact]
    public void Every_icon_and_model_of_the_table_exists_in_the_070_install_and_bodies_keep_sex_parity()
    {
        if (!File.Exists(Table)) return;
        string resource = Path.Combine(TestEnvironment.ClientPath!, "resource");
        string objects = Path.Combine(resource, "ini", "objects");
        var bad = new List<string>();
        foreach (var row in Rows())
        {
            if (row["photo"].Length > 0 && !File.Exists(Path.Combine(resource, "TEXTURES", "prop", row["photo"] + ".tga.tx")))
                bad.Add($"{row["item_key"]}: icon {row["photo"]} not in 0.70");
            int m = int.Parse(row["model_m"]), f = int.Parse(row["model_f"]);
            if (row["wear_prop"] == "BodyType")
            {
                if (!File.Exists(Path.Combine(objects, m + ".ini")) || !File.Exists(Path.Combine(objects, f + ".ini"))) bad.Add($"{row["item_key"]}: body {m}/{f} not in 0.70");
                if (row["model_source"] != "current" && (m % 2 != 1 || f != m + 1)) bad.Add($"{row["item_key"]}: body {m}/{f} breaks male odd / female = male + 1");
            }
            if (row["wear_prop"] is "RightHand" or "LeftHand" && !File.Exists(Path.Combine(objects, "weapon", "0", m + ".ini")) && !File.Exists(Path.Combine(objects, "weapon", "1", m + ".ini")))
                bad.Add($"{row["item_key"]}: weapon {m} not in 0.70");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
