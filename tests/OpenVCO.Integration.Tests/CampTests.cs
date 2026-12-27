using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Camps of the project's own on 0.70 maps (docs/models.md section 12): plain grey ones at the three measured spots (TestRooms, made
/// with the client's "ItemModelCheck testcamps" and "room --out"; never in the shipped data).
/// </summary>
[Collection("server")]
public sealed class CampTests(ITestOutputHelper output)
{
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

    private static T On<T>(EmbeddedServer server, Func<T> action) { lock (server.Context.World.Sync) return action(); }

    private static async Task Until(Player player, Func<bool> done, string what)
        => Assert.True(await player.Client.PumpUntilAsync(done, Wait), $"{what}; scene {player.Client.World.SceneId}, heard: {string.Join(" | ", player.Heard.TakeLast(6))}");

    private static async Task Pump(Player player, int ms = 1500) => await player.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static (float X, float Z) At(EmbeddedServer server, Player player) => On(server, () => player.Session.Mover!.Now());

    private static bool Near((float X, float Z) at, float x, float z, float within = 1.2f) => MathF.Abs(at.X - x) + MathF.Abs(at.Z - z) <= within;

    private static async Task To(EmbeddedServer server, Player player, RoomFile camp, string place)
    {
        RoomPlace at = camp.Place(place)!;
        On(server, () => { player.Session.Travel(camp.Map, new System.Numerics.Vector3(at.X, at.Y, at.Z)); return 0; });
        await Until(player, () => player.Client.World.SceneId == camp.Map && On(server, () => player.Session.InWorld && player.Session.Scene == camp.Map), "not on the map");
    }

    /// <summary>A step through the side of the tent: from outside to inside.</summary>
    private static ((float X, float Z) Out, (float X, float Z) In) ThroughTheTent(RoomFile camp)
    {
        RoomBlock[] walls = camp.Blocks.Where(b => b.Piece == "tent").ToArray();
        RoomBlock side = walls[0];
        (float x, float z) = (walls.Take(2).Average(w => w.X), walls.Take(2).Average(w => w.Z));
        return ((side.X + (side.X - x), side.Z + (side.Z - z)), (x, z));
    }

    [ClientInstallTheory]
    [InlineData("istanbul")]
    [InlineData("alexandria")]
    [InlineData("corsica")]
    public void ACampIsSolidAndCutsNoWay(string name)
    {
        RoomFile camp = RoomFile.Parse(File.ReadAllLines(Path.Combine(Folder, $"grey-{name}-camp.room")));
        Assert.Equal(camp.Write(), RoomFile.Parse(camp.Write().Split('\n')).Write());
        string resource = Path.Combine(TestEnvironment.ClientPath!, "resource");
        NavGrid raw = NavGridCache.Get(resource, camp.Map, camps: false)!;
        Camps.Add(camp);
        Assert.Same(Camps.Close(raw), Camps.Close(raw));
        // this camp alone: a camp of the stories may stand on the same spot
        NavGrid grid = Camps.Close(raw, [camp]);
        Assert.Equal((raw.Width, raw.Height, raw.CellSize), (grid.Width, grid.Height, grid.CellSize));

        var (outside, inside) = ThroughTheTent(camp);
        Assert.True(raw.LineOfSight(outside.X, outside.Z, inside.X, inside.Z));
        Assert.False(grid.LineOfSight(outside.X, outside.Z, inside.X, inside.Z));
        (float X, float Z) stop = grid.ClipToOpen(outside.X, outside.Z, inside.X, inside.Z);
        Assert.True(camp.Blocks.All(b => b.Distance(stop.X, stop.Z) > 0));
        // round to the open front
        List<(float X, float Z)> way = grid.FindPath(outside.X, outside.Z, inside.X, inside.Z)!;
        Assert.True(way.Count > 1);
        (float X, float Z) from = outside;
        foreach ((float X, float Z) to in way) { Assert.True(grid.LineOfSight(from.X, from.Z, to.X, to.Z)); from = to; }
        Assert.True(MathF.Abs(from.X - inside.X) + MathF.Abs(from.Z - inside.Z) < 0.01f);

        // every block, and nothing far from one
        foreach (RoomBlock block in camp.Blocks) Assert.False(grid.IsWalkable(block.X, block.Z));
        var random = new Random(7);
        for (int i = 0; i < 4000; i++)
        {
            float x = camp.MapX + (float)(random.NextDouble() * 2 - 1) * (camp.Radius + 5), z = camp.MapZ + (float)(random.NextDouble() * 2 - 1) * (camp.Radius + 5);
            if (camp.Blocks.All(b => b.Distance(x, z) > RoomFile.Shoulder + 0.4f)) Assert.Equal(raw.IsWalkable(x, z), grid.IsWalkable(x, z));
        }
        // who gets somewhere without the camp gets there with it
        for (int i = 0; i < 60; i++)
        {
            (float X, float Z) P(float reach) => (camp.MapX + (float)(random.NextDouble() * 2 - 1) * reach, camp.MapZ + (float)(random.NextDouble() * 2 - 1) * reach);
            var (a, b) = (P(80), P(i % 2 == 0 ? camp.Radius : 80));
            if (!grid.IsWalkable(a.X, a.Z) || !grid.IsWalkable(b.X, b.Z)) continue;
            Assert.Equal(raw.FindPath(a.X, a.Z, b.X, b.Z) != null, grid.FindPath(a.X, a.Z, b.X, b.Z) != null);
        }
    }

