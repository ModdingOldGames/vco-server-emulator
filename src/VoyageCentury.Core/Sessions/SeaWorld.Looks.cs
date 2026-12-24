using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>Hull, colour, sails and flag of the NPC ships (ship-looks.json, docs/sea-combat.md "Looks").</summary>
public sealed partial class SeaWorld
{
    private SeaShipLooks? _looks;

    public SeaShipLooks Looks => _looks ??= SeaShipLooks.Load(_context.Settings);

    /// <summary>Dresses a new ship for the place it sails; <paramref name="seed"/> defaults to its id.</summary>
    public void Dress(SeaNpcDefinition ship, string role, string prefix, int scene, float x, float z, int? seed = null, string name = "")
        => Looks.Dress(ship, role, prefix, WatersAt(scene, x, z), seed ?? ship.Id, name);

    /// <summary>The waters of a place: on a world map by position, offshore by the scene's port.</summary>
    public string WatersAt(int scene, float x, float z)
    {
        if (Looks.Waters.Any(w => w.Map == scene)) return Looks.WatersAt(scene, x, z);
        MarketPort? port = GameplayData.For(_context.Settings).Ports.FirstOrDefault(p => p.Groups.Contains(scene / 1000));
        return port == null ? "" : Looks.WatersAt(port.Map, port.X, port.Z);
    }
}
