namespace VoyageCentury.Core.Persistence;

/// <summary>Amity with each nation and pirate faction (0.70 keeps one per country: the Society tab's "Amity with other
/// countries", numtostring.ini DlgRole "与各国的友好度"). Titles, trade discounts, quests, sea traffic and guards all use it
/// (Data.Nations, docs/titles-reputation.md); the single <see cref="Amity"/> is the value from before, kept as it was.</summary>
public sealed partial class CharacterRecord
{
    /// <summary>Nation or faction name -> amity (absent = 0).</summary>
    public Dictionary<string, int> NationAmity { get; set; } = [];

    /// <summary>The nation the character joined at a ruler; "" = the home nation (rules.json Nobility.HomeNation), as in every
    /// save from before nations could be changed.</summary>
    public string Nation { get; set; } = "";

    /// <summary>Data.Nations.Version this record has been brought to (0: starting amity not given yet).</summary>
    public int AmityVersion { get; set; }
}
