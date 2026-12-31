namespace VoyageCentury.Core.Persistence;

/// <summary>0.70 systems: instance entries per day, arena record (docs/instances-colonies-arenas.md).</summary>
public sealed partial class CharacterRecord
{
    /// <summary>Instance entries today, by instance key: "yyyy-MM-dd:count".</summary>
    public Dictionary<string, string> InstanceRuns { get; set; } = [];
    /// <summary>When a floor boss last had the instance's own loot for this captain (UTC), by instance key: alone he gets it once in a
    /// copy's lifetime, also in a new copy (ClientSession.RollFloorBossLoot).</summary>
    public Dictionary<string, DateTime> FloorBossLootAt { get; set; } = [];
    public int ArenaPoints { get; set; }
    public int ArenaWins { get; set; }
    public int ArenaLosses { get; set; }
}
