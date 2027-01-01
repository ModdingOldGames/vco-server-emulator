using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The pictures of the articles that exist only for their buff (data/game/item-pictures.json): the Athens Apothecary showed
/// one red healing potion for everything he sells (player report by ghost35).
/// </summary>
[Collection("server")]
public sealed class ItemPictureTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public ItemPictureTests(ServerFixture fixture) => _fixture = fixture;

    private GameData Data => _fixture.Server!.Context.Data;

    [ClientInstallFact]
    public void Every_article_the_Apothecary_sells_has_its_own_picture()
    {
        List<string> shelf = Data.Npcs[GameData.ApothecaryId].Shop.SelectMany(tab => tab.Value).ToList();
        Assert.NotEmpty(shelf);
        List<string> plain = shelf.Where(item => Data.PhotoOf(item) is 0 or GeneratedContent.BuffArticlePhoto).ToList();
        Assert.True(plain.Count == 0, "no picture in item-pictures.json: " + string.Join(", ", plain));
        List<string> twice = shelf.GroupBy(Data.PhotoOf).Where(g => g.Count() > 1).Select(g => $"{g.Key}: {string.Join(", ", g)}").ToList();
        Assert.True(twice.Count == 0, "one picture for several articles: " + string.Join("; ", twice));
    }

    [ClientInstallFact]
    public void The_table_covers_every_buff_article_and_thrower_with_a_picture_the_client_has()
    {
        Dictionary<string, int> pictures = GeneratedContent.ArticlePictures(_fixture.Server!.Settings);
        List<string> articles = [.. GeneratedContent.BuffItemProps(_fixture.Server.Settings)!.Value.EnumerateObject().Select(p => p.Name), .. SeaWeapons.Throwers.Keys];
        Assert.Empty(articles.Except(pictures.Keys));
        Assert.Empty(pictures.Keys.Except(articles));
        string folder = Path.Combine(_fixture.Server.Settings.ClientPath, "resource", "TEXTURES", "prop");
        Assert.All(pictures, p => Assert.True(File.Exists(Path.Combine(folder, p.Value + ".tga.tx")), $"{p.Key}: no picture {p.Value}"));
    }

    [ClientInstallFact]
    public void Every_thrower_has_its_own_picture_and_none_shows_a_cannon()
    {
        List<int> throwers = SeaWeapons.Throwers.Keys.Select(Data.PhotoOf).ToList();
        Assert.Equal(40, throwers.Count);
        Assert.Equal(throwers.Count, throwers.Distinct().Count());
        Assert.Empty(throwers.Intersect(SeaNpcs.Load(_fixture.Server!.Settings).Cannons.Select(c => c.Photo)));
    }

    [ClientInstallFact]
    public void A_cannon_shows_the_picture_of_its_family_in_the_yard_the_ship_window_and_the_bag()
    {
        foreach (CannonDefinition cannon in SeaNpcs.Load(_fixture.Server!.Settings).Cannons.Where(c => Data.Items.Goods.ContainsKey(c.Name))) // boss guns are no articles
        {
            string name = Data.NameOf(cannon.Name);
            Assert.True(cannon.Photo == Data.PhotoOf(cannon.Name), $"{name}: seanpcs.json {cannon.Photo}, items.json {Data.PhotoOf(cannon.Name)}");
            Assert.True(ItemCatalog.Number(cannon.Name, "Photo", cannon.Photo) == cannon.Photo, $"{name}: itemprops.json has another picture");
            int[] family = name.Contains("Buckshot") ? [160103] : name.Contains("Dartling") || name.Contains("Quick Firer") ? [160102]
                : name.Contains("Howitzer") ? [160105] : [160101, 160105];
            Assert.True(family.Contains(cannon.Photo), $"{name} shows {cannon.Photo}");
        }
    }

    [ClientInstallFact]
    public Task A_buff_article_stored_with_the_old_red_potion_shows_its_new_picture_in_every_window()
        => ShowsInEveryWindow("oldpictures",
        [
            ("DJ003168", GeneratedContent.BuffArticlePhoto, 191239), // sailor flag
            ("IDName00003637", GeneratedContent.BuffArticlePhoto, GeneratedContent.BuffArticlePhoto), // the real healing potion
            ("DJ003160", 191215, 191215), // a copy with a picture of its own
        ]);

    [ClientInstallFact]
    public Task A_thrower_or_cannon_stored_with_the_shared_cannon_shows_its_new_picture_in_every_window()
        => ShowsInEveryWindow("oldcannons",
        [
            ("IDName00003604", SeaWeapons.ThrowerPhoto, 190591), // Greek Fire Thrower
            ("IDName_XZB003030", SeaWeapons.ThrowerPhoto, 160102), // Dictator Dartling Cannon
            ("IDName00000588", SeaWeapons.ThrowerPhoto, SeaWeapons.ThrowerPhoto), // the Light Cannon, whose picture it is
        ]);

    [ClientInstallFact]
    public Task Logs_and_timber_stored_with_a_shared_number_show_their_own_in_every_window()
        => ShowsInEveryWindow("oldshared",
        [
            ("IDName00004604", 190183, 110310), // Level 2 log, once the timber's
            ("IDName00003847", 190183, 190183), // Level 2 Timber, whose picture it is
            ("IDName00003846", 190182, 190192), // Level 1 Timber: the BBO server's number
        ]);

    [ClientInstallFact]
    public Task Drawings_and_a_ram_stored_with_a_shared_number_show_their_own_in_every_window()
        => ShowsInEveryWindow("oldshared2",
        [
            ("IDName00004211", 140802, 190122), // a drawing, once the letter
            ("IDName00000922", SeaWeapons.ThrowerPhoto, 130201), // a ram, once the cannon
        ]);

    [ClientInstallFact]
    public Task Treasures_and_story_articles_stored_with_the_book_or_medal_show_their_own_in_every_window()
        => ShowsInEveryWindow("oldshared3",
        [
            ("IDName00000881", 140803, 235126), // a painting, once the book
            ("IDName00004379", 140817, 142037), // a sea chart, once the medal
            ("IDName00004466", 140817, 140803), // a story book: the book is its picture
        ]);

    /// <summary>The number the BBO server sends for an article decides (owner, 2026-12-25): bbo_server_icons_070.csv lists every article
    /// of ours seen there, with a picture file 0.70 has as well.</summary>
    [ClientInstallFact]
    public void Every_article_seen_on_the_BBO_server_shows_the_number_it_sends()
    {
        string root = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH") ?? _fixture.Server!.Settings.ClientPath;
        string table = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "bbo", "bbo_server_icons_070.csv");
        string[][] rows = [.. File.ReadLines(table).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(','))];
        Assert.True(rows.Length >= 690, rows.Length + " articles");
        var wrong = new List<string>();
        foreach (string[] row in rows)
        {
            int photo = int.Parse(row[1]);
            int served = Data.PhotoOf(row[0]) is not 0 and var own ? own : ItemCatalog.Number(row[0], "Photo");
            object? bag = ClientSession.ItemProperties(new ItemStack { Name = row[0], Photo = served, Amount = 1 }, 1)["Photo"];
            if (served != photo || Convert.ToInt32(bag) != photo) wrong.Add($"{row[0]} {Data.NameOf(row[0])}: catalogue {served}, bag {bag}, BBO {photo}");
            if (!HasPicture(root, photo)) wrong.Add($"{row[0]}: 0.70 has no picture {photo}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>What BBO's shops show in screenshots goes by article (name and level), never by name alone: bbo_screenshot_icons_070.csv.
    /// The server's number wins over a screenshot.</summary>
    [ClientInstallFact]
    public void An_article_seen_in_a_BBO_shop_shows_that_picture()
    {
        string folder = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research-070", "bbo");
        string[][] Rows(string file) => [.. File.ReadLines(Path.Combine(folder, file)).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(','))];
        HashSet<string> sent = [.. Rows("bbo_server_icons_070.csv").Select(r => r[0])];
        var seen = Rows("bbo_screenshot_icons_070.csv").GroupBy(r => r[0]).ToDictionary(g => g.Key, g => g.Select(r => int.Parse(r[2])).ToHashSet());
        Assert.True(seen.Count >= 400, seen.Count + " articles");
        Assert.Empty(seen.Where(s => !sent.Contains(s.Key) && !s.Value.Contains(Data.PhotoOf(s.Key))).Select(s => s.Key).Order(StringComparer.Ordinal));
    }

    /// <summary>Two articles of one name keep their own pictures (2026-12-25: one table by name gave the Shooting 71 Flintlock the
    /// picture of the Shooting 11 one, and both Male Warrior Hats a third).</summary>
    [ClientInstallTheory]
    [InlineData("Flintlock", "IDName00003546", 210104, "IDName00003570", 210108)]
    [InlineData("Male Warrior Hat", "IDName00000503", 190365, "IDName00000515", 190381)]
    [InlineData("Female Warrior Hat", "IDName00000533", 190317, "IDName00000545", 190331)]
    public void Two_articles_of_one_name_keep_their_own_pictures(string name, string low, int lowPhoto, string high, int highPhoto)
    {
        foreach ((string key, int photo) in new[] { (low, lowPhoto), (high, highPhoto) })
        {
            Assert.Equal(name, Data.NameOf(key));
            Assert.Equal(photo, Data.PhotoOf(key));
            Assert.Equal(photo, Convert.ToInt32(ClientSession.ItemProperties(new ItemStack { Name = key, Photo = Data.PhotoOf(key), Amount = 1 }, 1)["Photo"]));
        }
    }

    /// <summary>item-pictures.json "Articles" wins everywhere: catalogue, tooltip, and a copy stored with the number it had before.</summary>
    [ClientInstallFact]
    public void A_decided_picture_shows_in_the_catalogue_the_tooltip_and_on_stored_copies()
    {
        string root = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH") ?? _fixture.Server!.Settings.ClientPath;
        Dictionary<string, int> decided = GeneratedContent.DecidedPictures(_fixture.Server!.Settings);
        Assert.True(decided.Count >= 180, decided.Count + " articles");
        Assert.All(decided, d =>
        {
            Assert.True(Data.PhotoOf(d.Key) == d.Value, $"{d.Key}: catalogue {Data.PhotoOf(d.Key)}, decided {d.Value}");
            Assert.Equal(d.Value, Convert.ToInt32(ClientSession.ItemProperties(new ItemStack { Name = d.Key, Photo = 190150, Amount = 1 }, 1)["Photo"]));
            Assert.True(HasPicture(root, d.Value), $"{d.Key}: no picture {d.Value}");
        });
    }

    /// <summary>The crafted rigging has a numbered 0.70 picture per level: canvas, ropes, anchors.</summary>
    [ClientInstallTheory]
    [InlineData(3858, 190202)]
    [InlineData(3878, 190212)]
    [InlineData(3898, 190222)]
    public void Crafted_sails_hawsers_and_anchors_show_the_number_of_their_level(int first, int photo)
    {
        for (int level = 0; level < 10; level++) Assert.Equal(photo + level, Data.PhotoOf($"IDName{first + 2 * level:D8}"));
    }

    /// <summary>One picture per article: the bag's number (itemprops.json) never differs from the catalogue's (items.json).</summary>
    [ClientInstallFact]
    public void The_bag_and_the_shop_show_the_same_picture()
    {
        List<string> two = [.. Data.Items.Goods.Where(g => g.Value.Photo != 0 && ItemCatalog.Number(g.Key, "Photo", g.Value.Photo) != g.Value.Photo)
            .Select(g => $"{g.Key} {Data.NameOf(g.Key)}: shop {g.Value.Photo}, bag {ItemCatalog.Number(g.Key, "Photo")}")];
        Assert.True(two.Count == 0, string.Join("\n", two));
    }

    [ClientInstallFact]
    public Task Articles_stored_before_the_pictures_were_decided_show_them_in_every_window()
        => ShowsInEveryWindow("olddecided",
        [
            ("IDName00000438", 210023, 210150), // Axe, once a hoe
            ("IDName00003898", 190150, 190222), // Level 1 Anchor, once pig iron
            ("NEW_004", 190150, 191117), // Rage Liquid Medicine
        ]);

    [ClientInstallFact]
    public Task Rigging_stored_with_the_old_pictures_shows_its_level_in_every_window()
        => ShowsInEveryWindow("oldrigging",
        [
            ("IDName00003876", 190215, 190211), // Level 10 Sail, once the rope numbered 4
            ("IDName00003896", 190212, 190221), // Level 10 Hawser, once the rope numbered 1
        ]);

    private static bool HasPicture(string client, int photo)
        => new[] { "prop", Path.Combine("interface", "icon"), Path.Combine("interface", "finding") }.Any(folder => new[] { ".tga.tx", ".bmp.tx" }
            .Any(end => File.Exists(Path.Combine(client, "resource", "TEXTURES", folder, photo + end))));

    /// <summary>Owner, 2027-01-01: "Also fix missing trade icons" (19 expedition goods had number 0, a plain disc). Whatever a player
    /// can get has a number in the bag whose picture 0.70 holds: the whole catalogue, and what shops, drops, quests, recipes and
    /// expeditions give beyond it.</summary>
    [ClientInstallFact]
    public void Every_article_a_player_can_get_has_a_picture()
    {
        string root = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH") ?? _fixture.Server!.Settings.ClientPath;
        QuestCompletability check = QuestCompletability.Check(_fixture.Server!.Settings, Data, QuestBook.For(_fixture.Server.Settings));
        RecipeBook book = RecipeBook.For(_fixture.Server.Settings);
        HashSet<string> articles = [.. Data.Items.Goods.Keys, .. check.Obtainable, .. book.All.Select(r => r.Name), .. book.All.Select(r => r.Drawing).Where(d => d.Length > 0)];
        Assert.True(articles.Count > 5000, articles.Count + " articles");
        List<string> bare = [.. articles.Where(a => a != "IDName00002518") // Salmon, Trout: the client takes the trout's
            .Select(a => (Key: a, Photo: Convert.ToInt32(ClientSession.ItemProperties(new ItemStack { Name = a, Amount = 1 }, 1)["Photo"])))
            .Where(a => a.Photo == 0 || !HasPicture(root, a.Photo)).Select(a => $"{a.Key} {Data.NameOf(a.Key)}: {a.Photo}").Order(StringComparer.Ordinal)];
        Assert.True(bare.Count == 0, bare.Count + " without a picture:\n" + string.Join("\n", bare));
    }

    /// <summary>A recipe has a picture number of its own: the one of the article it makes.</summary>
    [ClientInstallFact]
    public void A_recipe_of_the_expeditions_shows_the_article_it_makes()
    {
        List<RecipeDefinition> recipes = [.. RecipeBook.For(_fixture.Server!.Settings).All.Where(r => r.Name.StartsWith("OVR", StringComparison.Ordinal))];
        Assert.NotEmpty(recipes);
        Assert.Empty(recipes.Where(r => r.Photo != Data.PhotoOf(r.Name)).Select(r => $"{r.Name} {Data.NameOf(r.Name)}: recipe {r.Photo}, article {Data.PhotoOf(r.Name)}"));
    }

    /// <summary>The bag shows an animal, plant, shell, treasure or relic with the picture the discovery catalogue names for it.</summary>
    [ClientInstallFact]
    public void Discovered_articles_show_the_picture_of_their_entry_in_the_catalogue()
    {
        string root = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH")!;
        var byPhoto = new Dictionary<int, string>();
        int missing = 0;
        foreach ((string key, GoodsDefinition goods) in Data.Items.Goods.Where(g => g.Value.Photo is >= 231000 and < 236000))
        {
            if (key is "IDName00001019" or "IDName00001020" or "IDName00001021" or "IDName00001022" or "IDName00001023" or "IDName00003537") continue; // sea serpent trophies, squid: no picture of their own, they show the creature
            Assert.True(byPhoto.TryAdd(goods.Photo, key), $"{key} and {byPhoto[goods.Photo]} share {goods.Photo}");
            if (!File.Exists(Path.Combine(root, "resource", "TEXTURES", "interface", "finding", goods.Photo + ".bmp.tx"))) missing++;
        }
        Assert.True(byPhoto.Count > 1000, byPhoto.Count + " articles");
        Assert.True(missing <= 1, missing + " pictures are not in the install"); // Salmon, Trout: the client takes the trout's
        Assert.Equal(170116, Data.PhotoOf("IDName00002706")); // olives: the plant picture is theirs
        Assert.DoesNotContain(TreasureBook.For(_fixture.Server!.Settings).Spots.Values, s => s.Treasure.Length > 0 && Data.PhotoOf(s.Treasure) == 140803
            && s.Treasure is not ("IDName00004397" or "IDName00004400" or "IDName00004404")); // three without an entry
    }

    /// <summary>Player report 2026-12-24: Turtle Shell and Crab Shell showed the striped hide.</summary>
    [ClientInstallFact]
    public void A_shell_never_shows_a_hide()
    {
        int[] hides = [170318, 190405, 190406, 190412, 190424, 110203, 110209, 110210, 110211, 110212];
        var shells = Data.Items.Goods.Keys.Where(k => System.Text.RegularExpressions.Regex.IsMatch(Data.NameOf(k), @"\bshells?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
        Assert.Contains("IDName00004657", shells);
        Assert.All(shells, k => Assert.DoesNotContain(Data.PhotoOf(k), hides));
        Assert.Equal((190407, 190409, 190412), (Data.PhotoOf("IDName00004657"), Data.PhotoOf("IDName00004659"), Data.PhotoOf("IDName00004662"))); // the last one: Worn Hide
        Assert.Equal(190407, ClientSession.ItemProperties(new ItemStack { Name = "IDName00004657", Photo = 170318, Amount = 1 }, 1)["Photo"]); // a stored one
    }

    /// <summary>The borrowed pictures of the monster drops (the striped hide, the first cloth roll, the plain fish) are only left on
    /// the articles they belong to, and a stack stored with one of them shows its own picture.</summary>
    [ClientInstallFact]
    public void Monster_drops_do_not_borrow_a_picture()
    {
        string[] With(int photo) => Data.Items.Goods.Keys.Where(k => Data.PhotoOf(k) == photo).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["IDName00003468"], With(170318));
        Assert.Equal(["IDName00003422"], With(170112));
        Assert.Equal(["CJ001272", "IDName00003835"], With(190162)); // both cloth
        Assert.Equal(190416, ClientSession.ItemProperties(new ItemStack { Name = "IDName00000967", Photo = 170318, Amount = 1 }, 1)["Photo"]);
        Assert.Equal(190641, ClientSession.ItemProperties(new ItemStack { Name = "IDName00000984", Photo = 190162, Amount = 1 }, 1)["Photo"]);
        Assert.Equal(170616, ClientSession.ItemProperties(new ItemStack { Name = "IDName00003532", Photo = 170112, Amount = 1 }, 1)["Photo"]);
        Assert.Equal(191417, ClientSession.ItemProperties(new ItemStack { Name = "IDName_CJ002161", Photo = 191445, Amount = 1 }, 1)["Photo"]);
        Assert.Equal(110317, ClientSession.ItemProperties(new ItemStack { Name = "IDName_CJ002166", Photo = 191454, Amount = 1 }, 1)["Photo"]);
        Assert.Equal(191445, ClientSession.ItemProperties(new ItemStack { Name = "CJ001173", Photo = 191445, Amount = 1 }, 1)["Photo"]); // the crystals are its own
    }

    [ClientInstallFact]
    public void Logs_and_timber_look_different()
    {
        int[] Numbered(string name) => [.. Enumerable.Range(1, 10).Select(n => Data.PhotoOf(Data.Items.Goods.Keys.Single(k => Data.NameOf(k) == string.Format(name, n))))];
        Assert.Equal(Enumerable.Range(190183, 9).Prepend(190192), Numbered("Level {0} Timber")); // the BBO server sends 190192 for level 1
        Assert.Equal([110309, 110310, 110311, 110312, 110313, 110314, 110315, 110316, 110319, 110320], Numbered("Level {0} log")); // 1 to 4: BBO server
    }

    [ClientInstallFact]
    public void The_kinds_of_drawings_look_different()
    {
        RecipeBook book = RecipeBook.For(_fixture.Server!.Settings);
        var kinds = new Dictionary<string, int> { ["Axe"] = 190134, ["Cannon"] = 190120, ["Clothes"] = 190131, ["Falchion"] = 190133, ["Gun"] = 190121, ["Hat"] = 190123, ["Ram"] = 190122, ["Sword"] = 190119 };
        var wrong = new List<string>();
        foreach (var drawing in book.All.Where(r => r.Drawing.Length > 0).GroupBy(r => r.Drawing))
        {
            List<string> teaches = [.. drawing.Select(r => ItemCatalog.Text(r.Name, "GoodsType")).Distinct()];
            if (!teaches.Any(kinds.ContainsKey)) continue;
            int fits = teaches.Count > 1 ? 190123 : kinds[teaches[0]]; // a book of several kinds: lines of writing
            if (Data.PhotoOf(drawing.Key) != fits) wrong.Add($"{drawing.Key} {Data.PhotoOf(drawing.Key)} teaches {string.Join('+', teaches)}");
        }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
        Assert.DoesNotContain(book.All, r => Data.PhotoOf(r.Drawing) is 140802 or 140817);
    }

    /// <summary>Cod, 2026-12-24: the tooltip of a Greek Fire Thrower said "Hook". It still goes into the hook cell.</summary>
    [ClientInstallFact]
    public void A_thrower_is_called_a_thrower_and_a_hook_a_hook()
    {
        string Type(string item) => (string)ClientSession.ItemProperties(new ItemStack { Name = item, Amount = 1 }, 1)["GoodsType"];
        foreach (string item in SeaWeapons.Throwers.Keys)
            Assert.Equal(Data.NameOf(item).Contains("Thrower") ? "Thrower" : "Hook", Type(item));
        Assert.True(ClientSession.IsShipArm("IDName00003604"));
    }

    /// <summary>The notice box looks the picture of the [article] up in the client's views, so the line comes before the drawing goes.</summary>
    [ClientInstallFact]
    public async Task The_line_of_a_learned_drawing_names_it_in_brackets_while_it_is_still_in_the_bag()
    {
        using GameClient client = await JoinAsync("ramlearner");
        bool? held = null;
        client.SystemMessageReceived += m => { if (m.Text.StartsWith("You have learned the [")) held = client.World.View(ViewId.BagItems)!.Items.Values.Any(i => Equals(i.GetValueOrDefault("Name"), "IDName00004211")); };
        On("ramlearner", s =>
        {
            s.Character.LearnedSkills["SKILL_SHIPBUILDING"] = 5;
            Assert.True(s.GiveItem("IDName00004211", 1));
            (int slot, ItemStack drawing) = s.Items.First(i => i.Value.Name == "IDName00004211");
            return s.TryLearnDrawing(slot, drawing);
        });
        Assert.True(await client.PumpUntilAsync(() => held != null, Wait), "no line");
        Assert.True(held);
    }

    [ClientInstallFact]
    public async Task Fitted_cannons_and_throwers_show_their_picture_in_the_ship_window()
    {
        using GameClient client = await JoinAsync("fittedguns");
        var recast = typeof(ClientSession).GetMethod("RecastCannonCell", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        On("fittedguns", s =>
        {
            s.EnsureShipState();
            s.Character.CannonName = "IDName_XZB003030";
            s.Character.CannonNameRight = "IDName_XZB003016";
            foreach (int side in new[] { 0, 1 }) recast.Invoke(s, [side]);
            s.SetShipCannons(1, 1);
            s.GmFitShipArm("IDName00003614"); // Smoke Thrower
            return 0;
        });
        object? Photo(string item) => client.World.View(SeaPackets.ShipEquipmentView)?.Items.Values.FirstOrDefault(i => Equals(i.GetValueOrDefault("Name"), item))?.GetValueOrDefault("Photo");
        Assert.True(await client.PumpUntilAsync(() => Photo("IDName_XZB003030") != null && Photo("IDName_XZB003016") != null && Photo("IDName00003614") != null, Wait), "the ship window lacks a gun or the thrower: " + string.Join(", ", client.World.View(SeaPackets.ShipEquipmentView)?.Items.Values.Select(i => $"{i.GetValueOrDefault("Name")}={i.GetValueOrDefault("Photo")}") ?? []));
        Assert.Equal((160102, 160103, 190601), (Convert.ToInt32(Photo("IDName_XZB003030")), Convert.ToInt32(Photo("IDName_XZB003016")), Convert.ToInt32(Photo("IDName00003614"))));
    }

    [ClientInstallFact]
    public async Task A_thrower_fitted_before_the_pictures_shows_its_own_in_the_ship_window()
    {
        using GameClient client = await JoinAsync("fittedarms");
        On("fittedarms", s => { s.GmFitShipArm("IDName00003604"); return 0; }); // the ship keeps only the article's name
        object? Photo() => client.World.View(SeaPackets.ShipEquipmentView)?.Items.Values.FirstOrDefault(i => Equals(i.GetValueOrDefault("Name"), "IDName00003604"))?.GetValueOrDefault("Photo");
        Assert.True(await client.PumpUntilAsync(() => Photo() != null, Wait), "no Greek Fire Thrower in the hook cell");
        Assert.Equal(190591, Convert.ToInt32(Photo()));
    }

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        var world = _fixture.Server!.Context.World;
        lock (world.Sync) return action(world.Sessions.First(s => s.Name == name));
    }

    private async Task<GameClient> JoinAsync(string name)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = name, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return client;
    }

    private async Task ShowsInEveryWindow(string player, (string Item, int Saved, int Shown)[] articles)
    {
        using GameClient client = await JoinAsync(player);
        var resend = typeof(ClientSession).GetMethod("SendInventory", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        T On<T>(Func<ClientSession, T> action) => this.On(player, action);
        ItemStack[] Copies() => [.. articles.Select(a => new ItemStack { Name = a.Item, Photo = a.Saved, Amount = 1 })];
        async Task Shows(int view, string window)
        {
            int? Photo(string item) => client.World.View(view)?.Items.Values.Where(i => Equals(i.GetValueOrDefault("Name"), item)).Select(i => (int?)Convert.ToInt32(i["Photo"])).FirstOrDefault();
            Assert.True(await client.PumpUntilAsync(() => articles.All(a => Photo(a.Item) != null), Wait), window + ": articles missing");
            Assert.All(articles, a => Assert.True(Photo(a.Item) == a.Shown, $"{window}: {Data.NameOf(a.Item)} shows {Photo(a.Item)}"));
        }

        Systems070Directory house = Systems070Directory.Of(_fixture.Server.Context);
        try
        {
            On(s =>
            {
                s.Items.Clear();
                int slot = 0;
                foreach (ItemStack copy in Copies()) s.Items[++slot] = copy;
                resend.Invoke(s, null);
                return 0;
            });
            await Shows(ViewId.BagItems, "bag");

            On(s => { foreach (ItemStack copy in Copies()) Assert.True(s.WarehouseStore(copy)); s.OpenWarehouse(0); return 0; });
            await Shows(ViewId.Warehouse, "warehouse");

            On(s =>
            {
                foreach (ItemStack copy in Copies()) s.Character.Parcels.Add(new ParcelEntry { Sender = "Tester", Date = "2026-12-24", Message = "", Item = copy });
                s.SendParcels();
                return 0;
            });
            await Shows(ClientSession.ParcelView, "letter");

            On(s =>
            {
                foreach (int slot in s.Items.Keys.Order().ToList()) s.StallSell(ViewId.BagItems, slot, 1, 50);
                return 0;
            });
            await Shows(ClientSession.StallView, "stall");

            On(s => { foreach (ItemStack copy in Copies()) house.List(s.Name, copy.Name, copy.Photo, copy.Amount, 500, 24, copy: copy, save: false); return 0; });
            client.Command("AskPostSellOpen");
            client.Command("AskPostSellPageSell");
            await Shows(ClientSession.AuctionOwnView, "auction, own lots");
            client.Command("AskPostSellPageSearch");
            client.Command("AskPostSellSearch 0 ");
            await Shows(ClientSession.AuctionResultsView, "auction, search");

            // only what is sent changes: every stored copy keeps its number
            foreach ((string item, int saved, _) in articles)
                On(s =>
                {
                    Assert.Equal(saved, s.Items.Values.First(i => i.Name == item).Photo);
                    Assert.Equal(saved, s.Character.Warehouse.Values.First(i => i.Name == item).Photo);
                    Assert.Equal(saved, s.Character.Parcels.First(p => p.Item.Name == item).Item.Photo);
                    Assert.Equal(saved, house.Lots.First(l => l.Seller == s.Name && l.Item == item).Photo);
                    return 0;
                });
        }
        finally
        {
            On(s => { foreach (AuctionLot lot in house.Lots.Where(l => l.Seller == s.Name).ToList()) house.Remove(lot); return 0; });
        }
    }
}
