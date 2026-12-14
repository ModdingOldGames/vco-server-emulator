namespace VoyageCentury.Core.Persistence;

/// <summary>Amity with each nation and pirate faction (0.70 keeps one per country: the Society tab's "Amity with other
/// countries", numtostring.ini DlgRole "与各国的友好度"). Only the sea traffic rules use it so far (docs/sea-combat.md 4d);
/// the single <see cref="Amity"/> stays the nobility and trade-discount value.</summary>
public sealed partial class CharacterRecord
{
    /// <summary>Nation or faction name -> amity (absent = 0).</summary>
    public Dictionary<string, int> NationAmity { get; set; } = [];
}
