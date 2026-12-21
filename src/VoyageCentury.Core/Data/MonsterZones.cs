namespace VoyageCentury.Core.Data;

/// <summary>
/// Where the monsters of a scene are (owner decision 2026-12-21: city life and guard patrols only in settled ground clear of
/// every monster; docs/city-life.md "Settled ground"). Each land monster's spawn point with a radius of its wander beat
/// (its own WanderRadius, else CombatRuleSet.MonsterWanderRadius), the aggro radius (CombatRuleSet.AggroRadius) and a margin;
/// the BBO spawn regions of 2e75c3d are scattered into single spawn points (Generator.BboSpawns070), so every one is covered.
/// The town guards, a boarding deck's actors and the adds a boss summons when fought (they rise beside it) are left out.
/// </summary>
public static class MonsterZones
{
    /// <summary>Metres kept clear beyond a monster's beat and aggro reach.</summary>
    public const float Margin = 5f;

    public readonly record struct Zone(float X, float Z, float Radius)
    {
        public bool Covers(float x, float z) => (x - X) * (x - X) + (z - Z) * (z - Z) < Radius * Radius;
    }

    /// <summary>Whether the monster counts: a land monster that lives in the scene (not a guard, a deck actor or a summoned add).</summary>
    public static bool Counts(MonsterDefinition monster)
        => !monster.Guard && monster.SummonedBy.Length == 0 && monster.Hp > 0;

    public static float RadiusOf(MonsterDefinition monster, CombatRuleSet rules)
        => Math.Max(0f, monster.WanderRadius > 0f ? monster.WanderRadius : monster.WanderRadius < 0f ? 0f : rules.MonsterWanderRadius)
           + rules.AggroRadius + Margin;

    /// <summary>The monster zones of a scene.</summary>
    public static List<Zone> Of(IEnumerable<MonsterDefinition> monsters, int scene, CombatRuleSet rules)
        => monsters.Where(m => m.Scene == scene && Counts(m)).OrderBy(m => m.Id).Select(m => new Zone(m.X, m.Z, RadiusOf(m, rules))).ToList();

    /// <summary>The monster zones of a scene in the loaded data (cached: spawns never move after the load).</summary>
    public static IReadOnlyList<Zone> Of(GameData data, int scene)
    {
        Dictionary<int, List<Zone>> byScene = Cache.GetValue(data, d => d.Monsters.Values.Where(Counts).GroupBy(m => m.Scene)
            .ToDictionary(g => g.Key, g => Of(g, g.Key, d.Rules.Combat)));
        return byScene.TryGetValue(scene, out List<Zone>? zones) ? zones : [];
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameData, Dictionary<int, List<Zone>>> Cache = new();

    public static bool Covers(IEnumerable<Zone> zones, float x, float z) => zones.Any(zone => zone.Covers(x, z));
}
