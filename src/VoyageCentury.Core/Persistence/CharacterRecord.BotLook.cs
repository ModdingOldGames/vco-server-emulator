namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>Data.BotLooks.Version a bot's sex, face and hair colour have been brought to; always 0 for a player's character.</summary>
    public int BotLook { get; set; }
}
