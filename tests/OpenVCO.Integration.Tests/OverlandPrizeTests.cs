using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

public sealed partial class BountyBalanceTests
{
    /// <summary>How strong the pieces of the roads are as a whole (the coordinator, 2026-12-28). A captain's strength is how many times the hit points
    /// of the last enemy of a long road he can take on and still win every second fight; everything but the one piece is ordinary.
    /// OPENVCO_PRIZES=file writes the weapons against the best quest prize of their kind without its active skill, and what a copy of 15 stops
    /// lacks to pass it by the margin of its level (20 percent up to level 20, falling to 8 from 60) without passing the ceiling.
    /// OPENVCO_CEILING=file writes every weapon, coat and hat against the ceiling: the best made one ten levels higher, with the most a crafter of
    /// that level can add, on a captain of that level. OPENVCO_PRIZES_ONLY=keys measures those alone. Without a file nothing is measured.</summary>
    [Client070InstallFact]
    public async Task Pieces_of_the_roads_against_prizes_and_the_ceiling()
    {
        string file = Environment.GetEnvironmentVariable("OPENVCO_PRIZES") ?? "", ceilingFile = Environment.GetEnvironmentVariable("OPENVCO_CEILING") ?? "";
        if (file.Length + ceilingFile.Length == 0) return;
        string[] only = (Environment.GetEnvironmentVariable("OPENVCO_PRIZES_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        (GameClient client, ClientSession s) = await JoinAsync("overlandprizes");
        using GameClient owned = client;
        OverlandBook book = OverlandBook.For(Context.Settings);
        QuestBook quests = QuestBook.For(Context.Settings);
        RecipeBook recipes = RecipeBook.For(Context.Settings);
        HashSet<string> prizes = [.. quests.Quests.Where(q => !quests.IsHidden(q.Id)).SelectMany(q => q.RewardItems).Select(i => i.Name)];
        Dictionary<string, int> learned = recipes.All.GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.Min(r => r.SkillLevel));
        OverlandGearFile gear = System.Text.Json.JsonSerializer.Deserialize<OverlandGearFile>(File.ReadAllText(Context.Settings.Resolve("data\\game\\overland\\gear.json")), VoyageCentury.Core.Configuration.EmulatorSettings.Json)!;
        List<string> all = [.. book.Trips.Where(t => !t.IsFixed).SelectMany(t => t.Pieces.Select(p => p.Item).Concat(t.Gear.Select(g => g.Item))).Concat(gear.Values.Keys).Concat(gear.Points.Keys).Distinct().Where(i => ItemQuality.BonusStat(i).Length > 0)];
        if (only.Length > 0) all = [.. all.Where(only.Contains)];
        if (file.Length > 0) File.WriteAllText(file, "article;name;level;kind;prize;prize name;prize values;margin;won prize;won 15;won after;strength prize;strength 15;strength after;add hit;add hp;hp without ceiling;ceiling made;ceiling;ours there;after there\n");
        if (ceilingFile.Length > 0) File.WriteAllText(ceilingFile, "article;name;level;wear;kind;values 15;made;made values;made without its skill;ceiling;ours 5;ours 10;ours 15\n");
        int slot = 0, hp = 0;
        MonsterDefinition last = new();
        Dictionary<int, ItemStack> worn = [];

        void Stand(int level, string weapon, string wear)
        {
            Dress(s, level, weapon);
            worn = s.Character.Bags![ViewId.Equipped];
            slot = worn.Where(w => ItemCatalog.Text(w.Value.Name, "WearProp") == wear).Select(w => w.Key).DefaultIfEmpty(10).First();
            last = Last(book, level, 2);
            hp = last.Hp;
        }
        SimFighter With(ItemStack piece) { worn[slot] = piece; s.RefreshStats(); return OnTheRoad(s, true); }
        double Won(SimFighter f) { last.Hp = hp; return new OverlandFightSim(Context.Data.Rules.Combat).Run([f], last, distance: 3, fights: 1000).Won; }
        double Strength(SimFighter f, int fights = 1000)
        {
            double low = 0.2, high = 6;
            while (high / low > 1.004)
            {
                double mid = Math.Sqrt(low * high);
                last.Hp = Math.Max(1, (int)(hp * mid));
                if (new OverlandFightSim(Context.Data.Rules.Combat).Run([f], last, distance: 3, fights: fights).Won >= 50) low = mid; else high = mid;
            }
            last.Hp = hp;
            return Math.Sqrt(low * high);
        }
        static SimFighter Bare(SimFighter f) => new()
        {
            Name = f.Name, Role = f.Role, MaxHp = f.MaxHp, MaxSp = f.MaxSp, Attack = f.Attack, Defence = f.Defence, Hit = f.Hit, Dodge = f.Dodge, AttackMilliseconds = f.AttackMilliseconds, Potions = f.Potions, PotionPulse = f.PotionPulse,
            Skills = [], GearCritical = f.GearCritical, GearDamage = f.GearDamage, GearReduction = f.GearReduction, GearParry = f.GearParry,
        };
        IEnumerable<string> Best(IEnumerable<string> from, string wear, string weapon, int level) => from.Where(i => ItemCatalog.Text(i, "WearProp") == wear && (wear != "RightHand" || ItemCatalog.Text(i, "NeedSkill") == weapon)
                && ItemCatalog.Number(i, "NeedSkillLevel") <= level && ItemCatalog.Number(i, "NeedAnySkillLevel") <= level && ProfessionOutfits.RouteOf(i) == 0 && !OverlandFinds.Given(i) && !ClientSession.GatheringTool(i) && !ClientSession.CraftTool(i))
            .OrderByDescending(i => WorthOf(book, i, stat => ItemCatalog.Number(i, stat))).ThenBy(i => i, StringComparer.Ordinal).Take(5);
        ItemStack Made(string item, int level)
        {
            int more = ItemQuality.MostCraftBonus(Context.Data.Rules.Economy.FineWork, item, level, learned[item]);
            return new ItemStack { Name = item, Amount = 1, Bonus = more > 0 ? new Dictionary<string, int> { [ItemQuality.BonusStat(item)] = more } : null };
        }
        ItemStack Plus(string item, int moreHit, int moreHp)
        {
            ItemStack copy = OverlandFinds.Copy(item, 1, 15);
            copy.Bonus = new Dictionary<string, int>(copy.Bonus ?? []);
            copy.Bonus["AddHitRatio"] = copy.Bonus.GetValueOrDefault("AddHitRatio") + moreHit;
            copy.Bonus["AddMaxHP"] = copy.Bonus.GetValueOrDefault("AddMaxHP") + moreHp;
            return copy;
        }
        string Values(Func<string, int> of) => string.Join(" ", new[] { "AddAT", "AddDF", "AddMaxHP", "AddHitRatio", "AddDodgeRatio", "AddCritical", "AddDamagePercent", "AddReduction", "AddParry" }.Where(k => of(k) != 0).Select(k => k[3..] + of(k)));
        int Fifteen(string item, string stat) => ItemCatalog.Number(item, stat) + (OverlandFinds.PointsOf(item, 15)?.GetValueOrDefault(stat) ?? 0);
        var ceilings = new Dictionary<(string, string, int), (string Item, double Strength, double Bare)>();
        // the captain stands on the higher level when this returns
        (string Item, double Strength, double Bare) Ceiling(string wear, string weapon, int level)
        {
            Stand(level + 10, weapon, wear);
            if (ceilings.TryGetValue((wear, weapon, level), out var known)) return known;
            var made = Best(learned.Where(l => l.Value <= level + 10).Select(l => l.Key), wear, weapon, level + 10).Select(i => (Item: i, Strength: Strength(With(Made(i, level + 10)), 300))).ToList();
            if (made.Count == 0) return ceilings[(wear, weapon, level)] = ("", 0, 0);
            string best = made.MaxBy(m => m.Strength).Item;
            SimFighter f = With(Made(best, level + 10));
            return ceilings[(wear, weapon, level)] = (best, Strength(f), Strength(Bare(f)));
        }

        // proposals: "label;article whose place it takes;level;AddAT=1,AddMaxHP=2"; the values named are the whole of them, the others stay the article's
        if (Environment.GetEnvironmentVariable("OPENVCO_TRY") is { Length: > 0 } tries)
        {
            File.WriteAllText(ceilingFile, "label;level;ours;best made;best prize without its skill;ours there;ceiling\n");
            lock (Context.World.Sync)
                foreach (string[] t in File.ReadAllLines(tries).Where(l => l.Length > 0).Select(l => l.Split(';')))
                {
                    int level = int.Parse(t[2], CultureInfo.InvariantCulture);
                    string wear = ItemCatalog.Text(t[1], "WearProp"), weapon = wear == "RightHand" ? ItemCatalog.Text(t[1], "NeedSkill") : "SKILL_SWORD";
                    ItemStack Piece() => new() { Name = t[1], Amount = 1, Bonus = t[3].Split(',').Select(v => v.Split('=')).ToDictionary(v => v[0], v => int.Parse(v[1], CultureInfo.InvariantCulture) - ItemCatalog.Number(t[1], v[0])) };
                    (_, double ceiling, _) = Ceiling(wear, weapon, level);
                    double there = Strength(With(Piece()));
                    Stand(level, weapon, wear);
                    double best = Best(learned.Where(l => l.Value <= level).Select(l => l.Key), wear, weapon, level).Select(i => Strength(With(Made(i, level)))).DefaultIfEmpty(0).Max();
                    double prize = Best(prizes, wear, weapon, level).Select(i => Strength(Bare(With(new ItemStack { Name = i, Amount = 1 })))).DefaultIfEmpty(0).Max();
                    Stand(level, weapon, wear);
                    File.AppendAllText(ceilingFile, string.Create(CultureInfo.InvariantCulture, $"{t[0]};{level};{Strength(With(Piece())):0.000};{best:0.000};{prize:0.000};{there:0.000};{ceiling:0.000}\n"));
                }
            return;
        }

        List<string> skipped = [];
        lock (Context.World.Sync)
            foreach (string item in all)
            {
                string wear = ItemCatalog.Text(item, "WearProp"), weapon = wear == "RightHand" ? ItemCatalog.Text(item, "NeedSkill") : "SKILL_SWORD";
                int level = ItemCatalog.Number(item, "NeedSkillLevel");
                // a weapon that asks for no skill can be held by anybody and has no rivals of its kind: a fault in its data, never passed over in silence
                if (level > 0 && !Weapons.Contains(weapon)) skipped.Add($"{item} {Context.Data.NameOf(item)} ({level}) asks for no fighting skill: '{weapon}'");
                if (level == 0 || !Weapons.Contains(weapon)) continue;
                if (file.Length > 0 && wear == "RightHand")
                {
                    Stand(level, weapon, wear);
                    var rivals = Best(prizes, wear, weapon, level).Select(i => (Item: i, Strength: Strength(Bare(With(new ItemStack { Name = i, Amount = 1 })), 300))).ToList();
                    if (rivals.Count > 0)
                    {
                        string prize = rivals.MaxBy(r => r.Strength).Item;
                        SimFighter prized = Bare(With(new ItemStack { Name = prize, Amount = 1 }));
                        double goal = Strength(prized), has = Strength(With(OverlandFinds.Copy(item, 1, 15))), margin = level <= 20 ? 20 : level >= 60 ? 8 : 20 - 12 * (level - 20) / 40.0;
                        double wonPrize = Won(prized), won = Won(With(OverlandFinds.Copy(item, 1, 15)));
                        int hit = 0, wanted = 0, more = 0;
                        if (has < goal)
                        {
                            hit = Math.Max(0, ItemCatalog.Number(prize, "AddHitRatio") - Fifteen(item, "AddHitRatio"));
                            int low = 0, high = 400;
                            while (high - low > 1) { int mid = (low + high) / 2; if (Strength(With(Plus(item, hit, 5 * mid))) >= goal * (1 + margin / 100)) high = mid; else low = mid; }
                            wanted = more = 5 * high;
                        }
                        (string made, double ceiling, _) = Ceiling(wear, weapon, level);
                        double there = Strength(With(OverlandFinds.Copy(item, 1, 15)));
                        while (more > 0 && Strength(With(Plus(item, hit, more))) > ceiling) more -= 5;
                        double thereAfter = Strength(With(Plus(item, hit, more)));
                        Stand(level, weapon, wear);
                        double after = Strength(With(Plus(item, hit, more))), wonAfter = Won(With(Plus(item, hit, more)));
                        File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture, $"{item};{Context.Data.NameOf(item)};{level};{weapon[6..]};{prize};{Context.Data.NameOf(prize)};{Values(k => ItemCatalog.Number(prize, k))};{margin:0.#};{wonPrize:0};{won:0};{wonAfter:0};{goal:0.000};{has:0.000};{after:0.000};{hit};{more};{wanted};{Context.Data.NameOf(made)};{ceiling:0.000};{there:0.000};{thereAfter:0.000}\n"));
                    }
                }
                if (ceilingFile.Length > 0)
                {
                    (string made, double ceiling, double bare) = Ceiling(wear, weapon, level);
                    double[] ours = [.. new[] { 5, 10, 15 }.Select(stops => Strength(With(OverlandFinds.Copy(item, 1, stops))))];
                    File.AppendAllText(ceilingFile, string.Create(CultureInfo.InvariantCulture, $"{item};{Context.Data.NameOf(item)};{level};{wear};{weapon[6..]};{Values(k => Fifteen(item, k))};{Context.Data.NameOf(made)};{Values(k => ItemCatalog.Number(made, k))};{bare:0.000};{ceiling:0.000};{ours[0]:0.000};{ours[1]:0.000};{ours[2]:0.000}\n"));
                }
            }
        Assert.True(skipped.Count == 0, "not measured:\n" + string.Join("\n", skipped));
    }

    /// <summary>Seven coats may stand over the ceiling, by so many percent after 5, 10 and 15 stops: they must beat the best made and the best sold
    /// piece of their level by whole points, and at these levels the two are nearly as good as what is made ten levels higher. The owner's
    /// rule goes before the ceiling (the coordinator, 2026-12-28); their surplus hit points are already gone (301 instead of 315). Six of them were
    /// measured again and raised on 2026-12-29, by at most 0.9 points: made pieces have at least +1 since then and heavy weapons strike 15 % harder.</summary>
    private static readonly Dictionary<string, double[]> OverTheCeiling = new()
    {
        ["OVR12703"] = [2.3, 2.7, 5.7], ["OVR11603"] = [2.0, 3.4, 4.6], ["OVR12104"] = [2.0, 2.6, 3.4], ["IDName00000713"] = [1.6, 2.4, 3.7],
        ["IDName00000714"] = [1.6, 2.4, 3.7], ["OVR11703"] = [2.1, 2.7, 3.4], ["OVR12204"] = [2.4, 2.7, 5.2],
    };

    /// <summary>No piece of a road is stronger as a whole than the best made one ten levels higher (the coordinator, 2026-12-28), on every road and
    /// after every length. Measuring takes minutes, so docs/design/overland-ceiling.csv keeps what the test above measured with OPENVCO_CEILING;
    /// a piece whose values changed since, or that has no row, must be measured again.</summary>
    [Client070InstallFact]
    public void No_piece_of_a_road_is_stronger_than_the_best_made_ten_levels_higher()
    {
        string[] kept = ["AddAT", "AddDF", "AddMaxHP", "AddHitRatio", "AddDodgeRatio", "AddCritical", "AddDamagePercent", "AddReduction", "AddParry"];
        string file = Context.Settings.Resolve("docs\\design\\overland-ceiling.csv");
        Assert.True(File.Exists(file), "not measured yet: " + file);
        string[][] rows = [.. File.ReadAllLines(file).Select(l => l.Split(';'))];
        int Column(string name) => Array.IndexOf(rows[0], name);
        var measured = rows.Skip(1).Where(r => r.Length == rows[0].Length).ToDictionary(r => r[0]);
        List<string> wrong = [];
        foreach (string item in OverlandBook.For(Context.Settings).Trips.Where(t => !t.IsFixed).SelectMany(t => t.Pieces.Select(p => p.Item).Concat(t.Gear.Select(g => g.Item))).Distinct())
        {
            string wear = ItemCatalog.Text(item, "WearProp");
            if (wear is not ("RightHand" or "BodyType" or "Hat") || ItemCatalog.Number(item, "NeedSkillLevel") == 0) continue;
            if (!measured.TryGetValue(item, out string[]? row)) { wrong.Add($"{item} {Context.Data.NameOf(item)} was never measured"); continue; }
            int Fifteen(string stat) => ItemCatalog.Number(item, stat) + (OverlandFinds.PointsOf(item, 15)?.GetValueOrDefault(stat) ?? 0);
            string now = string.Join(" ", kept.Where(k => Fifteen(k) != 0).Select(k => k[3..] + Fifteen(k)));
            if (now != row[Column("values 15")]) wrong.Add($"{item} {Context.Data.NameOf(item)} has {now} now, measured with {row[Column("values 15")]}");
            double ceiling = double.Parse(row[Column("ceiling")], CultureInfo.InvariantCulture);
            if (ceiling <= 0) continue; // nothing of the kind is made at that level
            foreach (int stops in new[] { 5, 10, 15 })
                if (double.Parse(row[Column("ours " + stops)], CultureInfo.InvariantCulture) / ceiling is var share && share > Math.Max(1.02, OverTheCeiling.TryGetValue(item, out double[]? over) ? 1.002 + over[stops / 5 - 1] / 100 : 0))
                    wrong.Add($"{item} {Context.Data.NameOf(item)} after {stops} stops: {share:P1} of the best made ten levels higher");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>Whoever could walk a road can use what it gives (the coordinator, 2026-12-28): a captain with one fighting skill at the city's level and
    /// nothing else may wear every coat and hat of ours from there and hold at least one of its weapons, if the road has one for his skill at all.
    /// Bare hands count as a fighting skill for the road; no road gives a weapon for them.</summary>
    [Client070InstallFact]
    public async Task One_fighting_skill_is_enough_for_the_pieces_of_a_road()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandwear");
        using GameClient owned = client;
        List<string> wrong = [];
        lock (Context.World.Sync)
            foreach (OverlandTrip trip in OverlandBook.For(Context.Settings).Trips.Where(t => !t.IsFixed))
                foreach (string skill in OpenVCO.Formats.Misc.FightingSkills.All)
                {
                    foreach (string other in OpenVCO.Formats.Misc.FightingSkills.All.Concat(["SKILL_SEABATTLE", "SKILL_NAVIGATE", "SKILL_SPEECHCRAFT"])) Research070Helpers.SetSkill(Context, s, other, other == skill ? trip.Level : 1);
                    List<string> ours = [.. trip.Pieces.Select(p => p.Item).Concat(trip.Gear.Select(g => g.Item)).Where(i => i.StartsWith("OVR1", StringComparison.Ordinal)).Distinct()];
                    foreach (string item in ours.Where(i => ItemCatalog.Text(i, "WearProp") is "BodyType" or "Hat" && ItemCatalog.NeedSex(i) is not { } sex || ItemCatalog.Text(i, "WearProp") is "BodyType" or "Hat" && ItemSex.Fits(ItemCatalog.NeedSex(i) ?? 0, s.IsFemale)))
                        if (!s.MayWear(item)) wrong.Add($"{trip.Key} ({trip.Level}): {item} {Context.Data.NameOf(item)} with {skill[6..]} alone");
                    List<string> weapons = [.. ours.Where(i => ItemCatalog.Text(i, "WearProp") == "RightHand" && ItemCatalog.Text(i, "NeedSkill") == skill)];
                    if (weapons.Count > 0 && !weapons.Any(s.MayWear)) wrong.Add($"{trip.Key} ({trip.Level}): none of {string.Join(", ", weapons)} with {skill[6..]}");
                }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
