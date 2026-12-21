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
        Assert.Equal(3, cap);
        Assert.Equal(4, TavernBoard.Cap(21, peopleAround: 12));
        Assert.Equal(2, TavernBoard.Cap(10, peopleAround: 0));
        Assert.Equal(3, TavernBoard.Cap(10, peopleAround: 9));
        Assert.True(TavernBoard.TryEnter(7, "a", cap));
        Assert.True(TavernBoard.TryEnter(7, "b", cap));
        Assert.True(TavernBoard.TryEnter(7, "c", cap));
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
    public async Task Bench_exit_holds_the_first_step_and_follows_the_latest_click()
    {
        const int port = 1024002;
        const string account = "benchrise";
        using GameClient player = await JoinAsync(account);
        var bench = SeatBoard.Of(Context).Seats(port).First(s => s.Kind == "bench");
        OnServer(account, s =>
        {
            s.EnterScene(port, new System.Numerics.Vector3(bench.StandX, 0, bench.StandZ));
            return 0;
        });
        await player.PumpUntilAsync(() => player.World.SceneId == port, Wait);
        player.Command($"TownLife Sit {bench.Index}");
        Assert.True(await WaitAsync(() => { player.Pump(); return OnServer(account, s => s.Resting); }, Wait));
        player.MoveTo(18, -56);
        Assert.True(await WaitAsync(() => { player.Pump(); return OnServer(account, s => !s.Resting); }, Wait));
        player.MoveTo(26, -57);
        await Task.Delay(750);
        var pos = OnServer(account, s => s.Mover!.Now());
        Assert.InRange(MathF.Abs(pos.X - bench.StandX) + MathF.Abs(pos.Z - bench.StandZ), 0, .04f);
        Assert.True(await WaitAsync(() =>
        {
            player.Pump();
            var p = OnServer(account, s => s.Mover!.Now());
            return MathF.Abs(p.X - 26) + MathF.Abs(p.Z + 57) < .6f;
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
        var names = new[] { "Tavera", "Taverb", "Taverc", "Taverd" };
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

            Assert.True(await WaitAsync(() => names.Count(n => OnServer(n, s => s.Resting && s.SeatIndex >= 0)) == 3, TimeSpan.FromSeconds(60)),
                "three bots did not sit down: " + string.Join(", ", names.Select(n => n + " " + OnServer(n, s => s.SeatIndex))));
            await Task.Delay(3000);
            int[] taken = names.Select(n => OnServer(n, s => s.SeatIndex)).Where(i => i >= 0).ToArray();
            Assert.Equal(3, taken.Length);
            Assert.Equal(3, taken.Distinct().Count());
            Assert.Equal(3, TavernBoard.Count(IstanbulTavern));
            Assert.True(await WaitAsync(() => GroupTalk.Told > 0, TimeSpan.FromSeconds(60)), "nobody at the table told a story");
        }
        finally
        {
            stop.Cancel();
            try { await Task.WhenAll(loops); } catch (OperationCanceledException) { }
            TavernBehaviour.Clock = () => GameClock.Now;
            TavernBoard.Reset();
        }
    }
}
