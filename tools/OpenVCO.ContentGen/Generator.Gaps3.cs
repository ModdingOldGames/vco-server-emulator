using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Third gaps pass (data/game/research/RESEARCH_GAPS3.md Q1, table gaps3_land_monster_hp): the 2005-03-25 17173 table
/// 《航海全怪物生命详细资料》 (hhsj.17173.com n850_766716.html) lists every open-world land monster of the 2007 research list
/// (level 0-100) with HP, kill EXP, AI target priority (最近 nearest / 血少 lowest HP), poison level and exact drop rates; its
/// attack/defence/accuracy/dodge match the StrategyWiki columns of sec1_land_monsters 1:1 (5 rows differ, the 17173 values
/// win and the StrategyWiki ones stay in the Source). Every placed copy of a matched research monster takes the documented
/// HP and kill EXP exactly; the HP fit (LandHpFit, refitted on these 136 points) and the kill EXP curve cover the land
/// monsters the table does not list. Later cross-checks (JP WikiHouse 2007, BBO 2010-2011 videos with higher HP for the
/// Bellwether and the Depressed Poet) are kept as notes. See docs/content-sources.md "Gaps 3 import".
/// </summary>
public sealed partial class Generator
{
    private const string Gaps3Table = "n850_766716";

    private sealed record Gaps3Row(ResearchRow Row, string English, string Chinese, int Level, int Hp, int KillExp, string Type,
        int Attack, int Defence, int Accuracy, int Dodge, bool LowestHp, int Poison, string Drops)
    {
        public bool MiniBoss => Type.Contains("小B", StringComparison.Ordinal);
        public bool AreaBoss => Type.Contains("大B", StringComparison.Ordinal);
    }

    /// <summary>17173 names the sec1 (StrategyWiki) table spells differently.</summary>
    private static readonly Dictionary<string, string> Gaps3Aliases = new(StringComparer.Ordinal)
    {
        ["Great Sea Demon"] = "Great Sea Serpent", ["Sea Demon King"] = "King Sea Serpent",
    };

    private List<Gaps3Row>? _gaps3;
    private readonly Dictionary<ResearchRow, Gaps3Row> _gaps3BySec1 = new();
    private readonly List<ResearchRow> _gaps3Later = new();

    private void LoadGaps3()
    {
        if (_gaps3 != null) return;
        LoadResearch();
        _gaps3 = new List<Gaps3Row>();
        if (_research is not { Present: true }) return;
        foreach (ResearchRow row in _research.Gaps3Hp)
        {
            string notes = row.Text("notes");
            if (!row.Text("source_url").Contains(Gaps3Table, StringComparison.Ordinal))
            {
                _gaps3Later.Add(row);
                continue;
            }
            Match stats = Regex.Match(notes, @"Atk=(\d+) Def=(\d+) Acc=(\d+) Dod=(\d+)");
            Match exp = Regex.Match(notes, @"KillEXP=(\d+)");
            if (!stats.Success || !exp.Success || row.Int("hp") is not int hp) continue;
            string monster = row.Text("monster");
            Match cn = Regex.Match(monster, @"\(([^()]*[\u4e00-\u9fff][^()]*)\)\s*$");
            string english = Regex.Replace(monster, @"\s*\(.*$", "").Split(" / ")[0].Trim();
            string poison = Regex.Match(notes, @"Poison=([^ |]+)").Groups[1].Value;
            _gaps3.Add(new Gaps3Row(row, english, cn.Success ? cn.Groups[1].Value : "", row.Int("level") ?? 0, hp, int.Parse(exp.Groups[1].Value),
                Regex.Match(notes, @"Type=([^ |]+)").Groups[1].Value,
                int.Parse(stats.Groups[1].Value), int.Parse(stats.Groups[2].Value), int.Parse(stats.Groups[3].Value), int.Parse(stats.Groups[4].Value),
                notes.Contains("血少", StringComparison.Ordinal), int.TryParse(poison, out int level) ? level : 0,
                Regex.Match(notes, @"Drops=([^|]*?)(\s*\(|$)").Groups[1].Value.Trim()));
        }
        var unmatched = new List<string>();
        foreach (Gaps3Row g in _gaps3)
        {
            ResearchRow? sec1 = Sec1For(g);
            if (sec1 == null) unmatched.Add(g.English);
            else _gaps3BySec1.TryAdd(sec1, g);
        }
        _notes.Add($"gaps3: {_gaps3.Count} rows of the 2005 17173 table, {_gaps3BySec1.Count} matched to research land monsters; not in the research list: {string.Join(", ", unmatched)}");
    }

