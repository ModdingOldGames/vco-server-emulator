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
/// (World.Wander). Look by region (PvpRules.GuardModelByGroup): the 0.70 NPC soldiers BBO shows as the Spanish Military
/// Officer of Seville (3201047, Europe and the Mediterranean), the Dungeon Guards of Dakar (3205009, Africa; BBO-Wiki
/// npc-photos "Dakar Dock - Dungeon Guards") and the Petro Fortress officer of Quanzhou (3205127, Asia) (research-070
/// npc_portraits_bbo.csv) [BBO models, region split estimate], each with the 0.70 Musket mesh (4000191) in the right hand
/// and the long-gun stance and clips (ActionSet 6); a guard shoots from GuardShotReach. The arrest itself is the existing one (ClientSession.Pvp Arrest: prison term, notoriety cleared).
/// </summary>
public static class CityGuards
{
    /// <summary>Monster ids of the guards: 890000 up (the generated monsters end below 102000; gathering objects start at 900000).</summary>
    public const int FirstId = 890_000;

    public static int Install(EmulatorSettings settings, SceneLinkData links, Dictionary<int, MonsterDefinition> monsters, PvpRules rules)
    {
        if (!rules.CityGuards) return 0;
        int id = FirstId, placed = 0;
        // the walk-in gate from the city (or, where the suburb lies beyond the port as at Athens, from the dock) into a suburb
        // (not the jungle, inland or tomb exits that also use the xxx999 scenes)
        foreach (SceneLink gate in links.Links.Where(link => !link.Sail && link.Scene % 1000 is 1 or 2 && link.TargetScene == link.Scene / 1000 * 1000 + 999
                     && link.Name.Contains("Suburb", StringComparison.OrdinalIgnoreCase))
                     .GroupBy(link => link.TargetScene).Select(group => group.OrderBy(link => link.Scene).First()).OrderBy(link => link.TargetScene))
        {
            int suburb = gate.TargetScene, group = suburb / 1000;
            if (rules.SafeGroups.Contains(group) || rules.PirateHavenGroups.Contains(group)) continue;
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
                monsters[id] = new MonsterDefinition
                {
                    Id = id++,
                    Scene = suburb,
                    Model = rules.GuardModelByGroup.TryGetValue(group, out int look) ? look : rules.GuardModel,
                    Name = rank == 0 ? "Guard" : "Soldier",
                    Level = rules.GuardLevel,
                    Hp = rules.GuardHp,
                    Reach = rules.GuardShotReach,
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
                    X = x,
                    Y = gate.TargetY,
                    Z = z,
                };
                placed++;
            }
        }
        return placed;
    }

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
