using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using VoyageCentury.Core.Hosting;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A small complete country on flat maps, written for a test and never in the shipped data.</summary>
internal static class OverlandTestCountry
{
    /// <summary>Numbers that no shipped map has. A process reads the shipped maps only once: with Seward's numbers, Seward stayed closed for every test after this one.</summary>
    public const int FirstMap = 1998901;
    public const string Weapon = "DJ002259";

    public static void Use(EmulatorSettings settings, string work)
    {
        string rooms = Path.Combine(work, "rooms"), folder = Path.Combine(work, "overland");
        Directory.CreateDirectory(rooms);
        Directory.CreateDirectory(folder);
        foreach (string file in new[] { "rules.json", "effects.json" }) File.Copy(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "overland", file), Path.Combine(folder, file), true);
        OverlandTrip trip = OverlandRulesTests.Country();
        trip.Region = "none";
        trip.Waymaster = new() { Name = "Way Test", Model = 3200103, Scene = 1024001, X = 14, Z = 16, Greeting = "Which way?", Rules = ["One.", "Two."] };
        trip.Packmaster = new() { Name = "Pack Test", Model = 3200103, Greeting = "Well?" };
        for (int i = 0; i < 6; i++) trip.Pieces.Add(new() { Item = "DJ00225" + (i + 1), Kind = "weapon", From = "a test" });
        for (int i = 0; i < trip.Stops.Count; i++)
        {
            OverlandStop stop = trip.Stops[i];
            stop.Map = FirstMap + i;
            stop.Name = stop.Key;
            stop.Piece = trip.Pieces[i % 6].Item;
            File.WriteAllText(Path.Combine(rooms, stop.Key + ".room"), Map(stop.Map, stop.Key));
            if (stop.Kind == "camp") continue;
            stop.People = [new() { Id = "a", Name = "Ann", Model = 3200103 }, new() { Id = "b", Name = "Ben", Model = 3200103, When = "gate=open" }, new() { Id = "mule", Name = "Mule", Model = 4998192, PackLoad = 3, Place = "packmaster" }];
            stop.Ends = new() { ["good"] = new() { Say = "Good." }, ["poor"] = new() { Pay = 50 } };
            stop.Things = new() { ["slab"] = "slab" };
            if (stop.Kind is "fight" or "last")
            {
                bool boss = stop.Kind == "last";
                stop.Fights = new() { ["main"] = new() { Won = "won", Trick = boss ? new() { At = [60], Spots = ["pit"], Warn = 2, Lasts = 3, Hurt = 5, Cry = "Off that spot!" } : null,
                    Foes = boss ? [new() { Name = "The Boss", Kin = "Thief", Model = 3300045, Place = "b", Boss = true }] : [new() { Name = "Rogue", Model = 3205066, Place = "foe1" }, new() { Name = "Hyena", Model = 4998901, Place = "foe2", Level = -2 }],
                    More = [new() { Name = "Late Rogue", Model = 3205066, Place = "foe3" }, new() { Name = "Late Rogue", Model = 3205066, Place = "foe4" }] } };
                stop.Talk =
                [
                    new() { Id = "start", Who = "a", Says = "They come!", Answers = [new() { Text = "Let them.", To = "fight" }, new() { Text = "I run.", To = "poor" }] },
                    new() { Id = "fight", Who = "a", Says = "Here!", Do = new() { Fight = "main" } },
                    new() { Id = "won", Who = "a", Says = "Well fought.", Do = new() { End = "good", Set = new() { ["gate"] = "open" } } },
                    new() { Id = "poor", Who = "a", Says = "Well run.", Do = new() { End = "poor" } },
                ];
            }
            else
                stop.Talk =
                [
                    new() { Id = "start", Who = "a", Says = "A question.", Instead = [new() { When = "seen", Says = "You have read it." }], Answers =
                    [
                        new() { Text = "Guess.", To = "good", Else = "wrong", Check = new() { Skills = ["SKILL_TRADE"], Help = [new() { When = "seen", Add = 10, Say = "You have read the slab" }] } },
                        new() { Text = "Pay.", To = "good", Silver = 100 }, new() { Text = "Say nothing.", To = "poor" },
                    ] },
                    new() { Id = "wrong", Who = "a", Says = "Wrong.", Do = new() { Hurt = 5 }, Answers = [new() { Text = "A pity.", To = "poor" }] },
                    new() { Id = "good", Who = "a", Says = "Right.", Do = new() { End = "good", Set = new() { ["gate"] = "open" } } },
                    new() { Id = "poor", Who = "a", Says = "As you like.", Do = new() { End = "poor", Feel = [new() { Effect = "ROAD_HUNGRY", Why = "from a dry crust" }] } },
                ];
            stop.Talk.Add(new() { Id = "slab", Says = "It is written here.", Do = new() { Learn = "seen" }, Answers = [new() { Text = "Rub it.", To = "rubbed" }, new() { Text = "Leave it.", To = "leave" }] });
            stop.Talk.Add(new() { Id = "rubbed", Says = "More is written here.", Do = new() { Learn = "rubbed" } });
        }
        File.WriteAllText(Path.Combine(folder, "test.json"), JsonSerializer.Serialize(trip, EmulatorSettings.Json));
        settings.World.RoomsFolder = rooms;
        settings.World.OverlandFolder = folder;
    }

    private static string Map(int number, string name)
    {
        var text = new StringBuilder($"room 1 {number} test-{name} trail\nstate gate copy shut|open\nstate fight copy off|on|won\nstate pit copy off|warn|on\n");
        foreach (string place in new[] { "entrance 0 0 -14 0 0", "packmaster 2 0 -14 180 0", "a 0 0 0 180 0", "b 3 0 0 180 0", "foe1 6 0 9 180 0", "foe2 -6 0 9 180 0", "foe3 0 0 11 180 0", "foe4 9 0 11 180 0", "pit 3 0 6 0 0" }) text.Append("place " + place + "\n");
        text.Append("trigger slab use -3 0 0 1.5 - - keep - - look -\nwalk -20 0 -20 -20 0 20 20 0 20\nwalk -20 0 -20 20 0 20 20 0 -20\n");
        return text.ToString();
    }
}

