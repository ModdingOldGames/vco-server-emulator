namespace VoyageCentury.Core.Persistence;

public sealed partial class CharacterRecord
{
    public string ShipName { get; set; } = "";
    public int ShipHull { get; set; } = -1;
    public int ShipSail { get; set; } = -1;
    public int SailorsWounded { get; set; }
    public int SailCloth { get; set; } = 2900000;
    public int CannonsLeft { get; set; } = -1;
    public int CannonsRight { get; set; } = -1;
    public string CannonName { get; set; } = "";
    /// <summary>Type of the starboard guns when it differs from <see cref="CannonName"/> (the larboard type); "" = the same.
    /// 0.70 keeps one cannon stack per side (S/ModelCannonL / S/ModelCannonR, two Ship Property cells).</summary>
    public string CannonNameRight { get; set; } = "";
    public string AmmunitionLeft { get; set; } = "";
    public string AmmunitionRight { get; set; } = "";
    public Dictionary<string, int>? Ammunition { get; set; }
    public int ShipsSunk { get; set; }
    /// <summary>1 once the starter-ship guns lost under the old "cannons sink with the ship" rule were given back.</summary>
    public int ShipRulesVersion { get; set; }
    /// <summary>Unix seconds of the last wounded-sailor recovery step (0 = not started).</summary>
    public long CrewRestAt { get; set; }
    /// <summary>Unix seconds until which a Protecting Flag (SeaProtect) keeps NPC pirates off (0 = none).</summary>
    public long SeaProtectUntil { get; set; }
}
