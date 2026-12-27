using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// 0.70 journal round 5 (docs/instances-colonies-arenas.md section 3): level objectives, stunt objectives, articles the
/// client names under other words or not at all, monsters the journal names that nobody placed, quest-article drops and
/// the three spiders of quest 837.
/// </summary>
[Collection("server")]
public sealed class JournalObjectivesTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public JournalObjectivesTests(ServerFixture fixture, ITestOutputHelper output)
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

    private static void SetSkill(ClientSession s, ServerContext context, string key, int level)
    {
        int id = context.Data.Creation.Skills.IndexOf(key);
        SkillEntry? entry = s.Character.Skills.FirstOrDefault(k => k.Id == id);
        if (entry == null) s.Character.Skills.Add(new SkillEntry { Id = id, Level = level });
        else entry.Level = level;
    }

    [Client070InstallFact]
    public void Talk_only_steps_are_level_gates_stories_and_sea_fights_only()
    {
        var journal = Book.Quests.Where(q => q.Source.StartsWith("Tasks.ini", StringComparison.Ordinal)).ToList();
        _output.WriteLine(string.Join(", ", journal.GroupBy(q => q.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
        Assert.True(journal.Count(q => q.Kind == QuestKind.Talk) <= 120, "talk-only steps (217 before round 5)");
        // 32 level steps; the eight that were hunts read as "reach level N" are kill quests now (quest-rewrites-reborn.json)
        Assert.True(journal.Count(q => q.Kind == QuestKind.Level) >= 20);
        // "Character skill poins shall reach 300": the total of all skills, no acceptance gate.
        QuestDefinition suit = Book.Find(608)!;
        Assert.Equal((QuestKind.Level, 300, "TOTAL", 0), (suit.Kind, suit.Count, suit.Skill, suit.MinLevel));
        // "Your class level reached level 55".
        Assert.Equal((QuestKind.Level, 55), (Book.Find(872)!.Kind, Book.Find(872)!.Count));
        // "Reached Level 63 and under Level 70".
        Assert.Equal((63, 69), (Book.Find(869)!.MinLevel, Book.Find(869)!.MaxLevel));
        // Story conversations stay talks (they are talks in the original too).
        Assert.Equal(QuestKind.Talk, Book.Find(1053)!.Kind);
        Assert.Equal(QuestKind.Talk, Book.Find(174)!.Kind);
    }

    [Client070InstallFact]
    public async Task Level_and_stunt_steps_complete_when_the_level_is_reached_also_on_acceptance()
    {
        (GameClient client, ClientSession s) = await JoinAsync("journallevel");
        using GameClient _ = client;
        QuestDefinition suit = Book.Find(608)!;      // total skill level 300
        QuestDefinition literature = Book.Find(781)!; // profession level 40
        QuestDefinition grappling = Book.Find(758)!;  // the stunt Grappling learned
        Assert.Equal((QuestKind.Skill, "US_HOOK", 1), (grappling.Kind, grappling.Skill, grappling.Count));
        lock (World.Sync)
        {
            s.StartQuest(suit);
            s.OnNpcTalked(suit.ReturnTo);
            Assert.False(s.QuestCompleted(suit.Id), "a new character handed in a total level of 300");
            // Levels rise: the step follows at the next stat refresh, then hands in.
            foreach (string key in new[] { "SKILL_SPEECHCRAFT", "SKILL_NAVIGATE", "SKILL_SEABATTLE" }) SetSkill(s, Context, key, 100);
            s.RefreshStats();
            Assert.Equal(suit.Count, s.Character.Quests.First(p => p.Id == suit.Id).Count);
            s.OnNpcTalked(suit.ReturnTo);
            Assert.True(s.QuestCompleted(suit.Id));

            // Already reached on acceptance: done at once.
            Research070Helpers.SetVocation(Context, s, 45);
            // every level step left is a retired giveaway (quest-hidden.csv, owner 2026-12-22): not offered, the mechanic still runs
            Assert.False(s.QuestAvailable(literature), "781 is a retired level giveaway");
            s.StartQuest(literature);
            Assert.Equal(literature.Count, s.Character.Quests.First(p => p.Id == literature.Id).Count);
            s.OnNpcTalked(literature.ReturnTo);
            Assert.True(s.QuestCompleted(literature.Id));

            s.StartQuest(grappling);
            s.OnNpcTalked(grappling.ReturnTo);
            Assert.False(s.QuestCompleted(grappling.Id), "Grappling not learned yet");
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 1 });
            s.OnNpcTalked(grappling.ReturnTo);
            Assert.True(s.QuestCompleted(grappling.Id));
        }
    }

    [Client070InstallFact]
    public void Articles_named_by_caption_translation_or_server_key_resolve()
    {
        // "Demand: Stone of Wind" (caption "Wild Stone") -> propDJ3001.
        Assert.Equal((QuestKind.Bring, "propDJ3001"), (Book.Find(17)!.Kind, Book.Find(17)!.Item));
        // "Evidence of Hunt" (DJ002263; its namelist section header carries a tab, which hid the name before).
        Assert.Equal((QuestKind.Bring, "DJ002263", 50), (Book.Find(437)!.Kind, Book.Find(437)!.Item, Book.Find(437)!.Count));
        Assert.Equal("Evidence of Hunt", Context.Data.NameOf("DJ002263"));
        // "Exchange 100 Anchovies for 1,000,000 silver coins": the silver is the reward.
        Assert.Equal(1_000_000, Book.Find(96)!.Gold);
        // "Ragingflame Neptune Figurehead" = "Ragingflame Poseidon Image".
        Assert.Contains(Book.Find(81)!.Requires, r => r.Name == "IDName00013032");
        // A server-only article: its name comes from strings.json, a real quest-article photo (never the 190101 placeholder).
        QuestDefinition trophies = Book.Find(141)!;
        Assert.Equal((QuestKind.Bring, "OVQ070001", 100), (trophies.Kind, trophies.Item, trophies.Count));
        Assert.Equal("Golden Trophy", Context.Data.NameOf("OVQ070001"));
        Assert.NotEqual(190101, Context.Data.PhotoOf("OVQ070001"));
        Assert.True(Context.Data.PhotoOf("OVQ070001") > 0);
        // "Hand up 150 Green Silver": an ore, not a silver sum.
        Assert.Equal("IDName00003828", Book.Find(422)!.Item);
    }

    [Client070InstallFact]
    public async Task Quest_articles_drop_while_their_step_is_open()
    {
        (GameClient client, ClientSession s) = await JoinAsync("journaldrops");
        using GameClient _ = client;
        // Evidence of Hunt (DJ002263) no longer drops at all (owner 2026-12-23: the points exchanger stays retired)
        Assert.DoesNotContain(Book.Quests, q => q.Drops.Any(d => d.Item == "DJ002263"));
        QuestDefinition evidence = Book.Find(990202)!; // The Assayer: 12 False Ducats from the press guards of Crete Inland
        Assert.NotEmpty(evidence.Drops);
        QuestDrop drop = evidence.Drops[0];
        lock (World.Sync)
        {
            MonsterDefinition monster = Context.Data.Monsters.Values.First(m => drop.Scenes.Count == 0 || drop.Scenes.Contains(m.Scene));
            for (int i = 0; i < 50; i++) s.OnMonsterKilled(monster.Id);
            Assert.Equal(0, s.Owned(drop.Item));   // no open step, no drop
            s.StartQuest(evidence);
            for (int i = 0; i < 400 && s.Owned(drop.Item) < evidence.Count; i++) s.OnMonsterKilled(monster.Id);
            Assert.Equal(evidence.Count, s.Owned(drop.Item));
            for (int i = 0; i < 50; i++) s.OnMonsterKilled(monster.Id);
            Assert.Equal(evidence.Count, s.Owned(drop.Item)); // no more than the step needs
            s.OnNpcTalked(evidence.ReturnTo);
            Assert.True(s.QuestCompleted(evidence.Id));
        }
    }

    [Client070InstallFact]
    public async Task Journal_monsters_nobody_placed_stand_where_the_text_says_and_count()
    {
        (GameClient client, ClientSession s) = await JoinAsync("journalspawns");
        using GameClient _ = client;
        foreach ((int quest, string name, int scene) in new[] { (787, "Small Wildman", 1602101), (794, "Reykjavik Monster", 1004999), (795, "Imperial's Grave Robber", 1058999), (853, "Guarding Elftiger", 1060999), (878, "Lord of Pharaoh", 1032022) })
        {
            QuestDefinition q = Book.Find(quest)!;
            Assert.Equal(QuestKind.Kill, q.Kind);
            MonsterDefinition[] placed;
            lock (World.Sync) placed = Context.Data.Monsters.Values.Where(m => m.Scene == scene && QuestNames.Matches(q.TargetName, m.Name)).ToArray();
            Assert.True(placed.Length > 0, $"{quest}: no {name} in {scene}");
            Assert.All(placed, m => Assert.Equal(name, m.Name));
            lock (World.Sync)
            {
                s.StartQuest(q);
                for (int i = 0; i < q.Count; i++) s.OnMonsterKilled(placed[0].Id);
                Assert.Equal(q.Count, s.Character.Quests.First(p => p.Id == quest).Count);
                s.OnNpcTalked(q.ReturnTo);
                Assert.True(s.QuestCompleted(quest), $"{quest} not handed in");
            }
        }
    }

    [Client070InstallFact]
    public async Task Quest_837_counts_all_three_spiders()
    {
        (GameClient client, ClientSession s) = await JoinAsync("journalspiders");
        using GameClient _ = client;
        QuestDefinition virus = Book.Find(837)!;
        Assert.Equal(new[] { ("Dead Skin Spider", 25), ("Giant Tarantula", 5), ("Poisonous Tarantula", 25) }, virus.Targets.Select(t => (t.Name, t.Amount)));
        Assert.Equal(55, virus.Count);
        lock (World.Sync)
        {
            s.StartQuest(virus);
            foreach (QuestItem target in virus.Targets)
            {
                MonsterDefinition? monster = Context.Data.Monsters.Values.FirstOrDefault(m => QuestNames.CountsFor(virus, target.Name, m.Name));
                Assert.True(monster != null, $"nobody places a {target.Name}");
                for (int i = 0; i < target.Amount + 3; i++) s.OnMonsterKilled(monster!.Id);
            }
            Assert.Equal(55, s.Character.Quests.First(p => p.Id == virus.Id).Count);
            s.OnNpcTalked(virus.ReturnTo);
            Assert.True(s.QuestCompleted(virus.Id));
        }
    }
}