    [ClientInstallTheory]
    [InlineData("istanbul", "Istanbul")]
    [InlineData("alexandria", "Alexandria")]
    [InlineData("corsica", "Corsica")]
    public async Task ACampOnAMapIsLivedIn(string name, string title)
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("camps"));
        ServerContext context = server.Context;
        string own = "grey-" + name;
        RoomFile camp = Camps.All.Single(c => c.Name == own);
        NpcDefinition Person(string who) => context.Data.Npcs.Values.Single(n => n.Name == $"Grey {who} of {title}");
        NpcDefinition keeper = Person("Keeper"), porter = Person("Porter");
        Assert.Equal((camp.Map, camp.Place("keeper")!.X), (keeper.Scene, keeper.X));

        using Player old = await JoinAsync(server, "campold", rooms: false), other = await JoinAsync(server, "campother");
        Player a = await JoinAsync(server, "campnew");
        foreach (Player p in new[] { a, old, other }) await To(server, p, camp, "quest");
        // people and states: who has an older client sees the people and hears nothing of the camp
        await Until(a, () => a.State(own) == "here" && a.State(own + "/loads") == "0" && a.Client.World.Find(keeper.Id) != null, "no camp");
        await Until(old, () => old.Client.World.Find(keeper.Id) != null, "no keeper for the older client");
        Assert.Null(old.Client.World.Table("Room_States"));
        Assert.Null(a.Client.World.Find(porter.Id));

        // solid for him who sees it, for bots and monsters; not for him who does not
        var (outside, inside) = ThroughTheTent(camp);
        Assert.False(On(server, () => a.Session.MovementGrid!.LineOfSight(outside.X, outside.Z, inside.X, inside.Z)));
        Assert.True(On(server, () => old.Session.MovementGrid!.LineOfSight(outside.X, outside.Z, inside.X, inside.Z)));
        Assert.False(NavGridCache.Get(context.Settings.ResourcePath, camp.Map)!.LineOfSight(outside.X, outside.Z, inside.X, inside.Z));
        Assert.False(MonsterGround.Of(context.Settings, camp.Map)!.Grid.LineOfSight(outside.X, outside.Z, inside.X, inside.Z));
        Assert.True(Camps.Inside(camp.Map, inside.X, inside.Z));

        // the task
        int silver = On(server, () => a.Session.Money);
        a.Client.Say($"/room use {own}/load"); // not before the chest
        await Pump(a, 500);
        Assert.Equal("0", a.State(own + "/loads"));
        a.Client.Say($"/room use {own}/chest");
        await Until(a, () => a.State(own + "/chest") == "empty", "the chest stays shut");
        Assert.Equal(silver + 15, On(server, () => a.Session.Money));
        a.Client.Say($"/room use {own}/load");
        await Until(a, () => a.State(own + "/loads") == "1" && a.Client.World.Find(porter.Id) != null, "no load, or nobody comes");
        await Pump(other, 500);
        Assert.Equal("0", other.State(own + "/loads"));
        Assert.Null(other.Client.World.Find(porter.Id));

        // the fire is everybody's
        a.Client.Say($"/room use {own}/douse");
        await Until(other, () => other.State(own + "/fire") == "cold", "the fire burns on");

        // his own things are there again after a login, on the spot
        a.Dispose();
        for (int i = 0; i < 100 && On(server, () => context.World.FindPlayer("campnew") != null); i++) await Task.Delay(100);
        using Player again = await JoinAsync(server, "campnew");
        await Until(again, () => again.Client.World.SceneId == camp.Map && again.State(own + "/loads") == "1" && again.State(own + "/chest") == "empty" && again.Client.World.Find(porter.Id) != null, "forgotten");
        again.Client.Say($"/roomstate {own}/loads 0");
        await Until(again, () => again.State(own + "/loads") == "0" && again.Client.World.Find(porter.Id) == null, "he does not go");
        // a client whose files are damaged: nothing unseen stands in his way
        again.Client.Say("/room nocamps");
        await Until(again, () => On(server, () => again.Session.MovementGrid!.LineOfSight(outside.X, outside.Z, inside.X, inside.Z)), "still walled in");
    }
}
