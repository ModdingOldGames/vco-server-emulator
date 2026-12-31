using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The steps beside Verne's chain (docs/design/tutorial-companies.md): the three speakers in Athens, every answer to Verne, the refusal at
/// each of its places, and captains from before the steps existed.</summary>
[Collection("server")]
public sealed class TutorialStepsTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Verne = 28047, Before = 760, Market = 9640002, NextInChain = 761;
    private static readonly (string Key, int Speaker, string Answer, int Name, int First)[] Houses =
        [("eic", 898023, "London, the East India Company.", 9640003, 9610101), ("astrolabe", 898114, "Lisbon, the Astrolabe Society.", 9640004, 9620101), ("blackpennant", 898214, "Genoa, the Black Pennant.", 9640005, 9630101)];
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);
    private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private ServerContext Context => fixture.Server!.Context;
    private QuestBook Book => QuestBook.For(Context.Settings);

    private sealed class Captain : IDisposable
    {
        public required GameClient Client { get; init; }
        public required ClientSession Session { get; init; }
        public List<NpcDialogueMessage> Seen { get; } = [];
        public List<string> Heard { get; } = [];
        public void Dispose() => Client.Dispose();
    }

    private T On<T>(Func<T> act) { lock (Context.World.Sync) return act(); }

    private async Task<Captain> Join(string account, int level = 1, params int[] done)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070, OpensRooms = true });
        var seen = new List<NpcDialogueMessage>();
        var heard = new List<string>();
        client.DialogueOpened += seen.Add;
        client.SystemMessageReceived += m => heard.Add(m.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession session = On(() => Context.World.Sessions.Last(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase)));
        client.Command("Talk window new");
        Assert.True(await client.PumpUntilAsync(() => session.TalkPages, Wait), "the server did not take the new window");
        On(() =>
        {
            foreach (int id in done) session.Character.CompletedQuests.Add(new QuestProgress { Id = id, Count = 1, Date = "2026-12-01" });
            while (session.VocationLevel < level) session.GainVocationExperience(20_000);
            session.Character.HasEveryAchievement(Context); // their silver comes within the second and would be counted as the task's
            return 0;
        });
        var captain = new Captain { Client = client, Session = session };
        client.DialogueOpened += captain.Seen.Add;
        client.SystemMessageReceived += m => captain.Heard.Add(m.Text);
        return captain;
    }

    private async Task<NpcDialogueMessage> Page(Captain c, string what, Action act)
    {
        c.Seen.Clear();
        act();
        Assert.True(await c.Client.PumpUntilAsync(() => c.Seen.Count > 0, Wait), $"{what}: no page; heard: {string.Join(" | ", c.Heard.TakeLast(5))}");
        return c.Seen[0];
    }

    private async Task<NpcDialogueMessage> Talk(Captain c, int npcId)
    {
        NpcDefinition npc = Context.Data.Npcs[npcId];
        if (!On(() => c.Session.Scene == npc.Scene)) c.Client.Say("/go " + npc.Scene);
        Assert.True(await c.Client.PumpUntilAsync(() => c.Client.World.SceneId == npc.Scene && c.Client.World.Self.MoveCount > 0, Wait), "scene " + npc.Scene);
        double way = npc.Facing / 10.0 * Math.PI / 180;
        c.Client.Say(FormattableString.Invariant($"/tp {npc.X + 1.2 * Math.Sin(way)} {npc.Z + 1.2 * Math.Cos(way)}"));
        Assert.True(await c.Client.PumpUntilAsync(() => On(() => c.Session.InTalkReach(npc.X, npc.Z)), Wait), $"not beside {npc.Name}");
        return await Page(c, npc.Name, () => On(() => { c.Session.Talk(npc); return 0; }));
    }

    private static string Says(NpcDialogueMessage page) => page.Entries[0].Text;

    private Task<NpcDialogueMessage> Say(Captain c, int npc, NpcDialogueMessage page, string answer)
    {
        var entry = page.Entries.FirstOrDefault(e => e.Text == answer);
        Assert.True(entry.Text == answer, $"\"{answer}\" is not among: {string.Join(" / ", page.Entries.Select(e => e.Text))}");
        return Page(c, answer, () => c.Client.ChooseOption(npc, (DialogueAction)entry.Number));
    }

    /// <summary>An answer that ends the talk.</summary>
    private async Task Leave(Captain c, int npc, NpcDialogueMessage page, string answer)
    {
        c.Client.ChooseOption(npc, (DialogueAction)page.Entries.First(e => e.Text == answer).Number);
        await c.Client.PumpUntilAsync(() => On(() => c.Session.TalkingTo != npc), Wait);
    }

    private async Task<NpcDialogueMessage> Offer(Captain c)
    {
        await Talk(c, Verne);
        return await Page(c, "the offer", () => On(() => { c.Session.ShowQuestDetails(Verne, Book.Find(Market)!); return 0; }));
    }

    private async Task<NpcDialogueMessage> Accept(Captain c)
    {
        NpcDialogueMessage page = await Offer(c);
        page = await Say(c, Verne, await Say(c, Verne, await Say(c, Verne, page, "Who?"), "What do they want with me?"), "If I sign, is that for good?");
        page = await Say(c, Verne, page, "I'll hear them.");
        Assert.True(On(() => c.Session.QuestActive(Market)));
        return page;
    }

    private async Task Hear(Captain c, int speaker)
    {
        NpcDialogueMessage page = await Talk(c, speaker);
        page = await Say(c, speaker, page, page.Entries.First(e => e.Text.StartsWith("What does it cost", StringComparison.Ordinal)).Text);
        string enough = Context.Data.Npcs[speaker].Name.Split(' ')[0] switch { "Edith" => "I've heard enough, thank you.", "Zita" => "Enjoy your meal.", _ => "I'll leave you to it." };
        page = await Say(c, speaker, page, enough);
        // the word is kept with the answer, not with the farewell
        Assert.Contains("heard-" + Houses.Single(h => h.Speaker == speaker).Key, On(() => c.Session.Character.StoryChoices.ToList()));
        await Leave(c, speaker, page, page.Entries.Last(e => e.Number >= ClientSession.FirstStoryOption).Text);
    }

    private async Task<int> Thank(Captain c, NpcDialogueMessage page)
    {
        int before = On(() => c.Session.Money);
        page = await Say(c, Verne, page, "Thank you, Verne.");
        Assert.Contains("counted it twice", Says(page));
        Assert.True(On(() => c.Session.QuestCompleted(Market)));
        return On(() => c.Session.Money) - before;
    }

    // ---- in the chain -------------------------------------------------------------------------------------------------------

    [Client070InstallFact]
    public async Task The_offer_follows_the_captains_and_the_chain_goes_on_without_it()
    {
        using Captain c = await Join("tutlater", 17, Before - 1);
        On(() =>
        {
            QuestDefinition fight = Book.Find(Before)!;
            c.Session.StartQuest(fight);
            foreach (QuestItem who in fight.Targets) c.Session.OnSeaNpcSunk(who.Name);
            c.Session.Character.Quests.First(q => q.Id == Before).Count = fight.Count;
            return 0;
        });
        NpcDialogueMessage page = await Talk(c, Verne);
        // a click hands it in, as today
        if (!On(() => c.Session.QuestCompleted(Before))) page = await Page(c, "handed in", () => On(() => { c.Session.OnNpcTalked(Verne); c.Session.Talk(Context.Data.Npcs[Verne]); return 0; }));
        Assert.True(On(() => c.Session.QuestCompleted(Before)));
        Assert.False(On(() => c.Session.QuestActive(NextInChain)), "the chain waits for the answer");
        page = await Say(c, Verne, page, "Go on");
        Assert.StartsWith("Two pirate captains", Says(page));
        page = await Say(c, Verne, await Say(c, Verne, page, "Who?"), "What do they want with me?");
        await Leave(c, Verne, page, "Another time.");
        Assert.True(On(() => c.Session.QuestActive(NextInChain)), "the next task comes with \"Another time.\"");
        Assert.True(On(() => c.Session.QuestAvailable(Book.Find(Market)!)));
        Assert.False(On(() => c.Session.QuestActive(Market)));
    }

    [Client070InstallFact]
    public Task London_pays_and_leads_to_the_first_book_he_signs() => Naming_a_company_pays_and_leads_to_its_book("eic");

    [Client070InstallFact]
    public Task Lisbon_pays_and_leads_to_its_book() => Naming_a_company_pays_and_leads_to_its_book("astrolabe");

    [Client070InstallFact]
    public Task Genoa_pays_and_leads_to_its_book() => Naming_a_company_pays_and_leads_to_its_book("blackpennant");

    private async Task Naming_a_company_pays_and_leads_to_its_book(string key)
    {
        var house = Houses.Single(h => h.Key == key);
        using Captain c = await Join("tutto" + key[..3], 18, Before);
        await Accept(c);
        Assert.Contains("You haven't talked to any of them yet.", Says(await Talk(c, Verne)));
        await Hear(c, house.Speaker);
        Assert.Contains(c.Heard, line => line.Contains("1/3 heard"));
        NpcDialogueMessage page = await Talk(c, Verne);
        Assert.StartsWith("Well?", Says(page));
        // only who has been heard can be named
        Assert.Equal([house.Answer], page.Entries.Select(e => e.Text).Where(t => Houses.Any(h => h.Answer == t)).ToArray());
        Assert.Equal(20000, await Thank(c, await Say(c, Verne, page, house.Answer)));
        Assert.True(On(() => c.Session.QuestActive(house.Name) && c.Session.QuestActive(NextInChain)));
        Assert.All(Houses.Where(h => h.Key != key), other => Assert.False(On(() => c.Session.QuestActive(other.Name))));
        Assert.Contains("company-" + key, On(() => c.Session.Character.StoryChoices.ToList()));
        // the first rank in whichever book ends it
        string joined = key == "eic" ? "astrolabe" : key;
        On(() => { typeof(ClientSession).GetMethod("GrantCompany", Any)!.Invoke(c.Session, [Book.Find(Houses.Single(h => h.Key == joined).First is 9610101 ? 9610101 : Book.Quests.First(q => q.Company == joined && q.CompanyRank == 1).Id)!]); return 0; });
        Assert.True(On(() => c.Session.QuestCompleted(house.Name) && c.Session.CompanyRankOf(joined) == 1));
        Assert.True(await c.Client.PumpUntilAsync(() => c.Heard.Any(line => line.Contains("would like to see the coat")), Wait));
        On(() => { c.Session.Talk(Context.Data.Npcs[Verne]); return 0; });
        Assert.Contains("So that's the coat", On(() => c.Session.CompanyGreeting(Verne)));
    }

    // ---- the Honey Road (here the endings are reported by hand) ----------------------------

    [Client070InstallFact]
    public Task The_honey_road_to_its_end() => Every_ending_of_the_honey_road_is_done_and_pays_the_same("treasure", "All the way to the end", "Deciding to go on.");

    [Client070InstallFact]
    public Task The_honey_road_and_home_early() => Every_ending_of_the_honey_road_is_done_and_pays_the_same("early", "Back already", "I had a bad feeling.");

    [Client070InstallFact]
    public Task The_honey_road_and_a_beating() => Every_ending_of_the_honey_road_is_done_and_pays_the_same("beaten", "Sit down.", "I should have gone home.");

    private async Task Every_ending_of_the_honey_road_is_done_and_pays_the_same(string ending, string first, string answer)
    {
        const int honey = 9640001;
        QuestDefinition step = Book.Find(honey)!;
        var hidden = (IDictionary<int, string>)typeof(QuestBook).GetField("_hidden", Any)!.GetValue(Book)!;
        bool held = On(() => hidden.Remove(honey, out _));
        try
        {
            using Captain c = await Join("tuthon" + ending[..3], 13, 749);
            On(() => { c.Session.ExpeditionEnded(step.Expedition, ending, GameClock.UnixSeconds); return 0; });
            Assert.DoesNotContain(On(() => c.Session.Character.StoryChoices.ToList()), word => word.StartsWith("exp-first-", StringComparison.Ordinal));
            await Talk(c, Verne);
            NpcDialogueMessage page = await Page(c, "the offer", () => On(() => { c.Session.ShowQuestDetails(Verne, step); return 0; }));
            Assert.StartsWith("You beat the poet.", Says(page));
            page = await Say(c, Verne, page, "What sort of walk?");
            page = await Say(c, Verne, page, "And if it goes wrong?");
            c.Client.ChooseOption(Verne, (DialogueAction)page.Entries.First(e => e.Text == "I'll go.").Number);
            Assert.True(await c.Client.PumpUntilAsync(() => On(() => c.Session.QuestActive(honey)), Wait), "not taken");
            int Count() => On(() => c.Session.Character.Quests.First(q => q.Id == honey).Count);
            long now = GameClock.UnixSeconds;
            On(() =>
            {
                c.Session.ExpeditionEnded("another road", ending, now + 1);
                c.Session.ExpeditionEnded(step.Expedition, ending, now - 600);
                return 0;
            });
            Assert.Equal(0, Count());
            On(() =>
            {
                c.Session.ExpeditionEnded(step.Expedition, ending, now + 1);
                c.Session.ExpeditionEnded(step.Expedition, "treasure", now + 1);
                return 0;
            });
            Assert.Equal(1, Count());
            Assert.Equal(["exp-first-" + ending], On(() => c.Session.Character.StoryChoices.Where(word => word.StartsWith("exp-first-", StringComparison.Ordinal)).ToArray()));
            int before = On(() => c.Session.Money);
            page = await Talk(c, Verne);
            Assert.StartsWith(first, Says(page));
            page = await Say(c, Verne, await Say(c, Verne, page, answer), "And now?");
            await Say(c, Verne, page, "Thank you, Verne.");
            Assert.True(On(() => c.Session.QuestCompleted(honey)));
            Assert.Equal(2000, On(() => c.Session.Money) - before);
        }
        finally
        {
            if (held) On(() => { hidden[honey] = "waits for the run"; return 0; });
        }
    }

    [Client070InstallFact]
    public async Task The_expedition_itself_tells_the_task_that_it_is_over()
    {
        const int honey = 9640001;
        Assert.False(Book.IsHidden(honey));
        using Captain c = await Join("tuthonrun", 13, 749);
        On(() => { c.Session.StartQuest(Book.Find(honey)!); return 0; });
        Assert.True(On(() => c.Session.QuestActive(honey)));
        OverlandTrip trip = OverlandDirectory.Of(Context).Book.Trip(Book.Find(honey)!.Expedition)!;
        Assert.True(On(() => c.Session.StartOverland(trip, trip.Fixed.Count)));
        Assert.Equal(0, On(() => c.Session.Character.Quests.First(q => q.Id == honey).Count));
        On(() => { c.Session.OverlandEnds("early", travel: true); return 0; });
        Assert.Equal(1, On(() => c.Session.Character.Quests.First(q => q.Id == honey).Count));
        Assert.Equal(["exp-first-early"], On(() => c.Session.Character.StoryChoices.Where(word => word.StartsWith("exp-first-", StringComparison.Ordinal)).ToArray()));
    }

    // ---- the refusal --------------------------------------------------------------------------------------------------------

    [Client070InstallFact]
    public async Task Refusing_at_once_pays_the_same_and_leaves_the_speakers_to_talk_to()
    {
        using Captain c = await Join("tutno", 18, Before);
        NpcDialogueMessage page = await Offer(c);
        page = await Say(c, Verne, await Say(c, Verne, page, "I'd rather not be talked about."), "Then it's no. I'm my own captain.");
        Assert.Equal(20000, await Thank(c, page));
        Assert.True(On(() => c.Session.QuestActive(NextInChain)));
        Assert.All(Houses, h => Assert.False(On(() => c.Session.QuestActive(h.Name) || c.Session.QuestAvailable(Book.Find(h.Name)!))));
        Assert.Contains("Still your own captain?", On(() => c.Session.CompanyGreeting(Verne)));
        foreach (var house in Houses)
        {
            await Hear(c, house.Speaker);
            page = await Talk(c, house.Speaker);
            Assert.Contains(page.Entries, e => e.Text == "Tell me again about your company.");
            Assert.Equal(Talks(house.Speaker)[0].Instead[2].Says, Says(page));
            page = await Say(c, house.Speaker, page, "Tell me again about your company.");
            Assert.Equal(Talks(house.Speaker).Single(n => n.Id == "what").Says, Says(page));
        }
        // no mark on them, and none left at Verne for the step (the Honey Road, 9640001, is a task of its own)
        Assert.DoesNotContain(On(() => c.Session.QuestMarks()), m => Houses.Any(h => h.Speaker == m.Npc) || m.Quest is >= 9640002 and <= 9640005);
    }

    [Client070InstallFact]
    public async Task Refusing_after_all_three_and_with_the_name_step_open()
    {
        using Captain c = await Join("tutnone", 18, Before);
        await Accept(c);
        foreach (var house in Houses) await Hear(c, house.Speaker);
        NpcDialogueMessage page = await Talk(c, Verne);
        Assert.Equal(3, page.Entries.Count(e => Houses.Any(h => h.Answer == e.Text)));
        page = await Say(c, Verne, page, "If I sign, is that for good?");
        Assert.Equal(20000, await Thank(c, await Say(c, Verne, page, "None of them. I'm my own captain.")));
        Assert.Contains("company-refused", On(() => c.Session.Character.StoryChoices.ToList()));
        Assert.All(Houses, h => Assert.False(On(() => c.Session.QuestActive(h.Name))));

        using Captain d = await Join("tutstay", 18, Before);
        On(() => { d.Session.Character.StoryChoices.AddRange(["heard-eic", "heard-astrolabe", "heard-blackpennant"]); return 0; });
        await Accept(d);
        await Thank(d, await Say(d, Verne, await Talk(d, Verne), "Genoa, the Black Pennant."));
        Assert.True(On(() => d.Session.QuestActive(9640005)));
        // Verne's own page stays in reach; the open step is among his tasks
        await Talk(d, Verne);
        page = await Page(d, "the open step", () => On(() => { d.Session.ShowQuestDetails(Verne, Book.Find(9640005)!); return 0; }));
        Assert.StartsWith("No hurry.", Says(page));
        page = await Say(d, Verne, page, "I've thought about it. I'll stay my own captain.");
        page = await Say(d, Verne, page, "Thank you, Verne.");
        Assert.StartsWith("Still your own captain?", Says(page));
        Assert.False(On(() => d.Session.QuestActive(9640005)));
        Assert.True(On(() => d.Session.QuestCompleted(9640005)));
    }

    /// <summary>Verne names the level he has only to a captain who is below it; a step struck from the log lies ready at Verne's, and he may throw it away there.</summary>
    [Client070InstallFact]
    public async Task Verne_says_what_is_missing_and_keeps_a_note_that_was_struck_from_the_log()
    {
        for (int i = 0; i < Houses.Length; i++)
        {
            var house = Houses[i];
            QuestDefinition step = Book.Find(house.Name)!;
            string skill = Assert.Single(Book.Find(house.First)!.MinSkills).Key;
            using Captain c = await Join("tutdrop" + i, 18, Before);
            On(() => { c.Session.Character.StoryChoices.AddRange(["heard-eic", "heard-astrolabe", "heard-blackpennant"]); return 0; });
            await Accept(c);
            int have = On(() => c.Session.SkillLevel(skill));
            Assert.InRange(have, 0, 9);
            NpcDialogueMessage page = await Talk(c, Verne);
            Assert.Contains(house.Answer, page.Entries.Select(e => e.Text));
            page = await Say(c, Verne, page, house.Answer);
            Assert.Contains($" 10, and yours is {have}. That comes by itself", Says(page));
            Assert.DoesNotContain("{0}", Says(page));
            // with the level there is nothing to say
            On(() => { while (c.Session.SkillLevel(skill) < 10) c.Session.GainSkillExperience(skill, 20_000); return 0; });
            Assert.False(On(() => c.Session.Remembered("short-" + house.Key)));
            await Thank(c, page);
            Assert.True(On(() => c.Session.QuestActive(house.Name)));
            Assert.Contains("They ask for ", step.Journal);

            c.Client.Command($"VoyageLog abandon {house.Name}");
            Assert.True(await c.Client.PumpUntilAsync(() => On(() => !c.Session.QuestActive(house.Name)), Wait), "not dropped: " + string.Join(" | ", c.Heard.TakeLast(3)));
            Assert.Equal([house.Name], On(() => Houses.Where(h => c.Session.QuestAvailable(Book.Find(h.Name)!)).Select(h => h.Name).ToArray()));
            await Talk(c, Verne);
            page = await Page(c, "the note", () => On(() => { c.Session.ShowQuestDetails(Verne, step); return 0; }));
            Assert.StartsWith("Your note about ", Says(page));
            if (i != 1)
            {
                c.Client.ChooseOption(Verne, (DialogueAction)page.Entries.First(e => e.Text == "Yes, please.").Number);
                Assert.True(await c.Client.PumpUntilAsync(() => On(() => c.Session.QuestActive(house.Name)), Wait), "not given back");
                continue;
            }
            int money = On(() => c.Session.Money);
            page = await Say(c, Verne, await Say(c, Verne, page, "No. I'll stay my own captain."), "Thank you, Verne.");
            Assert.StartsWith("Still your own captain?", Says(page));
            Assert.False(On(() => c.Session.QuestActive(house.Name) || c.Session.QuestAvailable(step)));
            Assert.Equal(money, On(() => c.Session.Money));
        }
    }

    [Client070InstallFact]
    public async Task Zita_keeps_her_keg_and_the_other_one_is_free()
    {
        const int athens = 1024001;
        NpcDefinition zita = Context.Data.Npcs[898214];
        SeatBoard board = SeatBoard.Of(Context);
        double Far(OpenVCO.Formats.Navigation.SeatPlace s) => Math.Sqrt(Math.Pow(s.X - zita.X, 2) + Math.Pow(s.Z - zita.Z, 2));
        var kegs = board.Seats(athens).Where(s => Far(s) < 1.7).OrderBy(Far).ToList();
        Assert.Equal(2, kegs.Count);
        Assert.True(Far(kegs[0]) < 0.05 && zita.Sits);
        Assert.Equal(zita.Facing, kegs[0].Heading);
        Assert.Contains(kegs[0].Index, board.Held(athens));
        using Captain c = await Join("tutkeg");
        await Talk(c, zita.Id);
        Assert.True(await c.Client.PumpUntilAsync(() => c.Client.World.Find(zita.Id) is { } seen && seen.Action == Context.Data.Actions.IndexOf("105"), Wait), "she does not sit");
        Assert.NotNull(On(() => c.Session.SitOnSeat(kegs[0].Index)));
        Assert.Null(On(() => c.Session.SitOnSeat(kegs[1].Index)));
    }

    // ---- captains from before ------------------------------------------------------------------------------------------------

    [Client070InstallFact]
    public async Task Old_captains_find_the_step_whatever_they_have_done()
    {
        QuestDefinition market = Book.Find(Market)!;
        using Captain c = await Join("tutold", 17);
        Assert.False(On(() => c.Session.QuestAvailable(market)), "level 17 without the chain is too early");
        On(() => { while (c.Session.VocationLevel < 18) c.Session.GainVocationExperience(20_000); return 0; });
        Assert.True(On(() => c.Session.QuestAvailable(market)));
        // a level far above, the chain left half way, the chain long finished: all the same
        foreach (int[] done in new[] { new[] { 740 }, [749, 755], Enumerable.Range(740, 27).ToArray() })
        {
            On(() => { c.Session.Character.CompletedQuests.Clear(); foreach (int id in done) c.Session.Character.CompletedQuests.Add(new QuestProgress { Id = id, Count = 1 }); return 0; });
            Assert.True(On(() => c.Session.QuestAvailable(market)));
        }
        On(() => { c.Session.Character.CompletedQuests.Clear(); return 0; });
        NpcDialogueMessage page = await Offer(c);
        Assert.StartsWith("People talk about you, Captain.", Says(page));
        // nothing of a chain he never had begins with the refusal
        page = await Say(c, Verne, await Say(c, Verne, page, "I'd rather not be talked about."), "Then it's no. I'm my own captain.");
        await Thank(c, page);
        Assert.False(On(() => c.Session.QuestActive(NextInChain)));
    }

    [Client070InstallFact]
    public async Task A_member_is_paid_and_sent_nowhere_and_the_speakers_know_him()
    {
        using Captain c = await Join("tutmember", 30);
        On(() => { c.Session.Character.Companies["astrolabe"] = new() { Rank = 4, Standing = 300 }; return 0; });
        NpcDialogueMessage page = await Offer(c);
        Assert.StartsWith("Three people have asked me for your name", Says(page));
        Assert.DoesNotContain(page.Entries, e => e.Text == "Who?");
        Assert.Equal(20000, await Thank(c, page));
        Assert.All(Houses, h => Assert.False(On(() => c.Session.QuestActive(h.Name))));
        foreach (var house in Houses)
        {
            // not heard yet: the whole talk, member or not
            Assert.Equal(Talks(house.Speaker)[0].Says, Says(await Talk(c, house.Speaker)));
            await Hear(c, house.Speaker);
            Assert.Equal(Talks(house.Speaker)[0].Instead[house.Key == "astrolabe" ? 0 : 1].Says, Says(await Talk(c, house.Speaker)));
        }
    }

    [Client070InstallFact]
    public async Task The_words_outlive_the_save()
    {
        using (Captain c = await Join("tutsave", 3))
        {
            await Hear(c, 898214);
            Assert.False(On(() => c.Session.QuestAvailable(Book.Find(Market)!)));
        }
        await Task.Delay(500);
        using Captain back = await Join("tutsave");
        Assert.Contains("heard-blackpennant", On(() => back.Session.Character.StoryChoices.ToList()));
        Assert.Contains(await Talk(back, 898214) is { } page ? page.Entries.Select(e => e.Text) : [], t => t == "Tell me again about your company.");
    }

    // ---- the data ------------------------------------------------------------------------------------------------------------

    private List<TalkNode> Talks(int npc) => CompanyBook.For(Context.Settings).Person(npc)!.Talk;

    [Fact]
    public void Every_page_leads_on_and_every_word_is_known()
    {
        var problems = new List<string>();
        List<QuestDefinition> steps = Book.Quests.Where(q => q.Id is >= 9640001 and <= 9640099).ToList();
        Assert.Equal(4, steps.Count(q => q.Id != 9640001));
        var talks = steps.SelectMany(q => new[] { (Who: q.Id + " offer", Talk: q.OfferTalk), (Who: q.Id + " report", Talk: q.DoneTalk) }).Concat(Houses.Select(h => (Who: h.Speaker + "", Talk: Talks(h.Speaker)))).Where(t => t.Talk.Count > 0).ToList();
        var said = talks.SelectMany(t => t.Talk).SelectMany(p => p.Answers).Select(a => a.Remember).Where(w => w.Length > 0).ToHashSet();
        foreach ((string who, List<TalkNode> talk) in talks)
        {
            foreach (TalkNode page in talk)
            {
                foreach (TalkReply answer in page.Answers)
                    if (answer.To is not ("accept" or "leave" or "done") && talk.All(p => p.Id != answer.To)) problems.Add($"{who} {page.Id}: \"{answer.Text}\" leads to {answer.To}");
                if (page.Id != "start" && !talk.Any(q => q.Answers.Any(a => a.To == page.Id))) problems.Add($"{who} {page.Id}: nobody comes here");
                foreach (string word in page.Instead.Select(i => i.When).Concat(page.Answers.Select(a => a.When)).SelectMany(w => w.Split('&')).Where(w => w.Length > 0).Select(w => w.TrimStart('!')))
                    if (!said.Contains(word) && word is not ("member" or "turn1" or "turn2" or "exp-first-treasure" or "exp-first-early" or "exp-first-beaten") && !(word.StartsWith("short-", StringComparison.Ordinal) && Houses.Any(h => h.Key == word[6..])) && !(word[0] == 'q' && int.TryParse(word.AsSpan(1), out int id) && Book.Find(id) != null)
                        && !(word.StartsWith("member-", StringComparison.Ordinal) && Houses.Any(h => h.Key == word[7..]))) problems.Add($"{who} {page.Id}: nobody says {word}");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.All(steps, q => Assert.False(Book.IsHidden(q.Id) && q.WaitsFor.Length == 0, $"{q.Id}: {(Book.IsHidden(q.Id) ? Book.Hidden[q.Id] : "")}"));
        // the chain itself is the one of 0.70
        Assert.Equal((Before + 1, Before), (Book.Find(Before)!.Next, Assert.Single(Book.Find(NextInChain)!.Prerequisites)));
    }

    /// <summary>Three colleagues in nobody's way: on open ground a captain reaches, away from doors, people, boards and rounds, about equally far from Verne.</summary>
    [Client070InstallFact]
    public void The_speakers_stand_in_nobodys_way()
    {
        const int athens = 1024001;
        var shape = new TownSeatPlacementTests.Geometry(Context.Settings.ResourcePath!, athens);
        var ground = MonsterGround.Of(Context.Settings, athens)!;
        List<NpcDefinition> people = Context.Data.Npcs.Values.Where(n => n.Scene == athens).ToList();
        var doors = SceneLinks.Load(Context.Settings).Links.Where(l => l.Scene == athens).ToList();
        NpcDefinition mentor = Context.Data.Npcs[Verne];
        foreach (var house in Houses)
        {
            NpcDefinition who = Context.Data.Npcs[house.Speaker];
            double Far(float x, float z) => Math.Sqrt((x - who.X) * (x - who.X) + (z - who.Z) * (z - who.Z));
            Assert.Equal(athens, who.Scene);
            Assert.True(ground.Grid.IsWalkable(who.X, who.Z) && ground.Reachable(who.X, who.Z), $"{who.Name} is out of reach");
            float floor = shape.Walk(who.X, who.Z, who.Y) ?? float.NaN;
            Assert.True(Math.Abs(floor - who.Y) < 0.06, $"{who.Name} stands at {who.Y}, the ground is at {floor}");
            double way = who.Facing / 10.0 * Math.PI / 180;
            for (double ahead = 0.8; ahead <= 2.4; ahead += 0.4)
                Assert.True(ground.Reachable((float)(who.X + ahead * Math.Sin(way)), (float)(who.Z + ahead * Math.Cos(way))), $"nobody can stand before {who.Name}");
            var standing = OpenVCO.Formats.Navigation.StandingGround.Get(Context.Settings.ResourcePath, athens)!;
            Assert.True(standing.Check(who.X, who.Z, who.Y) is OpenVCO.Formats.Navigation.StandingGround.Fault.None or OpenVCO.Formats.Navigation.StandingGround.Fault.Tight, $"{who.Name}: {standing.Check(who.X, who.Z, who.Y)}");
            Assert.True(standing.ClearAhead(who.X, who.Z, who.Facing, who.Y) >= OpenVCO.Formats.Navigation.StandingGround.FacingClear, $"{who.Name} looks into a wall");
            foreach (NpcDefinition other in people.Where(n => n.Id != who.Id)) Assert.True(Far(other.X, other.Z) >= 3, $"{who.Name} stands {Far(other.X, other.Z):F1} m from {other.Name}");
            foreach (SceneLink door in doors) Assert.True(Far(door.X, door.Z) >= door.Radius + 3, $"{who.Name} stands at the way out {door.Name}");
            foreach (MonsterDefinition guard in Context.Data.Monsters.Values.Where(m => m.Scene == athens)) Assert.True(Far(guard.X, guard.Z) >= 3, $"{who.Name} stands by a guard");
            double steps = Math.Sqrt(Math.Pow(who.X - mentor.X, 2) + Math.Pow(who.Z - mentor.Z, 2));
            output.WriteLine($"{who.Name}: {steps:F1} m from Verne");
            Assert.InRange(steps, 10, 25);
        }
    }

    /// <summary>What the design leaves to a measurement: the Sea Battle level a captain has after 760 when he only does Verne's tasks, and how long
    /// the first voyages to the three halls take (BountyDirectory.Travel: straight lines, a lower bound).</summary>
    [Fact]
    public void Sea_Battle_after_the_chain_and_the_way_to_the_three_halls()
    {
        SeaData sea = SeaNpcs.Load(Context.Settings);
        SeaCombatData combat = SeaContent.Load(Context.Settings);
        ShipCatalogData ships = ShipCatalog.Load(Context.Settings);
        var random = new Random(7);
        foreach (int tier in new[] { 0, 1 })
        {
            (int level, long experience, int seconds, int lost) = (1, 0L, 0, 0);
            foreach (int rank in new[] { 1, 2 })
                for (int sunk = 0, tries = 0; sunk < 10 && tries < 400; tries++)
                {
                    SeaDuelResult duel = SeaBattleSim.Duel(sea, combat, SeaDuelCaptain.OnClass(sea, ships.FindClass(0, tier)!, level), SeaContent.Pirate(combat, 1, 0, "Crete", rank, "Armed", 0f, 0f), random);
                    seconds += duel.Seconds;
                    experience += duel.Experience;
                    while (experience >= Context.Data.Rules.Skills.ExperienceToNext(level)) experience -= Context.Data.Rules.Skills.ExperienceToNext(level++);
                    // from the second rank on they run; the model does not chase them, a captain does
                    if (duel.Won) sunk++; else lost++;
                    if (sunk == 10) output.WriteLine($"MEASURE ship tier {tier}: Sea Battle {level} after 10 armed ships of rank {rank}; {seconds / 60} min of fighting so far, {lost} fights not won");
                    if (tries == 399) output.WriteLine($"MEASURE ship tier {tier}: rank {rank} only {sunk} sunk in 400 fights, Sea Battle {level}");
                }
        }
        BountyDirectory roads = BountyDirectory.Of(Context);
        NpcDefinition verne = Context.Data.Npcs[Verne];
        foreach ((string city, int scene) in new[] { ("Istanbul", 1026001), ("Genoa", 1018001), ("Lisbon", 1011001), ("London", 1007001) })
        {
            NpcDefinition to = Context.Data.Npcs.Values.Where(n => n.Scene == scene && n.Hidden.Length == 0).OrderBy(n => n.Id).First();
            double way = roads.Travel(verne.Scene, verne.X, verne.Z, to.Scene, to.X, to.Z);
            output.WriteLine($"MEASURE Verne to {to.Name} in {city}: {way / 60:0.0} min");
            Assert.True(way < 3600, $"no way or too long a way to {to.Name}");
        }
    }
}
