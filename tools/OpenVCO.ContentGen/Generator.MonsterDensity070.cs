using System.Text.Json;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// Fuller dungeons and suburbs (owner's decision 2026-12-26, after a player's report that the maze "used to be completely
/// full"): further groups of a scene's own ordinary monsters on its empty ground, and a longer respawn for all of its ordinary
/// monsters so that nobody earns faster. The numbers stand in data/game/monster-density.json (docs/content-sources.md "Spawn
/// counts"), the places come from <see cref="MonsterGroups"/>. Elites, bosses, treasure guardians, summoned adds and hand-made
/// monsters are not touched. Runs after everything else has its place, so nothing else moves.
/// </summary>
public sealed partial class Generator
{
    private const string DensityFile = "monster-density.json";

    private sealed class DensityScene : MonsterGroups.Plan
    {
        public int Scene { get; set; }
        /// <summary>The respawn of the scene's ordinary monsters is this many times as long.</summary>
        public float Respawn { get; set; } = 1f;
        /// <summary>Places with nothing on the map yet that must stay clear (planned camps).</summary>
        public List<float[]> KeepClear { get; set; } = new();
    }

    /// <summary>What the strong monsters this pass adds carry instead of their kind's own chance (owner's round 2026-12-29).</summary>
    private sealed class DensityWeapons
    {
        public int ChancePercent { get; set; }
        public List<string> Items { get; set; } = new();
    }

    private DensityWeapons _strongWeapons = new();

    /// <summary>The loot table of an added strong monster: its kind's own, with only the weapon lines at BBO's lower chance. The ones that
    /// stood there before keep the kind's table.</summary>
    private string? FurtherLoot(string? table)
    {
        if (table == null || !_lootTables.TryGetValue(table, out List<LootOut>? own) || !own.Exists(d => _strongWeapons.Items.Contains(d.Item))) return table;
        string further = table + ":further";
        if (!_lootTables.ContainsKey(further))
            _lootTables[further] = own.Select(d => new LootOut
            {
                Item = d.Item, Amount = d.Amount, AmountMax = d.AmountMax,
                ChancePercent = _strongWeapons.Items.Contains(d.Item) ? Math.Min(d.ChancePercent, _strongWeapons.ChancePercent) : d.ChancePercent,
            }).ToList();
        return further;
    }

