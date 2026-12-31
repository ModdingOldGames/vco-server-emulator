using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

public sealed partial class BountyBalanceTests
{
    private static readonly int[] CountryLevels = [10, 12, 14, 16, 18, 20, 22, 24, 26, 28, 30, 32, 34, 36, 38, 40, 44, 46, 48, 50, 52, 54, 56, 58, 60, 62, 64, 66, 68, 70, 72, 74, 76, 78, 80, 84, 86, 88, 89, 90, 92, 94, 98, 100, 102, 104, 108, 112, 114, 118];

    /// <summary>How hard the fight was for the one who won it: his hit points left in percent on average, and the potions drunk in a fight, won or lost.</summary>
    private (double Left, double Potions) Cost(SimFighter fighter, MonsterDefinition enemy, int fights = 160)
    {
        var sim = new OverlandFightSim(Context.Data.Rules.Combat);
        return (sim.Run([fighter], enemy, distance: 3, fights: fights).Left, sim.Seen.Drunk / fights);
    }

    private (double Won, double Left) Duel(SimFighter fighter, MonsterDefinition enemy, int fights = 160, float distance = 8)
        => new OverlandFightSim(Context.Data.Rules.Combat).Run([fighter], enemy, distance: distance, fights: fights);

    /// <summary>In the game the last fight begins while one talks to him, two to five metres away; from 8 m on he strikes at another moment,
    /// and above level 100 that alone once decided the fight for an axe. So both distances count, and the worse one is taken.</summary>
    private double WonFromAnywhere(SimFighter fighter, MonsterDefinition enemy, int level)
        => level < 98 ? Duel(fighter, enemy).Won : Math.Min(Duel(fighter, enemy).Won, Duel(fighter, enemy, distance: 3).Won);

    /// <summary>The captain as he stands there; with a gun he fights from afar.</summary>
    private SimFighter OnTheRoad(ClientSession s, bool potions)
    {
        SimFighter f = Fighter(s, potions);
        return new SimFighter
        {
            Name = f.Name, Role = s.FightingSkill() == "SKILL_SHOT" ? "ranged" : "melee", MaxHp = f.MaxHp, MaxSp = f.MaxSp, Attack = f.Attack, Defence = f.Defence, Hit = f.Hit, Dodge = f.Dodge,
            AttackMilliseconds = f.AttackMilliseconds, Potions = f.Potions, PotionPulse = f.PotionPulse, Skills = f.Skills,
            GearCritical = s.GearEffect(GearEffects.Critical), GearDamage = s.GearEffect(GearEffects.Damage), GearReduction = s.GearEffect(GearEffects.Reduction), GearParry = s.GearEffect(GearEffects.Parry),
        };
    }

    /// <summary>The name rules for beasts and bosses (a Lord stuns, a widow poisons) leave the enemies of an expedition alone: neither the simulation nor the stop's text knows of them.</summary>
    [Client070InstallFact]
    public async Task The_name_of_a_roads_enemy_does_nothing_by_itself()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandnames");
        using GameClient owned = client;
        System.Reflection.MethodInfo debuff = typeof(ClientSession).GetMethod("MonsterDebuff", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        OverlandBook book = OverlandBook.For(Context.Settings);
        lock (Context.World.Sync)
        {
            bool After(MonsterDefinition enemy) { for (int i = 0; i < 300; i++) debuff.Invoke(s, [enemy]); bool any = s.HasBuff("ZhongDu1") || s.HasBuff("BF0552") || s.HasBuff("BF0551"); return any; }
            MonsterDefinition enemy = Last(book, 60, 2);
            enemy.Name = "The Scorpion Lord";
            Assert.True(enemy.OwnEffects);
            Assert.False(After(enemy));
            enemy.OwnEffects = false;
            Assert.True(After(enemy));
        }
    }

    /// <summary>What a piece is worth to a captain who reads his bag well: its values, the six effects and what its worn skill gives.</summary>
    private int WorthOf(OverlandBook book, string item, Func<string, int> of)
    {
        BuffDefinition? skill = Context.Data.Buffs.ItemSkills.TryGetValue(item, out string? key) && Context.Data.Buffs.Find(key) is { Active: false } worn ? worn : null;
        int With(string stat, string own) => of(stat) + (skill?.Effect(own) ?? 0);
        return 4 * (With("AddAT", "AT") + With("AddDF", "DF")) + With("AddMaxHP", "MaxHP") / 2 + With("AddHitRatio", "Hit") + 6 * (of("AddCritical") + With("AddDamagePercent", "DamagePercent") + of("AddReduction"));
    }

