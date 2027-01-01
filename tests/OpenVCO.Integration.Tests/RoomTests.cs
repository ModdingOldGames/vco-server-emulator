using OpenVCO.Client;
using OpenVCO.Formats.Scenes;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The project's own rooms (docs/models.md section 11) on a plain grey dungeon and a plain grey hall of our own (TestRooms,
/// made with the client's "ItemModelCheck testroom" and "room --out"; never in the shipped data).
/// </summary>
[Collection("server")]
public sealed class RoomTests(ITestOutputHelper output)
{
    private const int Dungeon = 1998999, Hall = 1998998, Tavern = 1018004;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);

    private static readonly string Folder = Path.Combine(TestEnvironment.RepositoryRoot, "tests", "OpenVCO.Integration.Tests", "TestRooms");

    private sealed class Player : IDisposable
    {
        public required GameClient Client { get; init; }
        public ClientSession Session { get; set; } = null!;
        public List<string> Heard { get; } = [];
        public string State(string name) => Client.World.Table("Room_States")?.Rows.LastOrDefault(r => (string)r[0] == name)?[1] as string ?? "";
        public void Dispose() => Client.Dispose();
    }

    private static async Task<EmbeddedServer> StartAsync(string work)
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
        settings.World.RoomsFolder = Folder;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Admin.AllAccountsAreAdmins = true;
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static async Task<Player> JoinAsync(EmbeddedServer server, string account, bool rooms = true)
    {
        var player = new Player { Client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070, OpensRooms = rooms }) };
        player.Client.SystemMessageReceived += message => player.Heard.Add(message.Text);
        await player.Client.JoinAsync(account);
        World world = server.Context.World;
        ClientSession? session = null;
        Assert.True(await player.Client.PumpUntilAsync(() =>
        {
            lock (world.Sync) session = world.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null && player.Client.World.Self.MoveCount > 0;
        }, Wait), account + " is not in the world");
        player.Session = session!;
        return player;
    }

    /// <summary>The companies' houses in the game data: whole, on foot from the entrance to all their places, and nobody comes in from the world.</summary>
    [Theory]
    [InlineData(1990001, "eic-london", 1007001)]
    [InlineData(1990002, "astrolabe-lisbon", 1011001)]
    [InlineData(1990003, "blackpennant-genoa", 1018001)]
    public void A_company_house_is_there_and_its_door_leads_in_from_its_city(int number, string name, int city)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.World.RoomsFolder = "";
        RoomEntry house = Assert.Single(RoomCatalog.Load(settings).Entries, entry => entry.Room == number);
        RoomFile room = RoomCatalog.File(house.Room)!;
        Assert.Equal((name, "hall"), (room.Name, room.Kind));
        Assert.Equal(city, house.Door!.Scene);
        Assert.Equal(city, house.Way!.Scene);
        Assert.NotNull(room.Place("entrance"));
        Assert.Contains(room.Places, place => place.IsExit);
    }

    /// <summary>rooms.json and the delivered halls may be of different days: a state the hall lacks is named in the log and passed over.</summary>
    [Fact]
    public void A_state_the_room_does_not_have_is_told_and_passed_over()
    {
        var room = new RoomFile();
        room.States.Add(new RoomState { Name = "plates", Personal = true, Values = ["0", "1", "2"] });
        var entry = new RoomEntry { Room = 1990002, Name = "House", Follows = new() { ["plates"] = ["q1", "q2"], ["gone"] = ["q1"] } };
        Assert.Contains("\"gone\"", Assert.Single(RoomCatalog.Unfollowed(entry, room)), StringComparison.Ordinal);
        entry.Follows["plates"].Add("q3");
        Assert.Equal(2, RoomCatalog.Unfollowed(entry, room).Count());
        Assert.Null(room.Start("gone"));
    }

    private static T On<T>(EmbeddedServer server, Func<T> action) { lock (server.Context.World.Sync) return action(); }

    private static async Task Until(Player player, Func<bool> done, string what)
        => Assert.True(await player.Client.PumpUntilAsync(done, Wait), $"{what}; scene {player.Client.World.SceneId}, heard: {string.Join(" | ", player.Heard.TakeLast(6))}");

    private static async Task Pump(Player player, int ms = 1500) => await player.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ToTavern(EmbeddedServer server, Player player)
    {
        On(server, () => { player.Session.Travel(Tavern, new System.Numerics.Vector3(0, 0.09f, -14)); return 0; });
        await Until(player, () => player.Client.World.SceneId == Tavern, "not in the tavern");
    }

    private static async Task Through(EmbeddedServer server, Player player, int room)
    {
        await ToTavern(server, player);
        SceneLink door = SceneLinks.Load(server.Context.Settings).Links.Single(l => l.Scene == Tavern && l.TargetScene == room);
        On(server, () => player.Session.OnLinkClicked(door.Id));
        await Until(player, () => player.Client.World.SceneId == room && On(server, () => player.Session.InWorld && player.Session.Scene == room), "not in the room");
    }

    private static (float X, float Z) At(EmbeddedServer server, Player player) => On(server, () => player.Session.Mover!.Now());

    private static bool Near((float X, float Z) at, float x, float z, float within = 1.2f) => MathF.Abs(at.X - x) + MathF.Abs(at.Z - z) <= within;

    [Fact]
    public void TheLoginSaysThatRoomsCanBeOpened()
    {
        byte[] name = BetaCredentials.EncodeIdentity("a"), secret = BetaCredentials.EncodePassword("b");
        foreach (string language in new[] { "en", "de", "pt-BR" })
        {
            byte[] both = ClientPackets.Login(name, secret, language: language, drawsItemModels: true, opensRooms: true);
            Assert.True(ClientPackets.OpensRooms(both));
            Assert.True(ClientPackets.DrawsItemModels(both)); // what a server before the rooms looks at has not changed
            Assert.Equal(language == "en" ? "" : language, ClientPackets.LoginLanguage(both));
            Assert.False(ClientPackets.OpensRooms(ClientPackets.Login(name, secret, language: language, drawsItemModels: true)));
        }
        Assert.False(ClientPackets.OpensRooms(ClientPackets.Login("a", "b")));
    }

    [Fact]
    public void AGateClosesTheGroundUnderIt()
    {
        RoomFile room = RoomFile.Parse(File.ReadAllLines(Path.Combine(Folder, "grey-dungeon.room")));
        Assert.Equal(room.Write(), RoomFile.Parse(room.Write().Split('\n')).Write());
        var shut = room.Grid();
        var open = room.Grid(state => state == "gate" ? "open" : room.Start(state));
        Assert.Null(shut.FindPath(0, 3, 0, 20));
        Assert.NotNull(open.FindPath(0, 3, 0, 20));
        Assert.Same(shut, room.Grid(state => state == "plates" ? "2" : room.Start(state)));   // what blocks nothing changes nothing
        Assert.False(open.IsWalkable(0, 6));        // the plinth
        Assert.False(open.IsWalkable(-7.9f, 6));    // too near the wall
        Assert.True(open.IsWalkable(5, 22));        // the gallery
        Assert.Null(open.FindPath(3, 22, 5, 22));   // no way up on foot
        Assert.Equal(2.5f, room.HeightAt(5, 22)!.Value, 2);
        Assert.Throws<FormatException>(() => RoomFile.Parse(["room 1 1998999 x hall", "nonsense 1 2"]));
        Assert.Throws<FormatException>(() => RoomFile.Parse(["room 2 1998999 x hall"]));
    }

    [ClientInstallFact]
    public async Task ADungeonIsPlayedThroughByTwo()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("rooms"));
        ServerContext context = server.Context;
        using Player a = await JoinAsync(server, "roomone"), b = await JoinAsync(server, "roomtwo"), alone = await JoinAsync(server, "roomthree");
        On(server, () =>
        {
            var team = new Team(9001, a.Session);
            if (!team.Members.Contains(b.Session)) team.Members.Add(b.Session);
            var property = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
            property.SetValue(a.Session, team);
            property.SetValue(b.Session, team);
            return 0;
        });
        await Through(server, a, Dungeon);
        await Through(server, b, Dungeon);
        await Through(server, alone, Dungeon);
        Assert.Contains("You enter the Grey Dungeon.", a.Heard);
        int copy = On(server, () => a.Session.Copy);
        Assert.NotEqual(0, copy);
        Assert.Equal(copy, On(server, () => b.Session.Copy));
        Assert.NotEqual(copy, On(server, () => alone.Session.Copy));
        await Until(a, () => a.State("gate") == "shut" && a.State("plates") == "0", "no states");

        // the gate holds, and an area counts a player's own story on
        On(server, () => { a.Session.MoveTo(0, 20); return 0; });
        await Pump(a, 1000);
        Assert.True(At(server, a).Z < 12);
        On(server, () => { a.Session.TeleportTo(0, 7.6f); return 0; });
        await Until(a, () => a.State("plates") == "1", "the story did not go on");

        // the lever from afar: he walks there; everybody in this copy sees it, nobody else
        a.Client.Say("/room use lever");
        await Until(a, () => a.State("gate") == "open", "the lever did nothing");
        await Until(b, () => b.State("gate") == "open", "the other does not see the gate");
        await Pump(alone, 500);
        Assert.Equal("shut", alone.State("gate"));
        Assert.Equal("1", b.State("plates")); // a dungeon's story belongs to the copy

        // nobody is shut into the gate
        On(server, () => { b.Session.TeleportTo(0, 12.25f); return 0; });
        a.Client.Say("/room use lever_back");
        await Until(a, () => a.Heard.Contains("Something stands in the way."), "no word about who stands there");
        Assert.Equal("open", a.State("gate"));
        On(server, () => { b.Session.TeleportTo(0, 6.9f); return 0; });

        // enemies: two are there, the third comes when they are beaten
        MonsterDefinition Foe(string id) => context.Data.Monsters.Values.Single(m => m.Scene == Dungeon && m.RoomEnemy?.Id == id);
        Assert.False(On(server, () => context.World.Monster(Foe("guard"), copy).Dead));
        Assert.True(On(server, () => context.World.Monster(Foe("late"), copy).Dead));
        Assert.NotNull(Foe("walker").Patrol);
        (float X, float Z) from = On(server, () => (context.World.Monster(Foe("walker"), copy).X, context.World.Monster(Foe("walker"), copy).Z));
        Assert.True(await a.Client.PumpUntilAsync(() => On(server, () => context.World.Monster(Foe("walker"), copy).Z != from.Z || context.World.Monster(Foe("walker"), copy).X != from.X), TimeSpan.FromSeconds(8)), "the walker does not walk");
        On(server, () => { context.World.Monster(Foe("guard"), copy).Dead = true; return 0; });
        await Pump(a);
        Assert.Equal("held", a.State("hold"));
        On(server, () => { context.World.Monster(Foe("walker"), copy).Dead = true; return 0; });
        await Until(a, () => a.State("hold") == "clear", "beaten, and nothing happens");
        Assert.False(On(server, () => context.World.Monster(Foe("late"), copy).Dead));
        await Until(a, () => a.Client.World.Find(Foe("late").Id) != null, "the third is not shown");
        On(server, () => { context.World.Monster(Foe("late"), copy).Dead = true; return 0; });
        await Pump(a, 2500);
        Assert.True(On(server, () => context.World.Monster(Foe("guard"), copy).Dead), "a beaten enemy came back");

        // the chest: each finds his own, once
        int silver = On(server, () => a.Session.Money);
        On(server, () => { a.Session.TeleportTo(-5, 21); return 0; });
        a.Client.Say("/room use chest");
        await Until(a, () => a.State("chest") == "empty", "the chest stays shut");
        Assert.Equal(silver + 25, On(server, () => a.Session.Money));
        Assert.NotEqual("empty", b.State("chest"));
        a.Client.Say("/room use chest");
        await Pump(a, 700);
        Assert.Equal(silver + 25, On(server, () => a.Session.Money));

        // the ladder and down again
        a.Client.Say("/room use climb_up");
        await Until(a, () => Near(At(server, a), 5, 22), "not on the gallery");
        Assert.Equal(2.5f, On(server, () => a.Session.Height), 1);
        a.Client.Say("/room use climb_down");
        await Until(a, () => Near(At(server, a), 3, 22), "not down again");

        // the other way out
        On(server, () => { a.Session.MoveTo(0, 23); return 0; });
        a.Client.MoveTo(0, 23);
        await Until(a, () => a.Client.World.SceneId == 1018001, "the back exit leads nowhere");

        // death: nobody is stuck, the usual rules
        On(server, () => { b.Session.SetHp(1); return typeof(ClientSession).GetMethod("KnockedOutBy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(b.Session, [Foe("guard")]); });
        await Pump(b, 500);
        Assert.Equal(0, On(server, () => b.Session.Hp));
        On(server, () => b.Session.TeleportBackAfterDefeat());
        await Until(b, () => b.Client.World.SceneId != Dungeon && b.Client.World.SceneId != 0, "still lying there");

        // the copy is forgotten ten minutes after the last one has left; his chest stays empty
        On(server, () => { InstanceDirectory directory = InstanceDirectory.Of(context); InstanceCopy old = directory.Copy(copy)!; directory.Tick(); directory.Age(old, 11); directory.Tick(); return 0; });
        Assert.Null(On(server, () => InstanceDirectory.Of(context).Copy(copy)));
        await Through(server, a, Dungeon);
        await Until(a, () => a.State("gate") == "shut" && a.State("chest") == "empty", "not a new copy");
        Assert.False(On(server, () => context.World.Monster(Foe("guard"), a.Session.Copy).Dead));
        output.WriteLine(string.Join(" | ", a.Heard.TakeLast(12)));
    }

    /// <summary>Who attacks walks straight at his man. Quint's Guard Captain stood behind his table, and a stool stopped everybody who
    /// came from the door 2.7 m short of him. The check tool's places.json still has the old places: move them there before a new .room.</summary>
    [Fact]
    public void Who_is_fought_in_the_stormed_Pay_House_has_free_ground_round_him()
    {
        RoomFile room = RoomFile.Parse(File.ReadAllLines(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "rooms", "payhouse.room")));
        foreach (string gate in new[] { "down", "up" })
        {
            var grid = room.Grid(state => state == "dress" ? "stormed" : state == "gate" ? gate : room.Start(state));
            foreach (RoomEnemy foe in room.Enemies.Where(e => e.Id == "guard_captain" || e.Id.StartsWith("hired_", StringComparison.Ordinal)))
            {
                float reach = foe.Id == "guard_captain" ? 3f : 2.7f;
                for (int i = 0; i < 32; i++)
                {
                    double way = i * Math.PI / 16;
                    Assert.True(grid.LineOfSight(foe.X + (float)Math.Sin(way) * reach, foe.Z + (float)Math.Cos(way) * reach, foe.X, foe.Z), $"{foe.Id}, gate {gate}: something stands {i * 360 / 32} degrees from him");
                }
            }
            RoomEnemy captain = room.Enemies.Single(e => e.Id == "guard_captain");
            foreach (string from in new[] { "tunnel_mouth", "portcullis" })
                Assert.True(grid.LineOfSight(room.Place(from)!.X, room.Place(from)!.Z, captain.X, captain.Z), $"no straight way from {from} to the captain");
        }
    }

    [Fact]
    public void AWatchmanSeesAheadAndNotThroughWalls()
    {
        RoomFile room = RoomFile.Parse(File.ReadAllLines(Path.Combine(Folder, "grey-dungeon.room")).SelectMany(l => l.StartsWith("enemy guard ", StringComparison.Ordinal) ? new[] { l, "sight 6 90 hold=clear" } : [l]));
        Assert.Equal(room.Write(), RoomFile.Parse(room.Write().Split('\n')).Write());
        RoomEnemy guard = room.Enemies.Single(e => e.Id == "guard");
        var grid = room.Grid(state => state == "gate" ? "open" : room.Start(state));
        bool Sees(float x, float z) => guard.Sees(4, 15, 180, x, z, grid);
        Assert.True(Sees(4, 13));
        Assert.True(Sees(2.5f, 13));    // 37 degrees aside
        Assert.False(Sees(1, 14));      // 72 degrees aside
        Assert.False(Sees(4, 18));      // behind him
        Assert.True(Sees(4, 15.8f));    // behind him, but at his elbow
        Assert.False(Sees(4, 10));      // the wall between
        guard.Sight = 20; guard.View = 360;
        Assert.True(Sees(-4, 19));
        Assert.True(guard.Hostile(false, room.Start));
        Assert.False(guard.Hostile(true, state => state == "hold" ? "clear" : room.Start(state)));
        guard.Sight = 0;
        Assert.False(guard.Hostile(true, room.Start));
    }

    [ClientInstallFact]
    public async Task OneCanPassBehindAWatchman()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("rooms"));
        ServerContext context = server.Context;
        using Player a = await JoinAsync(server, "roomsix");
        await Through(server, a, Dungeon);
        int copy = On(server, () => a.Session.Copy);
        MonsterDefinition Foe(string id) => context.Data.Monsters.Values.Single(m => m.Scene == Dungeon && m.RoomEnemy?.Id == id);
        MonsterDefinition guard = Foe("guard");
        ClientSession? Target() => On(server, () => context.World.Monster(guard, copy).Target);
        On(server, () =>
        {
            (guard.RoomEnemy!.Sight, guard.RoomEnemy.View) = (6, 90);
            context.World.Monster(Foe("walker"), copy).Dead = true;
            a.Session.TeleportTo(4, 19);
            return 0;
        });
        await Pump(a, 3500);
        Assert.Null(Target());
        On(server, () => { guard.RoomEnemy!.Calm = RoomWhen.Parse("gate=shut"); a.Session.TeleportTo(4, 12.7f); return 0; });
        await Pump(a, 3500);
        Assert.Null(Target());          // talked round
        On(server, () => { guard.RoomEnemy!.Calm = null; return 0; });
        await Until(a, () => Target() == a.Session, "he does not see who stands before him");
    }

    [ClientInstallFact]
    public async Task WhoIsAttackedLeavesByTheBackExitOnceHeMay()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("rooms"));
        using Player a = await JoinAsync(server, "roomexit");
        await Through(server, a, Dungeon);
        System.Reflection.FieldInfo attacked = typeof(ClientSession).GetField("_attackedAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        void Beaten() => On(server, () => { foreach (MonsterDefinition foe in server.Context.Data.Monsters.Values.Where(m => m.Scene == Dungeon)) server.Context.World.Monster(foe, a.Session.Copy).Dead = true; return 0; });
        Beaten();
        await Until(a, () => a.State("hold") == "clear", "beaten, and nothing happens");
        Beaten(); // the third, who comes now
        On(server, () =>
        {
            a.Session.TeleportTo(0, 19);
            attacked.SetValue(a.Session, GameClock.TickCount64 - (ClientSession.LeaveSceneLockSeconds - 6) * 1000L);
            return 0;
        });
        a.Client.MoveTo(0, 23);
        await Until(a, () => a.Heard.Exists(h => h.StartsWith("You are allowed to leave", StringComparison.Ordinal)), "no word about the wait");
        Assert.Equal(Dungeon, a.Client.World.SceneId);
        // he turns on the sill as in a fight, and is attacked once more: that does not cost him the way out
        a.Client.MoveTo(0.2f, 22.8f);
        On(server, () => { attacked.SetValue(a.Session, GameClock.TickCount64 - (ClientSession.LeaveSceneLockSeconds - 5) * 1000L); return 0; });
        await Pump(a, 1500);
        Assert.Equal(Dungeon, a.Client.World.SceneId);
        // he stays on the sill and is let out without another step
        await Until(a, () => a.Client.World.SceneId == 1018001, "the back exit does not let him out");
    }

    [ClientInstallFact]
    public async Task WhoLogsOutInADungeonComesBackAtItsDoor()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("rooms"));
        using (Player a = await JoinAsync(server, "roomfour"))
        {
            await Through(server, a, Dungeon);
            await Pump(a, 500);
        }
        World world = server.Context.World;
        for (int i = 0; i < 100 && On(server, () => world.Sessions.Any(s => s.InWorld)); i++) await Task.Delay(100);
        using Player again = await JoinAsync(server, "roomfour");
        await Until(again, () => again.Client.World.SceneId == Tavern, "not outside");
        Assert.True(Near(At(server, again), 0, -14, 3), At(server, again).ToString());
    }

    [ClientInstallFact]
    public async Task AHallIsSharedAndItsStoryIsEachPlayersOwn()
    {
        string work = TestFolders.New("rooms");
        await using EmbeddedServer server = await StartAsync(work);
        ServerContext context = server.Context;
        using Player b = await JoinAsync(server, "hallnorth");
        await Through(server, b, Hall);
        using (Player a = await JoinAsync(server, "hallsouth"))
        {
            await Through(server, a, Hall);
            Assert.Equal((0, 0), On(server, () => (a.Session.Copy, b.Session.Copy)));
            await Until(a, () => a.Client.World.Players.Any(p => p.Name.Equals("hallnorth", StringComparison.OrdinalIgnoreCase)), "does not see the other");
            On(server, () => { RoomDirectory.Of(context).SetStory(a.Session, Hall, "plates", "2"); return 0; });
            await Until(a, () => a.State("plates") == "2", "his story did not go on");
            await Pump(b, 500);
            Assert.Equal("0", b.State("plates"));
            On(server, () => { a.Session.TeleportTo(4, 5); return 0; });
        }
        for (int i = 0; i < 100 && On(server, () => context.World.FindPlayer("hallsouth") != null); i++) await Task.Delay(100);
        using (Player again = await JoinAsync(server, "hallsouth"))
        {
            await Until(again, () => again.Client.World.SceneId == Hall && again.State("plates") == "2", "not back in the hall where he was");
            Assert.True(Near(At(server, again), 4, 5, 2), At(server, again).ToString());
            // the exit reaches as far as its radius and no further, also while the gate cuts it off from the larger half
            On(server, () => { again.Session.TeleportTo(4, 1.5f); return 0; });
            await Pump(again, 800);
            Assert.Equal(Hall, On(server, () => again.Session.Scene));
            again.Client.MoveTo(0, 1); // out by walking into the exit
            await Until(again, () => again.Client.World.SceneId == Tavern, "the exit does not lead out");
            await Through(server, again, Hall);
        }
        for (int i = 0; i < 100 && On(server, () => context.World.FindPlayer("hallsouth") != null); i++) await Task.Delay(100);
        // the same character with a client that cannot open rooms
        using Player old = await JoinAsync(server, "hallsouth", rooms: false);
        await Until(old, () => old.Client.World.SceneId == Tavern, "sent into a room it cannot open");
        SceneLink door = SceneLinks.Load(context.Settings).Links.Single(l => l.Scene == Tavern && l.TargetScene == Hall);
        On(server, () => { old.Session.TeleportTo(-2, -14); return old.Session.OnLinkClicked(door.Id); });
        await Until(old, () => old.Heard.Any(t => t.StartsWith("The door is shut.", StringComparison.Ordinal)), "no word at the door");
        Assert.Equal(Tavern, On(server, () => old.Session.Scene));
        On(server, () => { old.Session.Travel(Hall); return 0; }); // even a command does not put him there
        await Pump(old, 800);
        Assert.Equal(Tavern, On(server, () => old.Session.Scene));
        Assert.Null(old.Client.World.Table("Room_States"));

        // the doorkeeper is only for him
        On(server, () => { context.Data.Npcs[790001] = new NpcDefinition { Id = 790001, Scene = Tavern, Model = context.Data.Npcs.Values.First().Model, Name = "Doorkeeper", X = -3, Y = 0.09f, Z = -14, Doorkeeper = true }; return 0; });
        await ToTavern(server, old);
        await Until(old, () => old.Client.World.Find(790001) != null, "no doorkeeper");
        await ToTavern(server, b);
        await Pump(b, 800);
        Assert.Null(b.Client.World.Find(790001));
    }

    [ClientInstallFact]
    public async Task WhoseFilesAreMissingIsPutOutside()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("rooms"));
        using Player a = await JoinAsync(server, "roomfive");
        await Through(server, a, Dungeon);
        a.Client.Say("/room out");
        await Until(a, () => a.Client.World.SceneId == Tavern && a.Heard.Any(t => t.StartsWith("This room could not be loaded.", StringComparison.Ordinal)), "still inside");
        Assert.True(Near(At(server, a), 0, -14, 3), At(server, a).ToString());
        SceneLink door = SceneLinks.Load(server.Context.Settings).Links.Single(l => l.Scene == Tavern && l.TargetScene == Dungeon);
        On(server, () => a.Session.OnLinkClicked(door.Id)); // not in again before the next login
        await Pump(a, 800);
        Assert.Equal(Tavern, On(server, () => a.Session.Scene));
        a.Client.Say("/room out"); // and it is no way out of anywhere else
        await Pump(a, 500);
        Assert.Equal(Tavern, On(server, () => a.Session.Scene));
    }

    /// <summary>Rooms like "The Two Sisters" bring their article along; the log once said "You enter the The Two Sisters."</summary>
    [Theory]
    [InlineData("The Two Sisters", "You enter The Two Sisters.", "Ihr betretet: Die Zwei Schwestern.")]
    [InlineData("Grey Dungeon", "You enter the Grey Dungeon.", "Ihr betretet: Grey Dungeon.")]
    public void ARoomsNameHasOneArticle(string room, string english, string german)
    {
        Assert.Equal(english, InstanceDirectory.EnterText(room));
        var de = Localizer.ForRoot(TestEnvironment.RepositoryRoot, "", new Dictionary<string, string>()).Of("de");
        Assert.Equal(german, de.Translate(english));
    }

    /// <summary>The check tool writes "?" where a room's enemy has no monster yet. Each needs one in rooms.json, or "" when nobody is to stand
    /// there; and nothing may wait for the defeat of somebody who never comes.</summary>
    [Fact]
    public void Every_enemy_of_a_shipped_room_is_a_monster_or_left_out_on_purpose()
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.World.RoomsFolder = "";
        GameData data = GameData.Load(settings);
        var bad = new List<string>();
        int enemies = 0;
        foreach (RoomEntry entry in RoomCatalog.Load(settings).Entries)
        {
            RoomFile room = RoomCatalog.File(entry.Room)!;
            var stands = data.Monsters.InScene(entry.Room).Where(m => m.RoomEnemy != null).Select(m => m.RoomEnemy!.Id).ToHashSet();
            foreach (RoomEnemy enemy in room.Enemies)
            {
                enemies++;
                bool nobody = entry.Monsters.GetValueOrDefault(enemy.Id) is { Length: 0 };
                if (!nobody && !stands.Contains(enemy.Id)) bad.Add($"{entry.Name}: {enemy.Id} has no monster (\"{entry.Monsters.GetValueOrDefault(enemy.Id) ?? enemy.Monster}\")");
            }
            foreach (string known in entry.Monsters.Keys.Where(id => room.Enemies.All(e => e.Id != id))) bad.Add($"{entry.Name}: rooms.json names {known}, the room has no such enemy");
            foreach (RoomTrigger trigger in room.Triggers)
                foreach (string id in trigger.Enemies.Where(id => !stands.Contains(id))) bad.Add($"{entry.Name}: {trigger.Id} waits for the defeat of {id}, who never comes");
        }
        Assert.True(enemies > 0, "no room has enemies");
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    /// <summary>What we ship: no test room or test camp (their numbers are the last hundred of each range) and no people, doors or finds of one.</summary>
    [Fact]
    public void NoTestRoomIsShipped()
    {
        static bool Test(int number) => number is >= 1997900 and <= 1997999 or >= 1998900 and <= 1998999;
        string folder = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "rooms");
        if (!Directory.Exists(folder)) return;
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
        {
            var numbers = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), "199[78]9[0-9][0-9]").Select(m => int.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture));
            Assert.DoesNotContain(numbers, Test);
            Assert.False(Path.GetFileName(file).StartsWith("grey-", StringComparison.OrdinalIgnoreCase), file);
        }
    }
}
