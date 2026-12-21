using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>The land monster parts a deck fight (BoardingDirectory) drives itself.</summary>
public sealed partial class World
{
    /// <summary>One step of a deck sailor towards (x, z), on the deck's walk ground, stopping short of melee reach.</summary>
    internal void StepDeckActor(MonsterDefinition definition, MonsterState state, float x, float z, int copy)
        => StepTowards(definition, state, x, z, copy, returning: false);

    /// <summary>One step of a deck sailor onto (x, z) itself (his place in a line, round the mast or at a hook).</summary>
    internal void StepDeckActorTo(MonsterDefinition definition, MonsterState state, float x, float z, int copy)
        => StepTowards(definition, state, x, z, copy, returning: true);

    /// <summary>The deck actor turns to face (x, z) where it stands (a blow at the mast, a hook or a foe), when it is not
    /// already facing that way.</summary>
    internal void FaceDeckActor(MonsterDefinition definition, MonsterState state, float x, float z, int copy)
    {
        if (HeadingTo(state.X, state.Z, x, z) is not { } heading) return;
        if (state.Heading >= 0)
        {
            int off = Math.Abs(heading - state.Heading) % 3600;
            if (Math.Min(off, 3600 - off) < FaceToleranceTenths) return;
        }
        state.Heading = heading;
        byte[] turn = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, orient: heading);
        foreach (ClientSession session in InScene(definition.Scene, copy)) session.Send(turn, "(deck actor turns)");
    }

    /// <summary>A point on the walk ground of a scene (true without ground data: nothing to check against).</summary>
    internal bool DeckWalkable(int scene, float x, float z) => GroundOf(scene)?.Grid is not { } grid || grid.IsWalkable(x, z);

    /// <summary>Forgets a monster's states in every copy (a deck actor whose fight is over).</summary>
    public void ForgetMonster(int id)
    {
        foreach ((int Id, int Copy) key in _monsters.Keys.Where(key => key.Id == id).ToList()) _monsters.Remove(key);
    }
}
