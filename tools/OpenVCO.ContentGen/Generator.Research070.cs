using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 0.70 research import (data/game/research-070, see Research070Tables): turns the 2008-2009 rows into
/// generated/research070.json (rules the server reads: professions and route points, colony talents and the two 48-hour
/// rules, fleets, sailor bar, arenas, rankings, instance tickets, floor bosses and their mechanics, 0.70 patch deltas,
/// New World, ships 2011061-2011070, events, conflicts) and applies the rows that change other generated files: instance
/// boss HP and mechanics, documented boss spots (section I, still snapped onto the walk patch), the 1-per-copy Cliff
/// Guardian, ticket prices, Pyramid boss drop rate x2, buff durations the client text states but the parser missed.
/// Every value carries the row's Cite() (table #row (url, version) [confidence]). docs/content-sources.md
/// "0.70 research import".
/// </summary>
public sealed partial class Generator
{
    private Research070Tables? _r070;
    private readonly List<string> _r070Conflicts = new();

    private void LoadResearch070()
    {
        if (_r070 != null) return;
        _r070 = new Research070Tables(Path.Combine(_gameFolder, "research-070"));
        if (!_r070.Present) _notes.Add("0.70 research tables missing (data/game/research-070): research070.json not written");
    }

    private static readonly Regex Thousands = new(@"(\d{1,3}(?:,\d{3})+|\d+)", RegexOptions.Compiled);

    /// <summary>A number following a pattern's group 1 (commas allowed), or null.</summary>
    private static long? Number(string text, string pattern)
    {
        Match m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
        return m.Success ? long.Parse(m.Groups[1].Value.Replace(",", ""), CultureInfo.InvariantCulture) : null;
    }

    private static int Int(long? value, int fallback) => value.HasValue ? (int)value.Value : fallback;

    // ---------------------------------------------------------------- output model (server: Data/Research070.cs)

