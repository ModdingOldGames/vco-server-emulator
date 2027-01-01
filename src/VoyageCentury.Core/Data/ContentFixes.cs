using System.Numerics;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Load-time repairs of placed content (AUDIT 60): monsters generated onto the very same spot are fanned out, the two
/// 0.70 instance scenes nobody populated (1602201, unnamed; 1602303, The Cave of Flames) get a population, and land monsters
/// placed off the walk grid (inside rocks, cliffs, walls: the scene's walk_patch leaves them out) are moved to the nearest
/// open ground with room for their size, and packs standing in a town (beside NPCs, buildings, doors and arrival points) or in a
/// town/interior scene are moved out to open wild ground. Every move is recorded (&lt;see cref="PlacementFix"/&gt;, docs/spawns.md).
/// </summary>
public static class ContentFixes
{
    /// <summary>The Beirut Smugglers of the companies' stories, our own [design]; docs/values/world.csv.</summary>
    private const int SmugglerLevel = 12, SmugglerHp = 110, SmugglerExp = 700, SmugglerAttack = 11, SmugglerDefence = 2, SmugglerHit = 100, SmugglerDodge = 12, SmugglerGold = 90, SmugglerGoldMax = 105;

    // In 0.70 Crete's only Docker comes from a task record, with no service mark.
    // Keep his quest ID and tasks. A dock with a sail link must have a way to use it.
    public static void IslandServices(SceneLinkData links, IEnumerable<NpcDefinition> npcs)
    {
        foreach (var npc in npcs.Where(n => n.Name == "Docker" && links.SailFrom(n.Scene) != null))
        {
            if (npc.Options.Any(o => o.Action == DialogueAction.Sail)) continue;
            npc.Options.Insert(0, new DialogueOption { Action = DialogueAction.Sail, Text = "Set sail" });
            if (npc.Shop == null && !npc.Options.Any(o => o.Action == DialogueAction.Trade))
            {
                npc.Shop = new() { [ViewId.Provision] = ["IDName00004590"] };
                npc.Options.Insert(1, new DialogueOption { Action = DialogueAction.Trade, Text = "Buy provisions" });
            }
        }
    }

    // Bertrand, 0.70's Jeweler of Tortue City, had tasks only, and the gems of the 10.5 ships and of the colonies came from nowhere once
    // tasks 78 and 130 were done. He sells the three [ours]; ShopPrice in items.json.
    private const int JewelerOfTortue = 28093;

    public static void JewelerGems(IReadOnlyDictionary<int, NpcDefinition> npcs)
    {
        if (!npcs.TryGetValue(JewelerOfTortue, out NpcDefinition? jeweler) || jeweler.Shop != null) return;
        jeweler.Shop = new() { [ViewId.ShopItem] = ["IDName_CJ002053", "IDName_CJ002054", "IDName_CJ002055"] };
        jeweler.Options.Insert(0, new DialogueOption { Action = DialogueAction.Trade, Text = "Trade" });
    }

    // Crete Inland [estimate]: move two pairs out of the western cluster to open ground
    // along the eastern trails. Leave the dock, arrival area, treasure guards and king alone.
    public static void CretePatrols(IEnumerable<MonsterDefinition> monsters)
    {
        var pirates = monsters.Where(m => m.Scene == 1505999 && m.SummonedBy.Length == 0).ToList();
        PlacePair("Pirate Swordsman", new(87, 13.10f, 26), new(95, 13.23f, 30));
        PlacePair("Pirate Saberer", new(125, 14.41f, -53), new(133, 14.41f, -55));

        void PlacePair(string name, Vector3 first, Vector3 second)
        {
            var pack = pirates.Where(m => m.Name == name).OrderBy(m => m.Id).ToList();
            if (pack.Count < 4) return;
            (pack[0].X, pack[0].Y, pack[0].Z) = (first.X, first.Y, first.Z);
            (pack[1].X, pack[1].Y, pack[1].Z) = (second.X, second.Y, second.Z);
        }
    }