/// <summary>Overland expeditions played through a real connection (docs/design/expeditions.md).</summary>
[Collection("server")]
public sealed partial class OverlandTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);
    private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private sealed class Player : IDisposable
    {
        public required EmbeddedServer Server { get; init; }
        public required GameClient Client { get; init; }
        public required ClientSession Session { get; init; }
        public List<NpcDialogueMessage> Pages { get; } = [];
        public List<string> Heard { get; } = [];
        public OverlandRun? Run => Session.Character.Overland;
        public OverlandDirectory Directory => OverlandDirectory.Of(Server.Context);
        public OverlandDirectory.Live Live => Directory.Of(Session)!;
        public T On<T>(Func<T> read) { lock (Server.Context.World.Sync) return read(); }
        public void On(Action act) { lock (Server.Context.World.Sync) act(); }
        public void Dispose() => Client.Dispose();
    }

    internal static async Task<EmbeddedServer> StartAsync(string work, bool shipped = false)
    {
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.BindAddress = settings.PublicAddress = "127.0.0.1";
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.Population.Enabled = false;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Admin.AllAccountsAreAdmins = true;
        if (!shipped) OverlandTestCountry.Use(settings, work);
        Assert.DoesNotContain(Directory.GetFiles(Path.Combine(root, "data", "game", "rooms", "trails"), "*.room").SelectMany(f => File.ReadLines(f).Take(3)), l => l.StartsWith("room 1 19989", StringComparison.Ordinal));
        if (!shipped) Assert.All(OverlandBook.For(settings).Trips, t => Assert.True(t.Open, t.Key + " stays closed: " + string.Join("; ", t.Problems)));
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static async Task<Player> JoinAsync(EmbeddedServer server, string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070, OpensRooms = true });
        var heard = new List<string>();
        var pages = new List<NpcDialogueMessage>();
        client.SystemMessageReceived += m => heard.Add(m.Text);
        client.DialogueOpened += pages.Add;
        await client.JoinAsync(account);
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (server.Context.World.Sync) session = server.Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null && client.World.Self.MoveCount > 0;
        }, Wait), account + " is not in the world");
        var player = new Player { Server = server, Client = client, Session = session! };
        client.SystemMessageReceived += m => player.Heard.Add(m.Text);
        client.DialogueOpened += player.Pages.Add;
        player.Heard.AddRange(heard);
        return player;
    }

    private static int PersonOf(Player p, string person) => p.Directory.Book.People.Single(x => x.Value.Stop == p.Run!.Now && x.Value.Person == person).Key;

    private static async Task<NpcDialogueMessage> Talk(Player p, int npc)
    {
        NpcDefinition who = p.Server.Context.Data.Npcs[npc];
        p.On(() => p.Session.TeleportTo(who.X, who.Z - 1));
        p.Pages.Clear();
        p.Client.Say("/talk " + npc);
        // a page of somebody else may still be on its way
        Assert.True(await p.Client.PumpUntilAsync(() => p.Pages.Any(m => m.ObjectId == npc), Wait), $"{who.Name} says nothing; heard: {string.Join(" | ", p.Heard.TakeLast(4))}");
        return p.Pages.Last(m => m.ObjectId == npc);
    }

    private static async Task<NpcDialogueMessage?> Choose(Player p, int npc, NpcDialogueMessage page, string text, Func<bool> until)
    {
        var entry = page.Entries.Where(e => e.Number >= ClientSession.FirstOverlandOption && e.Text.StartsWith(text, StringComparison.Ordinal)).ToList();
        Assert.True(entry.Count > 0, $"no answer \"{text}\": {string.Join(" / ", page.Entries.Select(e => e.Text))}");
        p.Pages.Clear();
        p.Client.ChooseOption(npc, (DialogueAction)entry[0].Number);
        Assert.True(await p.Client.PumpUntilAsync(() => p.On(until), Wait), $"\"{text}\" did nothing; heard: {string.Join(" | ", p.Heard.TakeLast(4))}");
        return p.Pages.LastOrDefault();
    }

    private static async Task Begin(Player p, int stops, string only = "")
    {
        p.Client.Say($"/overland start test {stops} {only}".TrimEnd());
        await Arrived(p);
    }

    private static async Task Arrived(Player p)
        => Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => p.Run != null && p.Directory.Of(p.Session) is { } live && p.Session.Scene == live.Map && p.Session.Copy == live.Copy.Id && live.Stop.Key == p.Run.Now) && p.Client.World.SceneId == p.Session.Scene, Wait),
            $"not at the stop; heard: {string.Join(" | ", p.Heard.TakeLast(4))}");

    private static void KillAll(Player p) => p.On(() =>
    {
        foreach (MonsterDefinition foe in p.Live.Foes.ToList())
            typeof(ClientSession).GetMethod("Wound", Any)!.Invoke(p.Session, [foe, p.Server.Context.World.Monster(foe, p.Session.Copy), foe.Hp, 0u, true]);
    });

    /// <summary>Settles the stop he is at in the best way.</summary>
    private static async Task Settle(Player p)
    {
        if (p.Run!.Settled) return;
        int ann = PersonOf(p, "a");
        NpcDialogueMessage page = await Talk(p, ann);
        if (p.Live.Stop.Fights.Count > 0)
        {
            await Choose(p, ann, page, "Let them.", () => p.Live.Fight.Length > 0);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Live.Foes.All(f => p.Client.World.Entities.ContainsKey(f.Id)), Wait), "the enemies are not shown");
            p.Pages.Clear();
            KillAll(p);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Pages.Count > 0, Wait), "nobody says anything about the victory");
        }
        else await Choose(p, ann, page, "Pay.", () => p.Run!.Settled);
        Assert.True(p.On(() => p.Run!.Settled));
    }

    [ClientInstallFact]
    public async Task A_run_of_five_from_the_Waymaster_to_the_treasure()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlanda");
        p.On(() => { p.Session.SetMoney(100000); p.Session.Travel(1024001); });
        int way = p.Directory.Book.Waymasters.Keys.Single();
        Assert.Equal("Waymaster", server.Context.Data.Npcs[way].Title);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == 1024001 && p.Client.World.Entities.ContainsKey(way), Wait), "no Waymaster in the city");
        NpcDialogueMessage page = await Talk(p, way);
        Assert.Contains(page.Entries, e => e.Text.StartsWith("The long road, 15 stops", StringComparison.Ordinal));
        // a beginner in a country of level 10 is told before he pays, on the road itself and below the page
        string all = string.Join("\n", page.Entries.Select(e => e.Text));
        Assert.Contains("hard for you alone", all);
        int before = p.Session.Money;
        await Choose(p, way, page, "A day out, 5 stops", () => p.Run != null);
        await Arrived(p);
        Assert.True(p.Session.Money < before, "supplies cost nothing");
        long earned = 0;
        for (int stop = 1; stop <= 5; stop++)
        {
            Assert.Equal(stop, p.Run!.Stop);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.Entities.ContainsKey(PersonOf(p, "pack")), Wait), "no Packmaster");
            Assert.False(p.Client.World.Entities.ContainsKey(p.Directory.Book.People.Single(x => x.Value.Stop == p.Run.Now && x.Value.Person == "b").Key)); // the gate is shut
            // one of our own animals stands there too and carries a load; people have none
            int mule = PersonOf(p, "mule");
            Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.Entities.TryGetValue(mule, out var animal) && animal.Int("PackLoad") == 3, Wait), "no mule with its packs");
            Assert.Equal(0, p.Client.World.Entities[PersonOf(p, "pack")].Int("PackLoad"));
            int pack = PersonOf(p, "pack");
            page = await Talk(p, pack);
            Assert.Contains(page.Entries, e => e.Text.StartsWith("I want to go home", StringComparison.Ordinal));
            Assert.Equal(stop == 1 ? 0 : earned, p.Run.Silver);
            await Settle(p);
            Assert.True(p.Run.Silver > earned, "the stop paid nothing");
            earned = p.Run.Silver;
            page = await Talk(p, pack);
            if (stop == 5)
            {
                await Choose(p, pack, page, "Home, then.", () => p.Run == null && p.Session.Scene == 1024001);
                break;
            }
            List<string> ways = p.Run.Offered.ToList();
            Assert.InRange(ways.Count, 1, 2);
            int old = p.Session.Copy, next = stop + 1;
            await Choose(p, pack, page, stop == 4 ? "The end of the road" : "?", () => p.Run!.Stop == next);
            await Arrived(p);
            Assert.Null(p.On(() => InstanceDirectory.Of(server.Context).Copy(old)));
        }
        OverlandPast past = p.Session.Character.OverlandDone["test"];
        Assert.Equal((1, 1, "treasure"), (past.Runs, past.Treasures, past.Ending));
        Assert.Equal(5, past.Last.Single().Count);
        // for the achievements: he came home, and the last chest was open
        Assert.Equal((1L, 1L), (p.Session.Character.Deeds.GetValueOrDefault("run:test"), p.Session.Character.Deeds.GetValueOrDefault("chest:test")));
        Assert.Equal(0, p.Session.Copy);
        Assert.DoesNotContain(server.Context.Data.Monsters.Values, m => m.Id is >= OverlandBook.FirstFoe and <= OverlandBook.LastFoe);
        // the whole run pays what the design says and no more
        (double _, double rate) = BountyDirectory.Of(server.Context).LandRate(10);
        Assert.InRange(earned, rate * 22 / 60 * 0.8 * 0.9, rate * 22 / 60 * 0.8 * 1.1);
    }

    /// <summary>Before the end of 15 stops the Packmaster offers the usual last fight first and a harder one after it, says what each means, and the choice outlives a login:
    /// only the blows of the last enemy grow, on top of the party's share, and the chance of the country's piece.</summary>
    [Client070InstallFact]
    public async Task Before_the_end_of_the_longest_road_one_chooses_the_last_fight()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandhard");
        OverlandBook book = p.Directory.Book;
        await Begin(p, 5);
        async Task<List<string>> Ways(int stops, string word)
        {
            p.On(() => { p.Run!.Length = stops; p.Run.Stop = stops - 1; p.Run.Settled = true; p.Run.Offered = ["last1"]; p.Pages.Clear(); });
            int pack = p.On(() => (int)typeof(ClientSession).GetMethod("PackOf", Any)!.Invoke(p.Session, [p.Live])!);
            NpcDialogueMessage page = await Talk(p, pack);
            List<string> texts = [.. page.Entries.Select(e => e.Text).Where(t => t.StartsWith("The end of the road", StringComparison.Ordinal))];
            if (word.Length > 0) await Choose(p, pack, page, word, () => p.Run!.Stop == stops);
            return texts;
        }
        Assert.Single(await Ways(10, ""));
        List<string> two = await Ways(15, "The end of the road, but by the front");
        Assert.Equal(2, two.Count);
        Assert.StartsWith("The end of the road. ", two[0]);
        Assert.True(p.Run!.Hard);
        Assert.Equal("last1", p.Run.Now);
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<OverlandRun>(System.Text.Json.JsonSerializer.Serialize(p.Run))!.Hard);
        OverlandTrip trip = book.Trip("test")!;
        foreach (int party in new[] { 1, 4 })
        {
            MonsterDefinition Foe(int length, bool boss, bool hard) => OverlandDirectory.Foe(server.Context, book, trip, length, party, new OverlandFoe { Name = "x", Boss = boss }, new(), hard);
            Assert.InRange(Foe(15, true, true).Attack / (double)Foe(15, true, false).Attack, 1.68, 1.72);
            Assert.Equal(Foe(15, true, false).Hp, Foe(15, true, true).Hp);
            Assert.Equal(Foe(15, false, false).Attack, Foe(15, false, true).Attack);
            Assert.Equal(Foe(10, true, false).Attack, Foe(10, true, true).Attack);
        }
        var city = new OverlandTrip { Key = "x", Gear = { new() { Item = "IDName00000713", Weight = 1 } } }; // a country where unused old gear is found
        Assert.Equal((30, 45, 20, 20), (OverlandFinds.GearChance(city, 15, false), OverlandFinds.GearChance(city, 15, true), OverlandFinds.GearChance(city, 10, false), OverlandFinds.GearChance(city, 10, true)));
        Assert.Equal((55, 80, 35, 35), (book.Length(15)!.PieceChance(false), book.Length(15)!.PieceChance(true), book.Length(10)!.PieceChance(false), book.Length(10)!.PieceChance(true)));
    }

    /// <summary>Before a long road the Waymaster tells a captain without any jewel, once in a country, where one gets them; a short road and a captain with a ring go off at once.</summary>
    [Client070InstallFact]
    public async Task A_captain_without_a_jewel_is_told_once_before_a_long_road()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandjewel");
        OverlandTrip trip = p.Directory.Book.Trips.First(t => !t.IsFixed);
        NpcDefinition npc = server.Context.Data.Npcs[p.Directory.Book.Waymasters.Keys.Single()];
        MethodInfo told = typeof(ClientSession).GetMethod("JewelPage", Any)!;
        bool Told(int stops) => p.On(() => (bool)told.Invoke(p.Session, [npc, trip, stops])!);
        string word = ClientSession.NoJewelTold + trip.Key;
        // the word is true at the level of every country: there is an errand, open to him, that pays with a jewel he may wear
        foreach (int level in new[] { 10, 20, 40, 60, 80, 100, 118 })
        {
            p.On(() =>
            {
                p.Session.Character.Bags![ViewId.Equipped] = [];
                foreach (string skill in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" }) Research070Helpers.SetSkill(server.Context, p.Session, skill, level);
                p.Session.Character.StoryChoices.Remove(word);
            });
            Assert.False(Told(5), $"level {level}: said before a short road");
            Assert.True(Told(10), $"level {level}: no errand pays with a jewel");
            Assert.False(Told(15), $"level {level}: said twice");
        }
        string ring = QuestBook.For(server.Context.Settings).Quests.SelectMany(q => q.RewardItems).First(i => ItemCatalog.Text(i.Name, "WearProp") == "Ring").Name;
        p.On(() =>
        {
            p.Session.Character.StoryChoices.Remove(word);
            p.Session.Character.Bags![ViewId.Equipped] = new() { [ClientSession.RingSlots[0]] = new ItemStack { Name = ring, Amount = 1 } };
        });
        Assert.False(Told(15), "said to a captain with a ring");
    }

    /// <summary>The Waymaster explains a worn piece with a skill to press, once for good; on the road it is called to mind once, and not to one who presses it.</summary>
    [Client070InstallFact]
    public async Task A_skill_of_the_gear_is_explained_once_and_called_to_mind_once_a_road()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandgear");
        (string article, string key) = server.Context.Data.Buffs.ItemSkills.OrderBy(i => i.Key, StringComparer.Ordinal).Select(i => (i.Key, i.Value))
            .First(i => server.Context.Data.Buffs.Find(i.Value) is { Active: true, SpCost: <= 10 });
        BuffDefinition skill = server.Context.Data.Buffs.Find(key)!;
        p.On(() =>
        {
            p.Session.SetMoney(100000);
            p.Session.Character.Bags![ViewId.Equipped] = new() { [6] = new ItemStack { Name = article, Amount = 1 } };
            p.Session.RefreshStats();
            p.Session.SetSp(p.Session.MaxSp);
            p.Session.Travel(1024001);
        });
        int way = p.Directory.Book.Waymasters.Keys.Single();
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == 1024001 && p.Client.World.Entities.ContainsKey(way), Wait), "no Waymaster in the city");
        NpcDialogueMessage page = await Talk(p, way);
        string says = string.Join("\n", page.Entries.Select(e => e.Text));
        Assert.Contains("has a skill of its own, " + skill.Title, says);
        Assert.Contains(server.Context.Data.NameOf(article), says);
        Assert.DoesNotContain(page.Entries, e => e.Text.StartsWith("A day out", StringComparison.Ordinal));
        page = (await Choose(p, way, page, "Good to know.", () => p.Pages.Count > 0))!;
        Assert.Contains(page.Entries, e => e.Text.StartsWith("A day out", StringComparison.Ordinal));
        page = await Talk(p, way);
        Assert.Contains(page.Entries, e => e.Text.StartsWith("A day out", StringComparison.Ordinal));
        await Choose(p, way, page, "A day out, 5 stops", () => p.Run != null);
        await Arrived(p);
        int Told() => p.Heard.Count(h => h.StartsWith(skill.Title + " is ready", StringComparison.Ordinal));
        async Task Fights(int count)
        {
            p.On(() => { for (int i = 0; i < count; i++) p.Session.RemindOfGearSkill(); p.Session.SystemMessage("done " + count); });
            Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Contains("done " + count), Wait));
            p.Heard.RemoveAll(h => h == "done " + count);
        }
        await Fights(2);
        Assert.Equal(0, Told());
        // one who pressed it needs no reminder in the next two fights
        p.On(() => { typeof(ClientSession).GetMethod("UseItemSkillRow", Any)!.Invoke(p.Session, [0]); Assert.Equal(0, p.Run!.GearIdle); });
        Assert.True(p.On(() => p.Session.ItemSkillCooldownLeft(key)) > 0);
        await Fights(3);
        Assert.Equal(0, Told()); // it is not ready
        GameClock.Advance(TimeSpan.FromSeconds(skill.Cooldown + 1));
        await Fights(6);
        Assert.Equal(1, Told());
    }

    [ClientInstallFact]
    public async Task A_check_is_shown_and_helped_and_never_rolled_twice_and_a_run_waits_through_a_new_login()
    {
        string work = TestFolders.New("overland");
        string key, account = "overlandb";
        bool rolled;
        int seed;
        await using (EmbeddedServer server = await StartAsync(work))
        {
            using (Player p = await JoinAsync(server, account))
            {
                await Begin(p, 5, "people1");
                int ann = PersonOf(p, "a");
                NpcDialogueMessage page = await Talk(p, ann);
                Assert.Contains(page.Entries, e => e.Text.StartsWith("Guess.", StringComparison.Ordinal) && e.Text.Contains("40 %"));
                p.On(() => p.Session.TeleportTo(-3, -1));
                p.Client.Say("/room use slab");
                Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => p.Run!.Said.Contains("seen")), Wait), "the slab teaches nothing");
                page = await Talk(p, ann);
                Assert.Contains(page.Entries, e => e.Text == "You have read it.");
                Assert.Contains(page.Entries, e => e.Text.StartsWith("Guess.", StringComparison.Ordinal) && e.Text.Contains("50 %"));
                await Choose(p, ann, page, "Guess.", () => p.Run!.Rolled.Count == 1);
                (key, rolled) = p.On(() => (p.Run!.Now, p.Run.Rolled.Values.Single()));
                seed = p.Run!.Seed;
                if (!rolled)
                {
                    page = await Talk(p, ann); // the same page again: no second try
                    Assert.DoesNotContain(page.Entries, e => e.Text.StartsWith("Guess.", StringComparison.Ordinal));
                }
            }
            await Task.Delay(1500); // his copy goes
        }
        await using (EmbeddedServer server = await StartAsync(work))
        {
            using Player p = await JoinAsync(server, account);
            await Arrived(p);
            Assert.Equal((key, seed, rolled), (p.Run!.Now, p.Run.Seed, p.Run.Rolled.Values.Single()));
            Assert.Contains("seen", p.Run.Said);
            if (rolled) Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.Entities.ContainsKey(PersonOf(p, "b")), Wait), "the gate is shut again");
            // home by the Packmaster, asked twice
            int pack = PersonOf(p, "pack");
            NpcDialogueMessage page = await Talk(p, pack);
            NpcDialogueMessage? sure = await Choose(p, pack, page, "I want to go home", () => p.Client.World.SceneId != 0);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Pages.Count > 0, Wait));
            await Choose(p, pack, sure ?? p.Pages[^1], "Yes, home.", () => p.Run == null);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == 1024001, Wait));
            Assert.Equal("early", p.Session.Character.OverlandDone["test"].Ending);
        }
    }

    /// <summary>"/overland home" far from the Packmaster: the page is told where he stands, for the game shows none of somebody far away.</summary>
    [ClientInstallFact]
    public async Task The_command_to_go_home_asks_wherever_he_stands()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandfar");
        await Begin(p, 5);
        int pack = PersonOf(p, "pack");
        NpcDefinition who = server.Context.Data.Npcs[pack];
        p.On(() => p.Session.TeleportTo(who.X - 8, who.Z + 20));
        p.Pages.Clear();
        p.Client.Say("/overland home");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Pages.Any(m => m.ObjectId == pack), Wait), "no question");
        await Choose(p, pack, p.Pages.Last(m => m.ObjectId == pack), "Yes, home.", () => p.Run == null);
        Assert.Equal("early", p.Session.Character.OverlandDone["test"].Ending);
    }

    [ClientInstallFact]
    public async Task A_page_of_a_thing_is_answered_beside_it_and_a_beginner_does_not_learn_a_country_too_high_for_him()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandh");
        await Begin(p, 5, "people1");
        int pack = PersonOf(p, "pack"); // thirteen metres off: things speak under the Packmaster's number
        p.On(() => p.Session.TeleportTo(-3, -1));
        p.Pages.Clear();
        p.Client.Say("/room use slab");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Pages.Any(m => m.ObjectId == pack), Wait), "the slab has no page");
        NpcDialogueMessage slab = p.Pages.Last(m => m.ObjectId == pack);
        p.On(() => p.Session.TeleportTo(12, 12));
        p.Client.ChooseOption(pack, (DialogueAction)slab.Entries.Single(e => e.Text == "Rub it.").Number);
        await p.Client.PumpUntilAsync(() => p.On(() => p.Run!.Said.Contains("rubbed")), TimeSpan.FromSeconds(1));
        Assert.DoesNotContain("rubbed", p.Run!.Said); // too far away by now
        p.On(() => p.Session.TeleportTo(-3, -1));
        p.Pages.Clear();
        p.Client.Say("/room use slab");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Pages.Any(m => m.ObjectId == pack), Wait));
        await Choose(p, pack, p.Pages.Last(m => m.ObjectId == pack), "Rub it.", () => p.Run!.Said.Contains("rubbed"));
        // full pay in silver, experience as in a country three levels above him
        int level = p.On(() => p.Session.SkillLevel(p.Session.BestFightingSkill));
        Assert.True(level + 3 < 10);
        await Settle(p);
        OverlandRules rules = p.Directory.Book.Rules;
        BountyDirectory hunting = BountyDirectory.Of(server.Context);
        double share = 22 / 60.0 * rules.RewardPercent / 100 * rules.StopsSharePercent / 100 / 4;
        Assert.InRange(p.Run!.Silver, hunting.LandRate(10).Item2 * share * 0.9, hunting.LandRate(10).Item2 * share * 1.1);
        long Lesson(double part, int own) => OverlandPay.Lesson(rules, server.Context.Data.Rules.Skills, p.Directory.Book.Trip("test")!, 5, l => hunting.LandRate(l).Experience, own, 1, 0, part);
        Assert.Equal(Lesson(1, level), p.Run.Experience);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Contains($"Step 1 of 5 done: {p.Run!.Experience} experience."), Wait), $"{p.Run.Experience}: " + string.Join(" | ", p.Heard.TakeLast(12)));
        // turning round and settling the same encounter again: a quarter of silver and experience, until a road is finished
        long first = p.Run.Experience, silver = p.Run.Silver;
        level = p.On(() => p.Session.SkillLevel(p.Session.BestFightingSkill));
        p.On(() => p.Session.OverlandEnds("early", travel: true));
        await Begin(p, 5, "people1");
        await Settle(p);
        Assert.InRange(p.Run!.Silver, silver / 4 * 0.9, silver / 4 * 1.1);
        Assert.Equal(Lesson(0.25, level), p.Run.Experience);
        p.On(() => p.Session.OverlandEnds("early", travel: true));
        Assert.StartsWith("1 of", p.On(() => p.Session.OverlandSettled(1024001).ToList()).Single().Value); // said before setting out
        await Begin(p, 5, "last1");
        await Settle(p);
        Assert.Empty(p.On(() => p.Session.OverlandSettled(1024001).ToList()));
        Assert.Empty(p.On(() => p.Session.Character.OverlandDone["test"].Learned));
        // a named piece stays with its captain
        p.On(() => p.Session.GiveItem("OVR1001", 1));
        Assert.False(ClientSession.BoothArticle(server.Context, "OVR1001"));
        Assert.True(ClientSession.BoothArticle(server.Context, "OVR1010"));
    }

    [ClientInstallFact]
    public async Task Whoever_falls_alone_has_lost_the_expedition_and_keeps_what_he_earned()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandc");
        await Begin(p, 15, "fight1");
        int ann = PersonOf(p, "a");
        await Choose(p, ann, await Talk(p, ann), "Let them.", () => p.Live.Fight.Length > 0);
        Assert.Equal(2, p.Live.Foes.Count);
        Assert.True(await p.Client.PumpUntilAsync(() => (string)p.Client.World.Table("Room_States")!.Rows.Last(r => (string)r[0] == "fight")[1] == "on", Wait), "the player's game does not know of the fight");
        long xp = p.On(() => p.Session.Character.Skills.Sum(s => (long)s.Level));
        // nobody leaves a fight through the Packmaster
        p.On(() => { p.Session.SetMoney(100000); p.Session.OverlandEnds("early", travel: true); });
        Assert.NotNull(p.Run);
        MonsterDefinition foe = p.Live.Foes[0];
        p.On(() => typeof(ClientSession).GetMethod("KnockedOutBy", Any)!.Invoke(p.Session, [foe]));
        Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => p.Run == null && p.Session.Scene == 1024001), Wait), "he still lies there");
        Assert.Equal(p.Session.MaxHp, p.Session.Hp);
        Assert.Equal("beaten", p.Session.Character.OverlandDone["test"].Ending);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Any(h => h.StartsWith("You were beaten.", StringComparison.Ordinal)), Wait));
        Assert.Equal(xp, p.On(() => p.Session.Character.Skills.Sum(s => (long)s.Level)));
        Assert.False(server.Context.Data.Monsters.ContainsKey(foe.Id));
        // the next one can begin at once
        await Begin(p, 5);
    }

    [ClientInstallFact]
    public async Task Going_away_by_any_other_way_ends_the_run_as_going_home()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandd");
        await Begin(p, 5);
        p.Client.Say("/go 1011001");
        Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => p.Run == null), Wait), "the run goes on without him");
        Assert.Equal(1011001, p.Session.Scene);
        Assert.Equal("early", p.Session.Character.OverlandDone["test"].Ending);
    }

    /// <summary>"Return home" on an expedition leads back to its Waymaster, also with bought goods aboard, which no way on foot could bring to a harbour; it never leaves the captain in between.</summary>
    [ClientInstallFact]
    public async Task Returning_home_leads_to_the_Waymaster_whatever_is_aboard()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandh");
        await Begin(p, 5);
        (int scene, int road) = p.On(() =>
        {
            p.Session.Cargo[1] = new VoyageCentury.Core.Persistence.ItemStack { Name = server.Context.Data.Items.Goods.Keys.First(p.Session.TradeGoods), Amount = 2, Cost = 100 };
            Assert.True(p.Session.BoughtGoodsAboard);
            return (p.Directory.Book.Trip("test")!.Waymaster.Scene, p.Session.Scene);
        });
        Assert.NotEqual(scene, road);
        p.On(p.Session.ReturnHome);
        Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => p.Run == null && p.Session.Scene == scene), Wait), "he is still in scene " + p.On(() => p.Session.Scene));
        Assert.True(p.On(() => p.Session.BoughtGoodsAboard));
        Assert.Equal("early", p.Session.Character.OverlandDone["test"].Ending);
    }

    [Client070InstallFact]
    public async Task Whoever_stands_where_the_tide_comes_in_is_on_dry_land_afterwards()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"), shipped: true);
        using Player p = await JoinAsync(server, "overlandtide");
        p.Client.Say("/overland start bombay 5 bombay-mud");
        await Arrived(p);
        OpenVCO.Formats.Scenes.RoomFile room = OpenVCO.Formats.Scenes.Rooms.Get(p.Live.Map)!;
        string? Tide(string state, string value) => state == "tide" ? value : room.Start(state);
        var low = room.Grid(s => Tide(s, "out")); var high = room.Grid(s => Tide(s, "in"));
        Assert.True(high.OpenCells < low.OpenCells, "the tide closes nothing");
        var far = Enumerable.Range(0, low.Width * low.Height).Select(i => low.Center(i % low.Width, i / low.Width)).Where(c => low.IsWalkable(c.X, c.Z) && !high.IsWalkable(c.X, c.Z)).MaxBy(c => c.Z);
        p.On(() => { p.Session.TeleportTo(far.X, far.Z); p.Directory.SetState(p.Live, "tide", "in"); });
        Assert.Equal("in", p.On(() => RoomDirectory.Of(server.Context).StateFor(p.Session, room, "tide")));
        (float X, float Z) now = p.On(() => p.Session.Mover!.Now());
        Assert.True(high.IsWalkable(now.X, now.Z), "he stands in deep water");
        bool[] home = OverlandReach.Home(high, room.Place("entrance")!);
        (int cx, int cz) = high.Cell(now.X, now.Z);
        Assert.True(home[cz * high.Width + cx], "he stands on an islet");
    }

    /// <summary>Every shipped stop, in every state of its map that its story brings about: people, things and enemies' places are reached from the way in.</summary>
    [Fact]
    public void Everybody_is_reached_in_every_state_of_every_map()
    {
        string root = TestEnvironment.RepositoryRoot;
        OverlandBook book = OverlandBook.For(EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json")));
        // read here, not from Rooms: the maps of a test country take numbers of the shipped ones
        Dictionary<int, OpenVCO.Formats.Scenes.RoomFile> maps = Directory.GetFiles(Path.Combine(root, "data", "game", "rooms", "trails"), "*.room").Select(f => OpenVCO.Formats.Scenes.RoomFile.Parse(File.ReadAllLines(f))).ToDictionary(r => r.Room);
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        List<OverlandStop> stops = book.Trips.SelectMany(t => t.Stops).DistinctBy(s => s.Key).ToList();
        Assert.True(stops.Count > 700, $"only {stops.Count} stops");
        Parallel.ForEach(stops, new ParallelOptions { MaxDegreeOfParallelism = 4 }, stop =>
        {
            if (!maps.TryGetValue(stop.Map, out OpenVCO.Formats.Scenes.RoomFile? room)) { bad.Add(stop.Key + ": no map"); return; }
            foreach (string cut in OverlandReach.Cut(stop, room)) bad.Add(stop.Key + ": " + cut);
        });
        Assert.Empty(bad);
    }

    [ClientInstallFact]
    public async Task The_last_enemys_trick_marks_a_spot_before_it_hurts()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandt");
        await Begin(p, 5, "last1");
        OpenVCO.Formats.Scenes.RoomFile room = OpenVCO.Formats.Scenes.Rooms.Get(p.Live.Map)!;
        string Pit() => p.On(() => RoomDirectory.Of(server.Context).StateFor(p.Session, room, "pit")!);
        p.On(() =>
        {
            p.Session.SetHp(p.Session.MaxHp);
            p.Directory.Begin(p.Live, "main");
            // the enemy himself stays out of it
            MonsterState boss = server.Context.World.Monster(p.Live.Boss!, p.Session.Copy);
            boss.NextAttackAt = GameClock.TickCount64 + 600_000;
            p.Session.TeleportTo(3, 6);
        });
        Assert.Equal("off", Pit());
        p.On(() => { MonsterState boss = server.Context.World.Monster(p.Live.Boss!, p.Session.Copy); boss.Hp = p.Live.Boss!.Hp / 2; });
        Assert.True(await p.Client.PumpUntilAsync(() => Pit() == "warn", Wait), "no mark");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Any(t => t.Contains("Off that spot!")), Wait), "nobody calls");
        Assert.Equal(p.Session.MaxHp, p.On(() => p.Session.Hp)); // a mark alone hurts nobody
        Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => p.Session.Hp < p.Session.MaxHp), Wait), "it does not hurt");
        Assert.Equal("on", Pit());
        p.On(() => p.Session.TeleportTo(3, -3));
        int left = p.On(() => p.Session.Hp);
        Assert.True(await p.Client.PumpUntilAsync(() => Pit() == "off", Wait), "it stays for good");
        Assert.True(p.On(() => p.Session.Hp) >= left, "it hurts who has stepped out");
        Assert.DoesNotContain("pit", p.Run!.States.Keys);
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        Assert.Equal("off", Pit()); // once at each share
    }

    [ClientInstallFact]
    public async Task A_bad_effect_ends_with_the_road_and_a_good_one_an_hour_after_it()
    {
        string work = TestFolders.New("overland");
        const string account = "overlande";
        await using (EmbeddedServer server = await StartAsync(work))
        {
            using Player p = await JoinAsync(server, account);
            OverlandEffects book = p.Directory.Book.Effects;
            await Begin(p, 5, "people1");
            int ann = PersonOf(p, "a"), plain = p.On(() => p.Session.MaxHp);
            NpcDialogueMessage before = await Talk(p, ann);
            Assert.Contains(before.Entries, e => e.Text.StartsWith("Say nothing.") && e.Text.Contains("It stays with you to the end of the expedition")); // told before it is chosen
            await Choose(p, ann, before, "Say nothing.", () => p.Run!.Settled);
            Assert.True(p.On(() => p.Session.HasRoadEffect("ROAD_HUNGRY")));
            double hungry = 1 + book.Effects.Single(e => e.Key == "ROAD_HUNGRY").Effects["MaxHPPercent"] / 100.0;
            Assert.InRange(p.On(() => p.Session.MaxHp), plain * hungry - 1, plain * hungry + 1);
            Assert.True(hungry < 1);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Any(t => t.Contains("Hungry, from a dry crust")), Wait), "nobody says why");
            // never more than the most, the same one only once, and an opposite takes its place
            foreach (string bad in new[] { "ROAD_CHILLED", "ROAD_CHILLED", "ROAD_BRUISED", "ROAD_SHAKEN" }) Assert.True(p.On(() => p.Session.TakeRoadEffect(bad, "from a test")));
            Assert.Equal(book.MostBad, p.On(() => p.Session.RoadEffects(bad: true).Count()));
            Assert.True(p.On(() => p.Session.HasRoadEffect("ROAD_SHAKEN") && p.Session.HasRoadEffect("ROAD_BRUISED")), "not the oldest had to go");
            foreach (string good in new[] { "ROAD_BOLD", "ROAD_FED", "ROAD_RESTED", "ROAD_LIGHT", "ROAD_FED" }) p.On(() => p.Session.TakeRoadEffect(good, "from a test"));
            Assert.Equal(book.MostGood, p.On(() => p.Session.RoadEffects(bad: false).Count()));
            Assert.False(p.On(() => p.Session.HasRoadEffect("ROAD_SHAKEN")));
            Assert.Single(p.On(() => p.Session.RoadEffects(bad: true).ToList()));
            p.On(() => p.Session.Save());
        }
        await using (EmbeddedServer server = await StartAsync(work))
        {
            using Player p = await JoinAsync(server, account);
            await Arrived(p);
            Assert.True(p.On(() => p.Session.HasRoadEffect("ROAD_BRUISED") && p.Session.HasRoadEffect("ROAD_FED")), "a new start of the server took them away");
            foreach (string ending in new[] { "early", "beaten", "treasure" })
            {
                p.On(() => { p.Session.TakeRoadEffect("ROAD_HUNGRY", "from a test"); p.Session.TakeRoadEffect("ROAD_FED", "from a test"); p.Session.TakeRoadEffect("ROAD_CHILLED", "from a test"); });
                p.On(() => p.Session.OverlandEnds(ending, travel: true));
                Assert.Empty(p.On(() => p.Session.RoadEffects(bad: true).ToList()));
                Assert.False(p.On(() => p.Session.HasRoadEffect("ROAD_FED"))); // it belongs to no road any more: its hour runs
                Assert.InRange(p.On(() => p.Session.RoadEffectSeconds("ROAD_FED")), 3590, 3600);
                await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == p.Session.Scene, Wait);
                await Begin(p, 5, "people2"); // a new road keeps what is left of the hour
                Assert.InRange(p.On(() => p.Session.RoadEffectSeconds("ROAD_FED")), 3500, 3600);
            }
            // a bad one without a road can not stay, whatever took the road away
            p.On(() => { p.Session.TakeRoadEffect("ROAD_CHILLED", "from a test"); p.Session.Character.Overland = null; });
            Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => !p.Session.RoadEffects(bad: true).Any()), Wait), "a bad effect is stuck");
        }
    }

    /// <summary>docs/design/expeditions.md 6.5: the road's effect and a potion for the same thing do not add up, the stronger holds.</summary>
    [ClientInstallFact]
    public async Task A_good_effect_of_the_road_and_a_potion_of_its_kind_do_not_add_up()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlands");
        await Begin(p, 5, "people1");
        foreach ((string road, string potion, string property) in new[] { ("ROAD_FED", "MaxHP1", "MaxHP"), ("ROAD_STEADY", "BF0512", "HitRatio"), ("ROAD_LIGHT", "BF0512", "DodgeRatio"), ("ROAD_WARM", "BF0511", "DF") })
        {
            int Have() => Convert.ToInt32(p.Session.Properties[property]);
            (int plain, int withRoad, int withBoth, int withPotion) = p.On(() =>
            {
                int none = Have();
                p.Session.TakeRoadEffect(road, "from a test");
                int one = Have();
                p.Session.ApplyBuff(potion, 60);
                int both = Have();
                p.Session.RemoveBuff(road);
                int other = Have();
                p.Session.RemoveBuff(potion);
                return (none, one, both, other);
            });
            Assert.True(withPotion > plain, $"{potion} does nothing for {property}");
            Assert.InRange(withBoth, Math.Max(withRoad, withPotion) - 1, Math.Max(withRoad, withPotion) + 1);
        }
    }

    /// <summary>docs/design/expeditions.md 6.1: setting out, taking what comes first and turning round again and again pays a quarter each time
    /// and brings in less silver than the supplies cost, however often; camps are no way round it.</summary>
    [ClientInstallFact]
    public async Task Setting_out_and_leaving_over_and_over_pays_nothing_worth_having()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandr");
        p.On(() => { Research070Helpers.SetSkill(server.Context, p.Session, "SKILL_SWORD", 10); p.Session.SetMoney(100_000); }); // he pays 100 at every stop
        OverlandRules rules = p.Directory.Book.Rules;
        double road = BountyDirectory.Of(server.Context).LandRate(10).Silver * 22 / 60 * rules.RewardPercent / 100, supplies = road * rules.SuppliesPercent / 100;
        long first = 0, silver = 0;
        for (int time = 0; time < 5; time++)
        {
            await Begin(p, 5, "people1");
            await Settle(p);
            if (time == 0) (first, silver) = (p.Run!.Experience, p.Run.Silver);
            else
            {
                Assert.InRange(p.Run!.Experience, 1, first * 0.3);
                Assert.InRange(p.Run.Silver, 1, silver * 0.3);
                Assert.True(p.Run.Silver * 2 < supplies, $"two stops bring {p.Run.Silver * 2} silver, the supplies cost {supplies:0}");
            }
            p.On(() => p.Session.OverlandEnds(time == 3 ? "beaten" : "early", travel: true)); // lost is not finished either
            Assert.Contains("people1", p.On(() => p.Session.Character.OverlandDone["test"].Learned.ToList()));
            Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == p.Session.Scene, Wait));
        }
    }

    [ClientInstallFact]
    public async Task Enemies_are_as_strong_as_the_country_and_the_party_make_them()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        OverlandBook book = OverlandBook.For(server.Context.Settings);
        OverlandTrip trip = book.Trip("test")!;
        BountyDirectory.WildStats wild = BountyDirectory.Of(server.Context).WildAt(10), high = BountyDirectory.Of(server.Context).WildAt(12);
        OpenVCO.Formats.Scenes.RoomPlace at = OpenVCO.Formats.Scenes.Rooms.Get(OverlandTestCountry.FirstMap)!.Place("foe1")!;
        MonsterDefinition Foe(int length, int party, bool boss) => OverlandDirectory.Foe(server.Context, book, trip, length, party, new OverlandFoe { Name = "x", Boss = boss, Place = "foe1" }, at);
        Assert.Equal((int)(wild.Hp * 0.9), Foe(5, 1, false).Hp);
        Assert.InRange(Foe(5, 5, false).Hp, wild.Hp * 0.9 * 3.4 - 1, wild.Hp * 0.9 * 3.4 + 1);
        Assert.Equal((12, (int)(high.Hp * 2.2)), (Foe(5, 1, true).Level, Foe(5, 1, true).Hp));
        // an even rhythm of their own, whatever pace the open world has (BlowPaceTests: thirty blows a minute)
        Assert.All([Foe(5, 1, false), Foe(15, 1, true)], f => Assert.Equal(2000, CombatRules.MonsterAttackMilliseconds(server.Context.Data.Rules.Combat, f)));
        Assert.True(Foe(15, 1, true).Hp > Foe(10, 1, true).Hp && Foe(15, 1, true).Attack > Foe(10, 1, false).Attack);
    }

    /// <summary>The owner, 2026-12-28: "english only first". What is said on a road without a translation comes in clean English in every language:
    /// no key, nothing empty, no known words put into an English sentence; what the game itself offers there is still translated.</summary>
    [ClientInstallTheory]
    [InlineData("de"), InlineData("fr"), InlineData("es"), InlineData("tr"), InlineData("zh")]
    public async Task Speech_without_a_translation_stays_clean_English(string language)
    {
        string work = TestFolders.New("overland");
        await using EmbeddedServer server = await StartAsync(work);
        using Player p = await JoinAsync(server, "overlang" + language);
        await Begin(p, 5, "people1");
        const string says = "You receive 100 silver coins, says the merchant. Your bag is full. - He laughs, and looks at the captain.";
        p.On(() =>
        {
            p.Session.Language = language;
            OverlandPage page = p.Live.Stop.Page("start")!;
            page.Says = says;
            page.Answers[^1].Text = "Good evening.";      // known elsewhere: beside an English speech it stays English as well
        });
        NpcDialogueMessage shown = await Talk(p, PersonOf(p, "a"));
        Assert.Equal(says, shown.Entries[0].Text);
        Assert.Contains(shown.Entries, e => e.Text.StartsWith("Good evening.", StringComparison.Ordinal));
        Assert.DoesNotContain(shown.Entries, e => e.Text.Length == 0 || e.Text.Contains(OpenVCO.Formats.I18n.Translator.AsItIs));
        string pages = p.On(() => VoyageCentury.Core.Localization.LocalizedText.Json(JsonSerializer.Serialize(new { Speech = p.Session.RoadText(says), Heading = "Reward" }), p.Session.Text));
        Assert.Equal(says, JsonDocument.Parse(pages).RootElement.GetProperty("Speech").GetString());
        Assert.NotEqual("Reward", JsonDocument.Parse(pages).RootElement.GetProperty("Heading").GetString());
        p.On(() => p.Session.SystemMessage(p.Session.RoadSaid("Ann", says)));
        Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Any(h => h.TrimStart(OpenVCO.Formats.I18n.Translator.AsItIs) == "Ann: " + says), Wait), string.Join(" | ", p.Heard.TakeLast(3)));
    }

    /// <summary>Every name and note of the roads that has no translation reaches the player as it is, and Athens is translated as a whole.</summary>
    [Fact]
    public void Names_without_a_translation_stay_whole_and_Athens_speaks_every_language()
    {
        string root = TestEnvironment.RepositoryRoot;
        var tables = VoyageCentury.Core.Localization.Localizer.ForRoot(root, "", new Dictionary<string, string>());
        foreach (string language in new[] { "de", "fr", "es", "tr", "zh" })
        {
            var text = tables.Of(language);
            var english = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root, "data", "i18n", language, "overland-english.json")))!;
            Assert.All(english, e => Assert.Equal(e.Key, text.Translate(e.Key)));
            var road = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root, "data", "i18n", "en", "overland.json")))!;
            List<string> open = [.. road.Keys.Where(k => text.Exact(k) == null)];
            Assert.True(open.Count == 0, $"{language}: {open.Count} texts of Athens and of the first region are missing, so whole pages turn English: " + string.Join(" | ", open.Take(5)));
        }
    }
}

