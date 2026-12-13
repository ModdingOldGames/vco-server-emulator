namespace VoyageCentury.Core.Persistence;

/// <summary>A treasure map put together by the Barcelona Treasure Hunter (one per TreasureMap article owned).</summary>
public sealed class TreasureMapRecord
{
    public int Level { get; set; }
    /// <summary>Piece type it was made of: 0 Metal Board, 1 Slate, 2 Old scroll, 3 Parchment (the map picture).</summary>
    public int Material { get; set; }
    public string Treasure { get; set; } = "";
    public int Spot { get; set; }
    /// <summary>Level 2+ maps tell the place only once authenticated.</summary>
    public bool Authenticated { get; set; }
    /// <summary>The first dig woke the spot's guardians.</summary>
    public bool GuardiansWoken { get; set; }
}

/// <summary>Treasure hunting (docs/systems-070.md "Treasure hunting").</summary>
public sealed partial class CharacterRecord
{
    public List<TreasureMapRecord> TreasureMaps { get; set; } = [];
    /// <summary>Flashing places at sea explored for pieces: place id to the UTC time it gives pieces again.</summary>
    public Dictionary<int, DateTime> TreasurePieceSpots { get; set; } = [];
}
