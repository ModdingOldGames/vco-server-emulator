using System.Numerics;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Loitering bots on real seats (docs/bots.md "Idle life", Sit): a seat before the ground, one bot per seat, half of the seats
/// near a player and the last of a group stay free, up in the rain and for a player who waits, and no bot stuck after a restart.
/// </summary>
[Collection("server")]
public sealed class BotSeatTests
{
    private const int Athens = 1024001, VeniceCity = 1022001, VenicePort = 1022002, Accra = 1039002, Zhigu = 1057002;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotSeatTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private static OutdoorSeats.Place Seat(int index, float x, float z = 0, string kind = "bench", bool held = false)
        => new() { Index = index, X = x, Z = z, StandX = x, StandZ = z + 0.75f, Kind = kind, Held = held };

    private static OutdoorSeats.Person Man(string name, OutdoorSeats.Who who, float x, float z, float? toX = null, float? toZ = null)
        => new(name, who, x, z, toX ?? x, toZ ?? z, toX != null);

    private static OutdoorSeats.Place? Take(string bot, IReadOnlyList<OutdoorSeats.Place> seats, IReadOnlyList<OutdoorSeats.Person>? people = null, bool edges = true, int[]? not = null)
        => OutdoorSeats.Take(bot, 1, seats, people ?? [], 0, 0, edges, 0.5, new Random(5), 60, not);

    [Fact]
    public void No_two_bots_choose_one_seat_and_the_last_of_a_group_stays_free()
    {
        OutdoorSeats.Reset();
        OutdoorSeats.Place[] bench = [Seat(0, 0), Seat(1, 0.7f), Seat(2, 1.4f)];
        var got = new System.Collections.Concurrent.ConcurrentBag<int>();
        Parallel.For(0, 12, i => { if (Take("Bot" + i, bench) is { } s) got.Add(s.Index); });
        Assert.Equal(2, got.Count);
        Assert.Equal(2, got.Distinct().Count());
        // one seat all alone is no group; a bench for two takes one bot
        OutdoorSeats.Reset();
        Assert.NotNull(Take("A", [Seat(0, 0)]));
        Assert.Null(Take("B", [Seat(0, 0)]));
        OutdoorSeats.Reset();
        Assert.NotNull(Take("A", [Seat(0, 0), Seat(1, 0.7f)]));
        Assert.Null(Take("B", [Seat(0, 0), Seat(1, 0.7f)]));
        // given back, it is to be had again
        OutdoorSeats.Release("A");
        Assert.NotNull(Take("B", [Seat(0, 0), Seat(1, 0.7f)]));
        OutdoorSeats.Reset();
    }

    [Fact]
    public void Half_the_seats_near_a_player_stay_free()
    {
        OutdoorSeats.Reset();
        // five single seats 13 m apart (no groups): three of them within 25 m of the player at x = 0
        OutdoorSeats.Place[] seats = [Seat(0, -26), Seat(1, -13), Seat(2, 0), Seat(3, 13), Seat(4, 26)];
        OutdoorSeats.Person[] player = [Man("Anna", OutdoorSeats.Who.Player, 0, 12)];
        int[] got = Enumerable.Range(0, 8).Select(i => Take("Bot" + i, seats, player)).Where(s => s != null).Select(s => s!.Index).ToArray();
        Assert.Equal(3, got.Length);
        Assert.Single(got, i => i is 1 or 2 or 3);
        OutdoorSeats.Reset();
        Assert.Equal(5, Enumerable.Range(0, 8).Count(i => Take("Bot" + i, seats) != null));
        OutdoorSeats.Reset();
    }

    [Fact]
    public void Seats_somebody_has_or_walks_to_and_wet_edges_are_left_alone()
    {
        OutdoorSeats.Reset();
        OutdoorSeats.Place[] one = [Seat(0, 5)];
        Assert.Null(Take("A", [Seat(0, 5, held: true)]));
        Assert.Null(Take("A", one, [Man("Anna", OutdoorSeats.Who.Player, 5, 0)]));
        Assert.Null(Take("A", one, [Man("Guard", OutdoorSeats.Who.Npc, 5, 0.1f)]));
        Assert.Null(Take("A", one, [Man("Anna", OutdoorSeats.Who.Player, 20, 0, 5, 0.75f)]));
        // she only walks past: with a second seat near her, one of the two may go to a bot
        Assert.NotNull(Take("A", [Seat(0, 5), Seat(1, 20, 14)], [Man("Anna", OutdoorSeats.Who.Player, 20, 0, 30, 0)], not: [1]));
        Assert.Null(Take("A", one, [Man("Anna", OutdoorSeats.Who.Player, 20, 0, 30, 0)]));
        OutdoorSeats.Reset();
        Assert.Null(Take("A", [Seat(0, 41)]));
        Assert.Null(Take("A", one, not: [0]));
        Assert.Null(Take("A", [Seat(0, 5, kind: "ledge-r")], edges: false));
        Assert.Null(Take("A", [Seat(0, 5, kind: "wall-c")], edges: false));
        Assert.NotNull(Take("A", [Seat(0, 5, kind: "ledge-r")]));
        OutdoorSeats.Reset();
    }

