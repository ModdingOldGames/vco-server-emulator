using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>
/// City guards at the gates of the suburbs (backlog GUARD-01; tester rc8: "There are no Guard NPCs with high health at the Gates
/// and patrolling (You could had been killed by them when attacking other players or force attacking nations ... and getting a
/// bounty on you)").
/// Evidence: the 2007 English FAQ "notorious ... attacked by NPC and put into prison" [2007]; the 0.70 namelist has the guard
/// ranks (IDName00004994 Guard, 00004995 Detective, 00004996 Soldier, 00004997 Imperial Guard, 00011055 Intern guarder,
/// 00011057 Picked Guarder) and a guard weapon (00004999 "Special Fire Gun for Guards") [high: names]. No scene of the 0.70
/// client places a guard, so the posts, the look, the numbers and the patrols are [estimate]: two guards beside each walk-in
/// gate from the city (or its dock) into its suburb and two a little further out on the road, each walking a few metres round its post
/// (World.Wander). Town guards (owner decision 2026-12-21, docs/research/town-guards.md): the BBO posts of the cities and docks
/// stand too (InstallTownPosts); a town guard is talked to like an NPC by an honest captain and fights only marked ones. Look by city
/// (GuardLooks): the soldier BBO shows there, else the one of the city's culture, each with the 0.70 Musket mesh (4000191) in the right hand
/// and the long-gun stance and clips (ActionSet 6); a guard shoots from GuardShotReach, a pikeman (GuardPikeModels) runs up and thrusts at melee reach. The arrest itself is the existing one (ClientSession.Pvp Arrest: prison term, notoriety cleared).
/// </summary>
public static partial class CityGuards
{
    /// <summary>Monster ids of the guards: 890000 up (the generated monsters end below 102000; gathering objects start at 900000).</summary>
    public const int FirstId = 890_000;

    /// <summary>A guard post seen on the live BBO server (generated/guards.json, Generator.BboSpawns070).</summary>
    public sealed class Post
    {
        public int Scene { get; set; }
        public string Name { get; set; } = "Guard";
        /// <summary>0 = the look of the city (GuardLooks).</summary>
        public int Model { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public int Facing { get; set; } = -1;
        /// <summary>Beat walked (m); negative = holds the post.</summary>
        public float WanderRadius { get; set; }
        /// <summary>Placed by hand (Generator GuardPostMoves): stands exactly there, on open ground with HandPostClearance.</summary>
        public bool Hand { get; set; }
        public string Source { get; set; } = "";
    }

    private sealed class PostFile
    {
        /// <summary>Scenes the BBO survey saw guards in: the gate guess is not used there.</summary>
        public List<int> Surveyed { get; set; } = [];
        public List<Post> Posts { get; set; } = [];
    }

