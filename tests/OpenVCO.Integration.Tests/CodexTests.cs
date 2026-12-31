using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Persistence;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The in-game Codex (docs/codex.md): guide parsing, the index, what it hides, pages, and the wire protocol.</summary>
[Collection("server")]
public sealed class CodexTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(60);

    private CodexBook Book => CodexBook.Wait(fixture.Server!.Context, Wait);

    [Fact]
    public void Guide_front_matter_and_markdown_become_blocks()
    {
        Guide? g = GuideBook.Parse("x", "---\nid: sailing\ntitle: Sailing\ncategory: Sea\norder: 2\nrelated: [guide:trading, item:Bread]\nsummary: Ships.\n---\n# Sailing\n\nBuy a **ship** at [[npc:1|the dock]].\n\n- one\n- two\n\n| A | B |\n|---|---|\n| [[item:x|a|b]] | 2 |\n\n![Deck](shot:deck.png)\n");
        Assert.NotNull(g);
        Assert.Equal("sailing", g!.Id);
        Assert.Equal("Sea", g.Category);
        Assert.Equal(2, g.Order);
        Assert.Equal(["guide:trading", "item:Bread"], g.Related);
        Assert.Null(GuideBook.Parse("y", "# no front matter"));

        var blocks = CodexMarkdown.ToBlocks(g.Body, (kind, id, label) => kind == "npc" ? CodexBook.Link(kind, id, label ?? id) : label ?? id);
        Assert.Equal("h1", blocks[0].T);
        Assert.Contains(blocks, b => b.T == "p" && b.Text.Contains("[[npc:1|the dock]]") && b.Text.Contains("**ship**"));
        Assert.Equal(2, blocks.Count(b => b.T == "li"));
        CodexBlock table = Assert.Single(blocks, b => b.T == "table");
        Assert.Equal(2, table.Rows!.Length);
        Assert.Equal("a|b", table.Rows[1].Cells[0]);
        Assert.Contains(blocks, b => b.T == "shot" && b.Value == "deck.png");
    }

    [ClientInstallFact]
    public void Search_finds_every_kind_grouped()
    {
        CodexBook book = Book;
        foreach ((string kind, _) in CodexBook.Kinds.Where(k => k.Kind != "guide" || book.Guides.Guides.Count > 0))
            Assert.True(book.CountOf(kind) > 0, kind + " is empty");
        CodexFound found = book.Search("athens");
        Assert.Contains(found.Groups, g => g.Kind == "scene" && g.Hits.Any(h => h.Name.Contains("Athens")));
        Assert.Contains(found.Groups, g => g.Kind == "npc");
        Assert.All(found.Groups, g => Assert.True(g.Hits.Length <= CodexBook.HitsPerKind && g.Total >= g.Hits.Length));
        Assert.Empty(book.Search("   ").Groups);
        CodexList list = book.List("item", "");
        Assert.NotEmpty(list.Groups);
        Assert.Equal(list.Groups.Length, list.Counts.Length);
        Assert.NotEmpty(list.Hits);
    }

    [ClientInstallFact]
    public void Hidden_npcs_quests_and_cash_items_stay_out()
    {
        CodexBook book = Book;
        var context = fixture.Server!.Context;
        var hidden = context.Data.Npcs.Values.Where(n => n.Hidden.Length > 0).ToList();
        Assert.NotEmpty(hidden);
        Assert.All(hidden, n => Assert.False(book.Has("npc", n.Id.ToString()), "hidden NPC " + n.Id));
        QuestBook quests = QuestBook.For(context.Settings);
        var hiddenQuests = quests.Quests.Where(q => quests.IsHidden(q.Id)).ToList();
        Assert.NotEmpty(hiddenQuests);
        Assert.All(hiddenQuests, q => Assert.False(book.Has("quest", q.Id.ToString()), "hidden quest " + q.Id));
        var cash = ItemCatalog.Names.Where(context.Data.CashShop.IsBlocked).ToList();
        Assert.NotEmpty(cash);
        Assert.All(cash, k => Assert.False(book.Has("item", k), "cash item " + k));
        // a link to hidden content is plain text
        Assert.Equal("x", book.LinkTo("npc", hidden[0].Id.ToString(), "x"));
        // no page sells or rewards a cash article
        foreach (var npc in context.Data.Npcs.Values.Where(n => n.Shop is { Count: > 0 } && n.Hidden.Length == 0).Take(40))
        {
            string json = book.PageJson("npc", npc.Id.ToString());
            Assert.DoesNotContain(cash, k => json.Contains("[[item:" + k + "|"));
        }
    }

    [ClientInstallFact]
    public void Every_kind_has_a_page_with_links_that_resolve()
    {
        CodexBook book = Book;
        foreach ((string kind, _) in CodexBook.Kinds)
        {
            var hits = book.List(kind, "").Hits.Take(5).ToList();
            foreach (CodexHit hit in hits)
            {
                CodexPage page = book.Page(kind, hit.Id);
                Assert.False(page.Missing, kind + " " + hit.Id);
                Assert.NotEmpty(page.Blocks);
                Assert.DoesNotContain(page.Blocks, b => b.T == "quote" && b.Text == "This page could not be built.");
                foreach (CodexBlock b in page.Blocks)
                foreach (System.Text.RegularExpressions.Match m in CodexMarkdown.Link.Matches(b.Text + " " + b.Value + string.Concat(b.Rows?.SelectMany(r => r.Cells) ?? [])))
                    Assert.True(book.Has(m.Groups["kind"].Value, m.Groups["id"].Value), kind + " " + hit.Id + " links to " + m.Value);
            }
        }
        Assert.True(book.Page("npc", "999999999").Missing);
        Assert.NotEmpty(book.Page("home", "home").Blocks);
    }

    [ClientInstallFact]
    public void Item_monster_and_npc_pages_show_sources_and_go_there()
    {
        CodexBook book = Book;
        var data = fixture.Server!.Context.Data;
        var seller = data.Npcs.Values.First(n => n.Hidden.Length == 0 && n.Shop is { Count: > 0 } && n.Shop.Values.Any(s => s.Any((string k) => book.Has("item", k))));
        string sold = seller.Shop!.Values.SelectMany(s => s).First((string k) => book.Has("item", k));
        CodexPage item = book.Page("item", sold);
        Assert.Contains(item.Blocks, b => b.T == "h3" && b.Text == "Sold by");
        CodexPage npc = book.Page("npc", seller.Id.ToString());
        CodexBlock go = Assert.Single(npc.Blocks, b => b.T == "go");
        Assert.Equal(seller.Scene, go.Go!.Scene);
        Assert.Equal(seller.Id, go.Go.Id);
        var monster = book.List("monster", "Level 1-10").Hits.First();
        CodexPage mp = book.Page("monster", monster.Id);
        Assert.Contains(mp.Blocks, b => b.T == "go" && b.Go!.Spots.Length > 0);
        Assert.Contains(mp.Blocks, b => b.T == "kv" && b.Text == "HP");
    }

    /// <summary>The fields' Yields are the client's discovery list; the Codex sent players to them for plants no field gives.</summary>
    [ClientInstallFact]
    public void Fields_are_listed_only_for_the_seeds_and_crops_they_give()
    {
        bool Gathered(string item) => Book.Page("item", item)!.Blocks.Any(b => b.T == "h3" && b.Text == "Gathered");
        Assert.False(Gathered("IDName00002796")); // an orchid of finding_plant.ini
        foreach (int scene in GameplayData.For(fixture.Server!.Settings).Nodes.Where(n => n.Skill == "SKILL_PLANTING").Select(n => n.Scene).Distinct())
            foreach (var kind in OpenVCO.Bots.Knowledge.Crops070.WildIn(scene))
                Assert.True(Gathered(kind.Seed) && Gathered(kind.Crop), $"{kind.Seed} at {scene}");
        // a plant that grows only outside the districts, with the places where it stands
        Assert.Contains(Book.Page("item", "IDName00000255")!.Blocks, b => b.Go != null && b.Go.Spots.Length >= 10 && b.Go.Spots.All(s => s.Scene == 1030999));
        Assert.False(Gathered("IDName00006670")); // a quest's wise man, no plant
    }

    [Fact]
    public void Low_level_quests_link_existing_guides()
    {
        var ids = Directory.EnumerateFiles(Path.Combine(TestEnvironment.RepositoryRoot, "docs", "guides"), "*.md")
            .Select(f => GuideBook.Parse(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))?.Id).OfType<string>().ToHashSet();
        // the agreed guide ids (docs/guides/README.md); a link shows only once its guide file exists
        string[] agreed = ["getting-started", "professions", "character-stats", "skills", "land-combat", "sea-combat", "ship-stats", "sailing",
            "exploration", "treasure-maps", "trading", "gathering", "crafting", "reputation", "pvp", "guilds", "pets", "instances", "events", "banking", "bots", "bounty-boards", "companies", "company-ships", "pack-animals", "expeditions"];
        Assert.All(ids, id => Assert.Contains(id, agreed));
        foreach (int quest in Enumerable.Range(740, 27).Concat([614, 615, 616, 617]))
        {
            string? guide = CodexQuestLinks.GuideOf(quest);
            Assert.NotNull(guide);
            Assert.Contains(guide, agreed);
        }
        Assert.All(CodexQuestLinks.All.Values, g => Assert.Contains(g, agreed));
    }

    [ClientInstallFact]
    public async Task Client_gets_search_pages_and_voyage_log_links()
    {
        CodexBook book = Book;
        var c = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "Itcodex", Password = "secret" });
        using var _ = c;
        await c.JoinAsync("Itcodex");
        Assert.True(await c.PumpUntilAsync(() => c.World.Self.MoveCount > 0 && c.World.Views.Count > 0, TimeSpan.FromSeconds(15)));
        var parts = new Dictionary<string, StringBuilder>();
        var replies = new List<(string Kind, JsonElement Json)>();
        var journal = new StringBuilder();
        var log = new List<JsonElement>();
        c.ScriptReceived += msg =>
        {
            var cmd = ScriptCommand.Parse(msg.Text);
            if (cmd.Verb == "VoyageLog")
            {
                if (cmd.Words[1] == "0") journal.Clear();
                journal.Append(cmd.Words[3]);
                if (journal.Length == int.Parse(cmd.Words[2])) log.Add(JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(journal.ToString())));
                return;
            }
            // "Codex <kind> <offset> <length> <piece>" (Words leaves out the verb)
            if (cmd.Verb != "Codex" || cmd.Words.Length < 4) return;
            string kind = cmd.Words[0];
            if (cmd.Words[1] == "0") parts[kind] = new StringBuilder();
            parts[kind].Append(cmd.Words[3]);
            if (parts[kind].Length == int.Parse(cmd.Words[2]))
                replies.Add((kind, JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(parts[kind].ToString()))));
        };
        c.Command("Codex Search fishing");
        Assert.True(await c.PumpUntilAsync(() => replies.Any(r => r.Kind == "Found"), TimeSpan.FromSeconds(10)));
        Assert.True(replies.First(r => r.Kind == "Found").Json.GetProperty("Groups").GetArrayLength() > 0);
        string npc = book.List("npc", "").Hits[0].Id;
        c.Command("Codex Page npc " + npc);
        Assert.True(await c.PumpUntilAsync(() => replies.Any(r => r.Kind == "Page"), TimeSpan.FromSeconds(10)));
        Assert.Equal(npc, replies.First(r => r.Kind == "Page").Json.GetProperty("Id").GetString());
        c.Command("Codex List ship");
        Assert.True(await c.PumpUntilAsync(() => replies.Any(r => r.Kind == "List"), TimeSpan.FromSeconds(10)));

        var world = fixture.Server!.Context.World;
        lock (world.Sync)
        {
            var s = world.Sessions.Single(x => x.Name == "Itcodex");
            s.Character.Quests.Add(new QuestProgress { Id = 741 });
            s.VoyageLog(["VoyageLog", "refresh"]);
        }
        Assert.True(await c.PumpUntilAsync(() => log.Count > 0, TimeSpan.FromSeconds(10)));
        string text = string.Join("\n", log.Select(j => j.GetRawText()));
        if (book.Guides.ById.ContainsKey("skills"))
            Assert.Contains("\"Codex\":\"skills\"", text);
    }

    // Owner report (rc10): the Codex window hung on "Loading" while the captain's ship was sunk. A fallen or sunk captain's
    // commands wait for Return to Homeland, and the Codex words were dropped with them; reading the book is not play.
    [ClientInstallFact]
    public async Task Codex_answers_a_fallen_or_sunk_captain()
    {
        _ = Book;
        var c = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "Itcodexsunk", Password = "secret" });
        using var _c = c;
        await c.JoinAsync("Itcodexsunk");
        Assert.True(await c.PumpUntilAsync(() => c.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15)));
        var kinds = new List<string>();
        c.ScriptReceived += msg =>
        {
            var cmd = ScriptCommand.Parse(msg.Text);
            if (cmd.Verb == "Codex" && cmd.Words.Length >= 4 && cmd.Words[1] == "0") kinds.Add(cmd.Words[0]);
        };
        var world = fixture.Server!.Context.World;
        var fallen = typeof(VoyageCentury.Core.Sessions.ClientSession).GetProperty("Fallen",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!;
        VoyageCentury.Core.Sessions.ClientSession s;
        lock (world.Sync)
        {
            s = world.Sessions.Single(x => x.Name == "Itcodexsunk");
            fallen.SetValue(s, true);
        }
        try
        {
            c.Command("Codex Search fishing");
            Assert.True(await c.PumpUntilAsync(() => kinds.Contains("Found"), TimeSpan.FromSeconds(10)), "no Codex answer while awaiting Return to Homeland");
            c.Command("Codex Home");
            Assert.True(await c.PumpUntilAsync(() => kinds.Contains("Page"), TimeSpan.FromSeconds(10)));
        }
        finally
        {
            lock (world.Sync) fallen.SetValue(s, false);
        }
    }

    [ClientInstallFact]
    public void Pages_carry_their_models()
    {
        CodexBook book = Book;
        var context = fixture.Server!.Context;
        // an article cut for both sexes with a separate female model: one look each, on the stock roles, in its slot
        string coat = ItemCatalog.Names.First(k => book.Has("item", k) && ItemCatalog.Text(k, "WearProp") == "BodyType"
            && ItemCatalog.NeedSex(k) == null && ItemCatalog.Number(k, "WearModelF") is int f && f != 0 && f != ItemCatalog.Number(k, "WearModel"));
        CodexView[] looks = book.Page("item", coat).Views!;
        Assert.Equal(["Men", "Women"], looks.Select(v => v.Label));
        Assert.All(looks, v => Assert.Equal("BodyType", v.Slot));
        Assert.Contains(looks[1].Props!, p => p.N == "BodyType" && p.V == ItemCatalog.Number(coat, "WearModelF"));
        // a sword in the right hand, in the sword stance
        string sword = ItemCatalog.Names.First(k => book.Has("item", k) && ItemCatalog.Text(k, "WearProp") == "RightHand" && ItemCatalog.Number(k, "Kind") == 5);
        CodexView held = Assert.Single(book.Page("item", sword).Views!);
        Assert.Contains(held.Props!, p => p.N == "ActionSet" && p.V == 4);
        // bread is not worn
        Assert.Null(book.Page("item", ItemCatalog.Names.First(k => book.Has("item", k) && ItemCatalog.Text(k, "WearProp").Length == 0)).Views);

        CodexHit monster = book.List("monster", "").Hits[0];
        Assert.Equal("actor", Assert.Single(book.Page("monster", monster.Id).Views!).Kind);
        var npc = context.Data.Npcs.Values.First(n => book.Has("npc", n.Id.ToString()) && n.Model > 0);
        Assert.Equal(npc.Model, Assert.Single(book.Page("npc", npc.Id.ToString()).Views!).Model);
        CodexHit ship = book.List("ship", "").Hits[0];
        CodexView hull = Assert.Single(book.Page("ship", ship.Id).Views!);
        Assert.Equal("ship", hull.Kind);
        Assert.Contains(hull.Props!, p => p.N == "S/MastFront");
        Assert.Contains("\"Views\"", book.PageJson("ship", ship.Id));
    }
}

