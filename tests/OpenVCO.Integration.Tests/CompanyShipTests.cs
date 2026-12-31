using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The companies' own ships (docs/design/organisations.md section 8, docs/design/company-ships-protocol.md).</summary>
[Collection("server")]
public sealed class CompanyShipTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);
    private EmbeddedServer? _own; // a test with a save of its own starts one
    private EmbeddedServer Server => _own ?? fixture.Server!;
    private World World => Server.Context.World;
    private ServerContext Context => Server.Context;
    private CompanyShipBook Book => CompanyShipBook.For(Server.Settings);
    private ShipCatalogData Yard => ShipCatalog.Load(Server.Settings);

    // ---- a captain in a hall -------------------------------------------------------------------------------------------------

    private sealed class Player : IDisposable
    {
        public required GameClient Client { get; init; }
        public required string Account { get; init; }
        public ClientSession Session { get; set; } = null!;
        public List<(string Kind, JsonElement Body)> Seen { get; } = [];
        public List<string> Heard { get; } = [];
        public List<string> Scripts { get; } = [];
        private readonly StringBuilder _piece = new();

        public void OnScript(string text)
        {
            Scripts.Add(text);
            ScriptCommand command = ScriptCommand.Parse(text);
            if (command.Verb != ClientSession.CompanyShipCommand) return;
            if (command.Words[1] == "0") _piece.Clear();
            _piece.Append(command.Words[3]);
            if (_piece.Length == int.Parse(command.Words[2]))
                Seen.Add((command.Words[0], JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(_piece.ToString()))));
        }

        public JsonElement Window => Seen.Last(s => s.Kind == "Window").Body;
        public JsonElement Offer(int grade) => Window.GetProperty("Grades")[grade - 1];
        public string State(int grade) => Offer(grade).GetProperty("State").GetString()!;
        public int Serial => Window.GetProperty("Serial").GetInt32();
        public void Dispose() => Client.Dispose();
    }

    private async Task<Player> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = Server.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070, OpensRooms = true });
        var player = new Player { Client = client, Account = account };
        client.ScriptReceived += m => player.OnScript(m.Text);
        client.SystemMessageReceived += m => player.Heard.Add(m.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        lock (World.Sync) player.Session = World.Sessions.Last(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
        Do(() => player.Session.Character.HasEveryAchievement(Context));
        return player;
    }

    private T On<T>(Func<T> action) { lock (World.Sync) return action(); }

    private void Do(Action action) { lock (World.Sync) action(); }

    private static Task Quiet(Player p, int milliseconds = 400) => p.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(milliseconds));

    private async Task GoAsync(Player p, int scene)
    {
        p.Client.Say("/go " + scene);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == scene && p.Client.World.Self.MoveCount > 0 && On(() => p.Session.InWorld && p.Session.Scene == scene), Wait), "scene " + scene);
        await Quiet(p);
    }

    private NpcDefinition Shipwright(CompanyShipLine line) => Context.Data.Npcs[line.Shipwright!.Id];

    private async Task Beside(Player p, CompanyShipLine line)
    {
        NpcDefinition npc = Shipwright(line);
        if (On(() => p.Session.Scene != npc.Scene)) await GoAsync(p, npc.Scene);
        double way = npc.Facing / 10.0 * Math.PI / 180;
        p.Client.Say(FormattableString.Invariant($"/tp {npc.X + 1.2 * Math.Sin(way)} {npc.Z + 1.2 * Math.Cos(way)}"));
        Assert.True(await p.Client.PumpUntilAsync(() => On(() => p.Session.InWorld && p.Session.InTalkReach(npc.X, npc.Z)), Wait), "not beside " + npc.Name);
    }

    /// <summary>By the shipwright's own answer, as a player opens it.</summary>
    private async Task OpenAsync(Player p, CompanyShipLine line)
    {
        await Beside(p, line);
        p.Seen.Clear();
        NpcDialogueMessage? page = null;
        void Shown(NpcDialogueMessage message) => page = message;
        p.Client.DialogueOpened += Shown;
        Do(() => p.Session.Talk(Shipwright(line)));
        Assert.True(await p.Client.PumpUntilAsync(() => page != null, Wait), "the shipwright says nothing");
        p.Client.DialogueOpened -= Shown;
        Assert.Contains(page!.Entries, e => e.Number == ClientSession.CompanyShipsOption && e.Text == "Show me the company ships");
        p.Client.ChooseOption(line.Shipwright!.Id, (DialogueAction)ClientSession.CompanyShipsOption);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Seen.Any(s => s.Kind == "Window"), Wait), "no window");
    }

    /// <summary>Sends a purchase and waits for the window that follows the answer.</summary>
    private static async Task<(string Kind, JsonElement Body)> TakeAsync(Player p, int grade, int times = 1)
    {
        int serial = p.Serial;
        p.Seen.Clear();
        for (int i = 0; i < times; i++) p.Client.Command($"CompanyShip take {serial} {grade}");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Seen.Count(s => s.Kind == "Window") >= times, Wait), "no answer; heard: " + string.Join(" | ", p.Heard.TakeLast(4)));
        return p.Seen.First(s => s.Kind != "Window");
    }

    private async Task LookAsync(Player p)
    {
        p.Seen.Clear();
        p.Client.Command("CompanyShip look");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Seen.Any(s => s.Kind == "Window"), Wait), "no window");
    }

    private void SetRank(Player p, string company, int rank)
    {
        if (rank == 0) p.Session.Character.Companies.Remove(company);
        else p.Session.Character.Companies[company] = new CompanyStanding { Rank = rank, Standing = 5000 };
    }

    /// <summary>All a grade asks for, and nothing more: the materials lie in the account's storage.</summary>
    private void Provide(Player p, CompanyShipLine line, int number)
    {
        CompanyShipGrade grade = Book.Grade(number)!;
        SetRank(p, line.Company, grade.Rank);
        string main = CompanyBook.For(Context.Settings).Find(line.Company)!.MainSkill;
        Research070Helpers.SetSkill(Context, p.Session, "SKILL_NAVIGATE", grade.Voyage);
        Research070Helpers.SetSkill(Context, p.Session, main, Math.Max(grade.MainSkill, main == "SKILL_NAVIGATE" ? grade.Voyage : 0));
        ShipDefinition type = Book.TypeOf(Yard, line, number);
        if (type.SecondSkillKey != main) Research070Helpers.SetSkill(Context, p.Session, type.SecondSkillKey, type.SecondSkill);
        p.Session.SetMoney(grade.Silver);
        Store(p, Context.Accounts.SharedStorage(p.Session.Account), number);
    }

    private void Store(Player p, Dictionary<int, ItemStack> place, int number)
    {
        foreach (var (_, item, _, count) in CompanyShipBook.Materials(Yard.Rules, Book.Grade(number)!)) Put(place, item, count);
    }

    private void Put(Dictionary<int, ItemStack> place, string item, int count)
        => place[Enumerable.Range(1, 500).First(slot => !place.ContainsKey(slot))] = new ItemStack { Name = item, Photo = Context.Data.PhotoOf(item), Amount = count };

    private static void Hold(Player p, ItemStack? item) => typeof(ClientSession).GetProperty(nameof(ClientSession.Hand))!.SetValue(p.Session, item);

    private int Pieces(Player p) => new[] { p.Session.Character.Warehouse, Context.Accounts.SharedStorage(p.Session.Account), p.Session.Bags[ViewId.BagArticle], p.Session.Bags[ViewId.ShipArticle] }
        .Sum(place => place.Values.Where(stack => Yard.Rules.Timber.Concat(Yard.Rules.Metal).Contains(stack.Name)).Sum(stack => stack.Amount));

    private OwnedShip? Ship(Player p, string company) => p.Session.Character.Fleet!.SingleOrDefault(ship => ship.Company == company);

    // ---- the table -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void Fifteen_ships_stand_on_the_hulls_of_their_class_and_size()
    {
        Assert.Equal([1, 2, 3, 4, 5], Book.Grades.Select(grade => grade.Grade));
        Assert.Equal([2, 4, 6, 8, 10], Book.Grades.Select(grade => grade.Rank));
        Assert.Equal([1, 2, 3], Book.Lines.Select(line => line.Number));
        Assert.Equal(15, Book.Lines.SelectMany(line => line.Hulls).Distinct().Count());
        CompanyBook companies = CompanyBook.For(Server.Settings);
        foreach (CompanyShipLine line in Book.Lines)
        {
            Assert.NotNull(companies.Find(line.Company));
            Assert.InRange(line.Sail, 2990001, 2990999);
            Assert.InRange(line.ShipName.Length, 1, 16);
            ItemModelFallbacks fallbacks = ItemModelFallbacks.Load(Server.Settings.Resolve(Path.Combine("data", "game", ItemModelFallbacks.File)));
            ShipHulls sizes = ShipHulls.Load(Server.Settings);
            string measured = File.ReadAllText(Server.Settings.Resolve(Path.Combine("data", "game", ShipHulls.File)));
            foreach (CompanyShipGrade grade in Book.Grades)
            {
                int hull = line.Hulls[grade.Grade - 1], stock = line.Stock[grade.Grade - 1];
                Assert.Equal(2019010 + 10 * line.Number + grade.Grade, hull);
                // the 0.70 hull that stands in for her is a ship of the same class and size
                ShipDefinition type = Yard.Ships.Single(ship => ship.Model == stock);
                Assert.Equal((grade.Tier, line.Kind), (type.Tier, type.Kind));
                Assert.Equal(stock, fallbacks.For(hull));
                Assert.Contains($"\"{hull}\"", measured); // her own size, not the stand-in's
                Assert.NotNull(sizes.Of(hull));
            }
        }
    }

    /// <summary>The owner's rule of 2026-12-26: no company ship is worse than the normal ship of her class and size.</summary>
    [Fact]
    public void No_value_is_below_the_normal_ship_of_the_same_size()
    {
        foreach (CompanyShipLine line in Book.Lines)
            foreach (CompanyShipGrade grade in Book.Grades)
            {
                ShipDefinition ours = Book.TypeOf(Yard, line, grade.Grade);
                Assert.Equal((line.Hulls[grade.Grade - 1], grade.Tier, line.Kind), (ours.Model, ours.Tier, ours.Kind));
                foreach (ShipDefinition normal in Yard.FindAll(line.Kind, grade.Tier))
                    foreach (Func<ShipDefinition, int> value in new Func<ShipDefinition, int>[] { s => s.Hull, s => s.Sail, s => s.Load, s => s.Cannons, s => s.Sailors, s => s.Triangular + s.Square + s.Oar, s => s.Turning })
                        Assert.True(value(ours) >= value(normal), $"{line.Company} {grade.Grade} is below {normal.Label}");
            }
    }

    /// <summary>The hull is only her look: another one in the table changes no value.</summary>
    [Fact]
    public void Another_hull_changes_the_look_and_no_value()
    {
        CompanyShipLine line = Book.Line("astrolabe")!, other = new() { Company = line.Company, Number = line.Number, Kind = line.Kind, Hulls = [.. line.Hulls], Stock = [.. line.Stock] };
        other.Hulls[4] = Book.Line("eic")!.Stock[1];
        ShipDefinition now = Book.TypeOf(Yard, line, 5), then = Book.TypeOf(Yard, other, 5);
        Assert.Equal((other.Hulls[4], Yard.Find(other.Hulls[4])!.MastMiddle), (then.Model, then.MastMiddle));
        Assert.Equal((now.Tier, now.Kind, now.Hull, now.Sail, now.Load, now.Cannons, now.Sailors, now.Oar, now.Turning, now.Voyage, now.SecondSkill),
            (then.Tier, then.Kind, then.Hull, then.Sail, then.Load, then.Cannons, then.Sailors, then.Oar, then.Turning, then.Voyage, then.SecondSkill));
    }

    /// <summary>Twice the timber and metal of the normal rebuilds to the same size; no attribute above the cap of that size.</summary>
    [Fact]
    public void Materials_and_attributes_follow_the_normal_yard()
    {
        int from = 0;
        foreach (CompanyShipGrade grade in Book.Grades)
        {
            var need = CompanyShipBook.Materials(Yard.Rules, grade).ToList();
            Assert.Equal(2 * grade.Materials.Count, need.Count);
            Assert.All(need, row => Assert.True(row.Item.Length > 0));
            foreach (string kind in new[] { "timber", "metal" })
                Assert.Equal(new[] { 44, 390, 840, 1560, 1020 }[grade.Grade - 1], need.Where(row => row.Kind == kind).Sum(row => row.Count));
            Assert.True(grade.Tier > from);
            Assert.True(grade.Attribute <= ShipRebuildRules.AttributeCap(Yard.Rules, grade.Tier));
            from = grade.Tier;
        }
    }

    [Fact]
    public void A_company_ship_brings_a_fifth_of_the_silver_paid_for_her()
    {
        long paid = 0;
        foreach (CompanyShipGrade grade in Book.Grades)
        {
            paid += grade.Silver;
            Assert.Equal(paid / 5, ShipSale.Price(Yard, new OwnedShip { Company = "eic", Grade = grade.Grade, SilverPaid = paid }, grade.Tier));
        }
        Assert.Equal(9_028_000, paid / 5);
    }

    [Fact]
    public void An_old_save_has_only_normal_ships_and_a_new_one_keeps_the_company()
    {
        const string old = """{"Name":"Old","Fleet":[{"Model":2011005,"Name":"Red Widow","Port":"Genoa","LevelFight":34}],"ActiveShip":0}""";
        OwnedShip ship = JsonSerializer.Deserialize<CharacterRecord>(old, SavedText.Json)!.Fleet!.Single();
        Assert.Equal(("", 0, 0L, 2900000), (ship.Company, ship.Grade, ship.SilverPaid, ship.SailCloth));
        (ship.Company, ship.Grade, ship.SilverPaid) = ("blackpennant", 3, 10_140_000);
        ship = JsonSerializer.Deserialize<OwnedShip>(JsonSerializer.Serialize(ship, SavedText.Json), SavedText.Json)!;
        Assert.Equal(("blackpennant", 3, 10_140_000L), (ship.Company, ship.Grade, ship.SilverPaid));
    }

    // ---- played --------------------------------------------------------------------------------------------------------------

    [Client070InstallFact]
    public Task The_East_India_Company_builds_all_five() => Walk("eic", "cshipeic");

    [Client070InstallFact]
    public Task The_Astrolabe_Society_builds_all_five() => Walk("astrolabe", "cshipastro");

    [Client070InstallFact]
    public Task The_Black_Pennant_builds_all_five() => Walk("blackpennant", "cshippennant");

    /// <summary>From rank 2 to rank 10, by the answers and commands a client sends.</summary>
    private async Task Walk(string company, string account)
    {
        using Player p = await JoinAsync(account);
        CompanyShipLine line = Book.Line(company)!;
        Do(() => { p.Session.EnsureFleet(); SetRank(p, company, 1); });
        await OpenAsync(p, line);
        Assert.Equal("rank", p.State(1));
        Assert.Equal(("rank", 2), (p.State(2), p.Offer(1).GetProperty("Rank").GetInt32()));
        // every grade tells its skills from the first day on, the ones far off too
        for (int number = 1; number <= 5; number++)
        {
            ShipDefinition type = Book.TypeOf(Yard, line, number);
            Assert.Contains(p.Offer(number).GetProperty("Needs").EnumerateArray(), need => need.GetProperty("Skill").GetString() == type.SecondSkillKey && need.GetProperty("Want").GetInt32() >= type.SecondSkill);
        }
        for (int number = 1; number <= 5; number++)
        {
            CompanyShipGrade grade = Book.Grade(number)!;
            int before = On(() => { int left = Pieces(p); Provide(p, line, number); return left; });
            await LookAsync(p);
            Assert.Equal(number == 1 ? "buy" : "upgrade", p.State(number));
            JsonElement shown = p.Offer(number).GetProperty("Values");
            (string kind, JsonElement body) = await TakeAsync(p, number);
            Assert.Equal(("Done", number, number == 1), (kind, body.GetProperty("Grade").GetInt32(), body.GetProperty("Bought").GetBoolean()));
            Assert.Equal(number == 5 ? "top" : "own", p.State(number));
            // what the window promised is what he has, and nothing beyond the price is gone
            Assert.Equal(shown.GetRawText(), p.Window.GetProperty("Now").GetRawText());
            Do(() =>
            {
                OwnedShip ship = Ship(p, company)!;
                Assert.Equal((line.Hulls[number - 1], number, line.Sail), (ship.Model, ship.Grade, ship.SailCloth));
                Assert.Equal((0, before), (p.Session.Money, Pieces(p)));
                Assert.True(p.Session.MayCommand(Book.TypeOf(Yard, line, number), out string refusal), refusal);
                Assert.Equal(grade.Attribute, line.Kind switch { ShipRebuildRules.Battle => ship.LevelFight, ShipRebuildRules.Merchant => ship.LevelLoad, _ => ship.LevelMove });
                Assert.Equal(2, p.Session.Character.Fleet!.Count);
                Assert.Equal(Book.Grades.Take(number).Sum(g => (long)g.Silver), ship.SilverPaid);
            });
            // she sails on from the second grade on: the first is fetched from the dock
            if (number != 1) continue;
            Do(() => { p.Session.OpenDock(); p.Session.ChangeShip(2); });
            Assert.Equal(line.Sail, On(() => p.Session.Character.SailCloth));
            Assert.Equal(line.Company, On(() => p.Session.ActiveShip.Company));
        }
        // who looks at her sees whose she is: on the ship page and at sea
        int look = 10 * line.Number + 5;
        Assert.Equal(look, On(() => p.Session.FleetShipDetails().Int("S/Company")));
        p.Client.Say("/ship 1024003");
        int Sees(string name) => Convert.ToInt32(p.Client.World.Self.Properties.GetValueOrDefault(name) ?? 0);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == 1024003 && p.Client.World.Self.Properties.ContainsKey("S/SailTex"), Wait), "not at sea");
        Assert.Equal((look, 0), (Sees("S/Company"), Sees("S/Flag")));
        // she is on record as she is
        await OpenAsync(p, line);
        Assert.Equal((5, 0), (p.Window.GetProperty("Owned").GetInt32(), p.Window.GetProperty("Next").GetInt32()));
    }

    [Client070InstallFact]
    public async Task Another_captain_at_sea_sees_whose_ship_she_is()
    {
        using Player p = await JoinAsync("cshipseen"), other = await JoinAsync("cshipsees");
        CompanyShipLine line = Book.Line("eic")!;
        Do(() =>
        {
            p.Session.EnsureFleet();
            OwnedShip ship = p.Session.ActiveShip;
            (ship.Company, ship.Grade, ship.Model, ship.SailCloth, p.Session.Character.SailCloth) = ("eic", 2, line.Hulls[1], line.Sail, line.Sail);
        });
        foreach (Player player in new[] { p, other })
        {
            player.Client.Say("/ship 1024003");
            Assert.True(await player.Client.PumpUntilAsync(() => player.Client.World.SceneId == 1024003 && player.Client.World.Self.MoveCount > 0, Wait), "not at sea");
        }
        bool Seen(int id) => other.Client.World.Find(id) is { } ship && ship.Int("S/Company") == 12;
        Assert.True(await other.Client.PumpUntilAsync(() => Seen(p.Session.ObjectId), Wait), "the other captain does not see it");
    }

    /// <summary>The ship at the city dock and in the ship window is the ship view's entry: it follows an upgrade at once.</summary>
    [Client070InstallFact]
    public async Task The_ship_at_the_city_dock_shows_her_grade()
    {
        using Player p = await JoinAsync("cshipdock");
        CompanyShipLine line = Book.Line("astrolabe")!;
        await GoAsync(p, 1024002);
        Do(() => { p.Session.EnsureFleet(); p.Session.ActiveShip.Company = "astrolabe"; });
        foreach (int grade in new[] { 1, 4 })
        {
            p.Client.Say("/companyship astrolabe " + grade);
            int Shown(string name) => p.Client.World.View(ViewId.Ship)?.Items.GetValueOrDefault(1)?.GetValueOrDefault(name) is { } value ? Convert.ToInt32(value) : 0;
            Assert.True(await p.Client.PumpUntilAsync(() => Shown("S/Company") == 10 * line.Number + grade && Shown("S/SailTex") == line.Sail, Wait),
                $"grade {grade}: {Shown("S/Company")}, cloth {Shown("S/SailTex")}");
            Do(() => Assert.Equal(line.Hulls[grade - 1], p.Session.ActiveShip.Model));
        }
    }

    /// <summary>The testers' words: a rank and a ship for nothing, and nothing to gain from selling her.</summary>
    [Client070InstallFact]
    public async Task Testers_get_a_rank_and_a_ship_by_word()
    {
        using Player p = await JoinAsync("cshipword");
        CompanyShipLine line = Book.Line("blackpennant")!;
        Do(() => { p.Session.EnsureFleet(); p.Session.Character.Companies.Clear(); });
        p.Client.Say("/company astrolabe 8");
        p.Client.Say("/company blackpennant 9");
        p.Client.Say("/company blackpennant 11"); // no such rank
        Assert.True(await p.Client.PumpUntilAsync(() => On(() => p.Session.CompanyRankOf("blackpennant") == 9), Wait), "no rank");
        Do(() => Assert.Equal((6, 8), (p.Session.CompanyRankOf("astrolabe"), p.Session.Character.Companies["astrolabe"].Held))); // one oath
        await GoAsync(p, Shipwright(line).Scene);
        int money = On(() => p.Session.Money);
        foreach (int grade in new[] { 3, 5, 2 })
        {
            p.Client.Say("/companyship blackpennant " + grade);
            Assert.True(await p.Client.PumpUntilAsync(() => On(() => Ship(p, "blackpennant")?.Grade == grade), Wait), "no ship of grade " + grade);
            Do(() => Assert.Equal((line.Hulls[grade - 1], line.Sail, 0L), (Ship(p, "blackpennant")!.Model, Ship(p, "blackpennant")!.SailCloth, (long)Ship(p, "blackpennant")!.SilverPaid)));
        }
        p.Client.Say("/companyship blackpennant 6");
        p.Client.Say("/company blackpennant 0");
        Assert.True(await p.Client.PumpUntilAsync(() => On(() => p.Session.CompanyRankOf("blackpennant") == 0), Wait), "still a member");
        Do(() => Assert.Equal((2, money), (Ship(p, "blackpennant")!.Grade, p.Session.Money)));
    }

    /// <summary>Accounts written by 0.1.0-rc11 load, buy a company ship, and still have her and their old ship after a restart.</summary>
    [Client070InstallFact]
    public async Task An_old_save_loads_and_keeps_the_ship_after_a_restart()
    {
        const string Name = "Rcstuckwool";
        string root = TestEnvironment.RepositoryRoot, folder = TestFolders.New("companyship-save");
        Directory.CreateDirectory(folder);
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.BindAddress = settings.PublicAddress = "127.0.0.1";
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.AccountsFile = Path.Combine(folder, "accounts.json");
        settings.GuildsFile = Path.Combine(folder, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(folder, "none.json");
        settings.Logging.File = Path.Combine(folder, "emulator.log");
        settings.Admin.AllAccountsAreAdmins = true;
        File.Copy(Path.Combine(root, "tests", "OpenVCO.Integration.Tests", "Saves", "rc11-stuck.json"), settings.AccountsFile);
        CompanyShipLine line = CompanyShipBook.For(settings).Line("eic")!;
        (int Model, string Name, int Load) old;

        await using (_own = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false }))
        {
            using Player p = await JoinAsync(Name);
            old = On(() =>
            {
                p.Session.EnsureFleet();
                OwnedShip ship = Assert.Single(p.Session.Character.Fleet!);
                Assert.Equal(("", 0, 0L), (ship.Company ?? "", ship.Grade, (long)ship.SilverPaid));
                Provide(p, line, 1);
                return (ship.Model, ship.Name, ship.LevelLoad);
            });
            await OpenAsync(p, line);
            Assert.Equal("Done", (await TakeAsync(p, 1)).Kind);
            await Quiet(p);
        }

        await using (_own = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false }))
        {
            using Player p = await JoinAsync(Name);
            Do(() =>
            {
                Assert.Equal(2, p.Session.Character.Fleet!.Count);
                OwnedShip first = p.Session.Character.Fleet[0], bought = Ship(p, "eic")!;
                Assert.Equal(old, (first.Model, first.Name, first.LevelLoad));
                Assert.Equal((1, line.Hulls[0], line.Sail), (bought.Grade, bought.Model, bought.SailCloth));
                Assert.Equal(Book.Grade(1)!.Silver, bought.SilverPaid);
            });
        }
        _own = null;
    }

    [Client070InstallFact]
    public async Task What_is_missing_is_named_and_nothing_is_taken()
    {
        using Player p = await JoinAsync("cshipmissing");
        CompanyShipLine line = Book.Line("eic")!;
        Do(() => { p.Session.EnsureFleet(); SetRank(p, "eic", 0); p.Session.SetMoney(40_000); });
        await OpenAsync(p, line);

        async Task Refused(int grade, string state, string missing, int have, int want, string words, Action? undo = null)
        {
            (int, int, int) before = On(() => (p.Session.Money, Pieces(p), p.Session.Character.Fleet!.Count));
            await LookAsync(p);
            Assert.Equal((state, missing), (p.State(grade), p.Offer(grade).GetProperty("Missing").GetString()));
            (string kind, JsonElement body) = await TakeAsync(p, grade);
            Assert.Equal(("Refused", state, missing, have, want), (kind, body.GetProperty("State").GetString(), body.GetProperty("Missing").GetString(), body.GetProperty("Have").GetInt32(), body.GetProperty("Want").GetInt32()));
            Assert.Contains(p.Heard, text => text.Contains(words, StringComparison.Ordinal));
            Assert.Equal(before, On(() => (p.Session.Money, Pieces(p), p.Session.Character.Fleet!.Count)));
            if (undo != null) Do(undo);
        }

        await Refused(1, "member", "", 0, 0, "Only members of the East India Company");
        Do(() => SetRank(p, "eic", 1));
        await Refused(1, "rank", "", 1, 2, "You need rank 2");
        Do(() => { Provide(p, line, 1); Research070Helpers.SetSkill(Context, p.Session, CompanyBook.For(Context.Settings).Find("eic")!.MainSkill, 19); });
        await Refused(1, "missing", "skill", 19, 20, "level 20 for this ship");
        Do(() => { Research070Helpers.SetSkill(Context, p.Session, CompanyBook.For(Context.Settings).Find("eic")!.MainSkill, 20); Research070Helpers.SetSkill(Context, p.Session, "SKILL_NAVIGATE", 10); });
        await Refused(1, "missing", "voyage", 10, 11, "level 11 for this ship");
        Do(() => { Research070Helpers.SetSkill(Context, p.Session, "SKILL_NAVIGATE", 11); p.Session.SetMoney(39_999); });
        await Refused(1, "missing", "silver", 39_999, 40_000, "You need 40,000 silver coins");
        ItemStack timber = On(() => { p.Session.SetMoney(40_000); return Context.Accounts.SharedStorage(p.Session.Account).Values.First(s => s.Name == ShipRebuildRules.MaterialKey(Yard.Rules.Timber, 2)); });
        Do(() => timber.Amount = 19);
        await Refused(1, "missing", "timber", 19, 20, "You need 20 x");
        Do(() => timber.Amount = 20);
        Do(() => SetRank(p, "eic", 4));
        await Refused(2, "order", "", 0, 1, "The ship of grade I comes first.");
        // sworn to another company
        Do(() => SetRank(p, "astrolabe", 7));
        await Refused(1, "away", "", 0, 0, "only works for captains");
        Do(() => SetRank(p, "astrolabe", 6));
        // eight ships, and silver on the table of a trade
        Do(() => { for (int i = 2; i <= 8; i++) p.Session.Character.Fleet!.Add(new OwnedShip { Name = "Number " + i, Port = "London" }); });
        await Refused(1, "place", "", 8, 8, "no free place");
        Do(() => p.Session.Character.Fleet!.RemoveAt(7));
        await LookAsync(p);
        Assert.Equal("buy", p.State(1));
        Assert.Equal("Done", (await TakeAsync(p, 1)).Kind);
        Assert.Equal((8, 0, 0), On(() => (p.Session.Character.Fleet!.Count, p.Session.Money, Pieces(p))));
        Assert.Equal("London", On(() => Ship(p, "eic")!.Port));
        // the port where she lies
        Do(() => { Provide(p, line, 2); Ship(p, "eic")!.Port = "Genoa"; });
        await Refused(2, "port", "", 0, 0, "in another port");
        // he has left the company: she stays his, but nobody works on her
        Do(() => { Ship(p, "eic")!.Port = "London"; SetRank(p, "eic", 0); });
        await Refused(2, "away", "", 0, 0, "only works for captains");
        await Refused(1, "own", "", 0, 0, "You already have this ship.");
    }

    [Client070InstallFact]
    public async Task Two_clicks_pay_once_and_materials_leave_the_nearest_place_first()
    {
        using Player p = await JoinAsync("cshipdouble");
        CompanyShipLine line = Book.Line("blackpennant")!;
        Do(() =>
        {
            p.Session.EnsureFleet();
            Provide(p, line, 1);
            p.Session.SetMoney(200_000);
            // a second set of everything, spread over the bag, the hold and the warehouse
            string wood = ShipRebuildRules.MaterialKey(Yard.Rules.Timber, 1);
            Put(p.Session.Bags[ViewId.BagArticle], wood, 5);
            Put(p.Session.Bags[ViewId.ShipArticle], wood, 6);
            Put(p.Session.Character.Warehouse, wood, 7);
        });
        await OpenAsync(p, line);
        JsonElement wood1 = p.Offer(1).GetProperty("Materials")[0], take = p.Offer(1).GetProperty("Take");
        Assert.Equal((42, 5, 6, 7, 24), (wood1.GetProperty("Have").GetInt32(), wood1.GetProperty("Bag").GetInt32(), wood1.GetProperty("Hold").GetInt32(), wood1.GetProperty("Warehouse").GetInt32(), wood1.GetProperty("Account").GetInt32()));
        Assert.Equal((5, 6, 7, 6 + 20 + 44), (take.GetProperty("Bag").GetInt32(), take.GetProperty("Hold").GetInt32(), take.GetProperty("Warehouse").GetInt32(), take.GetProperty("Account").GetInt32()));
        await TakeAsync(p, 1, times: 3);
        await Quiet(p);
        Assert.Equal((160_000, 18), On(() => (p.Session.Money, Pieces(p))));
        Assert.Equal((2, 1), On(() => (p.Session.Character.Fleet!.Count, p.Session.Character.Fleet.Count(ship => ship.Company == "blackpennant"))));
        // without the shipwright nothing is sold: the window closed, or the captain gone
        int serial = p.Serial;
        Do(() => { Provide(p, line, 2); });
        p.Client.Command("CompanyShip close");
        p.Client.Command($"CompanyShip take {serial} 2");
        await Quiet(p);
        Assert.Equal(1, On(() => Ship(p, "blackpennant")!.Grade));
        await OpenAsync(p, line);
        serial = p.Serial;
        await GoAsync(p, 1018001);
        p.Client.Command($"CompanyShip take {serial} 2");
        await Quiet(p);
        Assert.Equal((1, 1_900_000), On(() => (Ship(p, "blackpennant")!.Grade, p.Session.Money)));
    }

    [Client070InstallFact]
    public async Task An_upgrade_keeps_what_belongs_to_the_captain()
    {
        using Player p = await JoinAsync("cshipkeeps");
        CompanyShipLine line = Book.Line("blackpennant")!;
        Do(() =>
        {
            p.Session.EnsureFleet();
            OwnedShip ship = p.Session.ActiveShip;
            (ship.Company, ship.Grade, ship.SilverPaid, ship.Model, ship.Name) = ("blackpennant", 2, 1_940_000, line.Hulls[1], "Red Widow");
            (ship.LevelFight, ship.ExpFight, ship.LevelLoad, ship.ExpLoad, ship.LevelMove, ship.ExpMove, ship.Color) = (34, 500, 12, 70, 9, 80, 3);
            (ship.Mast, ship.Helm) = (4, 4);
            (ship.CannonsLeft, ship.CannonsRight, ship.SailCloth, p.Session.Character.SailCloth) = (4, 3, line.Sail, line.Sail);
            (p.Session.Character.Sailors, p.Session.Character.SailorsWounded) = (20, 6);
            p.Session.SetShipHull(100);
            p.Session.SetShipSail(50);
            Put(p.Session.Bags[ViewId.Cargo], "IDName00003502", 9);
            Provide(p, line, 3);
        });
        await OpenAsync(p, line);
        JsonElement now = p.Window.GetProperty("Now"), then = p.Offer(3).GetProperty("Values");
        int Int(JsonElement values, string name) => values.GetProperty(name).GetInt32();
        Assert.Equal((6870, 495, 60, 95), (Int(now, "Hull"), Int(now, "Load"), Int(now, "Cannons"), Int(now, "Sailors")));
        Assert.Equal((10460, 675, 90, 145, 50), (Int(then, "Hull"), Int(then, "Load"), Int(then, "Cannons"), Int(then, "Sailors"), Int(then, "Fight")));
        // told before he pays: the experience towards level 35 ends here
        Assert.Equal((500, true), (p.Offer(3).GetProperty("ExpLost").GetInt32(), p.Window.GetProperty("Fitted").GetBoolean()));
        Assert.Equal("Done", (await TakeAsync(p, 3)).Kind);
        Do(() =>
        {
            OwnedShip ship = p.Session.ActiveShip;
            Assert.Equal((3, "Red Widow", 3, 10_140_000L), (ship.Grade, ship.Name, ship.Color, ship.SilverPaid));
            Assert.Equal((50, 0, 12, 70, 9, 80), (ship.LevelFight, ship.ExpFight, ship.LevelLoad, ship.ExpLoad, ship.LevelMove, ship.ExpMove));
            Assert.Equal((4, 3), (ship.CannonsLeft, ship.CannonsRight));
            Assert.Equal((0, 0), (ship.Mast, ship.Helm)); // as at a normal rebuild
            Assert.Equal((20, 6), (p.Session.Character.Sailors, p.Session.Character.SailorsWounded));
            Assert.Equal(9, p.Session.Bags[ViewId.Cargo].Values.Single(stack => stack.Name == "IDName00003502").Amount);
            Assert.True(p.Session.Character.ShipHull >= 10460, "not repaired: " + p.Session.Character.ShipHull);
        });
        // the normal yard leaves her alone, and her sails stay the company's
        await GoAsync(p, Context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && npc.Scene / 1000 == 1018).Scene);
        Do(() => { p.Session.SetMoney(50_000_000); p.Session.RebuildShip(1); p.Session.OpenDye(Context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && npc.Scene == p.Session.Scene).Id); p.Session.FleetDye(true, "2920003"); });
        Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Any(text => text.StartsWith("A company ship always carries", StringComparison.Ordinal)), Wait), "sails dyed");
        Assert.Equal((line.Hulls[2], line.Sail, 50_000_000), On(() => (p.Session.ActiveShip.Model, p.Session.Character.SailCloth, p.Session.Money)));
        // sails belong to the ship, not to the captain
        Do(() => { p.Session.Character.Fleet!.Add(new OwnedShip { Name = "Plain", Port = "Genoa" }); p.Session.OpenDock(); p.Session.ChangeShip(2); });
        Assert.Equal((2900000, line.Sail), On(() => (p.Session.Character.SailCloth, Ship(p, "blackpennant")!.SailCloth)));
        // sold like any other ship; the list says whose she is
        await Quiet(p);
        p.Scripts.Clear();
        Do(() => p.Session.OpenShipSale(0));
        string? List() => p.Scripts.LastOrDefault(text => text.StartsWith("scFleetList ", StringComparison.Ordinal));
        Assert.True(await p.Client.PumpUntilAsync(() => List() != null, Wait), "no list");
        string[] rows = List()!["scFleetList ".Length..].Split('\b'), head = rows[0].Split(',');
        Assert.Equal((6, 2, "0;33"), (head.Length, head[4].Split(';').Length, head[5])); // masts and helms, then companies
        Do(() => { p.Session.SetMoney(0); (Ship(p, "blackpennant")!.CannonsLeft, Ship(p, "blackpennant")!.CannonsRight) = (0, 0); });
        p.Client.Command($"SellShip {head[0]} 2");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Any(text => text.Contains("was sold for 2,028,000 silver", StringComparison.Ordinal)), Wait), "not sold; heard: " + string.Join(" | ", p.Heard.TakeLast(4)));
        Assert.Null(On(() => Ship(p, "blackpennant")));
        Assert.Equal(2_028_000, On(() => p.Session.Money));
        // and then she begins again with the first
        Do(() => SetRank(p, "blackpennant", 6));
        await OpenAsync(p, line);
        Assert.Equal((0, "order"), (p.Window.GetProperty("Owned").GetInt32(), p.State(3)));
    }

    [Client070InstallFact]
    public async Task A_trade_or_a_leave_in_between_loses_nothing()
    {
        CompanyShipLine line = Book.Line("astrolabe")!;
        using (Player p = await JoinAsync("cshipleaves"))
        {
            Do(() => { p.Session.EnsureFleet(); Provide(p, line, 1); });
            await OpenAsync(p, line);
            Do(() => Hold(p, new ItemStack { Name = "IDName00003502", Amount = 1 }));
            (string kind, JsonElement body) = await TakeAsync(p, 1);
            Assert.Equal(("Refused", "busy"), (kind, body.GetProperty("State").GetString()));
            Do(() => Hold(p, null));
            Assert.Equal((40_000, 88), On(() => (p.Session.Money, Pieces(p))));
            // the client is gone before the answer reaches it
            p.Client.Command($"CompanyShip take {p.Serial} 1");
            await Task.Delay(300);
        }
        await Task.Delay(500);
        using Player back = await JoinAsync("cshipleaves");
        (int money, int pieces, int ships) = On(() => (back.Session.Money, Pieces(back), back.Session.Character.Fleet!.Count(ship => ship.Company == "astrolabe")));
        Assert.True((money, pieces, ships) is (0, 0, 1) or (40_000, 88, 0), $"{money} silver, {pieces} pieces, {ships} ship");
    }
}