    private void FillEmptyGround070()
    {
        if (!File.Exists(Path.Combine(_gameFolder, DensityFile))) return;
        _strongWeapons = ReadJson(DensityFile).GetProperty("StrongWeapons").Deserialize<DensityWeapons>()!;
        var plans = ReadJson(DensityFile).GetProperty("Scenes").Deserialize<List<DensityScene>>()!;
        List<(int Scene, float X, float Z)> finds = _nodes.Select(n => (n.Scene, n.X, n.Z)).Concat(_discoveries.Select(d => (d.Scene, d.X, d.Z))).ToList();
        string treasures = Path.Combine(_output, "treasures.json");
        if (File.Exists(treasures))
            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(treasures)))
                foreach (JsonElement spot in document.RootElement.GetProperty("Spots").EnumerateArray())
                    finds.Add((spot.GetProperty("Scene").GetInt32(), spot.GetProperty("X").GetSingle(), spot.GetProperty("Z").GetSingle()));
        JsonElement seats = ReadJson("seats.json").GetProperty("Scenes");
        int nextId = _monsters.Max(m => m.Id) + 1, added = 0;
        foreach (DensityScene plan in plans)
        {
            if (GroundOf(plan.Scene) is not { } ground) { _notes.Add($"monster density: {plan.Scene} has no walk grid"); continue; }
            // the hand-made ones (all of Athens Suburb's) stand there too; their longer respawn is written in monsters.json itself
            List<MonsterOut> here = _monsters.Where(m => m.Scene == plan.Scene && m.SummonedBy == null)
                .Concat(_handMonsters.EnumerateArray().Where(m => m.GetProperty("Scene").GetInt32() == plan.Scene).Select(m => m.Deserialize<MonsterOut>()!)).ToList();
            HashSet<int> generated = _monsters.Select(m => m.Id).ToHashSet();
            bool Ordinary(MonsterOut m) => !Untouchable(m) && plan.Kinds.ContainsKey(m.Name);
            bool Slowed(MonsterOut m) => Ordinary(m) || _questMonsters.Contains(m.Id);
            Dictionary<string, MonsterOut> template = here.Where(Ordinary).GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.MinBy(m => m.Id)!);
            foreach (string kind in plan.Kinds.Keys.Where(k => !template.ContainsKey(k)).ToList())
            {
                // BBO shows a kind we have only elsewhere (hares and hedgehogs by Athens): it is copied from there
                if (plan.Spots.ContainsKey(kind) && _monsters.Where(m => m.Name == kind && !Untouchable(m)).MinBy(m => m.Id) is { } elsewhere) { template[kind] = elsewhere; continue; }
                _notes.Add($"monster density: no {kind} in {plan.Scene} to copy");
                plan.Kinds.Remove(kind);
            }
            foreach (MonsterOut monster in here.Where(m => generated.Contains(m.Id) && Slowed(m)))
            {
                if (plan.Respawn == 1f || monster.RespawnSeconds is not int seconds) continue;
                monster.RespawnSeconds = (int)MathF.Round(seconds * plan.Respawn);
                if (monster.RespawnMaxSeconds is int most) monster.RespawnMaxSeconds = (int)MathF.Round(most * plan.Respawn);
                AddSource(monster, $"; respawn x{plan.Respawn:0.##} ({seconds} to {monster.RespawnSeconds} s): more of them stand here [owner 2026-12-26]");
            }
            foreach ((string kind, _) in plan.Strong)
            {
                // a strong one of the kind, from another place where this one has none (Wolf Lords in Sardinia)
                MonsterOut? strong = _monsters.Where(m => m.Name == kind && m.SummonedBy == null && string.IsNullOrEmpty(m.Boss)).OrderBy(m => m.Scene == plan.Scene ? 0 : 1).ThenBy(m => m.Id).FirstOrDefault();
                if (strong != null) template[kind] = strong;
                else _notes.Add($"monster density: no {kind} anywhere to copy for {plan.Scene}");
            }
            var gates = new List<(float X, float Z)>();
            foreach (var link in AllLinks())
            {
                if (link.Scene == plan.Scene) gates.Add((link.X, link.Z));
                if (link.TargetScene == plan.Scene) gates.Add((link.TargetX, link.TargetZ));
            }
            List<(float X, float Z)> people = _npcs.Where(n => n.Scene == plan.Scene).Select(n => (n.X, n.Z)).Concat(HandNpcs().Where(n => n.Scene == plan.Scene).Select(n => (n.X, n.Z))).ToList();
            List<(float X, float Z)> clear = finds.Where(f => f.Scene == plan.Scene).Select(f => (f.X, f.Z)).Concat(plan.KeepClear.Select(p => (p[0], p[1]))).ToList();
            if (plan.Lone.Count > 0) // nobody picks a plant in sight of one of those
                clear.AddRange(_bboWildPlants.Select(p => JsonSerializer.SerializeToElement(p)).Where(p => p.GetProperty("Scene").GetInt32() == plan.Scene).Select(p => (p.GetProperty("X").GetSingle(), p.GetProperty("Z").GetSingle())));
            if (seats.TryGetProperty(plan.Scene.ToString(), out JsonElement resting))
                foreach (JsonElement prop in resting.GetProperty("Props").EnumerateArray()) clear.Add((prop.GetProperty("X").GetSingle(), prop.GetProperty("Z").GetSingle()));
            List<MonsterGroups.Standing> standing = here.Select(m => new MonsterGroups.Standing(Ordinary(m) ? m.Name : "", m.X, m.Z)).ToList();
            // whose places on BBO are known goes there, all of the kind; Fill has nothing to do with them
            List<MonsterGroups.Spot> spots = plan.Kinds.Keys.All(plan.Spots.ContainsKey) ? [] : MonsterGroups.Fill(ground, plan, standing, gates, people, clear, kind => ClearanceOf(template[kind].Model));
            foreach (MonsterGroups.Spot spot in spots)
            {
                MonsterOut copy = CloneMonster(template[spot.Kind]);
                copy.Id = nextId++;
                (copy.X, copy.Y, copy.Z) = (R2(spot.X), R2(spot.Y), R2(spot.Z));
                copy.Source = $"copy of {template[spot.Kind].Id} for a further group on empty ground: our number and place [owner 2026-12-26, data/game/{DensityFile}]; its values: {copy.Source}";
                copy.Further = true;
                _monsters.Add(copy);
                added++;
            }
            if (plan.Singly != null || plan.Spots.Count > 0)
            {
                List<MonsterOut> ordinary = _monsters.Where(m => m.Scene == plan.Scene && Ordinary(m) && !_questMonsters.Contains(m.Id) && (plan.Singly != null || plan.Spots.ContainsKey(m.Name))).ToList();
                List<MonsterGroups.Standing> stay = here.Where(m => !ordinary.Contains(m)).Select(m => new MonsterGroups.Standing(plan.Spots.Count > 0 && Ordinary(m) ? m.Name : "", m.X, m.Z))
                    .Concat(plan.Spots.Count > 0 ? spots.Select(s => new MonsterGroups.Standing(s.Kind, s.X, s.Z)) : []).ToList();
                // guardians that come out of a treasure chest are not there yet, but nobody should fight them and a pair at once; and
                // whoever tames an animal has to stand still beside it; and a company's quest may send a much weaker captain (Goree: level 38)
                List<(float X, float Z)> avoid = people.Concat(_monsters.Where(m => m.Scene == plan.Scene && m.SummonedBy != null).Select(m => (m.X, m.Z)))
                    .Concat(ReadJson("pets.json").GetProperty("Species").EnumerateArray().Where(s => s.GetProperty("Scene").GetInt32() == plan.Scene)
                        .Select(s => (s.GetProperty("X").GetSingle(), s.GetProperty("Z").GetSingle())))
                    .Concat(ReadJson("story-monsters.json").EnumerateArray().Where(s => s.GetProperty("Scene").GetInt32() == plan.Scene)
                        .SelectMany(s => s.GetProperty("Spots").EnumerateArray()).Select(s => (s[0].GetSingle(), s[2].GetSingle()))).ToList();
                if (plan.Spots.Count > 0)
                {
                    // the exits where they are now: AllLinks was gathered before they moved to their pins, and an exit that is gone keeps nobody away
                    // (Goree: thirteen of BBO's spots); the groups of the other scenes keep the places it gave them
                    var links = _links.Select(l => (l.Scene, l.X, l.Z, l.TargetScene, l.TargetX, l.TargetZ)).ToList();
                    if (File.Exists(Path.Combine(_gameFolder, "scenelinks.json")))
                        links.AddRange(ReadJson("scenelinks.json").GetProperty("Links").EnumerateArray().Select(l => (l.GetProperty("Scene").GetInt32(), l.GetProperty("X").GetSingle(), l.GetProperty("Z").GetSingle(),
                            l.GetProperty("TargetScene").GetInt32(), l.GetProperty("TargetX").GetSingle(), l.GetProperty("TargetZ").GetSingle())));
                    List<(float X, float Z)> exits = links.Where(l => l.Scene == plan.Scene).Select(l => (l.X, l.Z))
                        .Concat(links.Where(l => l.TargetScene == plan.Scene).Select(l => (l.TargetX, l.TargetZ))).ToList();
                    added += StandAsOnBbo(plan, ground, template, ordinary, stay, exits, avoid, clear, ref nextId);
                    continue;
                }
                List<MonsterGroups.Spot> singly = MonsterGroups.Scatter(ground, plan, ordinary.GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.Count()), stay, gates, avoid, clear,
                    kind => ClearanceOf(template[kind].Model));
                if (singly.Count != ordinary.Count) _notes.Add($"monster density: {plan.Scene}: only {singly.Count} of {ordinary.Count} have a place of their own, all stay in groups");
                else
                    foreach (IGrouping<string, MonsterGroups.Spot> places in singly.GroupBy(s => s.Kind))
                        foreach ((MonsterOut monster, MonsterGroups.Spot place) in ordinary.Where(m => m.Name == places.Key).OrderBy(m => m.Id).Zip(places))
                        {
                            (monster.X, monster.Y, monster.Z) = (R2(place.X), R2(place.Y), R2(place.Z));
                            AddSource(monster, $"; stands singly, the next one {plan.Singly[0]:0.#}-{plan.Singly[1]:0.#} m away as measured on BBO, our place [owner 2026-12-29, data/game/{DensityFile}]");
                        }
            }
            int wanted = plan.Kinds.Sum(k => Math.Max(k.Value, standing.Count(s => s.Kind == k.Key))), now = standing.Count(s => s.Kind.Length > 0) + spots.Count;
            _notes.Add($"monster density: {plan.Scene} {_scenes[plan.Scene].Name}: {standing.Count(s => s.Kind.Length > 0)} -> {now} ordinary monsters, respawn x{plan.Respawn:0.##}{(now < wanted ? $" (planned {wanted}: no room)" : "")}");
        }
        Console.WriteLine($"Monster density: {added} further monsters in {plans.Count} scenes");
    }

    /// <summary>BBO's numbers at BBO's spots (owner's decision 2026-12-29: "the amount of monsters close to what is being scanned in bbo"): those of
    /// <paramref name="ordinary"/> move there, the missing ones and the further strong ones are copies. Returns how many were added.</summary>
    private int StandAsOnBbo(DensityScene plan, SpawnGround ground, Dictionary<string, MonsterOut> template, List<MonsterOut> ordinary, List<MonsterGroups.Standing> stay,
        List<(float X, float Z)> gates, List<(float X, float Z)> avoid, List<(float X, float Z)> clear, ref int nextId)
    {
        const string Decision = "[owner 2026-12-29, data/game/" + DensityFile + ", docs/bbo-density-1229.csv]";
        string why = plan.Estimate ? "our estimate without a BBO scan [estimate; owner 2026-12-30, data/game/" + DensityFile + "]" : "as BBO has them " + Decision;
        string place = plan.Estimate ? "stands at a spot of ours, an estimate without a BBO scan" : "stands near a spot of BBO's";
        string decided = plan.Estimate ? "[owner 2026-12-30, data/game/" + DensityFile + "]" : Decision;
        var wanted = new Dictionary<string, int>();
        foreach ((string kind, int count) in plan.Kinds.Where(k => plan.Spots.ContainsKey(k.Key)))
            wanted[kind] = Math.Max(0, count - _monsters.Count(m => m.Scene == plan.Scene && m.Name == kind && !ordinary.Contains(m) && m.SummonedBy == null)
                - _handMonsters.EnumerateArray().Count(m => m.GetProperty("Scene").GetInt32() == plan.Scene && m.GetProperty("Name").GetString() == kind)); // the hand-made ones stay where they are
        foreach ((string kind, int count) in plan.Strong.Where(k => template.ContainsKey(k.Key)))
            if (count - _monsters.Count(m => m.Scene == plan.Scene && m.Name == kind && m.SummonedBy == null) is > 0 and int more) wanted[kind] = more;
        List<MonsterGroups.Spot> spots = MonsterGroups.AtSpots(ground, plan, wanted, stay, gates, avoid, clear, kind => ClearanceOf(template[kind].Model));
        int added = 0;
        foreach ((string kind, int count) in wanted)
        {
            var known = new Queue<MonsterOut>(ordinary.Where(m => m.Name == kind).OrderBy(m => m.Id));
            List<MonsterGroups.Spot> places = spots.Where(s => s.Kind == kind).ToList();
            if (places.Count < count) _notes.Add($"monster density: {plan.Scene}: {places.Count} of {count} {kind} have a place{(plan.AtOnce > 0 ? $" where no more than {plan.AtOnce} come at once" : "")}");
            foreach (MonsterGroups.Spot spot in places)
            {
                bool copy = !known.TryDequeue(out MonsterOut? monster);
                if (copy)
                {
                    MonsterOut first = template[kind];
                    monster = CloneMonster(first);
                    (monster.Id, monster.Scene, monster.Further) = (nextId++, plan.Scene, true);
                    monster.Source = $"copy of {first.Id}, one more {(plan.Estimate ? "by " : "")}{why}; its values: {monster.Source}";
                    if (plan.Strong.ContainsKey(kind) && FurtherLoot(first.Loot) is { } loot && loot != first.Loot)
                    {
                        monster.Loot = loot;
                        AddSource(monster, $"; found weapons {_strongWeapons.ChancePercent} % each, BBO 14 of 298 chances [bbo-live, small; coordinator 2026-12-29]");
                    }
                    _monsters.Add(monster);
                    added++;
                }
                (monster!.X, monster.Y, monster.Z) = (R2(spot.X), R2(spot.Y), R2(spot.Z));
                AddSource(monster, $"; {place}{(plan.AtOnce > 0 ? $", no more than {plan.AtOnce} come at a captain at once" : "")} {decided}");
            }
            // more of ours than BBO has: the further ones go, those with a quest's or an older id stay as long as there is a place
            foreach (MonsterOut surplus in known) _monsters.Remove(surplus);
        }
        _notes.Add($"monster density: {plan.Scene} {_scenes[plan.Scene].Name}: {spots.Count} at BBO's spots, {added} of them new");
        return added;
    }
}
