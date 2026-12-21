using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Quest reward ceilings by level band (2026-12-19 tester report "quests in general give way too much Gold and XP"; AGENTS.md:
/// a slow 2007 start). Rewards a source names (0.70 NewTask.idres / ebooktask.ini, the period research tables) are kept as they
/// are; every guessed reward (journal placeholder, refit, BBO 1.9) pays at most the quest reward model of its level band
/// (Generator.RewardCeilings070: 25 kills' EXP of a monster of that level, 1,000 + 400 silver a level). These guards keep the
/// 10,000 silver / 400,000 EXP placeholder (vocation level 13 from one festival task) and other inflated guesses from coming back.
/// </summary>
[Collection("server")]
public sealed class QuestRewardCeilingTests
{
    // the same two patterns as Generator.RewardCeilings070
    private static readonly Regex Sourced = new(
        @"rewards confirmed|rewards v\d|rewards \(|rewards IGG|rewards sfvc|rewards ru |rewards forums-en|rewards from the wiki|rewards and title"
        + @"|NewTask\.idres \[\d+-\d+\] requirement, turn-in NPC and rewards \[high\]|ebooktask\.ini \[EB\d+\] \([^)]*experience"
        + @"|alliance_quests_2005_2007[^;|]*rewards '|Labourer table|rewards = the 0\.70|payment row|Almanac 1\.09");
    private static readonly Regex Guessed = new(@"rewards \[low\]|rewards refit|rewards bbo-1\.9");
    private static readonly Regex ModelLevel = new(@"reward model at level (\d+)");

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public QuestRewardCeilingTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static long Exp(QuestDefinition q) => q.Experience + q.SkillRewards.Values.Sum(v => (long)v);

    private static bool IsGuessed(QuestDefinition q) => Guessed.IsMatch(q.Source) && !Sourced.IsMatch(q.Source);

    /// <summary>The model's EXP at a level: 25 kills of the median monster within 3 levels.</summary>
    private static long ModelExp(GameData data, int level)
    {
        var near = data.Monsters.Values.Where(m => m.KillExp > 0 && Math.Abs(m.Level - level) <= 3).Select(m => m.KillExp).OrderBy(e => e).ToList();
        return 25L * (near.Count > 0 ? near[near.Count / 2] : 300 + 2 * level * level);
    }

    private static int ModelSilver(int level) => 1000 + 400 * level;

    /// <summary>The level a quest is taken at: its gate, else the gate of an earlier step of its chain, else 1.</summary>
    private static int Gate(QuestBook book, QuestDefinition q)
    {
        var parent = book.Quests.Where(x => x.Next > 0).GroupBy(x => x.Next).ToDictionary(g => g.Key, g => g.First().Id);
        int gate = q.MinLevel;
        var seen = new HashSet<int> { q.Id };
        QuestDefinition? at = q;
        for (int i = 0; i < 60 && at != null; i++)
        {
            int up = at.Prerequisites.Count > 0 ? at.Prerequisites[0] : parent.GetValueOrDefault(at.Id);
            if (up == 0 || !seen.Add(up) || book.Find(up) is not { } before) break;
            gate = Math.Max(gate, before.MinLevel);
            at = before;
        }
        return Math.Max(1, gate);
    }

    private static int LevelOf(QuestBook book, QuestDefinition q)
        => ModelLevel.Match(q.Source) is { Success: true } m ? int.Parse(m.Groups[1].Value) : Gate(book, q);

    [Client070InstallFact]
    public void No_quest_pays_the_journal_placeholder()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        var left = book.Quests.Where(q => IsGuessed(q) && q.Gold > 0 && q.Gold % 500 == 0 && Exp(q) == 40L * q.Gold && !ModelLevel.IsMatch(q.Source))
            .Select(q => $"{q.Id} {q.Name}: {q.Gold:N0} silver / {Exp(q):N0} EXP").ToList();
        Assert.True(left.Count == 0, "journal placeholder pay (500 silver + 20,000 EXP a hinted level) left on: " + string.Join("; ", left));
        // the 2026-12-19 state: 98 placeholders now paid as the model
        Assert.True(book.Quests.Count(q => q.Source.Contains("rewards = the quest reward model at level", StringComparison.Ordinal)) >= 90);
    }

    /// <summary>Bands up to 49; from 50 a guess may pay what the largest sourced quest of its category there pays.</summary>
    private static readonly (int From, int To)[] Bands = [(1, 10), (11, 20), (21, 30), (31, 40), (41, 49)];

    [Client070InstallFact]
    public void Guessed_rewards_stay_within_the_reward_model_of_their_band()
    {
        var server = _fixture.Server!;
        QuestBook book = QuestBook.For(server.Settings);
        GameData data = server.Context.Data;
        var over = new List<string>();
        foreach ((int from, int to) in Bands)
        {
            // the model of the band's top level, with room for the monster table the server loads on top of the generated one
            long expCap = ModelExp(data, to) * 3 / 2;
            int silverCap = ModelSilver(to);
            var band = book.Quests.Where(IsGuessed).Where(q => LevelOf(book, q) is int l && l >= from && l <= to).ToList();
            foreach (QuestDefinition q in band)
            {
                if (Exp(q) > expCap) over.Add($"{q.Id} {q.Name} (band {from}-{to}): {Exp(q):N0} EXP > {expCap:N0}");
                // a delivery of articles may pay their trade margin
                if (q.Gold > silverCap && q.Kind is not (QuestKind.Bring or QuestKind.Deliver))
                    over.Add($"{q.Id} {q.Name} (band {from}-{to}): {q.Gold:N0} silver > {silverCap:N0}");
            }
            Say($"band {from}-{to}: {band.Count} guessed rewards, ceiling {expCap:N0} EXP / {silverCap:N0} silver; max paid {band.Select(Exp).DefaultIfEmpty(0).Max():N0} EXP, {band.Select(q => q.Gold).DefaultIfEmpty(0).Max():N0} silver");
        }
        Assert.True(over.Count == 0, "guessed quest rewards above the reward model of their band: " + string.Join("; ", over));
    }

    /// <summary>
    /// The tutorial keeps the 0.70 silver: NewTask-1-740..766-B pay 192,000 silver in all (8,000 for The Birth of New Hero, 1,000
    /// to 20,000 a step after), the Newbie Guide steps no more than their sourced 617 and its Profession Quest twins, the prologue
    /// and Novice Task 4,500 (Letter for Langer 3,000, Langer 500, Social Status 1,000). Start 1,000 + Crab Pincers 8,000 make
    /// the 2007 guides' 12,500 silver before the profession chain.
    /// </summary>
    [Client070InstallFact]
    public void The_tutorial_pays_the_070_silver()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        long chain = Enumerable.Range(740, 27).Sum(id => (long)book.Find(id)!.Gold);
        Assert.Equal(192_000, chain);
        Assert.Equal(8_000, book.Find(740)!.Gold);
        // its Profession EXP is the 0.70 50 at most: the generator rescales the tutorial's Profession EXP to the BBO vocation
        // curve so the chain reaches the levels it did on the 0.70 curve (RescaleTutorialVocation070, owner decision 2026-12-21)
        Assert.InRange(Exp(book.Find(740)!), 0, 50);
        foreach (int id in new[] { 614, 615, 616 }) Assert.InRange(book.Find(id)!.Gold, 0, 2_000);
        long novice = new[] { 24100, 24101, 1000, 1001, 1002, 1003, 1004, 1005, 1006 }.Sum(id => (long)(book.Find(id)?.Gold ?? 0));
        Assert.InRange(novice, 0, 4_500);
    }

    /// <summary>
    /// The story chains keep the 2007 pay (IGG Task Guide, storyline guide) but most steps are a talk here, so each step waits for
    /// the vocation level where it pays no more than that level's own EXP (silver counted the same; Generator.RewardCeilings070
    /// GateShortenedSourcedQuests070), and the Maltese wars (a report here, a sea battle in 0.70) for the level 60 of their
    /// instance. Before rc10 a new captain talked through them for vocation level 50 and over 10 million silver.
    /// </summary>
    [Client070InstallFact]
    public void Shortened_story_steps_wait_for_the_level_their_pay_fits()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        var early = new List<string>();
        foreach (QuestDefinition q in book.Quests.Where(q => (q.Source.Contains("talk-only objective [deviation]", StringComparison.Ordinal) || q.Source.Contains("story journal step", StringComparison.Ordinal))
                                                            && Sourced.IsMatch(q.Source)))
        {
            int gate = Gate(book, q);
            long oneLevel = 50L * (gate - 1) * (gate - 1) * (gate - 1);
            if (Math.Max(Exp(q), q.Gold) > Math.Max(50, oneLevel) && gate < 120)
                early.Add($"{q.Id} {q.Name} at level {gate}: {q.Gold:N0} silver / {Exp(q):N0} EXP");
        }
        Assert.True(early.Count == 0, "story steps paying more than a vocation level at their gate: " + string.Join("; ", early));
        foreach (int id in new[] { 778, 779, 780 }) Assert.True(book.Find(id)!.MinLevel >= 60, $"{id} ungated");
        Assert.True(book.Find(5450800)!.MinLevel >= 70);
        Assert.True(book.Find(5461000)!.MinLevel >= 60);
    }

    /// <summary>
    /// The 1.15 trade deliveries (vcwiki 2008-09) and the Silk Route guild task keep their sourced pay (1.5 to 8 million skill
    /// EXP a turn-in) but wait for the vocation level where one turn-in is about one level's EXP (owner decision, rc10):
    /// 229 / 248 / 253 at 33, 247 at 35, 402 at 45, 416 at 48, 774 at 56.
    /// </summary>
    [Client070InstallFact]
    public void Trade_deliveries_paying_millions_wait_for_their_level()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        foreach ((int id, int level) in new[] { (229, 33), (247, 35), (248, 33), (253, 33), (402, 45), (416, 48), (774, 56) })
        {
            QuestDefinition q = book.Find(id)!;
            Assert.True(q.MinLevel >= level, $"{id} {q.Name} gated at {q.MinLevel}, expected {level}");
            Assert.True(Math.Max(Exp(q), q.Gold) <= 50L * (q.MinLevel - 1) * (q.MinLevel - 1) * (q.MinLevel - 1), $"{id} pays more than a level at {q.MinLevel}");
        }
    }

    /// <summary>
    /// What a captain of the first twenty profession levels is offered: nothing pays more than the largest 0.70 reward of that band
    /// (Main Quests 1094 / 1096: 1,800,000 Profession EXP; 819 'Catch the Lord First': 1,000,000 silver), except the listed
    /// quests whose reward a source names (event prizes, Maltese wars, Fleet and Story chains: period tables) and those gated
    /// otherwise (alliance order, skill level).
    /// </summary>
    [Client070InstallFact]
    public void The_first_band_pays_no_more_than_070_pays_there()
    {
        var server = _fixture.Server!;
        QuestBook book = QuestBook.For(server.Settings);
        string[] gatedElsewhere = ["Merchant", "Ares", "Labour", "Adventurer"];
        var over = book.Quests.Where(q => q.Giver != 0 && !book.IsHidden(q.Id) && q.MinSkills.Count == 0 && Array.IndexOf(gatedElsewhere, q.Category) < 0 && Gate(book, q) <= 20)
            .Where(q => (Exp(q) > 1_800_000 || q.Gold > 1_000_000) && !Sourced.IsMatch(q.Source))
            .Select(q => $"{q.Id} {q.Category} '{q.Name}' {q.Kind}: {q.Gold:N0} silver / {Exp(q):N0} EXP").ToList();
        foreach (string line in over) Say(line);
        Assert.True(over.Count == 0, "first-band quests above the 0.70 ceiling without a sourced reward: " + string.Join("; ", over));
    }
}
