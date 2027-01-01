using System.Text.Json;
using System.Text.Json.Nodes;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The drawings and recipes that teach nothing are bought back once at the price of 0.2.0 (DrawingRefund).</summary>
[Collection("server")]
public sealed class DrawingRefundTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const string Antidote = "IDName00003658", Battle = "IDName00003758", Warrior = "IDName00003761", Cloth = "IDName00003835", Whistle = "IDName00004000";
    private const int Cap = 2_100_000_000;

    /// <summary>A second program that has files open: at first alone, then for reading only, until it is disposed.</summary>
    private sealed class Holder : IDisposable
    {
        private readonly string[] _files;
        private List<FileStream> _open;
        private readonly Task _alone;

        public Holder(string[] files, TimeSpan alone)
        {
            _files = files;
            _open = files.Select(f => new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None)).ToList();
            _alone = Task.Delay(alone).ContinueWith(_ =>
            {
                _open.ForEach(f => f.Dispose());
                _open = _files.Select(f => new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read)).ToList();
            }, TaskScheduler.Default);
        }

        public void Dispose()
        {
            _alone.Wait();
            _open.ForEach(f => f.Dispose());
        }
    }

    private static bool Bot(string account) => account.StartsWith("ovbot", StringComparison.Ordinal);

    /// <summary>A store that can break off while it saves or backs up.</summary>
    private sealed class Store(string json) : IAccountBackend
    {
        public string Json = json;
        public bool SaveFails, BackupFails;
        public Dictionary<string, AccountRecord> Load() => JsonSerializer.Deserialize<Dictionary<string, AccountRecord>>(Json, EmulatorSettings.Json)!;
        public void Save(Dictionary<string, AccountRecord> accounts) { if (SaveFails) throw new IOException("power cut"); Json = JsonSerializer.Serialize(accounts, EmulatorSettings.Json); }
        public void Backup(string tag) { if (BackupFails) throw new IOException("disk full"); }
    }

    /// <summary>As a server from before wrote it: without the fields of the refund.</summary>
    private static string Old(object store)
    {
        JsonNode root = JsonSerializer.SerializeToNode(store, EmulatorSettings.Json)!;
        Strip(root);
        return root.ToJsonString();

        static void Strip(JsonNode? node)
        {
            if (node is JsonObject fields)
            {
                foreach (string field in new[] { "DrawingRefundVersion", "RefundedPieces", "RefundedSilver", "RefundedLots" }) fields.Remove(field);
                foreach (var field in fields) Strip(field.Value);
            }
            else if (node is JsonArray list) foreach (JsonNode? entry in list) Strip(entry);
        }
    }

    private static ItemStack Of(string name, int amount = 1) => new() { Name = name, Amount = amount };

    private static AccountRepository Start(Store store)
    {
        var accounts = new AccountRepository(store);
        accounts.SettleDrawings(Bot, Cap);
        return accounts;
    }

    [Client070InstallFact]
    public void Nothing_is_left_wherever_a_player_keeps_things()
    {
        var account = new AccountRecord();
        OwnedFullPriceTests.Fill(account, 1, Battle);
        CharacterRecord filled = Assert.Single(account.Characters);
        filled.ShipNet = filled.ShipFigurehead = filled.ShipArmour = filled.ShipMine = filled.ShipMermaid = null; // a ship's fittings, no place for paper
        // a pet's own bag, with the pet at home, in the warehouse and in a parcel
        ItemStack Holder() => new() { Name = Whistle, Pet = new PetRecord { Bag = new() { [1] = Of(Battle, 2) } } };
        filled.PetRoster = [Holder()]; // the roster holds whistles only
        filled.Warehouse[2] = Holder();
        filled.Parcels.Add(new ParcelEntry { Sender = "Berta", Item = Holder() });
        filled.Money = 1000;
        var store = new Store(Old(new Dictionary<string, AccountRecord> { ["anna"] = account }));
        Assert.True(store.Json.Split(Battle).Length > 20);

        CharacterRecord anna = Start(store).Characters("anna")[0];
        Assert.DoesNotContain(Battle, store.Json);
        output.WriteLine($"{anna.RefundedPieces} pieces, {anna.RefundedSilver} silver");
        Assert.True(anna.RefundedPieces > 10);
        Assert.Equal(975L * anna.RefundedPieces, anna.RefundedSilver);
        Assert.Equal(1000 + anna.RefundedSilver, anna.Money);
        Assert.Contains(anna.PetRoster, w => w.Name == Whistle);
        Assert.Equal(Whistle, anna.Warehouse[2].Name);
        Assert.Equal(Whistle, Assert.Single(anna.Parcels).Item.Name); // the parcel with a drawing is gone, the other stays
    }

    [Client070InstallFact]
    public void It_is_paid_once_and_not_to_bots()
    {
        CharacterRecord With(string name, int money = 500) => new() { Name = name, Money = money, Items = new() { [1] = Of(Cloth, 5), [2] = Of(Antidote, 2) }, Bags = new() { [ViewId.BagArticle] = new() { [4] = Of(Warrior) } } };
        var store = new Store(Old(new Dictionary<string, AccountRecord>
        {
            ["anna"] = new() { Characters = [With("Anna"), With("Rich", Cap - 100), With("Fresh", -1)], SharedStorage = new() { [1] = Of(Battle, 3), [2] = Of(Cloth) } },
            ["empty"] = new() { SharedStorage = new() { [1] = Of(Battle) } },
            ["ovbotpop01"] = new() { Characters = [With("Marco")] },
        }));

        // a start that breaks off leaves the old store, and the next one does it
        string before = store.Json;
        store.BackupFails = true;
        Assert.Equal(500, Start(store).FindCharacter("Anna")!.Money);
        (store.BackupFails, store.SaveFails) = (false, true);
        Start(store);
        Assert.Equal(before, store.Json);
        store.SaveFails = false;

        const int each = 2 * 37500 + 8287;
        for (int start = 1; start <= 3; start++)
        {
            AccountRepository accounts = Start(store);
            CharacterRecord anna = accounts.FindCharacter("Anna")!, rich = accounts.FindCharacter("Rich")!, fresh = accounts.FindCharacter("Fresh")!, marco = accounts.FindCharacter("Marco")!;
            Assert.Equal((500 + each + 2925, 6, each + 2925L), (anna.Money, anna.RefundedPieces, anna.RefundedSilver));
            Assert.Equal((Cap, each - 100), (rich.Money, rich.Bank)); // the purse is full: the rest goes to the bank
            Assert.Equal((-1, each), (fresh.Money, fresh.Bank)); // never entered the world: still gets his starting silver
            Assert.Equal((500, 2, 0), (marco.Money, marco.Items![2].Amount, marco.RefundedPieces));
            Assert.Equal(5, anna.Items![1].Amount);
            Assert.Equal(Cloth, Assert.Single(accounts.SharedStorage("anna")).Value.Name);
            Assert.Single(accounts.SharedStorage("empty")); // nobody there to be paid
            if (start == 2) anna.Warehouse[1] = Of(Battle); // whatever turns up later stays
            if (start == 3) Assert.Equal(Battle, anna.Warehouse[1].Name);
            accounts.Save();
        }
    }

    [Client070InstallFact]
    public void Auction_lots_are_paid_once_even_when_a_start_breaks_off_between_the_files()
    {
        var store = new Store(Old(new Dictionary<string, AccountRecord>
        {
            ["anna"] = new() { Characters = [new() { Name = "Anna", Money = 0 }] },
            ["ovbotpop01"] = new() { Characters = [new() { Name = "Marco", Money = 0 }] },
        }));
        string lots = Old(new Systems070Store
        {
            NextLot = 9,
            Lots = [new() { Id = 5, Seller = "Anna", Item = Warrior, Amount = 2, Price = 1 }, new() { Id = 6, Seller = "Anna", Item = Cloth, Amount = 2, Price = 1 },
                new() { Id = 7, Seller = "Marco", Item = Warrior, Amount = 1, Price = 1 }, new() { Id = 8, Seller = "Gone", Item = Warrior, Amount = 1, Price = 1 }],
        });
        Systems070Store House() => JsonSerializer.Deserialize<Systems070Store>(lots, EmulatorSettings.Json)!;

        AccountRepository accounts = Start(store);
        store.SaveFails = true;
        Assert.False(DrawingRefund.Apply(House(), accounts, Bot, Cap)); // the silver is not on the disk: the lots must stay there
        store.SaveFails = false;
        // the silver is written, the lots are not (the old file is read again), twice
        for (int start = 1; start <= 3; start++)
        {
            accounts = Start(store);
            Systems070Store house = House();
            Assert.True(DrawingRefund.Apply(house, accounts, Bot, Cap));
            Assert.Equal(6, Assert.Single(house.Lots).Id);
            Assert.Equal((2 * 8287, 2), (accounts.FindCharacter("Anna")!.Money, accounts.FindCharacter("Anna")!.RefundedPieces));
            Assert.Equal(0, accounts.FindCharacter("Marco")!.Money);
            Assert.False(DrawingRefund.Apply(house, accounts, Bot, Cap));
        }
        Assert.False(DrawingRefund.Apply(new Systems070Store(), accounts, Bot, Cap));
    }

    [Client070InstallFact]
    public void What_is_bought_back_is_on_no_shelf_and_no_quest_gives_or_wants_it()
    {
        lock (fixture.Server!.Context.World.Sync)
        {
            GameData data = fixture.Server.Context.Data;
            Assert.DoesNotContain(data.Npcs.Values.Where(n => n.Shop != null), n => n.Shop!.Values.Any(page => page.Any(DrawingRefund.Prices.ContainsKey)));
        }
        foreach (string file in Directory.GetFiles(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"), "quest*.json", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain(DrawingRefund.Prices.Keys, text.Contains);
        }
    }

    [Client070InstallFact]
    public async Task The_player_is_told_once()
    {
        const string account = "drawrefund";
        (await JoinAsync(account)).Client.Dispose();
        await LeftAsync(account);
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync)
        {
            CharacterRecord record = context.Accounts.FindCharacter(account)!;
            (record.RefundedPieces, record.RefundedSilver, record.KeptDrawings) = (3, 83287, 7);
        }
        var (client, said) = await JoinAsync(account);
        using (client)
            Assert.True(await client.PumpUntilAsync(() => { lock (said) return said.Any(n => n.Contains("(3)", StringComparison.Ordinal) && n.Contains("83,287", StringComparison.Ordinal)) && said.Any(n => n.Contains("(7 drawings)", StringComparison.Ordinal)); }, TimeSpan.FromSeconds(10)));
        await LeftAsync(account);
        lock (context.World.Sync) Assert.Equal((0, 0), (context.Accounts.FindCharacter(account)!.RefundedPieces, context.Accounts.FindCharacter(account)!.KeptDrawings));
    }

    [Client070InstallFact]
    public void Whoever_could_make_the_articles_keeps_them_and_bots_too()
    {
        RecipeBook book = RecipeBook.For(fixture.Server!.Context.Settings);
        const string merchantSuit = "IDName00000679", merchant = "IDName00003765", hat51 = "IDName00003806", hat11 = "IDName00003794";
        CharacterRecord With(string name, params string[] drawings) => new() { Name = name, Drawings = [.. drawings] };
        CharacterRecord forgot = With("Forgot"), bought = With("Bought");
        forgot.Warehouse[1] = Of(merchantSuit);
        bought.Warehouse[1] = new ItemStack { Name = merchantSuit, FullPrice = true };
        var sewing = new Dictionary<string, int> { ["Beginner"] = 20, ["Tailor"] = 31, ["Master"] = 100, ["Marco"] = 41, ["Hat"] = 11, ["Smith"] = 24 };
        var store = new Store(Old(new Dictionary<string, AccountRecord>
        {
            ["anna"] = new() { Characters = [With("Beginner"), With("Tailor", merchant), With("Master"), forgot, bought, With("Hat", hat11), With("Smith")] },
            ["ovbotpop01"] = new() { Characters = [With("Marco")] },
        }));
        for (int start = 1; start <= 2; start++)
        {
            var accounts = new AccountRepository(store);
            accounts.SettleDrawings(Bot, Cap, (c, craft) => craft == (c.Name == "Smith" ? "SKILL_FOUNDRY" : "SKILL_SEWING") ? sewing.GetValueOrDefault(c.Name) : 0, book);
            int Kept(string name) => accounts.FindCharacter(name)!.KeptDrawings;
            Assert.Equal(1, Kept("Smith"));
            Assert.Equal((0, 3, 13, 1, 0, 1), (Kept("Beginner"), Kept("Tailor"), Kept("Master"), Kept("Forgot"), Kept("Bought"), Kept("Hat")));
            Assert.Equal(6, Kept("Marco"));
            Assert.Contains(hat51, accounts.FindCharacter("Hat")!.Drawings);
            Assert.All(ConnectedDrawings.All.SelectMany(book.TaughtBy).Where(r => r.Category == "SKILL_SEWING"), r => Assert.True(r.KnownWith(accounts.FindCharacter("Master")!.Drawings)));
            if (start == 1) { sewing["Beginner"] = 100; accounts.Save(); } // whoever learns it later needs the drawing
        }
    }

    /// <summary>The Chinese 0.70 names join them; a drawing from a shop, a quest or an old bag teaches its clothes.</summary>
    [Client070InstallFact]
    public async Task The_drawings_teach_what_their_Chinese_names_say()
    {
        const string account = "drawteach";
        var (client, _) = await JoinAsync(account);
        using (client)
        {
            ServerContext context = fixture.Server!.Context;
            RecipeBook book = RecipeBook.For(context.Settings);
            lock (context.World.Sync)
            {
                ClientSession player = context.World.Sessions.First(s => s.Name == account);
                player.GrantSkill("SKILL_SEWING", 1);
                player.GrantSkill("SKILL_FOUNDRY", 1);
                foreach (string drawing in ConnectedDrawings.All)
                {
                    List<RecipeDefinition> taught = book.TaughtBy(drawing).ToList();
                    Assert.True(taught.Count >= 2 && taught.All(r => r.Drawing == drawing), drawing);
                    Assert.All(taught, r => Assert.False(player.KnowsRecipe(r), r.Name));
                    Assert.Equal(10, context.Data.ShopPriceOf(drawing));
                    Assert.Contains(context.Data.Npcs.Values, n => n.Shop?.Values.Any(page => page.Contains(drawing)) == true);
                    Assert.True(player.GiveItem(drawing, 1));
                    (int slot, ItemStack paper) = player.Bags.Values.Append(player.Items).SelectMany(bag => bag).First(cell => cell.Value.Name == drawing);
                    Assert.True(player.TryLearnDrawing(slot, paper));
                    Assert.All(taught, r => Assert.True(player.KnowsRecipe(r), r.Name));
                }
                Assert.Equal(["IDName00000446", "IDName00000447", "IDName00000448"], book.TaughtBy("IDName00003733").Select(r => r.Name).Order());
                // the quests that give one of them, and the one that wants one
                int[] quests = [81203, 81204, 83403, 83702, 84201, 84304, 90305, 93805, 94203, 95601, 950201, 85303, 95303];
                Assert.Contains(QuestBook.For(context.Settings).Quests.First(q => q.Id == 85802).Requires, item => item.Name == "IDName00003816");
                foreach (int id in quests)
                    Assert.Contains(QuestBook.For(context.Settings).Quests.First(q => q.Id == id).RewardItems, item => ConnectedDrawings.All.Contains(item.Name));
                // enough to sew without any drawing, at every step a tailor grows through
                for (int level = 1; level <= 91; level += 10)
                {
                    int free = book.All.Count(r => r.Category == "SKILL_SEWING" && r.Drawing.Length == 0 && r.SkillLevel == level);
                    output.WriteLine($"Sewing {level}: {free} recipes without a drawing");
                    Assert.True(free >= 5, $"Sewing {level}: only {free}");
                }
            }
        }
    }

    private async Task<(GameClient Client, List<string> Said)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var said = new List<string>();
        client.SystemMessageReceived += m => { lock (said) said.Add(m.Text); };
        await client.ConnectAsync();
        if ((await client.LoginAsync()).Count == 0)
        {
            await client.RequestCreateInfoAsync();
            await client.CreateCharacterAsync(new CharacterCreation { Name = account, RoleIndex = 0 });
        }
        await client.EnterWorldAsync(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, TimeSpan.FromSeconds(10)), "not in the world");
        return (client, said);
    }

    private async Task LeftAsync(string account)
    {
        ServerContext context = fixture.Server!.Context;
        for (int i = 0; i < 200; i++)
        {
            lock (context.World.Sync) if (context.World.Sessions.All(s => s.Name != account)) return;
            await Task.Delay(50);
        }
        Assert.Fail("still online");
    }

    /// <summary>Copies of real saves of rc12 and 0.2.0 (VCO_RC_SAVES) with the articles put in, under a real server, started twice.</summary>
    [RcSavesTheory]
    [InlineData("rc12", false)]
    [InlineData("v020", false)]
    [InlineData("v020", true)]
    public async Task A_real_save_is_paid_by_the_first_start_only(string version, bool held)
    {
        string saves = Environment.GetEnvironmentVariable("VCO_RC_SAVES")!, work = TestFolders.New("refund-" + version + (held ? "-held" : ""));
        if (!File.Exists(Path.Combine(saves, $"accounts-{version}.json"))) { output.WriteLine($"no save of {version}"); return; }
        Directory.CreateDirectory(work);
        string path = Path.Combine(work, "accounts.json"), house = Path.Combine(work, "systems070.json");
        JsonObject root = JsonNode.Parse(File.ReadAllText(Path.Combine(saves, $"accounts-{version}.json")))!.AsObject();
        static JsonObject Paper(string name, int amount) => new() { ["Name"] = name, ["Amount"] = amount };
        JsonObject account = root["livecap"]!.AsObject(), character = account["Characters"]![0]!.AsObject();
        string player = character["Name"]!.GetValue<string>();
        int money = character["Money"]!.GetValue<int>(), items = character["Items"]!.AsObject().Count;
        character["Items"]!.AsObject()["90"] = Paper(Antidote, 1);
        character["Warehouse"]!.AsObject()["90"] = Paper(Warrior, 2);
        character["Parcels"]!.AsArray().Add(new JsonObject { ["Sender"] = "Berta", ["Item"] = Paper(Battle, 1) });
        account["SharedStorage"]!.AsObject()["90"] = Paper(Battle, 1);
        string bot = root.First(a => a.Key.StartsWith("ovbot", StringComparison.Ordinal) && a.Value!["Characters"]!.AsArray().Count > 0).Key;
        root[bot]!["Characters"]![0]!["Warehouse"]!.AsObject()["90"] = Paper(Battle, 1);
        File.WriteAllText(path, root.ToJsonString());
        string lots = Path.Combine(saves, $"systems070-{version}.json");
        JsonObject systems = File.Exists(lots) ? JsonNode.Parse(File.ReadAllText(lots))!.AsObject() : new JsonObject { ["Lots"] = new JsonArray(), ["NextLot"] = 1 };
        int others = systems["Lots"]!.AsArray().Count;
        systems["Lots"]!.AsArray().Add(new JsonObject { ["Id"] = 999999, ["Seller"] = player, ["Item"] = Battle, ["Amount"] = 1, ["Price"] = 5, ["ExpiresAt"] = 4_000_000_000 });
        File.WriteAllText(house, systems.ToJsonString());

        const int silver = 37500 + 2 * 8287 + 3 * 975;
        for (int start = 1; start <= 2; start++)
        {
            EmulatorSettings settings = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
            settings.ClientPath = TestEnvironment.ClientPath!;
            (settings.BindAddress, settings.PublicAddress, settings.ListPort, settings.GamePort) = ("127.0.0.1", "127.0.0.1", 0, 0);
            (settings.Bots.Enabled, settings.Population.Enabled) = (false, false);
            settings.AccountsFile = path;
            settings.GuildsFile = Path.Combine(work, "guilds.json");
            settings.LegacyCharactersFile = Path.Combine(work, "none.json");
            settings.Logging.File = Path.Combine(work, "emulator.log");
            // a virus scanner or a backup has both files at the first start: nobody else may even read them for two seconds,
            // and they cannot be replaced until the server has stopped again
            using var scanner = new Holder(held && start == 1 ? [path, house] : [], TimeSpan.FromSeconds(2));
            await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings);
            Dictionary<string, AccountRecord> saved = new JsonAccountBackend(path).Load();
            CharacterRecord paid = saved["livecap"].Characters[0];
            output.WriteLine($"{version}, start {start}: {player} {money} -> {paid.Money}, {paid.RefundedPieces} pieces");
            Assert.Equal((money + silver, 6), (paid.Money, paid.RefundedPieces));
            Assert.Equal((items, 0, 0), (paid.Items!.Count, paid.Warehouse.Count(w => w.Key == 90), paid.Parcels.Count(p => p.Item.Name == Battle)));
            Assert.DoesNotContain(saved["livecap"].SharedStorage.Values, i => i.Name == Battle);
            Assert.Equal(Battle, saved[bot].Characters[0].Warehouse[90].Name);
            Systems070Store left = JsonSerializer.Deserialize<Systems070Store>(AtomicFile.Read(house)!, EmulatorSettings.Json)!;
            Assert.DoesNotContain(left.Lots, l => l.Id == 999999);
            if (start == 1) output.WriteLine($"{others} other lots before, {left.Lots.Count} after");
        }
        Assert.Single(Directory.GetFiles(work, "accounts.json.pre-drawingrefund-*"));
    }
}

/// <summary>RcSavesFact for a test with data.</summary>
public sealed class RcSavesTheoryAttribute : TheoryAttribute
{
    public RcSavesTheoryAttribute() => Skip = new RcSavesFactAttribute().Skip;
}
