using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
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

    internal static List<Dictionary<string, string>> Rows() => ReadTable(Table);

    private static List<Dictionary<string, string>> ReadTable(string path)
    {
        string[] lines = File.ReadAllLines(path);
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
        Dictionary<string, ItemLook> own = ItemLooks.Load(_fixture.Server!.Settings); // the table is about the 0.70 models
        Dictionary<string, int> decided = GeneratedContent.DecidedPictures(_fixture.Server!.Settings); // these win over the audit
        foreach (var row in Rows().Where(r => r["rule"].Length > 0))
        {
            ruled++;
            string key = row["item_key"];
            // Some costume articles exist only in ItemProps. Check the Photo that the inventory exports.
            int photo = data.Items.Goods.ContainsKey(key) ? data.PhotoOf(key) : ItemCatalog.Number(key, "Photo");
            if (photo != decided.GetValueOrDefault(key, int.Parse(row["photo"]))) wrong.Add($"{key} {row["name"]}: icon {photo}, table {row["photo"]} ({row["rule"]})");
            if (row["model_note"].Length > 0 || own.ContainsKey(key)) continue;
            string table = $"{row["model_m"]}/{row["model_f"]}/{row["color"]}";
            if (Served(key) != table) wrong.Add($"{key} {row["name"]}: model {Served(key)}, table {table} ({row["rule"]})");
        }
        Assert.True(ruled > 500, $"only {ruled} articles carry an audit rule");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Client070InstallFact]
    public void Direct_preview_models_match_the_served_cut_and_070_files()
    {
        var previews = ReadTable(Path.Combine(Path.GetDirectoryName(Table)!, "bbo_model_observations_070.csv"));
        Assert.True(previews.Count >= 104);
        var seen = new HashSet<string>();
        var table = Rows().ToDictionary(r => r["item_key"]);
        Dictionary<string, ItemLook> own = ItemLooks.Load(_fixture.Server!.Settings);
        string resource = Path.Combine(TestEnvironment.ClientPath!, "resource");
        static string Hash(string path) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
        foreach (var row in previews)
        {
            string key = row["item_key"];
            Assert.True(seen.Add(key), $"Duplicate preview for {key}");
            Assert.Equal(table[key]["wear_prop"], row["wear_prop"]);
            Assert.Contains(row["source"], new[] { "quest link", "inventory title" });
            Assert.True(row["wear_prop"] switch
            {
                "LeftHand" or "RightHand" => row["arm_type"] is "1" or "2" or "3",
                "BodyType" => row["arm_type"] == "4",
                "Hat" => row["arm_type"] == "5",
                _ => false
            }, $"Unexpected BBO equipment type for {key}");
            string prop = ItemSex.Of(table[key]["name"]) == ItemSex.Female ? "WearModelF" : "WearModel";
            // a model of our own lies over the 0.70 look of some (item-looks.json)
            Assert.Equal(own.TryGetValue(key, out ItemLook? look) ? (prop == "WearModelF" ? look.ModelF : look.Model).ToString() : row["model"], ItemCatalog.Number(key, prop).ToString());
            Assert.Equal(row["photo"], _fixture.Server!.Context.Data.PhotoOf(key).ToString());
            Assert.Equal(row["mesh_sha256"], Hash(Path.Combine(resource, row["primary_gm"])));
            Assert.Equal(row["icon_sha256"], Hash(Path.Combine(resource, "TEXTURES", "prop", row["photo"] + ".tga.tx")));
            Assert.Matches("^[0-9a-f]{64}$", row["screenshot_sha256"]);
        }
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
            ("IDName00000518", 190475, "4000905/4000905/0"),   // Male Royal Knight Helmet: BBO server number, hat series
            ("ZZB001018", 191859, "3490031/3490032/0"),        // Golden Eye Ship Captain's Uniform: our outfit (0.70: quest outfit look 2, 3403190/3403197/0)
            ("ZZB001710", 190438, "3402083/3402084/0"),        // Honored Captain, male preview
            ("ZZB001794", 190438, "3402083/3402084/0"),        // Honored Captain, female preview
            ("ZZB001846", 191970, "3490037/3490038/0"),        // Female Carol Robe: our outfit (0.70: 3403245/3403253/0)
            ("IDName00003400", 140570, "4001070/4001070/0"),   // Inferior Timber-felling Axe: BBO bag tooltip
            ("IDName00000689", 210434, "3402017/3402018/1"),   // Male Cannon Operator Uniform: body render; the picture follows BBO by screenshot
            ("IDName00000661", 210385, "3402007/3402008/1"),   // Arabian sailor
            ("IDName00000662", 210386, "3402007/3402008/1"),
            ("IDName00000665", 210389, "3402011/3402012/1"),   // Arabian warrior dyes differ by cut
            ("IDName00000666", 210350, "3402011/3402012/0"),
            ("IDName00000673", 210508, "3402041/3402042/1"),
            ("IDName00000651", 210341, "3401033/3401034/0"),   // European battle uniform
            ("IDName00000724", 210313, "3401005/3401006/1"),   // Female Deputy Captain; the picture follows BBO by screenshot
            ("IDName00000558", 190521, "4000927/4000927/2"),   // Female Navigator Hat, gold helmet
            ("IDName_XZB001026", 210402, "3490023/3490024/1"), // Navy junior lieutenant: our outfit (0.70: 3401013/3401014/2)
            ("IDName_XZB001039", 191073, "3490017/3490018/0"), // Navy admiral: our outfit (0.70: 3403093/3403094/0)
            ("IDName00000728", 190870, "3403053/3403054/0"),   // Inferred female partner of the Punisher suit
            ("IDName00003752", 191075, "3403095/3403096/0"),   // Reconstructed gentleman's garment
            ("ZZB001146", 191881, "4003095/4003102/0"),        // Falcon headband; the picture follows BBO by screenshot
            ("ZZB001606", 191943, "3403232/3403239/0"),        // Shared Photo, distinct female cut
        ];
        var wrong = known.Where(k => data.PhotoOf(k.Key) != k.Photo || Served(k.Key) != k.Model)
            .Select(k => $"{k.Key}: icon {data.PhotoOf(k.Key)} model {Served(k.Key)}, want {k.Photo} {k.Model}").ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [ClientInstallFact]
    public void Almanac_pictures_cover_all_officer_ranks_and_identify_inferred_cuts()
    {
        var pictures = ReadTable(Path.Combine(Path.GetDirectoryName(Table)!, "almanac_apparel_070.csv"))
            .ToDictionary(r => r["item_key"]);
        var audit = Rows().ToDictionary(r => r["item_key"]);
        foreach (int i in Enumerable.Range(1001, 80))
            Assert.True(pictures.ContainsKey($"IDName_XZB{i:D6}"), $"Missing officer article {i}");
        foreach (var (key, entry) in pictures)
        {
            Assert.Equal(audit[key]["name"], entry["name"]);
            Assert.Equal("almanac-" + entry["basis"], audit[key]["rule"]);
            Assert.Matches("^[0-9a-f]{64}$", entry["art_sha256"]);
            int icon = int.Parse(entry["photo"]), original = int.Parse(entry["nearest"]);
            if (!ItemCatalog.PictureDecided(key)) // the Female Helmsman Hat follows BBO (owner, 2026-12-25)
                Assert.Equal(icon, _fixture.Server!.Context.Data.PhotoOf(key));
            if (entry["basis"] == "adjacent")
            {
                Assert.InRange(original, 190851, 190874);
                Assert.Equal(original % 2 == 1 ? original + 1 : original - 1, icon);
                Assert.Equal("low", audit[key]["confidence"]);
            }
            else if (entry["basis"] == "paired")
            {
                Assert.InRange(original, 191033, 191034);
                Assert.Equal(ItemSex.Of(entry["name"]) == ItemSex.Female ? 191034 : 191033, icon);
            }
            else
            {
                Assert.Equal("named", entry["basis"]);
                Assert.Equal(original, icon);
            }
        }
    }

    [ClientInstallFact]
    public void Reconstructed_sets_have_distinct_looks_and_never_replace_observations()
    {
        var catalog = Rows();
        var evidence = new[] { "bbo_hover_icons_070.csv", "almanac_apparel_070.csv", "bbo_model_observations_070.csv" }
            .SelectMany(name => ReadTable(Path.Combine(Path.GetDirectoryName(Table)!, name)))
            .Select(r => r["item_key"]).ToHashSet();
        static string Model(Dictionary<string, string> r) =>
            r[ItemSex.Of(r["name"]) == ItemSex.Female ? "model_f" : "model_m"];
        var wardrobe = catalog.Where(r => r["wear_prop"] is "Hat" or "BodyType").ToLookup(Model);
        var fits = catalog.Where(r => r["rule"] == "wardrobe-fit").ToList();
        Assert.NotEmpty(fits);
        foreach (var row in fits)
        {
            Assert.DoesNotContain(row["item_key"], evidence);
            Assert.Equal("low", row["confidence"]);
            Assert.Single(wardrobe[Model(row)]);
        }
        var items = _fixture.Server!.Context.Data;
        // The two silver cuts share the white icon. The next icon in this series is green.
        Assert.Equal(191360, items.PhotoOf("IDName00000729"));
        Assert.Equal(191360, items.PhotoOf("IDName00000730"));
        Assert.Equal("3403167/3403168/0", Served("IDName00000730"));
        Assert.Equal("4002387/4002388/0", Served("IDName00000567"));
        Assert.Equal("3403133/3403134/0", Served("IDName00000753"));
        Assert.Equal("4002366/4002367/0", Served("IDName00000564"));
    }

    [ClientInstallFact]
    public void Saved_clothes_and_hats_display_the_current_picture_without_rewriting_the_stack()
    {
        Assert.NotNull(_fixture.Server);
        Dictionary<string, int> decided = GeneratedContent.DecidedPictures(_fixture.Server!.Settings); // these win over the audit
        foreach (var row in Rows().Where(r => r["wear_prop"] is "BodyType" or "Hat" && r["rule"].Length > 0))
        {
            var old = new ItemStack { Name = row["item_key"], Photo = 42, Amount = 1 };
            var packet = ClientSession.ItemProperties(old, 1);
            Assert.Equal(decided.TryGetValue(row["item_key"], out int photo) ? photo.ToString() : row["photo"], packet["Photo"].ToString());
            Assert.Equal(42, old.Photo);
        }
    }

    [ClientInstallFact]
    public void Dragon_armour_and_helmets_follow_the_named_colours_for_both_cuts()
    {
        var data = _fixture.Server!.Context.Data;
        int[] shades = [3, 1, 2, 0, 4]; // Flame, Green, Golden, White, Black
        for (int i = 0; i < shades.Length; i++)
        for (int sex = 0; sex < 2; sex++)
        {
            string body = $"IDName_XZB{1082 + 2*i - sex:D6}", hat = $"IDName_XZB{1092 + 2*i - sex:D6}";
            int shade = shades[i], model = 4002377 + 2*shade + sex;
            string field = sex == 0 ? "WearModel" : "WearModelF";
            Assert.Equal(191355 + shade, data.PhotoOf(body));
            Assert.Equal(3403157 + 2*shade + sex, ItemCatalog.Number(body, field));
            Assert.Equal(191370 + 2*shade + sex, data.PhotoOf(hat));
            Assert.Equal(model == 4002386 ? 40023861 : model, ItemCatalog.Number(hat, field));
        }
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
                bool exists = row["wear_prop"] switch
                {
                    "RightHand" or "LeftHand" => File.Exists(Path.Combine(objects, "weapon", "0", model + ".ini")) || File.Exists(Path.Combine(objects, "weapon", "1", model + ".ini")),
                    "Hat" => File.Exists(Path.Combine(objects, "hat", model + ".ini")),
                    _ => File.Exists(Path.Combine(objects, model + ".ini"))
                };
                if (!exists) bad.Add($"{key}: {row["wear_prop"]} model {model} not in 0.70");
            }
            // 0.70 has no 3401030. The corresponding female Royal Knight shop icon depicts 3402048.
            bool knight = key == "IDName00000713" && m == 3401029 && f == 3402048;
            if (row["wear_prop"] == "BodyType" && row["rule"].Length > 0 && row["model_note"].Length == 0
                && (f == m || (!knight && !row["rule"].StartsWith("quest-outfit", StringComparison.Ordinal) && (m % 2 != 1 || f != m + 1))))
                bad.Add($"{key}: body {m}/{f}: a shop pair is male odd / female = male + 1, a quest look has its own female body");
            if (row["wear_prop"] == "Hat" && int.Parse(row["color"]) is < 0 or > 2) bad.Add($"{key}: CapColor {row["color"]} outside 0..2");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
