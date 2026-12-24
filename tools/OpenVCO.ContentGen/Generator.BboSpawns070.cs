using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// The BBO live world survey (BBO-Atlas, BBO-FieldClient: the Bounty Bay Online 203 English server, 2026-12-19..20, read-only
/// observation of server messages) reduced by tools/research/bbo_atlas_spawns.py to five small tables in
/// data/game/research-070/bbo (docs/research/bbo-atlas-spawns.md). BBO scenes use the 0.70 scene frame unchanged (its NPCs
/// stand within a metre of our map-mark NPCs), so positions are taken as they are; every spot still goes through the walk-grid
/// checks (KeepMonstersOnGround, KeepNpcsOnOpenGround, the server's SnapToOpenGround). BBO is a later version, so:
/// <list type="bullet">
/// <item>Spawns (ApplyBboSpawns070, before the kill EXP and respawn passes): a species BBO shows in a land scene is placed in
/// BBO's regions (centre + radius of each cluster of spawn points) with BBO's concurrent count (distinct server object ids of
/// one visit; at most <see cref="BboMostPerSpecies"/>). A species of ours there keeps its own stats (its first spawn is the
/// template); a species we have elsewhere is copied in; a 0.70-named species new to us gets level-formula stats and BBO HP / 2
/// [estimate]. Bosses, treasure guardians, summoned adds and hand-made monsters are not touched. A species of ours that BBO
/// did not see stays (BBO's world changed; listed in the report).</item>
/// <item>HP (ApplyBboMonsterHp070, last): BBO HP = 2x the documented 0.70 HP (checked on every documented anchor, report
/// "Ratio"), so BBO MaxHP / 2 replaces an estimated HP; a documented 0.70 HP always stays and a difference is a conflict.</item>
/// <item>Models: a BBO model replaces ours only where ours is marked [low] and the model is in the 0.70 install.</item>
/// <item>Guards (generated/guards.json, read by the server's CityGuards): the guard posts BBO shows (one per guard of the visit
/// that saw most), with the observed facing and patrol radius; the scenes BBO surveyed are listed so the server's gate guess
/// is used only where BBO shows no guards.</item>
/// <item>NPCs (ApplyBboNpcs070, before KeepNpcsOnOpenGround): an NPC of ours whose position is a guess moves to where BBO shows
/// the same-named NPC in that scene, with BBO's facing; a sourced NPC within 5 m takes BBO's facing; the rest is reported.</item>
/// <item>Wild plants (resources.json WildPlants): every spot BBO shows of a 0.70 crop with a plant model.</item>
/// </list>
/// </summary>
public sealed partial class Generator
{
    private const string BboLiveTag = "BBO live 2026-12-19..20 (BBO-Atlas / BBO-FieldClient)";
    private const int BboMostPerSpecies = 16;

    /// <summary>Scenes whose spread of monsters is a design rule of ours: BBO's regions are not applied there.</summary>
    private static readonly Dictionary<int, string> KeepOwnSpread = new()
    {
        [1505999] = "Crete Inland: our pirate packs cover the whole island on purpose (WorldDensityTests); BBO's sit in a 257 x 128 m band",
    };
    private readonly List<object> _bboGuardPosts = new();
    private readonly SortedSet<int> _bboGuardScenes = new();
    private readonly List<object> _bboWildPlants = new();
    private readonly List<object> _bboSpawnRows = new();
    private readonly List<object> _bboHpRows = new();
    private readonly List<object> _bboNpcRows = new();
    private readonly List<string> _bboSpawnNotes = new();

    private string BboFile(string name) => Path.Combine(_gameFolder, "research-070", "bbo", name);

    private static string BboNorm(string name)
    {
        string s = Regex.Replace(name.ToLowerInvariant().Replace("armoured", "armored"), @"[^a-z0-9]+", " ").Trim();
        // "Hares" / "Hare", "Wild wolf" / "Wild Wolf", "Tomb Raider (Swordsman)" / "Tomb Raider Swordsman", "Bullfrog" / "Bull Frog",
        // "Spearman Goblin" / "Goblin Spearman", "Armored" / "Armoured": the words in order, without spaces, no plural s
        return string.Concat(s.Split(' ').Select(w => Regex.Replace(w, @"(?<=\w{3})s$", "")).OrderBy(w => w, StringComparer.Ordinal));
    }

