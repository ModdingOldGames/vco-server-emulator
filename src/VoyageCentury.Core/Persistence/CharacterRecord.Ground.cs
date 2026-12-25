namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Articles put down and taken up whose move is not settled in both files yet (Sessions.GroundDirectory). The character and the
/// ground are two files: these numbers, saved together with the bag, tell after a crash on which side the article is.
/// </summary>
public sealed partial class CharacterRecord
{
    /// <summary>Numbers of the articles on the ground that left this bag.</summary>
    public List<long> GroundDropped { get; set; } = [];
    /// <summary>Numbers of the articles that came from the ground into this bag.</summary>
    public List<long> GroundTaken { get; set; } = [];
}