    /// <summary>0.70 Giant Ship and vault. Checked against the walk patches and the visible
    /// decks and treasure platform. The client calls object 4000223 IDName00000578 (Treasure Chest).</summary>
    public static void HurricaneIsland(IEnumerable<MonsterDefinition> monsters, IEnumerable<NpcDefinition> npcs)
    {
        // The generated bosses were next to each other on the log leading to the ship.
        foreach (var m in monsters.Where(m => m.Scene == 1601024))
        {
            if (m.Boss == "hurricane-5f") (m.X, m.Y, m.Z) = (-240, 18.74f, 23);
            else if (m.Boss == "hurricane-5f-catalina") (m.X, m.Y, m.Z) = (-213, 14.4f, 44);
            else if (m.Name == "Manic Hound") (m.X, m.Y, m.Z) = (-215, 14.4f, 46);
        }
        foreach (var chest in npcs.Where(n => n.Scene == 1601025 && n.Extra.Any(o => o.Option == 607)))
        {
            chest.Model = 4000223;
            (chest.X, chest.Y, chest.Z) = chest.Name switch
            {
                "Treasure Chest (entrance)" => (18f, 9.72f, -17f),
                "Treasure Chest 1" => (-19f, 19.98f, -41f),
                "Treasure Chest 2" => (-16f, 19.54f, -38f),
                "Treasure Chest 3" => (-10f, 19.28f, -38f),
                "Treasure Chest 4" => (-7f, 19.4f, -41f),
                _ => (chest.X, chest.Y, chest.Z)
            };
        }
    }

    /// <summary>One load-time placement repair: what moved (or was placed) where, and why.</summary>
    public sealed record PlacementFix(int Monster, string Name, int Scene, string Kind, float FromX, float FromZ, float ToX, float ToZ, int ToScene = 0);

    /// <summary>Kinds of &lt;see cref="PlacementFix"/&gt;.</summary>
    public const string Spread = "spread", Placed = "placed", Snapped = "off blocked ground", Grounded = "set onto the ground", OutOfTown = "out of town", OutOfTownScene = "out of a town scene";

    /// <summary>Ground kept clear around NPCs and the map's npc / person / building marks: the town [server].</summary>
    public const float TownRadius = 20f;

    /// <summary>Ground kept clear around scene links (doors, exits) and their arrival points [server].</summary>
    public const float GateRadius = 12f;

    /// <summary>Monsters of one kind standing this close (chained) form one pack.</summary>
    public const float PackLink = 12f;

    /// <summary>Distance between monsters that shared one spot [server].</summary>
    public const float StackSpread = 1.6f;

    public static int SpreadStacked(Dictionary<int, MonsterDefinition> monsters, List<PlacementFix>? fixes = null)
    {
        int moved = 0;
        foreach (var group in monsters.Values.GroupBy(m => (m.Scene, X: MathF.Round(m.X, 2), Z: MathF.Round(m.Z, 2))).Where(g => g.Count() > 1))
        {
            int k = 0;
            foreach (MonsterDefinition monster in group.OrderBy(m => m.Id).Skip(1))
            {
                k++;
                float angle = k * 2.399963f; // golden angle: no two land on one ring point
                float radius = StackSpread * MathF.Sqrt(k);
                float fromX = monster.X, fromZ = monster.Z;
                monster.X += radius * MathF.Cos(angle);
                monster.Z += radius * MathF.Sin(angle);
                fixes?.Add(new PlacementFix(monster.Id, monster.Name, monster.Scene, Spread, fromX, fromZ, monster.X, monster.Z));
                moved++;
            }
        }
        return moved;
    }

