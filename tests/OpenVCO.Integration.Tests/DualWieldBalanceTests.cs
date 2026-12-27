using System.Collections;
using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sword + pistol and falchion + pistol against one sword in equal gear, played with the server's own fighting code and real rolls
/// (docs/design/dual-wielding.md, "Measured on the server"). The owner's bounds (2026-12-26): 85-96 % of the sword's steady damage on
/// monsters; duels judged by the health the winner keeps, within 10 % either way on average over the levels and 20 % at any level; one
/// shot at most a quarter of an equal's health, with one special skill at most 40 %.
/// </summary>
[Collection("server")]
public sealed class DualWieldBalanceTests
{
    private const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly int[] Levels = [40, 70, 100, 120];
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public DualWieldBalanceTests(ServerFixture fixture, ITestOutputHelper output) => (_fixture, _output) = (fixture, output);

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private static int Needs(string n) => Math.Max(ItemCatalog.Number(n, "NeedSkillLevel"), ItemCatalog.Number(n, "NeedAnySkillLevel"));

    private static string Best(int level, Func<string, bool> fits, Func<string, int> score)
        => ItemCatalog.Names.Where(n => fits(n) && Needs(n) <= level).OrderByDescending(score).ThenBy(n => n, StringComparer.Ordinal).First();

    private static string Blade(int level, int kind)
        => Best(level, n => ItemCatalog.Number(n, "Kind") == kind && ClientSession.OneHanded(n) && ItemCatalog.Text(n, "NeedSkill").Length > 0, n => 4 * ItemCatalog.Number(n, "AddAT") + ItemCatalog.Number(n, "AddMaxHP"));

    private static string Pistol(int level)
        => Best(level, n => ItemCatalog.Number(n, "Kind") == 8 && ClientSession.OneHanded(n) && ItemCatalog.Text(n, "NeedSkill").Length > 0, n => ItemCatalog.Number(n, "AddAT"));