public sealed partial class PartySummonTests
{
    [ClientInstallFact]
    public async Task Bots_of_the_party_come_along_make_it_harder_and_help_the_captain_up()
    {
        _adjust = settings => OverlandTestCountry.Use(settings, TestFolders.New("overland"));
        var (server, client, leader, bots) = await InviteCrew(2);
        _adjust = null;
        await using var lifetime = server;
        using var player = client;
        OverlandDirectory overland = OverlandDirectory.Of(server.Context);
        Locked(server, () => { leader.OpensRooms = true; Assert.True(leader.StartOverland(overland.Book.Trip("test")!, 5, only: "fight1")); return true; });
        bool Together() => bots.All(b => b.Scene == leader.Scene && b.Copy == leader.Copy);
        Assert.True(await WaitAsync(() => Locked(server, Together), PartyWait, client), Locked(server, () => Whereabouts(leader)));
        Locked(server, () =>
        {
            OverlandDirectory.Live live = overland.Of(leader)!;
            Assert.Equal(3, live.Party);
            overland.Begin(live, "main");
            Assert.Equal(3, live.Foes.Count); // one more for a party of three
            foreach (ClientSession b in bots) b.SetHp(b.MaxHp);
            typeof(ClientSession).GetMethod("KnockedOutBy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(leader, [live.Foes[0]]);
            Assert.Equal(0, leader.Hp);
            foreach (MonsterDefinition foe in live.Foes.ToList())
                typeof(ClientSession).GetMethod("Wound", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(bots[0], [foe, server.Context.World.Monster(foe, leader.Copy), foe.Hp, 0u, true]);
            Assert.InRange(leader.Hp, 1, leader.MaxHp / 2);
            Assert.True(leader.Character.Overland!.Settled);
            foreach (ClientSession b in bots) b.StopAutoAttack();
            // what the road does it does to everybody on it, and their bad effects end with it too
            typeof(ClientSession).GetMethod("FeelOnTheRoad", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(leader, [live, new OverlandFeeling { Effect = "ROAD_BRUISED", Why = "from a test" }]);
            Assert.All(bots.Append(leader), m => Assert.True(m.HasRoadEffect("ROAD_BRUISED")));
            return true;
        });
        Locked(server, () => { leader.OverlandEnds("early", travel: true); Assert.All(bots.Append(leader), m => Assert.Empty(m.RoadEffects(bad: true))); return true; });
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Scene == 1024001 && Together()), PartyWait, client), Locked(server, () => Whereabouts(leader)));
    }

