using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>When a trade route with quests has sailed a round and when it ends (Codex, 2026-12-30: it stopped in Venice with the oranges
/// aboard, and sailed there once more with nothing left to do). Giver and market are both in Athens here, so nobody has to sail.</summary>
[Collection("server")]
public sealed class RouteRoundsTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Athens = 1024, City = 1024001;
    /// <summary>5 crates; 12 crates, more than a new captain's ship holds, from level 5; 20 crates, once a day.</summary>
    private const int Once = 95, Large = 72401, Daily = 828;
    private const string DoneLine = "Route done: its quests are completed and cannot be taken again now.";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private T On<T>(string name, Func<ClientSession, T> read)
    {
        lock (World.Sync) return read(World.Sessions.Single(s => s.Name == name));
    }

    private QuestDefinition Quest(int id) => QuestBook.For(fixture.Server!.Context.Settings).Quests.First(q => q.Id == id);

    private async Task<GameClient> JoinAsync(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/money 200000");
        client.Say("/go " + City);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == City && client.World.Self.MoveCount > 0, Wait), "not in Athens");
        On(name, s =>
        {
            s.SetVocationLevel(45);
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_TRADE", Level = 12 }); // buys goods of any level
            s.SendQuestState();
            return true;
        });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        return client;
    }

    private PlayerAutopilot Pilot(GameClient client)
    {
        var pilot = new PlayerAutopilot(client, LazyAtlas.Value, TestEnvironment.ClientPath, Say, seed: 7);
        pilot.Route.ProvisionDays = 0;
        return pilot;
    }

    private static TradeRoute Route(int rounds, params RouteOrder[][] stops)
    {
        var route = new TradeRoute { Name = "rounds", Rounds = rounds, RepairBelow = 0, SilverReserve = 0 };
        for (int i = 0; i < stops.Length; i++) route.Stops.Add(new RouteStop { Port = Athens, Name = "stop " + (i + 1), Orders = [.. stops[i]] });
        return route;
    }

    private static RouteOrder Take(int quest) => new() { Kind = OrderKind.AcceptQuest, QuestId = quest };
    private static RouteOrder HandIn(int quest) => new() { Kind = OrderKind.DeliverQuest, QuestId = quest };
    private static RouteOrder Fetch(int quest, int amount = 0) => new() { Kind = OrderKind.BuyForQuest, QuestId = quest, Amount = amount };

    private async Task<string> SailAsync(GameClient client, PlayerAutopilot pilot, Func<bool>? until = null, double gameSeconds = 900)
    {
        using ClockGear gear = new(10, () => pilot.Context.See.IsMoving);
        long deadline = GameClock.TickCount64 + (long)(gameSeconds * 1000);
        while (pilot.Mode != AutopilotMode.Off && GameClock.TickCount64 < deadline)
        {
            client.Pump();
            pilot.Tick();
            if (until?.Invoke() == true) break;
            gear.Shift();
            await GameClock.Delay(100);
        }
        string told = $"{pilot.Mode}, stop {pilot.Route.StopIndex + 1}, rounds {pilot.Route.RoundsDone}: {pilot.Status} / {pilot.LastEnd}\n" + string.Join("\n", pilot.Route.Journal);
        Say(told);
        return told;
    }

    private bool Completed(string name, int quest) => On(name, s => s.QuestCompleted(quest) && !s.QuestActive(quest));

    [ClientInstallFact]
    public async Task One_round_ends_where_the_goods_are_handed_in()
    {
        const string name = "itroundone";
        using GameClient client = await JoinAsync(name);
        Assert.True(On(name, s => s.QuestAvailable(Quest(Once))));
        using PlayerAutopilot pilot = Pilot(client);
        Assert.True(pilot.StartRoute(Route(1, [HandIn(Once), Take(Once)], [Fetch(Once)])), pilot.LastEnd);
        // on the way back the window shows the status and the last line of the journal: that the round ends at the hand-in
        int read = 0;
        string told = await SailAsync(client, pilot, () =>
        {
            if (pilot.Status.Contains("handing in ", StringComparison.Ordinal) && pilot.Route.Journal[^1] == "the round ends when the goods for its quests are handed in") read++;
            return false;
        });
        Assert.True(Completed(name, Once), told);
        Assert.True(read >= 5, $"the reminder stood there for {read} looks\n{told}");
        Assert.Equal(0, On(name, s => s.Owned(Quest(Once).Item)));
        Assert.StartsWith("Route done", pilot.LastEnd);
        Assert.Equal((1, 0), (pilot.Route.RoundsDone, pilot.Route.StopIndex));
    }

    /// <summary>With rounds left, or none set, he does not go to the market again, and buys no provisions for a voyage that does not follow.</summary>
    [ClientInstallTheory]
    [InlineData(3)]
    [InlineData(0)]
    public async Task With_its_quests_done_the_route_ends_at_once_and_says_why(int rounds)
    {
        string name = "itrounddone" + rounds;
        using GameClient client = await JoinAsync(name);
        using PlayerAutopilot pilot = Pilot(client);
        pilot.Route.ProvisionDays = 1;
        Assert.True(pilot.StartRoute(Route(rounds, [HandIn(Once), Take(Once)], [Fetch(Once)])), pilot.LastEnd);
        string item = Quest(Once).Item;
        // at the market, provisions bought there too: from now on nothing is needed
        bool eaten = false;
        string told = await SailAsync(client, pilot, () =>
        {
            if (!eaten && pilot.Route.StopIndex == 0 && pilot.Route.Journal.Any(line => line.StartsWith("buying ", StringComparison.Ordinal)))
            {
                On(name, s => { s.TakeOwned(TradeRouteBehaviour.ProvisionItem, 100_000, "(test)"); return true; });
                eaten = true;
            }
            return false;
        });
        Assert.True(eaten && Completed(name, Once), told);
        Assert.Equal(DoneLine, pilot.LastEnd);
        Assert.Equal((1, 0), (pilot.Route.RoundsDone, pilot.Route.StopIndex));
        Assert.Single(pilot.Route.Journal, line => line.StartsWith("buying ", StringComparison.Ordinal) && line.Contains(item));
        Assert.Equal(0, On(name, s => s.Owned(TradeRouteBehaviour.ProvisionItem)));
    }

    /// <summary>A quest for more than the hold carries: every round takes a load there, none stays aboard.</summary>
    [ClientInstallTheory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    public async Task Every_round_of_a_quest_in_several_trips_hands_its_load_in(int rounds, int delivered)
    {
        string name = "itroundpart" + rounds;
        using GameClient client = await JoinAsync(name);
        using PlayerAutopilot pilot = Pilot(client);
        Assert.True(pilot.StartRoute(Route(rounds, [HandIn(Large), Take(Large)], [Fetch(Large, 5)])), pilot.LastEnd);
        string told = await SailAsync(client, pilot);
        Assert.True(delivered == On(name, s => s.Character.Quests.Single(p => p.Id == Large).Delivered), told);
        Assert.Equal(0, On(name, s => s.Owned(Quest(Large).Item)));
        Assert.StartsWith($"Route done: {rounds} round(s)", pilot.LastEnd);
        Assert.Equal(rounds, pilot.Route.RoundsDone);
    }

    /// <summary>The market comes before the giver, and a third stop after him: he fetches the goods on the next way round.</summary>
    [ClientInstallFact]
    public async Task A_quest_given_and_handed_in_at_a_stop_in_the_middle_is_finished()
    {
        const string name = "itroundmiddle";
        using GameClient client = await JoinAsync(name);
        using PlayerAutopilot pilot = Pilot(client);
        Assert.True(pilot.StartRoute(Route(1, [Fetch(Once)], [HandIn(Once), Take(Once)], [])), pilot.LastEnd);
        string told = await SailAsync(client, pilot);
        Assert.True(Completed(name, Once), told);
        Assert.Equal(0, On(name, s => s.Owned(Quest(Once).Item)));
        Assert.Equal((1, 1), (pilot.Route.RoundsDone, pilot.Route.StopIndex));
    }

    /// <summary>After a restart of the game the route begins at its first stop: what is aboard is handed in there.</summary>
    [ClientInstallFact]
    public async Task Started_anew_with_the_goods_aboard_the_route_hands_them_in_and_ends()
    {
        const string name = "itroundanew";
        using GameClient client = await JoinAsync(name);
        string item = Quest(Once).Item;
        On(name, s => { s.StartQuest(Quest(Once)); return s.GiveItem(item, Quest(Once).Count); });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        using PlayerAutopilot pilot = Pilot(client);
        Assert.True(pilot.StartRoute(Route(2, [HandIn(Once), Take(Once)], [Fetch(Once)])), pilot.LastEnd);
        string told = await SailAsync(client, pilot);
        Assert.True(Completed(name, Once), told);
        Assert.Equal(DoneLine, pilot.LastEnd);
        Assert.DoesNotContain(pilot.Route.Journal, line => line.StartsWith("buying ", StringComparison.Ordinal));
    }

    /// <summary>Stopped with the goods aboard and resumed (the window's Resume): the rounds done count on, and the goods are handed in.</summary>
    [ClientInstallFact]
    public async Task A_stopped_route_goes_on_with_its_rounds()
    {
        const string name = "itroundresume";
        using GameClient client = await JoinAsync(name);
        string item = Quest(Large).Item;
        using PlayerAutopilot pilot = Pilot(client);
        TradeRoute route = Route(2, [HandIn(Large), Take(Large)], [Fetch(Large, 5)]);
        Assert.True(pilot.StartRoute(route), pilot.LastEnd);
        await SailAsync(client, pilot, () => pilot.Route.RoundsDone == 1 && On(name, s => s.Owned(item)) == 5);
        Assert.Equal((AutopilotMode.TradeRoute, 1), (pilot.Mode, pilot.Route.RoundsDone));
        pilot.Stop("Route stopped");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.True(pilot.StartRoute(route, pilot.Route.StopIndex, goOn: true), pilot.LastEnd);
        string told = await SailAsync(client, pilot);
        Assert.StartsWith("Route done: 2 round(s)", pilot.LastEnd);
        // on Resume he visits the market once more: the 2 that were missing
        Assert.True(Completed(name, Large), told);
        Assert.Equal(0, On(name, s => s.Owned(item)));
        // a finished route begins anew
        Assert.True(pilot.StartRoute(route, 0, goOn: true), pilot.LastEnd);
        Assert.Equal(0, pilot.Route.RoundsDone);
        pilot.Stop();
    }

    /// <summary>Goods to trade are no quest: such a route ends after its last stop, as before.</summary>
    [ClientInstallFact]
    public async Task A_route_without_quests_ends_after_its_last_stop_as_before()
    {
        const string name = "itroundtrade";
        using GameClient client = await JoinAsync(name);
        string goods = Quest(Once).Item;
        using PlayerAutopilot pilot = Pilot(client);
        Assert.True(pilot.StartRoute(Route(2, [new RouteOrder { Kind = OrderKind.Sell, Goods = goods }], [new RouteOrder { Kind = OrderKind.Buy, Goods = goods, Amount = 5 }])), pilot.LastEnd);
        string told = await SailAsync(client, pilot);
        Assert.StartsWith("Route done: 2 round(s)", pilot.LastEnd);
        Assert.True(On(name, s => s.Owned(goods)) == 5, told);
        Assert.Single(pilot.Route.Journal, line => line.StartsWith("sold ", StringComparison.Ordinal));
    }

    /// <summary>A quest one may take again a day later: before that the route ends with a clear line.</summary>
    [ClientInstallFact]
    public async Task A_daily_quest_done_today_ends_the_route_at_once()
    {
        const string name = "itrounddaily";
        using GameClient client = await JoinAsync(name);
        On(name, s =>
        {
            s.Character.CompletedQuests.Add(new QuestProgress { Id = Daily, Count = Quest(Daily).Count, Date = "2026-12-29", At = GameClock.UnixSeconds - 3600 });
            s.SendQuestState();
            return true;
        });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.False(On(name, s => s.QuestAvailable(Quest(Daily))));
        using PlayerAutopilot pilot = Pilot(client);
        Assert.True(pilot.StartRoute(Route(2, [HandIn(Daily), Take(Daily)], [Fetch(Daily, 5)])), pilot.LastEnd);
        await SailAsync(client, pilot);
        Assert.Equal(DoneLine, pilot.LastEnd);
        Assert.DoesNotContain(pilot.Route.Journal, line => line.Contains(" to do", StringComparison.Ordinal));
    }

    /// <summary>Its waiting time over by the second round (here: right after the hand-in), it is taken again, and not after the last round.</summary>
    [ClientInstallFact]
    public async Task A_quest_that_can_be_repeated_is_taken_again_while_rounds_are_left()
    {
        const string name = "itroundagain";
        using GameClient client = await JoinAsync(name);
        Assert.True(On(name, s => s.QuestAvailable(Quest(Daily))));
        using PlayerAutopilot pilot = Pilot(client);
        Assert.True(pilot.StartRoute(Route(4, [HandIn(Daily), Take(Daily)], [Fetch(Daily)])), pilot.LastEnd);
        string told = await SailAsync(client, pilot, () => On(name, s =>
        {
            QuestProgress? done = s.Character.CompletedQuests.FirstOrDefault(p => p.Id == Daily);
            if (done == null || s.QuestActive(Daily) || GameClock.UnixSeconds - done.At > 24 * 3600) return false;
            done.At = GameClock.UnixSeconds - 25 * 3600;
            s.SendQuestState();
            return false;
        }), 1500);
        // two rounds each time, as his ship holds 13 crates
        Assert.StartsWith("Route done: 4 round(s)", pilot.LastEnd);
        Assert.True(pilot.Route.Journal.Count(line => line.StartsWith("accepted quest", StringComparison.Ordinal)) == 2, told);
        Assert.Equal(0, On(name, s => s.Owned(Quest(Daily).Item)));
        Assert.False(On(name, s => s.QuestActive(Daily)));
    }

    /// <summary>His level is too low for it: he asks once, says so, and does not set out for its goods.</summary>
    [ClientInstallFact]
    public async Task A_quest_he_does_not_get_ends_the_route_with_a_clear_line()
    {
        const string name = "itroundrefused";
        using GameClient client = await JoinAsync(name);
        On(name, s => { s.SetVocationLevel(1); s.SendQuestState(); return true; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.False(On(name, s => s.QuestAvailable(Quest(Large))));
        using PlayerAutopilot pilot = Pilot(client);
        Assert.True(pilot.StartRoute(Route(0, [HandIn(Large), Take(Large)], [Fetch(Large)])), pilot.LastEnd);
        await SailAsync(client, pilot);
        Assert.Equal(TradeRouteBehaviour.NoQuestReason, pilot.LastEnd);
        Assert.Equal((0, 0), (pilot.Route.RoundsDone, pilot.Route.StopIndex));
    }
}
