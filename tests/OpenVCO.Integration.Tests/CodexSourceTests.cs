using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Sessions;
using OpenVCO.Bots.Knowledge;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The Codex tells where every article comes from (docs/codex.md): nothing the server hands out may stand there without a
/// source, what ships carry is on the page of the article and of the battlefield, and a shortened list says so.</summary>
[Collection("server")]
public sealed class CodexSourceTests(ServerFixture fixture)
{
    private CodexBook Book => CodexBook.Wait(fixture.Server!.Context, TimeSpan.FromSeconds(60));

    /// <summary>Every article the server's data can hand out, read from that data and not from the Codex.</summary>
    private Dictionary<string, string> HandedOut()
    {
        var context = fixture.Server!.Context;
        GameData data = context.Data;
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string item, string how) { if (item.Length > 0) all.TryAdd(item, how); }
        QuestCompletability check = QuestCompletability.Check(context.Settings, data, QuestBook.For(context.Settings));
        foreach (string item in check.Obtainable) Add(item, check.SourceOf[item]);
        SeaWorld sea = SeaWorld.Of(context);
        foreach (var (table, drops) in sea.Combat.Loot) foreach (SeaLootDrop drop in drops) Add(drop.Item, "sea loot " + table);
        foreach (PirateRank rank in sea.Combat.Ranks)
        {
            Add(SeaSpoils.ClothOf(rank.Rank), "pirates");
            foreach (string goods in SeaSpoils.GoodsOf(data, rank.Rank)) Add(goods, "smugglers");
        }
        RecipeBook recipes = RecipeBook.For(context.Settings);
        foreach (DrawingDrop drop in recipes.DrawingDrops) foreach (string drawing in drop.Drawings.Where(recipes.IsDrawing)) Add(drawing, "drawing " + drop.Target);
        foreach (MarketPort port in GameplayData.For(context.Settings).Ports) foreach (string goods in port.Produces.Keys) Add(goods, "market");
        foreach (CannonDefinition cannon in sea.Data.Cannons.Where(c => c.Sold)) Add(cannon.Name, "shipyard");
        foreach (AmmunitionDefinition round in sea.Data.Ammunition.Where(a => a.Sold)) Add(round.Name, "shipyard");
        foreach (SupplyDefinition supply in ShipCatalog.Load(context.Settings).Supplies.Where(s => s.Sold)) Add(supply.Item, "shipyard");
        foreach (string part in GameplayData.For(context.Settings).Shipyards.SelectMany(y => ClientSession.YardArmourShelf(data, y.MaxTier).Concat(ClientSession.YardItemShelf(data, y.MaxTier)))) Add(part, "shipyard");
        TreasureRules treasure = TreasureBook.For(context.Settings).Rules;
        foreach (string item in treasure.PieceItems.Concat(treasure.MapItems)) Add(item, "treasure hunting");
        foreach (GameEventDefinition festival in data.Events.Events)
        {
            foreach (EventTurnIn turnIn in festival.TurnIns)
                foreach (string item in turnIn.Items.Keys.Concat(turnIn.ItemsBySex.Values.SelectMany(s => s.Keys)).Concat(turnIn.RandomItem)) Add(item, festival.Key + " turn-in");
            foreach (string item in festival.KillDrops.Keys) Add(item, festival.Key + " drop");
            Add(festival.GatherDrop?.Item ?? "", festival.Key + " gathering");
            Add(festival.Race?.Item ?? "", festival.Key + " race");
        }
        foreach (InstanceDefinition instance in InstanceData.Load(context.Settings, data.Scenes).Instances)
            foreach (LootDrop drop in instance.FloorBossLoot) Add(drop.Item, instance.Key);
        Add(data.Research070.Keys.KeyItem, "Guardian's Hearts");
        Add(data.Research070.Keys.ChestKey, "entrance chest");
        foreach (CropKind crop in Crops070.All) { Add(crop.Seed, "farming"); Add(crop.Crop, "farming"); }
        foreach (PetSpecies pet in PetCatalog.For(context.Settings).Species) Add(pet.Whistle, "taming");
        foreach (string tool in data.Rules.Skills.GrantedTools.Values) Add(tool, "tutor");
        foreach (string clothes in new[] { StarterClothes.European, StarterClothes.Arabian }) Add(clothes, "start");
        foreach (string item in new[] { ExpeditionRules.Fish, ExpeditionRules.HighKit, ExpeditionRules.RescueGift, "DJ007069" }) Add(item, "exploring");
        return all;
    }

    [ClientInstallFact]
    public void Every_article_the_server_hands_out_shows_a_source()
    {
        CodexBook book = Book;
        Dictionary<string, string> all = HandedOut();
        // cash shop articles, logbooks and articles without a name have no page
        GameData data = fixture.Server!.Context.Data;
        var shown = all.Where(a => !data.CashShop.IsBlocked(a.Key) && ItemCatalog.Text(a.Key, "GoodsType") != "Logbook" && data.NameOf(a.Key) is { Length: > 0 } name && name != a.Key).ToList();
        var pageless = shown.Where(a => !book.Has("item", a.Key)).Select(a => $"{a.Key} {data.NameOf(a.Key)} ({a.Value})").ToList();
        Assert.True(pageless.Count == 0, pageless.Count + " articles without a page: " + string.Join("; ", pageless.Take(60)));
        Assert.True(shown.Count > 1000, "only " + shown.Count + " articles");
        var silent = shown.Where(a => book.Page("item", a.Key).Blocks.Any(b => b.Text == CodexBook.NoSource))
            .Select(a => $"{a.Key} {fixture.Server!.Context.Data.NameOf(a.Key)} ({a.Value})").ToList();
        Assert.True(silent.Count == 0, silent.Count + " articles without a source: " + string.Join("; ", silent.Take(60)));
    }

    [ClientInstallFact]
    public void Battlefield_pages_and_article_pages_tell_what_the_flagship_carries()
    {
        CodexBook book = Book;
        SeaWorld sea = SeaWorld.Of(fixture.Server!.Context);
        SeaBattlefield field = sea.Combat.Battlefields.First(f => f.Flagship != null && sea.Combat.Loot.ContainsKey(f.Flagship.Loot));
        SeaLootDrop drop = sea.Combat.Loot[field.Flagship!.Loot].First(d => book.Has("item", d.Item));
        CodexBlock carried = After(book.Page("scene", "bf-" + field.Key), "What the pirates carry");
        Assert.Contains(carried.Rows, r => r.Cells[1].Contains("item:" + drop.Item + "|", StringComparison.Ordinal) && r.Cells[2] == drop.ChancePercent + "%");
        CodexBlock ships = After(book.Page("item", drop.Item), "Looted from ships");
        Assert.Contains(ships.Rows, r => r.Cells[0].Contains("bf-" + field.Key, StringComparison.Ordinal) && r.Cells[2] == drop.ChancePercent + "%");
        // the ranks' cloth, with the chance the sinking rolls
        Assert.Contains(After(book.Page("item", SeaSpoils.ClothOf(3)), "Looted from ships").Rows, r => r.Cells[1] == "3" && r.Cells[2] == sea.Combat.MaterialPercent + "%");
    }

    [ClientInstallFact]
    public void A_shortened_list_says_how_many_are_missing()
    {
        CodexBook book = Book;
        RecipeBook recipes = RecipeBook.For(fixture.Server!.Context.Settings);
        // the material of the most recipes: 40 lines and the rest as a number
        var uses = recipes.All.SelectMany(r => r.Ingredients.Select(i => (Item: i.Name, r.Name))).Distinct().GroupBy(u => u.Item)
            .Where(g => book.Has("item", g.Key)).MaxBy(g => g.Count())!;
        Assert.True(uses.Count() > 40);
        List<CodexBlock> page = book.Page("item", uses.Key).Blocks.ToList();
        int at = page.FindIndex(b => b.Text == "Used to make");
        Assert.All(page.Skip(at + 1).Take(40), b => Assert.Equal("li", b.T));
        Assert.Equal($"... and {uses.Count() - 40} more.", page[at + 41].Text);
    }

    [ClientInstallFact]
    public void Sources_read_in_every_language()
    {
        CodexBook book = Book;
        var context = fixture.Server!.Context;
        foreach (string language in new[] { "de", "tr", "es", "fr", "zh" })
        {
            var text = VoyageCentury.Core.Localization.Localizer.For(context.Settings, context.Data.Strings).Of(language);
            var english = new HashSet<string>(StringComparer.Ordinal);
            foreach (string item in book.Ids("item"))
                foreach (CodexBlock block in book.Page("item", item).Blocks.SkipWhile(b => b.T != "h3").Where(b => b.T is "h3" or "li" or "quote" or "p"))
                {
                    // what stands outside the links and is no name or number has to change
                    string plain = System.Text.RegularExpressions.Regex.Replace(block.Text, @"\[\[[^\]]*\]\]", "");
                    if (plain.Count(char.IsLetter) < 25 || plain.Contains(" - ", StringComparison.Ordinal)) continue;
                    if (VoyageCentury.Core.Localization.CodexText.Line(block.Text, text) is var done
                        && System.Text.RegularExpressions.Regex.Replace(done, @"\[\[[^\]]*\]\]", "") == plain) english.Add(block.Text);
                }
            Assert.True(english.Count == 0, language + ": " + string.Join(" / ", english.Take(20)));
        }
    }

    [Fact]
    public void A_link_stays_whole_inside_a_translated_sentence()
    {
        var text = new OpenVCO.Formats.I18n.Translator("de");
        text.AddTable(new Dictionary<string, string> { ["{0} Ship {1}"] = "Schiff {0} {1}", ["During {0}: a reward from {1}"] = "Bei {0}: Belohnung von {1}", ["Mr. Romantic"] = "Herr Romantik" });
        Assert.Equal("Bei Valentine's Day: Belohnung von [[npc:1|Herr Romantik]]",
            VoyageCentury.Core.Localization.CodexText.Line("During Valentine's Day: a reward from [[npc:1|Mr. Romantic]]", text));
        Assert.Equal("[[quest:76|Schiff Old IV]], [[item:x|Rope]]", VoyageCentury.Core.Localization.CodexText.Line("[[quest:76|Old Ship IV]], [[item:x|Rope]]", text));
    }

    /// <summary>An article without an entry of its own was worth the 10 silver of an unknown one and had no picture (the bosses' cannons).</summary>
    [ClientInstallFact]
    public void Every_article_the_server_hands_out_has_a_price_and_a_picture_of_its_own()
    {
        GameData data = fixture.Server!.Context.Data;
        var unknown = HandedOut().Where(a => !data.CashShop.IsBlocked(a.Key) && data.NameOf(a.Key) != a.Key && (!data.Items.Goods.ContainsKey(a.Key) || data.PhotoOf(a.Key) == 0))
            .Select(a => $"{a.Key} {data.NameOf(a.Key)} ({a.Value})").ToList();
        Assert.True(unknown.Count == 0, unknown.Count + " articles without a price or picture: " + string.Join("; ", unknown.Take(40)));
        foreach (CannonDefinition cannon in SeaContent.Load(fixture.Server!.Context.Settings).Cannons)
        {
            Assert.Equal(cannon.Price, data.PriceOf(cannon.Name));
            CodexPage page = Book.Page("item", cannon.Name);
            Assert.Equal(cannon.Photo, page.Icon);
            Assert.Contains(page.Blocks, b => b.Text == "Type" && b.Value == "Ship: cannons");
            Assert.Contains(page.Blocks, b => b.Text == "Level" && b.Value == cannon.Grade.ToString());
        }
    }

    [Fact]
    public void How_long_a_creature_stays_away_is_told_in_every_language()
    {
        string root = Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n");
        foreach (string language in new[] { "de", "tr", "es", "fr", "zh" })
        {
            var table = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root, language, "codex.json")))!;
            var text = new OpenVCO.Formats.I18n.Translator(language);
            text.AddTable(table);
            foreach (string line in new[] { "16 s to 23 s", "90 s to 3 min", "2 min to 5 min" })
                Assert.NotEqual(line, VoyageCentury.Core.Localization.CodexText.Line(line, text));
        }
    }

    private static CodexBlock After(CodexPage page, string heading)
    {
        int at = Array.FindIndex(page.Blocks.ToArray(), b => b.Text == heading);
        Assert.True(at >= 0, page.Kind + " " + page.Id + " has no heading " + heading);
        return page.Blocks[at + 1];
    }
}
