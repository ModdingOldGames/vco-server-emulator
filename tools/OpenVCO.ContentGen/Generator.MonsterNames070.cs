using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    /// <summary>
    /// Monster rows that the English monster tables (IGG forum 2008, StrategyWiki 2009) translated the wrong way round. The stats
    /// belong to the Chinese names, so the two species trade name and loot table and keep their stats, looks and places (BBO shows
    /// the Viking of attack 93 with model 3205049 and the one of attack 92 with 3205050, as our rows had them).
    /// Runs after the research passes, which look the rows up by the tables' own names.
    /// </summary>
    private static readonly (string A, string B, string Why)[] SwappedMonsterNames070 =
    {
        ("Spotted Tiger", "Striped Tiger",
            "name: attack 115 is the striped tiger and attack 133 the spotted one in the 2005 table (纹虎, 花斑虎: research gaps3_land_monster_hp #97, #99), on the Snail site (monsters_found_v3 #91, #93) and in BBO (IDName00002236, IDName00002238) [high]; the English tables have them the wrong way round"),
        ("Viking Gunner", "Viking Axeman",
            "name: the 2005 table's weapon class of the attack 93 row is melee (刀, as its Tomb Raider Axeman) and of the attack 92 row ranged (远, as its Tomb Raider Musketeer): research gaps3_land_monster_hp #82, #83; BBO draws the first as the axeman [medium]; the English tables have them the wrong way round"),
    };

    private void ApplySwappedMonsterNames070()
    {
        foreach (var (a, b, why) in SwappedMonsterNames070)
        {
            List<MonsterOut> first = _monsters.Where(m => m.Name == a).ToList(), second = _monsters.Where(m => m.Name == b).ToList();
            if (first.Count == 0 || second.Count == 0) { _notes.Add($"monster names: {a} / {b} not both placed, nothing swapped"); continue; }
            var (nameA, lootA) = (first[0].Name, first[0].Loot);
            var (nameB, lootB) = (second[0].Name, second[0].Loot);
            foreach (MonsterOut m in first) (m.Name, m.Loot, m.Source) = (nameB, lootB, $"{m.Source}; {why} (was {nameA})");
            foreach (MonsterOut m in second) (m.Name, m.Loot, m.Source) = (nameA, lootA, $"{m.Source}; {why} (was {nameB})");
            _notes.Add($"monster names: {a} and {b} swapped on {first.Count} + {second.Count} spawn(s)");
        }
    }

    /// <summary>
    /// The Dry and the Bewitched Mummy had each other's stats: the English tables of 2008-09 give the dry one (干枯木乃伊) the row of
    /// the soul-taking one (摄魂木乃伊). Here the stats change places and the names stay, because the places of the Dry Mummy come
    /// from BBO by its name. Runs before the treasure guardians are copied.
    /// </summary>
    private void SwapMummyStats070()
    {
        const string why = "stats of its own row: attack 23, hit 146, dodge 31 are the Dry Mummy's and 27 / 124 / 29 the Bewitched Mummy's in the 2005 table (干枯木乃伊, 摄魂木乃伊: research gaps3_land_monster_hp #33, #35), on the Snail site (monsters_found_v3 #27, #29), in a player's test of 2007 (monsters_found_ru #16, #15) and for the Dry Mummy in BBO (hit 146, dodge 31) [high]; the English tables have them the wrong way round";
        List<MonsterOut> dry = _monsters.Where(m => m.Name == "Dry Mummy").ToList(), bewitched = _monsters.Where(m => m.Name == "Bewitched Mummy").ToList();
        if (dry.Count == 0 || bewitched.Count == 0) { _notes.Add("mummies: not both placed, nothing swapped"); return; }
        static (int, int?, bool?, int?, int, int, int, int) Stats(MonsterOut m) => (m.Hp, m.KillExp, m.TargetLowestHp, m.PoisonLevel, m.Attack, m.Defence, m.Hit, m.Dodge);
        // the parts of the Source that name the rows these numbers come from go with them
        string[] cites = [@"^research sec1_land_monsters #\d+ ", @"HP \d+ and kill EXP \d+ documented .*? type \d+\p{L}+(?=;)", @"AI target .*?(?=;)"];
        string[] Cites(MonsterOut m) => cites.Select(c => Regex.Match(m.Source, c) is { Success: true } hit ? hit.Value
            : throw new InvalidDataException($"{m.Name} {m.Id}: no '{c}' in its Source")).ToArray();
        var (ofDry, ofBewitched) = (Stats(dry[0]), Stats(bewitched[0]));
        var (citesDry, citesBewitched) = (Cites(dry[0]), Cites(bewitched[0]));
        foreach (var (pack, stats, from, to) in new[] { (dry, ofBewitched, citesDry, citesBewitched), (bewitched, ofDry, citesBewitched, citesDry) })
            foreach (MonsterOut m in pack)
            {
                for (int i = 0; i < from.Length; i++) m.Source = m.Source.Replace(from[i], to[i], StringComparison.Ordinal);
                (m.Hp, m.KillExp, m.TargetLowestHp, m.PoisonLevel, m.Attack, m.Defence, m.Hit, m.Dodge) = stats;
                m.Source += "; " + why;
            }
        _notes.Add($"mummies: stats of {dry.Count} Dry and {bewitched.Count} Bewitched Mummies swapped");
    }

    /// <summary>
    /// Monsters that dropped another one's trophy, or none: (loot table, trophy it loses, its own, chance, article of the same
    /// kind whose price and properties a mere catalogue proof takes over, evidence). The catalogue (finding_animal.ini) names
    /// the trophy of every creature. The rates are ours, those of the neighbours (docs/values/world.csv); the 2005 table had
    /// one discovery article a monster at 5 %.
    /// </summary>
    private static readonly (string Table, string? Loses, string Own, int Chance, string? Like, string Why)[] Trophies070 =
    {
        ("research:Fox Spirit", "IDName00001047", "IDName00001046", 30, null, "finding_animal.ini 103 狐仙: Fox Fairy Nail; Almanac 1.09 too"),
        ("research:Fox Devil", "IDName00001046", "IDName00001047", 30, null, "finding_animal.ini 104 狐妖: Fox Syren Nail, as the Original Fox Devil's (106 原形狐妖) is the Original Form of it; Almanac 1.09 too"),
        ("research:Original Fox Devil", null, "IDName00001049", 30, null, "finding_animal.ini 106; IGG forum guide 2010"),
        ("model3205143", "IDName00000980", "IDName00000982", 60, null, "finding_animal.ini 18; the table serves only the Bewitched Mummies that guard treasures"),
        ("research:Giant Lord", "IDName00001017", "IDName00001018", 60, null, "finding_animal.ini 54; StrategyWiki 2009 and IGG 2008 list only its own"),
        ("research:Yellow Stone Golem", "IDName00001017", "IDName00001015", 60, null, "finding_animal.ini 51; StrategyWiki 2009 and IGG 2008 list only its own"),
        ("research:Green Stone Golem", "IDName00001017", "IDName00001016", 60, null, "finding_animal.ini 52; StrategyWiki 2009 and IGG 2008 list only its own"),
        ("research:Gorilla", "IDName00001027", "IDName00001026", 60, "IDName00001027", "finding_animal.ini 70 (71 is King Kong's); IGG 2008: Gorilla Ear"),
        ("research:Animated Buddha Guard", "IDName00001042", "IDName00001044", 60, "IDName00001042", "finding_animal.ini 92 (90 is the Stone Buddha's); StrategyWiki 2009 and IGG 2008: Buddhism Guard Bell"),
        ("research:Animated Bronze Buddha", null, "IDName00001043", 60, "IDName00001042", "finding_animal.ini 91"),
        ("research:Cannibal Champion", null, "IDName00000990", 60, "IDName00000991", "finding_animal.ini 26"),
        ("research:Cannibal Hero", null, "IDName00000992", 60, "IDName00000991", "finding_animal.ini 28; StrategyWiki 2009: his ears"),
        ("research:Ghost Bat", null, "IDName00000993", 60, "IDName00000994", "finding_animal.ini 29"),
        ("research:Rhinoceros", null, "IDName00001024", 60, "IDName00001027", "finding_animal.ini 68; StrategyWiki 2009: Rhino Horn, which had found the trade good of the same name"),
        ("model3205095", null, "IDName00001024", 60, "IDName00001027", "finding_animal.ini 68; the table serves only the Rhinoceroses that guard treasures"),
        ("research:Siren", null, "IDName00001037", 60, "IDName00001039", "finding_animal.ini 85"),
        ("research:Siren Queen", null, "IDName00001038", 60, "IDName00001039", "finding_animal.ini 86"),
        ("research:Scimitar Golum", null, "IDName00001050", 60, "IDName00001051", "finding_animal.ini 111; Almanac 1.09 too"),
    };

    private void ApplyTrophies070()
    {
        foreach (var (table, loses, own, chance, like, why) in Trophies070)
        {
            if (!_lootTables.TryGetValue(table, out List<LootOut>? drops)) { _notes.Add($"trophies: no loot table {table}, nothing changed"); continue; }
            if (loses != null && drops.RemoveAll(d => d.Item == loses) == 0) _notes.Add($"trophies: {table} has no {loses}");
            if (drops.All(d => d.Item != own)) drops.Add(new LootOut { Item = own, ChancePercent = chance });
            foreach (MonsterOut m in _monsters.Where(m => (m.Loot ?? _lootByModel.GetValueOrDefault(m.Model)) == table))
                m.Source += $"; trophy {own} {chance}% ({why}) [rate: estimate]" + (loses == null ? "" : $", not {loses}");
            if (like != null) MakeMonsterPart(own, like, why);
        }
    }

    /// <summary>A trophy that was only a catalogue proof becomes a monster part like its neighbour: price, kind and grade.</summary>
    private void MakeMonsterPart(string key, string like, string why)
    {
        if (!_goods.TryGetValue(key, out GoodsOut? goods) || !_goods.TryGetValue(like, out GoodsOut? sibling)
            || !_itemProps.TryGetValue(like, out Dictionary<string, object>? props)) { _notes.Add($"trophies: {key} or {like} has no goods row"); return; }
        if (goods.Price == sibling.Price) return;
        goods.Price = sibling.Price;
        _itemProps[key] = new Dictionary<string, object>(props);
        _goodsSources[key] = $"{MonsterDropSource} ({why}); price and kind as {like} [low] | {_goodsSources.GetValueOrDefault(key)}";
    }

    /// <summary>
    /// The two maze skeletons whose trophies share one English name ("Skeletal Swordsman's head"). A lookup by name always found
    /// the first key, so nobody dropped the second and its discovery had no proof. The catalogue (finding_animal.ini 41 and 46)
    /// gives each its own; BBO drops IDName00001010 from the Skeletal Swordsman (3 of 20 kills). The Almanac lists the Dry
    /// Skeleton's head for every skeleton of the maze, so it does not speak for the Skeleton Swordsman.
    /// </summary>
    private void ApplySkeletonTrophies070()
    {
        const string dry = "IDName00001004", skeleton = "IDName00001005", skeletal = "IDName00001010", sibling = "IDName00001011";
        void Replace(string table, string from, string to)
        {
            LootOut? drop = _lootTables.GetValueOrDefault(table)?.FirstOrDefault(d => d.Item == from);
            if (drop == null) _notes.Add($"skeleton trophies: {table} has no {from}, nothing changed");
            else drop.Item = to;
        }
        Replace("research:Skeleton Swordsman", dry, skeleton);
        Replace("research:Skeletal Swordsman", skeleton, skeletal);

        MakeMonsterPart(skeletal, sibling, "finding_animal.ini 46 Skeletal Swordsman [high]; BBO live 3 of 20 kills");
    }
}
