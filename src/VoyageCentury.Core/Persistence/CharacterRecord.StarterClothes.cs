namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>The character has received its starter clothes as an article (Data.StarterClothes): once, never again. False in
    /// records from before the feature and in every bot's.</summary>
    public bool HasStarterClothes { get; set; }
}