    private bool ModelIn070(int model)
        => model > 0 && (_client.Resources.Find($"ini/objects/{model}.ini") != null || _client.Resources.Find($"MODELS/object/{model}.gm") != null);

    private static float BboF(ItemCsv.Row row, string column)
        => float.TryParse(row[column], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : float.NaN;

    private static MonsterOut CloneMonster(MonsterOut m)
    {
        MonsterOut copy = JsonSerializer.Deserialize<MonsterOut>(JsonSerializer.Serialize(m))!;
        copy.Tier = m.Tier;
        return copy;
    }

    /// <summary>Bosses, elites and pack leaders (Curated rank), summoned adds: placed by their own rules, never re-placed or copied.</summary>
    private static bool Untouchable(MonsterOut m) => !string.IsNullOrEmpty(m.SummonedBy) || !string.IsNullOrEmpty(m.Boss) || m.Tier > 0;

    // ------------------------------------------------------------------------------------------------------------ spawns

    /// <summary>Ids of the spawns ApplyBboSpawns070 added (copies and new species); the quest reward model leaves them out.</summary>
    private readonly HashSet<int> _bboSpawnCopies = new();

    private void ApplyBboSpawns070()
    {
        List<ItemCsv.Row> rows = ItemCsv.Read(BboFile("bbo_atlas_spawn_regions_070.csv"));
        if (rows.Count == 0) { _notes.Add("BBO spawns: bbo_atlas_spawn_regions_070.csv missing; nothing placed"); return; }
        var handIds = _handMonsters.EnumerateArray().Select(m => m.GetProperty("Id").GetInt32()).ToHashSet();
        var handScenes = _handMonsters.EnumerateArray().Select(m => m.GetProperty("Scene").GetInt32()).ToHashSet();
        int nextId = _monsters.Max(m => m.Id) + 1;
        int placed = 0, added = 0, removed = 0, newSpecies = 0, models = 0, skipped = 0;
        var ranked = _monsters.Where(Untouchable).Select(m => BboNorm(m.Name)).ToHashSet();
        foreach (var group in rows.Where(r => r["class"] == "mob").GroupBy(r => (Scene: r.Int("scene") ?? 0, Key: r["key"])).OrderBy(g => g.Key.Scene).ThenBy(g => g.Key.Key, StringComparer.Ordinal))
        {
            int sceneId = group.Key.Scene;
            ItemCsv.Row first = group.First();
            string name070 = _client.Name(group.Key.Key) ?? "";
            string bboName = HiddenCells.Has(first["bbo_name"]) ? name070.Length > 0 ? name070 : group.Key.Key : first["bbo_name"];
            var names = new HashSet<string>(new[] { BboNorm(bboName), name070.Length > 0 ? BboNorm(name070) : "" }.Where(n => n.Length > 0));
            string where = $"{sceneId} {(_scenes.TryGetValue(sceneId, out SceneInfo? si) ? si.Name : first["scene_name"])}";
            void Skip(string why) { skipped++; _bboSpawnRows.Add(new { Scene = where, Bbo = bboName, group.Key.Key, Action = "not placed", Why = why }); }
            if (!_scenes.ContainsKey(sceneId) || !IsLandScene(sceneId)) { Skip("no 0.70 land scene"); continue; }
            if (handScenes.Contains(sceneId)) { Skip("hand-made scene (data/game/monsters.json)"); continue; }
            if (KeepOwnSpread.TryGetValue(sceneId, out string? spread)) { Skip(spread); continue; }
            if (names.Any(ranked.Contains)) { Skip("ours is a boss, elite or pack leader (placed by its own rule; kept)"); continue; }
            SpawnGround? ground = GroundOf(sceneId);
            if (ground == null) { Skip("no walk grid"); continue; }

            List<MonsterOut> ours = _monsters.Where(m => m.Scene == sceneId && !handIds.Contains(m.Id) && !Untouchable(m) && names.Contains(BboNorm(m.Name))).OrderBy(m => m.Id).ToList();
            MonsterOut? template = ours.FirstOrDefault()
                ?? _monsters.Where(m => !handIds.Contains(m.Id) && !Untouchable(m) && names.Contains(BboNorm(m.Name)) && !m.Source.Contains("guardian of treasure", StringComparison.Ordinal))
                    .OrderBy(m => m.Id).FirstOrDefault();
            int bboModel = first.Int("model") ?? 0;
            string how;
            if (template == null)
            {
                int level = first.Int("bbo_level") ?? 0;
                if (name070.Length == 0) { Skip("BBO-only name (no 0.70 namelist key " + group.Key.Key + ")"); continue; }
                if (!ModelIn070(bboModel)) { Skip($"model {bboModel} not in the 0.70 install"); continue; }
                if (level <= 0) { Skip("no level in the BBO record"); continue; }
                var (hp, attack, defence, hit, dodge, gold) = Stats(level, false);
                if (first.Int("bbo_max_hp") is int bboHp && bboHp > 0)
                {
                    int half = (bboHp + 1) / 2;
                    // BBO raised some zones far past 2x (the level-20 suburbs: 17-35x the documented 0.70 HP); such a reading is no 0.70 evidence
                    if (half > hp * 3) { Skip($"BBO MaxHP {bboHp} / 2 = {half} is over 3x the level-{level} formula HP {hp}: an elite in BBO or a raised zone; not added"); continue; }
                    hp = Math.Max(1, half);
                }
                template = new MonsterOut
                {
                    Scene = sceneId, Model = bboModel, Name = name070, Level = level, Hp = hp, Attack = attack, Defence = defence, Hit = hit, Dodge = dodge,
                    Gold = gold, Aggressive = level >= 2, Flees = false,
                    Source = $"0.70 namelist {group.Key.Key} '{name070}' [high: name]; {BboLiveTag}: '{bboName}' model {bboModel} (in the 0.70 install) level {level} [bbo-live, medium]; "
                             + $"HP {hp} = BBO MaxHP {first["bbo_max_hp"]} / 2 [bbo-1.9 /2, medium]; attack, defence, hit, dodge, silver: level formula [estimate]",
                };
                how = "new species";
                newSpecies++;
            }
            else how = ours.Count > 0 ? "re-placed" : $"copied from {template.Id} ({template.Scene})";

            // model: recorded only (our picks of these looks are tested choices, e.g. the red European Crete pirates)
            if (template.Model != bboModel && bboModel > 0)
            {
                _bboSpawnNotes.Add($"{where} {bboName}: BBO shows model {bboModel}{(ModelIn070(bboModel) ? "" : " (not in 0.70)")}, ours {template.Model}");
                models++;
            }

            // regions on this scene's ground (a centre with no open ground within 25 m is off our map: dropped)
            var regions = new List<(float X, float Z, float R, int Count)>();
            foreach (ItemCsv.Row r in group.OrderBy(r => r.Int("region")))
            {
                float x = BboF(r, "x"), z = BboF(r, "z"), radius = Math.Max(4f, BboF(r, "radius"));
                if (float.IsNaN(x) || ground.Nearest(x, z, ClearanceOf(template.Model), null, 25f) == null) { _bboSpawnNotes.Add($"{where} {bboName} region {r["region"]} ({r["x"]}, {r["z"]}) has no open ground within 25 m: dropped"); continue; }
                regions.Add((x, z, radius, Math.Max(1, r.Int("count") ?? 1)));
            }
            if (regions.Count == 0) { Skip("every region off our walk grid"); continue; }
            // never fewer than ours (BBO is a later, thinner world in places; our live counts stay, e.g. the stopwatch beach crabs)
            int seen = regions.Sum(r => r.Count), target = Math.Max(ours.Count, Math.Min(seen, BboMostPerSpecies));
            // scale the region counts to the target, at least one per region while it lasts
            var counts = regions.Select(r => Math.Max(1, (int)Math.Round(r.Count * (double)target / seen))).ToList();
            while (counts.Sum() > target && counts.Max() > 1) counts[counts.IndexOf(counts.Max())]--;
            while (counts.Sum() < target) counts[counts.IndexOf(counts.Max())]++;
            int was = ours.Count;
            var list = new List<MonsterOut>(ours);
            while (list.Count < target)
            {
                MonsterOut copy = CloneMonster(template);
                copy.Id = nextId++;
                copy.Scene = sceneId;
                if (ours.Count == 0 && how.StartsWith("copied", StringComparison.Ordinal))
                    copy.Source = template.Source + $"; copy of {template.Id} ({template.Scene}) for the species BBO shows in {sceneId}";
                list.Add(copy);
                _monsters.Add(copy);
                _bboSpawnCopies.Add(copy.Id);
                added++;
            }
            foreach (MonsterOut extra in list.Skip(target).ToList())
            {
                _monsters.Remove(extra);
                list.Remove(extra);
                removed++;
            }
            // string.GetHashCode is seeded per process: a stable hash keeps the spawn points the same on every run
            var random = new Random((sceneId ^ StableHash(group.Key.Key)) & 0x7fffffff);
            int index = 0;
            for (int ri = 0; ri < regions.Count; ri++)
            {
                (float cx, float cz, float radius, _) = regions[ri];
                for (int k = 0; k < counts[ri] && index < list.Count; k++, index++)
                {
                    MonsterOut m = list[index];
                    float clearance = ClearanceOf(m.Model);
                    double angle = random.NextDouble() * Math.PI * 2, distance = Math.Sqrt(random.NextDouble()) * radius * 0.8;
                    float px = cx + (float)(distance * Math.Cos(angle)), pz = cz + (float)(distance * Math.Sin(angle));
                    bool Inside(float x, float z) => (x - cx) * (x - cx) + (z - cz) * (z - cz) <= radius * radius;
                    (float X, float Z, float Y)? spot = ground.Nearest(px, pz, clearance, Inside, radius) ?? ground.Nearest(cx, cz, clearance, null, 25f);
                    if (spot is not { } at) continue;
                    m.X = R2(at.X); m.Y = R2(at.Y + 0.05f); m.Z = R2(at.Z);
                    AddSource(m, $"; spawn: {BboLiveTag} region {ri + 1} of {regions.Count} ({cx:0.#}, {cz:0.#}) r {radius:0} m, {counts[ri]} of {target} together"
                                 + (seen > target ? $" (BBO {seen}, capped at {BboMostPerSpecies})" : "") + " [bbo-live, medium]");
                    placed++;
                }
            }
            _bboSpawnRows.Add(new { Scene = where, Bbo = bboName, group.Key.Key, Ours = list.FirstOrDefault()?.Name, Action = how, Was = was, Now = list.Count, Seen = seen, Regions = regions.Count });
        }
        // species of ours BBO did not see in a scene it surveyed completely
        var surveyed = rows.Where(r => r["survey"] == "complete").Select(r => r.Int("scene") ?? 0).ToHashSet();
        var seenNames = rows.GroupBy(r => r.Int("scene") ?? 0).ToDictionary(g => g.Key, g => g.SelectMany(r => new[] { BboNorm(r["bbo_name"]), BboNorm(_client.Name(r["key"]) ?? "") }).ToHashSet());
        foreach (var g in _monsters.Where(m => surveyed.Contains(m.Scene) && !Untouchable(m) && !handIds.Contains(m.Id)).GroupBy(m => (m.Scene, m.Name)))
            if (seenNames.TryGetValue(g.Key.Scene, out HashSet<string>? s) && !s.Contains(BboNorm(g.Key.Name)))
                _bboSpawnRows.Add(new { Scene = $"{g.Key.Scene} {_scenes[g.Key.Scene].Name}", Bbo = "", Key = "", Ours = g.Key.Name, Action = "kept: not seen by BBO", Was = g.Count(), Now = g.Count(), Seen = 0, Regions = 0 });
        _notes.Add($"BBO spawns: {placed} monsters placed in BBO regions ({added} added, {removed} removed, {newSpecies} species new to us, {models} with another model in BBO, listed), {skipped} BBO species/scenes not placed");
    }

    // ------------------------------------------------------------------------------------------------------------ HP

    /// <summary>The HP clause of a monster's Source says documented (0.70 tables, stated, instance research) or not.</summary>
    private static bool HpDocumented(string source)
    {
        string? last = source.Split("; ").LastOrDefault(c => Regex.IsMatch(c, @"(^|\W)HP\b"));
        if (last == null) return false;
        if (Regex.IsMatch(last, @"HP fit|\[estimate\]|later-era reading|BBO MaxHP")) return false;
        return Regex.IsMatch(last, @"documented|\(stated|research sec|monsters_found|HP \d+ research|\[high\]|\[medium\]|\[server\]");
    }

    private void ApplyBboMonsterHp070()
    {
        List<ItemCsv.Row> rows = ItemCsv.Read(BboFile("bbo_atlas_spawn_regions_070.csv")).Where(r => r["class"] == "mob" && (r.Int("bbo_max_hp") ?? 0) > 0).ToList();
        if (rows.Count == 0) return;
        // one BBO HP per species name (the most seen reading)
        var bbo = new Dictionary<string, (int Hp, string Name, string Key)>(StringComparer.Ordinal);
        foreach (var g in rows.GroupBy(r => r["key"]))
        {
            var top = g.GroupBy(r => r.Int("bbo_max_hp")!.Value).OrderByDescending(h => h.Sum(r => r.Int("points") ?? 1)).First();
            string name070 = _client.Name(g.Key) ?? "";
            foreach (string n in new[] { BboNorm(g.First()["bbo_name"]), BboNorm(name070) }.Where(n => n.Length > 0))
                bbo.TryAdd(n, (top.Key, g.First()["bbo_name"], g.Key));
        }
        int set = 0, conflicts = 0, anchors = 0, anchorsAt2x = 0;
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (MonsterOut m in _monsters.Where(m => string.IsNullOrEmpty(m.SummonedBy) && !m.Source.Contains("guardian of treasure", StringComparison.Ordinal)).OrderBy(m => m.Id))
        {
            if (!bbo.TryGetValue(BboNorm(m.Name), out var b)) continue;
            int half = (b.Hp + 1) / 2;
            if (HpDocumented(m.Source))
            {
                if (!done.Add("doc " + m.Name + " " + m.Hp)) continue;
                anchors++;
                double ratio = b.Hp / (double)Math.Max(1, m.Hp);
                if (Math.Abs(ratio - 2.0) <= 0.3) anchorsAt2x++;
                else conflicts++;
                _bboHpRows.Add(new { Monster = m.Name, m.Level, Ours = m.Hp, Kind = "documented 0.70 (kept)", Bbo = b.Hp, BboHalf = half, Ratio = Math.Round(ratio, 2), Bossish = m.Tier > 0 || !string.IsNullOrEmpty(m.Boss) });
                continue;
            }
            if (!string.IsNullOrEmpty(m.Boss) || m.Tier > 0) continue; // a boss's or elite's estimate follows its own factor
            int old = m.Hp;
            if (old == half) continue;
            if (half > old * 3 || half * 3 < old)
            {
                // the BBO zones raised far past 2x (see the documented anchors): the estimate stays, the gap is listed
                if (done.Add("far " + m.Name)) { conflicts++; _bboHpRows.Add(new { Monster = m.Name, m.Level, Ours = old, Kind = "estimate kept: BBO / 2 more than 3x off", Bbo = b.Hp, BboHalf = half, Ratio = Math.Round(b.Hp / (double)Math.Max(1, old), 2), Bossish = false }); }
                continue;
            }
            m.Hp = half;
            AddSource(m, $"; HP {half} (was {old} [estimate]): {BboLiveTag} MaxHP {b.Hp} of '{b.Name}' / 2 (BBO HP = 2x the documented 0.70 HP) [bbo-1.9 /2, medium]");
            set++;
            if (done.Add("est " + m.Name)) _bboHpRows.Add(new { Monster = m.Name, m.Level, Ours = old, Kind = "estimate -> BBO / 2", Bbo = b.Hp, BboHalf = half, Ratio = Math.Round(b.Hp / (double)Math.Max(1, old), 2), Bossish = false });
        }
        _notes.Add($"BBO HP: {set} estimated monster HPs set to BBO MaxHP / 2; {anchors} documented 0.70 HPs compared: {anchorsAt2x} at BBO = 2x (+-0.3), {conflicts} other (kept, listed in research070.json BboSpawns.Hp)");
    }

    // ------------------------------------------------------------------------------------------------------------ guards, plants

    /// <summary>
    /// Guard posts placed by hand instead of the BBO spot (matched by scene and the BBO x / z). Athens City palace (owner screenshot
    /// 2026-12-21): the two guards flanking King Aiolia (29133, moved back from the stairs) stood unevenly once snapped to open ground,
    /// one three steps down the stairs and one by a column; both now stand on the top landing, mirrored about the king's line down the
    /// stairs, 2.5 m to his side (just outside the two columns 1.4 m from him), level with him, facing down the stairs as he does.
    /// </summary>
    private static readonly (int Scene, float BboX, float BboZ, float X, float Y, float Z, int Facing, string Why)[] GuardPostMoves =
    [
        (1024001, 63.2f, -62.3f, 66.03f, 25.11f, -64.07f, 3150, "Athens palace landing, left of the king"),
        (1024001, 68.3f, -57.1f, 69.57f, 25.11f, -60.53f, 3150, "Athens palace landing, right of the king"),
    ];

    private void ApplyBboGuardsAndPlants070()
    {
        List<ItemCsv.Row> guards = ItemCsv.Read(BboFile("bbo_atlas_guards_070.csv"));
        int posts = 0, dropped = 0, doubles = 0;
        var standing = new List<(int Scene, float X, float Z)>();
        foreach (ItemCsv.Row g in guards)
        {
            int sceneId = g.Int("scene") ?? 0;
            if (!_scenes.ContainsKey(sceneId) || !IsLandScene(sceneId)) { dropped++; continue; }
            _bboGuardScenes.Add(sceneId);
            float x = BboF(g, "x"), y = BboF(g, "y"), z = BboF(g, "z");
            if (GroundOf(sceneId) is { } ground)
            {
                if (ground.Nearest(x, z, 0.8f, null, 6f) is not { } open) { dropped++; _bboSpawnNotes.Add($"guard post {sceneId} ({x:0.#}, {z:0.#}) has no open ground within 6 m: dropped"); continue; }
                (x, z, y) = (open.X, open.Z, open.Y);
            }
            int facing = g.Int("facing") ?? -1;
            string moved = "";
            if (GuardPostMoves.FirstOrDefault(m => m.Scene == sceneId && MathF.Abs(m.BboX - BboF(g, "x")) < 0.05f && MathF.Abs(m.BboZ - BboF(g, "z")) < 0.05f) is { Scene: > 0 } move)
            {
                (x, y, z, facing) = (move.X, move.Y, move.Z, move.Facing);
                moved = $"; moved by hand: {move.Why}";
            }
            // the survey lists a few guards twice, on one spot with another facing (tenths of a degree): the first row stays. Guards
            // BBO shows side by side that end on one spot of our ground are the server's to sort out (CityGuards.InstallTownPosts).
            float bx = BboF(g, "x"), bz = BboF(g, "z");
            if (standing.Any(s => s.Scene == sceneId && Flat(s.X, s.Z, bx, bz) < 0.5f)) { doubles++; _bboSpawnNotes.Add($"guard post {sceneId} ({bx:0.#}, {bz:0.#}) facing {facing}: the same guard again, dropped"); continue; }
            standing.Add((sceneId, bx, bz));
            int model = g.Int("model") ?? 0;
            float patrol = BboF(g, "patrol");
            _bboGuardPosts.Add(new
            {
                Scene = sceneId, Name = g["rank"] is "Possedonia Guard" ? "Guard" : g["rank"], Model = ModelIn070(model) ? model : 0,
                X = R2(x), Y = R2(y), Z = R2(z), Facing = facing, Hand = moved.Length > 0 ? true : (bool?)null,
                // a guard that walked less than 3 m holds its post; else it walks a beat of the observed size (at most 20 m)
                WanderRadius = float.IsNaN(patrol) || patrol < 3f ? -1f : MathF.Min(20f, patrol),
                Source = $"{BboLiveTag}: guard {g["key"]} model {model}{(ModelIn070(model) ? "" : " (not in 0.70: the rules' look)")} at ({g["x"]}, {g["z"]}) facing {g["facing"]}, walked {g["patrol"]} m [bbo-live, high]{moved}",
            });
            posts++;
        }
        _notes.Add($"BBO guards: {posts} posts in {_bboGuardScenes.Count} scenes for the server's CityGuards (generated/guards.json), {dropped} dropped, {doubles} listed twice");

        int plants = 0, noKind = 0;
        var plantScenes = new HashSet<int>();
        foreach (ItemCsv.Row p in ItemCsv.Read(BboFile("bbo_atlas_plants_070.csv")))
        {
            int sceneId = p.Int("scene") ?? 0;
            string crop = p["key"];
            if (!_scenes.ContainsKey(sceneId) || !Regex.IsMatch(crop, @"^IDName000002(4[5-9]|[5-7]\d)$")) { noKind++; continue; }
            float x = BboF(p, "x"), y = BboF(p, "y"), z = BboF(p, "z");
            if (GroundOf(sceneId) is { } ground && ground.Nearest(x, z, 0.5f, null, 3f) is { } open) (x, z, y) = (open.X, open.Z, open.Y);
            _bboWildPlants.Add(new { Scene = sceneId, Crop = crop, X = R2(x), Y = R2(y), Z = R2(z) });
            plantScenes.Add(sceneId);
            plants++;
        }
        _notes.Add($"BBO wild plants: {plants} spots of 0.70 crops in {plantScenes.Count} scenes (resources.json WildPlants), {noKind} other resources not taken (shells, BBO-era herbs)");
    }

    // ------------------------------------------------------------------------------------------------------------ NPCs

    private void ApplyBboNpcs070()
    {
        List<ItemCsv.Row> rows = ItemCsv.Read(BboFile("bbo_atlas_npcs_070.csv"));
        int moved = 0, faced = 0, modelled = 0, kept = 0, notOurs = 0, elsewhere = 0, wallFacing = 0;
        OpenVCO.Formats.Actors.NpcPortraits portraits = OpenVCO.Formats.Actors.NpcPortraits.Load(_client.Resources);
        var standing = new Dictionary<int, StandingGround?>();
        StandingGround? Standing(int scene)
        {
            if (standing.TryGetValue(scene, out StandingGround? known)) return known;
            try { known = StandingGround.Build(_client.Resources.ResourceRoot, scene); }
            catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException) { known = null; }
            return standing[scene] = known;
        }
        // BBO's facing only where it does not put the nose in our geometry (the server's walls differ from BBO's in places)
        bool FacingClear(NpcOut n, int heading) => Standing(n.Scene) is not { } g || g.ClearAhead(n.X, n.Z, heading, n.Y) >= StandingGround.FacingClear;
        var used = new HashSet<NpcOut>();
        foreach (ItemCsv.Row r in rows.OrderBy(r => r.Int("scene")).ThenBy(r => r.Int("name_order")).ThenBy(r => r["name"], StringComparer.Ordinal))
        {
            int sceneId = r.Int("scene") ?? 0;
            string name = r["name"], key = r["key"];
            float x = BboF(r, "x"), y = BboF(r, "y"), z = BboF(r, "z");
            int facing = r.Int("facing") ?? -1, model = r.Int("model") ?? 0;
            string name070 = _client.Name(key) ?? "";
            bool Same(NpcOut n) => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || n.Role.Equals(name, StringComparison.OrdinalIgnoreCase)
                                   || (name070.Length > 0 && n.Name.Equals(name070, StringComparison.OrdinalIgnoreCase))
                                   || (key.Length > 3 && Regex.IsMatch(n.Source, $@"\b{Regex.Escape(key)}\b"));
            NpcOut? npc = _npcs.Where(n => n.Scene == sceneId && !used.Contains(n) && Same(n)).OrderBy(n => Flat(n.X, n.Z, x, z)).FirstOrDefault();
            string where = $"{sceneId} {(_scenes.TryGetValue(sceneId, out SceneInfo? si) ? si.Name : r["scene_name"])}";
            if (npc == null)
            {
                NpcOut? other = _npcs.FirstOrDefault(n => n.Scene != sceneId && Same(n));
                string action = other != null ? $"listed: ours stands in {other.Scene} ({other.Id})" : name070.Length > 0 ? "listed: 0.70 name, no NPC of ours (not added: service unknown)" : "listed: BBO-only NPC (not added)";
                if (other != null) elsewhere++; else notOurs++;
                _bboNpcRows.Add(new { Npc = name, Key = key, Zone = where, Pos = $"{r["x"]}, {r["z"]}", Model = model, In070 = ModelIn070(model), Action = action });
                continue;
            }
            used.Add(npc);
            bool sourced = SourcedPosition.IsMatch(npc.Source);
            float off = Flat(npc.X, npc.Z, x, z);
            string act;
            if (!sourced && off > 5f)
            {
                npc.Source += $"; position ({x:0.##}, {z:0.##}): {BboLiveTag} '{name}' stands there (was a guess at ({npc.X:0.##}, {npc.Z:0.##}), {off:0.0} m off) [high]";
                npc.X = R2(x); npc.Z = R2(z);
                // the height of our floor there (BBO's own height differs where its town was rebuilt)
                npc.Y = R2(Standing(sceneId)?.FloorAt(x, z) ?? (float.IsNaN(y) ? npc.Y : y));
                npc.Facing = facing >= 0 && FacingClear(npc, facing) ? facing : -1;
                moved++;
                act = $"moved {off:0.0} m";
            }
            else if (off <= 5f && facing >= 0)
            {
                // a facing of ours (hand-set or researched) stays: BBO's only fills the NPCs that have none
                if (npc.Facing >= 0) act = npc.Facing == facing ? "facing" : $"facing {npc.Facing} kept (BBO {facing})";
                else if (!FacingClear(npc, facing)) { wallFacing++; act = "facing kept: BBO's faces our geometry"; }
                else
                {
                    if (npc.Facing != facing) { npc.Source += $"; facing {facing}: {BboLiveTag} [bbo-live, high]"; npc.Facing = facing; faced++; }
                    act = "facing";
                }
            }
            else { kept++; act = $"kept: ours is sourced, BBO {off:0.0} m off"; }
            // model: BBO's where ours is unsourced (no BBO-Wiki portrait, no [medium]/[high] model clause) and BBO's is in 0.70
            // and only a person model with a dialogue portrait in 0.70 (its own icon or a look-alike's)
            if (model > 0 && model != npc.Model && ModelIn070(model) && !Regex.IsMatch(npc.Source, @"model \d+:[^;]*\[(medium|high)\]"))
            {
                int portrait = portraits.HasModel(model) ? portraits.PortraitOf(model) : 0;
                if (portrait == 0) act += $", model {model} not taken (no 0.70 portrait)";
                else
                {
                    npc.Source += $"; model {model} (was {npc.Model}): {BboLiveTag} [bbo-live, medium]" + (portrait != model ? $"; portrait {portrait} (same look)" : "");
                    npc.Model = model;
                    npc.Photo = portrait != model ? portrait : null;
                    modelled++;
                    act += ", model";
                }
            }
            if (act != "facing") _bboNpcRows.Add(new { Npc = name, Key = key, Zone = where, Pos = $"{x:0.#}, {z:0.#}", Model = npc.Model, In070 = true, Action = act + $" ({npc.Id})" });
        }
        _notes.Add($"BBO NPCs: {moved} guessed positions replaced, {faced} facings set ({wallFacing} BBO facings into our geometry not taken), {modelled} models, {kept} sourced positions kept against BBO, {elsewhere} BBO NPCs stand elsewhere in ours, {notOurs} not in our data (listed)");
    }

    private object BboSpawnsReport() => new { Source = BboLiveTag, Spawns = _bboSpawnRows, Hp = _bboHpRows, Npcs = _bboNpcRows, Notes = _bboSpawnNotes };
}
