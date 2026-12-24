using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>Bounty ships (BountyDirectory): private world-map ships of one captain. Whoever may not see one is never sent it and
/// can neither click, chase nor hit it.</summary>
public sealed partial class SeaWorld
{
    public static bool MaySee(ClientSession session, SeaNpcDefinition ship) => ship.Bounty == null || ship.Bounty.Sees(session);

    /// <summary>The ships of a scene copy this captain may see.</summary>
    public IEnumerable<SeaNpcState> SeenBy(ClientSession session) => InScene(session.Scene, session.Copy).Where(ship => MaySee(session, ship.Definition));

    /// <summary>Find, for a captain: null for a ship he may not see.</summary>
    public SeaNpcState? FindFor(ClientSession session, int objectId)
        => Find(objectId, session.Scene, session.Copy) is { } ship && MaySee(session, ship.Definition) ? ship : null;

    public SeaNpcState SpawnBounty(SeaNpcDefinition definition, ClientSession holder)
    {
        definition.Id = NextTransientId();
        SeaNpcState ship = Spawn(definition);
        ship.Owner = holder;
        return ship;
    }
}