    /// <summary>The sec1 research row of a 17173 row: equal level and stats (one row, else the one whose name matches), else
    /// the name alone (5 rows where one stat differs).</summary>
    private ResearchRow? Sec1For(Gaps3Row g)
    {
        List<ResearchRow> land = _research!.LandMonsters;
        string english = Gaps3Aliases.GetValueOrDefault(g.English, g.English);
        bool SameName(ResearchRow r) => Norm(r.Text("name_en")) == Norm(english) || Singular(Norm(r.Text("name_en"))) == Singular(Norm(english));
        var same = land.Where(r => r.Int("level") == g.Level && r.Int("attack") == g.Attack && r.Int("defense") == g.Defence
                                   && r.Int("accuracy") == g.Accuracy && r.Int("dodge") == g.Dodge).ToList();
        if (same.Count == 1) return same[0];
        if (same.Where(SameName).ToList() is { Count: 1 } named) return named[0];
        return land.Where(r => SameName(r) && r.Int("level") == g.Level).ToList() is { Count: 1 } byName ? byName[0] : null;
    }

    private static string Gaps3Target(Gaps3Row g) => g.LowestHp ? "lowest-HP player (血少)" : "nearest (最近)";

    /// <summary>Documented HP, kill EXP, AI target, poison and drops of the research land monsters; the documented HP of the
    /// Hurricane 2F wave adds; the later cross-checks as notes.</summary>
    private void ApplyGaps3()
    {
        LoadGaps3();
        if (_gaps3 is not { Count: > 0 }) return;
        int applied = 0;
        var tables = new HashSet<string>(StringComparer.Ordinal);
        foreach (MonsterOut monster in _monsters)
        {
            if (monster.SummonedBy != null || !monster.Source.StartsWith("research sec1_land_monsters", StringComparison.Ordinal)) continue;
            if (ResearchFor(monster.Name) is not { } sec1 || !_gaps3BySec1.TryGetValue(sec1, out Gaps3Row? g)) continue;
            int was = monster.Hp;
            string fitNote = LandHpFit.LandNote(monster.Tier);
            string documented = $"HP {g.Hp} and kill EXP {g.KillExp} documented (was fit {was}): {g.Row.Cite()} '{g.English} ({g.Chinese})' type {g.Type}";
            monster.Source = monster.Source.Contains(fitNote, StringComparison.Ordinal) ? monster.Source.Replace(fitNote, documented) : monster.Source + "; " + documented;
            monster.Hp = g.Hp;
            monster.KillExp = g.KillExp;
            monster.TargetLowestHp = g.LowestHp ? true : null;
            monster.PoisonLevel = g.Poison;
            var differs = new List<string>();
            if (monster.Attack != g.Attack) differs.Add($"attack {monster.Attack}");
            if (monster.Defence != g.Defence) differs.Add($"defence {monster.Defence}");
            if (monster.Hit != g.Accuracy) differs.Add($"accuracy {monster.Hit}");
            if (monster.Dodge != g.Dodge) differs.Add($"dodge {monster.Dodge}");
            if (differs.Count > 0)
            {
                monster.Source += $"; stats of the 17173 row (Atk {g.Attack} Def {g.Defence} Acc {g.Accuracy} Dod {g.Dodge}), StrategyWiki had {string.Join(", ", differs)}";
                (monster.Attack, monster.Defence, monster.Hit, monster.Dodge) = (g.Attack, g.Defence, g.Accuracy, g.Dodge);
            }
            monster.Source += $"; AI target {Gaps3Target(g)}, poison level {(g.Poison > 0 ? g.Poison.ToString() : "none")} [high]";
            foreach (ResearchRow later in _gaps3Later.Where(r => LaterMatches(r, g.English)))
                monster.Source += $"; later: {later.Text("monster")} HP '{later.Text("hp")}' ({later.Text("evidence_type")}, {later.Cite()}) kept as a note";
            if (ApplyGaps3Loot(monster.Loot ?? "research:" + monster.Name, g, tables) is { } loot)
            {
                monster.Loot = loot.Table;
                monster.Source += loot.Note;
            }
            applied++;
        }
        // Research tables of monsters only hand-made data places (the Athens Depressed Poet) take the rates too.
        foreach ((ResearchRow sec1, Gaps3Row g) in _gaps3BySec1)
            if (_researchCreature.TryGetValue(sec1, out var creature) && _lootTables.ContainsKey("research:" + creature.Name))
                ApplyGaps3Loot("research:" + creature.Name, g, tables);
        // Hurricane 2F: Lens' wave adds are the Mutated Storm Lizards (变异暴风蜥, 4,000 HP, 10 initial + 10 every 30 s below 2/3).
        if (_gaps3Later.FirstOrDefault(r => r.Text("monster").Contains("变异暴风蜥", StringComparison.Ordinal)) is { } storm && storm.Int("hp") is int stormHp)
            foreach (MonsterOut add in _monsters.Where(m => m.Scene == 1601021 && m.SummonedBy != null && m.Source.StartsWith("summoned by Lizard man Lens", StringComparison.Ordinal)))
            {
                int was = add.Hp;
                string fitNote = LandHpFit.LandNote(0);
                string documented = $"HP {stormHp} documented (was fit {was}): {storm.Cite()} '{storm.Text("monster")}' level {storm.Text("level")} (server level {add.Level} kept)";
                add.Source = add.Source.Contains(fitNote, StringComparison.Ordinal) ? add.Source.Replace(fitNote, documented) : add.Source + "; " + documented;
                add.Hp = stormHp;
            }
        // Harold's Lair guards (video bound, medium): a note only, the 0.70 instance stays calibrated.
        if (_gaps3Later.FirstOrDefault(r => r.Text("monster").Contains("Harold", StringComparison.Ordinal)) is { } guard)
            foreach (MonsterOut pirate in _monsters.Where(m => m.Scene == 1601025 && m.Tier == 0 && m.Name.EndsWith("Pirate", StringComparison.Ordinal)))
                pirate.Source += $"; video bound for the lair guards '{guard.Text("hp")}' ({guard.Cite()}) not applied (instance calibration kept)";
        _notes.Add($"gaps3: documented HP / kill EXP applied to {applied} spawns, {tables.Count} research loot tables take the 17173 drop rates");
    }

