using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// 0.70 journal objectives parsed past the plain verbs (docs/systems-070.md "Journal objectives"): story instruction sentences
/// behind a level gate, report lists, bare article lists, shopping rounds, silver sums and skill levels.
/// </summary>
[Collection("server")]
public sealed class Journal070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public Journal070Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private QuestBook Book => QuestBook.For(_fixture.Server!.Settings);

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
        return (client, session!);
    }

    [Client070InstallFact]
    public async Task All_NPC_and_quest_text_uses_display_names_and_plain_captions()
    {
        var (client, session) = await JoinAsync("itprose");
        using var joined = client;
        var leaks = new List<string>();
        var internalText = new System.Text.RegularExpressions.Regex(
            @"\\(?:1c|[LE#n])|\$\{|\x03|AskGo\s*ToObj|ShowItem\b|\b(?:SKILL_\w+|US_\w+|SHIP_MOVE|IDName\w*\d+|NpcTxt\d+|CJ\d{6}|Other_\d+|UITEXT\d+|CtrlT\d+)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        void Check(string origin, string text)
        {
            var match = internalText.Match(text);
            if (match.Success) leaks.Add($"{origin} {match.Value}");
        }
        lock (World.Sync)
        {
            foreach (var npc in Context.Data.Npcs.Values)
            {
                Check($"NPC {npc.Id}", npc.Name);
                Check($"NPC {npc.Id}", session.DialogueText(npc.Greeting));
                foreach (var label in npc.Options.Select(o => o.Text).Concat(npc.Extra.Select(o => o.Text)))
                    Check($"NPC {npc.Id}", session.DialogueText(label));
            }
            foreach (var q in Book.Quests)
            {
                Check($"{q.Id} title", session.QuestListTitle(q));
                Check($"{q.Id} offer", session.QuestOffer(q));
                Check($"{q.Id} objective", session.QuestObjective(q));
                Check($"{q.Id} reward", session.QuestReward(q));
                Check($"{q.Id} completion", session.QuestText(q.DoneKey, q.Done));
            }
            _output.WriteLine($"Checked {Book.Quests.Count} quests and {Context.Data.Npcs.Count} NPCs");
            Assert.True(leaks.Count == 0, string.Join(", ", leaks.Take(20)));
            Assert.Equal("Voyage, Grappling and Captain_A", session.DialogueText("skill_navigate, US_HOOK and Captain_A"));
            Assert.Contains("official Authenticator. We", session.QuestOffer(Book.Find(790)!));
            Assert.Contains("Crete Battlefield", session.QuestOffer(Book.Find(804)!));
            Assert.Contains("Cape of Good Hope Battlefield", session.QuestOffer(Book.Find(860)!));
            Assert.Contains("Dakar Exchange's boss to buy", session.QuestOffer(Book.Find(866)!));
            Assert.Contains("raise Grappling to level", session.QuestObjective(Book.Quests.First(q => q.Kind == QuestKind.Skill && q.Skill == "US_HOOK")));
            var multiple = new QuestDefinition { SkillRewards = { ["SKILL_NAVIGATE"] = 500, ["SKILL_SEABATTLE"] = 1200 } };
            Assert.Equal("500 Voyage EXP and 1,200 Sea Battle EXP", session.QuestReward(multiple));
        }
    }

    [Client070InstallFact]
    public void Aiolia_is_the_single_king_on_the_Athens_steps_and_keeps_Valuable_Artwork()
    {
        var city = Context.Data.Npcs.Values.Where(n => n.Scene == 1024001).ToList();
        var king = Assert.Single(city, n => n.Name.Contains("King of Athens") || n.Name.Contains("Aiolia"));
        Assert.Equal("Aiolia, King of Athens", king.Name);
        Assert.Equal(29133, king.Id);
        // on the landing, not half off the step (Soldier96 2026-12-18 REP-01)
        Assert.Equal((67.8f, -62.3f), (king.X, king.Z));
        Assert.InRange(king.Y, 24.9f, 25.2f);
        Assert.Equal(king.Id, Book.Find(518)!.Giver);
        Assert.Equal(king.Id, Book.Find(5180250)!.Target);
        Assert.Contains(king.Options, o => o.Action == DialogueAction.Quests);
        var official = Assert.Single(city, n => n.Name == "Official");
        Assert.Contains(official.Options, o => o.Action == DialogueAction.Nobility);
    }

    [Client070InstallFact]
    public async Task Jarolim_sends_the_player_to_Adis_at_the_port_for_Voyage_experience()
    {
        var (client, session) = await JoinAsync("itjarolim");
        using var joined = client;
        var quest = Book.Find(5160200)!;
        NpcDialogueMessage? page = null;
        client.DialogueOpened += message => { if (message.ObjectId == quest.Giver) page = message; };
        lock (World.Sync)
        {
            // a chain step is offered once the step before it is done (QuestBook.StepReached, 53db545)
            foreach (QuestDefinition before in Book.Quests.Where(q => q.Next == quest.Id))
                session.Character.CompletedQuests.Add(new VoyageCentury.Core.Persistence.QuestProgress { Id = before.Id });
            session.ShowQuestDetails(quest.Giver, quest);
        }
        Assert.True(await client.PumpUntilAsync(() => page != null, Wait));
        string story = page!.Entries[0].Text;
        // the written offer names the next person and his real place (0.70 map2 pin: Adis at the Athens Port)
        Assert.Contains("Adis works at the Athens Port", story);
        Assert.Contains($"{quest.Gold} silver and {quest.Experience} Voyage EXP.", story);
        // the quest log keeps the 0.70 journal line word for word
        Assert.Equal("task:5160200", quest.JournalKey);
        Assert.Contains("decided to turn to his friend Adis for information.", quest.Journal);
        Assert.DoesNotContain("SKILL_", story);
        Assert.DoesNotContain(@"\1c", story);
        Assert.Contains(page.Entries, e => e.Text == "Accept" && e.Number == ClientSession.FirstAcceptOption + Book.IndexOf(quest));
        Assert.Equal("SKILL_NAVIGATE", quest.Skill);
    }

    [Client070InstallFact]
    public void Gate_requirements_take_the_objective_from_the_story_and_keep_the_level()
    {
        var journal = Book.Quests.Where(q => q.Source.StartsWith("Tasks.ini", StringComparison.Ordinal)).ToList();
        int talk = journal.Count(q => q.Kind == QuestKind.Talk);
        _output.WriteLine($"journal quests {journal.Count}: " + string.Join(", ", journal.GroupBy(q => q.Kind).Select(g => $"{g.Key} {g.Count()}")));
        Assert.True(talk <= 120, $"{talk} talk-only steps (217 before round 5)");
        // "Your professon level has to reach 40." + "... Kill Lizard 15, Cave Lizard 15, Poisonous Lizard 15."
        QuestDefinition boots = Book.Find(826)!;
        Assert.Equal(QuestKind.Kill, boots.Kind);
        Assert.Equal(40, boots.MinLevel);
        Assert.Equal(3, boots.Targets.Count);
        Assert.All(boots.Targets, t => Assert.Equal(15, t.Amount));
        // "... defeat the Pirate Sharp Shooter 15. The Pirate Swordsman 15. The Pirate Saberer 15 for each."
        Assert.Equal(3, Book.Find(818)!.Targets.Count);
        // Sea classes: "Go to Cape of Good Hope Battlefield to destroy 1 Cape of Good Hope Pirate Flagship".
        Assert.Equal(QuestKind.Kill, Book.Find(860)!.Kind);
        Assert.Equal("Cape of Good Hope Pirate Flagship", Book.Find(860)!.TargetName);
        // Shopping round over four exchanges, one requirement per article.
        QuestDefinition hydrography = Book.Find(856)!;
        Assert.Equal(QuestKind.Bring, hydrography.Kind);
        Assert.Equal(4, hydrography.Requires.Count);
        Assert.All(hydrography.Requires, r => Assert.Equal(8, r.Amount));
        // Level gates alone are level objectives (round 5).
        Assert.Equal((QuestKind.Level, 40, "PROFESSION"), (Book.Find(781)!.Kind, Book.Find(781)!.Count, Book.Find(781)!.Skill));
    }

    [Client070InstallFact]
    public void Report_lists_bare_articles_silver_sums_and_skill_levels_become_objectives()
    {
        // "Pure iron, 20."
        Assert.Equal((QuestKind.Bring, 20), (Book.Find(14)!.Kind, Book.Find(14)!.Count));
        // "3,000,000 Silver Coins."
        Assert.Equal((QuestKind.Earn, 3_000_000), (Book.Find(131)!.Kind, Book.Find(131)!.Fee));
        // "Make a lobster specimen with 40 shrimp shells and 10,000,000 silver coins."
        QuestDefinition lobster = Book.Find(107)!;
        Assert.Equal((QuestKind.Bring, 40, 10_000_000), (lobster.Kind, lobster.Count, lobster.Fee));
        // "1 Blazingflame Crystal, 1 High Wind Spell, 5 Golds and 1 Turtle Shell"; the spell stays a usable buff article.
        Assert.Equal(4, Book.Find(605)!.Requires.Count);
        Assert.NotNull(Context.Data.Buffs.ForItem("DJ003193"));
        Assert.Equal("Medicine", ItemCatalog.Text("DJ003193", "GoodsType"));
        // "Go to buy: 2 Bananas from Athens, 2 Apples from Barcelona, 2 Herbs from Amsterdam and 2 lots of Rice from Muscat."
        Assert.Equal(4, Book.Find(1526)!.Requires.Count);
        // "increase the shopping skill of Eloquence to at least level 2"; the experience reward moves to SkillRewards.
        QuestDefinition eloquence = Book.Find(754)!;
        Assert.Equal((QuestKind.Skill, "SKILL_SPEECHCRAFT", 2), (eloquence.Kind, eloquence.Skill, eloquence.Count));
        // "Get one pound of sugar. You are not allowed to take it if you already have sugar": the NPC hands it out.
        Assert.Equal(QuestKind.Talk, Book.Find(769)!.Kind);
    }

    [Client070InstallFact]
    public async Task Story_kill_and_skill_objectives_are_counted_and_handed_in()
    {
        (GameClient client, ClientSession s) = await JoinAsync("journalobj");
        using GameClient _ = client;
        QuestDefinition boots = Book.Find(826)!;
        QuestDefinition eloquence = Book.Find(754)!;
        QuestDefinition falcons = Book.Find(842)!;
        int[] lizards;
        lock (World.Sync)
            lizards = boots.Targets.Select(t => Context.Data.Monsters.Values.FirstOrDefault(m => QuestNames.CountsFor(boots, t.Name, m.Name))?.Id ?? 0).ToArray();
        Assert.DoesNotContain(0, lizards);
        lock (World.Sync)
        {
            s.StartQuest(boots);
            s.StartQuest(falcons);
            foreach (int lizard in lizards)
                for (int i = 0; i < 15; i++) s.OnMonsterKilled(lizard);
            for (int i = 0; i < falcons.Count; i++) s.OnSeaNpcSunk("Cape of Good Hope Falcon Armed Ship");
            Assert.Equal(45, s.Character.Quests.First(p => p.Id == boots.Id).Count);
            Assert.Equal(falcons.Count, s.Character.Quests.First(p => p.Id == falcons.Id).Count);
            s.OnNpcTalked(boots.ReturnTo);
            s.OnNpcTalked(falcons.ReturnTo);
            Assert.True(s.QuestCompleted(boots.Id));
            Assert.True(s.QuestCompleted(falcons.Id));

            s.StartQuest(eloquence);
            s.OnNpcTalked(eloquence.ReturnTo);
            Assert.False(s.QuestCompleted(eloquence.Id), "Eloquence 1 handed in a level-2 objective");
            int id = Context.Data.Creation.Skills.IndexOf("SKILL_SPEECHCRAFT");
            SkillEntry? entry = s.Character.Skills.FirstOrDefault(k => k.Id == id);
            if (entry == null) s.Character.Skills.Add(new SkillEntry { Id = id, Level = 2 });
            else entry.Level = 2;
            s.OnNpcTalked(eloquence.ReturnTo);
            Assert.True(s.QuestCompleted(eloquence.Id));
        }
    }
}
