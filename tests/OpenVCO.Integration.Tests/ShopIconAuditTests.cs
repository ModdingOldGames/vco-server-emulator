using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The icon of every article a BBO merchant was seen selling, against data/game/research-070/items/shop_icon_audit_070.csv
/// (tools/analysis/shop_icon_audit.py, Generator.ShopIconAudit070, docs/research/item-model-audit.md "Shop icons"). ICON-01:
/// the Medicine Cabinets wore the red healing potion, Ordinary letter paper a uniform, pet foods ore baskets, pet first aid
/// kits a grain sack, and drawings, moulds, metals, cannons and telescopes the guess of an older "by family" pass.
/// </summary>
[Collection("server")]
public sealed class ShopIconAuditTests
{
    private static readonly string Table = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "items", "shop_icon_audit_070.csv");
    private readonly ServerFixture _fixture;

    public ShopIconAuditTests(ServerFixture fixture) => _fixture = fixture;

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

    private int Served(string key)
    {
        GameData data = _fixture.Server!.Context.Data;
        return data.Items.Goods.ContainsKey(key) ? data.PhotoOf(key) : ItemCatalog.Number(key, "Photo");
    }

    [ClientInstallFact]
    public void Every_shop_icon_the_audit_decided_is_what_the_server_serves()
    {
        Assert.NotNull(_fixture.Server);
        var wrong = new List<string>();
        int fixedRows = 0, okRows = 0;
        Dictionary<string, int> decided = GeneratedContent.DecidedPictures(_fixture.Server!.Settings); // these win over the audit
        foreach (var row in Rows())
        {
            if (row["verdict"] is not ("wrong icon" or "ok")) continue;
            if (row["verdict"] == "ok") okRows++; else fixedRows++;
            int photo = Served(row["item_key"]);
            if (decided.TryGetValue(row["item_key"], out int later)) { Assert.Equal(later, photo); continue; }
            // an article that already wore one of the identical pictures keeps it
            var same = row["same_picture"].Split(' ', StringSplitOptions.RemoveEmptyEntries).Append(row["photo"]);
            if (!same.Contains(photo.ToString()))
                wrong.Add($"{row["item_key"]} {row["name"]}: serves {photo}, BBO shop shows {row["photo"]} ({row["confidence"]})");
        }
        // a later run of the script marks the fixed rows ok (their icon is served now): count both
        Assert.True(fixedRows + okRows >= 150, $"{fixedRows} fixed and {okRows} ok rows in the table");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [ClientInstallFact]
    public void The_reported_articles_wear_their_own_pictures()
    {
        Assert.NotNull(_fixture.Server);
        // the three Medicine Cabinets: BBO's Alchemist and Item Seller show the open chest of remedies 191232
        foreach (string key in new[] { "DJ007091", "DJ007092", "DJ007093" }) Assert.Equal(191232, Served(key));
        // Ordinary letter paper: the sheets and quill 190993, not a uniform
        Assert.Equal(190993, Served("IDName00004391"));
        // the pet first aid kits: the three 0.70 first-aid boxes (an estimate; BBO sells none), not the grain sack 192114
        Assert.Equal(192440, Served("IDName_Vet0010"));
        Assert.Equal(192441, Served("IDName_Vet0020"));
        Assert.Equal(192442, Served("IDName_Vet0030"));
        // pet foods: the food barrels 191250.., not the ore baskets 192301..
        Assert.Equal(191250, Served("IDName_feed0010"));
    }

    [ClientInstallFact]
    public void Articles_no_BBO_shelf_showed_take_the_picture_of_their_family()
    {
        Assert.NotNull(_fixture.Server);
        // Cod rc8 "audit all shop item icons again": drawings take the scroll their family shows on BBO shelves (sword
        // 190119, falchion 190133, axe 190134, gun 190121, clothes 190131, hats 190123), not the generic 140802 / 140817
        Assert.Equal(190119, Served("IDName00003715"));
        Assert.Equal(190133, Served("IDName00003722"));
        Assert.Equal(190134, Served("IDName00003734"));
        Assert.Equal(190121, Served("IDName00003747"));
        Assert.Equal(190131, Served("IDName00003771"));
        Assert.Equal(190123, Served("IDName00003813"));
        // grades of one article share the seen grade's picture (Secondary / High-level Medic Kit as the Low-level's)
        Assert.Equal(190255, Served("IDName00004699"));
        Assert.Equal(190255, Served("IDName00004701"));
        // a grade with its own picture in the family's run keeps it (High-Level Healing Potion 140103 beside 140101)
        Assert.Equal(140103, Served("IDName00003641"));
    }

    [ClientInstallFact]
    public void No_merchant_sells_the_Abrader()
    {
        Assert.NotNull(_fixture.Server);
        // Cod rc8: the Blacksmith sold an "Abrader" (NEW_009, a hand-made placeholder; the 0.70 whetstone repairs a weapon,
        // which this server does at the Blacksmith, and no BBO blacksmith shelf sells one). The article stays in the data.
        var sellers = _fixture.Server!.Context.Data.Npcs.Values
            .Where(npc => npc.Shop != null && npc.Shop.Values.Any(stock => stock.Contains("NEW_009")))
            .Select(npc => $"{npc.Id} {npc.Name}").ToList();
        Assert.True(sellers.Count == 0, string.Join(", ", sellers));
    }
}
