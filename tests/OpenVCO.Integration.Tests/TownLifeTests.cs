using VoyageCentury.Core.Data;
using System.Collections.Concurrent;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// City life (docs/city-life.md): the townsfolk's gossip about real bots and players, the seats read from the scene
/// geometry and their one-sitter rule, and bots spending an evening at the tavern table (at most a few per tavern).
/// </summary>
[Collection("server")]
public sealed class TownLifeTests
{
    private const int IstanbulTavern = 1026004, Athens = 1024001;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public TownLifeTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game")));

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (Context.World.Sync) return Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(string account, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Find(account)!);
    }

    private static async Task<string?> AskAsync(GameClient client, string command, string verb)
    {
        string? reply = null;
        void On(ScriptMessage m) { if (m.Command == verb) reply = m.Text; }
        client.ScriptReceived += On;
        try
        {
            client.Command(command);
            await client.PumpUntilAsync(() => reply != null, Wait);
            return reply;
        }
        finally { client.ScriptReceived -= On; }
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime end = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < end)
        {
            if (condition()) return true;
            await Task.Delay(200);
        }
        return condition();
    }

    [Fact]
    public void Bot_histories_become_hearsay_home_port_first()
    {
        long now = GameClock.UnixSeconds;
        var local = new PopulationBot { Name = "Aldo", HomePort = "Athens" };
        local.Note("sells 20 Silk in Venice: profit 840", now);
        var stranger = new PopulationBot { Name = "Bruno", HomePort = "Lisbon" };
        stranger.Note("hunted 12 x Crab", now);
        List<string> lines = TownLife.FromBots([stranger, local], "Athens", new Random(5));
        foreach (string l in lines) Say(l);
        Assert.Equal(2, lines.Count);
        Assert.Contains("Aldo", lines[0]);
        Assert.Contains("sold 20 silk in Venice", lines[0]);
        Assert.Contains(lines, l => l.Contains("Bruno") && l.Contains("crab"));
    }

    [Fact]
    public void Tavern_board_caps_bots_per_tavern_and_seat_replies_parse()
    {
        TavernBoard.Reset();
        int cap = TavernBoard.Cap(20, peopleAround: 3);
        Assert.Equal(4, cap);
        Assert.Equal(5, TavernBoard.Cap(21, peopleAround: 12));
        Assert.Equal(2, TavernBoard.Cap(10, peopleAround: 0));
        Assert.Equal(3, TavernBoard.Cap(10, peopleAround: 9));
        Assert.True(TavernBoard.TryEnter(7, "a", cap));
        Assert.True(TavernBoard.TryEnter(7, "b", cap));
        Assert.True(TavernBoard.TryEnter(7, "c", cap));
        Assert.True(TavernBoard.TryEnter(7, "e", cap));
        Assert.False(TavernBoard.TryEnter(7, "d", cap));
        Assert.True(TavernBoard.TryEnter(7, "a", cap));
        TavernBoard.Leave(7, "b");
        Assert.True(TavernBoard.TryEnter(7, "d", cap));
        TavernBoard.Reset();
        var seats = TavernBehaviour.ParseSeats("TownSeats 1026004 2 1.5 0.56 -3 900 bench 1.5 -2.4 0 2 0.5 -3 2700 chair 2.6 -3 1");
        Assert.Equal(2, seats.Count);
        Assert.Equal(1, seats[1].Index);
        Assert.Equal(900, seats[0].Heading);
        Assert.True(seats[1].Held);
        Assert.Equal(-2.4f, seats[0].StandZ, 3);
    }

    [ClientInstallFact]
    public async Task Gossip_names_other_players_and_says_where_we_are()
    {
        using GameClient asker = await JoinAsync("towngosa");
        using GameClient famous = await JoinAsync("towngosb");
        OnServer("towngosa", s => { s.EnterScene(Athens); return 0; });
        OnServer("towngosb", s => { s.Character.ShipsSunk = 7; return 0; });
        await asker.PumpUntilAsync(() => asker.World.SceneId == Athens, Wait);
        string? reply = await AskAsync(asker, "TownLife Gossip", "TownGossip");
        Assert.NotNull(reply);
        Say(reply!);
        string[] w = reply!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("city", w[2]);
        Assert.NotEqual("-", w[1]);
        Assert.True(int.Parse(w[3]) > 20, "too few lines");
        Assert.Contains("towngosb", reply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("common", reply);
        Assert.Contains("culture", reply);
        string? watch = await AskAsync(asker, "TownLife Gossip", "TownWatch");
        Assert.Equal(["TownWatch", Athens.ToString(), OnServer("towngosa", s => VoyageCentury.Core.Population.TownLife.WatchOf(s.Context, Athens)).ToString()], watch!.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        // the lines of the drunks, the children, the night watch and the rain (docs/city-life.md "Day and night")
        foreach (string kind in new[] { "drunk", "child", "watch", "rain" }) Assert.Contains(" " + kind + " ", reply);
        // the taverns fill by the town's hour, not the real one
        TavernBehaviour.Clock = null;
        Assert.True(asker.World.SceneProperties.ContainsKey("Hour"), "no hour came with the scene");
        Assert.Equal(Convert.ToInt32(asker.World.SceneProperties["Hour"]), TavernBehaviour.HourOf(asker));
    }

    [ClientInstallFact]
    public void Taverns_named_after_their_city_are_taverns_of_that_culture()
    {
        // Istanbul's and Beijing's taverns carry the city's name, not "Tavern"; the Beijing block is not in the city table
        Assert.Equal("tavern", TownLife.PlaceOf(Context, IstanbulTavern, false));
        Assert.Equal("ottoman", TownLife.CultureOf(Context, IstanbulTavern));
        Assert.Equal("tavern", TownLife.PlaceOf(Context, 1058004, false));
        Assert.Equal("china", TownLife.CultureOf(Context, 1058004));
        Assert.Equal("mediterranean", TownLife.CultureOf(Context, Athens));
    }

    [ClientInstallFact]
    public void Generated_towns_and_taverns_keep_their_ambient_roles_even_without_a_keeper_or_standard_suffix()
    {
        foreach (var scene in VoyageCentury.Core.Data.GeneratedContent.SceneSummaries(Context.Settings).Values)
        {
            if (scene.Kind == "interior" && scene.Name.Contains("Tavern", StringComparison.OrdinalIgnoreCase))
                Assert.Equal("tavern", TownLife.PlaceOf(Context, scene.Id, false));
            // (a city or dock that is no settled town, a beach or a bandit camp, is left to the wild: TownLifeSettledTests)
            if (scene.Kind is "dock" or "city")
                Assert.Equal(TownLife.Settled(Context, scene.Id) ? scene.Kind : "wild", TownLife.PlaceOf(Context, scene.Id, false));
        }
        Assert.Equal("sea", TownLife.PlaceOf(Context, Athens, true));
        Assert.Equal("city", TownLife.PlaceOf(Context, Athens, false));
    }

    [ClientInstallFact]
    public void Table_seats_stand_up_away_from_the_table_and_low_tables_seat_on_the_floor()
    {
        // a sitter at a table gets up behind his bench or chair, not onto the table side
        var atTable = SeatBoard.Of(Context).Seats(IstanbulTavern).Where(s => s.AtTable && s.Kind != "floor").ToList();
        Assert.NotEmpty(atTable);
        var wrong = atTable.Where(s =>
        {
            float a = s.Heading / 10f * MathF.PI / 180f;
            return (s.StandX - s.X) * MathF.Sin(a) + (s.StandZ - s.Z) * MathF.Cos(a) > 0.05f;
        }).ToList();
        Assert.True(wrong.Count * 10 <= atTable.Count, $"{wrong.Count} of {atTable.Count} table seats stand up on the table side: {string.Join(", ", wrong.Take(5))}");

        // the Edo tavern's low tables: places on the floor around them, facing the table
        var floor = SeatBoard.Of(Context).Seats(1056004).Where(s => s.Kind == "floor").ToList();
        Assert.True(floor.Count >= 6, $"only {floor.Count} floor places in the Edo tavern");
        Assert.All(floor, s => Assert.True(s.AtTable && s.Rise == 0f, s.ToString()));

        // the Athens Tavern (a stand-in on the Genoa room, SceneStandIns) has the Genoa room's seats; it is a tavern once the
        // loaded generated set has the room (regenerated content: its keeper stands in it)
        Assert.True(SeatBoard.Of(Context).Seats(1024004).Count >= 20, "no seats in the Athens Tavern");
        if (Context.Data.Npcs.Values.Any(n => n.Scene == 1024004)) Assert.Equal("tavern", TownLife.PlaceOf(Context, 1024004, false));
    }

    [ClientInstallFact]
    public async Task Tavern_seats_hold_one_sitter_and_free_up_when_he_stands()
    {
        using GameClient first = await JoinAsync("townseata");
        using GameClient second = await JoinAsync("townseatb");
        IReadOnlyList<SeatPlace> seats = SeatBoard.Of(Context).Seats(IstanbulTavern);
        Assert.True(seats.Count >= 20, $"only {seats.Count} seats in the Istanbul tavern");
        SeatPlace seat = seats[0];
        foreach (string name in new[] { "townseata", "townseatb" })
            OnServer(name, s => { s.EnterScene(IstanbulTavern, new System.Numerics.Vector3(seat.StandX, 0, seat.StandZ)); return 0; });
        await first.PumpUntilAsync(() => first.World.SceneId == IstanbulTavern, Wait);
        await second.PumpUntilAsync(() => second.World.SceneId == IstanbulTavern, Wait);

        string? list = await AskAsync(first, "TownLife Seats", "TownSeats");
        Assert.NotNull(list);
        Assert.StartsWith("TownSeats " + IstanbulTavern + " " + seats.Count, list);

        first.Command("TownLife Sit 0");
        Assert.True(await WaitAsync(() => { first.Pump(); return OnServer("townseata", s => s.Resting && s.SeatIndex == 0); }, Wait), "the first did not sit");
        (float x, float z) = OnServer("townseata", s => s.Mover!.Now());
        Assert.InRange(MathF.Abs(x - seat.X) + MathF.Abs(z - seat.Z), 0f, 0.05f);
        Assert.Equal(seat.Heading, OnServer("townseata", s => s.Mover!.Heading));

        second.Command("TownLife Sit 0");
        await Task.Delay(800);
        second.Pump();
        Assert.False(OnServer("townseatb", s => s.SeatIndex == 0), "two on one seat");
        string? held = await AskAsync(second, "TownLife Seats", "TownSeats");
        Assert.Equal("1", held!.Split(' ')[3 + 7]);

        // a seat out of reach is refused
        int far = Enumerable.Range(0, seats.Count).First(i => MathF.Abs(seats[i].X - seat.X) + MathF.Abs(seats[i].Z - seat.Z) > 8f);
        second.Command("TownLife Sit " + far);
        await Task.Delay(800);
        Assert.Equal(-1, OnServer("townseatb", s => s.SeatIndex));

        // the first stands up (AskSit again): the seat is free and he stands on its floor point
        first.Command("AskSit");
        Assert.True(await WaitAsync(() => { first.Pump(); return OnServer("townseata", s => !s.Resting && s.SeatIndex == -1); }, Wait), "the first did not stand up");
        (x, z) = OnServer("townseata", s => s.Mover!.Now());
        Assert.InRange(MathF.Abs(x - seat.StandX) + MathF.Abs(z - seat.StandZ), 0f, 0.05f);
        second.Command("TownLife Sit 0");
        Assert.True(await WaitAsync(() => { second.Pump(); return OnServer("townseatb", s => s.Resting && s.SeatIndex == 0); }, Wait), "the freed seat was not taken");
        second.Command("AskSit");
        await Task.Delay(500);
    }

    [ClientInstallFact]
    public async Task Seats_out_of_doors_are_drawn_from_the_list_and_hold_one_sitter_each()
    {
        using GameClient first = await JoinAsync("towncrata");
        using GameClient second = await JoinAsync("towncratb");
        SeatBoard board = SeatBoard.Of(Context);
        PlacedSeat bench = board.Props(Athens).First(p => SeatProps.Of(p.Prop)!.Places.Length == 2);
        IReadOnlyList<SeatPlace> seats = board.Seats(Athens);
        int[] places = SeatProps.Places(bench).Select(p => Enumerable.Range(0, seats.Count).Single(i => MathF.Abs(seats[i].X - p.X) + MathF.Abs(seats[i].Z - p.Z) < 0.01f)).ToArray();
        foreach (string name in new[] { "towncrata", "towncratb" })
            OnServer(name, s => { s.EnterScene(Athens, new System.Numerics.Vector3(seats[places[0]].StandX, bench.Y, seats[places[0]].StandZ)); return 0; });
        await first.PumpUntilAsync(() => first.World.SceneId == Athens, Wait);
        await second.PumpUntilAsync(() => second.World.SceneId == Athens, Wait);

        string? list = await AskAsync(first, "TownLife Props", "TownProps");
        Assert.StartsWith("TownProps " + Athens + " " + board.Props(Athens).Count + " ", list);
        Assert.Contains(" " + bench.Prop + " ", list);

        first.Command("TownLife Sit " + places[0]);
        Assert.True(await WaitAsync(() => { first.Pump(); return OnServer("towncrata", s => s.SeatIndex == places[0]); }, Wait), "nobody sits on the bench");
        second.Command("TownLife Sit " + places[0]);
        await Task.Delay(800);
        Assert.Equal(-1, OnServer("towncratb", s => s.SeatIndex));
        // the other half of the bench is free
        second.Command("TownLife Sit " + places[1]);
        Assert.True(await WaitAsync(() => { second.Pump(); return OnServer("towncratb", s => s.SeatIndex == places[1]); }, Wait), "the other place of the bench was refused");
        first.Command("AskSit");
        second.Command("AskSit");
        await Task.Delay(500);
    }

    [ClientInstallFact]
    public async Task On_a_pier_edge_one_sits_over_the_water_and_gets_up_on_the_pier()
    {
        const int port = 1022002;
        const string account = "pieredge";
        using GameClient player = await JoinAsync(account);
        IReadOnlyList<SeatPlace> seats = SeatBoard.Of(Context).Seats(port);
        SeatPlace edge = seats.First(s => s.Kind.StartsWith("ledge", StringComparison.Ordinal));
        OnServer(account, s => { s.EnterScene(port, new System.Numerics.Vector3(edge.StandX, edge.Y, edge.StandZ)); return 0; });
        await player.PumpUntilAsync(() => player.World.SceneId == port, Wait);
        string? list = await AskAsync(player, "TownLife Seats", "TownSeats");
        Assert.Contains(" " + edge.Kind + " ", list);
        // a bot on its way to the tavern leaves the edges alone
        Assert.DoesNotContain(OpenVCO.Bots.Behaviours.TavernBehaviour.ParseSeats(list!), s => s.Index == edge.Index);

        player.Command("TownLife Sit " + edge.Index);
        Assert.True(await WaitAsync(() => { player.Pump(); return OnServer(account, s => s.Resting && s.SeatIndex == edge.Index); }, Wait), "nobody sits on the edge");
        // walking off half way down: he is on the pier at once and waits there until he is on his feet
        player.MoveTo(edge.StandX, edge.StandZ - 6);
        Assert.True(await WaitAsync(() => { player.Pump(); return OnServer(account, s => !s.Resting && s.SeatIndex == -1); }, Wait));
        await Task.Delay(900);
        var pos = OnServer(account, s => s.Mover!.Now());
        Assert.InRange(MathF.Abs(pos.X - edge.StandX) + MathF.Abs(pos.Z - edge.StandZ), 0, .04f);
        Assert.NotNull(OpenVCO.Formats.Navigation.NavGridCache.Get(Context.Settings.ResourcePath, port));
        Assert.True(OpenVCO.Formats.Navigation.NavGridCache.Get(Context.Settings.ResourcePath, port)!.IsWalkable(pos.X, pos.Z));
        Assert.True(await WaitAsync(() =>
        {
            player.Pump();
            var p = OnServer(account, s => s.Mover!.Now());
            return MathF.Abs(p.X - edge.StandX) + MathF.Abs(p.Z - edge.StandZ + 6) < 1f;
        }, Wait), "he never walked away");
    }

    /// <summary>A teleport on the same map (summoned by a friend, called to the arena) lifts him off his seat and frees it.</summary>
    [ClientInstallFact]
    public async Task Who_is_teleported_off_a_seat_stands_and_can_sit_down_again()
    {
        const int port = 1022002;
        const string account = "seatedfar";
        using GameClient player = await JoinAsync(account);
        SeatPlace edge = SeatBoard.Of(Context).Seats(port).First(s => s.Kind.StartsWith("ledge", StringComparison.Ordinal));
        OnServer(account, s => { s.EnterScene(port, new System.Numerics.Vector3(edge.StandX, edge.Y, edge.StandZ)); return 0; });
        await player.PumpUntilAsync(() => player.World.SceneId == port, Wait);
        for (int round = 0; round < 2; round++)
        {
            player.Command("TownLife Sit " + edge.Index);
            Assert.True(await WaitAsync(() => { player.Pump(); return OnServer(account, s => s.Resting && s.SeatIndex == edge.Index); }, Wait), "not seated, round " + round);
            var at = OnServer(account, s => { s.TeleportTo(edge.StandX, edge.StandZ - 2); return (s.Resting, s.SeatIndex, s.Mover!.Now()); });
            Assert.False(at.Resting);
            Assert.Equal(-1, at.SeatIndex);
            Assert.Equal(edge.StandZ - 2, at.Item3.Z, 2);
        }
    }

    /// <summary>Stray dogs and cats are drawn by the client alone: nothing on the server carries one of their models, so nothing can be
    /// aimed at, hit, tamed or credited.</summary>
    [ClientInstallFact]
    public void No_stray_exists_on_the_server()
    {
        static bool stray(int model) => model is >= 3324128 and <= 3324143;
        Assert.DoesNotContain(Context.Data.Monsters.Values, m => stray(m.Model));
        // the dogs of the overland expeditions belong to somebody and stay on their own maps
        HashSet<int> roads = [.. OverlandBook.For(Context.Settings).Trips.SelectMany(t => t.Stops).Select(s => s.Map)];
        Assert.DoesNotContain(Context.Data.Npcs.Values, n => stray(n.Model) && !roads.Contains(n.Scene));
    }

    /// <summary>The low roofs a parasol is folded under (Headroom): some in the towns with arches and awnings, never most of the ground.</summary>
    [ClientInstallFact]
    public void Low_roofs_are_found_and_leave_most_of_the_streets_open()
    {
        string resource = new OpenVCO.Formats.ResourceLocator(TestEnvironment.ClientPath!).ResourceRoot;
        int withLow = 0;
        foreach (int scene in new[] { Athens, 1026001, 1056001, 1058001, 1021001, 1036001 })
        {
            NavGrid? grid = SceneNavigation.ForLand(resource, scene);
            if (grid == null) { _output.WriteLine(scene + ": no walk patch"); continue; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Headroom? room = Headroom.Get(resource, scene);
            Assert.NotNull(room);
            int walk = 0, low = 0;
            for (int cz = 0; cz < grid.Height; cz++)
                for (int cx = 0; cx < grid.Width; cx++)
                {
                    (float x, float z) = grid.Center(cx, cz);
                    if (!grid.IsWalkable(x, z)) continue;
                    walk++;
                    if (room!.LowNear(x, z, 0.45f)) low++;
                }
            _output.WriteLine($"{scene}: {100.0 * low / walk:F1} % of {walk} cells low, {clock.ElapsedMilliseconds} ms");
            Assert.True(low < walk * 0.35, $"{scene}: {100.0 * low / walk:F0} % of the ground counts as low");
            if (low > 0) withLow++;
        }
        Assert.True(withLow >= 3, $"only {withLow} towns have anything low");
    }

    /// <summary>Wooden steps up a wall or a quay are for walking: the flight in Seville Port gives no seats.</summary>
    [ClientInstallFact]
    public void Steps_of_a_stair_are_no_seats()
    {
        var seville = SeatBoard.Of(Context).Seats(1012002);
        Assert.NotEmpty(seville);
        Assert.DoesNotContain(seville, s => MathF.Abs(s.X - 79.4f) + MathF.Abs(s.Z + 89.2f) < 1.5f);
        // real benches of a town with stairs all over stay
        Assert.Contains(SeatBoard.Of(Context).Seats(1026001), s => s.Kind == "bench");
    }

    [ClientInstallFact]
    public async Task Bench_exit_holds_the_first_step_and_follows_the_latest_click()
    {
        const int port = 1024002;
        const string account = "benchrise";
        using GameClient player = await JoinAsync(account);
        NavGrid grid = OpenVCO.Formats.Navigation.NavGridCache.Get(Context.Settings.ResourcePath, port)!;
        // two places to walk to in a straight line from the open side of the bench
        List<System.Numerics.Vector2> Ways(SeatPlace b)
        {
            var from = new System.Numerics.Vector2(b.StandX, b.StandZ);
            return Enumerable.Range(0, 16).Select(i => new System.Numerics.Vector2(MathF.Sin(i * MathF.PI / 8), MathF.Cos(i * MathF.PI / 8)))
                .Where(d => Enumerable.Range(0, 15).All(k => grid.IsWalkable(from.X + d.X * k * .5f, from.Y + d.Y * k * .5f))).Select(d => from + d * 6f).ToList();
        }
        var bench = SeatBoard.Of(Context).Seats(port).First(s => s.Kind == "bench" && Ways(s).Count >= 2);
        System.Numerics.Vector2 early = Ways(bench)[0], latest = Ways(bench)[^1];
        OnServer(account, s =>
        {
            s.EnterScene(port, new System.Numerics.Vector3(bench.StandX, 0, bench.StandZ));
            return 0;
        });
        await player.PumpUntilAsync(() => player.World.SceneId == port, Wait);
        player.Command($"TownLife Sit {bench.Index}");
        Assert.True(await WaitAsync(() => { player.Pump(); return OnServer(account, s => s.Resting); }, Wait));
        player.MoveTo(early.X, early.Y);
        Assert.True(await WaitAsync(() => { player.Pump(); return OnServer(account, s => !s.Resting); }, Wait));
        player.MoveTo(latest.X, latest.Y);
        await Task.Delay(750);
        var pos = OnServer(account, s => s.Mover!.Now());
        Assert.InRange(MathF.Abs(pos.X - bench.StandX) + MathF.Abs(pos.Z - bench.StandZ), 0, .04f);
        Assert.True(await WaitAsync(() =>
        {
            player.Pump();
            var p = OnServer(account, s => s.Mover!.Now());
            return MathF.Abs(p.X - latest.X) + MathF.Abs(p.Z - latest.Y) < .6f;
        }, Wait), "the latest destination was lost");
    }

    [ClientInstallFact]
    public async Task Bots_sit_at_the_tavern_tables_at_most_the_cap_and_talk()
    {
        var server = _fixture.Server!;
        TavernBoard.Reset();
        SocialBoard.Reset();
        GroupTalk.Reset();
        TavernBehaviour.Clock = () => DateTime.Today.AddHours(20);
        var names = new[] { "Tavera", "Taverb", "Taverc", "Taverd", "Tavere" };
        var runner = new BotRunner(new BotRunnerOptions { ListPort = server.ListPort, ClientPath = TestEnvironment.ClientPath, Atlas = Atlas, Seed = 7 }, _ => new WanderBrain());
        using var stop = new CancellationTokenSource();
        var brains = new List<PersonaBrain>();
        var loops = new List<Task>();
        try
        {
            for (int i = 0; i < names.Length; i++)
            {
                Persona persona = PersonaCatalog.Socialite().Clone(names[i]);
                foreach (string key in persona.Weights.Keys.ToList()) persona.Weights[key] = key is "Defend" or "Rest" ? persona.Weights[key] : 0;
                persona.Weights["Loiter"] = 0;
                persona.Weights["Tavern"] = 1;
                PersonaBrain brain = PersonaBrain.Create(persona);
                TavernBehaviour tavern = brain.Brain.Find<TavernBehaviour>()!;
                tavern.Enabled = false;
                tavern.MinStay = tavern.MaxStay = 120;
                (BotHandle _, Task loop) = runner.StartBot(names[i], brain, stop.Token, 300 + i);
                brains.Add(brain);
                loops.Add(loop);
            }
            Assert.True(await WaitAsync(() => names.All(n => Find(n) != null), TimeSpan.FromSeconds(20)), "the bots did not log in");
            SeatPlace stand = SeatBoard.Of(Context).Seats(IstanbulTavern)[0];
            foreach (string n in names) OnServer(n, s => { s.EnterScene(IstanbulTavern, new System.Numerics.Vector3(stand.StandX, 0, stand.StandZ)); return 0; });
            await Task.Delay(2000);
            foreach (PersonaBrain b in brains) b.Brain.Find<TavernBehaviour>()!.Enabled = true;

            Assert.True(await WaitAsync(() => names.Count(n => OnServer(n, s => s.Resting && s.SeatIndex >= 0)) == 4, TimeSpan.FromSeconds(60)),
                "four bots did not sit down: " + string.Join(", ", names.Select(n => n + " " + OnServer(n, s => s.SeatIndex))));
            await Task.Delay(3000);
            int[] taken = names.Select(n => OnServer(n, s => s.SeatIndex)).Where(i => i >= 0).ToArray();
            Assert.Equal(4, taken.Length);
            Assert.Equal(4, taken.Distinct().Count());
            Assert.Equal(4, TavernBoard.Count(IstanbulTavern));
            Assert.True(await WaitAsync(() => GroupTalk.Told > 0, TimeSpan.FromSeconds(60)), "nobody at the table told a story");
        }
        finally
        {
            stop.Cancel();
            try { await Task.WhenAll(loops); } catch (OperationCanceledException) { }
            TavernBehaviour.Clock = null;
            TavernBoard.Reset();
        }
    }
}
