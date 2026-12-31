using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>What the roads give to wear (docs/design/expeditions.md 6.2; the owner, 2026-12-28): better by whole points than all one can make or
/// buy at the level, from every length, and no source of silver.</summary>
[Collection("server")]
public sealed class OverlandRewardTests(ServerFixture fixture, ITestOutputHelper output)
{
    private ServerContext Context => fixture.Server!.Context;
    private OverlandBook Book => OverlandBook.For(Context.Settings);

    private static readonly Dictionary<string, int> Ceilings = new()
        { ["AddCritical"] = 10, ["AddDamagePercent"] = 10, ["AddReduction"] = 10, ["AddParry"] = 15, ["AddHpRecovery"] = 50, ["AddSpRecovery"] = 50 };

    [Client070InstallFact]
    public void Everybody_on_the_roads_has_a_body()
        => Assert.Empty(OverlandModels.Missing(new OpenVCO.Formats.ResourceLocator(TestEnvironment.ClientPath!), Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "overland")));

    private static int Main(string item) => ItemCatalog.Number(item, ItemQuality.BonusStat(item));
    private static int Need(string item) => ItemCatalog.Number(item, "NeedSkillLevel");
    private static int Of(string item, int stops, string stat) => ItemCatalog.Number(item, stat) + (OverlandFinds.PointsOf(item, stops)?.GetValueOrDefault(stat) ?? 0);

    /// <summary>Weapons, clothes and hats of the roads with the trips that give them: the cities' own and those that had no source left.</summary>
    private List<(string Item, List<OverlandTrip> Trips)> Gear()
        => [.. Book.Trips.SelectMany(t => t.Pieces.Select(p => p.Item).Concat(t.Gear.Select(g => g.Item)).Distinct().Select(item => (Item: item, Trip: t)))
            .Where(x => ItemQuality.BonusStat(x.Item).Length > 0).GroupBy(x => x.Item).Select(g => (g.Key, g.Select(x => x.Trip).ToList()))];

    /// <summary>For no weapon a captain goes longer than twenty levels without a road that gives something better than what is made or sold
    /// (the coordinator, 2026-12-28), from the first country's level to that of the last written one. OPENVCO_WEAPON_GAPS=file writes the stretches.</summary>
    [Fact]
    public void No_weapon_waits_longer_than_twenty_levels_for_a_road()
    {
        RecipeBook recipes = RecipeBook.For(Context.Settings);
        HashSet<string> ours = Gear().Select(g => g.Item).ToHashSet();
        List<(string Item, int From)> others = [.. recipes.All.Where(r => !ours.Contains(r.Name)).Select(r => (r.Name, r.SkillLevel)),
            .. Context.Data.Npcs.Values.Where(n => n.Shop != null && n.Event.Length == 0).SelectMany(n => n.Shop!.Values).SelectMany(p => p).Where(i => !ours.Contains(i)).Distinct().Select(i => (i, 0))];
        List<string> lines = ["skill;from;to;levels"], wrong = [];
        List<OverlandTrip> countries = [.. Book.Trips.Where(t => !t.IsFixed)];
        foreach (string skill in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" })
        {
            bool Fits(string item) => ItemCatalog.Text(item, "WearProp") == "RightHand" && ItemQuality.BonusStat(item) == "AddAT"
                && (ItemCatalog.Text(item, "NeedSkill") == skill || (ItemCatalog.Text(item, "NeedAnySkill") ?? "").Split(',').Contains(skill)) && ProfessionOutfits.RouteOf(item) == 0;
            int Level(string item) => Math.Max(Need(item), ItemCatalog.Number(item, "NeedAnySkillLevel"));
            List<(int Level, int Value)> bought = [.. others.Where(o => Fits(o.Item)).Select(o => (Math.Max(o.From, Level(o.Item)), Main(o.Item)))];
            List<(int Level, int Value)> found = [.. countries.SelectMany(t => t.Pieces.Select(p => p.Item).Concat(t.Gear.Select(g => g.Item)).Where(Fits).Select(i => (Math.Max(t.Level, Level(i)), Of(i, 5, "AddAT"))))];
            int from = 0;
            for (int level = countries.Min(t => t.Level); level <= countries.Max(t => t.Level) + 1; level++)
            {
                int Best(List<(int Level, int Value)> of) => of.Where(o => o.Level <= level).Select(o => o.Value).DefaultIfEmpty(0).Max();
                bool better = level > countries.Max(t => t.Level) || Best(found) > Best(bought);
                if (!better && from == 0) from = level;
                if (!better || from == 0) continue;
                lines.Add($"{skill[6..]};{from};{level - 1};{level - from}");
                if (level - from > 20) wrong.Add(lines[^1]);
                from = 0;
            }
        }
        if (Environment.GetEnvironmentVariable("OPENVCO_WEAPON_GAPS") is { Length: > 0 } file) File.WriteAllLines(file, lines);
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void Every_piece_beats_what_is_made_or_sold_at_its_level_from_every_length()
    {
        RecipeBook recipes = RecipeBook.For(Context.Settings);
        QuestBook quests = QuestBook.For(Context.Settings);
        HashSet<string> ours = Gear().Select(g => g.Item).ToHashSet();
        var sold = Context.Data.Npcs.Values.Where(n => n.Shop != null && n.Event.Length == 0).SelectMany(n => n.Shop!.Values).SelectMany(p => p).ToHashSet();
        // best by a crafter who has reached the level of the piece itself
        List<(string Item, int Learn)> made = [.. recipes.All.Where(r => !ours.Contains(r.Name) && ItemQuality.BonusStat(r.Name).Length > 0).Select(r => (r.Name, r.SkillLevel))];
        List<string> prizes = [.. quests.Quests.Where(q => !quests.IsHidden(q.Id)).SelectMany(q => q.RewardItems).Select(i => i.Name).Distinct().Where(i => !ours.Contains(i) && ItemQuality.BonusStat(i).Length > 0)];
        var faults = new List<string>();
        var rivals = new List<string> { "Article,Stat,Best made or sold,Name,Own worn skill" };
        foreach ((string item, List<OverlandTrip> _) in Gear())
        {
            int kind = ItemCatalog.Number(item, "Kind"), level = Need(item);
            string stat = ItemQuality.BonusStat(item);
            bool Rival(string other) => ItemCatalog.Number(other, "Kind") == kind && Need(other) <= level && ItemCatalog.Number(other, "NeedAnySkillLevel") <= level && ProfessionOutfits.RouteOf(other) == 0 && !ClientSession.GatheringTool(other) && !ClientSession.CraftTool(other);
            (int Value, string Name) best = made.Where(m => m.Learn <= level && Rival(m.Item)).Select(m => (Main(m.Item) + ItemQuality.MostCraftBonus(Context.Data.Rules.Economy.FineWork, m.Item, level, m.Learn), m.Item))
                .Concat(sold.Where(s => ItemQuality.BonusStat(s).Length > 0 && !ours.Contains(s) && Rival(s)).Select(s => (Main(s), s))).DefaultIfEmpty((0, "")).Max();
            (int Value, string Name) prize = prizes.Where(Rival).Select(p => (Main(p), p)).DefaultIfEmpty((0, "")).Max();
            int[] has = [.. new[] { 5, 10, 15 }.Select(stops => Of(item, stops, stat))];
            string row = $"{item} {Context.Data.NameOf(item)} ({level}): {string.Join("/", has)}, made or sold {best.Value} {Context.Data.NameOf(best.Name)}, quest {prize.Value} {Context.Data.NameOf(prize.Name)}";
            output.WriteLine(row);
            // clothes and hats: what the best made ones give besides defence counts as well, with their worn skills (an infantry uniform gives attack 10)
            if (kind is 3 or 4)
                foreach ((string side, string skill) in new[] { ("AddMaxHP", "MaxHP"), ("AddAT", "AT"), ("AddHitRatio", "Hit"), ("AddDodgeRatio", "Dodge") })
                {
                    int Worn(string other) => Context.Data.Buffs.ItemSkills.TryGetValue(other, out string? key) && Context.Data.Buffs.Find(key) is { Active: false } worn ? worn.Effect(skill) : 0;
                    int With(string other) => ItemCatalog.Number(other, side) + Worn(other);
                    (int Value, string Name) most = made.Where(m => m.Learn <= level && Rival(m.Item)).Select(m => m.Item).Concat(sold.Where(s => ItemQuality.BonusStat(s).Length > 0 && !ours.Contains(s) && Rival(s))).Select(m => (With(m), m)).DefaultIfEmpty((0, "")).Max();
                    if (most.Value <= 0) continue;
                    rivals.Add($"{item},{side},{most.Value},{most.Name},{Worn(item)}");
                    // with the 300 hit points of an infantry uniform on top of their defence these three would be 11 to 16 % ahead as a whole; attack and dodge count as for all
                    // from level 98 the worn skills of the dragon armours give 2,000 to 2,500 more; with all of that these would pass the ceiling
                    if (side == "AddMaxHP" && (item is "OVR13003" or "OVR13103" or "OVR14403" or "OVR14203" or "OVR14303" or "OVR14503" or "OVR14603" or "OVR14705" or "OVR14803" or "OVR14903")) continue;
                    if (Of(item, 5, side) + Worn(item) <= most.Value) faults.Add($"{item} {Context.Data.NameOf(item)} ({level}): {side} {Of(item, 5, side) + Worn(item)} after 5 stops, {Context.Data.NameOf(most.Name)} {most.Value}");
                }
            if (has[0] < best.Value + 1 || has[1] < has[0] + 1 || has[2] < has[1] + 1 || has[1] < prize.Value || has[2] <= prize.Value) faults.Add(row);
        }
        // the reward tables are reckoned from this list (docs/design/expedition-gear-rivals.csv)
        if (Environment.GetEnvironmentVariable("OPENVCO_RIVALS") is { Length: > 0 } file) File.WriteAllLines(file, rivals);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>What gear.json gives to cities that are not written yet waits for them; everything else is an article with a picture and a requirement.</summary>
    [Fact]
    public void Pieces_of_cities_without_a_road_wait_and_all_others_can_be_worn()
    {
        OverlandGearFile file = System.Text.Json.JsonSerializer.Deserialize<OverlandGearFile>(File.ReadAllText(Context.Settings.Resolve("data\\game\\overland\\gear.json")), VoyageCentury.Core.Configuration.EmulatorSettings.Json)!;
        foreach ((string city, List<OverlandGear> gear) in file.Found.Where(f => Book.Trip(f.Key) == null))
            output.WriteLine($"waiting for {city}: {string.Join(", ", gear.Select(g => Context.Data.NameOf(g.Item)))}");
        Assert.True(Book.Trips.Where(t => !t.IsFixed).All(t => t.Gear.Count > 0), "a road without such pieces");
        Assert.All(file.Found.Values.SelectMany(g => g).Select(g => g.Item).Concat(file.Values.Keys).Concat(file.Points.Keys).Distinct(), item =>
        {
            Assert.True(Context.Data.NameOf(item) != item, item + " has no name");
            Assert.True(Context.Data.PhotoOf(item) > 0, item + " has no picture");
            // pet gear lies in stacks as always; a copy with points of its own may not
            Assert.True(ClientSession.Unstackable(item) || !file.Points.ContainsKey(item) && item.StartsWith("PetArm", StringComparison.Ordinal), item + " stacks");
        });
        Assert.All(file.Values, v => Assert.All(v.Value, p => Assert.Equal(p.Value, ItemCatalog.Number(v.Key, p.Key))));
    }

    /// <summary>No single piece reaches a ceiling that counts over all worn pieces, and no copy from a longer road is worse in anything.</summary>
    [Fact]
    public void No_piece_reaches_a_ceiling_alone_and_a_longer_road_never_takes_away()
    {
        foreach (string item in Gear().Select(g => g.Item).Concat(Book.Trips.SelectMany(t => t.Gear).Select(g => g.Item)).Distinct())
        {
            foreach ((string stat, int most) in Ceilings) Assert.True(Of(item, 15, stat) <= most, $"{item}: {stat} {Of(item, 15, stat)}");
            foreach (string stat in (OverlandFinds.PointsOf(item, 10)?.Keys ?? []).Concat(OverlandFinds.PointsOf(item, 15)?.Keys ?? []).Distinct())
                Assert.True(0 <= Of(item, 10, stat) - Of(item, 5, stat) && Of(item, 10, stat) <= Of(item, 15, stat), $"{item}: {stat} {Of(item, 5, stat)}/{Of(item, 10, stat)}/{Of(item, 15, stat)}");
        }
    }

    /// <summary>The silver of a road and what a shop pays for the pieces of its last chest stay together below nine tenths of what hunting brings in the time.</summary>
    [Fact]
    public void The_last_chest_brings_no_silver_to_speak_of()
    {
        OverlandGearFile file = System.Text.Json.JsonSerializer.Deserialize<OverlandGearFile>(File.ReadAllText(Context.Settings.Resolve("data\\game\\overland\\gear.json")), VoyageCentury.Core.Configuration.EmulatorSettings.Json)!;
        var faults = new List<string>();
        foreach (OverlandTrip trip in Book.Trips.Where(t => !t.IsFixed))
            foreach (OverlandLength length in Book.Rules.Lengths)
            {
                int most = Math.Max(file.ChestPercent[length.Stops], file.HardChestPercent.GetValueOrDefault(length.Stops)); // whoever always takes the harder last fight
                double hunting = BountyDirectory.Of(Context).LandRate(trip.Level).Silver * length.Minutes / 60.0;
                double each = trip.Gear.Sum(g => (double)g.Weight * Pays(g.Item)) / trip.Gear.Sum(g => g.Weight), chest = each * most / 100;
                double share = Book.Rules.RewardPercent + 100 * chest / hunting;
                string row = $"{trip.Key} ({trip.Level}), {length.Stops} stops: hunting {hunting:0}, the chest's piece {each:0} at {most} %, together {share:0.0} %; dearest {trip.Gear.MaxBy(g => Pays(g.Item))!.Item} {trip.Gear.Max(g => Pays(g.Item))}";
                output.WriteLine(row);
                if (share > 90) faults.Add(row);
            }
        Assert.True(faults.Count == 0, string.Join("\n", faults));

        int Pays(string item) => OverlandFinds.GearCopy(item, 5, Context.Data.PriceOf(item)).SellsFor;
    }

    /// <summary>Found pet gear, which a shop pays little for, never lies in one stack with bought pieces: it would sell at their price, or they at its.</summary>
    [Fact]
    public void Found_pet_gear_and_bought_pet_gear_stay_apart()
    {
        ItemStack found = OverlandFinds.GearCopy("PetArm2605", 5, 10_000), bought = new() { Name = "PetArm2605", Amount = 1 };
        System.Reflection.MethodInfo piles = typeof(ClientSession).GetMethod("Piles", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        Assert.False((bool)piles.Invoke(null, [found, bought])!);
        Assert.False((bool)piles.Invoke(null, [bought, found])!);
        Assert.True((bool)piles.Invoke(null, [found, found.Clone()])!);
        Assert.False(ItemQuality.TakesMore(found, found.Name, false));
        Assert.True(ItemQuality.TakesMore(bought, bought.Name, false));
    }

    /// <summary>A copy keeps what it brought and what a shop pays for it.</summary>
    [Fact]
    public void A_copy_keeps_its_points_and_its_price()
    {
        ItemStack copy = OverlandFinds.GearCopy("IDName00000489", 15, 284_000);
        ItemStack kept = System.Text.Json.JsonSerializer.Deserialize<ItemStack>(System.Text.Json.JsonSerializer.Serialize(copy))!;
        Assert.Equal(14_200, kept.SellsFor);
        Assert.Equal(OverlandFinds.PointsOf("IDName00000489", 15), kept.Bonus);
        Assert.Equal(15, OverlandFinds.RoadOf(kept));
    }

    /// <summary>A level without a skill asks for nothing: whoever wears checks looks at the skill first, so any captain could hold the piece.</summary>
    [Fact]
    public void Every_piece_with_a_level_names_the_skill()
        => Assert.Empty(Gear().Select(g => g.Item).Where(i => (Need(i) > 0 && ItemCatalog.Text(i, "NeedSkill").Length == 0 && ItemCatalog.Text(i, "NeedAnySkill").Length == 0)
            || (ItemQuality.BonusStat(i) == "AddAT" && Need(i) == 0 && ItemCatalog.Number(i, "NeedAnySkillLevel") == 0)).Select(i => $"{i} {Context.Data.NameOf(i)}"));

    /// <summary>The table of rivals covers the reward tables 1 to 7 and lifts hit points, attack and dodge over what it names; the later tables
    /// carry their own under the ceiling. Written anew it lifted coats and hats of Cruz and Zhigu over it (2026-12-28). Whoever changes the
    /// table runs tools/overland/pieces.sh, has the ceilings measured again (OPENVCO_CEILING) and then sets the new sum here.</summary>
    [Fact]
    public void The_table_of_rivals_is_the_one_the_ceilings_were_measured_with()
    {
        string[] lines = File.ReadAllLines(Path.Combine(TestEnvironment.RepositoryRoot, "docs", "design", "expedition-gear-rivals.csv"));
        string sum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n"))).ToLowerInvariant();
        Assert.Equal((173, "0a7f059ebd5fd7ead86fe05246b9dac79ab0ba5d62c124de5a6786b659223ead"), (lines.Length, sum));
    }
}
