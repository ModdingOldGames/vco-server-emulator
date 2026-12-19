using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Find NPC's quest marks (the server's Quest_Offers table, ClientSession.QuestMarks) name exactly the NPCs whose dialogue
/// offers this player a task. A fresh level-1 character in Athens saw "!" on the Trader and the Shipyard Boss, whose
/// tasks were later steps of the novice chain (offered before the step that leads to them) and whose menus had no
/// "Quests" option at all, so the task could not be taken.
/// </summary>
[Collection("server")]
public sealed class QuestMarkerTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Athens = 1024001;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public QuestMarkerTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private QuestBook Book => QuestBook.For(_fixture.Server!.Settings);

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (World.Sync) session = World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, Wait), "no session");
        Assert.True(await client.PumpUntilAsync(() => client.World.Table(QuestMarks.Table) != null, Wait), "no Quest_Offers table");
        return (client, session!);
    }

    private static async Task GoAsync(GameClient client, int scene)
    {
        if (client.World.SceneId == scene) return;
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Settle(client);
    }

    private static Task Settle(GameClient client) => client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));

    private static HashSet<int> Accepted(GameClient c)
        => c.World.Table("Task_Accepted")?.Rows.Where(row => row is { Length: > 0 } && row[0] != null).Select(row => Convert.ToInt32(row[0])).ToHashSet() ?? [];

    /// <summary>The Find NPC list as the Unity client builds it (NpcFinderController.Listings).</summary>
    private static List<NpcListing> Listings(GameClient client)
    {
        var (x, z) = client.World.Self.PositionAt(GameClient.Now);
        // with the server's Npc_Places, as NpcFinderController passes them: NPCs out of the world (npc-hidden.csv, event quest
        // givers outside their window) are not listed
        return NpcDirectory.Build(Atlas, client.World.SceneId, x, z, Accepted(client), QuestMarks.From(client), NpcPlaces.From(client));
    }

    /// <summary>The marks the client holds now: (npc, quest, state).</summary>
    private static List<QuestMark> Marks(GameClient client) => QuestMarks.From(client) ?? [];

    /// <summary>
    /// What the NPC's dialogue offers, as a player sees it: his menu (Talk), then its "Quests" option, then the task lines
    /// of the list. Empty when the menu has no Quests option or the list has no task.
    /// </summary>
    private async Task<List<int>> DialogueOffersAsync(GameClient client, ClientSession s, int npc)
    {
        NpcDialogueMessage? last = null;
        void Opened(NpcDialogueMessage message) { if (message.ObjectId == npc) last = message; }
        client.DialogueOpened += Opened;
        try
        {
            lock (World.Sync) s.Talk(Context.Data.Npcs[npc]);
            Assert.True(await client.PumpUntilAsync(() => last != null, Wait), $"no dialogue from NPC {npc}");
            if (last!.Entries.All(line => line.Type != DialogueEntry.Option || line.Number != (int)DialogueAction.Quests)) return [];
            last = null;
            client.ChooseOption(npc, DialogueAction.Quests);
            Assert.True(await client.PumpUntilAsync(() => last != null, Wait), $"no task list from NPC {npc}");
            return last!.Entries.Where(line => line.Type == DialogueEntry.Option
                && line.Number >= ClientSession.FirstQuestOption && line.Number < ClientSession.FirstAcceptOption)
                .Select(line => Book.Quests[line.Number - ClientSession.FirstQuestOption].Id).ToList();
        }
        finally
        {
            client.DialogueOpened -= Opened;
            lock (World.Sync) s.CloseMenu();
        }
    }

    [ClientInstallFact]
    public async Task Fresh_character_in_Athens_sees_marks_exactly_where_the_dialogue_offers_a_task()
    {
        (GameClient client, ClientSession s) = await JoinAsync("qmfresh");
        using GameClient _ = client;
        await GoAsync(client, Athens);
        Assert.Equal(1, s.ProfessionLevel);
        List<NpcListing> list = Listings(client);
        var marked = list.Where(n => n.QuestAvailable).Select(n => n.Id).ToHashSet();
        var offering = new HashSet<int>();
        foreach (NpcListing n in list.Where(n => Context.Data.Npcs.ContainsKey(n.Id)).DistinctBy(n => n.Id))
        {
            List<int> offers = await DialogueOffersAsync(client, s, n.Id);
            if (offers.Count > 0) offering.Add(n.Id);
            if (offers.Count > 0 || marked.Contains(n.Id))
                Say($"{n.Id} {n.Name} ({n.SceneName}) mark={(marked.Contains(n.Id) ? n.AvailableQuest : "-")} dialogue=[{string.Join(",", offers)}]");
        }
        Assert.NotEmpty(marked);
        Assert.Equal(offering.OrderBy(id => id), marked.OrderBy(id => id));
        // the user's report: the Trader (1001 "Meet the Shipyard Boss") and the Shipyard Boss (1002 "Report to Langer") are
        // steps 2 and 3 of the novice chain; a new character has not done step 1
        Assert.DoesNotContain(107, marked);
        Assert.DoesNotContain(121, marked);
        // every NPC marked anywhere in the world offers the task in his dialogue (menus without a Quests option included)
        foreach (int npc in Marks(client).Where(m => m.State == QuestMarks.Available).Select(m => m.Npc).Distinct().ToList())
            Assert.True((await DialogueOffersAsync(client, s, npc)).Count > 0, $"NPC {npc} is marked but his dialogue offers nothing");
    }

    [ClientInstallFact]
    public async Task A_chain_step_is_marked_only_after_the_step_before_it()
    {
        (GameClient client, ClientSession s) = await JoinAsync("qmchain");
        using GameClient _ = client;
        QuestDefinition first = Book.Find(516)!, second = Book.Find(5160200)!;
        Assert.Equal(second.Id, first.Next);
        Assert.Empty(second.Prerequisites);
        Assert.DoesNotContain(Marks(client), m => m.Quest == second.Id);
        lock (World.Sync) Assert.False(s.QuestAvailable(second));
        Assert.DoesNotContain(second.Id, await DialogueOffersAsync(client, s, second.Giver));
        // the novice chain: "Meet the Shipyard Boss" (1001) waits for "Novice Task: Athens" (1000)
        Assert.DoesNotContain(Marks(client), m => m.Quest == 1001 || m.Quest == 1002);

        lock (World.Sync)
        {
            s.Character.CompletedQuests.Add(new QuestProgress { Id = first.Id, Count = 1, Date = "2026-12-18", At = GameClock.UnixSeconds });
            s.SendQuestState();
            Assert.True(s.QuestAvailable(second));
        }
        Assert.True(await client.PumpUntilAsync(() => Marks(client).Any(m => m.Quest == second.Id && m.Npc == second.Giver && m.State == QuestMarks.Available), Wait),
            "step 2 not marked after step 1");
        Assert.Contains(second.Id, await DialogueOffersAsync(client, s, second.Giver));
    }

    [ClientInstallFact]
    public async Task A_level_gated_task_is_marked_from_its_level_on()
    {
        (GameClient client, ClientSession s) = await JoinAsync("qmlevel");
        using GameClient _ = client;
        QuestDefinition? gated;
        lock (World.Sync)
        {
            // a task whose only gate is the level: everything else about it is open to a new character
            gated = Book.Quests.FirstOrDefault(q => q.MinLevel is > 1 and <= 60 && q.Giver != 0 && Context.Data.Npcs.ContainsKey(q.Giver)
                && q.MinSkills.Count == 0 && q.Event.Length == 0 && q.MoveRequired == 0 && !Book.IsHidden(q.Id));
            // the beta 1.21 task set has no level gates (0.70 has some 200)
            if (gated == null) { Say("no level-gated task in this client's data"); return; }
            // its place in the chain reached (the steps before it done), so only the level holds it back
            foreach (int before in gated.Prerequisites.Concat(gated.PrerequisiteAny.Take(1)).Concat(Book.Predecessors[gated.Id].Take(1)))
                s.Character.CompletedQuests.Add(new QuestProgress { Id = before, Count = 1, Date = "2026-12-18", At = GameClock.UnixSeconds });
            Assert.True(Book.StepReached(gated, s.QuestCompleted));
            s.SendQuestState();
            Assert.False(s.QuestAvailable(gated));
        }
        Say($"level-gated: {gated.Id} {gated.Name} Lv{gated.MinLevel} at NPC {gated.Giver}");
        Assert.DoesNotContain(Marks(client), m => m.Quest == gated.Id);
        Assert.DoesNotContain(gated.Id, await DialogueOffersAsync(client, s, gated.Giver));
        lock (World.Sync) Research070Helpers.SetVocation(Context, s, gated.MinLevel);
        Assert.True(await client.PumpUntilAsync(() => Marks(client).Any(m => m.Quest == gated.Id && m.State == QuestMarks.Available), Wait),
            $"not marked at level {gated.MinLevel}");
        Assert.Contains(gated.Id, await DialogueOffersAsync(client, s, gated.Giver));
    }

    [ClientInstallFact]
    public async Task An_accepted_task_turns_into_a_hand_in_mark_and_a_completed_one_is_not_marked_again()
    {
        (GameClient client, ClientSession s) = await JoinAsync("qmdone");
        using GameClient _ = client;
        QuestDefinition report = Book.Find(44)!; // "Report to the Ares Warrior Alliance": the Docker sends you to the Ares master
        Assert.False(report.Repeatable);
        Assert.Contains(Marks(client), m => m.Quest == report.Id && m.Npc == report.Giver && m.State == QuestMarks.Available);
        lock (World.Sync) s.AcceptQuest(report.Giver, report);
        Assert.True(await client.PumpUntilAsync(() => Marks(client).Any(m => m.Quest == report.Id && m.Npc == report.ReturnTo && m.State == QuestMarks.Ready), Wait),
            "no hand-in mark");
        Assert.DoesNotContain(Marks(client), m => m.Quest == report.Id && m.State == QuestMarks.Available);
        await GoAsync(client, Athens);
        NpcListing master = Listings(client).First(n => n.Id == report.ReturnTo);
        Assert.True(master.QuestReady, "Find NPC shows no hand-in mark");
        lock (World.Sync) s.OnNpcTalked(report.ReturnTo);
        Assert.True(await client.PumpUntilAsync(() => !Marks(client).Any(m => m.Quest == report.Id), Wait), "a completed task is still marked");
        lock (World.Sync) Assert.True(s.QuestCompleted(report.Id));
        Assert.DoesNotContain(report.Id, await DialogueOffersAsync(client, s, report.Giver));
    }

    [ClientInstallFact]
    public void Chain_follow_ups_need_the_step_before_them_unless_their_data_names_prerequisites()
    {
        // 1000 "Novice Task: Athens" names its own alternatives (24101 or 44): those stand, the chain adds nothing
        Assert.False(Book.Predecessors.Contains(1000));
        Assert.Equal([1000], Book.Predecessors[1001]);
        Assert.Equal([516], Book.Predecessors[5160200]);
        Assert.False(Book.StepReached(Book.Find(1001)!, _ => false));
        Assert.True(Book.StepReached(Book.Find(1001)!, id => id == 1000));
        Assert.True(Book.StepReached(Book.Find(1000)!, id => id == 44));
        // a loop back to the start of a round is no predecessor: every start stays reachable
        foreach (QuestDefinition q in Book.Quests.Where(q => q.Next != 0 && Book.Find(q.Next) is { } n && Book.Predecessors[n.Id].Contains(q.Id)))
            Assert.DoesNotContain(q.Next, Chain(q.Next).Skip(1).Where(id => id == q.Id));
        Say($"{Book.Predecessors.Count} chain steps wait for the step before them");
    }

    private IEnumerable<int> Chain(int start)
    {
        var seen = new HashSet<int>();
        for (QuestDefinition? q = Book.Find(start); q != null && seen.Add(q.Id); q = q.Next == 0 ? null : Book.Find(q.Next)) yield return q.Id;
    }

}
