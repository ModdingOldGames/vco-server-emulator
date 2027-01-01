namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>The Sea Mermaid at the bow (ClientSession.SeaMermaid); null: none is up. She goes with the captain, not with a ship.</summary>
    public ItemStack? ShipMermaid { get; set; }

    /// <summary>Saves of 0.4.0: she is up and lies in the bag. Read once and put into ShipMermaid (RehomeMermaid).</summary>
    public bool SeaMermaidUp { get; set; }
}
