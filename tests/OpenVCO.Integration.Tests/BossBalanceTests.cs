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
    private static string Best(string wear, string? skill, Func<string, int> score, int gear = 120, bool reborn = true)
        => ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "WearProp") == wear && (skill == null || ItemCatalog.Text(n, "NeedSkill") == skill)
                && (reborn || !n.StartsWith("OVR", StringComparison.Ordinal))
                && Math.Max(ItemCatalog.Number(n, "NeedSkillLevel"), ItemCatalog.Number(n, "NeedAnySkillLevel")) <= gear)
            .OrderByDescending(score).ThenBy(n => n, StringComparer.Ordinal).FirstOrDefault() ?? "";

    /// <summary>Profession routes of the party: tank Empery Guardian (axe), melee Royal Military Officer (sword) and Caribbean
    /// Pirate (sabre), ranged Treasure Hunter (gun, the stunner), healer Armed Businessman (Medicine).</summary>
    private static readonly (string Role, int Route, string Weapon)[] Roles =
        [("tank", 2, "SKILL_AXE"), ("melee", 1, "SKILL_SWORD"), ("melee", 3, "SKILL_FALCHION"), ("ranged", 4, "SKILL_SHOT"), ("healer", 5, "SKILL_SWORD")];


    private SimFighter BuildFighter(ClientSession s, string role, int route, string weapon, int gear = 120, bool reborn = true, string? body = null, int level = 120)
    {
        foreach (string skill in new[] { "SKILL_HAND", weapon, "SKILL_LEECHCRAFT", "SKILL_NAVIGATE", "SKILL_SEABATTLE" })
            Research070Helpers.SetSkill(Context, s, skill, level);
        Research070Helpers.SetVocation(Context, s, level);
        s.SelectWork(route);
        s.Character.Bags ??= [];
        var worn = new Dictionary<int, ItemStack>();
        int slot = 4;
        // worn item skills only: an active one (cooldown, SP) is used in the fight, not worn (SimFighter.Skills)
        int Skill(string n, string stat) => Context.Data.Buffs.ItemSkills.TryGetValue(n, out string? key) && Context.Data.Buffs.Find(key) is { Active: false } b ? b.Effect(stat) : 0;
        int Armour(string n) => ItemCatalog.Number(n, "AddMaxHP") + Skill(n, "MaxHP") + 4 * (ItemCatalog.Number(n, "AddDF") + Skill(n, "DF"));
        string arm = Best("RightHand", weapon, n => (ItemCatalog.Number(n, "AddAT") + Skill(n, "AT")) * 4 + ItemCatalog.Number(n, "AddMaxHP") + Skill(n, "MaxHP"), gear, reborn);
        foreach (string item in new[] { arm, body ?? Best("BodyType", null, Armour, gear, reborn), Best("Hat", null, Armour, gear, reborn) }.Where(i => i.Length > 0))
            worn[slot++] = new ItemStack { Name = item, Amount = 1 };
        s.Character.Bags[ViewId.Equipped] = worn;
        // No route passives (Haleness / Revenge would add up to 5,500 HP more): the benchmark is gear, skills and profession.
        s.RefreshStats();
        return Research070Helpers.Fighter(Context, s, role);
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
                    var fresh = party.Select(f => f.Fresh()).ToList();
                    SimResult result = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed).Run(boss, rule, adds, fresh);
                    _output.WriteLine($"seed {seed}: {result}, potions {result.PotionsUsed}");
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

    /// <summary>Owner rule (2026-12-23), limit set with the owner's yes to the middle way (2026-12-28: Lens calls 6 lizards; 2026-12-29: Patty 206,000
    /// HP): a full party of level-111 characters (no profession route yet) in the best gear up to level 111 clears each boss in at least
    /// 8 of 10 seeds, with at least one death in at least 6 of them; level-120 characters in the Storm-Coast set clear them cleanly in at
    /// least 8 of 10 (live monster pace, no recovery in the fight, as the server).</summary>
    [Client070InstallFact]
    public async Task Lens_and_Patty_are_very_hard_in_the_111_gear()
    {
        var clients = new List<GameClient>();
        try
        {
            for (int i = 0; i < Roles.Length; i++) clients.Add(await JoinAsync($"boss111party{i}"));
            GameData data = Context.Data;
            var faults = new List<string>();
            foreach (int gear in new[] { 111, 120 })
            {
                List<SimFighter> party = clients.Select((c, i) => OnServer(c, s => BuildFighter(s, Roles[i].Role, gear == 111 ? 0 : Roles[i].Route, Roles[i].Weapon, gear, level: gear == 111 ? 111 : 120))).ToList();
                foreach (MonsterDefinition boss in FloorBosses(data).Where(b => b.Scene is 1601021 or 1601022))
                {
                    BossRule? rule = data.Research070.Boss(boss.Boss);
                    List<MonsterDefinition> adds = rule == null ? [] : data.Monsters.Values.Where(m => m.SummonedBy == rule.Key && m.Scene == boss.Scene).OrderBy(m => m.Id).ToList();
                    int cleared = 0, clean = 0, bloody = 0;
                    for (int seed = 1; seed <= 10; seed++)
                    {
                        SimResult result = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed).Run(boss, rule, adds, party.Select(f => f.Fresh()).ToList());
                        _output.WriteLine($"{gear} gear, {boss.Name}, seed {seed}: {result}");
                        if (result.Cleared) cleared++;
                        if (result.Cleared && result.Deaths == 0) clean++;
                        if (result.Deaths > 0) bloody++;
                    }
                    if (gear == 111 && (cleared < 8 || bloody < 6)) faults.Add($"111 gear, {boss.Name}: cleared {cleared} of 10, deaths in {bloody}");
                    if (gear == 120 && clean < 8) faults.Add($"120 gear, {boss.Name}: clean {clean} of 10");
                }
            }
            Assert.True(faults.Count == 0, string.Join("\n", faults));
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }

    /// <summary>Prints how parties of three to five fare against Lizard man Lens from the island's entry level on (OPENVCO_LENS=1); it checks nothing.</summary>
    [Client070InstallFact]
    public async Task Lens_by_party_and_level()
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_LENS") != "1") return;
        var clients = new List<GameClient>();
        try
        {
            for (int i = 0; i < Roles.Length; i++) clients.Add(await JoinAsync($"lensparty{i}"));
            GameData data = Context.Data;
            MonsterDefinition lens = FloorBosses(data).Single(b => b.Scene == 1601021);
            BossRule? rule = data.Research070.Boss(lens.Boss);
            List<MonsterDefinition> adds = rule == null ? [] : data.Monsters.Values.Where(m => m.SummonedBy == rule.Key && m.Scene == lens.Scene).OrderBy(m => m.Id).ToList();
            foreach ((int men, int level) in new[] { (5, 91), (5, 95), (5, 100), (5, 105), (4, 100), (4, 105), (4, 111), (4, 120), (3, 111), (3, 120), (1, 120) })
            {
                List<SimFighter> party = clients.Select((c, i) => OnServer(c, s => BuildFighter(s, Roles[i].Role, level == 120 ? Roles[i].Route : 0, Roles[i].Weapon, level, level: level))).ToList();
                // three: tank, gun and healer; four: a sword more
                int[] who = men switch { 5 => [0, 1, 2, 3, 4], 4 => [0, 1, 3, 4], 3 => [0, 3, 4], _ => [1] };
                int won = 0, deaths = 0;
                for (int seed = 1; seed <= 20; seed++)
                {
                    SimResult r = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed).Run(lens, rule, adds, who.Select(i => party[i].Fresh()).ToList());
                    if (r.Cleared) won++;
                    deaths += r.Deaths;
                }
                _output.WriteLine($"{men} of level {level}: {won} of 20 won, {deaths / 20.0:0.0} deaths a fight");
            }
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }

    /// <summary>The curve table of docs/design/quest-gaps.md: each party role in the best 0.70 gear, then up to the 101, 111 and 120
    /// reborn gear; effective HP is HP against the hardest-hitting ordinary monster of Hurricane floor 5 (HP x undefended blow /
    /// blow through DF). The 120 body keeps the reborn trade (more HP, less DF than the Superior body with its +200 DF) and still wins.</summary>
    [Client070InstallFact]
    public async Task The_level_120_set_tops_the_curve_and_beats_the_Superior_body()
    {
        var clients = new List<GameClient>();
        try
        {
            for (int i = 0; i < Roles.Length; i++) clients.Add(await JoinAsync($"curveparty{i}"));
            GameData data = Context.Data;
            MonsterDefinition foe = data.Monsters.Values.Where(m => m.Scene == 1601024 && m.Boss.Length == 0 && m.SummonedBy.Length == 0).MaxBy(m => m.Attack)!;
            double Ehp(SimFighter f) => f.MaxHp * CombatRules.Raw(data.Rules.Combat, foe.Attack, 0) / Math.Max(1, CombatRules.Raw(data.Rules.Combat, foe.Attack, f.Defence));
            _output.WriteLine($"foe: {foe.Name} L{foe.Level} AT {foe.Attack}");
            for (int i = 0; i < Roles.Length; i++)
            {
                int index = i;
                var row = new List<string>();
                double last = 0;
                foreach ((string tier, int gear, bool reborn) in new[] { ("0.70", 120, false), ("101", 101, true), ("111", 111, true), ("120", 120, true) })
                {
                    SimFighter f = OnServer(clients[index], s => BuildFighter(s, Roles[index].Role, Roles[index].Route, Roles[index].Weapon, gear, reborn));
                    row.Add($"{tier}: HP {f.MaxHp}, AT {f.Attack}, DF {f.Defence}, EHP {Ehp(f):F0}, skills {f.Skills.Count}");
                    if (tier != "0.70") Assert.True(Ehp(f) * 1.0 + f.Attack * 10 > last, $"{Roles[index].Role} {tier} is no step up");
                    if (tier != "0.70") last = Ehp(f) + f.Attack * 10;
                }
                _output.WriteLine($"{Roles[index].Role,-6} | " + string.Join(" | ", row));
            }
            // the tank in the 120 set, once with the Superior body instead of the 120 body
            // the Superior bodies are the choice of quest 877 (level 90); the tank wears the one of its line
            QuestDefinition q877 = QuestBook.For(Context.Settings).Find(877)!;
            foreach (string n in q877.RewardItems.Select(r => r.Name))
                _output.WriteLine($"877: {n} {ItemCatalog.Text(n, "Name")} {ItemCatalog.Text(n, "WearProp")} {ItemCatalog.Text(n, "NeedSkill")} DF {ItemCatalog.Number(n, "AddDF")} HP {ItemCatalog.Number(n, "AddMaxHP")} skill {(data.Buffs.ItemSkills.TryGetValue(n, out string? sk) ? sk + " DF " + data.Buffs.Find(sk)?.Effect("DF") : "-")}");
            string superior = q877.RewardItems.Select(r => r.Name).Where(n => ItemCatalog.Text(n, "WearProp") == "BodyType" && ItemCatalog.Text(n, "NeedSkill") == "SKILL_HAND")
                .OrderByDescending(n => ItemCatalog.Number(n, "AddDF")).First();
            SimFighter with120 = OnServer(clients[0], s => BuildFighter(s, "tank", Roles[0].Route, Roles[0].Weapon));
            SimFighter withSuperior = OnServer(clients[0], s => BuildFighter(s, "tank", Roles[0].Route, Roles[0].Weapon, body: superior));
            _output.WriteLine($"tank, 120 body: HP {with120.MaxHp}, DF {with120.Defence}, EHP {Ehp(with120):F0}; {superior}: HP {withSuperior.MaxHp}, DF {withSuperior.Defence}, EHP {Ehp(withSuperior):F0}");
            // the Superior body's Hidden Dragon (+2000 HP, +200 DF, 20 % less damage) is an active skill: 30 s of every 120 s
            BuffDefinition dragon = data.Buffs.Find(data.Buffs.ItemSkills[superior])!;
            double buffed = (withSuperior.MaxHp + dragon.Effect("MaxHP")) * CombatRules.Raw(data.Rules.Combat, foe.Attack, 0)
                            / Math.Max(1, CombatRules.Raw(data.Rules.Combat, foe.Attack, withSuperior.Defence + dragon.Effect("DF"))) / (1 - dragon.Effect("DamageReducePercent") / 100.0);
            double uptime = dragon.Seconds / 120.0, superiorEhp = Ehp(withSuperior) * (1 - uptime) + buffed * uptime;
            _output.WriteLine($"Superior with Hidden Dragon {uptime:P0} of the time: EHP {superiorEhp:F0} (buffed {buffed:F0})");
            Assert.True(ItemCatalog.Number("OVR621", "AddDF") < ItemCatalog.Number(superior, "AddDF") + dragon.Effect("DF"), "the 120 body has less DF than the Superior body with its +200");
            Assert.True(ItemCatalog.Number("OVR621", "AddMaxHP") > ItemCatalog.Number(superior, "AddMaxHP"), "and more HP");
            Assert.True(Ehp(with120) > superiorEhp * 1.1, "the 120 body is clearly better against level-120 monsters");
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }

    /// <summary>PvP between the gear steps (coordinator 2026-12-23: keep the PvP jumps small). Expected duel time of the auto-attack
    /// (ClientSession.Pvp: hit against dodge, CombatRules.Raw of AT against DF, the weapon's swing, damage reduction), each captain
    /// at his level in the best gear up to it: 95 with the level-95 hats, 111 with the Treasure Fleet set, 120 with the Storm-Coast
    /// set. The gear step alone (a level-120 captain in the 111 or the 120 set, same weapon) stays small.</summary>
    [Client070InstallFact]
    public async Task Pvp_steps_between_the_95_111_and_120_gear_stay_small()
    {
        (string Weapon, int Route)[] weapons = [("SKILL_SWORD", 1), ("SKILL_FALCHION", 3), ("SKILL_AXE", 2), ("SKILL_SHOT", 4)];
        var clients = new List<GameClient>();
        try
        {
            for (int i = 0; i < 2; i++) clients.Add(await JoinAsync($"pvpduel{i}"));
            CombatRuleSet combat = Context.Data.Rules.Combat;
            SimFighter Make(int c, (string Weapon, int Route) w, int level, int gear) => OnServer(clients[c], s => BuildFighter(s, "melee", w.Route, w.Weapon, gear, true, null, level));
            // seconds for a to bring b down by auto-attack
            double Seconds(SimFighter a, SimFighter b)
            {
                double perSwing = CombatRules.Raw(combat, a.Attack, b.Defence) * CombatRules.HitPercent(combat, a.Hit, b.Dodge) / 100.0 * (100 - Math.Clamp(b.DamageReducePercent, 0, 90)) / 100.0;
                return b.MaxHp / Math.Max(0.01, perSwing) * a.AttackMilliseconds / 1000.0;
            }
            var gearSteps = new List<double>();
            foreach (var w in weapons)
            {
                SimFighter l95 = Make(0, w, 95, 95), l111 = Make(0, w, 111, 111), l120 = Make(0, w, 120, 120), l120in111 = Make(1, w, 120, 111);
                string Duel(SimFighter x, SimFighter y) { double kx = Seconds(x, y), ky = Seconds(y, x); return $"{kx:F0} s vs {ky:F0} s (x{ky / kx:F2})"; }
                _output.WriteLine($"{w.Weapon}: 95 AT {l95.Attack} DF {l95.Defence} HP {l95.MaxHp}; 111 AT {l111.Attack} DF {l111.Defence} HP {l111.MaxHp}; 120 AT {l120.Attack} DF {l120.Defence} HP {l120.MaxHp}");
                _output.WriteLine($"  111 beats 95: {Duel(l111, l95)}; 120 beats 111: {Duel(l120, l111)}; 120 set vs 111 set at 120: {Duel(l120, l120in111)}");
                gearSteps.Add(Seconds(l120in111, l120) / Seconds(l120, l120in111));
            }
            // mirror match of each weapon: the 120 set alone makes its wearer win at most 1.4 times faster than he loses
            Assert.All(gearSteps, step => Assert.InRange(step, 1.0, 1.4));
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }

    /// <summary>The other end bosses with the set: the Hydra of the Flames (world boss, level 120, its own boss rule) and the Guardian
    /// Beast of the Imperial Mausoleum (level 100, no rule). Printed for docs/design/quest-gaps.md; the party in the 111 and the 120
    /// gear clears both without a wipe, the 120 set only shortens the fight.</summary>
    [Client070InstallFact]
    public async Task The_set_shortens_the_Hydra_and_the_Mausoleum_without_trivialising_them()
    {
        var clients = new List<GameClient>();
        try
        {
            for (int i = 0; i < Roles.Length; i++) clients.Add(await JoinAsync($"worldboss{i}"));
            GameData data = Context.Data;
            var foes = data.Monsters.Values.Where(m => m.Boss == "flames-hydra" || m.Name == "Guardian Beast" && m.Scene is 1058020 or 1058021).OrderBy(m => m.Id).ToList();
            Assert.NotEmpty(foes);
            var minutes = new Dictionary<(string, int), double>();
            foreach (int gear in new[] { 111, 120 })
            {
                List<SimFighter> party = clients.Select((c, i) => OnServer(c, s => BuildFighter(s, Roles[i].Role, Roles[i].Route, Roles[i].Weapon, gear))).ToList();
                foreach (MonsterDefinition foe in foes)
                {
                    BossRule? rule = foe.Boss.Length > 0 ? data.Research070.Boss(foe.Boss) : null;
                    List<MonsterDefinition> adds = rule == null ? [] : data.Monsters.Values.Where(m => m.SummonedBy == rule.Key).OrderBy(m => m.Id).ToList();
                    int deaths = 0, cleared = 0; double seconds = 0;
                    foreach (int seed in new[] { 1, 2, 3 })
                    {
                        SimResult r = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed).Run(foe, rule, adds, party.Select(f => f.Fresh()).ToList());
                        deaths += r.Deaths; seconds += r.Seconds; if (r.Cleared) cleared++;
                    }
                    minutes[(foe.Name, gear)] = seconds / 3 / 60;
                    _output.WriteLine($"{gear} gear vs {foe.Name} L{foe.Level} HP {foe.Hp}: cleared {cleared}/3, deaths {deaths}, mean {seconds / 3 / 60:F1} min");
                    Assert.Equal(3, cleared);
                }
            }
            foreach (MonsterDefinition foe in foes.DistinctBy(f => f.Name))
                Assert.InRange(minutes[(foe.Name, 120)] / minutes[(foe.Name, 111)], 0.6, 1.0);
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }

    /// <summary>Boarding with the set: a level-120 captain alone against the deck captain of a Scorpion (100), Terror (110) and
    /// Nightmare (120) ship (BoardingDirectory: the median land monster of the ship's level x CaptainHp/Attack/DefencePercent);
    /// the two crews fight each other apart. In the 111 and the 120 gear he wins every deck duel; the set shortens it.</summary>
    [Client070InstallFact]
    public async Task A_captain_in_the_set_wins_the_deck_duels_of_the_highest_pirate_ranks()
    {
        using GameClient client = await JoinAsync("deckduel0");
        GameData data = Context.Data;
        BoardingDirectory boarding = BoardingDirectory.Of(Context);
        BoardingRules rules = data.Rules.Boarding;
        var wins = new Dictionary<(string, int, string), int>();
        foreach ((string weapon, int route) in new[] { ("SKILL_SWORD", 1), ("SKILL_FALCHION", 3), ("SKILL_AXE", 2), ("SKILL_SHOT", 4) })
            foreach (int gear in new[] { 111, 120 })
            {
                SimFighter me = OnServer(client, s => BuildFighter(s, "tank", route, weapon, gear));
                var row = new List<string>();
                foreach ((string rank, int level) in new[] { ("Scorpion", 100), ("Terror", 110), ("Nightmare", 120) })
                {
                    var stats = boarding.LandStats(level);
                    var captain = new MonsterDefinition
                    {
                        Id = 990000 + level, Name = rank + " captain", Level = level, Hp = stats.Hp * rules.CaptainHpPercent / 100,
                        Attack = stats.Attack * rules.CaptainAttackPercent / 100, Defence = stats.Defence * rules.CaptainDefencePercent / 100,
                        Hit = stats.Hit, Dodge = stats.Dodge,
                    };
                    int won = 0; double seconds = 0;
                    foreach (int seed in new[] { 1, 2, 3 })
                    {
                        SimResult r = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed).Run(captain, null, [], [me.Fresh()]);
                        if (r.Cleared && r.Deaths == 0) won++;
                        seconds += r.Seconds;
                        if (seed == 1) _output.WriteLine($"  {weapon} {gear} vs {rank}: {r}");
                    }
                    row.Add($"{rank} L{level} (HP {captain.Hp}, AT {captain.Attack}, DF {captain.Defence}): won {won}/3 in {seconds / 3:F0} s");
                    wins[(weapon, gear, rank)] = won;
                }
                _output.WriteLine($"{weapon} {gear} gear: me HP {me.MaxHp} AT {me.Attack} DF {me.Defence}; " + string.Join("; ", row));
            }
        // the set never makes a deck duel worse, the blade lines win all of them alone, and every weapon wins the Scorpion and
        // Terror captains in it; the gun (its stance takes 70 % of DF) alone against a Nightmare captain needs its crew and potions
        foreach (((string weapon, int gear, string rank), int won) in wins.Where(w => w.Key.Item2 == 120))
        {
            Assert.True(won >= wins[(weapon, 111, rank)], $"{weapon} {rank}: the set wins less often than the 111 gear");
            if (weapon is "SKILL_SWORD" or "SKILL_FALCHION") Assert.True(won == 3, $"{weapon} {rank}: won {won}/3");
            if (rank != "Nightmare") Assert.True(won >= 2, $"{weapon} {rank}: won {won}/3");
        }
    }
}
