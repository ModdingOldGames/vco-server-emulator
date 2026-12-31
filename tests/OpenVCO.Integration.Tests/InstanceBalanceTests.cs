using System.Text.RegularExpressions;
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
/// Balance check after the land monster HP refit (docs/content-sources.md "Land monster HP fit", docs/instances-colonies-arenas.md
/// "Balance check after the HP refit"): seeded BossFightSim runs with characters built by the server's own stat code.
/// Open world: a character of each researched level band (data/game/research/gaps3_leveling, Q3) against the prey that band
/// grinds, compared with the researched kill speed. Instances: the geared level-120 party of BossBalanceTests clears every
/// Hurricane Island and Mayan floor (every monster pulled one at a time, a walk per pull, rest to full HP between pulls, the
/// floor bosses with their mechanics) within the copy's lifetime, and saves all four Mayan 3F prisoners (walk from the
/// floor's arrival, then clockwise, 90 s a turn).
/// </summary>
[Collection("server")]
public sealed class InstanceBalanceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    /// <summary>Seconds of walking between two pulls on a floor [estimate: 50 m at the 5 m/s run speed].</summary>
    public const int WalkPerPullSeconds = 10;

    /// <summary>Fights simulated for each pull of the whole way.</summary>
    private const int FightsPerPull = 9;

    /// <summary>
    /// Researched kill speeds (data/game/research/gaps3_leveling, RESEARCH_GAPS3.md Q3: 2005-2010 player guides and video
    /// stopwatches): per level band the player's level, the prey the band grinds, the documented kill seconds and whether the band
    /// fights as a 5-player party, and its weapon. The comparison is in swings: the researched seconds over the researched swing
    /// pace (1.5-2.0 s a melee swing, gaps3_leveling "System Rules" [high]) against the simulated seconds over the server's swing
    /// pace (+1 for the first swing). The server keeps its own faster pace (0.7 s a sword swing): at 1.5-2.0 s the researched
    /// Hurricane copy speed (Q3 "Lv 100-120", 12-25 s a mob, checked below in seconds) would no longer hold. A band passes when the
    /// median with the best gear it may wear is at least the researched swings / SpeedTolerance and the median with gear 10 levels
    /// behind at most the researched swings x SpeedTolerance [measured: docs/content-sources.md "Gaps 3 import"].
    /// </summary>
    public static readonly (string Band, int PlayerLevel, double Min, double Max, bool Party, string Weapon, string[] Prey)[] ResearchKillSpeeds =
    [
        ("Lv 5-11", 8, 3, 8, false, "SKILL_SWORD", ["Goat", "Bellwether", "Reindeer", "Red Fox", "Pheasant"]),
        ("Lv 11-21", 16, 5, 10, false, "SKILL_SWORD", ["Wild Wolf", "Jackal", "Coyote"]),
        ("Lv 21-31", 26, 6, 12, false, "SKILL_SWORD", ["Bull Frog", "Toad", "Poisonous Frog"]),
        // The 2005 boar benchmark was bare-handed (Unarmed 36 -> 40).
        ("Lv 36-40", 38, 6, 10, false, "SKILL_HAND", ["Wild Boar"]),
        ("Lv 31-41", 36, 8, 15, false, "SKILL_SWORD", ["Grizzly Bear", "Brown Bear", "Black Bear", "Ghost Bat", "Black Bat", "Fox Bat"]),
        ("Lv 41-60", 50, 10, 18, true, "SKILL_SWORD", ["Single Arm Skeleton", "Dry Skeleton", "Skeleton Swordsman", "Skeletal Swordsman", "Skeletal Axeman", "Skeletal Archer",
            "Yellow Stone Golem", "Green Stone Golem", "Giant", "Herculean Sea Serpent", "Armoured Sea Serpent", "Swift Sea Serpent"]),
        ("Lv 60-100", 92, 15, 30, false, "SKILL_SWORD", ["Mountain Samurai", "Forest Samurai", "Wind Samurai", "Mausoleum Phoenix Guard", "Mausoleum Tiger Guard",
            "Mausoleum Dragon Guard", "Swordsman Golum", "Polearm Golum", "Scimitar Golum"]),
    ];

    /// <summary>Researched solo grind XP an hour of the band (gaps3_leveling "xp_per_hour", pure grind; weapon XP). Not checked:
    /// the 2005 boar benchmark (2.06 M an hour at level 36-40, more than the per-hit + kill rule can pay: a conflict kept in the
    /// docs), the party band and the 60-100 boarding band.</summary>
    public static readonly Dictionary<string, (double Min, double Max)> ResearchGrindXpPerHour = new()
    {
        ["Lv 5-11"] = (250_000, 450_000), ["Lv 11-21"] = (400_000, 700_000), ["Lv 21-31"] = (700_000, 1_200_000), ["Lv 31-41"] = (1_500_000, 2_500_000),
    };

    /// <summary>Factor between the researched and the simulated swings to kill (see ResearchKillSpeeds).</summary>
    public const double SpeedTolerance = 2.0;

    /// <summary>The researched melee swing pace, seconds (gaps3_leveling "System Rules": 1.5-2.0 s [high]).</summary>
    public const double ResearchSwingMin = 1.5, ResearchSwingMax = 2.0;

    /// <summary>Accepted median TTK of a normal Hurricane / Mayan mob for the geared level-120 party: the Q3 "Lv 100-120" band
    /// (12-25 s, Hurricane copy) / x SpeedTolerance.</summary>
    public const double InstanceTtkMinSeconds = 12 / SpeedTolerance, InstanceTtkMaxSeconds = 25 * SpeedTolerance;

    public InstanceBalanceTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private InstanceData Instances => InstanceData.Load(Context.Settings, Context.Data.Scenes);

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

    private static readonly string[] SkillsSet = ["SKILL_HAND", "SKILL_LEECHCRAFT", "SKILL_NAVIGATE", "SKILL_SEABATTLE"];

    /// <summary>True when a character with every skill at the given level may wear the article (ClientSession.MayWear without the
    /// rank check).</summary>
    private static bool Wearable(string name, int level)
        => ItemCatalog.Number(name, "NeedSkillLevel") <= level && ItemCatalog.Number(name, "NeedAnySkillLevel") <= level;

    internal static string Best(string wear, string? skill, int level, Func<string, int> score)
        => ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "WearProp") == wear && (skill == null || ItemCatalog.Text(n, "NeedSkill") == skill) && Wearable(n, level) && !OverlandFinds.Given(n))
            .OrderByDescending(score).ThenBy(n => n, StringComparer.Ordinal).FirstOrDefault() ?? "";

    /// <summary>A fighter built by the server: skills at the level, a profession route (level 120 only), the best gear it may wear.</summary>
    private SimFighter Build(ClientSession s, string role, int route, string weapon, int level, int? gearLevel = null)
    {
        EquipFighter(s, route, weapon, level, gearLevel);
        return Stats(s, role);
    }

    internal static void EquipFighter(ClientSession s, int route, string weapon, int level, int? gearLevel = null)
    {
        int gear = gearLevel ?? level;
        foreach (string skill in SkillsSet.Append(weapon)) Research070Helpers.SetSkill(s.Context, s, skill, level);
        Research070Helpers.SetVocation(s.Context, s, level);
        if (route > 0) s.SelectWork(route);
        s.Character.Bags ??= [];
        var worn = new Dictionary<int, ItemStack>();
        int slot = 4;
        // worn item skills only: an active one (cooldown, SP) is used in the fight, not worn (SimFighter.Skills)
        int Skill(string n, string stat) => s.Context.Data.Buffs.ItemSkills.TryGetValue(n, out string? key) && s.Context.Data.Buffs.Find(key) is { Active: false } b ? b.Effect(stat) : 0;
        int Armour(string n) => ItemCatalog.Number(n, "AddMaxHP") + Skill(n, "MaxHP") + 4 * (ItemCatalog.Number(n, "AddDF") + Skill(n, "DF"));
        string arm = Best("RightHand", weapon, gear, n => (ItemCatalog.Number(n, "AddAT") + Skill(n, "AT")) * 4 + ItemCatalog.Number(n, "AddMaxHP") + Skill(n, "MaxHP"));
        foreach (string item in new[] { arm, Best("BodyType", null, gear, Armour), Best("Hat", null, gear, Armour) }.Where(i => i.Length > 0))
            worn[slot++] = new ItemStack { Name = item, Amount = 1 };
        s.Character.Bags[ViewId.Equipped] = worn;
        s.RefreshStats();
    }

    private SimFighter Stats(ClientSession s, string role)
    {
        return Research070Helpers.Fighter(Context, s, role);
    }

    private static List<SimFighter> Fresh(IEnumerable<SimFighter> party) => party.Select(f => f.Fresh()).ToList();

    private static readonly Regex SpecialHp = new(@"x[\d.]+ boss|elite|0\.70 (normal|boss) factor", RegexOptions.Compiled);

    /// <summary>Coordinator 2026-12-23: the level-95 hats (reborn-chains.json OVR511-514) are sewn from mine silver that the ordinary
    /// monsters of Hurricane floor 1 drop. A party of five level-95 captains in the gear they have before the hats (gear of level 94)
    /// clears the floor's monsters and elites without a death and inside half of the copy's lifetime; one captain alone cannot
    /// (party HP, about 40,000 for a level-91 bug: printed, see quest-gaps.md "The step at 95").</summary>
    [Client070InstallFact]
    public async Task A_level_95_party_clears_the_monsters_of_Hurricane_floor_1()
    {
        var (clients, party) = await PartyAsync("mine95", 95, 94);
        try
        {
            GameData data = Context.Data;
            List<MonsterDefinition> pulls = data.Monsters.Values.Where(m => m.Scene == 1601020 && m.SummonedBy.Length == 0 && m.Boss.Length == 0).OrderBy(m => m.Id).ToList();
            Assert.True(pulls.Count >= 30, "floor 1 monsters: " + pulls.Count);
            int deaths = 0, soloWon = 0, soloFights = 0;
            double seconds = 0;
            foreach (MonsterDefinition monster in pulls)
                foreach (int seed in new[] { 1, 2, 3 })
                {
                    SimResult r = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed + monster.Id).Run(monster, null, [], Fresh(party), 3600, rest: true);
                    deaths += r.Deaths + (r.Cleared ? 0 : 1);
                    seconds += (r.Seconds + r.RestSeconds + WalkPerPullSeconds) / 3.0;
                    SimResult alone = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed + monster.Id).Run(monster, null, [], [party[1].Fresh()], 3600, rest: true);
                    if (alone.Cleared && alone.Deaths == 0) soloWon++;
                    soloFights++;
                }
            _output.WriteLine($"level-95 party, floor 1: {pulls.Count} pulls, {seconds / 60:0.0} min, {deaths} deaths; the sword captain alone wins {100 * soloWon / soloFights} % of the fights");
            Assert.Equal(0, deaths);
            Assert.True(seconds < 90 * 60, $"floor 1 takes {seconds / 60:0.0} min, more than half of the copy's 180");
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }

    /// <summary>Coordinator 2026-12-23: a solo captain sews a level-95 hat too, clearly slower than a party on Hurricane floor 1. The
    /// samurai of the Shogun's Residence (level 89, the open-world land monsters nearest the band) carry unminted Iwami silver and
    /// now and then the pattern: a level-95 captain alone (gear of level 94, sword) gets the 15 silver and the pattern in about
    /// 4-6 hours of hunting there (fights, rests and the walk between them).</summary>
    [Client070InstallFact]
    public async Task A_level_95_captain_alone_hunts_a_hat_in_four_to_six_hours()
    {
        using GameClient client = await JoinAsync("silver95");
        GameData data = Context.Data;
        GameplayData gameplay = GameplayData.For(Context.Settings);
        SimFighter solo = OnServer(client, s => Build(s, "melee", 0, "SKILL_SWORD", 95, 94));
        List<MonsterDefinition> prey = data.Monsters.Values.Where(m => m.Scene == 1056020 && gameplay.LootFor(m).Any(d => d.Item == "OVR501")).OrderBy(m => m.Id).ToList();
        Assert.True(prey.Count >= 10, "samurai with silver: " + prey.Count);
        double seconds = 0, silver = 0, patterns = 0;
        int deaths = 0;
        foreach (MonsterDefinition monster in prey)
            foreach (int seed in new[] { 1, 2, 3 })
            {
                SimResult r = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed + monster.Id).Run(monster, null, [], [solo.Fresh()], 3600, rest: true);
                deaths += r.Deaths + (r.Cleared ? 0 : 1);
                seconds += (r.Seconds + r.RestSeconds + WalkPerPullSeconds) / 3.0;
                silver += gameplay.LootFor(monster).Where(d => d.Item == "OVR501").Sum(d => d.ChancePercent / 100.0 * d.Amount) / 3.0;
                patterns += gameplay.LootFor(monster).Where(d => d.Item == "OVR502").Sum(d => d.ChancePercent / 100.0) / 3.0;
            }
        double perKill = seconds / prey.Count, hours = Math.Max(15 / (silver / prey.Count), 1 / (patterns / prey.Count)) * perKill / 3600;
        _output.WriteLine($"level-95 sword alone, Shogun's Residence: {perKill:0} s a kill, {deaths} deaths in {prey.Count * 3} fights, {silver / prey.Count:0.00} silver and {patterns / prey.Count:0.000} patterns a kill: a hat in {hours:0.0} h");
        Assert.Equal(0, deaths);
        Assert.InRange(hours, 4, 6);
    }

    [Client070InstallFact]
    public async Task A_character_of_each_researched_level_band_kills_its_prey_at_the_researched_speed()
    {
        using GameClient client = await JoinAsync("ttksolo");
        GameData data = Context.Data;
        var instanceScenes = new HashSet<int>(Instances.Instances.SelectMany(i => i.Floors.Append(i.Entry)));
        var failures = new List<string>();
        foreach ((string band, int level, double min, double max, bool party, string weapon, string[] prey) in ResearchKillSpeeds)
        {
            List<MonsterDefinition> monsters = prey.Select(name => data.Monsters.Values.Where(m => m.Name == name && !instanceScenes.Contains(m.Scene) && m.SummonedBy.Length == 0)
                .OrderBy(m => m.Id).FirstOrDefault()).Where(m => m != null).Select(m => m!).ToList();
            Assert.True(monsters.Count > 0, band + ": no prey");
            var ttks = new List<double>();
            var behind = new List<double>();
            int deaths = 0, fights = 0;
            double swing = 0.7;
            foreach (MonsterDefinition monster in monsters)
                foreach (bool best in new[] { true, false })
                {
                    // best: the best gear the character may wear; behind: gear of 10 levels lower (a character between upgrades).
                    SimFighter solo = OnServer(client, s => Build(s, "melee", 0, weapon, level, best ? level : Math.Max(1, level - 10)));
                    swing = solo.AttackMilliseconds / 1000.0;
                    // The party band: the five roles of the instance party (tank axe, sword, falchion, gun, healer) at the band's level.
                    List<SimFighter> fighters = party
                        ? Roles.Select((r, i) => Clone(OnServer(client, s => Build(s, r.Role, 0, r.Weapon, level, best ? level : Math.Max(1, level - 10))), "member" + i)).ToList()
                        : [solo];
                    double sum = 0;
                    foreach (int seed in new[] { 1, 2, 3 })
                    {
                        SimResult r = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed).Run(monster, null, [], Fresh(fighters), 600);
                        sum += r.Milliseconds / 1000.0;
                        deaths += r.Deaths;
                        fights++;
                    }
                    (best ? ttks : behind).Add(sum / 3);
                }
            ttks.Sort();
            behind.Sort();
            double median = ttks[ttks.Count / 2], medianBehind = behind[behind.Count / 2];
            double swingsBest = median / swing + 1, swingsBehind = medianBehind / swing + 1;
            double researchMin = min / ResearchSwingMax, researchMax = max / ResearchSwingMin;
            _output.WriteLine($"{band} (player {level}{(party ? ", party of 5" : "")}, {weapon}, research {min}-{max} s = {researchMin:0.#}-{researchMax:0.#} swings): {monsters.Count} prey (HP {string.Join("/", monsters.Select(m => m.Hp))}), "
                              + $"median TTK {median:0.0} s = {swingsBest:0.#} swings with the best gear, {medianBehind:0.0} s = {swingsBehind:0.#} swings with gear 10 levels behind, deaths {deaths} in {fights} fights");
            // Pacing: kills an hour of the abstract population sim (ActivitySimulator) at this fight length, and the grind XP an hour
            // (per hit + kill = 2 x kill EXP a kill, RESEARCH_GAPS3.md Q3) against the researched one.
            double killsPerHour = VoyageCentury.Core.Population.ActivitySimulator.KillsPerHour(medianBehind);
            double xpPerHour = killsPerHour * monsters.Average(m => VoyageCentury.Core.Population.ActivitySimulator.KillExperience(m, data.Rules.Skills));
            _output.WriteLine($"   pacing: {killsPerHour:0} kills an hour, {xpPerHour / 1e6:0.00} M weapon XP an hour"
                              + (ResearchGrindXpPerHour.TryGetValue(band, out var xp) ? $" (research {xp.Min / 1e6:0.00}-{xp.Max / 1e6:0.00} M)" : ""));
            if (ResearchGrindXpPerHour.TryGetValue(band, out var grind) && (xpPerHour < grind.Min / SpeedTolerance || xpPerHour > grind.Max * SpeedTolerance))
                failures.Add($"{band}: {xpPerHour / 1e6:0.00} M XP an hour outside the researched {grind.Min / 1e6:0.00}-{grind.Max / 1e6:0.00} M (x/ {SpeedTolerance})");
            if (swingsBest < researchMin / SpeedTolerance) failures.Add($"{band}: {swingsBest:0.#} swings to kill < {researchMin / SpeedTolerance:0.#}");
            if (swingsBehind > researchMax * SpeedTolerance) failures.Add($"{band}: {swingsBehind:0.#} swings to kill behind > {researchMax * SpeedTolerance:0.#}");
            if (deaths * 10 > fights) failures.Add($"{band}: {deaths} deaths in {fights} fights");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static SimFighter Clone(SimFighter f, string name) => f.Fresh(name);

    private static readonly (string Role, int Route, string Weapon)[] Roles =
        [("tank", 2, "SKILL_AXE"), ("melee", 1, "SKILL_SWORD"), ("melee", 3, "SKILL_FALCHION"), ("ranged", 4, "SKILL_SHOT"), ("healer", 5, "SKILL_SWORD")];

    private async Task<(List<GameClient> Clients, List<SimFighter> Party)> PartyAsync(string prefix, int level = 120, int? gearLevel = null)
    {
        var clients = new List<GameClient>();
        for (int i = 0; i < Roles.Length; i++) clients.Add(await JoinAsync($"{prefix}{i}"));
        List<SimFighter> party = clients.Select((c, i) => OnServer(c, s => Build(s, Roles[i].Role, Roles[i].Route, Roles[i].Weapon, level, gearLevel))).ToList();
        return (clients, party);
    }

    [Client070InstallFact]
    public async Task A_geared_level_120_party_clears_every_Hurricane_and_Mayan_floor_within_the_copy_lifetime()
    {
        var (clients, party) = await PartyAsync("floorparty");
        try
        {
            GameData data = Context.Data;
            var failures = new List<string>();
            foreach (InstanceDefinition instance in Instances.Instances.Where(i => i.Key is "hurricane" or "maya"))
            {
                double total = 0, instancePotions = 0;
                foreach (int floor in instance.Floors)
                {
                    if (floor == InstanceDirectory.Vault) continue; // the pirates belong to a different copy
                    List<MonsterDefinition> all = data.Monsters.Values.Where(m => m.Scene == floor).OrderBy(m => m.Id).ToList();
                    // Everything that stands on the floor or rises from the rescue; summoned adds come with their boss.
                    List<MonsterDefinition> pulls = all.Where(m => m.SummonedBy.Length == 0 || m.SummonedBy == World.RescueSummonKey).ToList();
                    double floorSeconds = 0, trash = 0, rest = 0, fight = 0, potions = 0;
                    int deaths = 0, fights = 0;
                    var normalTtk = new List<int>();
                    foreach (MonsterDefinition monster in pulls)
                    {
                        BossRule? rule = monster.Boss.Length > 0 ? data.Research070.Boss(monster.Boss) : null;
                        List<MonsterDefinition> adds = rule == null ? [] : all.Where(m => m.SummonedBy == rule.Key).ToList();
                        double seconds = 0;
                        // the luck of a fight hangs on the monster's number: nine fights each, so that a new numbering moves the whole way less
                        foreach (int seed in Enumerable.Range(1, FightsPerPull))
                        {
                            // The fight, then the rest sitting down (healer's heals, potions still working) to full HP and SP.
                            SimResult r = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed + monster.Id).Run(monster, rule, adds, Fresh(party), 3600, rest: true);
                            if (!r.Cleared) failures.Add($"{monster.Name} ({floor}, seed {seed}): {r}");
                            deaths += r.Deaths;
                            seconds += r.Seconds + r.RestSeconds + WalkPerPullSeconds;
                            rest += r.RestSeconds / (double)FightsPerPull;
                            potions += r.PotionsUsed / (double)FightsPerPull;
                            fight += r.Seconds / (double)FightsPerPull;
                            if (seed == 1 && rule == null && monster.Boss.Length == 0 && monster.Hp < 70_000) normalTtk.Add(r.Seconds);
                        }
                        fights += FightsPerPull;
                        floorSeconds += seconds / FightsPerPull;
                        if (rule == null) trash += seconds / FightsPerPull;
                    }
                    total += floorSeconds;
                    instancePotions += potions;
                    normalTtk.Sort();
                    _output.WriteLine($"{instance.Key} {floor}: {pulls.Count} pulls, clear {floorSeconds / 60:0.0} min (fighting {fight / 60:0.0}, resting {rest / 60:0.0}, walking {pulls.Count * WalkPerPullSeconds / 60.0:0.0}; trash + elites {trash / 60:0.0} min), normal TTK median "
                                      + (normalTtk.Count > 0 ? $"{normalTtk[normalTtk.Count / 2]} s" : "-") + $", deaths {deaths} in {fights} fights");
                    // what the floor pays the party in an hour of clearing it: kill experience of the blows and the kills, and silver
                    double hours = floorSeconds / 3600, kill = pulls.Sum(m => (double)m.KillExp), silver = pulls.Sum(m => (m.Gold + Math.Max(m.Gold, m.GoldMax)) / 2.0);
                    _output.WriteLine($"    pays an hour: {kill / hours / 1000:0}k kill EXP, {silver / hours / 1000:0}k silver, {pulls.Count / hours:0} kills");
                    if (deaths > 0) failures.Add($"{instance.Key} {floor}: {deaths} deaths");
                    if (normalTtk.Count > 0 && (normalTtk[normalTtk.Count / 2] < InstanceTtkMinSeconds || normalTtk[normalTtk.Count / 2] > InstanceTtkMaxSeconds))
                        failures.Add($"{instance.Key} {floor}: normal TTK median {normalTtk[normalTtk.Count / 2]} s outside the researched {InstanceTtkMinSeconds:0}-{InstanceTtkMaxSeconds:0} s");
                }
                // No shop inside the copy: the whole run lives on the potions the party took in.
                int carried = party.Sum(f => f.Potions.Sum(p => p.Carried));
                _output.WriteLine($"{instance.Key}: full clear {total / 60:0.0} min of {instance.LifetimeMinutes}, {instancePotions:0} potions of the {carried} carried");
                if (instancePotions > carried) failures.Add($"{instance.Key}: {instancePotions:0} potions drunk > {carried} carried");
                // coordinator 2026-12-23: real parties pause, get lost and talk; the test party keeps a fifth of the lifetime in reserve
                if (total > instance.LifetimeMinutes * 60 * 0.8) failures.Add($"{instance.Key}: full clear {total / 60:0.0} min > 80 % of the {instance.LifetimeMinutes} min lifetime");
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }

    [Client070InstallFact]
    public async Task The_party_saves_all_four_Mayan_3F_prisoners_within_the_executioners_clock()
    {
        var (clients, party) = await PartyAsync("rescueparty");
        try
        {
            GameData data = Context.Data;
            List<MonsterDefinition> guards = data.Monsters.Values.Where(m => m.Scene == World.MayanRescueFloor && m.Boss == World.ExecutionerMarker).ToList();
            Assert.Equal(4, guards.Count);
            // The server's clockwise order (World.MayanRescue: compass bearing round the executioners' centre).
            float cx = guards.Average(m => m.X), cz = guards.Average(m => m.Z);
            List<MonsterDefinition> order = guards.OrderBy(m => (Math.Atan2(m.X - cx, m.Z - cz) * 180 / Math.PI + 360) % 360).ToList();
            SceneLink arrival = SceneLinks.Load(Context.Settings).Links.First(l => l.TargetScene == World.MayanRescueFloor);
            var failures = new List<string>();
            foreach (int seed in new[] { 1, 2, 3 })
            {
                float x = arrival.TargetX, z = arrival.TargetZ;
                int saved = 0;
                var turns = new List<string>();
                foreach (MonsterDefinition guard in order)
                {
                    double walk = Math.Sqrt((guard.X - x) * (guard.X - x) + (guard.Z - z) * (guard.Z - z)) / 5.0;
                    SimResult r = new BossFightSim(data.Rules.Combat, data.Rules.Character, seed * 10 + saved).Run(guard, null, [], Fresh(party), World.ExecutionSeconds);
                    double used = walk + r.Seconds;
                    turns.Add($"{walk:0}+{r.Seconds} s");
                    if (r.Cleared && used <= World.ExecutionSeconds) saved++;
                    else failures.Add($"seed {seed}: executioner {guard.Id} needs {walk:0} s walk + {r.Seconds} s ({r})");
                    x = guard.X;
                    z = guard.Z;
                }
                _output.WriteLine($"seed {seed}: {saved}/4 saved, walk+kill per turn: {string.Join(", ", turns)} (clock {World.ExecutionSeconds} s, executioner {order[0].Hp} HP)");
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }
        finally
        {
            foreach (GameClient client in clients) client.Dispose();
        }
    }
}
