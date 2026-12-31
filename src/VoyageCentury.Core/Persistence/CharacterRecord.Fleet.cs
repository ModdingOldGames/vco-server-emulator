namespace VoyageCentury.Core.Persistence;

public sealed class OwnedShip
{
    public int Model { get; set; } = 2011001;
    public string Name { get; set; } = "";
    public int Color { get; set; }
    public int Hull { get; set; } = -1;
    public int Sail { get; set; } = -1;
    public int LevelMove { get; set; } = 1;
    public int LevelFight { get; set; } = 1;
    public int LevelLoad { get; set; } = 1;
    public int ExpMove { get; set; }
    public int ExpFight { get; set; }
    public int ExpLoad { get; set; }
    public int SailCloth { get; set; } = 2900000;
    public int CannonsLeft { get; set; }
    public int CannonsRight { get; set; }
    public string CannonName { get; set; } = "";
    public string CannonNameRight { get; set; } = "";
    public string Port { get; set; } = "";
    /// <summary>Which of the six New World ports she lies in. Until 2026-12-27 the server took them all for Cruz, so Port says
    /// "Cruz" for every one of them, still: a program of before then finds her in any of the six and never loses her. Empty with
    /// Port "Cruz": a ship left there before, which any of the six hands out.</summary>
    public string Berth { get; set; } = "";
    /// <summary>The level she had when she was given for nothing (a captain's first ship, a gift); -1: bought, or from a save of
    /// before 2026-12-26. Those levels bring nothing when she is sold (Data/ShipSale.cs).</summary>
    public int GiftTier { get; set; } = -1;
    /// <summary>Level of the mast and of the helm fitted since her last rebuild, 0 = none (Data/ShipParts.cs).</summary>
    public int Mast { get; set; }
    public int Helm { get; set; }
    /// <summary>The company that built her ("" = a normal ship), her grade there, and the silver really paid for her grades
    /// (Data/CompanyShips.cs). Ships of older saves are normal ones.</summary>
    public string Company { get; set; } = "";
    public int Grade { get; set; }
    public long SilverPaid { get; set; }
    /// <summary>What a docked ship carries in her cells; null = nothing, and always null for the ship in use (ShipGear).</summary>
    public ShipGear? Gear { get; set; }
    /// <summary>Under way to the port she is saved in (ClientSession.ShipVoyage): when she is in (Unix seconds, 0 = she lies there)
    /// and how long the whole trip takes. An older program finds her in that port at once.</summary>
    public long ArrivesAt { get; set; }
    public int TripSeconds { get; set; }
}

public sealed partial class CharacterRecord
{
    public List<OwnedShip>? Fleet { get; set; }
    public int ActiveShip { get; set; }
    /// <summary>
    /// Old saves only: durability lost per item name (and the gathering tool use counter), from before wear was kept per copy
    /// on <see cref="ItemStack.Wear"/>. Applied to the stacks that exist when the character next enters the world, then
    /// cleared (ClientSession.MigrateLegacyWear).
    /// </summary>
    public Dictionary<string, int>? Wear { get; set; }
}
