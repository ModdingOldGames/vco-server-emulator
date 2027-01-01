using System.Text.Json.Serialization;

namespace VoyageCentury.Core.Persistence;

/// <summary>
/// What a docked ship carries in her cells beside the cannons: figurehead, armour, ram, grappling hook or thrower, fishing net and
/// mines. The set of the ship in use stays in the fields of CharacterRecord, as her cannons do, so an old save needs no
/// change: what was fitted belongs to the ship in use, the others start with empty cells (ClientSession.ShipGear).
/// </summary>
public sealed class ShipGear
{
    public ItemStack? Figurehead { get; set; }
    public ItemStack? Armour { get; set; }
    public ItemStack? Net { get; set; }
    public ItemStack? Mine { get; set; }
    public string Ram { get; set; } = "";
    public int RamWear { get; set; }
    public string Hook { get; set; } = "";
    public int HookWear { get; set; }
    /// <summary>Saves up to 0.4.0 (CharacterRecord.ShipThrower): a thrower beside the hook.</summary>
    public string Thrower { get; set; } = "";
    public int ThrowerWear { get; set; }
    /// <summary>Which cell shows the Sea Mermaid, her net and mines (CharacterRecord.AuxiliaryCells); null = the usual ones.</summary>
    public int[]? Cells { get; set; }

    [JsonIgnore]
    public bool Bare => Figurehead == null && Armour == null && Net == null && Mine == null && Ram.Length + Hook.Length + Thrower.Length == 0;

    /// <summary>The pieces that are kept as articles of their own.</summary>
    [JsonIgnore]
    public IEnumerable<ItemStack?> Stacks => [Figurehead, Armour, Net, Mine];

    /// <summary>The set of the ship in use, taken out of the captain's record: null when her cells are empty.</summary>
    public static ShipGear? TakeOff(CharacterRecord c)
    {
        var gear = new ShipGear
        {
            Figurehead = c.ShipFigurehead, Armour = c.ShipArmour, Net = c.ShipNet, Mine = c.ShipMine,
            Ram = c.ShipRam ?? "", RamWear = c.ShipRamWear, Hook = c.ShipHook ?? "", HookWear = c.ShipHookWear, Thrower = c.ShipThrower ?? "", ThrowerWear = c.ShipThrowerWear,
            Cells = c.AuxiliaryCells,
        };
        Put(c, new ShipGear());
        return gear.Bare ? null : gear;
    }

    /// <summary>The set of a ship taken out of the dock, into the captain's record; it leaves her entry with that.</summary>
    public static void PutOn(CharacterRecord c, OwnedShip ship)
    {
        Put(c, ship.Gear ?? new ShipGear());
        ship.Gear = null;
    }

    private static void Put(CharacterRecord c, ShipGear gear)
    {
        (c.ShipFigurehead, c.ShipArmour, c.ShipNet, c.ShipMine) = (gear.Figurehead, gear.Armour, gear.Net, gear.Mine);
        (c.ShipRam, c.ShipRamWear, c.ShipHook, c.ShipHookWear) = (gear.Ram, gear.RamWear, gear.Hook, gear.HookWear);
        (c.ShipThrower, c.ShipThrowerWear, c.AuxiliaryCells) = (gear.Thrower, gear.ThrowerWear, gear.Cells);
    }
}

public sealed partial class CharacterRecord
{
    /// <summary>The captain knows that each ship keeps her own set. A saved record without it is from before (OnDeserializing).</summary>
    public bool ShipsKeepGearTold { get; set; } = true;
}
