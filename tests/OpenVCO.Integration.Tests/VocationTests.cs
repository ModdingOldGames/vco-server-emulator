using System.Text;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The vocation (0.70 profession) level with its own experience (docs/systems-070.md "Vocation level",
/// docs/research-vocation-070.md): the curve, the skill EXP share, the client properties WorkLevel / WorkExp / WorkExpMax,
/// quest "Profession Exp", the level-up lines and effects, the migration of old records and the bots' rules.
/// </summary>
[Collection("server")]
public sealed class VocationTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();
    private readonly Dictionary<GameClient, List<string>> _raw = new();

    public VocationTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private VocationRules Rules => Context.Data.Rules.Vocation;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        var notices = new List<string>();
        var raw = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        client.MessageReceived += (_, body) => { lock (raw) raw.Add(Encoding.Latin1.GetString(body)); };
        _notices[client] = notices;
        _raw[client] = raw;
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

    private Task<bool> HearAsync(GameClient client, string fragment)
        => client.PumpUntilAsync(() => { lock (_notices[client]) return _notices[client].Any(t => t.Contains(fragment, StringComparison.Ordinal)); }, Wait);

    private List<string> Heard(GameClient client)
    {
        lock (_notices[client]) return _notices[client].ToList();
    }

    [Fact]
    public void The_curve_is_the_BBO_live_curve()
    {
        Assert.Equal(120, Rules.MaxLevel);
        Assert.Equal(119, Rules.ExperienceToNext.Count);
        // round(L^3 x 389 / 13) from L to L+1 (docs/research/bbo-deep/land.md)
        Assert.Equal([30L, 239L, 808L, 1915L, 3740L], Rules.ExperienceToNext.Take(5));
        Assert.Equal((long)Math.Round(119.0 * 119 * 119 * 389 / 13), Rules.ToNext(119));
        Assert.Equal(0, Rules.ToNext(120));
        // WorkExpMax the BBO server sent to the research character (research checkpoint 20261221T1420Z): exact, or 1 off at 15, 18 and 28
        var live = new Dictionary<int, long> { [4] = 1915, [6] = 6463, [8] = 15321, [10] = 29923, [13] = 65741, [14] = 82109,
            [15] = 100991, [17] = 147012, [18] = 174512, [19] = 205242, [20] = 239385, [21] = 277118, [22] = 318621,
            [23] = 364074, [24] = 413657, [25] = 467548, [26] = 525928, [27] = 588976, [28] = 656872, [29] = 729794 };
        foreach ((int level, long next) in live) Assert.InRange(Rules.ToNext(level), next - 1, next + 1);
        Assert.Equal(17, live.Count(pair => Rules.ToNext(pair.Key) == pair.Value));
        // the IGG 2010 video: 1,500 vocation EXP from nothing lands in level 4
        Assert.Equal(4, Rules.LevelOf(1500));
        Assert.Equal((1, 0L, 30L), Rules.Progress(0));
        Assert.Equal(120, Rules.LevelOf(long.MaxValue / 2));
    }

    [Fact]
    public void The_curve_reproduces_the_BBO_chat_log()
    {
        // ChatInfo1.txt: at level 4, +10,000 -> 6, +20,000 -> 8, +40,000 -> 10, +50,000 -> 11, 100,000 Eloquence EXP -> 13,
        // +50,000 with 50,000 Eloquence EXP -> 14 (skill EXP counted at SkillSharePercent)
        long total = Rules.TotalAt(4);
        int Add(long amount) => Rules.LevelOf(total += amount);
        Assert.Equal(6, Add(10_050));
        Assert.Equal(8, Add(20_000));
        Assert.Equal(10, Add(40_000));
        Assert.Equal(11, Add(50_000));
        // the user's character is a Caribbean Pirate (WorkType 3, as in the kill test below): Eloquence is not one of its
        // "good at" skills, so no FavouredSkillBonusPercent
        Assert.Equal(13, Add(Rules.SkillShare("SKILL_SPEECHCRAFT", 3, 100_000)));
        Assert.Equal(14, Add(50_000 + Rules.SkillShare("SKILL_SPEECHCRAFT", 3, 50_000)));
    }

    [Fact]
    public void A_kill_pays_30_percent_of_its_kill_exp_as_vocation()
    {
        // BBO live 2026-12-13, a Caribbean Pirate with a gun (not a weapon the Pirate is good at): Pheasant +132, Hedgehog +77,
        // 40 %. Reborn pays 30 % (owner decision 2026-12-21, slow journey): the BBO vocation curve is cheaper than the old one,
        // and 30 % keeps the kills a captain needs for levels 1-20 what they were (see the pace test below)
        Assert.Equal(30, Rules.KillPercent);
        Assert.Equal(99, Rules.KillShare(330, "SKILL_SHOT", 3));
        Assert.Equal(58, Rules.KillShare(196, "SKILL_SHOT", 3)); // rounded down
        // the "good at" weapons take FavouredSkillBonusPercent (50) on top: the research character, an Armed Businessman (WorkType 5), with a gun
        // drew 56-62 % of the 0.70 KillExp over a fight, 20-42 % with the other weapons (docs/research/bbo-deep/land.md)
        Assert.Equal(50, Rules.FavouredSkillBonusPercent);
        Assert.Equal(148, Rules.KillShare(330, "SKILL_SHOT", 5));
        Assert.Equal(99, Rules.KillShare(330, "SKILL_SWORD", 5));
        var favoured = new VocationRules { KillPercent = 40, FavouredSkillBonusPercent = 50, FavouredSkills = new() { [3] = ["SKILL_FALCHION"] } };
        Assert.Equal(198, favoured.KillShare(330, "SKILL_FALCHION", 3));
        Assert.Equal(132, favoured.KillShare(330, "SKILL_SHOT", 3));
    }

    /// <summary>Owner decision 2026-12-30: in the dungeons the ordinary ones pay 1.5 times, the strong ones and bosses twice.</summary>
    [Client070InstallFact]
    public void A_dungeon_monster_pays_more_vocation_and_a_strong_one_twice()
    {
        MonsterTable all = Context.Data.Monsters;
        // a story's own people (StoryMonsters) and the tame animals of the pet catchers are no residents: they pay the usual share
        static bool Resident(MonsterDefinition m) => m.Bounty == null && m.KillExp > 0 && m.SummonedBy.Length == 0 && m.Id < StoryMonsters.First && !m.Name.StartsWith("Tamable ", StringComparison.Ordinal);
        MonsterDefinition[] In(int scene) => all.InScene(scene).Where(Resident).ToArray();
        foreach (int scene in Rules.Dungeons.Scenes)
        {
            Assert.NotEmpty(In(scene));
            Assert.All(In(scene), m => Assert.Contains(m.VocationPercent, new[] { 150, 200 }));
            _output.WriteLine($"{scene}: " + string.Join(", ", In(scene).Select(m => $"{m.Name} {m.VocationPercent}").Distinct()));
        }
        void Pays(int scene, int percent, params string[] names) => Assert.All(names, name => Assert.All(In(scene).Where(m => m.Name == name).DefaultIfEmpty(), m => Assert.Equal(percent, m?.VocationPercent)));
        Pays(1508008, 200, "Gobbling Frog", "Mutant Frog");
        Pays(1508018, 150, "Lizard", "Black Bat");
        Pays(1508018, 200, "Vampire Bat", "Giant Lizard", "Dragon Lizard");
        Pays(1505005, 150, "Dry Skeleton");
        Pays(1505005, 200, "Skeleton Swordsman");
        Pays(1505007, 200, "Skeletal Knight", "Minotaur");
        Pays(1503018, 200, "Caveman Sorcerer", "Caveman Chieftain");
        Pays(1058021, 150, "Guardian Elf Tiger", "Swordsman Golum");
        // neither the open country, nor the islands played as one clear, nor whoever comes for a treasure
        Assert.All(all.Values.Where(m => !Rules.Dungeons.Scenes.Contains(m.Scene) || !Resident(m)), m => Assert.Equal(100, m.VocationPercent));
        Assert.DoesNotContain(Rules.Dungeons.Scenes, s => s / 100 is 16010 or 16021);
        MonsterDefinition dry = In(1505005).First(m => m.Name == "Dry Skeleton"), sword = In(1505005).First(m => m.Name == "Skeleton Swordsman");
        Assert.Equal(dry.KillExp * 45L / 100 * 3 / 2, Rules.KillShare(dry, "SKILL_SHOT", 5), 1.0);
        Assert.Equal(sword.KillExp * 30L / 100 * 2, Rules.KillShare(sword, "SKILL_SWORD", 5), 1.0);
    }

    /// <summary>
    /// Owner decision 2026-12-21 (slow journey): the BBO curve (round(L³ x 389/13)) is cheaper than the old 50·(L-1)³, so kills
    /// pay 30 % (old 40 %) and skill / gathering EXP counts 74 % (old 100 %): the kill EXP and the skill EXP a captain needs for
    /// vocation levels 1-20 stay within 10 % of what they were.
    /// </summary>
    [Fact]
    public void Vocation_levels_1_to_20_by_kills_or_gathering_take_the_old_effort()
    {
        long oldTotal = 0;
        for (int level = 1; level < 20; level++) oldTotal += level <= 1 ? 50 : 50L * (level - 1) * (level - 1) * (level - 1);
        long newTotal = Rules.TotalAt(20);
        double killsOld = oldTotal / 0.40, killsNew = newTotal * 100.0 / Rules.KillPercent;
        double skillOld = oldTotal / 1.00, skillNew = newTotal * 100.0 / Rules.SkillSharePercent;
        Assert.InRange(killsNew / killsOld, 0.9, 1.1);
        Assert.InRange(skillNew / skillOld, 0.9, 1.1);
        // the same through the rules themselves: a Pheasant (330 kill EXP) with a non-favoured gun, and gathering EXP
        long pheasantsOld = (long)Math.Ceiling(oldTotal / 132.0), pheasantsNew = (long)Math.Ceiling(newTotal / (double)Rules.KillShare(330, "SKILL_SHOT", 3));
        Assert.InRange(pheasantsNew / (double)pheasantsOld, 0.9, 1.1);
        long perStroke = Rules.SkillShare("SKILL_MINING", 3, 1000);
        Assert.InRange(newTotal / (double)perStroke / (oldTotal / 1000.0), 0.9, 1.1);
    }

    [Fact]
    public void An_old_record_keeps_at_least_its_old_profession_level()
    {
        SkillRules skills = Context.Data.Rules.Skills;
        // one skill at 60 (old profession level 60), the rest at 1: never below level 60
        long one = Rules.Migrated([(60, 0L), (1, 0L), (1, 0L)], skills);
        Assert.True(Rules.LevelOf(one) >= 60, $"level {Rules.LevelOf(one)}");
        // several trained skills: their experience adds up
        long many = Rules.Migrated([(60, 0L), (60, 0L), (60, 0L), (40, 1000L)], skills);
        Assert.True(many > one);
        Assert.Equal(0, Rules.Migrated([(1, 0L), (1, 0L)], skills));
    }

    [Client070InstallFact]
    public async Task Profession_exp_raises_the_vocation_with_the_lines_and_the_hud_properties()
    {
        using GameClient client = await JoinAsync("vocquest");
        OnServer(client, s => { s.SelectWork(3); s.SetVocationLevel(4); return 0; });
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("WorkLevel") == 4, Wait), "WorkLevel not 4");
        int hp = OnServer(client, s => s.MaxHp);
        lock (_notices[client]) _notices[client].Clear();
        lock (_raw[client]) _raw[client].Clear();
        // a quest's "Profession Exp" (as quest 744 "Go Hunting" pays 6,250): level 4 -> 6 needs 1,915 + 3,740
        OnServer(client, s => { s.GainVocationExperience(6250); return 0; });
        Assert.True(await HearAsync(client, "You have gained 6250 Vocation experience."), "no gain line");
        Assert.True(await HearAsync(client, "Your Vocation level has been improved to 6."), "no level line");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("WorkLevel") == 6, Wait), "WorkLevel not 6");
        Assert.Equal(6250 - 1915 - 3740, client.World.Self.Int("WorkExp"));
        Assert.Equal(Rules.ToNext(6), client.World.Self.Int("WorkExpMax"));
        List<string> lines = Heard(client);
        foreach (string line in lines) _output.WriteLine(line);
        // BBO chat order: the land point line (+1 at 6, all professions), the level, then HP and SP
        int land = lines.FindIndex(l => l == "Increases land battle by 1");
        int six = lines.FindIndex(l => l == "Your Vocation level has been improved to 6.");
        Assert.True(land >= 0 && land < six, "the land point line comes before level 6");
        Assert.Contains("[maximum HP]+10", lines);
        // two levels, one quiet line where the point is spent (UI-12)
        Assert.True(await client.PumpUntilAsync(() => Heard(client).Any(l => l.EndsWith(": Ctrl+S", StringComparison.Ordinal)), Wait), "nothing said about the point");
        Assert.Single(Heard(client), l => l.EndsWith(": Ctrl+S", StringComparison.Ordinal));
        Assert.Contains("Upper limit of SP +5", lines);
        Assert.Equal(hp + 20, OnServer(client, s => s.MaxHp));
        Assert.Equal(6, OnServer(client, s => s.ProfessionLevel));
        Assert.True(await client.PumpUntilAsync(() => { lock (_raw[client]) return _raw[client].Any(m => m.Contains("+6250 Vocation EXP")); }, Wait), "no floater");
        // a grant without a new level floats at once too
        OnServer(client, s => { s.GainVocationExperience(10); return 0; });
        Assert.True(await client.PumpUntilAsync(() => { lock (_raw[client]) return _raw[client].Any(m => m.Contains("+10 Vocation EXP")); }, Wait), "no floater without a level");
    }

    [Client070InstallFact]
    public async Task Skill_experience_counts_toward_the_vocation()
    {
        using GameClient client = await JoinAsync("vocskill");
        (long before, long after, int skillExp) = OnServer(client, s =>
        {
            long b = s.VocationExperience;
            s.GainSkillExperience("SKILL_SPEECHCRAFT", 300, floating: false);
            return (b, s.VocationExperience, s.Character.SkillExperience.GetValueOrDefault("SKILL_SPEECHCRAFT"));
        });
        Assert.Equal(300, skillExp);
        Assert.Equal(before + Rules.SkillShare("SKILL_SPEECHCRAFT", 0, 300), after);
        // no "gained N Vocation experience" line for the skill share (the BBO log has none)
        Assert.DoesNotContain(Heard(client), l => l.Contains("Vocation experience", StringComparison.Ordinal));
    }

    [Client070InstallFact]
    public async Task The_gates_read_the_vocation_level_not_the_skills()
    {
        using GameClient client = await JoinAsync("vocgate");
        string? refused = OnServer(client, s =>
        {
            Research070Helpers.SetSkill(Context, s, "SKILL_SEABATTLE", 40);
            return s.QuizLevelRefusal();
        });
        Assert.NotNull(refused);
        Assert.Null(OnServer(client, s => { s.SetVocationLevel(Context.Data.Research070.SailorBar.QuizMinLevel); return s.QuizLevelRefusal(); }));
        // route points follow the vocation level too: a Sea Rover has 5 sea points at level 30
        Assert.Equal(5, OnServer(client, s => { s.SelectWork(3); s.SetVocationLevel(30); return s.WorkPointsEarned("Sea"); }));
    }

    [Client070InstallFact]
    public void A_record_from_before_the_vocation_counts_it_from_its_skills()
    {
        var record = new CharacterRecord { Name = "vocold" };
        var progress = new RecordProgress(Context.Data, v070: true);
        progress.SetSkillLevel(record, "SKILL_SWORD", 50);
        progress.SetSkillLevel(record, "SKILL_HAND", 30);
        Assert.Equal(-1, record.VocationExp);
        int level = progress.VocationLevel(record);
        _output.WriteLine($"skills 50 + 30 -> vocation {level} ({record.VocationExp} EXP)");
        Assert.True(level >= 50, $"vocation {level} below the old profession level 50");
    }

    [Client070InstallFact]
    public async Task A_pheasant_kill_gives_the_line_and_the_floater()
    {
        using GameClient client = await JoinAsync("vockill");
        MonsterDefinition pheasant = Context.Data.Monsters.Values.First(m => m.Name == "Pheasant");
        Assert.Equal(330, pheasant.KillExp);
        lock (_notices[client]) _notices[client].Clear();
        (long before, long after) = OnServer(client, s => { long b = s.VocationExperience; s.GainKillVocation(pheasant); return (b, s.VocationExperience); });
        // BBO showed +132 (40 %); Reborn pays 30 % (owner decision 2026-12-21, slow journey), so 99
        Assert.Equal(99, after - before);
        Assert.True(await HearAsync(client, "You have gained 99 Vocation experience."), "no kill line");
        Assert.True(await client.PumpUntilAsync(() => { lock (_raw[client]) return _raw[client].Any(m => m.Contains("+99 Vocation EXP")); }, Wait), "no floater");
    }

    [Client070InstallFact]
    public void Bots_follow_the_same_rules()
    {
        var record = new CharacterRecord { Name = "vocbot", VocationExp = 0 };
        var progress = new RecordProgress(Context.Data, v070: true);
        progress.SetSkillLevel(record, "SKILL_SWORD", 10);
        // quest "Profession Exp" goes to the vocation, not to a skill
        progress.GainQuestExperience(record, "PROFESSION", 1500);
        Assert.Equal(4, progress.VocationLevel(record));
        Assert.Equal(0, record.SkillExperience.GetValueOrDefault("SKILL_SWORD"));
        // skill experience is shared as for a player
        progress.GainExperience(record, "SKILL_SWORD", 1000);
        Assert.Equal(1500 + Rules.SkillShare("SKILL_SWORD", 0, 1000), record.VocationExp);
        // a kill's skill experience does not count again (the kill pays KillShare directly)
        long now = record.VocationExp;
        progress.GainExperience(record, "SKILL_SWORD", 1000, vocationShare: false);
        Assert.Equal(now, record.VocationExp);
    }
}
