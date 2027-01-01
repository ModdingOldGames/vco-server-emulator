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
    /// <summary>Legacy: Unix time (seconds) when the prison term ended, from before terms counted online time. Converted into
    /// PrisonSecondsLeft on the first tick after login (what was left of it); 0 = none.</summary>
    public long PrisonUntil { get; set; }
    /// <summary>Online seconds of the prison term still to serve; 0 = free. Only time logged in counts (PvpRules.PrisonMinutesPerMurder).</summary>
    public long PrisonSecondsLeft { get; set; }
    /// <summary>Silver offered for this captain's head; paid to whoever kills him (lasts until he dies).</summary>
    public int Bounty { get; set; }
    /// <summary>Online seconds counted towards the next notoriety decay.</summary>
    public int NotorietyClock { get; set; }
    /// <summary>Discoveries made (discoveries.json ids), each found once.</summary>
    public SortedSet<int> Discoveries { get; set; } = [];
    public SortedSet<int>? AuthenticatedDiscoveries { get; set; }
    /// <summary>Ram and grappling hook (or thrower) fitted to the ship (item keys; empty = none).</summary>
    public string ShipRam { get; set; } = "";
    public string ShipHook { get; set; } = "";
    /// <summary>Durability points the fitted ram / hook has lost (its DFG is DFGMax - wear; 0 = as new).</summary>
    public int ShipRamWear { get; set; }
    public int ShipHookWear { get; set; }
    /// <summary>Saves up to 0.4.0: a thrower in a cell of its own beside the grappling hook, and the durability points it has lost.
    /// Hook and thrower share ShipHook now (ClientSession.RehomeThrowers empties this at the next login).</summary>
    public string ShipThrower { get; set; } = "";
    public int ShipThrowerWear { get; set; }
    /// <summary>The ship cells (7-9) the Sea Mermaid, the net and the mines are shown in; null = 7, 8 and 9
    /// (ClientSession.AuxiliaryCells).</summary>
    public int[]? AuxiliaryCells { get; set; }
    /// <summary>The worn telescope he was told does nothing on his ship; empty = none (ClientSession.TellIdleTelescope).</summary>
    public string IdleTelescope { get; set; } = "";
    /// <summary>The fishing net fitted to the ship's net cell (SHIP-06; its own wear kept on the copy); null = none.</summary>
    public ItemStack? ShipNet { get; set; }
    /// <summary>SEA-03: the world map and spot (map, x, z) an open-sea battle began at; a relog inside the battle comes back
    /// there. Null outside open-sea battles.</summary>
    public float[]? SeaBattleReturn { get; set; }
    /// <summary>ARENA-02: where the fighter went into an arena (scene, x, height, z); he comes out there, also after a relog.</summary>
    public float[]? ArenaReturn { get; set; }
    /// <summary>SHIP-08: seconds at sea since the crew's last meal (ClientSession.ConsumeSupplies), kept over a relog.</summary>
    /// <summary>Auto fire and Pick Up were put on the sea bar once (ClientSession.SeaToggles).</summary>
    public bool SeaTogglesOnBar { get; set; }

    public int SupplyClock { get; set; }
}
