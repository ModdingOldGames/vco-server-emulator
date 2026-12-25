namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    /// <summary>What this character has changed in the rooms of ours for himself: "room.state" and its value (story steps, emptied
    /// chests), "room.!trigger" for what he has found there (RoomDirectory).</summary>
    public Dictionary<string, string> RoomStates { get; set; } = [];
}