    /// <summary>
    /// The Cave of Flames (CJ602303) gets the namelist's sealed fire wolves (FightNpc03001 "Sealed Firewolf"), the unnamed
    /// 1602201 cave lizards; models, levels, stats and counts [server, low]: the 0.70 data names nobody who lives there.
    /// </summary>
    public static int FillEmptyInstances(EmulatorSettings settings, SceneFiles scenes, Dictionary<int, MonsterDefinition> monsters, List<PlacementFix>? fixes = null)
    {
        int added = 0;
        int before = monsters.Count;
        var known = monsters.Keys.ToHashSet();
        added += Fill(settings, scenes, monsters, 1602303, 990_000, 8, i => new MonsterDefinition
        {
            Model = 3300039, Name = i == 0 ? "Sealed Firewolf Leader" : "Sealed Firewolf", Level = i == 0 ? 100 : 95,
            Hp = i == 0 ? 12000 : 3600, Attack = i == 0 ? 440 : 380, Defence = i == 0 ? 160 : 130, Hit = 220, Dodge = 95,
            Aggressive = true, Gold = 6000, GoldMax = 8000, Loot = "research:Guardian Firewolf",
        }, allowOccupied: true); // the Hydra (research-070, generated) holds the central platform; the wolves guard the cave
        // "Warriors' Confrontation (Level 80)" (journal 696) asks for Hilton Lace, whom no 0.70 data places: he waits on the
        // deck of the Giant Ship (Hurricane Island 5F) with a pirate's body [server, low].
        if (!monsters.Values.Any(m => m.Name.Equals("Hilton Lace", StringComparison.OrdinalIgnoreCase)))
            added += Fill(settings, scenes, monsters, 1601024, 990_200, 1, _ => new MonsterDefinition
            {
                Model = 3324018, Name = "Hilton Lace", Level = 95, Hp = 9000, Attack = 360, Defence = 120, Hit = 200, Dodge = 80,
                Aggressive = true, Gold = 5000, GoldMax = 7000,
            }, allowOccupied: true);
        added += Fill(settings, scenes, monsters, 1602201, 990_100, 8, i => new MonsterDefinition
        {
            // HP and kill EXP of the research Cave Lizard: 655 / 6,024 (2005 17173 table, research gaps3_land_monster_hp [high]).
            Model = 3205156, Name = "Cave Lizard", Level = 41, Hp = 655, KillExp = 6024, PoisonLevel = 0, RespawnSeconds = 45, Attack = 45, Defence = 12, Hit = 122, Dodge = 41,
            Aggressive = true, Gold = 460, GoldMax = 536, Loot = "research:Cave Lizard",
        });
        // The companies' stories (docs/design/company-quests-facts.md), our own: six smugglers of "The Beirut Boat" and one to
        // spare. They start no fight, and their values lie between the Tomb Raiders (26) and the bears (32) [design].
        added += Fill(settings, scenes, monsters, 1030008, 990_300, 7, i => new MonsterDefinition
        {
            Model = i % 2 == 0 ? 3205069 : 3205066, Name = "Beirut Smuggler", Level = SmugglerLevel, Hp = SmugglerHp, KillExp = SmugglerExp, RespawnSeconds = 45, Attack = SmugglerAttack, Defence = SmugglerDefence,
            Hit = SmugglerHit, Dodge = SmugglerDodge, Aggressive = false, Gold = SmugglerGold, GoldMax = SmugglerGoldMax,
        });
        foreach (MonsterDefinition monster in monsters.Values.Where(m => !known.Contains(m.Id)))
            fixes?.Add(new PlacementFix(monster.Id, monster.Name, monster.Scene, Placed, monster.X, monster.Z, monster.X, monster.Z));
        return added;
    }

