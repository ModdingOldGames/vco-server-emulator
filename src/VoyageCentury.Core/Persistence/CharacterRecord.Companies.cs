namespace VoyageCentury.Core.Persistence;

/// <summary>Where a character stands in one company: rank 0 = has not joined.</summary>
public sealed class CompanyStanding
{
    public int Rank { get; set; }
    public int Standing { get; set; }
    /// <summary>The rank kept for a captain who was released from his oath; it is his again when he swears again. 0 = none.</summary>
    public int Held { get; set; }
}

public sealed partial class CharacterRecord
{
    /// <summary>Rank and standing by the company's key (companies.json). Saves from before the companies have none.</summary>
    public Dictionary<string, CompanyStanding> Companies { get; set; } = [];

    /// <summary>Answers the companies' stories come back to (TalkReply.Remember).</summary>
    public List<string> StoryChoices { get; set; } = [];
}
