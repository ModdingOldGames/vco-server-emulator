namespace VoyageCentury.Core.Persistence;

/// <summary>Player-versus-player state (see Data/PvpRules.cs and docs/pvp.md).</summary>
public sealed partial class CharacterRecord
{
    /// <summary>The PK switch: only a captain who turned it on can attack other players.</summary>
    public bool PkEnabled { get; set; }
    /// <summary>Murders of ordinary players not yet paid for (the client's Notoriety property).</summary>
    public int Notoriety { get; set; }
    /// <summary>Players killed outside duels, ever.</summary>
    public int PlayerKills { get; set; }
    /// <summary>Times killed by players outside duels.</summary>
    public int PlayerDeaths { get; set; }
    /// <summary>Unix time (seconds) when the prison term ends; 0 = free.</summary>
    public long PrisonUntil { get; set; }
    /// <summary>Silver offered for this captain's head; paid to whoever kills him (lasts until he dies).</summary>
    public int Bounty { get; set; }
    /// <summary>Online seconds counted towards the next notoriety decay.</summary>
    public int NotorietyClock { get; set; }
    /// <summary>Discoveries made (discoveries.json ids), each found once.</summary>
    public SortedSet<int> Discoveries { get; set; } = [];
    public SortedSet<int>? AuthenticatedDiscoveries { get; set; }
    /// <summary>Ram and grappling hook fitted to the ship (item keys; empty = none).</summary>
    public string ShipRam { get; set; } = "";
    public string ShipHook { get; set; } = "";
    /// <summary>Durability points the fitted ram / hook has lost (its DFG is DFGMax - wear; 0 = as new).</summary>
    public int ShipRamWear { get; set; }
    public int ShipHookWear { get; set; }
}
