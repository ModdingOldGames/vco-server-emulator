using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Route passives, potion/article buffs and "% chance" procs (docs/buffs.md "Route passives, procs and combat effects").
/// </summary>
[Collection("server")]
public sealed class Effects070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public Effects070Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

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
    public void Proc_texts_and_unparsed_article_effects_are_catalogued()
    {
        BuffCatalog buffs = Context.Data.Buffs;
        BuffProc rip = Assert.Single(buffs.Find("BF0795")!.Procs!);
        Assert.Equal(("Bleed", 35, 150), (rip.Kind, rip.Chance, rip.Amount));
        BuffProc salvo = Assert.Single(buffs.Find("BF001")!.Procs!);
        Assert.Equal(("Immobile", 15, 5, true), (salvo.Kind, salvo.Chance, salvo.Seconds, salvo.Sea));
        BuffProc weaken = Assert.Single(buffs.Find("BF0783")!.Procs!);
        Assert.Equal("Weaken", weaken.Kind);
        Assert.Equal(100, weaken.Stats!["DF"]);
        Assert.False(buffs.Find("BF0783")!.Effects.ContainsKey("DF"), "the target's defence leaked into the buff");
        Assert.Equal(-75, buffs.Find("BF1079")!.Effect("DamageTakenPercent"));
        Assert.Equal(2, buffs.Find("BF2041")!.Effect("Dodge"));
        Assert.Equal(1000, buffs.Find("BF2034")!.Effect("Shield"));
        Assert.Equal(100, buffs.Find("BF1015")!.Effect("DropPercent"));
        Assert.Equal(300000, buffs.Find("BF3061")!.Instant["Exp:PROFESSION"]);
        Assert.Equal(15, buffs.Find("BF0030")!.Effect("ShipHitPercent"));
        // Phase-3 infantry / naval articles whose names differ from the buff titles by a spelling.
        Assert.Equal("BF0831", buffs.ForItem("DJ003656")?.Key);
        Assert.Equal("BF0837", buffs.ForItem("DJ003662")?.Key);
        Assert.Equal("BF0843", buffs.ForItem("DJ003668")?.Key);
        int procs = buffs.ByKey.Values.Count(b => b.Procs is { Count: > 0 });
        _output.WriteLine($"buffs with procs: {procs}");
        Assert.True(procs >= 30, $"only {procs} buffs with procs");
    }

    [Client070InstallFact]
    public async Task Learned_passive_route_stunts_change_stats_and_sea_rolls()
    {
        (GameClient client, ClientSession s) = await JoinAsync("effroute");
        using GameClient _ = client;
        WorkStunt haleness = WorkStuntCatalog.Find("WORK_USKILL_JZ")!;
        Assert.True(haleness.Passive);
        Assert.Equal(500, haleness.ValueAt(1));
        Assert.Equal(1500, haleness.ValueAt(3));
        WorkStunt powder = WorkStuntCatalog.Find("WORK_USKILL_HYZS")!;
        lock (World.Sync)
        {
            int before = s.MaxHp;
            int hit = s.BuffEffect("ShipHitPercent");
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = haleness.Key, Level = 3 });
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = powder.Key, Level = 2 });
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "WORK_USKILL_EWZJ", Level = 5 });
            s.RefreshStats();
            Assert.Equal(before + 1500, s.MaxHp);
            Assert.Equal(hit + (int)powder.ValueAt(2), s.BuffEffect("ShipHitPercent"));
            Assert.Equal(-25, s.RouteEffect("HullTakenPercent"));
            // A weapon passive only counts with its weapon (Swordplay: sword).
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "WORK_USKILL_JSJT", Level = 1 });
            Assert.Equal(s.FightingSkill() == "SKILL_SWORD" ? 2 : 0, s.RouteEffect("Hit"));
        }
    }

    [Client070InstallFact]
    public void Every_passive_route_stunt_is_applied_or_documented()
    {
        var passives = WorkStuntCatalog.Stunts.Values.Where(s => s.Passive && s.Key.StartsWith("WORK_USKILL_", StringComparison.Ordinal)).Select(s => s.Key).ToList();
        var stat = ClientSession.RoutePassives.Keys.Concat(["WORK_USKILL_KB", "WORK_USKILL_CX"]).ToList();
        var modifiers = ClientSession.RouteStuntModifiers.Keys.ToList();
        var documented = ClientSession.RouteStuntsNotSimulated.Keys.ToList();
        _output.WriteLine($"passives {passives.Count}: stat/proc {stat.Count}, stunt modifiers {modifiers.Count}, not simulated {documented.Count}");
        Assert.Equal(65, passives.Count);
        Assert.Empty(passives.Where(k => !stat.Concat(modifiers).Concat(documented).Contains(k, StringComparer.OrdinalIgnoreCase)));
        Assert.Empty(modifiers.Intersect(documented, StringComparer.OrdinalIgnoreCase));
        // Every passive is applied: 20 stat passives + 2 procs + 43 stunt modifiers (the last 17 got mechanics of their own).
        Assert.Empty(documented);
        Assert.Equal(43, modifiers.Count);
        // The tree numbers the modifiers read.
        Assert.Equal(25, WorkStuntCatalog.Find("WORK_USKILL_DDYJ")!.ValueAt(5));
        Assert.Equal(12, WorkStuntCatalog.Find("WORK_USKILL_PHJX")!.ValueAt(1));
        Assert.Equal(0.75, WorkStuntCatalog.Find("WORK_USKILL_FJZS")!.ValueAt(2));
    }

    [Client070InstallFact]
    public async Task Passive_stunt_modifiers_change_the_stunts_they_name()
    {
        (GameClient client, ClientSession s) = await JoinAsync("effmods");
        using GameClient _ = client;
        var scripts = new List<string>();
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message.Text); };
        CombatRuleSet combat = Context.Data.Rules.Combat;
        lock (World.Sync)
        {
            void Learn(string key, int level) => s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
            CannonDefinition cannon = new() { Range = 100, FireAngle = 90 };
            Assert.Equal((100f, 90f, 100), (s.CannonRange(cannon), s.CannonFireAngle(cannon), s.RamTaken(100)));
            Learn("WORK_USKILL_DDYJ", 3);
            Learn("WORK_USKILL_PJGL", 2);
            Learn("WORK_USKILL_SXZJ", 5);
            Learn("WORK_USKILL_TJ", 2);
            Learn("WORK_USKILL_JIANSHOU", 3);
            Assert.Equal(115f, s.CannonRange(cannon));
            Assert.Equal(96f, s.CannonFireAngle(cannon));
            Assert.Equal(75, s.RamTaken(100));
            Assert.Equal((120, 70), (s.BoardingAttackPercent, s.BoardingTakenPercent));
            // Boarding: the same seeded fight costs a Tough Defense crew fewer sailors.
            int plain = SeaWorld.BoardingFight(80, 80, 5, 10, 4, new Random(7)).LostDefenders;
            int tough = SeaWorld.BoardingFight(80, 80, 5, 10, 4, new Random(7), 100, s.BoardingTakenPercent).LostDefenders;
            Assert.True(tough < plain, $"tough defense lost {tough}, plain {plain}");

            // Land: Lightning Slash / Rapid Fire second hits, Block, Full speed's sail limit.
            int second = combat.SecondHitPercent, blockTaken = combat.BlockDamagePercent;
            Assert.Equal(second, s.SecondHitPercent("SKILL_FALCHION"));
            Learn("WORK_USKILL_SSLK", 5);
            Learn("WORK_USKILL_SUSE", 1);
            Learn("WORK_USKILL_GD", 5);
            Learn("WORK_USKILL_QHQS", 2);
            Assert.Equal((int)Math.Round(second * 1.10), s.SecondHitPercent("SKILL_FALCHION"));
            Assert.Equal(second * 110 / 100, s.SecondHitPercent("SKILL_SHOT"));
            Assert.Equal(100 - (int)Math.Round((100 - blockTaken) * 1.5), s.BlockTakenPercent());
            Assert.Equal(80, s.FullSpeedSailLimit(60));

            // Work stunt cooldowns: Disclosure 10 s - Eagle Eye 4 x 2 s; Potshot 120 s - Rapid Firing 2 x 12 s.
            WorkStunt disclosure = WorkStuntCatalog.Find("WORK_USKILL_SP")!;
            Learn("WORK_USKILL_YY", 4);
            Learn("WORK_USKILL_PHJX", 2);
            Assert.Equal(Math.Max(1, disclosure.CooldownSeconds - 8), s.WorkStuntCooldown(disclosure));
            Assert.Equal(WorkStuntCatalog.Find("WORK_USKILL_LS")!.CooldownSeconds - 24, s.WorkStuntCooldown(WorkStuntCatalog.Find("WORK_USKILL_LS")!));

            // Guard + Strengthens Defense 5: the shield absorbs 1500 instead of 1000.
            Learn("WORK_USKILL_SH", 1);
            Learn("WORK_USKILL_QHJB", 5);
            Assert.True(s.ApplyBuff("BF2038", 600));
            s.RefreshStats();
            s.SetSp(s.MaxSp);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "WORK_USKILL_SH"));
            Assert.True(s.HasBuff("BF2034"), "Guard cast no shield");
            Assert.Equal(0, s.ReduceTaken(1400));
            Assert.Equal(100, s.ReduceTaken(200));
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(t => t.StartsWith("UniqueSkillReload WORK_USKILL_SH", StringComparison.Ordinal)); }, Wait));
        // Enhanced Sword Dance: no spread at scale 0.
        Assert.Single(Enumerable.Range(0, 20).Select(_ => CombatRules.Damage(combat, 500, 100, 110, 0)).Distinct());
    }

    [Client070InstallFact]
    public async Task Weapon_stunts_play_their_own_skill_clips()
    {
        (GameClient client, ClientSession s) = await JoinAsync("effclips");
        using GameClient _ = client;
        lock (World.Sync)
        {
            // ActGroup.ini codes 309 / 311 / 312 = skill<set>_1 / _3 / _4 (mainman.ani: skill4_1 Stab, skill5_3 Sniping,
            // skill1_4 Rage of God), not the plain attack.
            ActionTable actions = Context.Data.Actions;
            Assert.Equal(actions.IndexOf("309"), s.StuntAction("US_SWORD1"));
            Assert.Equal(actions.IndexOf("311"), s.StuntAction("US_SHOT3"));
            Assert.Equal(actions.IndexOf("312"), s.StuntAction("US_AXE4"));
            Assert.NotEqual(actions.Attack, s.StuntAction("US_FALCHION1"));
            Assert.True(actions.IndexOf("309") > 0);
        }
    }

    [Client070InstallFact]
    public async Task Procs_shields_crits_and_drop_buffs_work_in_combat()
    {
        (GameClient client, ClientSession s) = await JoinAsync("effprocs");
        using GameClient _ = client;
        lock (World.Sync)
        {
            MonsterDefinition monster = Context.Data.Monsters.Values.First(m => m.Hp > 100_000 || m.Level > 50);
            MonsterState state = World.Monster(monster, 0);
            Assert.True(s.ApplyBuff("BF0795", 600));
            int fired = 0, extra = 0;
            for (int i = 0; i < 400; i++)
            {
                int more = s.ProcsOnMonster(monster, state, 10);
                if (more > 0) { fired++; extra = more; }
            }
            _output.WriteLine($"bleed fired {fired}/400, last {s.LastProc}");
            Assert.InRange(fired, 80, 200);
            Assert.Equal(150, extra);
            s.RemoveBuff("BF0795");
            Assert.True(s.ApplyBuff("BF0783", 600));
            for (int i = 0; i < 400 && state.WeakenedBy("DF") == 0; i++) s.ProcsOnMonster(monster, state, 10);
            Assert.True(state.WeakenedBy("DF") > 0, "weaken proc never fired");

            // Shield: absorbs 1000, then is gone; damage taken buffs cut the rest.
            Assert.True(s.ApplyBuff("BF2034", 600));
            Assert.Equal(0, s.ReduceTaken(600));
            Assert.Equal(200, s.ReduceTaken(600));
            Assert.False(s.HasBuff("BF2034"));
            Assert.True(s.ApplyBuff("BF1079", 60));
            Assert.Equal(25, s.ReduceTaken(100));
            // Drop and passive-chance buffs.
            Assert.Equal(40, s.DropChance(40));
            Assert.True(s.ApplyBuff("BF1015", 60));
            Assert.Equal(80, s.DropChance(40));
            Assert.True(s.ApplyBuff("BF0765", 60));
            Assert.Equal(105, s.PassiveChance(100));
            // Article buffs with instant experience.
            int levels = s.TotalSkillLevel;
            Assert.True(s.ApplyBuff("BF3061", 1, "article DJ007116"));
            Assert.True(s.TotalSkillLevel > levels, "300,000 profession and sea battle experience gave no level");
        }
    }
}
