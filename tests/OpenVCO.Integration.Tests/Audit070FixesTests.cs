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
/// The open server bugs of the 0.70 visual audit (docs/original-client-reference.md section 73, items 3-8): celebrity list
/// order, the auction Buy tab, the quiz quota, the window-twin chat echo, team portraits and the Quest Guide; plus the ammunition
/// checks (Shrapnel, NPC ships' special balls). A 0.70 headless client stands in for the original window.
/// </summary>
[Collection("server")]
public sealed class Audit070FixesTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _events = new();
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public Audit070FixesTests(ServerFixture fixture, ITestOutputHelper output)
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
        // One ordered log of what arrives: "s:<script line>", "t:<table name>", "m:<message id>:<first byte>".
        var events = new List<string>();
        var notices = new List<string>();
        client.ScriptReceived += message => { lock (events) events.Add("s:" + message.Text); };
        client.TableChanged += table => { lock (events) events.Add("t:" + table.Name); };
        client.MessageReceived += (id, body) => { lock (events) events.Add($"m:{(int)id}:{(body.Length > 0 ? body[0] : -1)}"); };
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _events[client] = events;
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

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Find(client.Options.Account)!);
    }

    private List<string> Events(GameClient client)
    {
        lock (_events[client]) return _events[client].ToList();
    }

    private void Forget(GameClient client)
    {
        lock (_events[client]) _events[client].Clear();
        lock (_notices[client]) _notices[client].Clear();
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private Task<bool> GetAsync(GameClient client, string script) => client.PumpUntilAsync(() => Events(client).Contains("s:" + script), Wait);

    private static async Task Pump(GameClient client, int ms = 600) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    // ---------------------------------------------------------------- 73.3 celebrity lists

    [Client070InstallFact]
    public async Task The_celebrity_window_opens_before_its_rows_arrive()
    {
        using GameClient client = await JoinAsync("fixrich");
        OnServer(client, s => { s.SetMoney(2_000_000_000 /* ahead of every captain other tests made rich */); s.Save(); return 0; });
        // The lists are a daily snapshot (research-070 secF #6): start a new day so the rich newcomer is ranked.
        ClientSession.ResetCelebritySnapshots(Context);
        Forget(client);
        client.Command("AskRichList");
        Assert.True(await client.PumpUntilAsync(() => Events(client).Contains("t:Top10List") && Events(client).Contains("s:_AskRichList"), Wait), "no window or rows");
        await Pump(client, 300);
        List<string> log = Events(client);
        int open = log.IndexOf("s:_AskRichList");
        int lastRows = log.LastIndexOf("t:Top10List");
        Assert.True(open < lastRows, "Top10List arrived before _AskRichList: the window's open wipes the rows");
        ClientTable table = client.World.Table("Top10List")!;
        Assert.Contains(table.Rows, r => Convert.ToInt32(r[0]) >= 1 && Equals(r[1], "fixrich"));
        Assert.Contains(table.Rows, r => Convert.ToInt32(r[0]) == 0 && Equals(r[1], "fixrich"));
        Assert.False(Heard(client, "1. "), "the list was echoed into the chat");
    }

    // ---------------------------------------------------------------- 73.4 auction Buy tab

    [Client070InstallFact]
    public async Task An_auction_search_keeps_the_results_view_so_the_buy_tab_stays()
    {
        using GameClient client = await JoinAsync("fixauction");
        Systems070Directory systems = Systems070Directory.Of(Context);
        AuctionLot lot = OnServer(client, _ => systems.List("fixseller", "IDName00000333", 190104, 10, 50));
        try
        {
            client.Command("AskPostSellOpen");
            Assert.True(await GetAsync(client, "POSTSELL_PAYTYPE 3"), "auction not opened");
            Forget(client);
            client.Command("AskPostSellPageSearch");
            Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.AuctionResultsView)?.Items.Count > 0, Wait), "no search results");
            client.Command("AskPostSellSearch 0 Cannon");
            client.Command("AskPostSellPageSell");
            client.Command("AskPostSellPageSearch");
            await Pump(client);
            List<string> log = Events(client);
            string delete = $"m:{(int)ServerMsg.ViewDelete}:", create = $"m:{(int)ServerMsg.ViewCreate}:";
            foreach (int view in new[] { ClientSession.AuctionResultsView, ClientSession.AuctionOwnView })
            {
                Assert.DoesNotContain(delete + view, log);
                Assert.DoesNotContain(create + view, log);
            }
            Assert.Equal(1, client.World.View(ClientSession.AuctionResultsView)!.Items.Count(pair => Equals(pair.Value.GetValueOrDefault("Name"), "IDName00000333")));
            Assert.False(Heard(client, "Auction house page"), "the page was echoed into the chat");
        }
        finally
        {
            OnServer(client, _ => { systems.Remove(lot); return 0; });
        }
    }

    // ---------------------------------------------------------------- 73.5 quiz quota

    [Client070InstallFact]
    public async Task The_quiz_welcome_scroll_gets_the_daily_quota()
    {
        using GameClient client = await JoinAsync("fixquiz");
        OnServer(client, s => { Research070Helpers.SetVocation(Context, s, 20); s.Character.QuizDay = ""; s.Character.QuizToday = 0; return 0; });
        Forget(client);
        client.Command("csShowSailorBarWnd 1 0");
        Assert.True(await GetAsync(client, "scQuizExp 0"), "no scQuizExp: the scroll says 0 questions");
        List<string> log = Events(client);
        Assert.True(log.IndexOf("s:scOpenQuizMatch 0") < log.IndexOf("s:scQuizExp 0"), "quota before the welcome page");
        Assert.Equal(20, OnServer(client, s => s.QuizLeftToday));

        // A run numbers its questions through the day: 6 after five answered.
        OnServer(client, s => { s.Character.QuizToday = 5; return 0; });
        Forget(client);
        client.Command("csQuizSubject");
        Assert.True(await client.PumpUntilAsync(() => Events(client).Any(e => e.StartsWith("s:scQuizText 6 ", StringComparison.Ordinal)), Wait), "question not numbered 6");
        int answer = OnServer(client, s => s.OpenQuizAnswer ?? 1);
        client.Command($"csQuizAnswer 6 {answer}");
        Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => s.Character.QuizToday) == 6, Wait), "answer not counted");
        client.Command("csHideSailorBarWnd 1");
        await Pump(client, 300);

        // A spent quota: no scQuizExp (the scroll's 0 is right) and the run is refused.
        OnServer(client, s => { s.Character.QuizToday = 20; return 0; });
        Forget(client);
        client.Command("csShowSailorBarWnd 1 0");
        Assert.True(await GetAsync(client, "scOpenQuizMatch 0"));
        await Pump(client, 300);
        Assert.DoesNotContain("s:scQuizExp 0", Events(client));
        client.Command("csQuizSubject");
        Assert.True(await GetAsync(client, "scQuizOver 0"), "spent quota not refused");
        Assert.DoesNotContain(Events(client), e => e.StartsWith("s:scQuizText", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- 73.6 chat echo of window feeds

    [Client070InstallFact]
    public async Task Window_words_do_not_echo_their_listing_into_the_chat()
    {
        using GameClient client = await JoinAsync("fixecho");
        Forget(client);
        client.Command("WorkSkill");
        Assert.True(await GetAsync(client, "PopSelectWorkWnd"), "route window not opened");
        client.Command("JoinFleet");
        Assert.True(await GetAsync(client, "ShowFleetList"), "fleet list not opened");
        await Pump(client);
        Assert.False(Heard(client, "WORK_USKILL"), "work stunt keys in the chat");
        Assert.False(Heard(client, "Work stunts"), "work stunt dump in the chat");
        Assert.False(Heard(client, "Fleets:") || Heard(client, "No captain's fleet"), "fleet list in the chat");
        // Actions still answer.
        client.Command("SelectWork 2");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Cross Army"), Wait), "route choice not told");
    }

    // ---------------------------------------------------------------- 73.7 team portraits

    [Client070InstallFact]
    public async Task Team_members_carry_their_face_portrait()
    {
        using GameClient a = await JoinAsync("fixteama");
        using GameClient b = await JoinAsync("fixteamb");
        int faceA = OnServer(a, s => s.Character.Face), faceB = OnServer(b, s => s.Character.Face);
        Assert.True(await a.PumpUntilAsync(() => a.World.Self.Int("Photo") == faceA, Wait), "own Photo not the face");
        lock (World.Sync)
        {
            TeamDirectory.Invite(Find("fixteama")!, "fixteamb");
            TeamDirectory.Answer(Find("fixteamb")!, true);
        }
        Assert.True(await a.PumpUntilAsync(() => a.World.Table("Team")?.Rows.Count == 2, Wait), "no team table");
        ClientTable team = a.World.Table("Team")!;
        Assert.Contains(team.Rows, r => Equals(r[0], "fixteamb") && Convert.ToInt32(r[1]) == faceB);
        Assert.Contains(team.Rows, r => Equals(r[0], "fixteama") && Convert.ToInt32(r[1]) == faceA);
        Assert.True(File.Exists(Path.Combine(Context.Settings.ResourcePath, "TEXTURES", "interface", "icon", faceB + ".tga.tx")), "no icon for the face");
        lock (World.Sync) TeamDirectory.Leave(Find("fixteamb")!);
    }

    // ---------------------------------------------------------------- 73.8 Quest Guide

    [Client070InstallFact]
    public async Task A_new_character_starts_the_profession_line_and_the_guide_lists_it()
    {
        using GameClient client = await JoinAsync("fixguide" + Random.Shared.Next(1000, 9999));
        // No guide popup (owner choice): "The Birth of New Hero" is started on the first login, so the Voyage Log tracks it.
        Assert.True(await client.PumpUntilAsync(() => client.World.Table("Task_Accepted")?.Rows.Any(r => Convert.ToInt32(r[0]) == 740) == true, Wait),
            "740 not started on the first login");
        Assert.False(Events(client).Any(e => e.Contains("ShowNewTask", StringComparison.Ordinal)), "the guide was opened");
        object[] row = client.World.Table("Task_Accepted")!.Rows.First(r => Convert.ToInt32(r[0]) == 740);
        string code = Convert.ToString(row[1], System.Globalization.CultureInfo.InvariantCulture)!;
        // D KK 00 G: open (1) or done (2), Main tab (11), group 1.
        Assert.Matches("^[12]11001$", code);
        Assert.Equal(0, OnServer(client, s => s.GuideOffer));
        client.Command("NewTaskOk 0 1");
        // The logbook's watch is -id in a U32 property.
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Properties.TryGetValue("SeeRw_ListNum", out object? watched)
            && unchecked((int)Convert.ToInt64(watched, System.Globalization.CultureInfo.InvariantCulture)) == -740, Wait), "guide row did not track the task");
        // A task the guide does not know keeps the plain state 1.
        Assert.Equal(1, OnServer(client, s => s.TaskAcceptedState(new QuestProgress { Id = 44 })));
        // The novice steps 1001-1006 and the prologue 1101-1109 share ids with the client's group 100 storyline: not the guide's.
        Assert.Equal(1, OnServer(client, s => s.TaskAcceptedState(new QuestProgress { Id = 1001 })));
        Assert.Equal(1, OnServer(client, s => s.TaskAcceptedState(new QuestProgress { Id = 1101 })));
        // "Choose Profession": open until a development route is chosen (Ctrl+S sends SelectWork), then done.
        Assert.StartsWith("1", AcceptedCode(client));
        client.Command("SelectWork 1");
        Assert.True(await client.PumpUntilAsync(() => AcceptedCode(client).StartsWith('2'), Wait), "740 not done after SelectWork");
        // The first choice points to the Profession Mentor (the [Information] notice), as 740's text asks.
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Report to Verne"), Wait), "no pointer to the Profession Mentor");
    }

    [Client070InstallFact]
    public async Task The_profession_is_optional_the_task_can_be_abandoned_and_is_not_given_again()
    {
        string account = "fixnoprof" + Random.Shared.Next(1000, 9999);
        using (GameClient client = await JoinAsync(account))
        {
            Assert.True(await client.PumpUntilAsync(() => client.World.Table("Task_Accepted")?.Rows.Any(r => Convert.ToInt32(r[0]) == 740) == true, Wait),
                "740 not started on the first login");
            await Pump(client);
            // one optional hint, no profession window, no notice before a choice
            Assert.Equal(1, Notices(client).Count(t => t.Contains("Ctrl+S", StringComparison.Ordinal)));
            Assert.True(Heard(client, "you can also play without one"), "the hint does not say the profession is optional");
            Assert.False(Events(client).Any(e => e.Contains("PopSelectWorkWnd", StringComparison.Ordinal)), "the profession window was opened");
            Assert.False(Heard(client, "Profession chosen"), "a profession notice without a choice");
            // other quests stay open to a character without a profession
            Assert.True(OnServer(client, s => QuestBook.For(Context.Settings).Quests.Any(q => q.Id != ClientSession.ProfessionQuestId && s.QuestAvailable(q))),
                "no other quest offered");
            client.Command("VoyageLog abandon 740");
            Assert.True(await client.PumpUntilAsync(() => client.World.Table("Task_Accepted")?.Rows.Any(r => Convert.ToInt32(r[0]) == 740) != true, Wait),
                "740 could not be abandoned");
            Assert.Equal(0, OnServer(client, s => s.Character.WorkRoute));
        }
        Assert.True(await PumpWorld(() => Find(account) == null), "the first session did not end");
        using (GameClient again = await JoinAsync(account))
        {
            await Pump(again, 1500);
            Assert.False(again.World.Table("Task_Accepted")?.Rows.Any(r => Convert.ToInt32(r[0]) == 740) == true, "740 was given again");
            Assert.False(Heard(again, "Ctrl+S"), "the profession hint came again");
        }
    }

    private List<string> Notices(GameClient client)
    {
        lock (_notices[client]) return _notices[client].ToList();
    }

    private static async Task<bool> PumpWorld(Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < until) { if (done()) return true; await Task.Delay(100); }
        return done();
    }

    private static string AcceptedCode(GameClient client) => Convert.ToString(
        client.World.Table("Task_Accepted")!.Rows.First(r => Convert.ToInt32(r[0]) == 740)[1], System.Globalization.CultureInfo.InvariantCulture)!;

    // ---------------------------------------------------------------- ammunition

    [Client070InstallFact]
    public void Shrapnel_is_not_sold_beside_the_seven_original_balls()
    {
        SeaData data = SeaWorld.Of(Context).Data;
        Assert.False(data.FindAmmunition("IDName00013259")!.Sold);
        Assert.Equal(Enumerable.Range(333, 7).Select(i => $"IDName{i:00000000}"), data.Ammunition.Where(a => a.Sold).Select(a => a.Name));
    }

    [Client070InstallFact]
    public async Task NPC_ships_with_special_balls_cause_their_accidents()
    {
        using GameClient client = await JoinAsync("fixnpcammo");
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not at sea");
        await Pump(client, 500);
        SeaData data = SeaWorld.Of(Context).Data;
        var pirate = new SeaNpcDefinition { Name = "Test Raider" };
        OnServer(client, s =>
        {
            for (int i = 0; i < 300; i++) s.SeaNpcAccidents(data.FindAmmunition("IDName00000333")!, pirate);
            Assert.Equal("", s.LastAccidentTaken);
            AmmunitionDefinition piercing = data.FindAmmunition("IDName00000334")!;
            for (int i = 0; i < 300 && !s.HasBuff("BF2053"); i++) s.SeaNpcAccidents(piercing, pirate);
            Assert.True(s.HasBuff("BF2053"), "no Leak from an armour piercing ball");
            Assert.True(s.HasBuff("BF2056"), "no Smoke from an armour piercing ball");
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Events(client).Any(e => e.StartsWith("s:SeaEvent Accident BF2053", StringComparison.Ordinal)), Wait), "no SeaEvent");
        // The raider ranks that fire them (seacombat.json).
        Assert.Contains(SeaContent.Load(Context.Settings).Ranks, r => r.Ammunition == "IDName00000334");
    }
}
