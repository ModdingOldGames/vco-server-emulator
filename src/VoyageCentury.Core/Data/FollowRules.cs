namespace VoyageCentury.Core.Data;

/// <summary>
/// How long monsters of the dungeons follow a player (rules.json Combat.Follow, World.Follow.cs, docs/monster-movement.md). Recorded in BBO
/// (checkpoint 2026-12-29, 2,747 chases): what ends a chase is time, about 30 s without catching up with the player, not the distance to
/// him or to the monster's own spot. Everywhere else a monster lets go beyond <see cref="CombatRuleSet.MonsterReach"/>, as before.
/// </summary>
public sealed class FollowRules
{
    /// <summary>The scenes whose monsters follow. Measured: Crete Maze, Mallorca Caves, Sicily Caves, Goree, Madagascar Cave; the others are ours.</summary>
    public HashSet<int> Scenes { get; set; } = [];

    /// <summary>Kinds that keep their post in those scenes: strong ones nobody recorded in a chase.</summary>
    public HashSet<string> Stay { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Seconds without reaching him (or being struck by him) after which a monster gives up [BBO: middle value 27 to 32 in six places].</summary>
    public float Seconds { get; set; } = 30f;

    /// <summary>A kind's own time, by name.</summary>
    public Dictionary<string, float> SecondsByName { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>This near counts as having reached him, even when it does not strike (m).</summary>
    public float Near { get; set; } = 4f;

    /// <summary>The way home, metres per second [BBO 2.2 at a player's 5.0; ours runs 4.0].</summary>
    public float HomeSpeed { get; set; } = 1.8f;

    /// <summary>For so long a monster on its way home leaves a captain alone who has just come in or stood up again [ours].</summary>
    public int CalmSeconds { get; set; } = 10;

    /// <summary>Seconds after which one who cannot get at the player it follows turns to another who strikes it [ours].</summary>
    public int TurnSeconds { get; set; } = 5;

    public bool Follows(MonsterDefinition monster)
        => Scenes.Contains(monster.Scene) && monster is { Guard: false, Bounty: null, RoomEnemy: null, OnlyCopy: 0 }
           && monster.Boss.Length == 0 && monster.SummonedBy.Length == 0 && !Stay.Contains(monster.Name);

    public long MillisecondsOf(MonsterDefinition monster) => (long)(1000 * (SecondsByName.TryGetValue(monster.Name, out float own) ? own : Seconds));
}