    [Fact]
    public void The_two_answers_of_the_server_are_joined()
    {
        const string seats = "TownSeats 7 3 1 2 3 900 stool 1.5 3 0 4 5 6 0 bench 4 6.75 1 7 8 9 1800 ledge-l 7 9.9 0";
        List<OutdoorSeats.Place> read = OutdoorSeats.Read(seats, "TownOutdoor 7 2 1 2", 7);
        Assert.Equal([1, 2], read.Select(s => s.Index));
        Assert.True(read[0].Held);
        Assert.True(read[1].Edge && !read[1].Held);
        Assert.Equal((7f, 9.9f, 1800), (read[1].StandX, read[1].StandZ, read[1].Heading));
        Assert.Empty(OutdoorSeats.Read(seats, "TownOutdoor 8 1 0", 7));
        Assert.Empty(OutdoorSeats.Read(seats, "TownOutdoor 7 0", 7));
    }

    /// <summary>Benches the original scenes have themselves: in the list, each once, and one can walk up to them.</summary>
    [ClientInstallFact]
    public void The_scenes_own_benches_are_seats_one_can_walk_to()
    {
        SeatBoard board = SeatBoard.Of(Context);
        foreach ((int scene, int own) in new[] { (VeniceCity, 10), (VenicePort, 6), (Accra, 1), (Zhigu, 12) })
        {
            SeatBoard.AuthoredScene listed = SeatBoard.LoadAuthored(Context.Settings)[scene.ToString()];
            Assert.Equal(own, listed.Add.Count + listed.Real.Count);
            IReadOnlyList<SeatPlace> seats = board.Seats(scene);
            SeatPlace[] outdoor = board.Outdoor(scene).Select(i => seats[i]).ToArray();
            Assert.Equal(own + listed.Props.Sum(p => SeatProps.Of(p.Prop)!.Places.Length) + listed.Ledges.Count, outdoor.Length);
            NavGrid grid = NavGridCache.Get(Context.Settings.ResourcePath, scene)!;
            foreach (SeatPlace s in outdoor)
            {
                Assert.True(grid.IsWalkable(s.StandX, s.StandZ), $"{scene}: no way to seat {s.Index} at ({s.X}, {s.Z})");
                Assert.DoesNotContain(outdoor, o => o != s && MathF.Abs(o.X - s.X) + MathF.Abs(o.Z - s.Z) < 0.35f);
            }
        }
        Assert.Empty(board.Outdoor(1026004)); // a tavern: TavernBehaviour's
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private ClientSession? Find(string name)
    {
        lock (Context.World.Sync) return Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Find(name)!);
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, double seconds)
    {
        DateTime end = GameClock.UtcNow.AddSeconds(seconds);
        while (GameClock.UtcNow < end)
        {
            if (condition()) return true;
            await Task.Delay(150);
        }
        return condition();
    }

    /// <summary>Bots that do nothing but sit, put down beside a seat of a city.</summary>
    private sealed class Sitters : IAsyncDisposable
    {
        public readonly List<LoiterBehaviour> Loiter = [];
        public readonly List<PersonaBrain> Brains = [];
        private readonly CancellationTokenSource _stop = new();
        private readonly List<Task> _loops = [];
        private Action _release = () => { };

