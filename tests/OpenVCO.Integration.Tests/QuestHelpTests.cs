using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Formats.Scenes;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>What the owner asked for on 2026-12-29: Verne's stories come into the Voyage Log by themselves, a company's task says what
/// it pays before it is taken, and the companies' people are on the city's map and in the list of people, with a way to each.</summary>
[Collection("server")]
public sealed class QuestHelpTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);
    private ServerContext Context => fixture.Server!.Context;
    private World World => Context.World;

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private async Task<(GameClient Client, ClientSession Session, List<string> Heard)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070, DrawsItemModels = true, OpensRooms = true });
        var heard = new List<string>();
        client.SystemMessageReceived += m => heard.Add(m.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession session;
        lock (World.Sync) session = World.Sessions.Last(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
        return (client, session, heard);
    }

    private T On<T>(Func<T> act) { lock (World.Sync) return act(); }

    private static int[] Stories(ClientSession s) => s.Character.Quests.Select(q => q.Id).Where(id => id is >= 741 and <= 766 or >= 806 and <= 880).Order().ToArray();

    [Client070InstallFact]
    public async Task Vernes_stories_come_into_the_log_by_themselves()
    {
        string account = "vernelog" + Random.Shared.Next(1000, 9999);
        var (client, s, heard) = await JoinAsync(account);
        using (client)
        {
            Assert.Empty(On(() => Stories(s)));
            // an old captain with the profession line done and every story of his level open: one, not a dozen
            On(() =>
            {
                s.Character.Quests.Clear();
                for (int id = 740; id <= 766; id++) s.Character.CompletedQuests.Add(new QuestProgress { Id = id, Count = 1 });
                Research070Helpers.SetVocation(Context, s, 90);
                s.RefreshStats();
                return 0;
            });
            int open = On(() => QuestBook.For(Context.Settings).Quests.Count(q => q.Giver == 28047 && q.Category == "Hunting Quest" && s.QuestAvailable(q)));
            Assert.True(open > 3, $"only {open} stories open: the test proves nothing");
            On(() => { s.AddVerneStories(); s.AddVerneStories(); return 0; });
            int first = Assert.Single(On(() => Stories(s)));
            Assert.True(await client.PumpUntilAsync(() => heard.Any(h => h.StartsWith("New from Verne in your Voyage Log:", StringComparison.Ordinal)), Wait), string.Join(" | ", heard));
            output.WriteLine($"{open} open, added {first}: {heard.Last(h => h.Contains("Verne"))}");
            Assert.Single(heard, h => h.StartsWith("New from Verne", StringComparison.Ordinal));
            Assert.DoesNotContain(heard, h => h.StartsWith("Task accepted", StringComparison.Ordinal) && !h.Contains("Birth"));

            // dropped: it stays away, Verne still offers it, and taking it there forgets the refusal
            On(() => { s.VoyageLog(["VoyageLog", "abandon", first.ToString()]); s.AddVerneStories(); return 0; });
            int second = Assert.Single(On(() => Stories(s)));
            Assert.NotEqual(first, second);
            QuestDefinition dropped = QuestBook.For(Context.Settings).Find(first)!;
            Assert.True(On(() => s.QuestAvailable(dropped)));
            On(() => { s.StartQuest(dropped); return 0; });
            Assert.True(On(() => s.QuestActive(first)));
            Assert.DoesNotContain(first, On(() => s.Character.DroppedStories));

            // a full log is left alone
            On(() =>
            {
                s.Character.Quests.Clear();
                foreach (QuestDefinition q in QuestBook.For(Context.Settings).Quests.Where(q => q.Giver != 28047).Take(ClientSession.StoriesUpToTasks)) s.Character.Quests.Add(new QuestProgress { Id = q.Id });
                s.AddVerneStories();
                return 0;
            });
            Assert.Empty(On(() => Stories(s)));
        }
    }

    [Fact]
    public void An_old_save_without_dropped_stories_loads()
        => Assert.Empty(JsonSerializer.Deserialize<CharacterRecord>("{\"Name\":\"Old\"}")!.DroppedStories);

    [Client070InstallFact]
    public async Task A_companys_task_says_what_it_pays_in_the_old_window_too()
    {
        var (client, s, heard) = await JoinAsync("oldwindowpay");
        using (client)
        {
            var seen = new List<NpcDialogueMessage>();
            client.DialogueOpened += seen.Add;
            QuestBook book = QuestBook.For(Context.Settings);
            On(() => { foreach (string skill in Context.Data.Creation.Skills) Research070Helpers.SetSkill(Context, s, skill, 35); return 0; });
            // the first task of each company, and the page on which it can be taken
            foreach (string company in new[] { "eic", "astrolabe", "blackpennant" })
            {
                QuestDefinition quest = On(() => book.Quests.First(q => q.Company == company && q.OfferTalk.Any(page => page.Answers.Any(a => a.To == "accept")) && !book.IsHidden(q.Id) && s.QuestAvailable(q)));
                QuestDefinition whole = On(() => s.WholeTask(quest));
                string pays = On(() => s.QuestReward(whole));
                output.WriteLine($"{quest.Id} {quest.Name}: {pays}");
                Assert.Contains("standing with the", pays);
                Assert.Equal(quest.Next != 0, whole.Parts > 1);
                NpcDefinition npc = Context.Data.Npcs[quest.Giver];
                await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
                client.Say("/go " + npc.Scene);
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == npc.Scene && client.World.Self.MoveCount > 0, Wait), $"scene {npc.Scene}: {string.Join(" | ", heard.TakeLast(4))}");
                client.Say(FormattableString.Invariant($"/tp {npc.X + 1} {npc.Z}"));
                Assert.True(await client.PumpUntilAsync(() => On(() => s.InTalkReach(npc.X, npc.Z)), Wait), "not beside " + npc.Name);
                seen.Clear();
                On(() => { s.OnNpcTalked(npc.Id); s.Talk(npc); seen.Clear(); s.ShowQuestDetails(npc.Id, quest); return 0; });
                HashSet<string> away = quest.OfferTalk.SelectMany(page => page.Answers).Where(a => a.To == "leave").Select(a => a.Text).ToHashSet();
                for (int step = 0; step < 20; step++)
                {
                    Assert.True(await client.PumpUntilAsync(() => seen.Any(m => m.Entries.Any(e => e.Number >= ClientSession.FirstStoryOption && e.Number < ClientSession.FirstStoryOption + 2 * ClientSession.StoryAnswers)), Wait), "no page");
                    NpcDialogueMessage page = seen[^1];
                    if (page.Entries.Any(e => e.Text.Contains(" Reward: ", StringComparison.Ordinal))) break;
                    Assert.True(step < 19, "never said what it pays");
                    seen.Clear();
                    client.ChooseOption(npc.Id, (DialogueAction)page.Entries.First(e => e.Number >= ClientSession.FirstStoryOption && e.Number < ClientSession.FirstStoryOption + 2 * ClientSession.StoryAnswers && !away.Contains(e.Text)).Number);
                }
            }
        }
    }

    /// <summary>Every company task offered pays something that its offer names, the three forks aside that pay in the way chosen.</summary>
    [Client070InstallFact]
    public async Task No_companys_task_is_offered_without_naming_its_reward()
    {
        var (client, s, _) = await JoinAsync("companypay");
        using (client)
        {
            int[] forks = [9611101, 9621201, 9631101];
            var silent = On(() => QuestBook.For(Context.Settings).Quests.Where(q => q.Company.Length > 0 && q.Giver != 0 && s.QuestReward(s.WholeTask(q)).Length == 0).Select(q => q.Id).ToList());
            Assert.Equal(forks, silent.Order());
        }
    }

    /// <summary>Where each of them must be found: the city he lives in, by the people themselves.</summary>
    [Client070InstallFact]
    public async Task The_companies_people_are_on_the_map_and_in_the_list_with_a_way()
    {
        var (client, s, _) = await JoinAsync("companyplaces");
        using (client)
        {
            CompanyBook book = CompanyBook.For(Context.Settings);
            RoomCatalog rooms = RoomCatalog.Load(Context.Settings);
            var wrong = new List<string>();
            var streets = new Dictionary<int, List<int>>();
            int houses = 0;
            foreach (CompanyPerson person in book.Companies.SelectMany(c => c.People))
            {
                if (!Context.Data.Npcs.TryGetValue(person.Id, out NpcDefinition? npc) || npc.Story.Count > 0 || RoomCatalog.Private(npc.Scene)) continue;
                int street = rooms.Of(npc.Scene)?.Door?.Scene ?? npc.Scene;
                if (!streets.TryGetValue(street, out var at)) streets[street] = at = [];
                at.Add(person.Id);
            }
            foreach ((int street, List<int> people) in streets.OrderBy(e => e.Key))
            {
                client.Say("/go " + street);
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == street && client.World.Self.MoveCount > 0, Wait), "scene " + street);
                Assert.True(await client.PumpUntilAsync(() => people.All(id => NpcPlaces.From(client)?.Any(p => p.Id == id) == true), Wait), $"{street}: not all of {string.Join(",", people)} sent");
                var (x, z) = client.World.Self.PositionAt(GameClient.Now);
                List<NpcListing> list = NpcDirectory.Build(LazyAtlas.Value, street, x, z, null, null, NpcPlaces.From(client));
                List<CompanyMark> marks = NpcDirectory.CompanyMarks(LazyAtlas.Value, street, list);
                foreach (CompanyMark mark in marks) output.WriteLine($"{street} {mark.Company} {(mark.House ? "house" : "person")} ({mark.X:0},{mark.Z:0}): {string.Join("; ", mark.People.Select(n => n.Label))}");
                foreach (int id in people)
                {
                    NpcListing? row = list.Find(n => n.Id == id);
                    if (row == null) { wrong.Add($"{street}: {id} is not in the list"); continue; }
                    if (row.Group != NpcGroup.Companies || row.Service.Length == 0) wrong.Add($"{street}: {row.Label} is listed under {row.Group}");
                    if (!row.Reachable) wrong.Add($"{street}: no way to {row.Label}");
                    if (row.Service.Length > 0 && marks.Exists(m => m.House && m.Company == row.Service) && row.Scene == street) continue; // the company's mark is its house
                    if (!marks.Any(m => m.People.Any(n => n.Id == id))) wrong.Add($"{street}: {row.Label} has no mark");
                }
                // where a company has its house, its one mark stands at that door and lists who is inside
                foreach (CompanyDefinition company in book.Companies.Where(c => rooms.Of(c.Hall)?.Door?.Scene == street))
                {
                    houses++;
                    SceneLink door = SceneLinks.Load(Context.Settings).Links.Single(l => l.Scene == street && l.TargetScene == company.Hall);
                    var its = marks.Where(m => m.Company == company.Name).ToList();
                    if (its.Count != 1 || !its[0].House || Math.Abs(its[0].X - door.X) > 0.1f || Math.Abs(its[0].Z - door.Z) > 0.1f || its[0].People.Exists(n => n.Scene != company.Hall))
                        wrong.Add($"{street}: {company.Name} is marked at {string.Join(" and ", its.Select(m => $"{m.X:0.0}, {m.Z:0.0} ({m.People[0].Label})"))}; its door is at {door.X:0.0}, {door.Z:0.0}");
                }
                // nobody of a story's own room is given away
                wrong.AddRange(list.Where(n => RoomCatalog.Private(n.Scene)).Select(n => $"{street}: {n.Label} stands in a story's room"));
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            Assert.Equal(3, houses);
        }
    }
}
