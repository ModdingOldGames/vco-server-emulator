namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>The weapons are put away (Z, ClientSession.WeaponsAway.cs). A save from before has no entry and keeps them in hand;
    /// a new captain starts with them put away (CreateCharacterHandler).</summary>
    public bool WeaponsAway { get; set; }
}