    /// <summary>The BBO guard posts (empty without generated/guards.json).</summary>
    public static (List<Post> Posts, HashSet<int> Surveyed) LoadPosts(EmulatorSettings settings)
    {
        string path = Path.Combine(GeneratedContent.Folder(settings), "guards.json");
        if (!File.Exists(path)) return ([], []);
        try
        {
            PostFile? file = System.Text.Json.JsonSerializer.Deserialize<PostFile>(File.ReadAllText(path), new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return (file?.Posts ?? [], (file?.Surveyed ?? []).ToHashSet());
        }
        catch (System.Text.Json.JsonException)
        {
            return ([], []);
        }
    }

    /// <summary>The town posts placed and skipped, with the reason per skipped post.</summary>
    public sealed class TownReport
    {
        public int Placed { get; set; }
        public Dictionary<int, int> PlacedByScene { get; } = [];
        public List<string> Skipped { get; } = [];
    }

    /// <summary>A town post may move this far onto open ground (the generator already put it on the walk grid within 6 m).</summary>
    public const float TownPostSlack = 3f;

    /// <summary>Room (m) a hand-placed post needs round it: a narrow landing between columns has less than a creature's clearance.</summary>
    public const float HandPostClearance = 0.45f;

    /// <param name="report">Filled with what was done with the town posts (GameData.TownGuardReport: docs, tests).</param>
    /// <param name="patrols">Filled with the patrol routes laid out (GameData.PatrolReport: docs, tests).</param>
    /// <param name="combat">The monsters' beat and aggro reach: patrols keep clear of them (MonsterZones); default rules when null.</param>
    public static int Install(EmulatorSettings settings, SceneLinkData links, Dictionary<int, MonsterDefinition> monsters, PvpRules rules,
        IReadOnlyDictionary<int, NpcDefinition>? npcs = null, TownReport? report = null, PatrolReport? patrols = null, CombatRuleSet? combat = null)
    {
        report ??= new TownReport();
        patrols ??= new PatrolReport();
        if (!rules.CityGuards) return 0;
        int id = FirstId, placed = 0;
        // 1. the posts BBO shows in the suburbs (docs/research/bbo-atlas-spawns.md), not in the safe or pirate scenes; the city
        // and dock posts follow below (InstallTownPosts)
        (List<Post> bboPosts, HashSet<int> surveyed) = LoadPosts(settings);
        var looks = new GuardLooks(settings, rules, bboPosts);
        surveyed.RemoveWhere(scene => scene % 1000 != 999);
        foreach (Post post in bboPosts.Where(p => p.Scene % 1000 == 999 && !rules.SafeGroups.Contains(p.Scene / 1000) && !rules.PirateHavenGroups.Contains(p.Scene / 1000)))
        {
            int group = post.Scene / 1000;
            monsters[id] = Guard(id++, post.Scene, looks.Of(group, post.Model),
                post.Name, post.X, post.Y, post.Z, rules, post.Facing, post.WanderRadius);
            placed++;
        }
        // 2. the gate guess for the suburbs BBO shows no guards in
        // the walk-in gate from the city (or, where the suburb lies beyond the port as at Athens, from the dock) into a suburb
        // (not the jungle, inland or tomb exits that also use the xxx999 scenes)
        foreach (SceneLink gate in links.Links.Where(link => !link.Sail && link.Scene % 1000 is 1 or 2 && link.TargetScene == link.Scene / 1000 * 1000 + 999
                     && link.Name.Contains("Suburb", StringComparison.OrdinalIgnoreCase))
                     .GroupBy(link => link.TargetScene).Select(group => group.OrderBy(link => link.Scene).First()).OrderBy(link => link.TargetScene))
        {
            int suburb = gate.TargetScene, group = suburb / 1000;
            if (rules.SafeGroups.Contains(group) || rules.PirateHavenGroups.Contains(group) || surveyed.Contains(suburb)) continue;
            float ax = gate.TargetX, az = gate.TargetZ;
            var ground = MonsterGround.Of(settings, suburb);
            // the road out of the gate: of 16 directions the one with the longest open run on the walk grid (the arrival
            // stands at the gate door, so the link positions say nothing about the way the road runs)
            (float dx, float dz) = ground != null ? Road(ground.Grid, ax, az) : (1f, 0f);
            float px = -dz, pz = dx;
            (float Ahead, float Side, int Rank)[] posts =
            [
                (4f, 2.5f, 0), (4f, -2.5f, 0),
                (rules.GuardPatrolDistance, 4f, 1), (rules.GuardPatrolDistance, -4f, 1),
            ];
            foreach ((float ahead, float side, int rank) in posts)
            {
                float x = ax + dx * ahead + px * side, z = az + dz * ahead + pz * side;
                if (ground != null)
                {
                    // the nearest open ground; a post in a wall or over a cliff moves back toward the gate
                    (float X, float Z)? open = null;
                    for (float step = ahead; step >= 1f && open == null; step -= 3f)
                        open = Open(ground.Grid, ax + dx * step + px * side, az + dz * step + pz * side);
                    if (open == null) continue;
                    (x, z) = open.Value;
                }
                monsters[id] = Guard(id++, suburb, looks.Of(group),
                    rank == 0 ? "Guard" : "Soldier", x, gate.TargetY, z, rules, -1, 0f);
                placed++;
            }
        }
        // 3. the town posts BBO shows in the cities and docks
        if (rules.TownGuards) placed += InstallTownPosts(settings, links, monsters, rules, looks, npcs, bboPosts, report, ref id);
        // 4. patrols walking the streets, squares and quays of the towns with town guards (owner decision 2026-12-21)
        if (rules.TownGuards && rules.GuardPatrols)
            placed += InstallPatrols(settings, links, monsters, rules, looks, combat ?? new CombatRuleSet(), npcs, report.PlacedByScene.Keys, patrols, ref id);
        return placed;
    }

    /// <summary>
    /// The guard posts BBO shows in the cities and docks (generated/guards.json; owner decision 2026-12-21: guards in the towns
    /// fight PvP-marked captains). Only in guarded scenes (PvpRules.Guarded: not the safe groups, not the pirates' haven). A post
    /// is skipped where our map does not fit BBO's (Quanzhou Port and Zhigu Port are laid out differently; the generator already
    /// dropped posts with no walk grid within 6 m): no open ground with room for the body within TownPostSlack, a part of the
    /// grid no entry reaches (a roof, a wall top), in a walk-in exit (the guard would take the door's click), or on an NPC.
    /// </summary>
    private static int InstallTownPosts(EmulatorSettings settings, SceneLinkData links, Dictionary<int, MonsterDefinition> monsters, PvpRules rules, GuardLooks looks,
        IReadOnlyDictionary<int, NpcDefinition>? npcs, List<Post> posts, TownReport report, ref int id)
    {
        Dictionary<int, float> heights = GeneratedContent.CreatureHeights(settings);
        var standing = new List<(int Scene, float X, float Z)>();
        foreach (Post post in posts.Where(p => p.Scene % 1000 != 999).OrderBy(p => p.Scene).ThenBy(p => p.X).ThenBy(p => p.Z))
        {
            int group = post.Scene / 1000;
            if (!rules.Guarded(post.Scene, pirate: false) || rules.PirateHavenGroups.Contains(group))
            {
                report.Skipped.Add($"{post.Scene} ({post.X:0.#}, {post.Z:0.#}): not a guarded town scene");
                continue;
            }
            int model = looks.Of(group, post.Model);
            float x = post.X, y = post.Y, z = post.Z;
            if (MonsterGround.Of(settings, post.Scene) is { } ground)
            {
                float clearance = MonsterGround.Clearance(heights, model);
                if (post.Hand)
                {
                    if (ground.Check(x, z, y, HandPostClearance) is var handFault and not OpenVCO.Formats.Navigation.SpawnGround.Fault.None)
                    {
                        report.Skipped.Add($"{post.Scene} ({post.X:0.#}, {post.Z:0.#}): hand-placed post {handFault}");
                        continue;
                    }
                }
                else if (ground.Check(x, z, y, clearance) != OpenVCO.Formats.Navigation.SpawnGround.Fault.None)
                {
                    if (ground.Nearest(x, z, clearance, null, TownPostSlack) is not { } open)
                    {
                        report.Skipped.Add($"{post.Scene} ({post.X:0.#}, {post.Z:0.#}): {ground.Check(x, z, y, clearance)}, no open ground within {TownPostSlack:0} m");
                        continue;
                    }
                    (x, z, y) = (open.X, open.Z, open.Y);
                    if (ground.Check(x, z, y, clearance) is var fault and not OpenVCO.Formats.Navigation.SpawnGround.Fault.None)
                    {
                        report.Skipped.Add($"{post.Scene} ({post.X:0.#}, {post.Z:0.#}): {fault}");
                        continue;
                    }
                }
            }
            // BBO's gate guards flank the gate between city and port: one standing inside our exit's trigger would take the
            // door's click, so it steps out beside it (ExitClearance past the edge), or is skipped when there is no ground there
            SceneLink? door = links.Links.FirstOrDefault(link => link.Scene == post.Scene && !link.Sail && Distance(link.X, link.Z, x, z) < Edge(link));
            if (door != null)
            {
                float d = Distance(door.X, door.Z, x, z);
                (float X, float Z, float Y)? beside = null;
                if (d > 0.1f && MonsterGround.Of(settings, post.Scene) is { } walk)
                {
                    float clearance = MonsterGround.Clearance(heights, model);
                    float bx = door.X + (x - door.X) / d * (Edge(door) + 0.2f), bz = door.Z + (z - door.Z) / d * (Edge(door) + 0.2f);
                    beside = walk.Nearest(bx, bz, clearance, (qx, qz) => Distance(door.X, door.Z, qx, qz) >= Edge(door), 2f);
                }
                if (beside is not { } outside || links.Links.Any(link => link.Scene == post.Scene && !link.Sail && Distance(link.X, link.Z, outside.X, outside.Z) < Edge(link)))
                {
                    report.Skipped.Add($"{post.Scene} ({post.X:0.#}, {post.Z:0.#}): in the exit '{door.Name}', no open ground beside it");
                    continue;
                }
                (x, z, y) = (outside.X, outside.Z, outside.Y);
            }
            // nobody arrives face to face with a guard (Tripoli Port: the step out of the gate ended on the arrival beside it)
            bool onArrival(float ax, float az) => links.Links.Any(link => link.TargetScene == post.Scene && Distance(link.TargetX, link.TargetZ, ax, az) < ArrivalClearance);
            if (onArrival(x, z) && MonsterGround.Of(settings, post.Scene)?.Nearest(x, z, MonsterGround.Clearance(heights, model), (qx, qz) => !onArrival(qx, qz)
                    && !links.Links.Any(link => link.Scene == post.Scene && !link.Sail && Distance(link.X, link.Z, qx, qz) < Edge(link)), TownPostSlack) is { } aside)
                (x, z, y) = (aside.X, aside.Z, aside.Y);
            NpcDefinition? npc = npcs?.Values.FirstOrDefault(n => n.Scene == post.Scene && Distance(n.X, n.Z, x, z) < 1.5f);
            if (npc != null)
            {
                report.Skipped.Add($"{post.Scene} ({post.X:0.#}, {post.Z:0.#}): on the NPC {npc.Name} ({npc.Id})");
                continue;
            }
            if (standing.Any(s => s.Scene == post.Scene && Distance(s.X, s.Z, x, z) < 0.8f))
            {
                report.Skipped.Add($"{post.Scene} ({post.X:0.#}, {post.Z:0.#}): on another guard");
                continue;
            }
            standing.Add((post.Scene, x, z));
            MonsterDefinition guard = Guard(id++, post.Scene, model, post.Name, x, y, z, rules, post.Facing, post.WanderRadius);
            guard.TownGuard = true;
            guard.HandPlaced = post.Hand;
            monsters[guard.Id] = guard;
            report.Placed++;
            report.PlacedByScene[post.Scene] = report.PlacedByScene.GetValueOrDefault(post.Scene) + 1;
        }
        return report.Placed;
    }

    /// <summary>How far from an exit's centre a guard must stand: its trigger radius and a metre (the door stays clickable).</summary>
    private static float Edge(SceneLink link) => Math.Max(link.Radius, 1.5f) + ExitClearance;

    /// <summary>Metres between an exit's trigger and a guard beside it.</summary>
    public const float ExitClearance = 1f;

    /// <summary>Metres between where a traveller arrives and a guard.</summary>
    public const float ArrivalClearance = 1.8f;

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>The guards (suburb and town) of a scene, cached per loaded data (the guards never change after the load).</summary>
    public static IReadOnlyList<MonsterDefinition> In(GameData data, int scene)
    {
        Dictionary<int, List<MonsterDefinition>> byScene = ByScene.GetValue(data, d => d.Monsters.Values.Where(m => m.Guard)
            .GroupBy(m => m.Scene).ToDictionary(g => g.Key, g => g.OrderBy(m => m.Id).ToList()));
        return byScene.TryGetValue(scene, out List<MonsterDefinition>? list) ? list : [];
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameData, Dictionary<int, List<MonsterDefinition>>> ByScene = new();

    /// <summary>Whether town guards stand in the scene: there they take a marked captain themselves instead of the arrest on
    /// entry (ClientSession.CheckGuards).</summary>
    public static bool TownGuardsIn(GameData data, int scene) => In(data, scene).Any(g => g.TownGuard);

    private static MonsterDefinition Guard(int id, int scene, int model, string name, float x, float y, float z, PvpRules rules, int facing, float wander) => new()
    {
        Id = id,
        Scene = scene,
        Model = model,
        Name = name,
        Level = rules.GuardLevel,
        Hp = rules.GuardHp,
        Reach = rules.GuardPikeModels.Contains(model) ? 0f : rules.GuardShotReach,
        Attack = rules.GuardAttack,
        Defence = rules.GuardDefence,
        Hit = rules.GuardHit,
        Dodge = rules.GuardDodge,
        RespawnSeconds = rules.GuardRespawnSeconds,
        KillExp = 0,
        PoisonLevel = 0,
        Aggressive = false,
        Flees = false,
        Guard = true,
        Loot = "none",
        Facing = facing,
        WanderRadius = wander,
        X = x,
        Y = y,
        Z = z,
    };

    /// <summary>Unit direction of the longest straight open run (up to 30 m) from the gate on the walk grid.</summary>
    private static (float X, float Z) Road(OpenVCO.Formats.Navigation.NavGrid grid, float x, float z)
    {
        (float X, float Z) best = (1f, 0f);
        float longest = -1f;
        for (int i = 0; i < 16; i++)
        {
            float a = i * MathF.PI / 8f, cx = MathF.Cos(a), cz = MathF.Sin(a), run = 0f;
            // the first two metres may still be the door's own cell
            for (float d = 2f; d <= 30f && grid.IsWalkable(x + cx * d, z + cz * d); d += 1f) run = d;
            if (run > longest) (longest, best) = (run, (cx, cz));
        }
        return best;
    }

    /// <summary>The nearest open cell of the walk grid within 6 m (null: none).</summary>
    private static (float X, float Z)? Open(OpenVCO.Formats.Navigation.NavGrid grid, float x, float z)
    {
        if (grid.IsWalkable(x, z)) return (x, z);
        for (float r = 1f; r <= 6f; r += 1f)
            for (int i = 0; i < 16; i++)
            {
                float a = i * MathF.PI / 8f, qx = x + r * MathF.Cos(a), qz = z + r * MathF.Sin(a);
                if (grid.IsWalkable(qx, qz)) return (qx, qz);
            }
        return null;
    }
}
