namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>The woman has the women's cut of the starter dress, or was looked through for the men's one (Data.StarterKit):
    /// once, never again. False in records from before 0.4.1, and in every man's.</summary>
    public bool StarterCutSettled { get; set; }
}