    /// <summary>The owner's rule: a piece of a road is better than anything one can make or buy at its level (the coordinator, 2026-12-28), for every road
    /// and every length. One piece changed, everything else ordinary, the last fight of the longest road. The rival is of the same kind, with the most a
    /// crafter of that level adds to it and with its worn skill; the suits of one profession are no measure.
    /// Until 2026-12-28 this compared the share of hit points left after a won fight. That says nothing: potions refill whoever is hit harder, so a copy of
    /// 15 stops looked worse than the same piece of 5. Measured now: how many times the enemy's hit points one can take and still win every second fight.
    /// Two percent are the precision of that measure. OPENVCO_WORSE=file writes every piece with its share of the rival's strength.</summary>
    [Client070InstallFact]
    public async Task No_piece_of_a_road_leaves_a_captain_worse_off_than_ordinary_gear_of_its_level()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandworse");
        using GameClient owned = client;
        string file = Environment.GetEnvironmentVariable("OPENVCO_WORSE") ?? "";
        List<string> rows = [], measured = ["article;name;level;stops;rival;rival's name;share of its strength"];
        OverlandBook book = OverlandBook.For(Context.Settings);
        RecipeBook recipes = RecipeBook.For(Context.Settings);
        // what one can sew or forge at that level; what a shop sells needs no craft
        Dictionary<string, int> learned = recipes.All.GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.Min(r => r.SkillLevel));
        HashSet<string> made = [.. learned.Keys, .. Context.Data.Npcs.Values.Where(n => n.Shop != null && n.Event.Length == 0).SelectMany(n => n.Shop!.Values).SelectMany(p => p)];
        var best = new Dictionary<(string Wear, string Weapon, int Level), (string Item, double Strength)>();
        lock (Context.World.Sync)
            foreach (string item in book.Trips.Where(t => !t.IsFixed).SelectMany(t => t.Pieces.Select(p => p.Item).Concat(t.Gear.Select(g => g.Item))).Distinct().Where(i => ItemQuality.BonusStat(i).Length > 0))
            {
                string wear = ItemCatalog.Text(item, "WearProp"), weapon = wear == "RightHand" ? ItemCatalog.Text(item, "NeedSkill") : "SKILL_SWORD";
                int level = ItemCatalog.Number(item, "NeedSkillLevel");
                if (level == 0 || !Weapons.Contains(weapon)) continue;
                Dress(s, level, weapon);
                Dictionary<int, ItemStack> worn = s.Character.Bags![ViewId.Equipped];
                int slot = worn.Where(w => ItemCatalog.Text(w.Value.Name, "WearProp") == wear).Select(w => w.Key).DefaultIfEmpty(11).First();
                MonsterDefinition last = Last(book, level, 2);
                int hp = last.Hp;
                double Won(ItemStack piece, double times, int fights)
                {
                    worn[slot] = piece;
                    s.RefreshStats();
                    last.Hp = Math.Max(1, (int)(hp * times));
                    double won = new OverlandFightSim(Context.Data.Rules.Combat).Run([OnTheRoad(s, true)], last, distance: 3, fights: fights).Won;
                    last.Hp = hp;
                    return won;
                }
                double Strength(ItemStack piece, int fights)
                {
                    double low = 0.1, high = 12;
                    while (high / low > 1.004)
                    {
                        double mid = Math.Sqrt(low * high);
                        if (Won(piece, mid, fights) >= 50) low = mid; else high = mid;
                    }
                    return Math.Sqrt(low * high);
                }
                ItemStack Ordinary(string rival)
                {
                    int more = learned.TryGetValue(rival, out int from) ? ItemQuality.MostCraftBonus(Context.Data.Rules.Economy.FineWork, rival, level, from) : 0;
                    return new ItemStack { Name = rival, Amount = 1, Bonus = more > 0 ? new Dictionary<string, int> { [ItemQuality.BonusStat(rival)] = more } : null };
                }
                if (!best.TryGetValue((wear, weapon, level), out var rival))
                {
                    rival = made.Where(i => ItemCatalog.Text(i, "WearProp") == wear && (wear != "RightHand" || ItemCatalog.Text(i, "NeedSkill") == weapon) && ItemCatalog.Number(i, "NeedSkillLevel") <= level && ItemCatalog.Number(i, "NeedAnySkillLevel") <= level && learned.GetValueOrDefault(i) <= level && ProfessionOutfits.RouteOf(i) == 0
                            && !OverlandFinds.Given(i) && !ClientSession.GatheringTool(i) && !ClientSession.CraftTool(i))
                        .OrderByDescending(i => WorthOf(book, i, stat => ItemCatalog.Number(i, stat))).ThenBy(i => i, StringComparer.Ordinal).Take(3).Select(i => (Item: i, Strength: Strength(Ordinary(i), 400))).DefaultIfEmpty(("", 0)).MaxBy(r => r.Item2);
                    if (rival.Strength > 0) rival.Strength = Strength(Ordinary(rival.Item), 1000);
                    best[(wear, weapon, level)] = rival;
                }
                if (rival.Strength <= 0) continue;
                foreach (int stops in new[] { 5, 10, 15 })
                {
                    // half of the fights against an enemy two percent below what the rival just beats; seven points are chance in 400 fights
                    ItemStack copy = OverlandFinds.Copy(item, 1, stops);
                    bool worse = Won(copy, rival.Strength * 0.98, 400) < 43;
                    if (!worse && file.Length == 0) continue;
                    double share = Strength(copy, 1000) / rival.Strength;
                    measured.Add(System.FormattableString.Invariant($"{item};{Context.Data.NameOf(item)};{level};{stops};{rival.Item};{Context.Data.NameOf(rival.Item)};{share:0.000}"));
                    if (share < 0.98) rows.Add(System.FormattableString.Invariant($"{item} {Context.Data.NameOf(item)} ({level}, {stops} stops) has {share:P1} of the strength of {rival.Item} {Context.Data.NameOf(rival.Item)}"));
                }
            }
        if (file.Length > 0) File.WriteAllLines(file, measured);
        foreach (string row in rows) _output.WriteLine(row);
        Assert.True(rows.Count == 0, string.Join("\n", rows));
    }

    /// <summary>What a captain wears who has all that the cities below this level give, from their longest roads: per slot the best he can find, two rings.</summary>
    private List<ItemStack> FromTheRoadsBelow(OverlandBook book, string weapon, int level)
    {
        List<string> all = [.. book.Trips.Where(t => !t.IsFixed && t.Level < level).SelectMany(t => t.Pieces.Select(p => p.Item).Concat(t.Gear.Select(g => g.Item))).Distinct()];
        int Of(string item, string stat) => ItemCatalog.Number(item, stat) + (OverlandFinds.PointsOf(item, 15)?.GetValueOrDefault(stat) ?? 0);
        int Worth(string item) => WorthOf(book, item, stat => Of(item, stat));
        IEnumerable<string> Best(string wear, int count) => all.Where(i => ItemCatalog.Text(i, "WearProp") == wear && (wear != "RightHand" || ItemCatalog.Text(i, "NeedSkill") == weapon)).OrderByDescending(Worth).Take(count);
        return [.. Best("RightHand", 1).Concat(Best("BodyType", 1)).Concat(Best("Hat", 1)).Concat(Best("Ring", 2)).Concat(Best("Necklace", 1)).Concat(Best("Badge", 1)).Select(i => OverlandFinds.Copy(i, 1, 15))];
    }

    /// <summary>What the rewards of the roads change in the last fights (the owner's order of 2026-12-28: no enemy grows stronger because of them): the same
    /// captain once in ordinary gear, once in everything the cities below give. Printed for the coordinator; the pieces may never make him weaker.
    /// OPENVCO_ROAD_GEAR=file writes the table.</summary>
    [Client070InstallFact]
    public async Task The_pieces_of_the_roads_below_help_in_the_last_fights()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandgear");
        using GameClient owned = client;
        var rows = new List<string> { "level;weapon;ordinary 5/10/15;with the pieces 5/10/15;attack;defence;hit points;critical/damage/reduction/parry;strength left in percent after a won fight, 15 stops;potions drunk in it, 15 stops;ordinary 15 stops without a potion" };
        var faults = new List<string>();
        OverlandBook book = OverlandBook.For(Context.Settings);
        lock (Context.World.Sync)
            foreach (int level in CountryLevels.Where(l => l > book.Trips.Where(t => !t.IsFixed).Min(t => t.Level)))
                foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" })
                {
                    Dress(s, level, weapon);
                    SimFighter plain = OnTheRoad(s, true), dry = OnTheRoad(s, false);
                    Dictionary<int, ItemStack> worn = s.Character.Bags![ViewId.Equipped];
                    int slot = 11; // 10 is the off hand, which counts for no jewel
                    foreach (ItemStack piece in FromTheRoadsBelow(book, weapon, level))
                    {
                        string wear = ItemCatalog.Text(piece.Name, "WearProp");
                        int same = worn.Where(w => wear != "Ring" && ItemCatalog.Text(w.Value.Name, "WearProp") == wear).Select(w => w.Key).DefaultIfEmpty(-1).First();
                        // the ordinary piece of his own level stays when it is better than that of the city below
                        if (same >= 0 && WorthOf(book, worn[same].Name, stat => ItemCatalog.Number(worn[same].Name, stat)) > WorthOf(book, piece.Name, stat => ItemCatalog.Number(piece.Name, stat) + (piece.Bonus?.GetValueOrDefault(stat) ?? 0))) continue;
                        worn[same >= 0 ? same : slot++] = piece;
                    }
                    s.RefreshStats();
                    SimFighter dressed = OnTheRoad(s, true);
                    double[] before = [.. Enumerable.Range(0, 3).Select(i => WonFromAnywhere(plain, Last(book, level, i), level))], after = [.. Enumerable.Range(0, 3).Select(i => WonFromAnywhere(dressed, Last(book, level, i), level))];
                    string row = $"{level};{weapon[6..]};{string.Join("/", before.Select(b => b.ToString("0")))};{string.Join("/", after.Select(b => b.ToString("0")))};{plain.Attack}>{dressed.Attack};{plain.Defence}>{dressed.Defence};{plain.MaxHp}>{dressed.MaxHp};{dressed.GearCritical}/{dressed.GearDamage}/{dressed.GearReduction}/{dressed.GearParry}";
                    MonsterDefinition longest = Last(book, level, 2);
                    (double plainLeft, double plainDrunk) = Cost(plain, longest);
                    (double left, double drunk) = Cost(dressed, longest);
                    row += System.FormattableString.Invariant($";{plainLeft:0}>{left:0};{plainDrunk:0.0}>{drunk:0.0};{Duel(dry, longest).Won:0}");
                    rows.Add(row);
                    // never worse off: 160 fights leave eight points to chance, so what looks worse is fought again a thousand times
                    for (int i = 0; i < 3; i++)
                        if (after[i] < before[i] && Duel(dressed, Last(book, level, i), 1000, 3).Won < Duel(plain, Last(book, level, i), 1000, 3).Won - 3) { faults.Add(row); break; }
                }
        if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_GEAR") is { Length: > 0 } file) File.WriteAllLines(file, rows);
        foreach (string row in rows) _output.WriteLine(row);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>Which quests give rings, necklaces and badges, and from which level on (docs/design/expeditions.md: the likely captain). Printed; OPENVCO_JEWELS=file writes the list.</summary>
    [Client070InstallFact]
    public void Quests_give_jewels_at_these_levels()
    {
        QuestBook quests = QuestBook.For(Context.Settings);
        List<string> rows = [.. quests.Quests.SelectMany(q => q.RewardItems.Select(i => (Quest: q, i.Name, i.Choice)))
            .Where(p => ItemCatalog.Text(p.Name, "WearProp") is "Ring" or "Necklace" or "Badge")
            .OrderBy(p => p.Quest.MinWeapon).ThenBy(p => p.Quest.Id)
            .Select(p => string.Join(";", p.Quest.MinWeapon, string.Join(" ", p.Quest.MinSkills.Select(k => k.Key + "=" + k.Value)), string.Join(" ", p.Quest.MinAnySkill.Select(k => k.Key + "=" + k.Value)), ItemCatalog.Number(p.Name, "NeedSkillLevel"), ItemCatalog.Text(p.Name, "WearProp"), p.Name,
                Context.Data.NameOf(p.Name), p.Quest.Id, p.Quest.Name, p.Quest.Category, p.Quest.Kind, "after " + string.Join(" ", p.Quest.Prerequisites), quests.IsHidden(p.Quest.Id) ? "hidden" : "open", p.Quest.Repeatable ? "repeatable" : "once", p.Quest.RewardChoice || p.Choice ? "choice" : "all", p.Quest.Event))];
        foreach (string row in rows) _output.WriteLine(row);
        if (Environment.GetEnvironmentVariable("OPENVCO_JEWELS") is { Length: > 0 } file) File.WriteAllLines(file, rows);
        Assert.NotEmpty(rows);
    }

    /// <summary>Takes the strength of the pieces apart (the coordinator's question of 2026-12-28: why 4 to 8 % better pieces leave a captain 70 % instead of 20 %):
    /// values without the effects, effects without the values, each effect at its ceiling, the clothes and the jewels alone, and two or three pieces.
    /// Printed; OPENVCO_TAKE_APART=file writes the table. Nobody makes or sells jewels: the "quest jewels" are the best rings, necklace and badge that quests of his level give.</summary>
    [Client070InstallFact]
    public async Task The_strength_of_the_pieces_taken_apart()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandapart");
        using GameClient owned = client;
        OverlandBook book = OverlandBook.For(Context.Settings);
        Dictionary<string, int> learned = RecipeBook.For(Context.Settings).All.GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.Min(r => r.SkillLevel));
        QuestBook quests = QuestBook.For(Context.Settings);
        // what quests give, with the lowest weapon level that opens one of them
        Dictionary<string, int> prizes = quests.Quests.Where(q => !quests.IsHidden(q.Id)).SelectMany(q => q.RewardItems.Select(i => (i.Name, q.MinWeapon))).GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.Min(p => p.MinWeapon));
        CombatRuleSet combat = Context.Data.Rules.Combat;
        var rows = new List<string> { "level;weapon;captain;attack;defence;hit points;hit;dodge;critical/damage/reduction/parry;won;left;potions" };
        lock (Context.World.Sync)
            foreach (int level in new[] { 34, 72, 98 })
                foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_AXE" })
                {
                    MonsterDefinition last = Last(book, level, 2);
                    List<ItemStack> road = FromTheRoadsBelow(book, weapon, level);
                    bool Jewel(string item) => ItemCatalog.Text(item, "WearProp") is "Ring" or "Necklace" or "Badge";
                    int Plain(string item) => WorthOf(book, item, stat => ItemCatalog.Number(item, stat));
                    List<ItemStack> jewels = [.. new[] { ("Ring", 2), ("Necklace", 1), ("Badge", 1) }.SelectMany(w => prizes.Keys.Where(i => ItemCatalog.Text(i, "WearProp") == w.Item1 && ItemCatalog.Number(i, "NeedSkillLevel") <= level && prizes[i] <= level
                        && ItemCatalog.Number(i, "NeedAnySkillLevel") <= level && learned.GetValueOrDefault(i) <= level && !OverlandFinds.Given(i)).OrderByDescending(Plain).ThenBy(i => i, StringComparer.Ordinal).Take(w.Item2)).Select(i => new ItemStack { Name = i, Amount = 1 })];
                    SimFighter Worn(IEnumerable<ItemStack> pieces)
                    {
                        Dress(s, level, weapon);
                        Dictionary<int, ItemStack> worn = s.Character.Bags![ViewId.Equipped];
                        int slot = 11; // 10 is the off hand, which counts for no jewel
                        foreach (ItemStack piece in pieces)
                        {
                            string wear = ItemCatalog.Text(piece.Name, "WearProp");
                            int same = worn.Where(w => wear != "Ring" && ItemCatalog.Text(w.Value.Name, "WearProp") == wear).Select(w => w.Key).DefaultIfEmpty(-1).First();
                            if (same >= 0 && Plain(worn[same].Name) > WorthOf(book, piece.Name, stat => ItemCatalog.Number(piece.Name, stat) + (piece.Bonus?.GetValueOrDefault(stat) ?? 0))) continue;
                            worn[same >= 0 ? same : slot++] = piece;
                        }
                        s.RefreshStats();
                        return OnTheRoad(s, true);
                    }
                    static SimFighter Effects(SimFighter f, int critical, int damage, int reduction, int parry) => new()
                    {
                        Name = f.Name, Role = f.Role, MaxHp = f.MaxHp, MaxSp = f.MaxSp, Attack = f.Attack, Defence = f.Defence, Hit = f.Hit, Dodge = f.Dodge, AttackMilliseconds = f.AttackMilliseconds,
                        Potions = f.Potions, PotionPulse = f.PotionPulse, Skills = f.Skills, GearCritical = critical, GearDamage = damage, GearReduction = reduction, GearParry = parry,
                    };
                    void Row(string what, SimFighter f)
                    {
                        (double left, double drunk) = Cost(f, last);
                        rows.Add(System.FormattableString.Invariant($"{level};{weapon[6..]};{what};{f.Attack};{f.Defence};{f.MaxHp};{f.Hit};{f.Dodge};{f.GearCritical}/{f.GearDamage}/{f.GearReduction}/{f.GearParry};{Duel(f, last, 1000, 3).Won:0};{left:0};{drunk:0.0}"));
                    }
                    SimFighter bare = Worn([]), all = Worn(road);
                    Row("a ordinary, no jewels", bare);
                    List<ItemStack> few = [.. jewels.DistinctBy(p => ItemCatalog.Text(p.Name, "WearProp")).Take(2)];
                    Row("a2 ordinary with two quest jewels", Worn(few));
                    Row("a3 ordinary with four quest jewels", Worn(jewels));
                    Row("b all pieces, values only", Effects(all, 0, 0, 0, 0));
                    Row("c ordinary with the effects of all pieces", Effects(bare, all.GearCritical, all.GearDamage, all.GearReduction, all.GearParry));
                    Row("d all pieces", all);
                    Row("critical at its ceiling", Effects(bare, combat.GearCriticalCap, 0, 0, 0));
                    Row("damage at its ceiling", Effects(bare, 0, combat.GearDamageCap, 0, 0));
                    Row("reduction at its ceiling", Effects(bare, 0, 0, combat.GearReductionCap, 0));
                    Row("parry at its ceiling", Effects(bare, 0, 0, 0, combat.GearParryCap));
                    Row("two pieces: weapon and coat", Worn(road.Where(p => ItemCatalog.Text(p.Name, "WearProp") is "RightHand" or "BodyType")));
                    Row("three pieces: weapon, coat and hat", Worn(road.Where(p => !Jewel(p.Name))));
                    Row("two jewels: ring and necklace", Worn(road.Where(p => ItemCatalog.Text(p.Name, "WearProp") is "Ring" or "Necklace").DistinctBy(p => ItemCatalog.Text(p.Name, "WearProp"))));
                    Row("the four jewels alone", Worn(road.Where(p => Jewel(p.Name))));
                    Row("three pieces and quest jewels", Worn(road.Where(p => !Jewel(p.Name)).Concat(jewels)));
                    // only to see what a harder last enemy would mean for whom; no enemy is changed
                    foreach (int more in new[] { 15, 30, 45 })
                    {
                        MonsterDefinition harder = Last(book, level, 2);
                        harder.Attack = harder.Attack * (100 + more) / 100;
                        rows.Add(System.FormattableString.Invariant($"{level};{weapon[6..]};enemy {more} % harder, won/left: ") + string.Join(", ", new[] { ("no jewels", bare), ("two quest jewels", Worn(few)), ("four quest jewels", Worn(jewels)), ("all pieces", all) }
                            .Select(c => System.FormattableString.Invariant($"{c.Item1} {Duel(c.Item2, harder, 1000, 3).Won:0}/{Cost(c.Item2, harder).Left:0}"))));
                    }
                    Dress(s, level, weapon);
                    rows.Add("  ordinary: " + string.Join(", ", s.Character.Bags![ViewId.Equipped].Values.Select(p => Context.Data.NameOf(p.Name) + " " + ItemCatalog.Number(p.Name, "NeedSkillLevel") + " (" + string.Join(" ", new[] { "AddAT", "AddDF", "AddMaxHP", "AddHitRatio", "AddDodgeRatio" }.Select(k => ItemCatalog.Number(p.Name, k))) + ")" + (prizes.ContainsKey(p.Name) ? " quest prize" : ""))) + "; gear skills he presses: " + string.Join(", ", bare.Skills.Select(k => k.ToString())) + "; in all pieces: " + string.Join(", ", all.Skills.Select(k => k.ToString())));
                    rows.Add("  worn: " + string.Join(", ", road.Select(p => Context.Data.NameOf(p.Name) + " " + ItemCatalog.Number(p.Name, "NeedSkillLevel") + " (" + string.Join(" ", new[] { "AddAT", "AddDF", "AddMaxHP", "AddHitRatio", "AddDodgeRatio" }.Select(k => ItemCatalog.Number(p.Name, k) + (p.Bonus?.GetValueOrDefault(k) ?? 0))) + ")")));
                    rows.Add("  quest jewels: " + string.Join(", ", jewels.Select(p => Context.Data.NameOf(p.Name) + " " + ItemCatalog.Number(p.Name, "NeedSkillLevel") + " (" + string.Join(" ", new[] { "AddAT", "AddDF", "AddMaxHP", "AddHitRatio", "AddDodgeRatio" }.Select(k => ItemCatalog.Number(p.Name, k))) + ")")));
                }
        if (Environment.GetEnvironmentVariable("OPENVCO_TAKE_APART") is { Length: > 0 } file) File.WriteAllLines(file, rows);
        foreach (string row in rows) _output.WriteLine(row);
        Assert.Equal((6 * 21) + 1, rows.Count);
    }

    /// <summary>The jewels a captain of this level has from quests that are done once (no holiday, no exchange of retired articles), one from each quest that lets him
    /// choose: at most two rings, a necklace and a badge. story: only the great chain of the Assayer, which every captain meets.</summary>
    private List<(string Item, QuestDefinition Quest)> QuestJewels(QuestBook quests, int level, bool story)
    {
        Dictionary<string, int> free = new() { ["Ring"] = 2, ["Necklace"] = 1, ["Badge"] = 1 };
        var worn = new List<(string, QuestDefinition)>();
        foreach (var gift in quests.Quests.Where(q => !quests.IsHidden(q.Id) && !q.Repeatable && q.Event.Length == 0 && !q.Category.StartsWith("1.1", StringComparison.Ordinal) && !q.Category.StartsWith("Task", StringComparison.Ordinal)
                && (!story || q.Name.StartsWith("The Assayer", StringComparison.Ordinal)))
            .Select(q => (Quest: q, Items: q.RewardItems.Where(i => free.ContainsKey(ItemCatalog.Text(i.Name, "WearProp")) && ItemCatalog.Number(i.Name, "NeedSkillLevel") is > 0 and var need && need <= level).ToList()))
            .Where(g => g.Items.Count > 0).OrderByDescending(g => g.Items.Max(i => ItemCatalog.Number(i.Name, "NeedSkillLevel"))).ThenBy(g => g.Quest.Id))
        {
            bool one = gift.Quest.RewardChoice || gift.Items.Any(i => i.Choice);
            foreach (QuestItem item in gift.Items.OrderByDescending(i => ItemCatalog.Number(i.Name, "AddAT") * 4 + ItemCatalog.Number(i.Name, "AddDF") * 4 + ItemCatalog.Number(i.Name, "AddMaxHP") / 2).ThenBy(i => i.Name, StringComparer.Ordinal))
            {
                string wear = ItemCatalog.Text(item.Name, "WearProp");
                if (free[wear] == 0) continue;
                free[wear]--;
                worn.Add((item.Name, gift.Quest));
                if (one) break;
            }
        }
        return worn;
    }

    /// <summary>The coordinator's table of 2026-12-28: the last fights for the captain of the aims (no jewels), for the likely one (weapon and clothes as they are made, with the
    /// jewels of his quests) and for the collector (everything the roads below give). Printed; OPENVCO_THREE_CAPTAINS=file writes it.</summary>
    [Client070InstallFact]
    public async Task Three_captains_in_the_last_fights()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandthree");
        using GameClient owned = client;
        OverlandBook book = OverlandBook.For(Context.Settings);
        QuestBook quests = QuestBook.For(Context.Settings);
        Dictionary<string, int> learned = RecipeBook.For(Context.Settings).All.GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.Min(r => r.SkillLevel));
        HashSet<string> made = [.. learned.Keys, .. Context.Data.Npcs.Values.Where(n => n.Shop != null && n.Event.Length == 0).SelectMany(n => n.Shop!.Values).SelectMany(p => p)];
        var notes = new List<string>();
        var rows = new List<string> { "level;weapon;captain;places;won 5;won 10;won 15;left 5;left 10;left 15;potions 5;potions 10;potions 15;attack;defence;hit points;gear skills" };
        lock (Context.World.Sync)
        {
            foreach (int level in new[] { 20, 40, 60, 80, 100 })
                foreach (bool story in new[] { true, false })
                    notes.Add($"{level} {(story ? "the Assayer's chain" : "all quests done once")}: " + string.Join(", ", QuestJewels(quests, level, story).Select(j => $"{Context.Data.NameOf(j.Item)} ({j.Quest.Id} {j.Quest.Name})")));
            foreach (int level in CountryLevels)
                foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" })
                {
                    int Plain(string item) => WorthOf(book, item, stat => ItemCatalog.Number(item, stat));
                    string? Made(string wear) => made.Where(i => ItemCatalog.Text(i, "WearProp") == wear && (wear != "RightHand" || ItemCatalog.Text(i, "NeedSkill") == weapon) && ItemCatalog.Number(i, "NeedSkillLevel") <= level && ItemCatalog.Number(i, "NeedAnySkillLevel") <= level
                        && learned.GetValueOrDefault(i) <= level && ProfessionOutfits.RouteOf(i) == 0 && !OverlandFinds.Given(i) && !ClientSession.GatheringTool(i) && !ClientSession.CraftTool(i)).OrderByDescending(Plain).ThenBy(i => i, StringComparer.Ordinal).FirstOrDefault();
                    SimFighter Worn(bool onlyMade, IEnumerable<ItemStack> pieces, out int places)
                    {
                        Dress(s, level, weapon);
                        Dictionary<int, ItemStack> worn = s.Character.Bags![ViewId.Equipped];
                        if (onlyMade)
                            foreach (string wear in new[] { "RightHand", "BodyType", "Hat" })
                                if (Made(wear) is { } item) worn[worn.Where(w => ItemCatalog.Text(w.Value.Name, "WearProp") == wear).Select(w => w.Key).DefaultIfEmpty(wear == "Hat" ? 6 : 5).First()] = new ItemStack { Name = item, Amount = 1 };
                        int slot = 11; // 10 is the off hand, which counts for no jewel
                        foreach (ItemStack piece in pieces)
                        {
                            string wear = ItemCatalog.Text(piece.Name, "WearProp");
                            int same = worn.Where(w => wear != "Ring" && ItemCatalog.Text(w.Value.Name, "WearProp") == wear).Select(w => w.Key).DefaultIfEmpty(-1).First();
                            if (same >= 0 && Plain(worn[same].Name) > WorthOf(book, piece.Name, stat => ItemCatalog.Number(piece.Name, stat) + (piece.Bonus?.GetValueOrDefault(stat) ?? 0))) continue;
                            worn[same >= 0 ? same : slot++] = piece;
                        }
                        places = worn.Values.Count(i => ItemCatalog.Text(i.Name, "WearProp") is "Ring" or "Necklace" or "Badge");
                        s.RefreshStats();
                        return OnTheRoad(s, true);
                    }
                    void Row(string captain, SimFighter f, int places)
                    {
                        double[] won = new double[3], left = new double[3], drunk = new double[3];
                        for (int i = 0; i < 3; i++)
                        {
                            MonsterDefinition last = Last(book, level, i);
                            won[i] = WonFromAnywhere(f, last, level);
                            (left[i], drunk[i]) = Cost(f, last);
                        }
                        rows.Add(string.Join(";", level, weapon[6..], captain, places, string.Join(";", won.Select(x => x.ToString("0"))), string.Join(";", left.Select(x => x.ToString("0"))), string.Join(";", drunk.Select(x => x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))),
                            f.Attack, f.Defence, f.MaxHp, f.Skills.Count));
                    }
                    List<ItemStack> Gifts(bool story) => [.. QuestJewels(quests, level, story).Select(j => new ItemStack { Name = j.Item, Amount = 1 })];
                    Row("a no jewels", Worn(false, [], out int none), none);
                    Row("a2 no jewels, made gear", Worn(true, [], out none), none);
                    Row("b1 made gear, jewels of the chain", Worn(true, Gifts(true), out int few), few);
                    Row("b made gear, jewels of all quests", Worn(true, Gifts(false), out int some), some);
                    List<ItemStack> road = FromTheRoadsBelow(book, weapon, level), chest = [.. road];
                    foreach (IGrouping<string, ItemStack> kind in Gifts(false).GroupBy(j => ItemCatalog.Text(j.Name, "WearProp")).ToList())
                    {
                        // per place the better of what he found and what he was given
                        int most = kind.Key == "Ring" ? 2 : 1;
                        List<ItemStack> best = [.. road.Where(p => ItemCatalog.Text(p.Name, "WearProp") == kind.Key).Concat(kind).OrderByDescending(p => WorthOf(book, p.Name, stat => ItemCatalog.Number(p.Name, stat) + (p.Bonus?.GetValueOrDefault(stat) ?? 0))).Take(most)];
                        chest.RemoveAll(p => ItemCatalog.Text(p.Name, "WearProp") == kind.Key);
                        chest.AddRange(best);
                    }
                    Row("c collector", Worn(false, chest, out int many), many);
                    // the harder last fight he may choose (rules.json HardAttackPercent): won, strength left, potions for all quests' jewels, the chain's, the collector
                                        {
                        SimFighter likely = Worn(true, Gifts(false), out some), chain = Worn(true, Gifts(true), out few), rich = Worn(false, chest, out many);
                        MonsterDefinition hard = Last(book, level, 2, hard: true);
                        string Of(SimFighter f) => System.FormattableString.Invariant($"{Duel(f, hard, 1000, 3).Won:0};{Cost(f, hard).Left:0};{Cost(f, hard).Potions:0.0}");
                        notes.Add($"hard;{level};{weapon[6..]};{Of(likely)};{Of(chain)};{Of(rich)}");
                    }
                }
        }
        if (Environment.GetEnvironmentVariable("OPENVCO_THREE_CAPTAINS") is { Length: > 0 } file) 
        {
            File.WriteAllLines(file, rows);
            File.WriteAllLines(file + ".txt", notes);
        }
        foreach (string row in rows) _output.WriteLine(row);
        Assert.True(rows.Count > CountryLevels.Length);
    }

    private MonsterDefinition Last(OverlandBook book, int level, int length, bool gun = false, bool hard = false)
        => OverlandDirectory.Foe(Context, book, new OverlandTrip { Key = "x", Level = level }, book.Rules.Lengths[length].Stops, 1, new OverlandFoe { Name = "x", Boss = true, Shoots = gun }, new(), hard);

    /// <summary>Two ordinary enemies as one with the strength of both: struck down one after the other they strike one and a half times as
    /// often as this one.</summary>
    private MonsterDefinition Pair(OverlandBook book, int level)
    {
        MonsterDefinition foe = OverlandDirectory.Foe(Context, book, new OverlandTrip { Key = "x", Level = level }, 5, 1, new OverlandFoe { Name = "x", Level = -1 }, new());
        foe.Hp *= 2;
        return foe;
    }

    /// <summary>The fights of the overland expeditions against an ordinary captain of the country's level, alone and without a potion
    /// (docs/design/expeditions.md 5): an ambush costs him a part of his strength, the last fight of a day out is nearly always won,
    /// that of the long road usually. Ordinary means made or bought: no piece of an expedition (OverlandFinds.Given). OPENVCO_FIT_OVERLAND=file
    /// writes the attack rows of rules.json anew, OPENVCO_LAST_FIGHTS=file adds the table of what is won.</summary>
    [Client070InstallFact]
    public async Task The_fights_of_an_expedition_can_be_won_alone_at_the_level_of_its_country()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandboss");
        using GameClient owned = client;
        var faults = new List<string>();
        OverlandBook book = OverlandBook.For(Context.Settings);
        lock (Context.World.Sync)
        {
            if (Environment.GetEnvironmentVariable("OPENVCO_FIT_OVERLAND") is { Length: > 0 } file)
            {
                // the weakest kind of captain sets the last enemy, always with potions and the gunner stepping back after every second shot;
                // ordinary enemies are measured on the sword and the axe without a potion
                (string Weapon, bool Potions, double[] Won, double Left)[] want =
                [
                    ("SKILL_SWORD", true, [95, 82, 68], 0), ("SKILL_FALCHION", true, [95, 82, 68], 0), ("SKILL_AXE", true, [95, 82, 58], 0), ("SKILL_SHOT", true, [95, 82, 68], 0),
                    ("SKILL_SWORD", false, [], 77), ("SKILL_AXE", false, [], 70),
                ];
                var rows = new List<string>();
                foreach (int level in CountryLevels)
                {
                    var all = new List<int[]>();
                    foreach ((string weapon, bool potions, double[] won, double left) in want)
                    {
                        Dress(s, level, weapon);
                        SimFighter f = OnTheRoad(s, potions);
                        int Fit(MonsterDefinition enemy, Func<(double Won, double Left), bool> tooHard)
                        {
                            int low = 1, high = 20 * f.MaxHp;
                            while (high - low > Math.Max(1, low / 200))
                            {
                                enemy.Attack = (low + high) / 2;
                                if (tooHard(Duel(f, enemy, 100))) high = enemy.Attack; else low = enemy.Attack;
                            }
                            return low;
                        }
                        all.Add([left == 0 ? int.MaxValue : Fit(Pair(book, level), r => r.Left < left), .. Enumerable.Range(0, 3).Select(i => won.Length == 0 ? int.MaxValue : Fit(Last(book, level, i), r => r.Won < won[i]))]);
                    }
                    _output.WriteLine($"{level}: " + string.Join("  ", all.Select(x => string.Join("/", x))));
                    int[] least = [.. Enumerable.Range(0, 4).Select(i => all.Min(x => x[i]))];
                    rows.Add($"{{ \"Level\": {level}, \"Foe\": {least[0]}, \"Boss\": [{least[1]}, {least[2]}, {least[3]}] }}");
                }
                File.WriteAllText(file, "[" + string.Join(",\n", rows) + "]");
                return;
            }
            // the Honey Road, which every new player meets: gear of the first level, no potion, both masks
            OverlandTrip honey = book.Trip("athens-honey-road")!;
            foreach (int gear in new[] { 1, honey.Level })
                foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" })
                {
                    Dress(s, honey.Level, weapon);
                    InstanceBalanceTests.EquipFighter(s, 0, weapon, honey.Level, gear);
                    SimFighter f = OnTheRoad(s, false);
                    var line = new System.Text.StringBuilder($"Honey Road, level {honey.Level}, gear of level {gear} {weapon[6..]}:");
                    foreach (OverlandFight fight in honey.Stops.SelectMany(stop => stop.Fights.Values))
                    {
                        // enemies who come together count as one with the strength of all (Pair); of two masks only one ever stands there
                        foreach (IGrouping<bool, OverlandFoe> foes in fight.Foes.GroupBy(foe => foe.Boss))
                        {
                            List<MonsterDefinition> each = [.. foes.Select(foe => OverlandDirectory.Foe(Context, book, honey, honey.Fixed.Count, 1, foe, new()))];
                            MonsterDefinition enemy = each[0];
                            if (!foes.Key) enemy.Hp = each.Sum(e => e.Hp);
                            (double won, double left) = Duel(f, enemy);
                            line.Append($"  {enemy.Name} {won:0} % won, {left:0} % left");
                            if (won < 98) faults.Add($"{line}");
                        }
                    }
                    _output.WriteLine(line.ToString());
                    if (Environment.GetEnvironmentVariable("OPENVCO_LAST_FIGHTS") is { Length: > 0 } table) File.AppendAllText(table, line + "\n");
                }
            foreach (int level in CountryLevels)
            {
                var line = new System.Text.StringBuilder($"level {level}:");
                foreach ((string weapon, bool potions) in new[] { ("SKILL_SWORD", true), ("SKILL_FALCHION", true), ("SKILL_AXE", true), ("SKILL_SHOT", true) })
                {
                    Dress(s, level, weapon);
                    SimFighter f = OnTheRoad(s, potions);
                    double[] won = [.. Enumerable.Range(0, 3).Select(i => WonFromAnywhere(f, Last(book, level, i), level))];
                    double left = Duel(OnTheRoad(s, false), Pair(book, level)).Left;
                    line.Append($"  {weapon[6..]} {won[0]:0}/{won[1]:0}/{won[2]:0} % won, {left:0} % left");
                    double[] least = [90, 75, weapon == "SKILL_AXE" ? 50 : 60];
                    // against an enemy with a gun: stepping back after every shot is no longer safe, after every second still no lost cause
                    if (weapon == "SKILL_SHOT")
                    {
                        double Against(int steps) => new OverlandFightSim(Context.Data.Rules.Combat).Run([f], Last(book, level, 2, gun: true), steps, fights: 400).Won;
                        double every = Against(100), second = Against(50);
                        line.Append($", an enemy with a gun {every:0}/{second:0}");
                        if (every < 80 || second < 55) // real fights at 50 went as this one at 43 to 48: ground in the way cuts his steps short
                            faults.Add($"level {level}: against an enemy with a gun a gunner wins {every:0} % stepping back after every shot, {second:0} % after every second");
                    }
                    if (won.Where((w, i) => w < least[i]).Any()) faults.Add($"level {level} {weapon}: {won[0]:0} / {won[1]:0} / {won[2]:0} % of last fights won");
                    if (weapon == "SKILL_SWORD" && left is < 65 or > 92) faults.Add($"level {level}: {left:0} % left after an ambush");
                }
                _output.WriteLine(line.ToString());
                if (Environment.GetEnvironmentVariable("OPENVCO_LAST_FIGHTS") is { Length: > 0 } table) File.AppendAllText(table, line + "\n");
            }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>What the roads teach beside ordinary hunting (docs/design/expeditions.md 6.1): a finished road at most a quarter more, one
    /// broken off after any step at most four fifths, silver below both; every step pays, none less than the one before, and no payment
    /// is worth more than a level. OPENVCO_OVERLAND_TABLE=file writes the table.</summary>
    [Client070InstallFact]
    public void A_finished_road_pays_more_than_hunting_and_a_broken_one_less()
    {
        OverlandBook book = OverlandBook.For(Context.Settings);
        BountyDirectory hunting = BountyDirectory.Of(Context);
        var table = new List<string> { "country;own level;stops;minutes;first step;last step;steps;end;sum;an hour;hunting an hour;percent;broken off at most percent;end in percent of a level;silver percent" };
        var faults = new List<string>();
        void Road(OverlandTrip trip, int stops, int own)
        {
            OverlandLength? length = book.Length(stops);
            double minutes = trip.IsFixed ? trip.Minutes : length!.Minutes, end = trip.IsFixed ? trip.LastMinutes : length!.LastMinutes;
            double Hunting(int l) => hunting.LandRate(l).Experience;
            List<long> payments = OverlandPay.Road(book.Rules, Context.Data.Rules.Skills, trip, stops, Hunting, own);
            long Pays(int step) => payments[step - 1];
            // without what the last steps carry of an end that was cut at one level
            long Bare(int step) => Math.Min(Pays(step), OverlandPay.Lesson(book.Rules, Context.Data.Rules.Skills, trip, stops, Hunting, own, step) - BountyDirectory.Round(OverlandPay.Carry(book.Rules, Context.Data.Rules.Skills, trip, stops, Hunting, own, step)));
            double hour = hunting.LandRate(own).Experience, level = OverlandPay.Most(Context.Data.Rules.Skills, own);
            bool[] camps = OverlandDraw.Camps(trip, stops);
            long sum = 0, before = 0;
            double broken = 0, held = 0, bare = 0;
            for (int step = 1; step < stops; step++)
            {
                long pays = Pays(step);
                if (pays <= 0) faults.Add($"level {own}, {stops} stops: step {step} pays nothing");
                if (!camps[step - 1]) { if (pays < before) faults.Add($"level {own}, {stops} stops: step {step} pays less than the one before"); before = pays; }
                sum += pays;
                double hours = (minutes - end) * step / (stops - 1) / 60;
                bare += Bare(step);
                broken = Math.Max(broken, sum / hours / hour);
                held = Math.Max(held, bare / hours / hour);
                if (pays > level) faults.Add($"level {own}, {stops} stops: step {step} is worth more than a level");
            }
            long last = Pays(stops);
            double all = (sum + last) / (minutes / 60) / hour, silver = trip.Free ? 0 : book.Rules.RewardPercent;
            table.Add($"{trip.Level};{own};{stops};{minutes};{Pays(1)};{Pays(stops - 1)};{sum};{last};{sum + last};{(sum + last) * 60 / minutes:0};{hour:0};{100 * all:0};{100 * broken:0};{100 * last / level:0};{silver:0}");
            // the captain of the country's own level is the measure; below it a road may teach as a country three levels higher does
            if (own < trip.Level) return;
            if (all > 1.25) faults.Add($"level {own}, {stops} stops: {100 * all:0} % of hunting");
            if (!trip.IsFixed && held > 0.8 || broken >= 1) /* the Honey Road's sums are small */ faults.Add($"level {own}, {stops} stops: broken off {100 * broken:0} % of hunting");
            if (!trip.IsFixed && all < 1.1) faults.Add($"level {own}, {stops} stops: only {100 * all:0} % of hunting");
            if (last <= Pays(stops - 1)) faults.Add($"level {own}, {stops} stops: the end is no larger than a step");
        }
        foreach (int level in CountryLevels.Append(120).Order())
            foreach (OverlandLength length in book.Rules.Lengths) Road(new OverlandTrip { Key = "x", Level = level }, length.Stops, level);
        for (int own = 5; own < 10; own++)
            foreach (OverlandLength length in book.Rules.Lengths) Road(new OverlandTrip { Key = "x", Level = 10 }, length.Stops, own);
        if (book.Trip("athens-honey-road") is { } honey) for (int own = 1; own <= honey.Level; own++) Road(honey, honey.Fixed.Count, own);
        if (Environment.GetEnvironmentVariable("OPENVCO_OVERLAND_TABLE") is { Length: > 0 } file) File.WriteAllLines(file, table);
        foreach (string row in table) _output.WriteLine(row);
        Assert.InRange(book.Rules.RewardPercent, 1, 90);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>The fighter under effects of the road, with the arithmetic of ClientSession.Combat.cs: points, then percent; the damage
    /// percent counts on the blow, not on the attack.</summary>
    private static SimFighter Under(SimFighter f, params OverlandEffect[] effects)
    {
        int Sum(string stat) => effects.Sum(e => e.Effects.GetValueOrDefault(stat));
        int With(int value, string stat) => (value + Sum(stat)) * (100 + Sum(stat + "Percent")) / 100;
        return new SimFighter
        {
            Name = f.Name, Role = f.Role, MaxHp = With(f.MaxHp, "MaxHP"), MaxSp = f.MaxSp, Attack = f.Attack, Defence = With(f.Defence, "DF"), Hit = With(f.Hit, "Hit"), Dodge = With(f.Dodge, "Dodge"),
            GearCritical = f.GearCritical, GearDamage = f.GearDamage, GearReduction = f.GearReduction, GearParry = f.GearParry,
            DamageDealtPercent = Sum("DamagePercent"), AttackMilliseconds = f.AttackMilliseconds, Potions = f.Potions, PotionPulse = f.PotionPulse, Skills = f.Skills,
        };
    }

    /// <summary>The worst the road can do to a captain alone (docs/design/expeditions.md 6.5): two bad effects at once before the hardest last
    /// stop. With potions they cost him at most 25 points of his chance and never leave him below 45 %, with an axe 35 %; without a potion
    /// a swordsman keeps 40 % where he had more than 80. OPENVCO_ROAD_FIGHTERS=file writes the measured captains, for fitting the effects elsewhere.</summary>
    [Client070InstallFact]
    public async Task Two_bad_effects_do_not_make_the_last_fight_hopeless()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandworst");
        using GameClient owned = client;
        var faults = new List<string>();
        OverlandBook book = OverlandBook.For(Context.Settings);
        List<OverlandEffect> bad = book.Effects.Effects.Where(e => e.Debuff).ToList();
        List<OverlandEffect[]> pairs = bad.SelectMany((a, i) => bad.Skip(i + 1).Select(b => new[] { a, b })).ToList();
        lock (Context.World.Sync)
        {
            if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_FIGHTERS") is { Length: > 0 } file)
            {
                var all = new Dictionary<string, SimFighter>();
                foreach (int level in CountryLevels.Append(25).Append(75).Order())
                    foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" })
                    {
                        Dress(s, level, weapon);
                        all[level + "|" + weapon] = Fighter(s, true);
                    }
                File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(all));
                return;
            }
            foreach (int level in CountryLevels)
            {
                MonsterDefinition last = Last(book, level, 2);
                foreach ((string weapon, bool potions) in new[] { ("SKILL_SWORD", true), ("SKILL_FALCHION", true), ("SKILL_AXE", true), ("SKILL_SHOT", true), ("SKILL_SWORD", false) })
                {
                    Dress(s, level, weapon);
                    SimFighter f = OnTheRoad(s, potions);
                    double none = WonFromAnywhere(f, last, level);
                    (double Won, OverlandEffect[] Two) worst = pairs.Select(two => (WonFromAnywhere(Under(f, two), last, level), two)).MinBy(x => x.Item1);
                    string row = $"level {level}, {weapon[6..]}, {(potions ? "with" : "without")} potions: {none:0} % won, {worst.Won:0} % with {worst.Two[0].Key} + {worst.Two[1].Key}";
                    _output.WriteLine(row);
                    if (potions ? worst.Won < (weapon == "SKILL_AXE" ? 35 : 45) || none - worst.Won > 25 : none > 80 && worst.Won < 40) faults.Add(row);
                }
            }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }
}
