namespace VoyageCentury.Core.Persistence;

/// <summary>What the character earned toward more slots (Data.BagSpace turns it into capacities). Nothing here ever shrinks.</summary>
public sealed partial class CharacterRecord
{
    /// <summary>Highest vocation level reached so far, as counted for bag slots (0 = a record from before the feature).</summary>
    public int BagLevel { get; set; }
    /// <summary>Bags and ship chests used (article keys, BagSpace.Unlocks): each works once.</summary>
    public HashSet<string> SlotItemsUsed { get; set; } = [];
    /// <summary>Quests that gave bag slots: quest id to slots per tab.</summary>
    public Dictionary<int, int> BagQuests { get; set; } = [];
}
