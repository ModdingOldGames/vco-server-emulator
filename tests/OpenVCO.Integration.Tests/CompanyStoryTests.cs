using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Formats.Scenes;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The companies' stories (docs/design/company-quests-facts.md): what is open today can be played from the first word to
/// the last open rank, talks and all.</summary>
[Collection("server")]
public sealed class CompanyStoryTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);
    private World World => fixture.Server!.Context.World;

    // ---- played ------------------------------------------------------------------------------------------------------------

    private sealed class Player : IDisposable
    {
        public required GameClient Client { get; init; }
        public ClientSession Session { get; set; } = null!;
        public List<(JsonElement Page, NpcDialogueMessage? Message)> Seen { get; } = [];
        public List<string> Heard { get; } = [];
        private readonly StringBuilder _piece = new();

        public void OnScript(string text)
        {
            ScriptCommand command = ScriptCommand.Parse(text);
            if (command.Verb != "NpcPage") return;
            if (command.Words[1] == "0") _piece.Clear();
            _piece.Append(command.Words[3]);
            if (_piece.Length == int.Parse(command.Words[2]))
                Seen.Add((JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(_piece.ToString())), null));
        }

        public string State(string name) => Client.World.Table("Room_States")?.Rows.LastOrDefault(r => (string)r[0] == name)?[1] as string ?? "";
        public void Dispose() => Client.Dispose();
    }

    private async Task<Player> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070, OpensRooms = true });
        var player = new Player { Client = client };
        client.ScriptReceived += m => player.OnScript(m.Text);
        client.DialogueOpened += m => player.Seen.Add((default, m));
        client.SystemMessageReceived += m => player.Heard.Add(m.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        lock (World.Sync) player.Session = World.Sessions.Last(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
        client.Command("Talk window new");
        Assert.True(await client.PumpUntilAsync(() => player.Session.TalkPages, Wait), "the server did not take the new window");
        return player;
    }

    private static async Task<NpcDialogueMessage> Next(Player p, string what, Action act)
    {
        p.Seen.Clear();
        act();
        Assert.True(await p.Client.PumpUntilAsync(() => p.Seen.Any(s => s.Message != null), Wait), $"{what}: no page; heard: {string.Join(" | ", p.Heard.TakeLast(5))}");
        return p.Seen.First(s => s.Message != null).Message!;
    }

    private async Task Beside(Player p, int npcId)
    {
        NpcDefinition npc = fixture.Server!.Context.Data.Npcs[npcId];
        // already there: a second "/go" would load the scene again in the middle of the talk
        if (On(() => p.Session.InWorld && p.Session.Scene == npc.Scene && p.Session.InTalkReach(npc.X, npc.Z))) return;
        if (!On(() => p.Session.InWorld && p.Session.Scene == npc.Scene)) p.Client.Say("/go " + npc.Scene);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == npc.Scene && p.Client.World.Self.MoveCount > 0, Wait), "scene " + npc.Scene);
        double way = npc.Facing / 10.0 * Math.PI / 180;
        p.Client.Say(FormattableString.Invariant($"/tp {npc.X + 1.2 * Math.Sin(way)} {npc.Z + 1.2 * Math.Cos(way)}"));
        Assert.True(await p.Client.PumpUntilAsync(() => { lock (World.Sync) return p.Session.InWorld && p.Session.Scene == npc.Scene && p.Session.InTalkReach(npc.X, npc.Z); }, Wait), $"not beside {npc.Name}");
    }

    /// <summary>Reads a conversation in the window from its first page to its end, by the answers the captain is shown.</summary>
    private async Task Converse(Player p, int npc, QuestDefinition quest, bool offer, NpcDialogueMessage first)
    {
        List<TalkNode> talk = offer ? quest.OfferTalk : quest.DoneTalk;
        string end = offer ? "accept" : "done";
        // how far each page is from the end
        var far = new Dictionary<string, int> { [end] = 0 };
        for (int step = 1; step <= talk.Count; step++)
            foreach (TalkNode page in talk)
                if (!far.ContainsKey(page.Id) && page.Answers.Any(a => far.GetValueOrDefault(a.To, 99) == step - 1)) far[page.Id] = step;
        NpcDialogueMessage message = first;
        string at = "start";
        for (int turn = 0; turn < 40; turn++)
        {
            TalkNode page = talk.Single(n => n.Id == at);
            (int Number, TalkReply Answer) best = message.Entries.Where(e => e.Number >= ClientSession.FirstStoryOption)
                .SelectMany(e => page.Answers.Where(a => a.Text == e.Text && far.ContainsKey(a.To)).Select(a => (e.Number, a))).OrderBy(x => far[x.a.To]).FirstOrDefault();
            Assert.True(best.Answer != null, $"{quest.Id} {at}: no answer leads on; shown: {string.Join(" / ", message.Entries.Select(e => e.Text))}");
            if (best.Answer!.To == end)
            {
                p.Seen.Clear();
                p.Client.ChooseOption(npc, (DialogueAction)best.Number);
                Func<bool> done = offer ? () => p.Session.QuestActive(quest.Id) || p.Session.QuestCompleted(quest.Id) : () => p.Session.QuestCompleted(quest.Id);
                Assert.True(await p.Client.PumpUntilAsync(() => { lock (World.Sync) return done(); }, Wait), $"{quest.Id}: \"{best.Answer.Text}\" did not end it; heard: {string.Join(" | ", p.Heard.TakeLast(5))}");
                // the reward's page belongs to this talk, not to the next one
                Assert.True(await p.Client.PumpUntilAsync(() => p.Seen.Any(m => m.Message != null), Wait), $"{quest.Id}: no page after the last answer");
                return;
            }
            at = best.Answer.To;
            message = await Next(p, $"{quest.Id} {at}", () => p.Client.ChooseOption(npc, (DialogueAction)best.Number));
        }
        Assert.Fail($"{quest.Id}: the conversation does not end");
    }

    private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private void Give(ClientSession s, string item, int amount)
    {
        if (amount > 0) Assert.True((bool)typeof(ClientSession).GetMethod("ReceiveIntoBag", Any)!.Invoke(s, [item, fixture.Server!.Context.Data.PhotoOf(item), amount, "(story test)", null])!, "no room for " + item);
    }

    /// <summary>The deed between two talks, credited where the game credits it.</summary>
    private void Do(ClientSession s, QuestDefinition quest)
    {
        ServerContext context = fixture.Server!.Context;
        switch (quest.Kind)
        {
            case QuestKind.Kill:
                foreach ((string name, int count) in quest.Targets.Count > 0 ? quest.Targets.Select(t => (t.Name, Math.Max(1, t.Amount))) : [(quest.TargetName, quest.Count)])
                {
                    MonsterDefinition? land = context.Data.Monsters.Values.Where(m => QuestNames.Matches(name, m.Name)).MinBy(m => m.Id);
                    foreach (QuestItem item in quest.Requires) Give(s, item.Name, Math.Max(1, item.Amount) - s.Owned(item.Name));
                    for (int i = 0; i < count; i++) if (land != null) s.OnMonsterKilled(land.Id); else s.OnSeaNpcSunk(name);
                }
                break;
            case QuestKind.Board: for (int i = 0; i < Math.Max(1, quest.Count); i++) s.OnBoardingWon(quest.TargetName); break;
            case QuestKind.Visit: s.OnSceneVisited(quest.Scene); break;
            case QuestKind.Discovery: (s.Character.AuthenticatedDiscoveries ??= []).Add(quest.DiscoveryId); break;
            case QuestKind.Bring when quest.Item != "OVR407": Give(s, quest.Item, quest.Count - s.Owned(quest.Item)); break;
            case QuestKind.Dig:
                typeof(ClientSession).GetMethod("DigForQuest", Any)!.Invoke(s, [quest, s.Character.Quests.First(q => q.Id == quest.Id), TreasureBook.For(context.Settings).Spots[quest.Spot]]);
                break;
            case QuestKind.Sell:
                s.TalkingTo = quest.Target;
                typeof(ClientSession).GetMethod("CountSale", Any)!.Invoke(s, [new ItemStack { Name = quest.Item, Cost = 100 }, 100, quest.Count]);
                Assert.True(s.QuestActive(quest.Id), $"{quest.Id}: goods sold without profit counted");
                typeof(ClientSession).GetMethod("CountSale", Any)!.Invoke(s, [new ItemStack { Name = quest.Item, Cost = 100 }, 140, quest.Count]);
                break;
        }
    }

    [Client070InstallFact]
    public Task The_East_India_Company_plays_to_Supercargo() => Play("eic", "storyeic", 9610402, 9611504, "OVR413");

    [Client070InstallFact]
    public Task The_Astrolabe_Society_plays_to_Sounder() => Play("astrolabe", "storyastro", 9620402, 9621504, "OVR423");

    [Client070InstallFact]
    public Task The_Black_Pennant_plays_to_Gun_Captain() => Play("blackpennant", "storypennant", 9630402, 9631504, "OVR433");

    /// <summary>The oath of rank 7 ("From now on it is one"): the other two houses offer nothing new, one's own goes on.</summary>
    [Client070InstallFact]
    public async Task From_rank_seven_on_a_captain_serves_one_house()
    {
        using Player p = await JoinAsync("storyoath");
        QuestBook book = QuestBook.For(fixture.Server!.Context.Settings);
        bool Offered(int id) => On(() => p.Session.QuestAvailable(book.Find(id)!));
        On(() =>
        {
            foreach (string skill in new[] { "SKILL_NAVIGATE", "SKILL_SEABATTLE", "SKILL_SPEECHCRAFT" }) Research070Helpers.SetSkill(fixture.Server!.Context, p.Session, skill, 35);
            p.Session.Character.Companies["astrolabe"] = new() { Rank = 6, Standing = 900 };
            return 0;
        });
        Assert.True(Offered(9610101) && Offered(9630101), "both houses take a captain of rank 6 elsewhere");
        On(() => { p.Session.Character.Companies["astrolabe"].Rank = 7; return 0; });
        Assert.False(Offered(9630101));
        Assert.False(Offered(9610101));
        Assert.False(On(() => p.Session.SwornElsewhere("astrolabe")));
        // who already has the rank in two houses is served in both
        On(() => { p.Session.Character.Companies["blackpennant"] = new() { Rank = 7, Standing = 900 }; return 0; });
        Assert.False(On(() => p.Session.SwornElsewhere("astrolabe")));
        Assert.True(On(() => p.Session.SwornElsewhere("eic")) && !On(() => p.Session.SwornElsewhere("blackpennant")));
    }

    /// <summary>The oath can be left and taken again: the rank below it meanwhile, all else kept, nothing given twice.</summary>
    [Client070InstallFact]
    public async Task An_oath_can_be_left_and_sworn_again()
    {
        using Player p = await JoinAsync("storyleave");
        ServerContext context = fixture.Server!.Context;
        CompanyBook companies = CompanyBook.For(context.Settings);
        On(() => { foreach (string skill in new[] { "SKILL_NAVIGATE", "SKILL_SEABATTLE", "SKILL_SPEECHCRAFT" }) Research070Helpers.SetSkill(context, p.Session, skill, 35); return 0; });
        foreach (CompanyDefinition house in companies.Companies)
        {
            string other = companies.Companies.First(c => c.Key != house.Key).Key;
            CompanyStanding mine = On(() => p.Session.Character.Companies[house.Key] = new() { Rank = 8, Standing = 1100 });
            int bag = On(() => p.Session.Character.Items.Count);
            await Beside(p, house.Leader);
            NpcDialogueMessage first = await Next(p, "greeting", () => On(() => { p.Session.Talk(context.Data.Npcs[house.Leader]); return 0; }));
            Assert.Contains(first.Entries, e => e.Number == ClientSession.OathOption);
            // "Not yet." changes nothing
            NpcDialogueMessage ask = await Next(p, "asked", () => p.Client.ChooseOption(house.Leader, (DialogueAction)ClientSession.OathOption));
            p.Client.ChooseOption(house.Leader, (DialogueAction)ask.Entries.Single(e => e.Text == "Not yet.").Number);
            await p.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(200));
            Assert.Equal(8, On(() => mine.Rank));
            async Task Yes(string what)
            {
                await Next(p, "greeting", () => On(() => { p.Session.Talk(context.Data.Npcs[house.Leader]); return 0; }));
                NpcDialogueMessage page = await Next(p, what, () => p.Client.ChooseOption(house.Leader, (DialogueAction)ClientSession.OathOption));
                await Next(p, what + " yes", () => p.Client.ChooseOption(house.Leader, (DialogueAction)page.Entries.First(e => e.Number >= ClientSession.FirstStoryOption && e.Number < ClientSession.FirstStoryOption + 10).Number));
            }
            await Yes("release");
            Assert.Equal((6, 8, 1100), On(() => (mine.Rank, mine.Held, mine.Standing)));
            Assert.False(On(() => p.Session.SwornElsewhere(other)));
            await Yes("return");
            Assert.Equal((8, 0, 1100), On(() => (mine.Rank, mine.Held, mine.Standing)));
            Assert.True(On(() => p.Session.SwornElsewhere(other)));
            Assert.Equal(bag, On(() => p.Session.Character.Items.Count));
            On(() => p.Session.Character.Companies.Remove(house.Key));
        }
    }

    /// <summary>Before rank 7 the leader says in plain words what the oath closes, and "Not yet." leaves the task open.</summary>
    [Fact]
    public void The_oath_is_explained_before_it_is_taken()
    {
        QuestBook book = QuestBook.For(fixture.Server!.Context.Settings);
        CompanyBook companies = CompanyBook.For(fixture.Server!.Context.Settings);
        List<QuestDefinition> oaths = book.Quests.Where(q => q.CompanyRank == companies.OathRank).ToList();
        Assert.Equal(3, oaths.Count);
        foreach (QuestDefinition quest in oaths)
            foreach (TalkNode page in quest.DoneTalk.Where(n => n.Answers.Any(a => a.To == "done")))
            {
                Assert.Contains("the other two", page.Says);
                Assert.Contains(page.Answers, a => a is { Text: "Not yet.", To: "leave" });
            }
    }

    /// <summary>With the standing too low for the next task the leader says so and names who has work.</summary>
    [Client070InstallFact]
    public async Task A_leader_says_when_standing_is_missing()
    {
        using Player p = await JoinAsync("storyshort");
        QuestBook book = QuestBook.For(fixture.Server!.Context.Settings);
        On(() =>
        {
            Research070Helpers.SetSkill(fixture.Server!.Context, p.Session, "SKILL_NAVIGATE", 100);
            p.Session.Character.Companies["astrolabe"] = new() { Rank = 4, Standing = 280 };
            foreach (QuestDefinition q in book.Quests.Where(q => q.Company == "astrolabe" && q.Id < 9620504)) p.Session.Character.CompletedQuests.Add(new QuestProgress { Id = q.Id, Count = 1 });
            return 0;
        });
        string said = On(() => p.Session.CompanyGreeting(898101))!;
        Assert.Contains("a little more standing", said);
        Assert.DoesNotContain("{0}", said);
        output.WriteLine(said);
        On(() => { p.Session.Character.Companies["astrolabe"].Standing = 420; return 0; });
        Assert.DoesNotContain("a little more standing", On(() => p.Session.CompanyGreeting(898101)) ?? "");
    }

    private async Task Play(string company, string account, int lastOfTheStory, int lastOfTheSideStory, string coat)
    {
        using Player p = await JoinAsync(account);
        ServerContext context = fixture.Server!.Context;
        ClientSession s = p.Session;
        QuestBook book = QuestBook.For(context.Settings);
        CompanyDefinition house = CompanyBook.For(context.Settings).Find(company)!;
        lock (World.Sync)
        {
            foreach (string skill in new[] { house.MainSkill, house.SecondSkill == "WEAPON" ? "SKILL_FALCHION" : house.SecondSkill }) Research070Helpers.SetSkill(context, s, skill, 35);
            s.SetMoney(500_000);
        }
        var played = new List<int>();
        for (int round = 0; round < 60; round++)
        {
            QuestDefinition? quest;
            lock (World.Sync)
                quest = book.Quests.FirstOrDefault(q => q.Company == company && s.QuestActive(q.Id))
                    ?? book.Quests.FirstOrDefault(q => q.Company == company && !book.IsHidden(q.Id) && q.Giver != 0 && s.QuestAvailable(q));
            if (quest == null) break;
            if (!On(() => s.QuestActive(quest.Id)))
            {
                await Beside(p, quest.Giver);
                await Next(p, $"{quest.Id} greeting", () => On(() => { s.OnNpcTalked(quest.Giver); s.Talk(context.Data.Npcs[quest.Giver]); return 0; }));
                NpcDialogueMessage list = await Next(p, $"{quest.Id} tasks", () => p.Client.ChooseOption(quest.Giver, DialogueAction.Quests));
                int option = ClientSession.FirstQuestOption + book.Quests.ToList().IndexOf(quest);
                Assert.True(list.Entries.Any(e => e.Number == option), $"{quest.Id} is not among {string.Join(" / ", list.Entries.Select(e => e.Text))}");
                await Converse(p, quest.Giver, quest, true, await Next(p, $"{quest.Id} offer", () => p.Client.ChooseOption(quest.Giver, (DialogueAction)option)));
            }
            // a trader sells what the task asks for, and no more, to a captain without the Purchasing level for it
            if (quest.Kind == QuestKind.Sell && quest.Item == "IDName00003502")
            {
                Assert.InRange(On(() => s.TradeGoodsOffer(quest.Item)), 1, quest.Count);
                Assert.Equal(0, On(() => s.TradeGoodsOffer("IDName00003447")));
            }
            if (quest.Item == "OVR407") await FindTheKegLid(p);
            On(() => { Do(s, quest); return 0; });
            if (!On(() => s.QuestCompleted(quest.Id)))
            {
                NpcDefinition who = context.Data.Npcs[quest.ReturnTo];
                await Beside(p, who.Id);
                NpcDialogueMessage first = await Next(p, $"{quest.Id} hand-in at {who.Name}", () => On(() => { s.OnNpcTalked(who.Id); s.Talk(who); return 0; }));
                if (quest.DoneTalk.Count > 0) await Converse(p, who.Id, quest, false, first);
            }
            Assert.True(On(() => s.QuestCompleted(quest.Id)), $"{quest.Id} {quest.Name} is not done; heard: {string.Join(" | ", p.Heard.TakeLast(5))}");
            played.Add(quest.Id);
        }
        output.WriteLine($"{company}: {string.Join(", ", played)}; standing {On(() => s.Character.Companies[company].Standing)}");
        Assert.Contains(lastOfTheStory, played);
        Assert.Contains(lastOfTheSideStory, played);
        Assert.Equal(3, On(() => s.Character.Companies[company].Rank));
        Assert.True(On(() => s.Owned(coat)) > 0, "no " + coat);
        // nothing of a story is left in the bag
        Assert.DoesNotContain(new[] { "OVR401", "OVR402", "OVR403", "OVR404", "OVR405", "OVR406", "OVR407", "OVR408" }, item => On(() => s.Owned(item)) > 0);
        // the hall shows it to him
        // the plates hang in the great astrolabe; the hall as first delivered has five frames for them
        string state = company switch { "eic" => "empty_hold", "astrolabe" => Rooms.Get(house.Hall)!.State("great_astrolabe") != null ? "great_astrolabe" : "five_plates", _ => "pennants" };
        p.Client.Say("/go " + house.Hall);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == house.Hall && p.State(state) == (company == "blackpennant" ? "3" : "1"), Wait), $"{state} shows \"{p.State(state)}\"");
    }

    /// <summary>The marked keg on the Two Sisters: found once it is looked for, and again by a captain who has lost the lid.</summary>
    private async Task FindTheKegLid(Player p)
    {
        const int Hulk = 1990011;
        p.Client.Say("/go " + Hulk);
        Assert.True(await p.Client.PumpUntilAsync(() => { lock (World.Sync) return p.Client.World.SceneId == Hulk && p.Session.InWorld && p.Session.Scene == Hulk; }, Wait), "not on the hulk");
        On(() =>
        {
            RoomFile room = Rooms.Get(Hulk)!;
            RoomDirectory rooms = RoomDirectory.Of(fixture.Server!.Context);
            RoomTrigger keg = room.Triggers.Single(t => t.Id == "open_keg_2");
            Assert.True(rooms.Fire(p.Session, room, keg));
            Assert.Equal(1, p.Session.Owned("OVR407"));
            p.Session.TakeOwned("OVR407", 1, "(lost)");
            Assert.True(rooms.Set(p.Session, room, p.Session.Copy, [("keg_2", "shut")]));
            Assert.True(rooms.Fire(p.Session, room, keg));
            Assert.Equal(1, p.Session.Owned("OVR407"));
            return 0;
        });
    }

    private T On<T>(Func<T> action) { lock (World.Sync) return action(); }
}
