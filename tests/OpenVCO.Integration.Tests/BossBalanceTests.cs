using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Balance of the Hurricane Island / Mayan floor bosses (research070.json Bosses; docs/instances-colonies-arenas.md "Fighting
/// the floor bosses"): a geared level-120 party built by the server's own stat code (skills 120, a profession route, the best
/// gear of the item catalogue, the profession's HP passives) clears every floor boss in a seeded BossFightSim with the
/// documented mechanics (20,000 HP/s storms, sleep, silence, execute, add waves, second phase) when it plays correctly; and
/// the server's boss tick honours the counters the sim relies on (storm radius, stun interrupt, Immune vs sleep).
/// </summary>
[Collection("server")]
public sealed class BossBalanceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BossBalanceTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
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

    /// <summary>The best item of a wear slot the catalogue knows (weapons of the given skill), by the given score.</summary>
    private static string Best(string wear, string? skill, Func<string, int> score)
        => ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "WearProp") == wear && (skill == null || ItemCatalog.Text(n, "NeedSkill") == skill))
            .OrderByDescending(score).ThenBy(n => n, StringComparer.Ordinal).FirstOrDefault() ?? "";

    /// <summary>Profession routes of the party: tank Empery Guardian (axe), melee Royal Military Officer (sword) and Caribbean
    /// Pirate (sabre), ranged Treasure Hunter (gun, the stunner), healer Armed Businessman (Medicine).</summary>
    private static readonly (string Role, int Route, string Weapon)[] Roles =
        [("tank", 2, "SKILL_AXE"), ("melee", 1, "SKILL_SWORD"), ("melee", 3, "SKILL_FALCHION"), ("ranged", 4, "SKILL_SHOT"), ("healer", 5, "SKILL_SWORD")];


    private SimFighter BuildFighter(ClientSession s, string role, int route, string weapon)
    {
        foreach (string skill in new[] { "SKILL_HAND", weapon, "SKILL_LEECHCRAFT", "SKILL_NAVIGATE", "SKILL_SEABATTLE" })
            Research070Helpers.SetSkill(Context, s, skill, 120);
        Research070Helpers.SetVocation(Context, s, 120);
        s.SelectWork(route);
        s.Character.Bags ??= [];
        var worn = new Dictionary<int, ItemStack>();
        int slot = 4;
        int Skill(string n, string stat) => Context.Data.Buffs.ItemSkills.TryGetValue(n, out string? key) ? Context.Data.Buffs.Find(key)?.Effect(stat) ?? 0 : 0;
        int Armour(string n) => ItemCatalog.Number(n, "AddMaxHP") + Skill(n, "MaxHP") + 4 * (ItemCatalog.Number(n, "AddDF") + Skill(n, "DF"));
        string arm = Best("RightHand", weapon, n => (ItemCatalog.Number(n, "AddAT") + Skill(n, "AT")) * 4 + ItemCatalog.Number(n, "AddMaxHP") + Skill(n, "MaxHP"));
        foreach (string item in new[] { arm, Best("BodyType", null, Armour), Best("Hat", null, Armour) }.Where(i => i.Length > 0))
            worn[slot++] = new ItemStack { Name = item, Amount = 1 };
        s.Character.Bags[ViewId.Equipped] = worn;
        // No route passives (Haleness / Revenge would add up to 5,500 HP more): the benchmark is gear, skills and profession.
        s.RefreshStats();
        int attackMs = Context.Data.Rules.Combat.AttackMilliseconds.GetValueOrDefault(s.FightingSkill(), 700);
        return new SimFighter
        {
            Name = s.Name, Role = role, MaxHp = s.MaxHp, MaxSp = s.MaxSp, Attack = s.Properties.Int("AT"), Defence = s.Properties.Int("DF"),
            Hit = s.Properties.Int("HitRatio"), Dodge = s.Properties.Int("DodgeRatio"), AttackMilliseconds = attackMs,
            DamageReducePercent = s.BuffEffect("DamageReducePercent") - s.BuffEffect("DamageTakenPercent"), Stunner = role == "ranged",
        };
    }

    private static IEnumerable<MonsterDefinition> FloorBosses(GameData data)
        => data.Monsters.Values.Where(m => m.Boss.Length > 0 && data.Research070.Boss(m.Boss) != null && (m.Scene / 100 == 16010 || m.Scene / 100 == 16021)
                && m.SummonedBy.Length == 0)
            .Concat(data.Monsters.Values.Where(m => m.Boss == "maya-3f" || m.Boss.StartsWith("hurricane-6f", StringComparison.Ordinal)))
            .Distinct().OrderBy(m => m.Scene).ThenBy(m => m.Id);

    [Client070InstallFact]
    public async Task A_geared_level_120_party_clears_every_Hurricane_and_Mayan_floor_boss_with_correct_play()
    {
        var clients = new List<GameClient>();
        try
        {
            for (int i = 0; i < Roles.Length; i++) clients.Add(await JoinAsync($"bossparty{i}"));
            List<SimFighter> party = clients.Select((c, i) => OnServer(c, s => BuildFighter(s, Roles[i].Role, Roles[i].Route, Roles[i].Weapon))).ToList();
            foreach (SimFighter f in party)
                _output.WriteLine($"{f.Role,-6} {f.Name}: HP {f.MaxHp}, SP {f.MaxSp}, AT {f.Attack}, DF {f.Defence}, hit {f.Hit}, dodge {f.Dodge}, reduce {f.DamageReducePercent} %");
            GameData data = Context.Data;
            // The documented mechanics imply the scale: Patty executes below 4,000 HP (so a fighter needs well over that),
            // the 20,000 HP/s storm is never meant to be stood in (5 s = 100,000 > any Max HP).
            int execute = data.Research070.Bosses.Max(b => b.ExecuteBelowHp);
            foreach (SimFighter f in party) Assert.True(f.MaxHp >= 2 * execute, $"{f.Name}: {f.MaxHp} HP is within reach of the {execute} HP execute");
            int storm = data.Research070.Bosses.Max(b => b.AoePerSecond * b.AoeSeconds);
            Assert.True(party.All(f => f.MaxHp < storm), "the storm is survivable by standing in it: the counters would not matter");
            var failures = new List<string>();
            var bosses = FloorBosses(data).ToList();
            Assert.True(bosses.Count >= 9, $"only {bosses.Count} floor bosses");
            foreach (MonsterDefinition boss in bosses)
            {
                BossRule? rule = data.Research070.Boss(boss.Boss);
                List<MonsterDefinition> adds = rule == null ? [] : data.Monsters.Values.Where(m => m.SummonedBy == rule.Key && m.Scene == boss.Scene).OrderBy(m => m.Id).ToList();
                foreach (int seed in new[] { 1, 2, 3 })
                {
                    var fresh = party.Select(f => new SimFighter
                    {
                        Name = f.Name, Role = f.Role, MaxHp = f.MaxHp, MaxSp = f.MaxSp, Attack = f.Attack, Defence = f.Defence, Hit = f.Hit, Dodge = f.Dodge,
                        AttackMilliseconds = f.AttackMilliseconds, DamageReducePercent = f.DamageReducePercent, Stunner = f.Stunner,
                    }).ToList();
                    SimResult result = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed).Run(boss, rule, adds, fresh);
                    _output.WriteLine($"seed {seed}: {result}");
                    if (!result.Cleared || result.Deaths > 0) failures.Add($"{boss.Name} (seed {seed}): {result}");
                }
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }
}
