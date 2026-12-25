namespace VoyageCentury.Core.Persistence;

/// <summary>Figurehead and ship armour fitted to the ship (Sessions/ClientSession.ShipFittings.cs).</summary>
public sealed partial class CharacterRecord
{
    /// <summary>The figurehead in the ship's STATUARY cell; null = none.</summary>
    public ItemStack? ShipFigurehead { get; set; }
    /// <summary>The armour in the ship's ARMOR cell (its own wear on the copy); null = none.</summary>
    public ItemStack? ShipArmour { get; set; }
    /// <summary>1 once the armour carried from before the wear-by-damage rule (2026-12-25) was given full durability.</summary>
    public int ShipArmourWearVersion { get; set; }
    /// <summary>The mines loaded in the ship's mine cell (Ship Property TORPEDO cell, view 10 cell 9); null = none.</summary>
    public ItemStack? ShipMine { get; set; }
}
