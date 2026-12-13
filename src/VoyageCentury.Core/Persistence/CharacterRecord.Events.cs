namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>2008-2009 event progress: "turnin:&lt;event&gt;:&lt;n&gt;" -> period of the last turn-in (once a day/month/event),
    /// "kill:&lt;event&gt;:&lt;monster&gt;" -> year of the event the monster was hunted in.</summary>
    public Dictionary<string, string> EventProgress { get; set; } = [];
}