        public static async Task<Sitters> StartAsync(BotSeatTests t, string[] names, double seconds, int scene, SeatPlace at)
        {
            SocialBoard.Reset();
            OutdoorSeats.Reset();
            LoiterBehaviour.GroundShare = 0;
            TavernBehaviour.Clock = () => DateTime.Today.AddHours(12);
            lock (t.Context.World.Sync) CityWeather.Of(t.Context).Hold(scene / 1000, "clear");
            var all = new Sitters { _release = () => { lock (t.Context.World.Sync) CityWeather.Of(t.Context).Release(scene / 1000); } };
            var runner = new BotRunner(new BotRunnerOptions { ListPort = t._fixture.Server!.ListPort, ClientPath = TestEnvironment.ClientPath, Atlas = Atlas, Seed = 11 }, _ => new WanderBrain());
            for (int i = 0; i < names.Length; i++)
            {
                Persona persona = PersonaCatalog.Socialite().Clone(names[i]);
                foreach (string key in persona.Weights.Keys.ToList()) persona.Weights[key] = key is "Defend" or "Rest" ? persona.Weights[key] : 0;
                PersonaBrain brain = PersonaBrain.Create(persona);
                LoiterBehaviour loiter = brain.Brain.Find<LoiterBehaviour>()!;
                loiter.Enabled = false;
                loiter.ForceMode = LoiterBehaviour.Mode.Sit;
                loiter.FixedSeconds = seconds;
                (BotHandle _, Task loop) = runner.StartBot(names[i], brain, all._stop.Token, 500 + i, c => c.Memory[LoiterBehaviour.DueKey] = 0.0);
                all.Loiter.Add(loiter);
                all.Brains.Add(brain);
                all._loops.Add(loop);
            }
            Assert.True(await WaitAsync(() => names.All(n => t.Find(n) != null), 30), "the bots did not log in");
            foreach (string n in names) t.OnServer(n, s => { s.EnterScene(scene, new Vector3(at.StandX, at.Y, at.StandZ)); return 0; });
            await Task.Delay(2000);
            foreach (LoiterBehaviour l in all.Loiter) l.Enabled = true;
            return all;
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            try { await Task.WhenAll(_loops).WaitAsync(TimeSpan.FromSeconds(10)); } catch (Exception e) when (e is OperationCanceledException or TimeoutException) { }
            LoiterBehaviour.GroundShare = 0.17;
            TavernBehaviour.Clock = null;
            _release();
            SocialBoard.Reset();
            OutdoorSeats.Reset();
        }
    }

    private SeatPlace BenchOfAthens()
    {
        SeatBoard board = SeatBoard.Of(Context);
        PlacedSeat bench = board.Props(Athens).First(p => SeatProps.Of(p.Prop)!.Places.Length == 2);
        SeatPlace place = SeatProps.Places(bench).First();
        return board.Seats(Athens).Single(s => MathF.Abs(s.X - place.X) + MathF.Abs(s.Z - place.Z) < 0.01f);
    }

    /// <summary>The seat of Venice with the most seats within a bot's reach.</summary>
    private SeatPlace SeatOfVenice()
    {
        SeatBoard board = SeatBoard.Of(Context);
        SeatPlace[] all = board.Outdoor(VeniceCity).Select(i => board.Seats(VeniceCity)[i]).ToArray();
        return all.OrderByDescending(s => all.Count(o => Vector2.Distance(new Vector2(s.X, s.Z), new Vector2(o.X, o.Z)) < 30)).First();
    }

    [ClientInstallFact]
    public async Task Loitering_bots_take_real_seats_one_each_and_get_up_at_the_end()
    {
        string[] names = ["Benca", "Bencb", "Bencc"];
        await using Sitters bots = await Sitters.StartAsync(this, names, 25, VeniceCity, SeatOfVenice());
        SeatBoard board = SeatBoard.Of(Context);
        var used = new Dictionary<string, int>();
        bool twice = false;
        Assert.True(await WaitAsync(() =>
        {
            int[] now = names.Select(n => OnServer(n, s => s.SeatIndex)).ToArray();
            for (int i = 0; i < now.Length; i++) if (now[i] >= 0) used[names[i]] = now[i];
            twice |= now.Where(i => i >= 0).GroupBy(i => i).Any(g => g.Count() > 1);
            return used.Count == names.Length;
        }, 90), "seated: " + string.Join(", ", used) + "; " + string.Join(" | ", bots.Brains.Select(b => string.Join(" / ", b.Brain.History.TakeLast(3)))));
        Assert.False(twice);
        Assert.All(used.Values, i => Assert.Contains(i, board.Outdoor(VeniceCity)));
        foreach (LoiterBehaviour l in bots.Loiter) l.Enabled = false;
        Assert.True(await WaitAsync(() => names.All(n => OnServer(n, s => !s.Resting && s.SeatIndex < 0)), 60), "a bot stayed on its seat");
        await Task.Delay(2500);
        NavGrid grid = NavGridCache.Get(Context.Settings.ResourcePath, VeniceCity)!;
        foreach (string n in names)
        {
            (float x, float z) = OnServer(n, s => s.Mover!.Now());
            Assert.True(grid.IsWalkable(x, z), $"{n} stands off the ground at ({x}, {z})");
        }
        Assert.All(used, u => Assert.Null(board.Holder(VeniceCity, u.Value)));
    }