    private static bool LaterMatches(ResearchRow later, string english)
    {
        string name = later.Text("monster");
        string first = Regex.Replace(name, @"\s*[\(/].*$", "").Trim();
        return Norm(first) == Norm(english) || Norm(first) == Norm(english).Replace(" athens", "");
    }

    /// <summary>The research loot table of the monster takes the 17173 drop chances and amounts: listed items the namelist knows
    /// are set (or added) exactly; "男/女" articles split their chance over the male and female article [estimate]; generic
    /// finds (发现物, 高级武器) and quest items without a chance stay out; StrategyWiki drops 17173 does not list keep their
    /// [low] chances.</summary>
    private (string Table, string Note)? ApplyGaps3Loot(string table, Gaps3Row g, HashSet<string> done)
    {
        if (g.Drops.Length == 0 || g.Drops == "-") return null;
        if (done.Contains(table)) return _lootTables.ContainsKey(table) ? (table, "; 17173 drops '" + g.Drops + "' [high]") : null;
        List<LootOut> list = _lootTables.TryGetValue(table, out List<LootOut>? old) ? old : new List<LootOut>();
        var set = new List<string>();
        var skipped = new List<string>();
        foreach (string raw in g.Drops.Split(','))
        {
            Match m = Regex.Match(raw.Trim(), @"^(.+?)/(\d+)%/(\d+)-(\d+)$");
            if (!m.Success)
            {
                skipped.Add(raw.Trim() + " (no chance)");
                continue;
            }
            string name = m.Groups[1].Value;
            int chance = int.Parse(m.Groups[2].Value), min = int.Parse(m.Groups[3].Value), max = int.Parse(m.Groups[4].Value);
            string[] names = name.Contains("男/女", StringComparison.Ordinal)
                ? new[] { name.Replace("男/女", "男"), name.Replace("男/女", "女") }
                : new[] { name };
            var keys = names.Select(n => KeyOfChinese(n)).Where(k => k != null && KnownItem(k)).Select(k => k!).Distinct().ToList();
            if (keys.Count == 0)
            {
                skipped.Add(name);
                continue;
            }
            int each = Math.Max(1, chance / keys.Count);
            foreach (string key in keys)
            {
                LootOut? drop = list.FirstOrDefault(d => d.Item == key);
                if (drop == null) list.Add(drop = new LootOut { Item = key });
                drop.ChancePercent = each;
                drop.Amount = min;
                drop.AmountMax = max > min ? max : null;
            }
            set.Add($"{name} {chance}%{(max > min ? $" x{min}-{max}" : "")}");
        }
        done.Add(table);
        if (list.Count == 0) return null;
        _lootTables[table] = list;
        return (table, $"; 17173 drops '{g.Drops}': set {(set.Count > 0 ? string.Join(", ", set) : "none")} [high]{(skipped.Count > 0 ? "; no server item: " + string.Join(", ", skipped) : "")}");
    }

