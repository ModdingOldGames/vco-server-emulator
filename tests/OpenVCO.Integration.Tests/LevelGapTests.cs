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

            // a pair of two schools: half for each skill, the far weaker one held to its own level
            weapon = Sword;
            const string other = Falchion;
            record.AdvancedSkills.Add(weapon);
            string Blade(string skill) => ItemCatalog.Names.Where(n => ClientSession.OneHandedBlade(n) && ItemCatalog.Text(n, "NeedSkill") == skill && ItemCatalog.Number(n, "AddAT") > 0).Order(StringComparer.Ordinal).First();
            record.AdvancedSkills.Add(other);
            (long Main, long Off) PairKill(int main, int off, bool sameSchool = false)
            {
                progress.SetSkillLevel(record, weapon, main);
                progress.SetSkillLevel(record, other, off);
                record.Bags![ViewId.Equipped] = new() { [1] = new ItemStack { Name = Blade(weapon), Amount = 1 }, [ViewId.OffHandSlot] = new ItemStack { Name = Blade(sameSchool ? weapon : other), Amount = 1 } };
                record.SkillExperience[other] = 0;
                Assert.Equal(weapon, progress.FightSkill(record));
                return (Kill(100), record.SkillExperience[other]);
            }
            Assert.Equal((10000, 10000), PairKill(100, 100));
            Assert.Equal((20000, 0), PairKill(100, 100, sameSchool: true));
            (long strong, long weak) = PairKill(100, 40);
            Assert.Equal(10000, strong);
            Assert.InRange(weak - Math.Min(10000, (long)BountyDirectory.Of(server.Context).WildAt(40).KillExp), -1, 1);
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

    private const string Falchion = "SKILL_FALCHION", Hand = "SKILL_HAND";

    /// <summary>Two weapons of different schools share blow and kill half and half, whichever hand struck; the bare hands learn once
    /// (owner 2026-12-29).</summary>
    [Client070InstallFact]
    public async Task Two_schools_share_the_experience_and_one_school_keeps_it()
    {
        using GameClient a = await JoinAsync("pairshare");
        using GameClient b = await JoinAsync("pairmate");
        MonsterDefinition crab = Context.Data.Monsters[203];
        lock (World.Sync)
        {
            ClientSession s = Find("pairshare")!, mate = Find("pairmate")!;
            FieldInfo offHand = typeof(ClientSession).GetField("_offHandBlow", BindingFlags.NonPublic | BindingFlags.Instance)!;
            MonsterDefinition prey = Beast(crab, 60);
            Revive(prey);
            MonsterState state = World.Monster(prey);
            (long Sword, long Falchion, long Hand) Fight(ClientSession who, bool left)
            {
                (long x, long y, long z) = (Total(who, Sword), Total(who, Falchion), Total(who, Hand));
                Revive(prey);
                offHand.SetValue(s, left);
                try { Wound(s, prey, state, 50); Wound(s, prey, state, 50); }
                finally { offHand.SetValue(s, false); }
                return (Total(who, Sword) - x, Total(who, Falchion) - y, Total(who, Hand) - z);
            }
            try
            {
                Pair(s, 60, 60, null);
                (long one, long none, long bare) = Fight(s, false);
                Assert.Equal((15000, 0), (one, none));
                Assert.True(bare > 0);

                Pair(s, 60, 60, 6);
                Assert.Equal((7500, 7500, bare), Fight(s, false));
                Assert.Equal((7500, 7500, bare), Fight(s, true));

                Pair(s, 60, 60, 5); // one school twice
                Assert.Equal((one, 0, bare), Fight(s, false));
                Assert.Equal((one, 0, bare), Fight(s, true));

                // each skill has its own level gap: 60 is 20 below 80 (40 %) and whole for 70 (90 %)
                Pair(s, 80, 70, 6);
                Assert.Equal((3000, 6750), (Fight(s, false) is var gap ? gap.Sword : 0, gap.Falchion));

                // a teammate's 30 % is shared the same way
                Pair(s, 60, 60, null);
                Pair(mate, 60, 60, 6);
                var team = new Team(992, s);
                team.Members.Add(mate);
                PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
                teamProperty.SetValue(s, team);
                teamProperty.SetValue(mate, team);
                try { Assert.Equal((1500, 1500), (Fight(mate, false) is var part ? part.Sword : 0, part.Falchion)); }
                finally { teamProperty.SetValue(s, null); teamProperty.SetValue(mate, null); }
            }
            finally { Revive(crab); }
        }
    }

    /// <summary>A strong fighter does not rush a weak second skill: its half is held to a monster of its own level, the rest is lost. In
    /// either hand, on bounty targets and against captains too, and never more than one weapon alone would bring.</summary>
    [Client070InstallFact]
    public async Task A_skill_far_below_the_other_earns_what_its_own_level_pays()
    {
        using GameClient a = await JoinAsync("pairgap");
        using GameClient b = await JoinAsync("pairfoe");
        MonsterDefinition crab = Context.Data.Monsters[203];
        lock (World.Sync)
        {
            ClientSession s = Find("pairgap")!, foe = Find("pairfoe")!;
            int own = (int)BountyDirectory.Of(Context).WildAt(40).KillExp;
            MonsterDefinition prey = Beast(crab, 100);
            prey.KillExp = own * 10;
            Revive(prey);
            MonsterState state = World.Monster(prey);
            (long Sword, long Falchion) Kill(int damage = 100)
            {
                (long x, long y) = (Total(s, Sword), Total(s, Falchion));
                Revive(prey);
                Wound(s, prey, state, damage);
                return (Total(s, Sword) - x, Total(s, Falchion) - y);
            }
            try
            {
                Pair(s, 100, 40, 6);
                (long strong, long weak) = Kill();
                Assert.Equal(prey.KillExp / 2, strong);
                Assert.InRange(weak, own / 2 - 1, own / 2);
                Assert.InRange(Kill(50).Falchion, own / 4 - 1, own / 4);
                Pair(s, 40, 100, 6); // the weak one in the main hand
                (weak, strong) = Kill();
                Assert.Equal(prey.KillExp / 2, strong);
                Assert.InRange(weak, own / 2 - 1, own / 2);
                Pair(s, 48, 40, 6); // eight levels are no wide gap
                Assert.Equal((prey.KillExp / 2, prey.KillExp / 2), Kill());

                prey.Bounty = new BountyTarget { Holder = s, BountyId = 1 };
                Pair(s, 100, 40, 6);
                MethodInfo gain = typeof(ClientSession).GetMethod("GainFightExperience", BindingFlags.NonPublic | BindingFlags.Instance)!;
                (long x0, long y0) = (Total(s, Sword), Total(s, Falchion));
                gain.Invoke(s, [(long)prey.KillExp, (double)prey.KillExp, 0, 100]);
                Assert.Equal(prey.KillExp / 2, Total(s, Sword) - x0);
                Assert.InRange(Total(s, Falchion) - y0, own / 2 - 1, own / 2);

                // a duel: a tenth of the other's health
                MethodInfo land = typeof(ClientSession).GetMethod("LandPlayerBlow", BindingFlags.NonPublic | BindingFlags.Instance)!;
                (long Sword, long Falchion) Duel()
                {
                    foe.SetHp(foe.MaxHp);
                    (long x, long y) = (Total(s, Sword), Total(s, Falchion));
                    land.Invoke(s, [foe, Math.Max(1, foe.MaxHp / 10)]);
                    return (Total(s, Sword) - x, Total(s, Falchion) - y);
                }
                Pair(foe, 100, 100, null);
                Pair(s, 100, 40, null);
                long alone = Duel().Sword;
                Pair(s, 100, 100, 6);
                Assert.Equal(alone, Duel() is var even ? even.Sword + even.Falchion : 0);
                Assert.InRange(even.Sword - even.Falchion, 0, 1);
                Pair(s, 100, 40, 6);
                (strong, weak) = Duel();
                Assert.Equal(even.Sword, strong);
                Assert.InRange(weak, 0, Math.Min(even.Falchion, own / 10 + 1));
            }
            finally { Revive(crab); }
        }
    }

    [Theory]
    [InlineData(500, 40, 48, 100, 1000, 500)] // eight levels below: whole
    [InlineData(500, 40, 49, 100, 1000, 50)]  // nine: held to its own level
    [InlineData(500, 40, 100, 2000, 1000, 500)] // a weak monster pays what it pays
    [InlineData(500, 100, 40, 100, 1000, 500)] // the higher skill is never held
    public void The_safeguard_holds_only_a_skill_far_below(long part, int level, int other, double own, double worth, long gets)
        => Assert.Equal(gets, Context.Data.Rules.Skills.PairPart(part, level, other, own, worth));

    private void Pair(ClientSession s, int sword, int falchion, int? offKind)
    {
        foreach ((string skill, int level) in new[] { (Sword, sword), (Falchion, falchion), (Hand, 30) })
        {
            Research070Helpers.SetSkill(Context, s, skill, level);
            s.Character.SkillExperience[skill] = 0;
            if (!s.Character.AdvancedSkills.Contains(skill)) s.Character.AdvancedSkills.Add(skill);
        }
        s.Character.Bags ??= [];
        var worn = new Dictionary<int, ItemStack> { [1] = new ItemStack { Name = "IDName00000347", Amount = 1 } };
        if (offKind is { } kind)
            worn[ViewId.OffHandSlot] = new ItemStack { Name = ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == kind && ClientSession.OneHanded(n) && ItemCatalog.Number(n, "AddAT") > 0).Order(StringComparer.Ordinal).First(), Amount = 1 };
        s.Character.Bags[ViewId.Equipped] = worn;
        s.RefreshStats();
        Assert.Equal(Sword, s.FightingSkill());
        Assert.Equal(offKind != null, s.OffHandWeapon != null);
    }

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