    [ClientInstallFact]
    public async Task A_bot_gives_its_seat_to_a_player_who_waits()
    {
        await using Sitters bots = await Sitters.StartAsync(this, ["Bencd"], 300, Athens, BenchOfAthens());
        Assert.True(await WaitAsync(() => bots.Loiter[0].Seat >= 0, 60), "not seated");
        int seat = bots.Loiter[0].Seat;
        SeatPlace place = SeatBoard.Of(Context).Seats(Athens)[seat];
        using var player = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "benchwait", Password = "secret" });
        await player.JoinAsync("benchwait");
        Assert.True(await player.PumpUntilAsync(() => player.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        OnServer("benchwait", s => { s.EnterScene(Athens, new Vector3(place.StandX, place.Y, place.StandZ)); return 0; });
        // not at once ...
        await player.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        Assert.Equal(seat, OnServer("Bencd", s => s.SeatIndex));
        // ... but after some seconds, and the seat is his
        Assert.True(await WaitAsync(() => { player.Pump(); return OnServer("Bencd", s => s.SeatIndex < 0); }, 25), "the bot keeps its seat");
        player.Command("TownLife Sit " + seat);
        Assert.True(await WaitAsync(() => { player.Pump(); return OnServer("benchwait", s => s.SeatIndex == seat); }, 10), "the player cannot sit down");
        player.Disconnect();
    }

    [ClientInstallFact]
    public async Task Rain_drives_the_bots_off_their_seats()
    {
        // not Athens: under the holiday snow it stays dry
        await using Sitters bots = await Sitters.StartAsync(this, ["Bence"], 300, VeniceCity, SeatOfVenice());
        Assert.True(await WaitAsync(() => bots.Loiter[0].Seat >= 0, 60), "not seated");
        lock (Context.World.Sync)
        {
            CityWeather.Of(Context).Hold(VeniceCity / 1000, "heavy");
            CityWeather.Of(Context).Tell(Context.World, VeniceCity / 1000);
        }
        Assert.True(await WaitAsync(() => OnServer("Bence", s => !s.Resting && s.SeatIndex < 0), 25), "it sits in the rain");
        await Task.Delay(8000);
        Assert.False(OnServer("Bence", s => s.Resting), "it sat down again in the rain");
    }

    /// <summary>Logged off (or the server stopped) while seated on a bench or over the water: he is back on firm ground and can walk.</summary>
    [ClientInstallTheory]
    [InlineData("bench")]
    [InlineData("ledge")]
    public async Task Who_leaves_the_game_seated_comes_back_on_his_feet(string kind)
    {
        string account = "seatsave" + kind[0];
        SeatPlace seat = SeatBoard.Of(Context).Seats(VenicePort).First(s => s.Kind.StartsWith(kind, StringComparison.Ordinal) && SeatBoard.Of(Context).Outdoor(VenicePort).Contains(s.Index));
        for (int round = 0; round < 2; round++)
        {
            using var player = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
            await player.JoinAsync(account);
            Assert.True(await player.PumpUntilAsync(() => player.World.Self.MoveCount > 0 && Find(account) != null, TimeSpan.FromSeconds(10)));
            if (round == 0)
            {
                OnServer(account, s => { s.EnterScene(VenicePort, new Vector3(seat.StandX, seat.Y, seat.StandZ)); return 0; });
                await player.PumpUntilAsync(() => player.World.SceneId == VenicePort, TimeSpan.FromSeconds(10));
                player.Command("TownLife Sit " + seat.Index);
                Assert.True(await WaitAsync(() => { player.Pump(); return OnServer(account, s => s.SeatIndex == seat.Index); }, 10), "not seated");
                player.Disconnect();
                Assert.True(await WaitAsync(() => Find(account) == null, 40), "still there");
                continue;
            }
            Assert.False(OnServer(account, s => s.Resting));
            (float x, float z) = OnServer(account, s => s.Mover!.Now());
            Assert.InRange(MathF.Abs(x - seat.StandX) + MathF.Abs(z - seat.StandZ), 0, 0.5f);
            Assert.True(NavGridCache.Get(Context.Settings.ResourcePath, VenicePort)!.IsWalkable(x, z));
            player.Disconnect();
        }
    }
}