    private static int Fill(EmulatorSettings settings, SceneFiles scenes, Dictionary<int, MonsterDefinition> monsters, int scene, int firstId, int count,
        Func<int, MonsterDefinition> make, bool allowOccupied = false)
    {
        if (!scenes.Exists(scene) || (!allowOccupied && monsters.Values.Any(m => m.Scene == scene))) return 0;
        Vector3 centre = scenes.SpawnPoint(scene);
        NavGrid? grid = null;
        try { grid = SceneNavigation.ForMovement(settings.ResourcePath, scene, atSea: false); }
        catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException) { }
        // On open ground with room, feet on the walk surface, apart from each other and from what already stands there
        // (MonsterGround); the cave lizards of 1602201 had floated 6 m on the spawn point's height.
        SpawnGround? ground = MonsterGround.Of(settings, scene);
        Dictionary<int, float> heights = GeneratedContent.CreatureHeights(settings);
        var taken = monsters.Values.Where(m => m.Scene == scene && m.SummonedBy.Length == 0).Select(m => (m.X, m.Z)).ToList();
        int added = 0;
        var firsts = new Dictionary<string, (float X, float Z)>();   // the first of each name: the others stand where they can walk to it (SpawnAudit's pack rule)
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.399963f, radius = 6f + 3f * MathF.Sqrt(i);
            float x = centre.X + radius * MathF.Cos(angle), z = centre.Z + radius * MathF.Sin(angle), y = centre.Y;
            MonsterDefinition monster = make(i);
            float clearance = MonsterGround.Clearance(heights, monster.Model);
            if (ground != null)
            {
                if (ground.Nearest(x, z, clearance, (px, pz) => taken.All(t => (t.X - px) * (t.X - px) + (t.Z - pz) * (t.Z - pz) >= (clearance + 0.5f) * (clearance + 0.5f)) && WithPack(monster.Name, px, pz), 40f) is not { } spot) continue;
                (x, y, z) = (spot.X, spot.Y, spot.Z);
            }
            else if (grid != null && !grid.IsWalkable(x, z))
            {
                if (grid.NearestWalkable(x, z, 30) is not { } open) continue;
                (x, z) = open;
            }
            taken.Add((x, z));
            firsts.TryAdd(monster.Name, (x, z));
            monster.Id = firstId + i;
            monster.Scene = scene;
            monster.X = x;
            monster.Y = y;
            monster.Z = z;
            monsters[monster.Id] = monster;
            added++;
        }
        Log.Info("Content", $"scene {scene}: {added} monsters placed (empty instance)");
        return added;

        // not behind a rock from the first of its name: a wolf of 1602303 stood 12 m from its pack and 39 m round
        bool WithPack(string name, float px, float pz)
        {
            if (!firsts.TryGetValue(name, out var first)) return true;
            float straight = MathF.Sqrt((first.X - px) * (first.X - px) + (first.Z - pz) * (first.Z - pz));
            return ground!.WalkDistance(first.X, first.Z, px, pz, SpawnAudit.PackReach) is { } walk && walk <= straight * 1.5f + 4f;
        }
    }

    /// <summary>
    /// The load-time ground check (MonsterGround / <see cref="SpawnGround"/>, the same test ContentGen's last pass applies to
    /// the generated spawns): every land monster must stand on open ground of its scene's walk grid with room for its size
    /// (from the creature model's height: 1 m, 2 m over 3 m tall, 3 m over 6 m), no scene geometry through its body, its feet
    /// on the walk surface, on ground the scene's entry points reach and not on top of another monster. A monster whose only
    /// fault is its height is set onto the ground; any other moves to the nearest good spot [server; Hurricane Island beach's
    /// Ancient T-Rex stood in a rock, playthrough 2026-12-05]. Returns the monsters moved or set down.
    /// </summary>
    public static int SnapToOpenGround(EmulatorSettings settings, Dictionary<int, MonsterDefinition> monsters, Func<int, bool> isSea, List<PlacementFix>? fixes = null)
    {
        Dictionary<int, float> heights = GeneratedContent.CreatureHeights(settings);
        int moved = 0;
        foreach (IGrouping<int, MonsterDefinition> scene in monsters.Values.GroupBy(m => m.Scene).OrderBy(g => g.Key))
        {
            if (isSea(scene.Key)) continue;
            SpawnGround? ground = MonsterGround.Of(settings, scene.Key);
            if (ground == null) continue;
            var placed = new List<(float X, float Z, float Clearance, string Key)>();
            bool Free(float x, float z, float clearance, string key)
                => placed.All(p => p.Key != key || (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) >= MathF.Pow(0.5f * (p.Clearance + clearance) + 0.3f, 2));
            foreach (MonsterDefinition monster in scene.OrderBy(m => m.Id))
            {
                float clearance = MonsterGround.Clearance(heights, monster.Model);
                string key = monster.SummonedBy;
                SpawnGround.Fault fault = ground.Check(monster.X, monster.Z, monster.Y, clearance);
                bool free = Free(monster.X, monster.Z, clearance, key);
                if (fault == SpawnGround.Fault.None && free)
                {
                    placed.Add((monster.X, monster.Z, clearance, key));
                    continue;
                }
                if (free && fault is SpawnGround.Fault.Floating or SpawnGround.Fault.Buried && ground.FloorAt(monster.X, monster.Z) is float floor
                    && ground.Check(monster.X, monster.Z, floor, clearance) == SpawnGround.Fault.None)
                {
                    Log.Debug("Content", $"{monster.Name} ({monster.Id}, scene {monster.Scene}) set onto the ground: y {monster.Y:F1} -> {floor:F1}");
                    fixes?.Add(new PlacementFix(monster.Id, monster.Name, monster.Scene, Grounded, monster.X, monster.Z, monster.X, monster.Z));
                    monster.Y = floor;
                    placed.Add((monster.X, monster.Z, clearance, key));
                    moved++;
                    continue;
                }
                (float X, float Z, float Y)? found = ground.Nearest(monster.X, monster.Z, clearance, (x, z) => Free(x, z, clearance, key), 60f)
                    ?? ground.Nearest(monster.X, monster.Z, clearance, null, 60f);
                if (found is not { } spot)
                {
                    Log.Warn("Content", $"{monster.Name} ({monster.Id}, scene {monster.Scene}) at ({monster.X:F1}, {monster.Z:F1}): {fault}, no open ground within 60 m");
                    placed.Add((monster.X, monster.Z, clearance, key));
                    continue;
                }
                Log.Debug("Content", $"{monster.Name} ({monster.Id}, scene {monster.Scene}) moved off blocked ground ({monster.X:F1}, {monster.Z:F1}): {(free ? fault.ToString() : "stacked")} -> ({spot.X:F1}, {spot.Z:F1})");
                fixes?.Add(new PlacementFix(monster.Id, monster.Name, monster.Scene, Snapped, monster.X, monster.Z, spot.X, spot.Z));
                monster.X = spot.X;
                monster.Y = spot.Y;
                monster.Z = spot.Z;
                placed.Add((spot.X, spot.Z, clearance, key));
                moved++;
            }
        }
        return moved;
    }

    /// <summary>Room a creature needs around its spot (m), by the model's height [server].</summary>
    public static float Clearance(float height) => height > 6f ? 3f : height > 3f ? 2f : 1f;

    /// <summary>The spot and every point on a ring of the clearance around it (8 directions, two radii) lie on open ground.</summary>
    public static bool HasRoom(NavGrid grid, float x, float z, float clearance)
    {
        if (!grid.IsWalkable(x, z)) return false;
        for (int ring = 1; ring <= 2; ring++)
        {
            float r = clearance * ring / 2f;
            for (int i = 0; i < 8; i++)
            {
                float a = i * MathF.PI / 4f;
                if (!grid.IsWalkable(x + r * MathF.Cos(a), z + r * MathF.Sin(a))) return false;
            }
        }
        return true;
    }

    /// <summary>The nearest point (searched outwards ring by ring, up to 60 m) with room for the clearance, or null.</summary>
    public static (float X, float Z)? RoomNear(NavGrid grid, float x, float z, float clearance, float maxDistance = 60f)
    {
        float step = Math.Max(0.5f, grid.CellSize);
        for (float r = step; r <= maxDistance; r += step)
        {
            int count = Math.Max(8, (int)(2 * MathF.PI * r / step));
            for (int i = 0; i < count; i++)
            {
                float a = i * 2f * MathF.PI / count;
                float px = x + r * MathF.Cos(a), pz = z + r * MathF.Sin(a);
                if (HasRoom(grid, px, pz, clearance)) return (px, pz);
            }
        }
        return null;
    }

    /// <summary>
    /// The walk grid that bounds land monsters in a scene: the movement grid on land, else (an island scene walked at sea
    /// level, whose walk patch &lt;see cref="SceneNavigation"/&gt; leaves unconstrained for players) the walk patch grid itself;
    /// null without a walk patch.
    /// </summary>
    public static NavGrid? LandGrid(EmulatorSettings settings, int scene) => SceneNavigation.ForLand(settings.ResourcePath, scene);

    /// <summary>A spot the town keeps: its centre, the clear radius and what stands there.</summary>
    public sealed record TownSpot(float X, float Z, float Radius, string What);

    /// <summary>
    /// The town of a scene: its NPCs and the map's npc / person / building marks (&lt;see cref="TownRadius"/&gt;), scene links
    /// (doors, exits) and the arrival points of links into the scene (&lt;see cref="GateRadius"/&gt;).
    /// </summary>
    public static List<TownSpot> TownSpots(int scene, IEnumerable<NpcDefinition> npcs, SceneLinkData links, IReadOnlyDictionary<int, GeneratedContent.SceneSummary> scenes)
    {
        var spots = new List<TownSpot>();
        // Seasonal event NPCs (GameEvents, placed after these fixes) do not make a town.
        foreach (NpcDefinition npc in npcs) if (npc.Scene == scene && npc.Event.Length == 0) spots.Add(new TownSpot(npc.X, npc.Z, TownRadius, "NPC " + npc.Name));
        if (scenes.TryGetValue(scene, out GeneratedContent.SceneSummary? summary))
            foreach (GeneratedContent.SceneMark mark in summary.Marks)
                if (mark.Kind is "npc" or "person" or "building") spots.Add(new TownSpot(mark.X, mark.Z, TownRadius, $"{mark.Kind} {mark.Text}"));
        foreach (SceneLink link in links.Links)
        {
            if (link.Scene == scene && !link.Sail) spots.Add(new TownSpot(link.X, link.Z, GateRadius, "link " + link.Name));
            if (link.TargetScene == scene && link.TargetScene != link.Scene) spots.Add(new TownSpot(link.TargetX, link.TargetZ, GateRadius, "arrival from " + link.Scene));
        }
        return spots;
    }

    /// <summary>The town spot whose clear ground (plus a margin) holds the point, or null.</summary>
    public static TownSpot? InTown(IEnumerable<TownSpot> spots, float x, float z, float margin = 0f)
        => spots.FirstOrDefault(s => (s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z) < (s.Radius + margin) * (s.Radius + margin));

    /// <summary>Monsters of one name standing within &lt;see cref="PackLink"/&gt; of each other (chained): the packs of a scene.</summary>
    public static List<List<MonsterDefinition>> Packs(IEnumerable<MonsterDefinition> monsters)
    {
        var packs = new List<List<MonsterDefinition>>();
        foreach (IGrouping<string, MonsterDefinition> kind in monsters.GroupBy(m => m.Name))
        {
            var left = kind.OrderBy(m => m.Id).ToList();
            while (left.Count > 0)
            {
                var pack = new List<MonsterDefinition> { left[0] };
                left.RemoveAt(0);
                for (int i = 0; i < pack.Count; i++)
                {
                    MonsterDefinition a = pack[i];
                    foreach (MonsterDefinition b in left.Where(b => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z) <= PackLink * PackLink).ToList())
                    {
                        pack.Add(b);
                        left.Remove(b);
                    }
                }
                packs.Add(pack);
            }
        }
        return packs.OrderBy(p => p.Min(m => m.Id)).ToList();
    }

    /// <summary>
    /// Packs in a town scene (city, interior) move to their place's suburb; packs with a member on a town's clear ground (beside
    /// NPCs, buildings, doors, arrival points) move as a whole to the nearest open ground outside it, each member with room for
    /// its size [server: towns are safe ground; AUDIT of monster placement, Dec 2026]. Returns the monsters moved.
    /// </summary>
    public static int KeepOutOfTowns(EmulatorSettings settings, Dictionary<int, MonsterDefinition> monsters, IReadOnlyCollection<NpcDefinition> npcs, Func<int, bool> isSea,
        List<PlacementFix>? fixes = null)
    {
        Dictionary<int, GeneratedContent.SceneSummary> scenes = GeneratedContent.SceneSummaries(settings);
        SceneLinkData links = SceneLinks.Load(settings);
        Dictionary<int, float> heights = GeneratedContent.CreatureHeights(settings);
        int moved = 0;
        foreach (IGrouping<int, MonsterDefinition> group in monsters.Values.GroupBy(m => m.Scene).OrderBy(g => g.Key).ToList())
        {
            int scene = group.Key;
            if (isSea(scene)) continue;
            // A town scene keeps no monsters: they go to the wild scene of the same port (x999), near its spawn point.
            if (scenes.TryGetValue(scene, out GeneratedContent.SceneSummary? summary) && summary.Kind is "city" or "interior")
            {
                int wild = scene / 1000 * 1000 + 999;
                if (!scenes.ContainsKey(wild) || wild == scene) continue;
                moved += Relocate(group.ToList(), wild, OutOfTownScene);
                continue;
            }
            moved += KeepPacksOut(group.ToList(), scene, OutOfTown);
        }
        return moved;

        int Relocate(List<MonsterDefinition> list, int target, string kind)
        {
            foreach (MonsterDefinition monster in list) monster.Scene = target;
            // Placed around the wild scene's centre first, then out of its town like any other pack.
            NavGrid? grid = LandGrid(settings, target);
            var centre = grid != null ? grid.Center(grid.Width / 2, grid.Height / 2) : (list[0].X, list[0].Z);
            int k = 0;
            foreach (MonsterDefinition monster in list)
            {
                float fromX = monster.X, fromZ = monster.Z;
                float angle = k * 2.399963f, radius = 3f * MathF.Sqrt(k++);
                (monster.X, monster.Z) = (centre.Item1 + radius * MathF.Cos(angle), centre.Item2 + radius * MathF.Sin(angle));
                if (grid?.NearestWalkable(monster.X, monster.Z, 64) is { } open) (monster.X, monster.Z) = open;
                fixes?.Add(new PlacementFix(monster.Id, monster.Name, list[0].Scene, kind, fromX, fromZ, monster.X, monster.Z, target));
            }
            return list.Count + KeepPacksOut(monsters.Values.Where(m => m.Scene == target).ToList(), target, OutOfTown);
        }

        int KeepPacksOut(List<MonsterDefinition> list, int scene, string kind)
        {
            List<TownSpot> town = TownSpots(scene, npcs, links, scenes);
            if (town.Count == 0) return 0;
            NavGrid? grid = LandGrid(settings, scene);
            int count = 0;
            foreach (List<MonsterDefinition> pack in Packs(list))
            {
                // Treasure guardians rise around their dig spot when it is dug, wherever it lies.
                if (pack.All(m => m.SummonedBy.StartsWith("treasure:", StringComparison.Ordinal))) continue;
                if (pack.All(m => InTown(town, m.X, m.Z) == null)) continue;
                float cx = pack.Average(m => m.X), cz = pack.Average(m => m.Z);
                float spread = pack.Max(m => MathF.Sqrt((m.X - cx) * (m.X - cx) + (m.Z - cz) * (m.Z - cz)));
                float clearance = pack.Max(m => Clearance(heights.TryGetValue(m.Model, out float h) ? h : 0f));
                bool Open(float x, float z, float margin) => InTown(town, x, z, margin) == null && (grid == null || HasRoom(grid, x, z, clearance));
                (float X, float Z)? centre = Search(cx, cz, (x, z) => Open(x, z, spread + 2f), 200f);
                if (centre is not { } target) { Log.Warn("Content", $"scene {scene}: no open ground outside the town for the {pack[0].Name} pack"); continue; }
                foreach (MonsterDefinition monster in pack)
                {
                    float fromX = monster.X, fromZ = monster.Z;
                    float x = target.X + monster.X - cx, z = target.Z + monster.Z - cz;
                    if (!Open(x, z, 0f) && Search(x, z, (px, pz) => Open(px, pz, 0f), 40f) is { } near) (x, z) = near;
                    monster.X = x;
                    monster.Z = z;
                    fixes?.Add(new PlacementFix(monster.Id, monster.Name, scene, kind, fromX, fromZ, x, z));
                    count++;
                }
                Log.Debug("Content", $"scene {scene}: {pack.Count} x {pack[0].Name} moved out of town ({cx:F1}, {cz:F1}) -> ({target.X:F1}, {target.Z:F1})");
            }
            return count;
        }
    }

    /// <summary>The nearest point (rings outwards, 2 m apart) the test accepts, within maxDistance; the start itself first.</summary>
    private static (float X, float Z)? Search(float x, float z, Func<float, float, bool> ok, float maxDistance)
    {
        if (ok(x, z)) return (x, z);
        for (float r = 2f; r <= maxDistance; r += 2f)
        {
            int count = Math.Max(12, (int)(2 * MathF.PI * r / 2f));
            for (int i = 0; i < count; i++)
            {
                float a = i * 2f * MathF.PI / count;
                float px = x + r * MathF.Cos(a), pz = z + r * MathF.Sin(a);
                if (ok(px, pz)) return (px, pz);
            }
        }
        return null;
    }
}
