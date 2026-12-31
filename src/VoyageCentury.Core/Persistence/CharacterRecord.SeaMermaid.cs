namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>The Sea Mermaid is up at the bow (ClientSession.SeaMermaid). Absent in older saves: down.</summary>
    public bool SeaMermaidUp { get; set; }
}
