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
/// Every pair of one-handed weapons beside the best single one-handed and the best two-handed weapon of the level, in equal gear and with every
/// special skill, played with the server's own fighting code and real rolls (docs/design/dual-wielding.md).
/// VCO_PAIRS=1 prints the whole table; VCO_PAIR_RULES="PairDamagePercent=90,..." tries other numbers, VCO_PAIR_LEVELS and VCO_PAIR_DUELS less of it.
/// </summary>
[Collection("server")]
public sealed class PairTableTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private ServerContext Context => fixture.Server!.Context;
    private World World => Context.World;

    private static int Num(string n, string p) => ItemCatalog.Number(n, p);
    private static int Needs(string n) => Math.Max(Num(n, "NeedSkillLevel"), Num(n, "NeedAnySkillLevel"));
    private static readonly string[] Short = ["OVR811", "OVR812", "OVR813", "OVR814", "OVR815", "OVR816"];

    private double _defence = 100, _health = 1000;
    private HashSet<string> _made = [];
    private int _craft, _points;
    private bool _craftAll, _roads;
    private string? _gun; // in place of the best pistol

    /// <summary>The most points a crafter can add to the attack (VCO_PAIR_CRAFT percent; only weapons with a recipe, unless VCO_PAIR_CRAFT_ALL=1).</summary>
    private int Fine(string n) => _points > 0 ? _made.Contains(n) ? _points : 0 : _craftAll || _made.Contains(n) ? (int)Math.Round(Num(n, "AddAT") * _craft / 100.0, MidpointRounding.AwayFromZero) : 0;

    /// <summary>What a weapon is worth alone: damage of a blow times health.</summary>
    private double Worth(string n, int level)
    {
        CombatRuleSet rules = Context.Data.Rules.Combat;
        return Math.Max(1, CombatRules.Raw(rules, rules.BaseAttack + rules.SkillAttack(level) + Num(n, "AddAT") + Fine(n), (int)_defence)) * (_health + Num(n, "AddMaxHP"));
    }

    private ItemStack Copy(string n) => new() { Name = n, Amount = 1, Bonus = Fine(n) > 0 ? new Dictionary<string, int> { ["AddAT"] = Fine(n) } : null };

    private static readonly string[] Ways = ["Sold by", "Crafted", "Dropped by", "Found on", "Quest reward", "Given to you", "Found by exploring", "Looted from ships"];
    private readonly Dictionary<string, List<string>> _ways = [];

    /// <summary>How a captain comes by an article, from its Codex page: heading and lines; empty when only events, treasure maps, jewels or a company rank bring it.</summary>
    private List<string> Sources(string n)
    {
        if (_ways.TryGetValue(n, out List<string>? known)) return known;
        var found = new List<string>();
        var book = VoyageCentury.Core.Data.Codex.CodexBook.Wait(Context, TimeSpan.FromSeconds(120));
        if (Num(n, "NeedRank") == 0 && ProfessionOutfits.RouteOf(n) == 0 && book.Has("item", n))
        {
            string head = "";
            foreach (var block in book.Page("item", n).Blocks)
                if (block.T == "h3") head = block.Text;
                else if (Ways.Contains(head)) found.Add($"{head}: {(block.Rows == null ? block.Text : string.Join(" / ", block.Rows.Take(4).Select(r => string.Join(" | ", r.Cells))))}");
        }
        return _ways[n] = found;
    }

    /// <summary>Below 40, where a captain has no choice of old hoards yet, only what he can really come by at his level; VCO_PAIR_ROADS=1 adds what the expeditions give.</summary>
    private string? Best(int level, Func<string, bool> fits, Func<string, double> score)
        => ItemCatalog.Names.Where(n => fits(n) && Needs(n) <= level && (level >= 40 || Sources(n).Count > 0 || (_roads && OverlandFinds.Given(n)))).OrderByDescending(score).ThenBy(n => n, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>S F P A: sword, falchion, pistol, axe in one hand; s f: the short blades; GS LB AX LG: great sword, long blade, axe, long gun.</summary>
    private string? Weapon(string kind, int level)
    {
        if (kind == "P" && _gun != null) return _gun;
        int number = kind switch { "S" or "s" or "GS" => 5, "F" or "f" or "LB" => 6, "AX" or "A" => 7, _ => 8 };
        bool both = kind.Length == 2, little = kind is "s" or "f";
        return Best(level, n => Num(n, "Kind") == number && ClientSession.TwoHanded(n) == both && (!little || Short.Contains(n)) && ItemCatalog.Text(n, "NeedSkill").Length > 0 && Num(n, "AddAT") > 0,
            n => Worth(n, level));
    }

    private void Learn(ClientSession s, string weapon, int level)
    {
        int points = Context.Data.Rules.Skills.StuntPoints(level), cap = Math.Min(10, 1 + (level - 1) / 6);
        int Take(int wanted) { int n = Math.Min(points, wanted); points -= n; return n; }
        string Key(int number) => $"US_{weapon["SKILL_".Length..]}{number}";
        bool Open(int number) => ClientSession.StuntSkillNeeded(Context.Data.Rules.Skills, Key(number), 1) <= level;
        void Add(int number, int levels) { if (levels > 0) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = Key(number), Level = levels }); }
        if (Open(4)) Add(4, Take(1));
        Add(2, Take(cap));
        int half = (points + 1) / 2;
        Add(3, Take(Math.Min(cap, half)));
        Add(1, Take(cap));
    }

    /// <summary>The best clothes and hat of the level.</summary>
    private string[] Wardrobe(int level)
    {
        double Armour(string n) => Num(n, "AddMaxHP") + 4 * Num(n, "AddDF");
        return [.. new[] { "BodyType", "Hat" }.Select(kind => Best(level, n => ItemCatalog.Text(n, "WearProp") == kind, Armour)).OfType<string>()];
    }

    private bool Equip(ClientSession s, int level, string set)
    {
        string[] hands = set.Split('+');
        if (Weapon(hands[0], level) is not { } main) return false;
        string? off = hands.Length > 1 ? Weapon(hands[1], level) : null;
        if (hands.Length > 1 && off == null) return false;
        foreach (string skill in new[] { "SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT", "SKILL_LEECHCRAFT" }) Research070Helpers.SetSkill(Context, s, skill, level);
        s.Character.SkillExperience.Clear();
        var worn = new Dictionary<int, ItemStack> { [1] = Copy(main) };
        int cell = 2;
        foreach (string piece in Wardrobe(level)) worn[cell++] = new ItemStack { Name = piece, Amount = 1 };
        if (off != null) worn[ViewId.OffHandSlot] = Copy(off);
        s.Character.Bags![ViewId.Equipped] = worn;
        s.Character.UniqueSkills.Clear();
        Learn(s, ClientSession.WeaponSkill(main), level);
        if (off != null && ClientSession.WeaponSkill(off) != ClientSession.WeaponSkill(main)) Learn(s, ClientSession.WeaponSkill(off), level);
        s.RefreshStats();
        ((IDictionary)typeof(ClientSession).GetField("_skillReady", Inner)!.GetValue(s)!).Clear();
        ((IDictionary)typeof(ClientSession).GetField("_stateUntil", Inner)!.GetValue(s)!).Clear();
        typeof(ClientSession).GetField("_nextAttackAt", Inner)!.SetValue(s, 0L);
        s.RefreshStats();
        s.SetHp(s.MaxHp);
        s.SetSp(s.MaxSp);
        s.LoadOffHand();
        return true;
    }

    private static void Mute(ClientSession s, bool mute) => typeof(ClientSession).GetField("_closed", Inner)!.SetValue(s, mute);

    private static void UseSkills(ClientSession s, float distance)
    {
        bool gunner = s.FightingSkill() == "SKILL_SHOT";
        for (int row = 0; row < s.Character.UniqueSkills.Count; row++)
        {
            string key = s.Character.UniqueSkills[row].Key;
            bool gun = key.StartsWith("US_SHOT", StringComparison.Ordinal);
            if (key.EndsWith('2') || distance > (gun ? gunner ? 12f : 6f : 4f)) continue;
            s.UseUniqueSkill(row);
        }
    }

    private void Prepare()
    {
        _craft = int.Parse(Environment.GetEnvironmentVariable("VCO_PAIR_CRAFT") ?? "0");
        _points = int.Parse(Environment.GetEnvironmentVariable("VCO_PAIR_POINTS") ?? "0"); // a crafter of the piece's own level: +2 at most
        _craftAll = Environment.GetEnvironmentVariable("VCO_PAIR_CRAFT_ALL") == "1";
        _roads = Environment.GetEnvironmentVariable("VCO_PAIR_ROADS") == "1";
        _made = RecipeBook.For(Context.Settings).All.Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        // key,name,property,old,value,...: item values of another branch
        if (Environment.GetEnvironmentVariable("VCO_PAIR_ITEMS") is { Length: > 0 } items)
            foreach (string[] row in File.ReadLines(items).Skip(1).Select(l => l.Split(',')))
                if (ItemCatalog.Find(row[0]) is Dictionary<string, object> found) found[row[2]] = Convert.ChangeType(int.Parse(row[4]), found.GetValueOrDefault(row[2], 0).GetType(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static readonly string[] Singles = ["S", "F", "P", "A", "GS", "LB", "AX", "LG"];
    private static readonly string[] Pairs = ["S+S", "S+F", "F+S", "F+F", "S+P", "F+P", "P+S", "P+F", "P+P", "A+S", "S+A", "A+F", "F+A", "A+P", "P+A", "A+A", "S+s", "S+f", "F+s", "F+f", "s+S", "f+F", "P+s"];

    [ClientInstallFact]
    public async Task Table()
    {
        if (Environment.GetEnvironmentVariable("VCO_PAIRS") != "1") return;
        int[] levels = (Environment.GetEnvironmentVariable("VCO_PAIR_LEVELS") ?? "40,60,80,100,120").Split(',').Select(int.Parse).ToArray();
        int duels = int.Parse(Environment.GetEnvironmentVariable("VCO_PAIR_DUELS") ?? "200");
        string[] pairs = Environment.GetEnvironmentVariable("VCO_PAIR_SETS")?.Split(',') ?? Pairs;
        CombatRuleSet rules = Context.Data.Rules.Combat;
        foreach (string change in (Environment.GetEnvironmentVariable("VCO_PAIR_RULES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            PropertyInfo p = typeof(CombatRuleSet).GetProperty(change.Split('=')[0])!;
            p.SetValue(rules, Convert.ChangeType(change.Split('=')[1], p.PropertyType, System.Globalization.CultureInfo.InvariantCulture));
        }
        Prepare();
        string? file = Environment.GetEnvironmentVariable("VCO_PAIR_OUT");
        void Say(string line) { output.WriteLine(line); if (file != null) File.AppendAllText(file, line + "\n"); }
        using GameClient one = await JoinAsync("pairone"), two = await JoinAsync("pairtwo");
        MonsterDefinition beast = null!;
        lock (World.Sync)
        {
            ClientSession a = SessionOf("pairone"), b = SessionOf("pairtwo");
            Mute(a, true); Mute(b, true);
            try
            {
                beast = LandSkillTests.MonsterBeside(Context, a, 899_200_120);
                MonsterState state = World.Monster(beast, a.Copy);
                foreach (int level in levels)
                {
                    (int attack, int sure) = SetFoe(beast, level);
                    double sword = 0, swordTough = 0;
                    Say($"{level}\tmonsters: defence {beast.Defence} dodge {beast.Dodge} attack {attack} hit {sure}; wears {string.Join(" + ", Wardrobe(level).Select(Context.Data.NameOf))}");
                    foreach (string set in Singles.Concat(pairs))
                    {
                        if (!Equip(a, level, set)) { Say($"{level}\t{set}\tnone"); continue; }
                        (double damage, double tough) = Measure(a, beast, state, level, set, attack, sure);
                        if (set == "S") (sword, swordTough) = (damage, tough);
                        double margin = duels == 0 ? 0 : Duels(a, b, level, set, duels);
                        Say($"{level}\t{set}\t{100 * damage / sword:F0}\t{100 * tough / swordTough:F0}\t{margin:+0;-0}\t{Context.Data.NameOf(Weapon(set.Split('+')[0], level)!)}{(set.Contains('+') ? " + " + Context.Data.NameOf(Weapon(set.Split('+')[1], level)!) : "")}\tAT {a.Properties.Int("AT")} HP {a.MaxHp} DF {a.Properties.Int("DF")} hit {a.Properties.Int("HitRatio")} dodge {a.Properties.Int("DodgeRatio")}{(set.EndsWith("+P", StringComparison.Ordinal) ? "\t" + LeftShot(a, b, level, set).Text : "")}");
                    }
                }
            }
            finally
            {
                Mute(a, false); Mute(b, false);
                if (beast != null) Context.Data.Monsters.Remove(beast.Id);
            }
        }
    }

    /// <summary>What the left pistol's automatic shot takes at its highest roll: of the ordinary monsters within one level of the captain, how many
    /// it kills from full health, and of an equal with one sword.</summary>
    private (int Kills, string Text) LeftShot(ClientSession s, ClientSession? equal, int level, string set)
    {
        Equip(s, level, set);
        CombatRuleSet rules = Context.Data.Rules.Combat;
        double Shot(int defence, int percent) => CombatRules.Raw(rules, s.OffHandAttack(), defence) * percent / 100.0 * (100 + rules.DamageSpreadPercent) / 100.0;
        var parts = Context.Data.Monsters.Values.Where(m => m.Hp is > 0 and < 1_000_000_000 && m.KillExp > 0 && m.Boss.Length == 0 && m.SummonedBy.Length == 0 && Math.Abs(m.Level - level) <= 1)
            .GroupBy(m => (m.Name, m.Hp, m.Defence)).Select(g => (g.Key.Name, g.Key.Hp, Part: 100 * Shot(g.Key.Defence, rules.OffHandShotPercent) / g.Key.Hp)).OrderByDescending(p => p.Part).ToList();
        int kills = parts.Count(p => p.Part >= 100);
        if (parts.Count == 0) return (0, "no monsters");
        string text = $"left shot: middle monster {parts[parts.Count / 2].Part:F0} %, weakest {parts[0].Name} ({parts[0].Hp} HP) {parts[0].Part:F0} %, kills {kills} of {parts.Count} kinds";
        if (equal != null)
        {
            Equip(equal, level, "S");
            text += $"; an equal {100 * Shot(equal.Properties.Int("DF"), rules.OffHandShotPlayerPercent) / equal.MaxHp:F0} %";
        }
        return (kills, text);
    }

    /// <summary>The usual monsters of a level: the middle dodge and defence, a strong one's attack, and its hit.</summary>
    private (int Attack, int Hit) SetFoe(MonsterDefinition beast, int level)
    {
        List<MonsterDefinition> foes = Context.Data.Monsters.Values.Where(m => m.Id != beast.Id && m.Defence > 0 && m.Boss.Length == 0 && m.SummonedBy.Length == 0 && (level >= 120 ? m.Level >= 105 : Math.Abs(m.Level - level) <= (level < 40 ? 3 : 8))).ToList();
        int Part(Func<MonsterDefinition, int> of, double share) => foes.Select(of).Order().ElementAt((int)(foes.Count * share));
        (beast.Level, beast.Dodge, beast.Defence, beast.Hp, beast.KillExp) = (level, Part(m => m.Dodge, .5), Part(m => m.Defence, .5), 2_000_000_000, 1);
        (_defence, _health) = (beast.Defence, level switch { < 40 => 100 + 10 * level + Wardrobe(level).Sum(n => Num(n, "AddMaxHP")), <= 40 => 1010, <= 60 => 1435, <= 80 => 1805, <= 100 => 5990, _ => 7295 });
        return (Part(m => m.Attack, .75), CombatRules.MonsterHit(Context.Data.Rules.Combat, foes.OrderBy(m => Math.Abs(m.Level - level)).First()));
    }

    private (double Damage, double Toughness) Measure(ClientSession s, MonsterDefinition beast, MonsterState state, int level, string set, int attack, int sure)
    {
        CombatRuleSet rules = Context.Data.Rules.Combat;
        double damage = Hunt(s, beast, state);
        Equip(s, level, set);
        return (damage, s.MaxHp / CombatRules.Raw(rules, attack, s.Properties.Int("DF")) / (Math.Clamp(sure - s.Properties.Int("DodgeRatio"), rules.HitFloorPercent, 100) / 100.0));
    }

    /// <summary>Two weapons open at 10 (owner 2026-12-30): up to 30 a pair is worth no more than the best single weapon of the same gear and a little, a
    /// pair of blades not much less. Once with ordinary gear, once with what the expeditions give.</summary>
    [ClientInstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Below_40_a_pair_is_worth_about_the_best_single_weapon(bool roads)
    {
        Prepare();
        _roads = roads;
        using GameClient one = await JoinAsync(roads ? "pairroad" : "pairlow");
        MonsterDefinition beast = null!;
        lock (World.Sync)
        {
            ClientSession s = SessionOf(roads ? "pairroad" : "pairlow");
            Mute(s, true);
            try
            {
                beast = LandSkillTests.MonsterBeside(Context, s, roads ? 899_200_123 : 899_200_122);
                MonsterState state = World.Monster(beast, s.Copy);
                string[] singles = ["S", "F", "P", "A"], pairs = [.. from main in "SFPA" from off in "SFPA" select $"{main}+{off}"];
                var parts = pairs.ToDictionary(set => set, _ => new List<(double Damage, double Worth)>());
                foreach (int level in new[] { 10, 14, 20, 30 })
                {
                    (int attack, int sure) = SetFoe(beast, level);
                    var single = singles.Where(set => Equip(s, level, set)).Select(set => Measure(s, beast, state, level, set, attack, sure)).ToList();
                    double most = single.Max(v => v.Damage), best = single.Max(v => v.Damage * v.Toughness);
                    foreach (string set in pairs.Where(set => Equip(s, level, set)))
                    {
                        (double damage, double tough) = Measure(s, beast, state, level, set, attack, sure);
                        parts[set].Add((100 * damage / most, 100 * damage * tough / best));
                        output.WriteLine($"{level} {set} damage {100 * damage / most:F0} worth {100 * damage * tough / best:F0}");
                    }
                }
                string table = string.Join("\n", parts.Where(p => p.Value.Count > 0).Select(p => $"{p.Key} {p.Value.Average(v => v.Damage):F0} {p.Value.Average(v => v.Worth):F0}"));
                output.WriteLine(table);
                foreach ((string set, var of) in parts.Where(p => p.Value.Count > 0))
                    Assert.True(of.Average(v => v.Damage) < 108 && of.Average(v => v.Worth) < 110, $"{set}\n{table}");
                foreach (string set in new[] { "S+S", "S+F", "F+S", "F+F" })
                    Assert.True(parts[set].Average(v => v.Worth) > 72, $"{set}\n{table}");
            }
            finally
            {
                Mute(s, false);
                if (beast != null) Context.Data.Monsters.Remove(beast.Id);
            }
        }
    }

    /// <summary>The left pistol really fired, at every level from 10 to 39: 150 shots at each ordinary kind of monster within one level, the quick second shot
    /// always with it, a crafter's best pistol or an expedition's and the clothes of the expeditions. It leaves every healthy monster of the captain's own
    /// level alive. The exceptions, accepted 2026-12-30: a weak kind (120 HP at most) one level below may die, for that takes the best pistol of a new
    /// level, its highest roll and the quick second shot, once in 14 s, and a cap would be one more rule to explain; and two pistols of company ranks
    /// may kill on the own level: the Officer Gun the Reindeer and the Goat (35 and 40 HP) at 10, the Ensign Gun the Scarecrow (64 HP) at 13, about
    /// one landed shot in 4,800. Any other kill on the own level is a fault. The highest roll is worked out and the fired shots must come near it.</summary>
    [ClientInstallFact]
    public async Task A_left_shot_leaves_a_healthy_monster_of_the_level_alive()
    {
        Prepare();
        (_craft, _roads) = (15, true);
        using GameClient one = await JoinAsync("pairshot");
        MethodInfo shoot = typeof(ClientSession).GetMethod("TryOffHandShot", Inner, [typeof(MonsterDefinition), typeof(MonsterState), typeof(float)])!;
        FieldInfo ready = typeof(ClientSession).GetField("_nextAttackAt", Inner)!;
        CombatRuleSet rules = Context.Data.Rules.Combat;
        int chance = rules.PassiveChancePercentPerLevel;
        MonsterDefinition beast = null!;
        var dead = new List<string>();
        int fired = 0;
        lock (World.Sync)
        {
            ClientSession s = SessionOf("pairshot");
            Mute(s, true);
            try
            {
                beast = LandSkillTests.MonsterBeside(Context, s, 899_200_124);
                MonsterState state = World.Monster(beast, s.Copy);
                (beast.Hp, beast.Dodge, beast.KillExp) = (2_000_000_000, 1, 1); // 0 would mean "not set": 5 and 9 a level, and nearly every shot misses
                rules.PassiveChancePercentPerLevel = 100;
                for (int level = 10; level < 40; level++)
                {
                    var all = Context.Data.Monsters.Values.Where(m => m.Id != beast.Id && m.Hp is > 0 and < 1_000_000_000 && m.KillExp > 0 && m.Boss.Length == 0 && m.SummonedBy.Length == 0)
                        .Select(m => (m.Name, m.Level, m.Hp, m.Defence)).Distinct().ToList();
                    var kinds = all.Where(m => Math.Abs(m.Level - level) <= 1).ToList();
                    if (kinds.Count == 0) // nothing lives between 15 and 20: the nearest below and above
                    {
                        int below = all.Where(m => m.Level < level).Max(m => m.Level), above = all.Where(m => m.Level > level).Min(m => m.Level);
                        kinds = all.Where(m => m.Level == below || m.Level == above).ToList();
                    }
                    Assert.True(kinds.Count > 0, $"level {level}: no monster to compare with");
                    foreach (bool rank in new[] { false, true })
                    {
                        _gun = ItemCatalog.Names.Where(n => Num(n, "Kind") == 8 && ClientSession.OneHanded(n) && Needs(n) <= level && ItemCatalog.Text(n, "NeedSkill").Length > 0
                                && (rank ? Num(n, "NeedRank") > 0 : Sources(n).Count > 0 || OverlandFinds.Given(n)))
                            .OrderByDescending(n => Num(n, "AddAT") + Fine(n)).ThenBy(n => n, StringComparer.Ordinal).FirstOrDefault();
                        Assert.True(_gun != null, $"level {level}: no pistol");
                        Assert.True(Equip(s, level, "S+P"), $"level {level}, {_gun}");
                        var hits = new List<(string Name, string Kind, int Level, int Hp, double Fired, double Most)>();
                        foreach (var kind in kinds)
                        {
                            Assert.True(Equip(s, level, "S+P"), $"level {level}, {_gun}");
                            (beast.Level, beast.Defence) = (kind.Level, kind.Defence);
                            long most = 0;
                            for (int i = 0; i < 150; i++)
                            {
                                (float x, float z) = s.Mover!.Now();
                                (state.X, state.Z, state.Hp) = (x + 1, z, beast.Hp);
                                state.Weakened.Clear();
                                s.LoadOffHand();
                                ready.SetValue(s, 0L);
                                if ((bool)shoot.Invoke(s, [beast, state, 1f])!) fired++;
                                most = Math.Max(most, beast.Hp - state.Hp);
                            }
                            // the highest roll of both, worked out: the one that decides, for a hundred shots seldom show it
                            double raw = CombatRules.Raw(rules, s.OffHandAttack(), kind.Defence) * (100 + rules.DamageSpreadPercent) / 100;
                            int top = (int)Math.Round(raw * rules.OffHandShotPercent / 100) + (int)Math.Round(raw * s.SecondHitPercent("SKILL_SHOT") / 100);
                            Assert.True(most <= top && most >= .9 * top, $"level {level}, {kind.Name}: the shots took {most} at most, worked out {top}");
                            hits.Add((kind.Name, $"{kind.Name} {kind.Level} ({kind.Hp} HP)", kind.Level, kind.Hp, 100.0 * most / kind.Hp, 100.0 * top / kind.Hp));
                        }
                        Assert.True(hits.Count == kinds.Count, $"level {level}, {_gun}: {hits.Count} of {kinds.Count} monsters measured");
                        output.WriteLine($"{level} {Context.Data.NameOf(_gun)}{(rank ? " (rank)" : "")} attack {s.OffHandAttack()}: {string.Join(", ", hits.OrderByDescending(h => h.Most).Take(3).Select(h => $"{h.Kind} fired {h.Fired:F0} %, highest roll {h.Most:F0} %"))}");
                        bool Accepted(string name, int of, int hp) => (level - of is >= 1 and <= 3 && hp <= 120) || (_gun == "IDName_XZB000046" && level == 10 && name is "Reindeer" or "Goat")
                            || (_gun == "IDName_XZB000047" && level == 13 && name == "Scarecrow");
                        dead.AddRange(hits.Where(h => h.Most >= 100 && !Accepted(h.Name, h.Level, h.Hp)).Select(h => $"{level} {Context.Data.NameOf(_gun)}: {h.Kind} {h.Most:F0} %"));
                    }
                }
            }
            finally
            {
                (_gun, rules.PassiveChancePercentPerLevel) = (null, chance);
                Mute(s, false);
                if (beast != null) Context.Data.Monsters.Remove(beast.Id);
            }
        }
        Assert.True(fired > 1000, $"only {fired} shots");
        Assert.True(dead.Count == 0, string.Join("\n", dead));
    }

    /// <summary>The bounds of the owner's rule of 2026-12-29: a pair is about as good as a two-handed weapon, no pair far above the others, one
    /// weapon stays usable. Averages of the levels 40 to 120 against one sword; what they are today stands in docs/design/dual-wielding.md.</summary>
    [ClientInstallFact]
    public async Task No_pair_stands_far_above_the_others()
    {
        Prepare();
        using GameClient one = await JoinAsync("pairband");
        MonsterDefinition beast = null!;
        lock (World.Sync)
        {
            ClientSession s = SessionOf("pairband");
            Mute(s, true);
            try
            {
                beast = LandSkillTests.MonsterBeside(Context, s, 899_200_121);
                MonsterState state = World.Monster(beast, s.Copy);
                string[] pairs = [.. from main in "SFPA" from off in "SFPA" select $"{main}+{off}"];
                var got = Singles.Concat(pairs).ToDictionary(set => set, _ => new List<(double Damage, double Toughness)>());
                foreach (int level in new[] { 40, 60, 80, 100, 120 })
                {
                    (int attack, int sure) = SetFoe(beast, level);
                    foreach (string set in got.Keys)
                    {
                        Assert.True(Equip(s, level, set), $"{set} at {level}");
                        got[set].Add(Measure(s, beast, state, level, set, attack, sure));
                    }
                }
                List<(double Damage, double Toughness)> sword = got["S"];
                double Damage(string set) => got[set].Select((v, i) => 100 * v.Damage / sword[i].Damage).Average();
                double Toughness(string set) => got[set].Select((v, i) => 100 * v.Toughness / sword[i].Toughness).Average();
                string table = string.Join("\n", got.Keys.Select(set => $"{set} {Damage(set):F0} {Toughness(set):F0}"));
                output.WriteLine(table);
                Assert.All(pairs, set => Assert.True(Damage(set) is > 72 and < 112, $"{set}\n{table}"));
                Assert.All(pairs, set => Assert.True(Damage(set) * Toughness(set) / 100 is > 60 and < 122, $"{set}\n{table}"));
                foreach (string set in new[] { "S+S", "S+F", "F+S", "F+F" }) Assert.True(Damage(set) is > 86 and < 108 && Toughness(set) is > 100 and < 124, $"{set}\n{table}");
                foreach (string set in new[] { "GS", "LB", "AX" }) Assert.True(Damage(set) is > 78 and < 108, $"{set}\n{table}");
                Assert.True(Damage("A") > 72, table);
            }
            finally
            {
                Mute(s, false);
                if (beast != null) Context.Data.Monsters.Remove(beast.Id);
            }
        }
    }

    /// <summary>VCO_PAIR_SOURCES=file: every one-handed weapon a captain of skill 1 to 40 can wear, with its values and where he gets it.</summary>
    [Client070InstallFact]
    public void One_handed_weapons_up_to_40_and_their_sources()
    {
        if (Environment.GetEnvironmentVariable("VCO_PAIR_SOURCES") is not { Length: > 0 } file) return;
        var lines = new List<string>();
        foreach (string n in ItemCatalog.Names.Where(n => ClientSession.OneHanded(n) && Needs(n) <= 40 && Num(n, "AddAT") > 0 && ItemCatalog.Text(n, "NeedSkill").Length > 0)
            .OrderBy(n => Num(n, "Kind")).ThenBy(Needs).ThenBy(n => n, StringComparer.Ordinal))
        {
            List<string> ways = Sources(n);
            lines.Add($"{ClientSession.WeaponSkill(n)} {Needs(n)} {n} {Context.Data.NameOf(n)}: attack {Num(n, "AddAT")} HP {Num(n, "AddMaxHP")} hit {Num(n, "AddHitRatio")} price {Context.Data.PriceOf(n)}{(ways.Count == 0 ? " - no usual source" : "")}");
            lines.AddRange(ways.Take(6).Select(w => "    " + w));
        }
        File.WriteAllLines(file, lines);
    }

    /// <summary>VCO_GREAT=file: every great sword, long blade and axe with its values and what the Codex names as its sources.</summary>
    [Client070InstallFact]
    public void Great_weapons_and_their_sources()
    {
        if (Environment.GetEnvironmentVariable("VCO_GREAT") is not { Length: > 0 } file) return;
        var book = VoyageCentury.Core.Data.Codex.CodexBook.Wait(Context, TimeSpan.FromSeconds(120));
        var lines = new List<string>();
        foreach (string n in ItemCatalog.Names.Where(n => Num(n, "Kind") is 5 or 6 && ClientSession.TwoHanded(n)).OrderBy(n => Num(n, "Kind")).ThenBy(Needs))
        {
            lines.Add($"{Num(n, "Kind")} {n} {Context.Data.NameOf(n)} level {Needs(n)} attack {Num(n, "AddAT")} HP {Num(n, "AddMaxHP")} hit {Num(n, "AddHitRatio")} rank {Num(n, "NeedRank")}");
            if (!book.Has("item", n)) { lines.Add("    no page"); continue; }
            foreach (var b in book.Page("item", n).Blocks.SkipWhile(b => b.T != "h3"))
                lines.Add($"    {b.T} {b.Text} {(b.Rows == null ? "" : string.Join(" / ", b.Rows.Select(r => string.Join(" | ", r.Cells))))}");
        }
        // the expeditions' axes beside the best made axe of their level (VCO_PAIR_CRAFT, VCO_PAIR_ITEMS)
        Prepare();
        lines.Add("");
        foreach (string n in ItemCatalog.Names.Where(n => Num(n, "Kind") == 7 && n.StartsWith("OVR1", StringComparison.Ordinal) && Num(n, "AddAT") > 0).OrderBy(Needs))
        {
            int level = Needs(n);
            (_defence, _health) = (level * 1.6, level <= 80 ? 1000 + 20 * (level - 40) : 1805 + 209 * (level - 80));
            string Show(string? m) => m == null ? "none" : $"{Context.Data.NameOf(m)} {Needs(m)} AT {Num(m, "AddAT")}+{Fine(m)} HP {Num(m, "AddMaxHP")} hit {Num(m, "AddHitRatio")} worth {100 * Worth(m, level) / Worth(n, level):F0} %";
            string? Made(bool one) => Best(level, m => Num(m, "Kind") == 7 && _made.Contains(m) && ClientSession.OneHanded(m) == one, m => Worth(m, level));
            lines.Add($"{(ClientSession.OneHanded(n) ? "one hand " : "two hands")} {n} {Context.Data.NameOf(n)} {level} AT {Num(n, "AddAT")} HP {Num(n, "AddMaxHP")} hit {Num(n, "AddHitRatio")}: made one-handed {Show(Made(true))}; two-handed {Show(Made(false))}");
        }
        File.WriteAllLines(file, lines);
    }

    private static double Hunt(ClientSession s, MonsterDefinition beast, MonsterState state)
    {
        state.Hp = beast.Hp;
        state.Weakened.Clear();
        s.CombatTarget = beast.Id;
        (float x, float z) = s.Mover!.Now();
        (state.X, state.Z) = (x + 1, z);
        const int Step = 100, Length = 40 * 60_000;
        for (int at = 0; at < Length; at += Step)
        {
            GameClock.Advance(TimeSpan.FromMilliseconds(Step));
            s.SetSp(s.MaxSp);
            UseSkills(s, 1);
            s.Attack(beast);
            if (at % 60_000 == 0) (state.HeldUntil, state.StunnedUntil) = (0, 0);
        }
        return (beast.Hp - (double)state.Hp) / (Length / 1000.0);
    }

    /// <summary>Health the winner keeps on average, + for the set, against one sword.</summary>
    private double Duels(ClientSession a, ClientSession b, int level, string set, int count)
    {
        double margin = 0;
        for (int i = 0; i < count; i++)
        {
            Equip(a, level, set);
            Equip(b, level, "S");
            int result = Duel(a, b, i % 2 == 0);
            margin += result > 0 ? 100.0 * a.Hp / a.MaxHp : result < 0 ? -100.0 * b.Hp / b.MaxHp : 0;
        }
        return margin / count;
    }

    private static int Duel(ClientSession a, ClientSession b, bool aFirst)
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
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }
}
