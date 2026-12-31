namespace VoyageCentury.Core.Persistence;

/// <summary>A buff kept over logout: real-time buffs keep their end (unix seconds), the others their seconds left.</summary>
public sealed class SavedBuff
{
    public string Key { get; set; } = "";
    /// <summary>Unix seconds when a real-time buff ends (0 for online-time buffs).</summary>
    public long Until { get; set; }
    /// <summary>Seconds left of an online-time buff.</summary>
    public int Left { get; set; }
    public int Stacks { get; set; } = 1;
    /// <summary>An effect of an overland expedition that lasts to the road's end; Left counts only after it.</summary>
    public bool Road { get; set; }
    /// <summary>Where an effect of the road comes from.</summary>
    public string Why { get; set; } = "";
}

public sealed partial class CharacterRecord
{
    /// <summary>Active buffs and debuffs (docs/buffs.md).</summary>
    public List<SavedBuff> Buffs { get; set; } = [];
}