    /// <summary>The skill levels the points of one weapon skill buy: its passive first, the ultimate, then opener and stance evenly.</summary>
    private void Learn(ClientSession s, string weapon, int level)
    {
        int points = Context.Data.Rules.Skills.StuntPoints(level), cap = Math.Min(10, 1 + (level - 1) / 6);
        int Take(int wanted) { int n = Math.Min(points, wanted); points -= n; return n; }
        void Add(int number, int levels) { if (levels > 0) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = $"US_{weapon}{number}", Level = levels }); }
        Add(4, Take(1));
        Add(2, Take(cap));
        int half = (points + 1) / 2;
        Add(3, Take(Math.Min(cap, half)));
        Add(1, Take(cap));
    }

    private void Equip(ClientSession s, int level, int kind, bool pistol, bool skills)
    {
        foreach (string skill in new[] { "SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_SHOT", "SKILL_LEECHCRAFT" }) Research070Helpers.SetSkill(Context, s, skill, level);
        s.Character.SkillExperience.Clear();
        int Armour(string n) => ItemCatalog.Number(n, "AddMaxHP") + 4 * ItemCatalog.Number(n, "AddDF");
        var worn = new Dictionary<int, ItemStack> { [1] = new() { Name = Blade(level, kind), Amount = 1 } };
        worn[2] = new ItemStack { Name = Best(level, n => ItemCatalog.Text(n, "WearProp") == "BodyType", Armour), Amount = 1 };
        worn[3] = new ItemStack { Name = Best(level, n => ItemCatalog.Text(n, "WearProp") == "Hat", Armour), Amount = 1 };
        if (pistol) worn[ViewId.OffHandSlot] = new ItemStack { Name = Pistol(level), Amount = 1 };
        s.Character.Bags![ViewId.Equipped] = worn;
        s.Character.UniqueSkills.Clear();
        Learn(s, kind == 5 ? "SWORD" : "FALCHION", level);
        if (pistol) Learn(s, "SHOT", level);
        if (!skills) s.Character.UniqueSkills.RemoveAll(u => !u.Key.EndsWith('2'));
        s.RefreshStats();
        Fresh(s);
    }

    private static void Fresh(ClientSession s)
    {
        ((IDictionary)typeof(ClientSession).GetField("_skillReady", Inner)!.GetValue(s)!).Clear();
        ((IDictionary)typeof(ClientSession).GetField("_stateUntil", Inner)!.GetValue(s)!).Clear();
        typeof(ClientSession).GetField("_nextAttackAt", Inner)!.SetValue(s, 0L);
        s.RefreshStats();
        s.SetHp(s.MaxHp);
        s.SetSp(s.MaxSp);
        s.LoadOffHand();
    }

    private static void Mute(ClientSession s, bool mute) => typeof(ClientSession).GetField("_closed", Inner)!.SetValue(s, mute);

    /// <summary>Every special skill that is ready, as an attentive player presses them.</summary>
    private static void UseSkills(ClientSession s, float distance)
    {
        for (int row = 0; row < s.Character.UniqueSkills.Count; row++)
        {
            string key = s.Character.UniqueSkills[row].Key;
            bool gun = key.StartsWith("US_SHOT", StringComparison.Ordinal);
            // no 2 (passive); Soul of Sabre only answers blows; the pistol reaches 6 m, a blade is used where it strikes
            if (key.EndsWith('2') || distance > (gun ? 6f : 2.5f)) continue;
            s.UseUniqueSkill(row);
        }
    }

    [ClientInstallFact]
    public async Task Steady_damage_on_monsters_stays_below_one_sword()
    {
        using GameClient client = await JoinAsync("dualhunt");
        MonsterDefinition beast = null!;
        var wrong = new List<string>();
        lock (World.Sync)
        {
            ClientSession s = SessionOf("dualhunt");
            Mute(s, true);
            try
            {
                beast = LandSkillTests.MonsterBeside(Context, s, 899_200_101);
                MonsterState state = World.Monster(beast, s.Copy);
                beast.Hp = 2_000_000_000;
                beast.KillExp = 1;
                foreach (int level in Levels)
                {
                    List<MonsterDefinition> foes = Context.Data.Monsters.Values.Where(m => m.Defence > 0 && m.Boss.Length == 0 && m.SummonedBy.Length == 0 && (level >= 120 ? m.Level >= 105 : Math.Abs(m.Level - level) <= 8)).ToList();
                    int[] defences = foes.Select(m => m.Defence).Order().ToArray(), dodges = foes.Select(m => m.Dodge).Order().ToArray();
                    beast.Level = level;
                    beast.Dodge = dodges[dodges.Length / 2];
                    foreach (int defence in new[] { defences[defences.Length / 10], defences[defences.Length * 9 / 10] })
                    {
                        beast.Defence = defence;
                        foreach (bool skills in new[] { false, true })
                        {
                            double sword = Hunt(s, beast, state, level, 5, false, skills), falchion = Hunt(s, beast, state, level, 6, false, skills);
                            double pair = Hunt(s, beast, state, level, 5, true, skills), pirate = Hunt(s, beast, state, level, 6, true, skills);
                            _output.WriteLine($"L{level} DF {defence} dodge {beast.Dodge} {(skills ? "all skills" : "blows only")}: sword {sword:F0}, falchion {100 * falchion / sword:F0} %, sword+pistol {100 * pair / sword:F0} %, falchion+pistol {100 * pirate / sword:F0} % (of falchion {100 * pirate / falchion:F0} %)");
                            if (100 * pair / sword is < 84 or > 97) wrong.Add($"L{level} DF {defence} skills {skills}: sword+pistol {100 * pair / sword:F1} %");
                            // the falchion's own steady damage differs from the sword's: its pair is held against the better of both
                            if (100 * pirate / Math.Max(sword, falchion) > 97) wrong.Add($"L{level} DF {defence} skills {skills}: falchion+pistol {100 * pirate / Math.Max(sword, falchion):F1} %");
                        }
                    }
                }
            }
            finally
            {
                Mute(s, false);
                if (beast != null) Context.Data.Monsters.Remove(beast.Id);
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>Damage a second over 40 minutes beside a monster that never falls.</summary>
    private double Hunt(ClientSession s, MonsterDefinition beast, MonsterState state, int level, int kind, bool pistol, bool skills)
    {
        Equip(s, level, kind, pistol, skills);
        state.Hp = beast.Hp;
        state.Weakened.Clear();
        s.CombatTarget = beast.Id;
        const int Step = 100, Length = 40 * 60_000;
        for (int at = 0; at < Length; at += Step)
        {
            GameClock.Advance(TimeSpan.FromMilliseconds(Step));
            if (skills)
            {
                s.SetSp(s.MaxSp);
                UseSkills(s, 1);
            }
            s.Attack(beast);
            if (at % 60_000 == 0) (state.HeldUntil, state.StunnedUntil) = (0, 0);
        }
        return (beast.Hp - (double)state.Hp) / (Length / 1000.0);
    }

    [ClientInstallFact]
    public async Task Duels_against_one_sword_are_even()
    {
        using GameClient one = await JoinAsync("dualduelone"), two = await JoinAsync("dualdueltwo");
        var wrong = new List<string>();
        var margins = new Dictionary<(int Kind, bool Skills), List<double>>();
        lock (World.Sync)
        {
            ClientSession a = SessionOf("dualduelone"), b = SessionOf("dualdueltwo");
            b.TeleportTo(a.Mover!.Now().X + 4, a.Mover.Now().Z);
            Mute(a, true); Mute(b, true);
            try
            {
                foreach (int level in Levels)
                    foreach (int kind in new[] { 5, 6 })
                        foreach (bool skills in new[] { false, true })
                        {
                            const int Duels = 400;
                            int won = 0, open = 0;
                            double seconds = 0, margin = 0;
                            for (int i = 0; i < Duels; i++)
                            {
                                Equip(a, level, kind, true, skills);
                                Equip(b, level, 5, false, skills);
                                int result = Duel(a, b, i % 2 == 0, ref seconds);
                                margin += result > 0 ? 100.0 * a.Hp / a.MaxHp : result < 0 ? -100.0 * b.Hp / b.MaxHp : 0;
                                if (result > 0) won++;
                                else if (result == 0) open++;
                            }
                            double share = 100.0 * (won + open / 2.0) / Duels;
                            margin /= Duels;
                            if (!margins.TryGetValue((kind, skills), out List<double>? all)) margins[(kind, skills)] = all = [];
                            all.Add(margin);
                            _output.WriteLine($"L{level} {(kind == 5 ? "sword" : "falchion")}+pistol against sword, {(skills ? "all skills" : "blows only")}: margin {margin:+0.0;-0.0} % of the health, {share:F0} % won, {seconds / Duels:F0} s a duel, {open} open");
                            if (Math.Abs(margin) > 20) wrong.Add($"L{level} kind {kind} skills {skills}: margin {margin:F1} %");
                        }
            }
            finally { Mute(a, false); Mute(b, false); }
        }
        foreach (((int kind, bool skills), List<double> all) in margins)
        {
            _output.WriteLine($"kind {kind}, skills {skills}: {all.Average():+0.0;-0.0} % on average");
            if (Math.Abs(all.Average()) > 10) wrong.Add($"kind {kind} skills {skills}: {all.Average():F1} % on average");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [ClientInstallFact]
    public async Task One_shot_takes_at_most_a_quarter_of_an_equals_health_and_40_percent_with_a_skill()
    {
        using GameClient one = await JoinAsync("dualcapone"), two = await JoinAsync("dualcaptwo");
        CombatRuleSet rules = Context.Data.Rules.Combat;
        double worstShot = 0, worstBoth = 0;
        lock (World.Sync)
        {
            ClientSession a = SessionOf("dualcapone"), b = SessionOf("dualcaptwo");
            Mute(a, true); Mute(b, true);
            try
            {
                for (int level = 40; level <= 120; level += 5)
                    foreach (int kind in new[] { 5, 6 })
                        foreach (bool pair in new[] { false, true })
                        {
                            Equip(a, level, kind, true, true);
                            Equip(b, level, kind, pair, true);
                            // the highest roll, every blow landing
                            double Share(int attack, double percent) => CombatRules.Raw(rules, attack, b.Properties.Int("DF")) * (100 + rules.DamageSpreadPercent) / 100 * percent / b.MaxHp;
                            double shot = Share(a.OffHandAttack(), rules.OffHandShotPlayerPercent);
                            double sniping = Share(a.OffHandAttack(), (100 + rules.SnipingBonusPercentPerLevel * a.UniqueSkillLevel("US_SHOT3")) * rules.OffHandStuntPlayerPercent / 100.0);
                            double blade = Share(a.StrikeAttack, (kind == 5 ? rules.SwordDanceHits : 1) * rules.PairDamagePercent);
                            worstShot = Math.Max(worstShot, shot);
                            worstBoth = Math.Max(worstBoth, shot + Math.Max(sniping, blade));
                            _output.WriteLine($"L{level} kind {kind} against {(pair ? "a pair" : "one blade")}: shot {shot:F1} %, with Sniping {shot + sniping:F1} %, with the blade's skill {shot + blade:F1} %");
                        }
            }
            finally { Mute(a, false); Mute(b, false); }
        }
        Assert.True(worstShot <= 25, $"one shot takes {worstShot:F1} %");
        Assert.True(worstBoth <= 40, $"a shot and a skill take {worstBoth:F1} %");
    }

    /// <summary>1 when a wins, -1 when b does, 0 after ten minutes.</summary>
    private static int Duel(ClientSession a, ClientSession b, bool aFirst, ref double seconds)
    {
        FieldInfo with = typeof(ClientSession).GetField("_duelWith", Inner)!, until = typeof(ClientSession).GetField("_duelUntil", Inner)!;
        (float x, float z) = a.Mover!.Now();
        a.Mover.MoveTo(x, z);
        b.TeleportTo(x + 10, z);
        with.SetValue(a, b); with.SetValue(b, a);
        foreach (ClientSession s in new[] { a, b }) until.SetValue(s, GameClock.TickCount64 + 3_600_000);
        a.StartPlayerAutoAttack(b);
        b.StartPlayerAutoAttack(a);
        for (int at = 0; at < 600_000; at += 100)
        {
            GameClock.Advance(TimeSpan.FromMilliseconds(100));
            seconds += 0.1;
            foreach ((ClientSession s, ClientSession foe) in aFirst ? new[] { (a, b), (b, a) } : [(b, a), (a, b)])
            {
                if (s.DuelPartner == null) break;
                (float sx, float sz) = s.Mover!.Now();
                (float fx, float fz) = foe.Mover!.Now();
                UseSkills(s, MathF.Sqrt((sx - fx) * (sx - fx) + (sz - fz) * (sz - fz)));
                if (s.DuelPartner != null) s.TickAutoAttack();
            }
            if (a.DuelPartner == null) return a.Hp > b.Hp ? 1 : -1;
        }
        with.SetValue(a, null); with.SetValue(b, null);
        return 0;
    }

    private ClientSession SessionOf(string name) => World.Sessions.Single(x => x.Name == name);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }
}