    /// <summary>Every name and note of the roads has its five translations: people and their titles, enemies, stops, places, effects, articles and
    /// recipes. The owner, 2026-12-28: "english only first". So this counts what is open and fails only for what stands in bags and windows (names and
    /// descriptions of pieces, recipes and goods, titles, words and causes of effects) and for Athens; OPENVCO_UNTRANSLATED=file writes the list.</summary>
    [Fact]
    public void Names_of_pieces_and_all_of_Athens_are_translated()
    {
        var athens = new HashSet<string>(StringComparer.Ordinal);
        bool inAthens = false;
        string data = Path.Combine(TestEnvironment.RepositoryRoot, "data");
        var texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Add(System.Text.Json.JsonElement o, string property, string kind)
        {
            if (o.TryGetProperty(property, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String && v.GetString() is { Length: > 1 } text && text.Any(char.IsLetter)) { texts.TryAdd(text, kind); if (inAthens) athens.Add(text); }
        }
        void Walk(System.Text.Json.JsonElement o, string under)
        {
            if (o.ValueKind == System.Text.Json.JsonValueKind.Array) { foreach (var x in o.EnumerateArray()) Walk(x, under); return; }
            if (o.ValueKind != System.Text.Json.JsonValueKind.Object) return;
            switch (under)
            {
                case "Stops": Add(o, "Name", "stop"); break;
                case "People": Add(o, "Name", "person"); Add(o, "Title", "title"); break;
                case "Foes" or "More": Add(o, "Name", "enemy"); break;
                case "Waymaster" or "Packmaster": Add(o, "Name", "person"); break;
                case "Effects": Add(o, "Title", "effect"); Add(o, "Text", "effect"); break;
                case "Feel": Add(o, "Why", "origin"); break;
            }
            foreach (var p in o.EnumerateObject())
                if (under == "Articles" && p.Value.ValueKind == System.Text.Json.JsonValueKind.Object) { Add(p.Value, "Name", "article"); Add(p.Value, "Note", "note"); }
                else Walk(p.Value, p.Name);
        }
        var loose = new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true };
        foreach (string path in Directory.GetFiles(Path.Combine(data, "game", "overland"), "*.json", SearchOption.AllDirectories).Append(Path.Combine(data, "game", "overland-articles.json")))
        {
            inAthens = Path.GetFileName(path) == "athens.json";
            using var file = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path), loose);
            if (file.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && file.RootElement.TryGetProperty("Stops", out _)) Add(file.RootElement, "Name", "country");
            Walk(file.RootElement, "Stops");
        }
        inAthens = false;
        foreach (string path in Directory.GetFiles(Path.Combine(data, "trails"), "*.trail.txt", SearchOption.AllDirectories))
            foreach (string line in File.ReadLines(path)) if (line.StartsWith("title ", StringComparison.Ordinal)) texts.TryAdd(line[6..].Trim(), "map");
        List<string> open = [];
        var count = new List<string>();
        foreach (string language in new[] { "de", "fr", "es", "tr", "zh" })
        {
            HashSet<string> known = [.. Directory.GetFiles(Path.Combine(data, "i18n", language), "*.json").Where(f => Path.GetFileName(f) != "overland-english.json").SelectMany(f => System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(File.ReadAllText(f))!.Keys)];
            List<string> missing = [.. texts.Where(t => !known.Contains(t.Key)).Select(t => $"{language}\t{t.Value}\t{t.Key}")];
            int words = missing.Sum(m => m.Split('\t')[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
            if (missing.Count > 0) count.Add($"{language}: {missing.Count} of {texts.Count}, {words} words ({string.Join(", ", missing.GroupBy(m => m.Split('\t')[1]).Select(g => $"{g.Key} {g.Count()}"))})");
            open.AddRange(missing);
        }
        if (Environment.GetEnvironmentVariable("OPENVCO_UNTRANSLATED") is { Length: > 0 } list) File.WriteAllLines(list, open);
        Console.WriteLine("names of the roads still in English: " + string.Join("; ", count));
        List<string> strict = [.. open.Where(line => line.Split('\t') is var part && (part[1] is "article" or "effect" or "note" or "origin" || athens.Contains(part[2])))];
        Assert.True(strict.Count == 0, $"{strict.Count} names of pieces and goods, or texts of Athens, have no translation:\n" + string.Join("\n", strict.Take(20)));
    }

    /// <summary>The odds beside an answer in every language: no English word is left in them, for every skill, with a friend who tries and
    /// with everything that helps. OPENVCO_NOTES=file writes every page with its answers and notes, for measuring their height.</summary>
    [ClientInstallFact]
    public async Task Notes_of_the_road_are_whole_in_every_language()
    {
        await using EmbeddedServer server = await OverlandTests.StartAsync(TestFolders.New("overland"), shipped: true);
        ServerContext context = server.Context;
        OverlandBook book = OverlandBook.For(context.Settings);
        var bad = new List<string>();
        var pages = new List<object>();
        foreach (string language in OpenVCO.Formats.I18n.Languages.All.Select(l => l.Code))
        {
            var text = VoyageCentury.Core.Localization.Localizer.For(context.Settings, context.Data.Strings).Of(language);
            foreach (OverlandTrip trip in book.Trips)
                foreach (OverlandStop stop in trip.Stops)
                    foreach (OverlandPage page in stop.Talk)
                    {
                        bool whole = text.IsEnglish || page.Answers.Select(a => a.Text).Append(page.Says).All(t => t.Length == 0 || text.Exact(t) != null);
                        string Said(string t) => whole ? text.Exact(t) ?? t : t;
                        var rows = new List<object>();
                        foreach (OverlandAnswer answer in page.Answers)
                        {
                            string note = answer.Silver > 0 ? text.Translate($"{answer.Silver} silver") : "";
                            if (answer.Check is { } check)
                            {
                                // as BestChance says it, with all that can help and somebody of the party trying: the longest it can be
                                IEnumerable<string> help = check.Help.Select(h => $"{text.Translate(text.IsEnglish || text.Exact(h.Say) != null ? h.Say : "What you know")} +{h.Add}");
                                foreach (string key in check.Skills)
                                {
                                    string skill = context.Data.NameOf(key), plain = OverlandNote.Odds(text, "", skill, 31, 1, 95, []);
                                    if (!text.IsEnglish && (text.Exact(skill) is not { } known || !plain.Contains(known) || plain.Contains("against") || plain.Contains("tries"))) bad.Add($"{language}: {plain}");
                                    string odds = OverlandNote.Odds(text, "Bartholomeo", skill, 100, 100, 95, help);
                                    if (odds.Length > note.Length) note = odds;
                                }
                            }
                            foreach (string hint in ClientSession.RoadHints(book.Effects, stop, answer)) if (!text.IsEnglish && text.Exact(hint) == null) bad.Add($"{language}: {hint}");
                            note = OverlandNote.Whole(text, note, ClientSession.RoadHints(book.Effects, stop, answer));
                            if (!text.IsEnglish && note.Length > 0 && note[0] != OpenVCO.Formats.I18n.Translator.AsItIs) bad.Add($"{language}: would be looked up again: {note}");
                            rows.Add(new { Text = Said(answer.Text), Note = note.TrimStart(OpenVCO.Formats.I18n.Translator.AsItIs) });
                        }
                        pages.Add(new { Language = language, Page = $"{stop.Key}/{page.Id}", Says = Said(page.Says), Rows = rows });
                    }
        }
        if (Environment.GetEnvironmentVariable("OPENVCO_NOTES") is { Length: > 0 } list) File.WriteAllText(list, System.Text.Json.JsonSerializer.Serialize(pages));
        Assert.NotEmpty(pages);
        Assert.True(bad.Count == 0, string.Join("\n", bad.Distinct().Take(20)));
    }
}
