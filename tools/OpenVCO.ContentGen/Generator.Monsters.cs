using System.Numerics;
using System.Text.Json;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    private readonly SortedDictionary<int, CreatureOut> _creatures = new();
    private static readonly HashSet<int> NotMonsters = new() { 3300023, 3300025, 3300037, 3300038, 3300046, 3300065, 3300066, 3300067 };

    private void ReadCreatures()
    {
        foreach (string file in _client.Files("ini/objects", "33*.ini"))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out int model)) continue;
            IniSection global = IniFile.Parse(ClientData.Clean(File.ReadAllBytes(file)), null, true).Global;
            string? key = global.Get("MODELNAME")?.Trim();
            if (key != null && key.Length == 0) key = null;
            string? clientName = _client.Name(key);
            var creature = new CreatureOut
            {
                Model = model,
                NameKey = key,
                Animation = global.Get("ANIMATION")?.Trim(),
                Height = global.GetFloat("HEIGHT"),
                Radius = global.GetFloat("RADIUS"),
            };
            if (Curated.CreatureNames.TryGetValue(model, out string? curated) && (clientName == null || model == 3322802 || model == 3323001))
            {
                creature.Name = curated;
                creature.NameSource = clientName == null ? "curated (hand-made monsters.json or GBK comment translation)" : $"curated (client calls it '{clientName}')";
            }
            else if (clientName != null)
            {
                creature.Name = clientName;
                creature.NameSource = "namelist.idres";
            }
            else
            {
                creature.Name = "Creature " + model;
                creature.NameSource = "none";
            }
            _creatures[model] = creature;
        }
        // Monsters drawn with a model outside the 33* creature inis (the 32* mummies, skeletons, statues, goblins ... of the
        // research and the 0.70 instance populations): their size too, for the spawn clearance here and on the server
        // (GeneratedContent.CreatureHeights).
        var extra = ResearchCreatures.Values.Select(c => (c.Name, c.Model)).ToList();
        foreach ((_, _, Spawn070[] spawns) in Populations070)
            foreach (Spawn070 spawn in spawns) extra.Add((_client.Name(spawn.Key) ?? spawn.Key, spawn.Model));
        foreach ((string name, int model) in extra)
        {
            if (model == 0 || _creatures.ContainsKey(model) || _client.Resources.Find($"ini/objects/{model}.ini") is not string file) continue;
            IniSection global = IniFile.Parse(ClientData.Clean(File.ReadAllBytes(file)), null, true).Global;
            _creatures[model] = new CreatureOut
            {
                Model = model,
                Name = name,
                NameSource = "monster drawn with this model (Generator.Research.cs ResearchCreatures, Generator.Content070.cs Populations070)",
                Animation = global.Get("ANIMATION")?.Trim(),
                Height = global.GetFloat("HEIGHT"),
                Radius = global.GetFloat("RADIUS"),
            };
        }
    }

    /// <summary>Live count of a research monster in its scene (gaps3_respawn, RESEARCH_GAPS3.md Q2): beach crabs 7-14+ and sea
    /// turtles 8-15 on a dock beach (10 and 8, packs of 4-7), 2-3 Depressed Poets on the plateau (2 of each level-10 suburb
    /// mini-boss [estimate by analogy]), else packs of 3-5 (4), 5-8 per clearing; other bosses 1 [low].
    /// Crete Inland (the pirates' island, 393 m across): two clearings of 6 for each pirate kind (WORLD-02, 2026-12-18: "the
    /// crete island still feels empty... it had lots of pirate mobs"; one pack each left most of the island bare) [estimate].</summary>
    private static (int Count, string Note) ResearchCount(string name, bool boss, int scene = 0) => name switch
    {
        _ when scene == CreteInland && !boss && name.StartsWith("Pirate ", StringComparison.Ordinal)
            => (12, "count 12 = two clearings of 6 (gaps3_respawn: 5-8 per clearing [medium]; two clearings for Crete Inland after the 2026-12-18 report) [estimate]"),
        "Crab" => (10, "count 10 (gaps3_respawn: 7-14+ crabs per beach strip, packs of 4-7) [high]"),
        "Turtle" => (8, "count 8 (gaps3_respawn: 8-15 sea turtles on a beach strip) [high]"),
        "Depressed Poet" or "Mad Blacksmith" or "Greedy Merchant" or "Evil Alchemist" => (2, "count 2 (gaps3_respawn: 2-3 concurrent Depressed Poets) [estimate by analogy]"),
        _ => boss ? (1, "count [low]") : (4, "count 4 (gaps3_respawn: packs of 3-5, 5-8 per clearing) [medium]"),
    };

    private const int CreteInland = 1505999;

    private sealed record Plan(int Model, string Name, int Level, bool Boss, int Count, string Source, ResearchRow? Row = null);

    private static (int Hp, int Attack, int Defence, int Hit, int Dodge, int Gold) Stats(int level, bool boss)
    {
        int hp = 25 + 20 * level + 6 * level * level;
        int attack = 4 + 5 * level;
        int defence = level;
        int hit = 85 + 4 * level;
        int dodge = 5 + 4 * level;
        int gold = 10 + 15 * level + 5 * level * level;
        return boss ? (hp * 3, (int)(attack * 1.8f), defence + 2, hit + 5, dodge, gold * 5) : (hp, attack, defence, hit, dodge, gold);
    }

    private void BuildMonsters()
    {
        ReadCreatures();
        var handModels = new HashSet<(int, int)>();
        var handScenes = new HashSet<int>();
        foreach (JsonElement monster in _handMonsters.EnumerateArray())
        {
            handModels.Add((monster.GetProperty("Scene").GetInt32(), monster.GetProperty("Model").GetInt32()));
            handScenes.Add(monster.GetProperty("Scene").GetInt32());
        }
        LoadResearch();
        HashSet<int> researchScenes = ResearchScenes();
        var plans = new SortedDictionary<int, List<Plan>>();
        void Add(int scene, Plan plan)
        {
            if (MonsterFreeScenes.Contains(scene) || handModels.Contains((scene, plan.Model))) return;
            if (!plans.TryGetValue(scene, out List<Plan>? list)) plans[scene] = list = new List<Plan>();
            if (plan.Row != null)
            {
                // Research monsters: several kinds may share a model (three vikings), one plan per kind.
                if (list.Any(p => p.Row == plan.Row)) return;
                list.Add(plan);
                return;
            }
            if (list.Any(p => p.Model == plan.Model)) return;
            ResearchRow? resolved = ResearchFor(plan.Name);
            // Scenes the research populates keep only harmless decor creatures (scarecrows) besides the research list.
            if (researchScenes.Contains(scene) && (resolved != null || !Curated.Passive.Contains(plan.Model))) return;
            if (resolved != null && resolved.Flag("is_boss")) plan = plan with { Boss = true, Count = 1 };
            list.Add(plan);
        }

        // 0. The 2007 research: who lives where, dungeon floors included.
        if (_research is { Present: true })
            foreach ((int[] scenes, string[] names) in ResearchSpawns)
                foreach (int sceneId in scenes)
                {
                    if (!_scenes.ContainsKey(sceneId)) continue;
                    foreach (string research in names)
                    {
                        ResearchRow? row = _research.LandMonsters.FirstOrDefault(r => r.Text("name_en") == research);
                        if (row == null || !_researchCreature.TryGetValue(row, out var creature) || creature.Model == 0) { _notes.Add($"research monster '{research}' has no row or model"); continue; }
                        // The dungeon table lists the Guardian Elf Tiger among the mausoleum bosses (the land table does not).
                        bool boss = row.Flag("is_boss") || research == "Elf Tiger";
                        (int count, string countNote) = ResearchCount(creature.Name, boss, sceneId);
                        Add(sceneId, new Plan(creature.Model, creature.Name, row.Int("level") ?? 0, boss, count,
                            $"spawn: research region '{row.Text("scene_or_region")}' -> scene {sceneId} [medium]; model {creature.Model}: {creature.Evidence}; {countNote}", row));
                    }
                }

        // 1. The FAQ's per-port enemy lists (ascending strength).
        foreach (FanPort port in _faq?.Ports ?? new List<FanPort>())
        {
            string? place = FindPlace(port.Name) ?? FindPlace(Curated.PlaceAliases.GetValueOrDefault(Norm(port.Name), port.Name));
            if (place == null || port.Enemies.Count == 0) continue;
            int n = port.Enemies.Count;
            for (int i = 0; i < n; i++)
            {
                string enemy = port.Enemies[i];
                if (!Curated.EnemyModels.TryGetValue(Norm(enemy), out int model))
                {
                    _notes.Add($"FAQ enemy '{enemy}' ({port.Name}) has no model");
                    continue;
                }
                bool shore = model is 3322802 or 3323001;
                SceneInfo? scene = shore ? OfKind(place, "dock")
                    : Curated.EnemyScene.TryGetValue(port.Name.Split(' ')[0], out int fixedScene) ? _scenes.GetValueOrDefault(fixedScene)
                    : OfKind(place, "suburb");
                if (scene == null)
                {
                    _notes.Add($"FAQ enemy '{enemy}' ({port.Name}): the port has no {(shore ? "dock" : "suburb")} scene");
                    continue;
                }
                int level = Curated.Tier(place) + (n > 1 ? i * 2 / (n - 1) : 0);
                bool boss = i == n - 1 && n >= 4 && !Curated.Passive.Contains(model);
                string name = _creatures.TryGetValue(model, out CreatureOut? c) && c.NameSource != "none" ? c.Name : enemy;
                if (Norm(enemy) is "ballwether" or "crabs" or "tomb raiders") name = _creatures[model].Name;
                if (ResearchFor(enemy) is { } known && _researchCreature.TryGetValue(known, out var researched)) name = researched.Name;
                Add(scene.Id, new Plan(model, name, level, boss, boss ? 1 : 4,
                    $"gamefaqs-vken85 {port.Name} enemy #{i + 1}/{n} [medium]; model {(Curated.CreatureNames.ContainsKey(model) && _client.Name(_creatures.GetValueOrDefault(model)?.NameKey) == null ? "curated [low]" : "client name [high]")}; level band {Curated.Tier(place)} and stats formula [low]; count [low]"));
            }
        }

        // 2. Creatures a scene preloads (scene INI premodel list) that the FAQ does not list.
        foreach (SceneInfo scene in _scenes.Values.Where(s => s.Kind is "suburb" or "dock" or "island" or "instance").OrderBy(s => s.Id))
        {
            if (handScenes.Contains(scene.Id)) continue;
            foreach (int model in scene.PreloadCreatures)
            {
                if (NotMonsters.Contains(model) || !_creatures.TryGetValue(model, out CreatureOut? creature)) continue;
                Add(scene.Id, new Plan(model, creature.Name, Curated.Tier(scene.Place), false, 3,
                    $"scene INI premodel list of {scene.Id} [high: creature appears here]; level band and stats [low]; count [low]"));
            }
        }

        // 2b. 0.70 ebook "Monster Distribution" (who lives in which scene) for creatures not placed yet.
        foreach ((int sceneId, int model, string ebookName) in EbookMonsterDistribution())
        {
            if (handScenes.Contains(sceneId) || NotMonsters.Contains(model) || !_creatures.TryGetValue(model, out CreatureOut? creature)) continue;
            Add(sceneId, new Plan(model, creature.Name, Curated.Tier(_scenes[sceneId].Place), false, 4,
                $"0.70 ebooktask.ini [EB030501] Monster Distribution '{ebookName}' [high: creature appears here]; level band and stats [low]; count [low]"));
        }

        // 3. Instances and caves.
        foreach ((int sceneId, int model, int count, bool boss) in Curated.InstanceSpawns)
        {
            if (researchScenes.Contains(sceneId)) continue;
            if (!_scenes.ContainsKey(sceneId) || !_creatures.TryGetValue(model, out CreatureOut? creature)) continue;
            int level = Curated.Tier(_scenes[sceneId].Place) + 2;
            Add(sceneId, new Plan(model, creature.Name, level, boss, count, "curated instance population [low]"));
        }

        int nextId = FirstMonsterId;
        foreach ((int sceneId, List<Plan> list) in plans)
        {
            SceneInfo scene = _scenes[sceneId];
            if (scene.Surface == null)
            {
                _notes.Add($"monsters for {scene} skipped: no walk patch");
                continue;
            }
            // Packs in level bands away from the gate, bosses at the far end (Generator.Placement.cs).
            List<List<Vector3>> spots = PlaceMonsters(scene, list.Select(p => (p.Level, p.Boss, p.Count, p.Model)).ToList());
            for (int planIndex = 0; planIndex < list.Count; planIndex++)
            {
                Plan plan = list[planIndex];
                var (hp, attack, defence, hit, dodge, gold) = Stats(plan.Level, plan.Boss);
                foreach (Vector3 at in spots[planIndex])
                {
                    var monster = new MonsterOut
                    {
                        Id = nextId++,
                        Scene = sceneId,
                        Model = plan.Model,
                        Name = plan.Name,
                        Level = plan.Level,
                        Hp = hp, Tier = plan.Boss ? 2 : 0, Attack = attack, Defence = defence, Hit = hit, Dodge = dodge,
                        Aggressive = !Curated.Passive.Contains(plan.Model) && plan.Level >= 2,
                        Flees = false,
                        Gold = gold,
                        X = R2(at.X), Y = R2(at.Y + 0.05f), Z = R2(at.Z),
                        Source = plan.Source,
                    };
                    ResearchRow? row = plan.Row ?? ResearchFor(plan.Name);
                    if (row != null)
                    {
                        if (plan.Row == null && _researchCreature.TryGetValue(row, out var named)) monster.Name = named.Name;
                        ApplyResearch(monster, row, row.Flag("is_boss"));
                    }
                    _monsters.Add(monster);
                }
            }
        }
        // Monsters the research does not list move to the research's 0-100 level scale of their region.
        foreach (MonsterOut monster in _monsters.Where(m => !m.Source.StartsWith("research")).ToList())
        {
            bool boss = monster.Source.Contains("boss") || monster.Hp > Stats(monster.Level, false).Hp;
            ApplyResearchScale(monster, boss, Math.Max(0, RegionLevel(monster.Scene, PlaceOfScene(monster.Scene), monster.Level) + (boss ? 0 : -2)));
        }
    }
}
