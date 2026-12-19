using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>The land monster parts a deck fight (BoardingDirectory) drives itself.</summary>
public sealed partial class World
{
    /// <summary>One step of a deck sailor towards (x, z), on the deck's walk ground, stopping short of melee reach.</summary>
    internal void StepDeckActor(MonsterDefinition definition, MonsterState state, float x, float z, int copy)
        => StepTowards(definition, state, x, z, copy, returning: false);

    /// <summary>Forgets a monster's states in every copy (a deck actor whose fight is over).</summary>
    public void ForgetMonster(int id)
    {
        foreach ((int Id, int Copy) key in _monsters.Keys.Where(key => key.Id == id).ToList()) _monsters.Remove(key);
    }
}
