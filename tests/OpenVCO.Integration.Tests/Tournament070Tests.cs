using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Arena cups (single-elimination brackets, team leaders feeding the team queue) and the sailor bar boat race
/// (docs/systems-070.md "Arena cups" and "Boat race").
/// </summary>
[Collection("server")]
public sealed class Tournament070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public Tournament070Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        var scripts = new List<ScriptMessage>();
        var notices = new List<string>();
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message); };
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _scripts[client] = scripts;
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private ClientSession Session(GameClient client) => Find(client.Options.Account)!;

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Session(client));
    }

    private bool Got(GameClient client, Func<ScriptMessage, bool> match)
    {
        lock (_scripts[client]) return _scripts[client].Any(match);
    }

    private Task<bool> GetAsync(GameClient client, string text) => client.PumpUntilAsync(() => Got(client, m => m.Text == text), Wait);

    private void Forget(GameClient client)
    {
        lock (_scripts[client]) _scripts[client].Clear();
        lock (_notices[client]) _notices[client].Clear();
    }

    private async Task<bool> HearAsync(GameClient client, string fragment)
        => await client.PumpUntilAsync(() => { lock (_notices[client]) return _notices[client].Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase)); }, Wait);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static TextRow? Row(GameClient client, int table, string key) => client.World.TextTables.Rows(table, 0).FirstOrDefault(r => r.Key == key);

    // ---------------------------------------------------------------- arena cups

    [Fact]
    public void The_seed_order_puts_the_top_seeds_on_opposite_halves()
    {
        Assert.Equal([1, 2], ArenaCup.SeedOrder(2));
        Assert.Equal([1, 4, 2, 3], ArenaCup.SeedOrder(4));
        Assert.Equal([1, 8, 4, 5, 2, 7, 3, 6], ArenaCup.SeedOrder(8));
        Assert.Equal(16, ArenaCup.SeedOrder(16).Distinct().Count());
    }

    [Client070InstallFact]
    public async Task A_land_cup_seeds_three_entrants_gives_a_bye_plays_the_rounds_and_crowns_a_champion()
    {
        using GameClient a = await JoinAsync("cupalpha");
        using GameClient b = await JoinAsync("cupbravo");
        using GameClient c = await JoinAsync("cupcharl");
        ArenaDirectory arenas = ArenaDirectory.Of(Context);
        lock (World.Sync)
        {
            if (arenas.OpenCup(0) is { } stale) stale.State = ArenaCup.Done;
            Session(a).Character.ArenaPoints = 300;
            Session(b).Character.ArenaPoints = 200;
            Session(c).Character.ArenaPoints = 100;
            // The solo cups are the Honor Arena: profession level 100 and 5,000,000 silver (research-070 secE #2).
            foreach (GameClient player in new[] { a, b, c })
            {
                Research070Helpers.SetSkill(Context, Session(player), "SKILL_SWORD", 100);
                Research070Helpers.SetVocation(Context, Session(player), 100);
                Session(player).SetMoney(Session(player).Money + 5_000_000);
            }
        }
        await c.PayAsync(() => c.Command("Arena cup land"));
        Assert.True(await HearAsync(c, "is entered for the land arena cup"), "no sign-up");
        await b.PayAsync(() => b.Command("Arena cup land"));
        Assert.True(await HearAsync(b, "2 entrants"), "second sign-up");
        await a.PayAsync(() => a.Command("Arena cup land"));
        Assert.True(await HearAsync(a, "3 entrants"), "third sign-up");
        a.Command("Arena cup land");
        Assert.True(await HearAsync(a, "already entered"), "signed up twice");
        a.Command("Arena cup start 0");
        Assert.True(await HearAsync(a, "arena cup begins"), "cup not started");
        ArenaCup cup;
        lock (World.Sync) cup = arenas.LatestCup(0)!;
        Assert.Equal((4, ArenaCup.Running), (cup.Size, cup.State));
        // Seed 1 (most arena points) has a bye; seeds 2 and 3 meet in the other semi-final.
        Assert.Equal(("cupalpha", "", 1), (cup.Units[2].A, cup.Units[2].B, cup.Units[2].Winner));
        Assert.Equal(("cupbravo", "cupcharl"), (cup.Units[3].A, cup.Units[3].B));
        Assert.Equal("cupalpha", cup.Units[1].A);
        Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == ArenaDirectory.LandArena, Wait), "semi-final not started");
        Assert.True(await c.PumpUntilAsync(() => c.World.SceneId == ArenaDirectory.LandArena, Wait), "C not in the arena");
        lock (World.Sync) Session(b).TakePlayerHit(Session(c), 1_000_000);
        Assert.True(await HearAsync(a, "cupcharl beats cupbravo"), "semi-final not announced");
        // The final starts once both are back in the open world (the cup ticks every world tick).
        Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == ArenaDirectory.LandArena, TimeSpan.FromSeconds(20)), "final not started");
        Assert.True(await c.PumpUntilAsync(() => c.World.SceneId == ArenaDirectory.LandArena, Wait), "C not in the final");
        lock (World.Sync) Session(c).TakePlayerHit(Session(a), 1_000_000);
        Assert.True(await HearAsync(b, "cupalpha wins the land arena cup"), "no champion");
        Assert.Equal((ArenaCup.Done, "cupalpha", "cupcharl", "cupbravo"), (cup.State, cup.Champion, cup.RunnerUp, cup.Third));
        lock (World.Sync)
        {
            Assert.Equal(300 + ArenaDirectory.WinPoints + ArenaDirectory.CupChampionPoints, Session(a).Character.ArenaPoints);
            Assert.Contains(Systems070Directory.Of(Context).ArenaHistory, r => r.Cup == cup.Id && r.Unit == 1 && r.Winner == 1);
        }

        // The bracket window: units by heap position, the podium in units 0 and 16; the history tables count the cup matches.
        Forget(a);
        a.Command("csQueryMatchLay 0 - cupalpha");
        Assert.True(await GetAsync(a, "scOpenMatchLay 0 0 cupalpha"), "no scOpenMatchLay");
        Assert.True(await GetAsync(a, "scMatchLayUnit 2\bcupalpha\b0\b\b0"), "no bye unit");
        Assert.True(await GetAsync(a, "scMatchLayUnit 3\bcupbravo\b0\bcupcharl\b1"), "no semi-final unit");
        Assert.True(await GetAsync(a, "scMatchLayUnit 1\bcupalpha\b1\bcupcharl\b0"), "no final unit");
        Assert.True(await GetAsync(a, "scMatchLayUnit 0\bcupalpha\b \bcupcharl"), "no podium");
        Assert.True(await GetAsync(a, "scMatchLayUnit 16\bcupbravo\b \b"), "no third place");
        a.Command("Arena history 0");
        Assert.True(await a.PumpUntilAsync(() => Row(a, 31, "cupcharl")?.Cell(1) == "1" && Row(a, 31, "cupcharl")?.Cell(2) == "1", Wait), "history not updated");
        a.Command("ASkTable39");
        Assert.True(await a.PumpUntilAsync(() => client39(a), Wait), "no hero rows");
        // A new sign-up (an undrawn cup) must not hide the finished bracket (AUDIT 72: "No such arena match").
        OnServer(b, s => { s.SetMoney(s.Money + 5_000_000); return 0; });
        await b.PayAsync(() => b.Command("Arena cup land"));
        Assert.True(await HearAsync(b, "is entered for the land arena cup"), "no new sign-up");
        Forget(a);
        a.Command("csQueryMatchLay 0");
        Assert.True(await GetAsync(a, "scOpenMatchLay 0 0 cupalpha"), "finished bracket hidden by the new sign-up");
        b.Command("Arena cup leave land");
        Assert.True(await HearAsync(b, "withdraw"), "sign-up not withdrawn");
        static bool client39(GameClient g) => g.World.TextTables.Rows(39, 0).Any(r => r.Cell(1) == "cupalpha");
    }

    [Client070InstallFact]
    public async Task Named_team_leaders_enter_their_parties_and_the_queue_pairs_named_teams()
    {
        using GameClient a = await JoinAsync("cupteama");
        using GameClient b = await JoinAsync("cupteamb");
        using GameClient c = await JoinAsync("cupteamc");
        using GameClient d = await JoinAsync("cupteamd");
        async Task Party(GameClient leader, GameClient member, string name)
        {
            leader.InviteToTeam(name);
            await Pump(member, 500);
            member.AnswerTeamInvite(true);
            Assert.True(await leader.PumpUntilAsync(() => OnServer(leader, s => s.Team?.Members.Count ?? 0) == 2, Wait), "party not formed");
        }
        await Party(a, b, "cupteamb");
        await Party(c, d, "cupteamd");
        lock (World.Sync)
        {
            Systems070Directory systems = Systems070Directory.Of(Context);
            systems.MatchLeaders("CupGuildRed")["Red\u0003Lions"] = "cupteama";
            // A named leader who is not the party leader may still enter his party.
            systems.MatchLeaders("CupGuildBlue")["Blue"] = "cupteamd";
            systems.Save();
        }
        Assert.Equal("Red\u0003Lions", OnServer(a, s => ArenaDirectory.Of(Context).TeamLabel(s)));
        b.Command("Arena team land");
        Assert.True(await HearAsync(b, "Only a party leader or a named team leader"), "an unnamed member entered");
        a.Command("Arena team land");
        Assert.True(await HearAsync(a, "Red\u0003Lions (2) waits"), "named team not queued");
        d.Command("Arena team land");
        foreach (GameClient client in new[] { a, b, c, d })
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == ArenaDirectory.LandArena, Wait), "not in the arena");
        Assert.True(await HearAsync(c, "Red\u0003Lions (2) against Blue (2)"), "labels not used");
        lock (World.Sync)
        {
            Session(c).TakePlayerHit(Session(a), 1_000_000);
            Session(d).TakePlayerHit(Session(b), 1_000_000);
        }
        Assert.True(await HearAsync(a, "party wins the team match"), "no team result");
        lock (World.Sync)
        {
            ArenaResult last = Systems070Directory.Of(Context).ArenaHistory.Last(r => r.Type == 2);
            Assert.Equal(("Red\u0003Lions", "Blue", 1), (last.LabelA, last.LabelB, last.Winner));
        }
        // Leaders are persisted with the 0.70 systems (systems070.json).
        string file = Path.Combine(_fixture.WorkDirectory, "systems070.json");
        Assert.Contains("CupGuildBlue", File.ReadAllText(file));
    }

    // ---------------------------------------------------------------- journal objectives

    [Client070InstallFact]
    public void The_journal_has_few_talk_only_steps_and_its_land_kill_targets_are_spawned()
    {
        GameData data = Context.Data;
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        var journal = book.Quests.Where(q => q.Source.StartsWith("Tasks.ini", StringComparison.Ordinal)).ToList();
        int talk = journal.Count(q => q.Kind == QuestKind.Talk);
        var names = data.Monsters.Values.Select(m => m.Name).Distinct().ToList();
        var missing = journal.Where(q => q.Kind == QuestKind.Kill)
            .SelectMany(q => q.Targets.Count > 0 ? q.Targets.Select(t => t.Name) : [q.TargetName])
            .Where(n => n.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(n, @"(Ship|Flagship|Captain)s?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Distinct().Where(n => !names.Any(m => QuestNames.Matches(n, m))).OrderBy(n => n).ToList();
        _output.WriteLine($"journal quests {journal.Count}: " + string.Join(", ", journal.GroupBy(q => q.Kind).Select(g => $"{g.Key} {g.Count()}")));
        _output.WriteLine($"land kill targets nobody spawns: {missing.Count} {string.Join(", ", missing)}");
        Assert.True(talk <= 285, $"{talk} talk-only steps");
        Assert.True(missing.Count <= 2, "unspawned kill targets: " + string.Join(", ", missing));
        // Report-style summaries now carry objectives: "Hand up 10 Low-level Antidote", "Exterminate 60 Falcon Armed Ships...".
        Assert.Equal(QuestKind.Bring, book.Find(217)!.Kind);
        Assert.Equal(10, book.Find(217)!.Count);
        Assert.Equal(QuestKind.Kill, book.Find(415)!.Kind);
        Assert.Equal(2, book.Find(415)!.Targets.Count);
    }

    // ---------------------------------------------------------------- booth finder (dlgFindBooth)

    [ClientInstallFact]
    public async Task The_booth_finder_lists_open_stalls_that_sell_or_buy_an_article()
    {
        using GameClient seller = await JoinAsync("findsella");
        using GameClient asker = await JoinAsync("findaskrb");
        string article = OnServer(seller, s =>
        {
            Assert.True(s.GiveItem("NEW_004", 3));
            int slot = s.Items.First(p => p.Value.Name == "NEW_004").Key;
            s.StallSell(ViewId.BagItems, slot, 2, 777);
            s.StartStall(0, "potions");
            return Context.Data.NameOf("NEW_004");
        });
        Assert.True(OnServer(seller, s => s.StallOpen), "stall not open");
        string part = article.Split(' ')[0].ToUpperInvariant();
        asker.Command("FindSellItem " + part);
        bool listed = await asker.PumpUntilAsync(() => asker.World.View(ClientSession.FindBoothView)?.Items.Count > 0, Wait);
        Assert.True(listed, "no finder row");
        var row = asker.World.View(ClientSession.FindBoothView)!.Items.OrderBy(p => p.Key).First().Value;
        Assert.Equal("NEW_004", row["Name"]?.ToString());
        Assert.Equal("findsella", row["StallPlayerName"]?.ToString(), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(777, Convert.ToInt32(row["ShowPrice"]));
        Assert.Equal(2, Convert.ToInt32(row["Amount"]));
        Assert.True(row.ContainsKey("StallPlayerPosX") && row.ContainsKey("StallPlayerPosZ") && row.ContainsKey("AmountStall"));
        Assert.True(row.ContainsKey("StallPlayerScene"), "the row does not name the stall's scene (a row click could not travel there)");
        // the 0.70 client shows Amount - AmountStall (what is left) [RE: UILogic_Main 0x100e9ac0]
        Assert.Equal(2, Convert.ToInt32(row["Amount"]) - Convert.ToInt32(row["AmountStall"]));
        // An empty name box (the original client sends the word anyway) lists every open stall's articles.
        asker.Command("FindSellItem ");
        Assert.True(await asker.PumpUntilAsync(() => asker.World.View(ClientSession.FindBoothView)?.Items.Values
            .Any(r => string.Equals(r["StallPlayerName"]?.ToString(), "findsella", StringComparison.OrdinalIgnoreCase) && r["Name"]?.ToString() == "NEW_004") == true, Wait),
            "an empty search does not list the open stall");
        asker.Command("FindBuyItem " + part);
        Assert.True(await HearAsync(asker, "No open stall buys"), "buy enquiry found a seller");
        asker.Command("FindSellItemNext");
        Assert.True(await HearAsync(asker, "Enter the name"), "paging the other mode");
        OnServer(seller, s => { s.StopStall(); return 0; });
    }

    // ---------------------------------------------------------------- sailor bar boat race

    [ClientInstallFact]
    public async Task The_boat_race_takes_bets_races_and_pays_the_winning_supporters()
    {
        using GameClient a = await JoinAsync("raceralph");
        using GameClient b = await JoinAsync("racerbeth");
        BoatRaceDirectory race = BoatRaceDirectory.Of(Context);
        lock (World.Sync)
        {
            // A fresh betting phase.
            while (race.State != BoatRaceDirectory.Phase.Betting) race.Tick();
            Session(a).SetMoney(1_000_000);
            Session(b).SetMoney(1_000_000);
        }
        a.Command("csShowSailorBarWnd 0 1");
        Assert.True(await a.PumpUntilAsync(() => Got(a, m => m.Text.StartsWith("scShipMatchInfo 1 ", StringComparison.Ordinal)), Wait), "no betting phase");
        Assert.True(await a.PumpUntilAsync(() => a.World.TextTables.Rows(19, 0).Count == BoatRaceDirectory.Lanes, Wait), "no boat rows");
        TextRow boat = Row(a, 19, "3")!;
        Assert.Equal(7, boat.Cells.Length);
        Assert.InRange(boat.IntCell(1), 1, 3);
        Assert.InRange(boat.IntCell(3), 1, 10);
        Assert.True(double.Parse(boat.Cell(5), System.Globalization.CultureInfo.InvariantCulture) >= 1.2, "no odds");
        Assert.Equal("0", Row(a, 20, "3")!.Cell(1));

        a.Command("csGuessWinShip 3 40");
        Assert.True(await HearAsync(a, "with 40 points (40,000 silver"), "bet not taken");
        Assert.True(await a.PumpUntilAsync(() => Row(a, 21, "3")?.Cell(1) == "40" && Row(a, 20, "3")?.Cell(1) == "40", Wait), "funds not shown");
        a.Command("csGuessWinShip 3 30");
        Assert.True(await HearAsync(a, "multiple of 20"), "odd stake taken");
        // One support is one entry of the window's combo, 20 .. 200 points (research-070 secF #4).
        a.Command("csGuessWinShip 2 980");
        Assert.True(await HearAsync(a, "at most 200 points"), "a stake above the combo's 200 taken");
        // The 0.70 window counts the "Treasures from the Heaven" articles as support points; they are staked first.
        bool chips = OnServer(b, s => s.GiveItem(BoatRaceDirectory.ChipItem, 20));
        b.Command("csGuessWinShip 5 20");
        Assert.True(await HearAsync(b, chips ? "with 20 points." : "with 20 points (20,000 silver"), "bet not taken");
        Assert.Equal((0, chips ? 1_000_000L : 980_000L), OnServer(b, s => (s.OwnedAnywhereOf(BoatRaceDirectory.ChipItem), s.MoneyWithoutAchievements())));
        Assert.Equal(1_000_000L - 40_000, OnServer(a, s => s.MoneyWithoutAchievements()));

        Forget(a);
        int winner;
        double odds;
        lock (World.Sync)
        {
            race.StartRace();
        }
        // The 0.70 window empties its boat grid on each scShipMatchInfo, so the race start resends table 19 (AUDIT 72).
        Assert.True(await a.PumpUntilAsync(() => Got(a, m => m.Text.StartsWith("ut 19\b", StringComparison.Ordinal)), Wait), "boats not resent at the race start");
        Assert.True(await GetAsync(a, "scShipMatchStart"), "no scShipMatchStart");
        Forget(a);
        lock (World.Sync)
        {
            for (int i = 0; i < 200 && race.State == BoatRaceDirectory.Phase.Racing; i++) race.Step();
            winner = race.Winner;
            odds = race.Boats[winner].Odds;
        }
        Assert.True(await a.PumpUntilAsync(() => Got(a, m => m.Text.StartsWith("ut 19\b", StringComparison.Ordinal)), Wait), "boats not resent with the result");
        Assert.Equal(BoatRaceDirectory.Phase.Result, race.State);
        Assert.True(await GetAsync(a, $"scShipMatchArrive {winner}"), "no scShipMatchArrive");
        Assert.True(await a.PumpUntilAsync(() => a.World.TextTables.Rows(24, 0).Count == BoatRaceDirectory.Lanes && a.World.TextTables.Rows(24, 0).All(r => r.Cell(2) == "-1"), Wait), "positions not final");
        Assert.Equal("1", Row(a, 24, winner.ToString())!.Cell(1));
        long expected = winner == 3 ? (long)Math.Round(40 * odds * BoatRaceDirectory.SilverPerPoint) : 0;
        Assert.Equal(1_000_000L - 40_000 + expected, OnServer(a, s => s.MoneyWithoutAchievements()));
        if (winner == 3)
        {
            Assert.True(await HearAsync(a, "return"), "winner not told");
            Assert.True(await a.PumpUntilAsync(() => Row(a, 22, "raceralph") != null && Row(a, 23, "raceralph") != null, Wait), "rankings not sent");
        }
        else Assert.True(await HearAsync(a, "your boat lost"), "loser not told");
        a.Command("csHideSailorBarWnd 0");
        await Pump(a);
        lock (World.Sync) { race.Tick(); }
    }
}
