namespace VoyageCentury.Core.Persistence;

/// <summary>The captain's pack animals and what lies on the active one (docs/design/packanimal.md, Data/PackAnimals.cs).</summary>
public sealed class PackTrain
{
    /// <summary>Animals bought (PackAnimal.Key), one of each kind.</summary>
    public List<string> Owned { get; set; } = [];
    /// <summary>The one that carries; "" = none.</summary>
    public string Active { get; set; } = "";
    /// <summary>The name its owner gave it; "" = none.</summary>
    public string Name { get; set; } = "";
    /// <summary>It walks behind its owner. Sent away it is only out of sight: its goods stay in reach.</summary>
    public bool Out { get; set; } = true;
    /// <summary>Finds go on the animal when the bag is full.</summary>
    public bool LoadFinds { get; set; } = true;
    /// <summary>Its packs by place: 1 saddle, 2 side packs, 3 top roll.</summary>
    public Dictionary<int, ItemStack> Worn { get; set; } = [];
    public Dictionary<int, ItemStack> Goods { get; set; } = [];
    /// <summary>A donkey lent for an expedition, to a captain who owns no animal.</summary>
    public bool Lent { get; set; }
}

public sealed partial class CharacterRecord
{
    /// <summary>Null for everybody who never had a pack animal, so in all saves older than it.</summary>
    public PackTrain? PackTrain { get; set; }
}