    /// <summary>The combat instructors' repeatable kill loops of the 0.70 ebook (Tasks.ini "1.15 Quests"; research gaps3_leveling Q3,
    /// tristansguide + ebooktask.ini EB030403-05 [high]): Seville wolves 5+5+5 = 400,000 weapon + 80,000 bare-handed EXP, Sicily frogs
    /// 8+8+8 = 2,000,000 + 400,000, Dakar bears 10+10+10 = 3,000,000 + 600,000, each in the weapon its variant names, repeatable.
    /// They replaced the "rewards [low]" default 400,000 Profession EXP.</summary>
    private void ApplyGaps3Quests()
    {
        if (!Is070 || _research is not { Present: true } || _research.Gaps3Leveling.Count == 0) return;
        (string Prefix, int Weapon, int Bare, int Row)[] loops =
        {
            ("Threat from Wolves on Iberian Peninsula", 400_000, 80_000, 3),
            ("Sicily Frog", 2_000_000, 400_000, 4),
            ("Fight against Bear", 3_000_000, 600_000, 6),
        };
        int applied = 0;
        foreach (QuestOut quest in _quests)
        {
            var loop = loops.FirstOrDefault(l => quest.Name.StartsWith(l.Prefix, StringComparison.Ordinal) && quest.Kind == "Kill");
            if (loop.Prefix == null) continue;
            string? weapon = Regex.Match(quest.Name, @"\((\w+)").Groups[1].Value switch
            {
                "Falchion" => "SKILL_FALCHION", "Sword" => "SKILL_SWORD", "Axe" => "SKILL_AXE", "Gun" or "Spearplay" => "SKILL_SHOT", _ => null,
            };
            if (weapon == null) continue;
            ResearchRow row = _research.Gaps3Leveling[Math.Min(loop.Row, _research.Gaps3Leveling.Count - 1)];
            quest.Experience = loop.Weapon;
            quest.Skill = weapon;
            quest.SkillRewards = new SortedDictionary<string, int>(StringComparer.Ordinal) { ["SKILL_HAND"] = loop.Bare };
            quest.Repeatable = true;
            quest.Source = quest.Source.Replace("rewards [low]", $"rewards {loop.Weapon:N0} {weapon} + {loop.Bare:N0} bare-handed EXP, repeatable: {row.Cite()} '{row.Text("level_band")}'");
            applied++;
        }
        _notes.Add($"gaps3: {applied} combat-instructor kill loops take the researched rewards");
    }

    /// <summary>Kill EXP of every spawn the 17173 table does not cover: LandHpFit.KillExp by level and rank (0.70 floor bosses
    /// and documented area bosses x7.5) [estimate].</summary>
    private void AssignKillExp()
    {
        int fitted = 0;
        foreach (MonsterOut monster in _monsters.Where(m => m.KillExp == null))
        {
            bool floorBoss = monster.Boss != null || monster.Source.Contains("(0.70 boss", StringComparison.Ordinal);
            int exp = LandHpFit.KillExp(monster.Level, monster.Tier);
            if (exp <= 0) continue;
            if (floorBoss) exp = exp * 3 / 2; // area / floor boss: x7.5 = 1.5 x the mini-boss x5 (17173 rule)
            monster.KillExp = exp;
            monster.Source += "; " + LandHpFit.KillExpNote(monster.Tier) + (floorBoss ? " x1.5 floor boss (17173 area-boss rule)" : "");
            fitted++;
        }
        _notes.Add($"gaps3: kill EXP fitted by level for {fitted} spawns");
    }
}
