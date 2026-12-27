using System.Collections;
using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Less experience far below the level of the weapon in use (Reborn's own rule, owner 2026-12-26, docs/systems-070.md
/// "Hunting far below one's level"): full down to 8 levels below, 5 points less a level, never under 10 %, from skill 30.
/// </summary>
[Collection("server")]
public sealed class LevelGapTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Sword = "SKILL_SWORD";
    private readonly ServerFixture _fixture;

    public LevelGapTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    [Theory]
    [InlineData(29, 1, 100)] // beginners never meet it
    [InlineData(30, 22, 100)]
    [InlineData(30, 21, 95)]
    [InlineData(30, 0, 10)] // the beach animals carry no level: level 1
    [InlineData(97, 97, 100)]
    [InlineData(97, 99, 100)]
    [InlineData(97, 89, 100)]
    [InlineData(97, 87, 90)]
    [InlineData(97, 82, 65)]
    [InlineData(97, 77, 40)]
    [InlineData(97, 71, 10)]
    [InlineData(97, 1, 10)]
    public void The_share_falls_from_the_ninth_level_down_to_a_tenth(int skill, int monster, int percent)
        => Assert.Equal(percent, Context.Data.Rules.Skills.LevelGapPercent(skill, monster));

    [Client070InstallFact]
    public async Task Each_of_a_party_gets_his_share_by_his_own_weapon_and_silver_stays_whole()
    {
        using GameClient a = await JoinAsync("gapveteran");
        using GameClient b = await JoinAsync("gaprookie");
        var heard = new List<string>();
        a.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        MonsterDefinition crab = Context.Data.Monsters[203];
        lock (World.Sync)
        {
            ClientSession sa = Find("gapveteran")!, sb = Find("gaprookie")!;
            Arm(sa, 97);
            Arm(sb, 20);
            MonsterDefinition prey = Beast(crab, 77);
            Revive(prey);
            MonsterState state = World.Monster(prey);
            var team = new Team(991, sa);
            team.Members.Add(sb);
            PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
            teamProperty.SetValue(sa, team);
            teamProperty.SetValue(sb, team);
            try
            {
                for (int kill = 0; kill < 2; kill++)
                {
                    Revive(prey);
                    long veteran = Total(sa, Sword), rookie = Total(sb, Sword), vocation = sa.Character.VocationExp;
                    int silver = sa.Money + sb.Money;
                    // half of the health, then the killing blow: 5,000 + 10,000, of which 40 % at 20 levels below
                    Assert.True(Wound(sa, prey, state, 50));
                    Assert.Equal(veteran + 2000, Total(sa, Sword));
                    Wound(sa, prey, state, 50);
                    Assert.Equal(veteran + 6000, Total(sa, Sword));
                    Assert.Equal(Context.Data.Rules.Vocation.KillShare(10000, Sword, 0) * 40 / 100, sa.Character.VocationExp - vocation);
                    // the rookie's 30 % is not cut: the beast is far above him
                    Assert.Equal(rookie + 3000, Total(sb, Sword));
                    Assert.Equal(silver + 700, sa.Money + sb.Money);
                }
            }
            finally
            {
                teamProperty.SetValue(sa, null);
                teamProperty.SetValue(sb, null);
                Revive(crab);
            }
        }
        Assert.True(await a.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains("20 levels below", StringComparison.Ordinal)); }, Wait), "the captain was not told");
        await a.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        lock (heard) Assert.Single(heard, t => t.Contains("levels below", StringComparison.Ordinal) && t.Contains("40 %", StringComparison.Ordinal));
    }

    [Client070InstallFact]
    public async Task Bounty_targets_and_deck_fights_pay_in_full_and_an_untrained_weapon_counts_as_untrained()
    {
        using GameClient a = await JoinAsync("gapbounty");
        MonsterDefinition crab = Context.Data.Monsters[203];
        lock (World.Sync)
        {
            ClientSession s = Find("gapbounty")!;
            Arm(s, 97);
            Assert.Equal(10, Share(s, Beast(crab, 62)));
            MonsterDefinition target = Beast(crab, 62);
            target.Bounty = new BountyTarget { Holder = s, BountyId = 1 };
            Assert.Equal(100, Share(s, target));

            MonsterDefinition sailor = Beast(crab, 62);
            sailor.Id = 987_654_321;
            var actors = (IDictionary)typeof(BoardingDirectory).GetField("_actors", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(BoardingDirectory.Of(Context))!;
            actors[sailor.Id] = Activator.CreateInstance(actors.GetType().GetGenericArguments()[1]);
            try { Assert.Equal(100, Share(s, sailor)); }
            finally { actors.Remove(sailor.Id); }

            Research070Helpers.SetSkill(Context, s, Sword, 20);
            Assert.Equal(100, Share(s, Beast(crab, 1)));
        }
    }

    [Fact]
    public void The_Fury_Wolves_pay_in_full_from_their_own_level_up_to_the_highest_skill()
    {
        MonsterDefinition[] wolves = Context.Data.Monsters.Values.Where(m => m.Name.StartsWith("Fury ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(24, wolves.Length);
        SkillRules rules = Context.Data.Rules.Skills;
        Assert.All(wolves, w => Assert.Equal(100, rules.LevelGapPercent(rules.PhaseTwoCap, w.Level)));
    }

    [Client070InstallFact]
    public async Task Bots_earn_by_the_same_rule_and_hunt_near_their_own_level()
    {
        string work = TestFolders.New("levelgap");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.FullBots = false;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000;
        settings.Population.Size = 2;
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        lock (server.Context.World.Sync)
        {
            BotPopulation population = server.Population!;
            PopulationBot bot = population.Bots[0];
            CharacterRecord record = population.Record(bot)!;
            var progress = new RecordProgress(server.Context.Data, true);
            SkillRules rules = server.Context.Data.Rules.Skills;
            string weapon = progress.FightSkill(record);
            progress.SetSkillLevel(record, weapon, 60);
            record.AdvancedSkills.Add(weapon);
            // 52 pays a level 60 fighter in full; a sixth of all his skills would keep a specialist among the deer
            Assert.True(population.Simulator.MaxMonsterLevel(record) >= 52);
            Assert.Equal(100, rules.LevelGapPercent(60, 52));

            long Kill(int level)
            {
                record.SkillExperience[weapon] = 0;
                typeof(ActivitySimulator).GetMethod("KillOne", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(population.Simulator, [bot, record, new MonsterDefinition { Name = "Old Crab", Level = level, Hp = 100, KillExp = 10000 }, 0.0, weapon, population.Now, new Random(1)]);
                return record.SkillExperience[weapon];
            }
            Assert.Equal(20000, Kill(52));
            Assert.Equal(8000, Kill(40));
        }
    }

    /// <summary>The level range the rule was made for: with the rule no ground 20 or more levels below pays as much an hour as
    /// the own level does (a kill is at most 2.5 times as quick there, measured with real fights 2026-12-26).</summary>
    [Fact]
    public void Far_grounds_pay_less_than_the_own_level()
    {
        SkillRules rules = Context.Data.Rules.Skills;
        BountyDirectory wild = BountyDirectory.Of(Context);
        foreach (int level in new[] { 40, 60, 80, 97 })
            for (int prey = 5; prey <= level - 20; prey++)
                Assert.True(2.5 * wild.WildAt(prey).KillExp * rules.LevelGapPercent(level, prey) / 100 <= wild.WildAt(level).KillExp, $"level {level} in a level {prey} ground");
    }

    private static MonsterDefinition Beast(MonsterDefinition m, int level) => new()
    {
        Id = m.Id, Scene = m.Scene, Model = m.Model, Name = "Old Crab", Level = level, Hp = 100, Attack = 1, Gold = 700, GoldMax = 700, KillExp = 10000, X = m.X, Y = m.Y, Z = m.Z,
    };

    private void Arm(ClientSession s, int level)
    {
        Research070Helpers.SetSkill(Context, s, Sword, level);
        if (!s.Character.AdvancedSkills.Contains(Sword)) s.Character.AdvancedSkills.Add(Sword); // or the skill stands still at its first cap
        s.Character.Bags ??= [];
        s.Character.Bags[ViewId.Equipped] = new Dictionary<int, ItemStack> { [4] = new ItemStack { Name = "IDName00000347", Amount = 1 } };
        s.RefreshStats();
        Assert.Equal(Sword, s.FightingSkill());
        Assert.Equal(level, s.SkillLevel(Sword));
    }

    private static readonly MethodInfo WoundMethod = typeof(ClientSession).GetMethod("Wound", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static bool Wound(ClientSession session, MonsterDefinition monster, MonsterState state, int dealt)
        => (bool)WoundMethod.Invoke(session, [monster, state, dealt, 0xffff00u, true])!;

    private static int Share(ClientSession session, MonsterDefinition monster)
        => (int)typeof(ClientSession).GetMethod("LevelGapPercent", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(session, [monster])!;

    private long Total(ClientSession session, string skill)
    {
        SkillRules rules = Context.Data.Rules.Skills;
        return Enumerable.Range(1, Math.Max(0, session.SkillLevel(skill) - 1)).Sum(l => (long)rules.ExperienceToNext(l)) + session.Character.SkillExperience.GetValueOrDefault(skill);
    }

    private void Revive(MonsterDefinition m)
    {
        MonsterState state = World.Monster(m);
        (state.Dead, state.Hp, state.Owner, state.OwnedUntil, state.Exhausted, state.Respawns, state.CorpseShown) = (false, m.Hp, null, 0, false, 0, false);
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && Find(account) != null, Wait), "not in the world");
        return client;
    }
}