    private sealed class R070Profession
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Window { get; set; } = "";
        public List<int> Land { get; set; } = new();
        public List<int> Sea { get; set; } = new();
        public List<int> Make { get; set; } = new();
        public int HpPerLevel { get; set; }
        public int SpPerLevel { get; set; }
        public List<int> FreeResetLevels { get; set; } = new();
        public string Source { get; set; } = "";
    }

    private sealed class R070Stunt
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string Profession { get; set; } = "";
        public int MaxLevel { get; set; }
        public int SpCost { get; set; }
        public int CooldownSeconds { get; set; }
        public int DurationSeconds { get; set; }
        public string Source { get; set; } = "";
    }

    private sealed class R070Talent
    {
        public int Route { get; set; }
        public string Item { get; set; } = "";
        public string Name { get; set; } = "";
        public int Max { get; set; }
        public string Requires { get; set; } = "";
        public int RequiresLevel { get; set; }
        public string Effect { get; set; } = "";
        public string Source { get; set; } = "";
    }

    private sealed class R070Boss
    {
        public string Key { get; set; } = "";
        public int Scene { get; set; }
        public string NameKey { get; set; } = "";
        public string Name { get; set; } = "";
        public int Level { get; set; }
        public int Hp { get; set; }
        public float? X { get; set; }
        public float? Z { get; set; }
        public string? SummonKey { get; set; }
        public int SummonCount { get; set; }
        public int SummonEverySeconds { get; set; }
        public int SummonBelowPercent { get; set; }
        public int SummonHp { get; set; }
        public bool SummonOnDeath { get; set; }
        public int ExecuteBelowHp { get; set; }
        public int AoePerSecond { get; set; }
        public int AoeSeconds { get; set; }
        public int AoeEverySeconds { get; set; }
        public int SleepSeconds { get; set; }
        public int SilenceSeconds { get; set; }
        public int DefenceLoss { get; set; }
        public int DefenceLossSeconds { get; set; }
        public string Source { get; set; } = "";
    }

    private sealed class R070Instance
    {
        public string Key { get; set; } = "";
        public string EntryItem { get; set; } = "";
        public int EntryPrice { get; set; }
        public string EliteItem { get; set; } = "";
        public int TeamMax { get; set; }
        public string Source { get; set; } = "";
    }

    private sealed class R070Event
    {
        public string Name { get; set; } = "";
        public List<int> Months { get; set; } = new();
        public string When { get; set; } = "";
        public string Where { get; set; } = "";
        public string Steps { get; set; } = "";
        public string Items { get; set; } = "";
        public string Rewards { get; set; } = "";
        public string Source { get; set; } = "";
    }

    private sealed class R070Ship
    {
        public int Model { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public int Tier { get; set; }
        public int Crew { get; set; }
        public int Cannons { get; set; }
        public int SkillLevel { get; set; }
        public string Where { get; set; } = "";
        public string Source { get; set; } = "";
    }

    private sealed class R070Port
    {
        public string Name { get; set; } = "";
        public float X { get; set; }
        public float Z { get; set; }
        public string Goods { get; set; } = "";
        public string Source { get; set; } = "";
    }

    // ---------------------------------------------------------------- monsters, loot, items (run before WriteAll)

    /// <summary>Instance bosses from section C (HP, mechanics) and their documented spots from section I.</summary>
    private readonly List<R070Boss> _r070Bosses = new();

    private void ApplyResearch070Monsters()
    {
        LoadResearch070();
        if (_r070 is not { Present: true } r) return;
        ResearchRow? Floor(string scene) => r.Instances.FirstOrDefault(x => x.Text("scene_id").StartsWith(scene, StringComparison.Ordinal));
        ResearchRow? Spot(string scene) => r.Spawns.FirstOrDefault(x => x.Text("scene_id") == scene);
        R070Boss Boss(string key, int scene, string nameKey, ResearchRow? row, ResearchRow? spot)
        {
            var boss = new R070Boss { Key = key, Scene = scene, NameKey = nameKey, Name = _client.Name(nameKey) ?? nameKey };
            string text = row?.Text("boss_names_hp_and_mechanics") ?? "";
            var sources = new List<string>();
            if (row != null) sources.Add(row.Cite());
            if (spot != null)
            {
                Match at = Regex.Match(spot.Text("minimap_x_z_or_sea_coords"), @"\((-?\d+(?:\.\d+)?),\s*(-?\d+(?:\.\d+)?)\)");
                if (at.Success)
                {
                    boss.X = float.Parse(at.Groups[1].Value, CultureInfo.InvariantCulture);
                    boss.Z = float.Parse(at.Groups[2].Value, CultureInfo.InvariantCulture);
                }
                boss.Level = Int(Number(spot.Text("level_and_pack_size"), @"Lv\s*(\d+)"), 0);
                sources.Add("spot " + spot.Cite());
            }
            boss.Source = string.Join("; ", sources);
            boss.Hp = Int(Number(text, @"([\d,]{6,})\s*HP"), 0);
            return boss;
        }

        // Hurricane Island 1F-5F (namelist keys of the floor bosses: Generator.Content070 Populations070).
        R070Boss rowan = Boss("hurricane-1f", 1601020, "IDNAME_FightNpc04021", Floor("1601020"), Spot("1601020"));
        R070Boss lens = Boss("hurricane-2f", 1601021, "IDNAME_FightNpc04039", Floor("1601021"), Spot("1601021"));
        string lensText = Floor("1601021")?.Text("boss_names_hp_and_mechanics") ?? "";
        lens.SummonKey = "IDNAME_FightNpc04031";
        lens.SummonCount = Int(Number(lensText, @"summons\s+(\d+)\s+lizards"), 10);
        lens.SummonEverySeconds = Int(Number(lensText, @"every\s+(\d+)\s+seconds"), 30);
        lens.SummonBelowPercent = lensText.Contains("2/3", StringComparison.Ordinal) ? 66 : 100;
        R070Boss patty = Boss("hurricane-3f", 1601022, "IDNAME_FightNpc04076", Floor("1601022"), Spot("1601022"));
        string pattyText = Floor("1601022")?.Text("boss_names_hp_and_mechanics") ?? "";
        patty.ExecuteBelowHp = Int(Number(pattyText, @"below\s+([\d,]+)\s*HP"), 0);
        patty.SummonKey = "IDNAME_FightNpc04073";
        patty.SummonCount = Int(Number(pattyText, @"summons\s+(\d+)\s+Warriors"), 3);
        patty.SummonHp = Int(Number(pattyText, @"\(([\d,]+)\s*HP each\)"), 0);
        patty.SummonEverySeconds = Int(Number(pattyText, @"every\s+(\d+)\s+minutes"), 3) * 60;
        patty.SummonBelowPercent = 100;
        patty.Hp = 0; // the 240,000 HP are the warriors'; Patty's own HP is not given
        R070Boss dante = Boss("hurricane-4f", 1601023, "IDNAME_FightNpc04084", Floor("1601023"), Spot("1601023"));
        string danteText = Floor("1601023")?.Text("boss_names_hp_and_mechanics") ?? "";
        dante.Hp = 0; // the human form's HP is not given
        dante.SummonKey = "IDNAME_FightNpc04085";
        dante.SummonOnDeath = true;
        dante.SummonCount = 1;
        dante.SummonHp = Int(Number(danteText, @"([\d,]{6,})\s*HP"), 650000);
        dante.DefenceLoss = Int(Number(danteText, @"-([\d,]+)\s*Defen[cs]e"), 0);
        dante.DefenceLossSeconds = 30; // [server]: the duration is not given
        R070Boss peter = Boss("hurricane-5f", 1601024, "IDNAME_FightNpc04087", Floor("1601024"), Spot("1601024"));
        R070Boss catalina = Boss("hurricane-5f-catalina", 1601024, "IDNAME_FightNpc04088", Floor("1601024"), Spot("1601024"));
        // Maya: the client's four Mayan floors are 1602101-1602104 (no 1602105-108 scene exists in the install).
        R070Boss mage = Boss("maya-1f", 1602101, "FightNpc04274", Floor("1602105"), null);
        string mageText = Floor("1602105")?.Text("boss_names_hp_and_mechanics") ?? "";
        mage.AoePerSecond = Int(Number(mageText, @"([\d,]+)\s*HP/sec"), 0);
        mage.AoeSeconds = Int(Number(mageText, @"HP/sec\s+(\d+)s"), 5);
        mage.AoeEverySeconds = 60; // [server]
        R070Boss leader = Boss("maya-2f", 1602102, "FightNpc04333", Floor("1602106"), Spot("1602106"));
        string leaderText = Floor("1602106")?.Text("boss_names_hp_and_mechanics") ?? "";
        leader.SleepSeconds = Int(Number(leaderText, @"(\d+)-second Sleep"), 0);
        leader.SilenceSeconds = Int(Number(leaderText, @"(\d+)-second Silence"), 0);
        leader.AoePerSecond = Int(Number(leaderText, @"([\d,]+)\s*HP/sec"), 0);
        leader.AoeSeconds = 5;     // [server]: as the 1F mage's 5 s
        leader.AoeEverySeconds = 60; // [server]
        R070Boss king = Boss("maya-3f", 1602103, "FightNpc04273", Floor("1602107"), null);
        R070Boss throne = Boss("maya-4f", 1602104, "FightNpc04334", Floor("1602108"), Spot("1602108"));
        throne.Level = Math.Max(throne.Level, Int(Number(Floor("1602108")?.Text("boss_names_hp_and_mechanics") ?? "", @"\(Lv\s*(\d+)\)"), 0));
        _r070Bosses.AddRange(new[] { rowan, lens, patty, dante, peter, catalina, mage, leader, king, throne });

        foreach (R070Boss boss in _r070Bosses)
        {
            List<MonsterOut> found = _monsters.Where(m => m.Scene == boss.Scene && m.Name == boss.Name).ToList();
            if (found.Count == 0) { _notes.Add("0.70 research boss " + boss.Key + " (" + boss.Name + "): not placed by the populations"); continue; }
            MonsterOut monster = found[0];
            if (boss.Hp > 0)
            {
                monster.Hp = boss.Hp;
                monster.Source += "; HP " + boss.Hp + " " + boss.Source;
            }
            if (boss.Level > 0 && boss.Level != monster.Level)
            {
                // The documented level replaces the band guess; attack/defence follow it (Stats070), HP stays the research's.
                var (hp, attack, defence, hit, dodge, gold, goldMax) = Stats070(boss.Level, 2);
                monster.Source += "; level " + boss.Level + " (was " + monster.Level + " [server]) " + boss.Source;
                monster.Level = boss.Level;
                monster.Attack = attack; monster.Defence = defence; monster.Hit = hit; monster.Dodge = dodge; monster.Gold = gold; monster.GoldMax = goldMax;
                if (boss.Hp <= 0)
                {
                    monster.Hp = hp;
                    monster.Tier = 2;
                    monster.Source += "; " + LandHpFit.Family070Note(2);
                }
            }
            monster.Boss = boss.Key;
            if (boss.X is float x && boss.Z is float z && _scenes.TryGetValue(boss.Scene, out SceneInfo? scene) && scene.Surface != null)
            {
                Vector3? ground = scene.Surface.HeightAt(x, z) is float y ? new Vector3(x, y, z) : scene.Surface.Snap(x, z, 30f);
                if (ground is Vector3 g)
                {
                    float dx = g.X - monster.X, dz = g.Z - monster.Z;
                    // The boss and the elites of its floor move with it (they guard the boss room) [server].
                    foreach (MonsterOut guard in _monsters.Where(m => m.Scene == boss.Scene && (m == monster || m.Source.Contains(", elite,", StringComparison.Ordinal))))
                    {
                        float gx = guard.X + dx, gz = guard.Z + dz;
                        Vector3 spot = scene.Surface.HeightAt(gx, gz) is float gy ? new Vector3(gx, gy, gz) : scene.Surface.Snap(gx, gz, 12f) ?? g;
                        if (guard == monster) spot = g;
                        guard.X = R2(spot.X); guard.Y = R2(spot.Y + 0.05f); guard.Z = R2(spot.Z);
                        guard.Source += guard == monster
                            ? "; position: documented minimap spot (" + x.ToString(CultureInfo.InvariantCulture) + ", " + z.ToString(CultureInfo.InvariantCulture) + ")" + (scene.Surface.HeightAt(x, z) == null ? " snapped onto the walk patch" : "") + " " + boss.Source
                            : "; moved with the boss to its documented room [server]";
                    }
                }
                else _notes.Add("0.70 research spot of " + boss.Name + " (" + x + ", " + z + ") is off the walk patch and nothing walkable is near: heuristic place kept");
            }
            // Summoned adds: a dormant pool beside the boss, woken by the server's boss tick (SummonedBy) [research: counts].
            if (boss.SummonKey != null && boss.SummonCount > 0)
            {
                MonsterOut? template = _monsters.FirstOrDefault(m => m.Scene == boss.Scene && m.Name == (_client.Name(boss.SummonKey) ?? boss.SummonKey));
                int nextId = _monsters.Max(m => m.Id) + 1;
                string addName = _client.Name(boss.SummonKey) ?? boss.SummonKey;
                // Dante's skeleton is already on the floor as an elite: it becomes the dormant second phase.
                if (boss.SummonOnDeath && template != null)
                {
                    template.SummonedBy = boss.Key;
                    template.X = monster.X; template.Y = monster.Y; template.Z = monster.Z;
                    if (boss.SummonHp > 0) template.Hp = boss.SummonHp;
                    template.Source += "; second phase of " + boss.Name + ": rises where he falls with " + template.Hp + " HP " + boss.Source;
                    continue;
                }
                for (int i = 0; i < boss.SummonCount; i++)
                {
                    double angle = i * 2.399963;
                    float ax = monster.X + 4f * (float)Math.Cos(angle), az = monster.Z + 4f * (float)Math.Sin(angle);
                    Vector3 at = _scenes[boss.Scene].Surface?.HeightAt(ax, az) is float ay ? new Vector3(ax, ay, az) : new Vector3(monster.X, monster.Y, monster.Z);
                    var (hp, attack, defence, hit, dodge, gold, goldMax) = Stats070(template?.Level ?? monster.Level - 5, 0);
                    _monsters.Add(new MonsterOut
                    {
                        Id = nextId++, Scene = boss.Scene, Model = template?.Model ?? monster.Model, Name = addName, Level = template?.Level ?? monster.Level - 5,
                        // Undocumented wave adds: the open-world land fit at the template's stats, not the 0.70 floor factor (ten
                        // adds every 30 s at the floor factor would outweigh the boss) [estimate].
                        Hp = boss.SummonHp > 0 ? boss.SummonHp : LandHpFit.Land(template?.Level ?? monster.Level - 5, template?.Attack ?? attack, template?.Defence ?? defence, 0), Attack = template?.Attack ?? attack, Defence = template?.Defence ?? defence,
                        Hit = template?.Hit ?? hit, Dodge = template?.Dodge ?? dodge, Aggressive = true, Gold = 0, GoldMax = 0,
                        X = R2(at.X), Y = R2(at.Y + 0.05f), Z = R2(at.Z), SummonedBy = boss.Key,
                        Source = "summoned by " + boss.Name + " (" + boss.SummonCount + " every " + boss.SummonEverySeconds + " s" + (boss.SummonBelowPercent < 100 ? ", below " + boss.SummonBelowPercent + " % HP" : "") + (boss.SummonHp > 0 ? ", " + boss.SummonHp + " HP each" : "") + ") " + boss.Source + "; dormant until the boss tick wakes it [server]" + (boss.SummonHp > 0 ? "" : "; " + LandHpFit.LandNote(0)),
                    });
                }
            }
        }

        // 3F: one Cliff Valley Guardian per copy (4 hearts = 4 runs per Key to grave).
        ResearchRow? cliff = Floor("1601022");
        string guardian = _client.Name("IDNAME_FightNpc04054") ?? "";
        List<MonsterOut> guardians = _monsters.Where(m => m.Scene == 1601022 && m.Name == guardian).OrderBy(m => m.Id).ToList();
        if (cliff != null && guardians.Count > 1 && cliff.Text("party_and_timer_rules").Contains("1 Cliff Guardian", StringComparison.OrdinalIgnoreCase))
        {
            foreach (MonsterOut extra in guardians.Skip(1)) _monsters.Remove(extra);
            guardians[0].Source += "; one per copy " + cliff.Cite();
        }
        // 5F: Catalina & Peter Hoiin + one Hound.
        string hound = _client.Name("IDNAME_FightNpc04086") ?? "";
        List<MonsterOut> hounds = _monsters.Where(m => m.Scene == 1601024 && m.Name == hound).OrderBy(m => m.Id).ToList();
        if (hounds.Count > 1 && Floor("1601024") is { } giant)
        {
            foreach (MonsterOut extra in hounds.Skip(1)) _monsters.Remove(extra);
            MonsterOut dog = hounds[0];
            if (_monsters.FirstOrDefault(m => m.Boss == "hurricane-5f") is { } boss5) { dog.X = R2(boss5.X + 3f); dog.Z = R2(boss5.Z + 2f); dog.Y = boss5.Y; }
            dog.Source += "; the bosses' Hound (one) " + giant.Cite();
        }
        _r070Conflicts.Add("Hurricane 5F: Hilton Lace is an open-sea Sardinia boss (research secC #5 [high]); the server still places him on the Giant Ship for journal 696 (ContentFixes), the floor's own bosses are Catalina and Peter Hoiin + Hound");
        _r070Conflicts.Add("Mayan floors: research names 1602101-1602104 the overland Rain Forest chain and 1602105-1602108 the instance; the 0.70 install has no 1602105-1602108 scene, its Mayan floors are 1602101-1602104 (CJ602101-104) [client], which the server keeps");

        // Pyramid 2F: the 0.70 changelog doubled the boss equipment drop rate.
        if (Research070Tables.Find(r.Patches, "change_summary", "Pyramid") is { } patch)
        {
            foreach (MonsterOut boss in _monsters.Where(m => m.Scene == 1032022 && (m.Name.Contains("Pharaoh", StringComparison.OrdinalIgnoreCase) || m.Name == "Anubis")).ToList())
            {
                if (boss.Loot is not { Length: > 0 } table || !_lootTables.TryGetValue(table, out List<LootOut>? drops)) continue;
                string doubled = table + "-x2";
                _lootTables[doubled] = drops.Select(d => new LootOut { Item = d.Item, Amount = d.Amount, ChancePercent = Math.Min(100, d.ChancePercent * 2) }).ToList();
                boss.Loot = doubled;
                boss.Source += "; equipment drop rate x2 " + patch.Cite();
            }
            if (Spot("1032022") is { } pyramidSpot && _scenes.TryGetValue(1032022, out SceneInfo? pyramid) && pyramid.Surface != null)
            {
                Match at = Regex.Match(pyramidSpot.Text("minimap_x_z_or_sea_coords"), @"\((-?\d+),\s*(-?\d+)\)");
                if (at.Success && _monsters.Where(m => m.Scene == 1032022).OrderByDescending(m => m.Level).FirstOrDefault() is { } top)
                {
                    float x = float.Parse(at.Groups[1].Value, CultureInfo.InvariantCulture), z = float.Parse(at.Groups[2].Value, CultureInfo.InvariantCulture);
                    if ((pyramid.Surface.HeightAt(x, z) is float y ? new Vector3(x, y, z) : pyramid.Surface.Snap(x, z, 30f)) is Vector3 g)
                        foreach (MonsterOut boss in _monsters.Where(m => m.Scene == 1032022 && Math.Abs(m.X - top.X) < 0.01f && Math.Abs(m.Z - top.Z) < 0.01f).ToList())
                        {
                            boss.X = R2(g.X); boss.Y = R2(g.Y + 0.05f); boss.Z = R2(g.Z);
                            boss.Source += "; position: documented minimap spot (" + x + ", " + z + ") " + pyramidSpot.Cite();
                        }
                }
            }
        }
        // The Cave of Flames: the Hydra on the central platform (FightNpc04339) [research high: who and where; stats server].
        if (_scenes.TryGetValue(1602303, out SceneInfo? flames) && flames.Surface != null && _client.Name("FightNpc04339") is { } hydra
            && Floor("1602303") is { } flameRow && _monsters.All(m => !(m.Scene == 1602303 && m.Name == hydra)))
        {
            Vector3 c = flames.Surface.Snap(flames.Surface.Center().X, flames.Surface.Center().Z, 60f) ?? flames.Surface.Center();
            var (hp, attack, defence, hit, dodge, gold, goldMax) = Stats070(120, 2);
            _monsters.Add(new MonsterOut
            {
                Id = _monsters.Max(m => m.Id) + 1, Scene = 1602303, Model = 3300007, Name = hydra, Level = 120, Hp = hp, Tier = 2, Attack = attack, Defence = defence,
                Hit = hit, Dodge = dodge, Aggressive = true, Gold = gold, GoldMax = goldMax, Loot = "hydra", Boss = "flames-hydra",
                X = R2(c.X), Y = R2(c.Y + 0.05f), Z = R2(c.Z),
                Source = "0.70 namelist FightNpc04339 '" + hydra + "' " + flameRow.Cite() + "; on the central platform (walk patch centre) [medium]; model 3300007 (serpent) [low]; level 120 and stats [server]; " + LandHpFit.Family070Note(2),
            });
            if (_client.Name("Belief000026") != null)
            {
                EnsureItem("Belief000026", 190101, 50000, "Task", 13, 1, "0.70 namelist Belief000026 (Hydra drop) " + flameRow.Cite());
                _lootTables["hydra"] = new List<LootOut> { new() { Item = "Belief000026", Amount = 1, ChancePercent = 100 } };
            }
        }
        _notes.Add("0.70 research: " + _r070Bosses.Count + " instance bosses, " + _monsters.Count(m => m.SummonedBy != null) + " dormant summons");
    }

    /// <summary>Ticket and key prices (section C) and the Cornerstone (section D); the article must exist already.</summary>
    private void ApplyResearch070Items()
    {
        if (_r070 is not { Present: true } r) return;
        void Price(string key, long price, string source)
        {
            if (price <= 0 || _client.Name(key) == null) return;
            EnsureItem(key, 190101, (int)Math.Min(int.MaxValue, price), "Task", 13, 1, source);
            if (_goods.TryGetValue(key, out GoodsOut? goods))
            {
                goods.Price = (int)Math.Min(int.MaxValue, price);
                _goodsSources[key] = source;
            }
            else _r070Conflicts.Add(key + ": hand-made price kept; research gives " + price + " (" + source + ")");
        }
        if (r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1601002") is { } beach)
            Price("Prop00017", Regex.Match(beach.Text("entry_requirements_and_tickets"), @"later\s+([\d.]+)M") is { Success: true } m ? (long)(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 1_000_000) : 7_500_000, "Swamp map: 12,500,000 in Jan 2008, later 7,500,000 (the later price) " + beach.Cite());
        if (r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1602105") is { } maya)
            Price("Prop00251", 17_500_000, "Crystal Stone: 35,000,000 halved to 17,500,000 in Sep 2009 v0.70 " + maya.Cite());
        if (Research070Tables.Find(r.Instances, "entry_requirements_and_tickets", "Prop00254") is { } tomb)
            Price("Prop00254", Number(tomb.Text("entry_requirements_and_tickets"), @"\(([\d,]+)\s*silver") ?? 2_000_000, "Royal Tomb Admission " + tomb.Cite());
        // Who sells the tickets, the Grave key exchange (3F) and the five 6F chests (section C).
        void Sells(int npcId, string key, string source)
        {
            if (npcId == 0 || _client.Name(key) == null || _npcs.FirstOrDefault(n => n.Id == npcId) is not { } npc) return;
            npc.Shop ??= new SortedDictionary<int, List<string>>();
            if (!npc.Shop.TryGetValue(17, out List<string>? stock)) npc.Shop[17] = stock = new List<string>();
            if (!stock.Contains(key)) stock.Add(key);
            (npc.ShopSources ??= new Dictionary<string, string>())["Stock"] = source;
            if (npc.Options.All(o => o.Action != "Trade")) npc.Options.Insert(0, new OptionOut { Action = "Trade", Text = "Buy" });
        }
        if (r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1601002") is { } swamp)
            Sells(_npcs.FirstOrDefault(n => n.Scene == 1601002 && n.Source.Contains("npc51002", StringComparison.Ordinal))?.Id ?? 0, "Prop00017",
                "Tasks.ini [-87] 'his sailor sells the swamp map' [high]; price " + swamp.Cite());
        if (r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1602105") is { } crystal && _scenes.ContainsKey(1603003))
            Sells(Npc070(1603003, null, "Mayan Guide", "maya", "fandom 'Mayan Instance' (the map is bought from an NPC in Salinas) [high]; Crystal Stone ticket " + crystal.Cite() + "; name [server]",
                "The temple of the Maya opens only to those who carry a Crystal Stone.", quests: false), "Prop00251", "Crystal Stone ticket " + crystal.Cite());
        // Juice beside the Imperial Mausoleum portal sells its ticket (research row: "Ticket: Prop00254 Royal Tomb Admission
        // (2,000,000 silver from NPC Juice near Beijing)"; fandom 'Imperial Tomb Instance': "a map which can be bought from
        // Juice the NPC for 2 Million Silver"); instances.json makes the portal take it.
        if (Research070Tables.Find(r.Instances, "entry_requirements_and_tickets", "Prop00254") is { } tombTicket)
            Sells(_npcs.FirstOrDefault(n => n.Scene == 1058999 && n.Name == "Juice")?.Id ?? 0, "Prop00254",
                "Royal Tomb Admission ticket: research secC_instances_hurricane_mayan_070 (\"" + tombTicket.Text("entry_requirements_and_tickets") + "\") [high]; fandom 'Imperial Tomb Instance' (bought from Juice) [BBO era]");
        if (r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1601022") is { } cliffRow)
            Npc070(1601022, "npc60104", NameOf("npc60104"), "hurricane", "0.70 namelist npc60104 on floor 3 [medium]; 4 hearts for a Key to grave " + cliffRow.Cite(), "",
                new[] { 606 }, new[] { "Exchange 4 Guardian's Hearts for a Key to grave" });
        if (r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1601025") is { } vaultRow && _scenes.TryGetValue(1601025, out SceneInfo? vault) && vault.Surface != null)
        {
            Vector3 centre = vault.Surface.Snap(vault.Surface.Center().X, vault.Surface.Center().Z, 40f) ?? vault.Surface.Center();
            for (int i = 0; i < 5; i++)
            {
                string name = i == 0 ? "Treasure Chest (entrance)" : "Treasure Chest " + i;
                int id = Npc070(1601025, null, name, "hurricane", "research: 5 chests on 6F, the entrance one free with a second key " + vaultRow.Cite() + "; positions (entrance near the arrival, four on the central platform) and model [low]",
                    i == 0 ? "An old chest stands by the entrance." : "A heavy chest on the platform, locked.", new[] { 607 }, new[] { "Open the chest" }, quests: false);
                if (i > 0 && _npcs.FirstOrDefault(n => n.Id == id) is { } chest)
                {
                    double angle = i * Math.PI / 2;
                    float cx = centre.X + 3f * (float)Math.Cos(angle), cz = centre.Z + 3f * (float)Math.Sin(angle);
                    Vector3 at = vault.Surface.HeightAt(cx, cz) is float cy ? new Vector3(cx, cy, cz) : vault.Surface.Snap(cx, cz, 6f) ?? centre;
                    chest.X = R2(at.X); chest.Y = R2(at.Y); chest.Z = R2(at.Z);
                }
            }
            var chestLoot = new List<LootOut>();
            foreach ((string key, int amount, int chance) in new[] { ("DJ007069", 3, 100), ("DJ006613", 1, 50), ("DJ006614", 1, 30), ("DJ006615", 1, 20) })
                if (_client.Name(key) != null) chestLoot.Add(new LootOut { Item = key, Amount = amount, ChancePercent = chance });
            if (chestLoot.Count > 0) _lootTables["hurricane-6f-chest"] = chestLoot;
        }
        // Level 12 colony materials that raise the development indices (section D); namelist names [client], photo/price [server].
        if (r.Colonies.ElementAtOrDefault(2) is { } indexRow)
            foreach (string key in new[] { "CJ002243", "CJ002247", "IDName_CJ002193", "CJ002248", "CJ002252", "CJ001372", "CJ002253", "CJ002258" })
                if (_client.Name(key) != null) EnsureItem(key, 190101, 20000, "Material", 13, 12, "0.70 namelist " + key + " '" + _client.Name(key) + "' (level 12 colony material for the development indices) " + indexRow.Cite() + "; photo, price [server]");
        if (r.Colonies.FirstOrDefault() is { } found)
            Price("propDJ3150", Number(found.Text("requirements_and_costs"), @"\(([\d,]+)\s*silver") ?? 0, "Cornerstone (colony founding) " + found.Cite());
    }

    /// <summary>Buff durations the client text states ("Lasts 30 sec.", "in 25 second") that the parser left at the default.</summary>
    private void ApplyResearch070Buff(BuffOut buff)
    {
        LoadResearch070();
        if (_r070 is not { Present: true } r || !buff.SecondsSource.StartsWith("default", StringComparison.Ordinal)) return;
        ResearchRow? row = r.Buffs.FirstOrDefault(x => x.Text("buff_id") == buff.Key);
        if (row == null) return;
        string duration = row.Text("parsed_duration").Split(';')[0].Trim();
        Match m = Regex.Match(duration, @"^(\d+)\s*(sec|second|seconds|min|mins|minute|minutes|hour|hours)\b", RegexOptions.IgnoreCase);
        if (!m.Success) return;
        string tip = row.Text("english_tooltip");
        // "every 3 seconds" / "per 2 seconds" are tick intervals, not durations.
        if (Regex.IsMatch(tip, @"(every|per)\s+" + m.Groups[1].Value + @"\s*" + m.Groups[2].Value, RegexOptions.IgnoreCase)) return;
        int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        string unit = m.Groups[2].Value.ToLowerInvariant();
        buff.Seconds = unit.StartsWith("h", StringComparison.Ordinal) ? n * 3600 : unit.StartsWith("m", StringComparison.Ordinal) ? n * 60 : n;
        buff.SecondsSource = "research " + row.Cite();
    }

    // ---------------------------------------------------------------- research070.json

    private static List<int> Schedule(string text)
    {
        // "+1 at Lv 3, 6, 9, 12, 15 (5 pts); then ... (36, 42, ..., 120 = 15 pts)" -> 3,6,9,12,15,36,42,...,120
        var levels = new SortedSet<int>();
        foreach (string part in text.Split(';'))
        {
            Match run = Regex.Match(part, @"\((\d+),\s*(\d+),\s*\.\.\.,\s*(\d+)\s*=");
            if (run.Success)
            {
                int a = int.Parse(run.Groups[1].Value), b = int.Parse(run.Groups[2].Value), c = int.Parse(run.Groups[3].Value);
                for (int l = a; l <= c && b > a; l += b - a) levels.Add(l);
                continue;
            }
            Match list = Regex.Match(part, @"Lv\s+([\d,\s]+)");
            if (list.Success)
                foreach (string n in list.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (int.TryParse(n, out int l)) levels.Add(l);
        }
        return levels.ToList();
    }

    private static readonly string[] Weekdays = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };

    private void WriteResearch070(Func<string, string> Out)
    {
        LoadResearch070();
        if (_r070 is not { Present: true } r) return;

        // B) professions and route points
        var professions = new List<R070Profession>();
        foreach (ResearchRow row in r.Professions)
        {
            var p = new R070Profession
            {
                Id = row.Int("profession_id") ?? 0, Name = row.Text("english_name_070"), Window = row.Text("client_xml_code").Split(' ')[0],
                Land = Schedule(row.Text("land_points_schedule")), Sea = Schedule(row.Text("sea_points_schedule")), Make = Schedule(row.Text("make_points_schedule")),
                HpPerLevel = Int(Number(row.Text("stat_bonus_per_prof_lv"), @"\+(\d+)\s*Max HP"), 0), SpPerLevel = Int(Number(row.Text("stat_bonus_per_prof_lv"), @"\+(\d+)\s*Max SP"), 0),
                FreeResetLevels = Regex.Match(row.Text("selection_and_reset_rules"), @"\(Lv\s*([\d,\s]+)\)") is { Success: true } reset
                    ? reset.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList() : new List<int>(),
                Source = row.Cite(),
            };
            foreach ((string pool, List<int> got, string column) in new[] { ("Land", p.Land, "land_points_total_lv120"), ("Sea", p.Sea, "sea_points_total_lv120"), ("Make", p.Make, "make_points_total_lv120") })
                if (row.Int(column) is int total && total != got.Count) _notes.Add($"research profession {p.Id} {pool}: schedule gives {got.Count} points, table total {total}");
            professions.Add(p);
        }
        // The free reset milestones are one rule for every profession (only row 1 spells them out).
        List<int> resets = professions.Select(p => p.FreeResetLevels).FirstOrDefault(l => l.Count > 0) ?? new List<int>();
        foreach (R070Profession p in professions.Where(p => p.FreeResetLevels.Count == 0)) p.FreeResetLevels = resets.ToList();

        // B) work stunt trees (cross-check of the client's own tooltips)
        var stunts = new List<R070Stunt>();
        foreach (ResearchRow row in r.Stunts.Where(x => x.Text("base_key").Length > 0))
        {
            string all = row.Text("prerequisite_and_point_gate") + " ; " + row.Text("sp_cost_and_cooldown") + " ; " + row.Text("effects_by_level");
            string key = row.Text("base_key");
            if (stunts.Any(s => s.Key == key)) continue;
            int cooldown = Int(Number(all, @"cooldown\s*:?\s*(\d+)\s*sec"), 0);
            if (cooldown == 0) cooldown = Int(Number(all, @"cooldown\s*:?\s*(\d+)\s*min"), 0) * 60;
            int duration = Int(Number(all, @"duration\s*:?\s*(\d+)\s*sec"), 0);
            if (duration == 0) duration = Int(Number(all, @"duration\s*:?\s*(\d+)\s*min"), 0) * 60;
            stunts.Add(new R070Stunt
            {
                Key = key, Name = row.Text("skill_name"), Profession = row.Text("profession_scope"),
                MaxLevel = Int(Number(all, @"Highest\s+level\s*:\s*(\d+)"), 0), SpCost = Int(Number(all, @"SP\s+cost\s*:?\s*(\d+)"), 0),
                CooldownSeconds = cooldown, DurationSeconds = duration, Source = row.Cite(),
            });
        }

        // D) colony talents: the 32 items of the four dlg*DevRoute windows, true max levels and prerequisites.
        string[][] items =
        {
            new[] { "DevPaper", "AdvRandD", "Pistol", "Axe", "Sword", "Glaive", "Helmet", "Leder", "Armor", "LederHut", "Garment", "Chapeau" },
            new[] { "TradeOpen", "GoodSupply", "TaxDes", "Profit", "CommIncorp" },
            new[] { "Ore", "Timber", "Fishing", "Crop" },
            new[] { "Artillery", "ArtiExpert", "FlagShip", "GunShip", "MerchantShip", "YachtShip", "Navy", "ShipHorn", "ShipHook", "ShipSymbol", "ShipArmor" },
        };
        var talents = new List<R070Talent>();
        static string NodeName(string text) => Regex.Replace(text, @"\s*\(Limit\s*\d+\)\s*$", "").Trim();
        foreach (ResearchRow row in r.Talents)
        {
            string key = row.Text("suspend_key");
            int route = key.StartsWith("Industry", StringComparison.Ordinal) ? 0 : key.StartsWith("Trade", StringComparison.Ordinal) ? 1 : key.StartsWith("Gather", StringComparison.Ordinal) ? 2 : key.StartsWith("Military", StringComparison.Ordinal) ? 3 : -1;
            string item = key.Contains('-') ? key[(key.IndexOf('-') + 1)..] : "";
            if (route < 0 || !items[route].Contains(item)) { _notes.Add("research colony talent " + key + ": no route item"); continue; }
            var t = new R070Talent { Route = route, Item = item, Name = NodeName(row.Text("node_name")), Max = row.Int("true_max_level") ?? 1, Effect = row.Text("effects_description"), Source = row.Cite() };
            Match need = Regex.Match(row.Text("index_and_prereq_requirements"), @"required\s*:\s*([^,)]+),\s*Required\s+points\s*:\s*(\d+)", RegexOptions.IgnoreCase);
            if (need.Success && !need.Groups[1].Value.Trim().Equals("Null", StringComparison.OrdinalIgnoreCase))
            {
                t.Requires = need.Groups[1].Value.Trim();
                t.RequiresLevel = int.Parse(need.Groups[2].Value);
            }
            talents.Add(t);
        }
        foreach (R070Talent t in talents.Where(t => t.Requires.Length > 0))
        {
            R070Talent? on = talents.FirstOrDefault(o => o.Name.Equals(t.Requires, StringComparison.OrdinalIgnoreCase));
            if (on == null) { _notes.Add("research colony talent " + t.Item + ": prerequisite '" + t.Requires + "' unknown"); t.Requires = ""; continue; }
            t.Requires = on.Route + ":" + on.Item;
        }
        talents = talents.OrderBy(t => t.Route).ThenBy(t => Array.IndexOf(items[t.Route], t.Item)).ToList();

        ResearchRow? found = r.Colonies.ElementAtOrDefault(0), indices = r.Colonies.ElementAtOrDefault(2), levels = r.Colonies.ElementAtOrDefault(3), tax = r.Colonies.ElementAtOrDefault(4), siege = r.Colonies.ElementAtOrDefault(5);
        int guildLevel = Int(Number(found?.Text("requirements_and_costs") ?? "", @"Guild Level\s*>=\s*(\d+)"), 0);
        _r070Conflicts.Add($"Colony founding guild level: research {guildLevel} (some regions 3) vs IGG 'City-Building System' (Apr 2008) 5 [high], kept 5 (colonies.json)");
        var colony = new
        {
            FoundingDeadlineHours = Int(Number(found?.Text("timers_and_upkeep") ?? "", @"within\s+(\d+)\s+hours"), 48),
            UnpaidHours = Int(Number(levels?.Text("timers_and_upkeep") ?? "", @"for\s+(\d+)\s+consecutive hours"), 48),
            HourlyUpkeepPerLevel = 5000,
            IndexPerLevel = Int(Number(levels?.Text("requirements_and_costs") ?? "", @"\((\d+)\*Lv"), 100),
            IndexMax = 1000,
            CornerstonePrice = Number(found?.Text("requirements_and_costs") ?? "", @"\(([\d,]+)\s*silver") ?? 0,
            TaxDecreasePercent = Regex.Matches(tax?.Text("mechanics_and_effects") ?? "", @"(\d+)%").Select(m => int.Parse(m.Groups[1].Value)).Take(2).ToList(),
            IndexMaterials = new Dictionary<string, List<string>>
            {
                ["Military"] = new() { "CJ002243", "CJ002247", "IDName_CJ002193" },
                ["Industry"] = new() { "CJ002248", "CJ002252", "CJ001372" },
                ["Collection"] = new() { "CJ002253", "CJ002258" },
            },
            IndexPerMaterial = 1,
            SiegeMinutes = siege != null && siege.Text("timers_and_upkeep").Contains("2 hours", StringComparison.OrdinalIgnoreCase) ? 120 : 30,
            Sites = 33,
            Source = string.Join("; ", new[] { found, indices, levels, tax, siege }.Where(x => x != null).Select(x => x!.Cite()))
                + "; hourly upkeep 5,000 x level and 1 index point per delivered material, the material keys (namelist Truesilver/Titaniumgold Ore, Cold Iron; Norland/Dutch Angle Timber, Argentwood) [server]",
        };

        // F) systems
        ResearchRow? fleetRow = r.Systems.ElementAtOrDefault(0), oslo = r.Systems.ElementAtOrDefault(1), auction = r.Systems.ElementAtOrDefault(3), bar = r.Systems.ElementAtOrDefault(4),
            outfits = r.Systems.ElementAtOrDefault(5), lists = r.Systems.ElementAtOrDefault(6), buffRule = r.Systems.ElementAtOrDefault(7);
        string fleetText = fleetRow?.Text("rules_quotas_and_numbers") + " " + fleetRow?.Text("rewards_fees_and_edge_cases");
        var fleets = new
        {
            CreateFee = Number(fleetText, @"for\s+([\d,]+)\s+silver") ?? 100_000,
            MaxMembers = Int(Number(fleetText, @"Max\s+(\d+)\s+members"), 20),
            MaxPerGuild = Int(Number(fleetText, @"max\s+(\d+)\s+fleets"), 10),
            DailyUpkeep = Number(fleetText, @"maintenance:\s*([\d,]+)\s+silver") ?? 10_000,
            UpkeepHour = Int(Number(fleetText, @"at\s+(\d+):00"), 20),
            UnpaidDays = Int(Number(fleetText, @"for\s+(\d+)\s+consecutive days"), 3),
            Bases = Int(Number(oslo?.Text("rules_quotas_and_numbers") ?? "", @"contains\s+(\d+)"), 20),
            Source = fleetRow?.Cite() + "; " + oslo?.Cite(),
        };
        string barText = bar?.Text("rules_quotas_and_numbers") ?? "";
        var boatNames = Enumerable.Range(1, 8).Select(i => _client.Name("SHIP_NAME_" + i) ?? "").ToList();
        // A client without the names (beta 1.21) takes the research's list.
        if (boatNames.All(n => n.Length == 0))
            boatNames = Regex.Match(barText, @"SHIP_NAME_1\.\.8`?:\s*([^)]+)\)").Groups[1].Value.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).Take(8).ToList();
        _r070Conflicts.Add("Boat race lanes: the research lists " + Regex.Match(barText, @"SHIP_NAME_1\.\.8`?:\s*([^)]+)\)").Groups[1].Value + "; the 0.70 namelist SHIP_NAME_1..8 reads " + string.Join(", ", boatNames) + " [client], which the server uses");
        var sailorBar = new
        {
            QuizMinLevel = Int(Number(barText, @"Level\s*>=\s*(\d+)"), 20),
            ResearchBoatNames = Regex.Match(barText, @"SHIP_NAME_1\.\.8`?:\s*([^)]+)\)").Groups[1].Value,
            BoatNames = boatNames,
            StakeStep = 20,
            StakeMax = Int(Number(barText, @"180,\s*(\d+)\s*tokens"), 200),
            Source = bar?.Cite() + "; boat names: 0.70 namelist SHIP_NAME_1..8 [client high]",
        };
        var market = new
        {
            StallSilverCap = Number(auction?.Text("rules_quotas_and_numbers") ?? "", @"cap\s*=\s*([\d,]+)") ?? 2_100_000_000,
            PointConsignmentCap = Int(Number(auction?.Text("rules_quotas_and_numbers") ?? "", @"capped at\s+(\d+)\s+points"), 750),
            ConsignmentRemovedInChina = true,
            Source = auction?.Cite() + "; the English 0.70 client still ships dlgLeaveExchange: the server keeps its auction house",
        };
        if (outfits != null && Number(outfits.Text("rules_quotas_and_numbers"), @"up to\s+(\d+)") is long suits && suits != 3)
            _r070Conflicts.Add($"One-key outfits: research {suits} presets ({outfits.Cite()}) vs the 0.70 dlgChangeArm.xml, which has three buttons (btnFirst/btnSecond/btnThird) [client]: kept 3");
        var rankings = new
        {
            Categories = new List<string> { "Personal Wealth", "Land Combat", "Sea Combat", "Adventure/Discovery", "Production", "Guild Strength", "Colony Prosperity" },
            RefreshHour = Int(Number(lists?.Text("rules_quotas_and_numbers") ?? "", @"at\s+(\d+):00"), 0),
            Source = lists?.Cite() ?? "",
        };
        var buffRules = new
        {
            SameLineReplacesWeaker = buffRule?.Text("rules_quotas_and_numbers").Contains("overwrite weaker", StringComparison.OrdinalIgnoreCase) ?? false,
            Source = buffRule?.Cite() ?? "",
        };

        // E) arenas
        ResearchRow? roman = r.Arenas.ElementAtOrDefault(0), glory = r.Arenas.ElementAtOrDefault(1), honor = r.Arenas.ElementAtOrDefault(2);
        string honorAll = string.Join(" ", new[] { "schedule_and_entry_cost", "match_rules_and_timers", "scoring_brackets_and_tiebreakers" }.Select(c => honor?.Text(c) ?? ""));
        (int Day, int Hour) When(string text, string kind)
        {
            Match m = Regex.Match(text, kind + @"[^:]*:\s*(\w+day)\s+(\d+):00", RegexOptions.IgnoreCase);
            return m.Success ? (Array.FindIndex(Weekdays, d => d.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)), int.Parse(m.Groups[2].Value)) : (-1, -1);
        }
        var land = When(honorAll, "Land Battle");
        var sea = When(honorAll, "Sea Battle");
        var arenas = new
        {
            Honor = new
            {
                MinLevel = Int(Number(honorAll, @"Profession Level\s*>=\s*(\d+)"), 100),
                Fee = Number(honorAll, @"\+\s*([\d,]+)\s+silver") ?? 5_000_000,
                LandDay = land.Day, LandHour = land.Hour, SeaDay = sea.Day, SeaHour = sea.Hour,
                Rounds = honorAll.Contains("Best-of-3", StringComparison.OrdinalIgnoreCase) ? 3 : 1,
                PrepSeconds = Int(Number(honorAll, @"(\d+)\s+seconds invisible"), 60),
                RoundSeconds = Int(Number(honorAll, @"\((\d+)s\)\s*combat"), 300),
                TimeoutByDamage = honorAll.Contains("HIGHEST TOTAL DAMAGE", StringComparison.OrdinalIgnoreCase),
                PetsOnLand = honorAll.Contains("Pets ARE allowed", StringComparison.OrdinalIgnoreCase),
                Source = honor?.Cite() ?? "",
            },
            Roman = new
            {
                Days = new List<int> { 5, 6, 0 },
                StartHour = Int(Number(roman?.Text("schedule_and_entry_cost") ?? "", @"(\d+):00-"), 20),
                EndHour = Int(Number(roman?.Text("schedule_and_entry_cost") ?? "", @"-(\d+):00"), 22),
                Title = Regex.Match(roman?.Text("rewards_and_titles") ?? "", "'([^']+)'").Groups[1].Value,
                TieBreak = "lower sum of the six land fighting skills",
                Source = roman?.Cite() ?? "",
            },
            Glory = new
            {
                TeamSizes = new List<int> { 1, 2, 5 },
                LosePoints = (glory?.Text("scoring_brackets_and_tiebreakers").Contains("deducts 0", StringComparison.OrdinalIgnoreCase) ?? false) ? 0 : 1,
                Bracket = Int(Number(glory?.Text("match_rules_and_timers") ?? "", @"Top\s+(\d+)"), 16),
                Source = glory?.Cite() ?? "",
            },
        };

        // C) instances
        var instances = new List<R070Instance>();
        if (r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1601002") is { } hurricane)
            instances.Add(new R070Instance { Key = "hurricane", EntryItem = "Prop00017", EntryPrice = 7_500_000, EliteItem = "Prop00252", TeamMax = Int(Number(hurricane.Text("party_and_timer_rules"), @"up to\s+(\d+)\s+players"), 5), Source = hurricane.Cite() });
        if (r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1602105") is { } mayaRow)
            instances.Add(new R070Instance { Key = "maya", EntryItem = "Prop00251", EntryPrice = 17_500_000, EliteItem = "Prop00253", TeamMax = Int(Number(mayaRow.Text("party_and_timer_rules"), @"(\d+)-player"), 5), Source = mayaRow.Cite() });
        ResearchRow? cliffRow = r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1601022"), vault = r.Instances.FirstOrDefault(x => x.Text("scene_id") == "1601025");
        var keys = new
        {
            HeartItem = "propDJ3133", HeartsPerKey = Int(Number(cliffRow?.Text("party_and_timer_rules") ?? "", @"requires\s+(\d+)\s+Guardian Hearts"), 4), KeyItem = "Prop00018",
            ChestScene = 1601025, ChestKey = "Prop00021", Chests = Int(Number(vault?.Text("party_and_timer_rules") ?? "", @"(\d+)\s+chests total"), 5), ChestFailPercent = 25,
            Source = cliffRow?.Cite() + "; " + vault?.Cite() + "; failure chance 25 % [server]",
        };

        // A) patch deltas
        ResearchRow? p070 = r.Patches.FirstOrDefault(x => x.Text("patch_version") == "0.70"), p030 = r.Patches.FirstOrDefault(x => x.Text("patch_version") == "0.30");
        var patches = new
        {
            SkillCap = Int(Number(p030?.Text("key_numbers_and_rules") ?? "", @"from\s+\d+\s+to\s+(\d+)"), 120),
            CannonHitCap = Int(Number(p070?.Text("key_numbers_and_rules") ?? "", @"Accuracy cap raised to\s+(\d+)"), 250),
            PyramidBossDropMultiplier = 2,
            MayanTicketPrice = 17_500_000,
            Source = p030?.Cite() + "; " + p070?.Cite(),
            Rows = r.Patches.Select(x => new { Version = x.Text("patch_version"), Date = x.Text("release_date"), Title = x.Text("region_and_title"), Summary = x.Text("change_summary"), Numbers = x.Text("key_numbers_and_rules"), Source = x.Cite() }).ToList(),
        };

        // G) New World, ships, creatures, weapons
        var ports = r.NewWorld.Where(x => x.Text("content_type") == "New World Port").Select(x =>
        {
            Match c = Regex.Match(x.Text("coordinates_or_scene"), @"\((-?[\d.]+),\s*(-?[\d.]+)\)");
            return new R070Port
            {
                Name = Regex.Replace(x.Text("name"), @"\s*\(.*$", ""), X = c.Success ? float.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture) : 0, Z = c.Success ? float.Parse(c.Groups[2].Value, CultureInfo.InvariantCulture) : 0,
                Goods = x.Text("stats_goods_or_requirements"), Source = x.Cite(),
            };
        }).ToList();
        var ships = r.NewWorld.Where(x => x.Text("content_type") == "New Ship / Hull").Select(x =>
        {
            string stats = x.Text("stats_goods_or_requirements");
            return new R070Ship
            {
                Model = Int(Number(x.Text("id_or_code"), @"^(\d{7})"), 0), Code = Regex.Match(x.Text("id_or_code"), @"CM\d{4}").Value, Name = x.Text("name"),
                Tier = Int(Number(stats, @"Lv\s+(\d+)"), 0) is int tier && tier <= 12 ? tier : 0, Crew = Int(Number(stats, @"(\d+)\s+max crew"), 0), Cannons = Int(Number(stats, @"(\d+)\s+cannons"), 0),
                SkillLevel = Int(Number(stats, @"Voyage\s+(\d+)"), 0), Where = x.Text("shops_shipyards_drops_or_quests"), Source = x.Cite(),
            };
        }).ToList();
        var creatures = r.NewWorld.Where(x => x.Text("content_type").StartsWith("New Creature", StringComparison.Ordinal) || x.Text("content_type") == "New World Overland Chain")
            .Select(x => new { Name = x.Text("name"), Where = x.Text("coordinates_or_scene"), What = x.Text("stats_goods_or_requirements"), Drops = x.Text("shops_shipyards_drops_or_quests"), Source = x.Cite() }).ToList();
        var weapons = r.Weapons.Where(x => x.Text("item_or_obj_id").StartsWith("ZB005", StringComparison.Ordinal) || x.Text("item_or_obj_id").StartsWith("ZZB005", StringComparison.Ordinal))
            .Select(x => new { Key = x.Text("item_or_obj_id"), Name = x.Text("english_name"), Skill = x.Text("weapon_skill_and_effects"), Source = x.Cite() }).ToList();
        _r070Conflicts.Add("New World shipyards rebuild the level 11-12 hulls 2011061-2011068 (research secG [high]): generated shipyards.json sells and rebuilds tiers 11-12 there (Generator.Ships070); colony shipyards do not (no colony shipyard NPC)");

        // H) events
        var months = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase)
        {
            ["Fishing"] = Enumerable.Range(1, 12).ToList(), ["Valentine"] = new() { 2 }, ["Mooncake"] = new() { 9, 10 }, ["Round-the-Island"] = Enumerable.Range(1, 12).ToList(),
            ["Christmas"] = new() { 12 }, ["May Day"] = new() { 5 }, ["Olympics"] = new() { 8 },
        };
        var events = r.Events.Select(x => new R070Event
        {
            Name = x.Text("event_name"), When = x.Text("dates_and_versions"), Where = x.Text("npcs_and_locations"), Steps = x.Text("steps_and_mechanics"),
            Items = x.Text("items_and_materials"), Rewards = x.Text("rewards"), Source = x.Cite(),
            Months = months.FirstOrDefault(kv => x.Text("event_name").Contains(kv.Key, StringComparison.OrdinalIgnoreCase)).Value ?? new List<int>(),
        }).ToList();

        // I) spawn rows (applied in ApplyResearch070Monsters; listed for docs/spawns.md)
        var spawns = r.Spawns.Select(x => new { Scene = x.Text("scene_id"), Zone = x.Text("scene_or_zone"), Monster = x.Text("monster_or_boss_name"), Spot = x.Text("minimap_x_z_or_sea_coords"),
            Pack = x.Text("level_and_pack_size"), Respawn = x.Text("respawn_and_landmarks").Length > 300 ? x.Text("respawn_and_landmarks")[..300] + "..." : x.Text("respawn_and_landmarks"), Source = x.Cite() }).ToList();

        Json.Write(Out("research070.json"), new
        {
            Header = Header("data/game/research-070/*.json (research_070 tables: rows with source_url, version, confidence, notes)", "RESEARCH_REPORT_070.md", "0.70 namelist (SHIP_NAME_1..8, item and monster keys)"),
            Tables = r.Counts().ToDictionary(t => t.Table, t => t.Rows),
            Professions = professions,
            Stunts = stunts,
            ColonyTalents = talents,
            Colony = colony,
            Fleets = fleets,
            SailorBar = sailorBar,
            Market = market,
            Rankings = rankings,
            Buffs = buffRules,
            Arenas = arenas,
            Instances = instances,
            Keys = keys,
            Bosses = _r070Bosses,
            Patches = patches,
            NewWorldPorts = ports,
            Ships = ships,
            Creatures = creatures,
            Weapons = weapons,
            Events = events,
            Spawns = spawns,
            Conflicts = _r070Conflicts,
            World = WorldReport(),
            WorldV3 = V3Report(),
            WorldV4 = V4Report(),
            WorldV5 = V5Report(),
            WorldV6 = V6Report(),
            WorldV7 = V7Report(),
            RuForum = RuReport(),
            ForumsEn = ForumsEnReport(),
            Sfvc = SfvcReport(),
            Web = WebReport(),
            IggSite = IggSiteReport(),
            IggForum = IggForumReport(),
            Woniu = WoniuReport(),
            VcWiki = VcWikiReport(),
            Bbo = BboReport(),
            BboLive = BboLiveReport(),
            BboSurvey = BboSurveyReport(),
            BboSpawns = BboSpawnsReport(),
            Refit = RefitReport(),
        });
        _notes.Add($"0.70 research: {professions.Count} professions, {stunts.Count} stunt trees, {talents.Count} colony talents, {_r070Bosses.Count} bosses, {events.Count} events, {_r070Conflicts.Count} conflicts");
    }
}
