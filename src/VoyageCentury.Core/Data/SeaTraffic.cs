namespace VoyageCentury.Core.Data;

/// <summary>
/// Ambient NPC sea traffic on the world maps (seacombat.json "Traffic", docs/sea-combat.md 4d): national trade ships,
/// armed merchant convoys, patrol ships and escort frigates that leave a nation's port for a neighbouring port (or a trade
/// centre) and vanish there, and black-sailed pirate smugglers that do the same from the pirate bases at night. Snail's
/// design notes (17173 zt2/zt2-1, 2004) give the classes, routes, day/night, who they attack and the amity rules; the 0.70
/// client gives the names and that attacking city fleets earns notoriety. Counts, speeds and intervals are [estimate].
/// </summary>
public sealed class SeaTrafficRules
{
    public bool Enabled { get; set; } = true;
    /// <summary>How often each world map's traffic is topped up (seconds).</summary>
    public int TickSeconds { get; set; } = 5;
    /// <summary>At most one new ship of a class per map this often (seconds).</summary>
    public int LaunchSeconds { get; set; } = 20;
    /// <summary>Ports within this many world-map units of a captain are preferred as origins (the traffic is sailed where
    /// someone can see it); with nobody near, any origin [server].</summary>
    public float NearCaptainsRadius { get; set; } = 260f;
    /// <summary>All traffic ships on one world map at most (performance) [server].</summary>
    public int MaxPerMap { get; set; } = 30;
    /// <summary>Night for the traffic (game hours): smugglers sail only between NightFromHour and NightUntilHour ("smugglers
    /// leave pirate ports between 18:00 and 05:00 game time", Zephyrus forum 2008 [medium]).</summary>
    public int NightFromHour { get; set; } = 18;
    public int NightUntilHour { get; set; } = 5;
    /// <summary>Amity of a nation never falls below this by attacks on its ships (zt2-1 [high]).</summary>
    public int AmityFloor { get; set; } = -100;
    /// <summary>Fighting off a nation's ship that struck first costs no amity and no notoriety [owner 2027-01-01].</summary>
    public bool SelfDefenceFree { get; set; } = true;
    /// <summary>A kill raises amity with the ship's enemy nation by its importance, up to this many times the importance
    /// (zt2-1; Tristan: Agate trading ships give +5 Tortuga amity up to 50).</summary>
    public int EnemyAmityTimes { get; set; } = 10;
    /// <summary>Chance of a command-weapon drawing of the captain's level from a sunk trade ship, patrol, frigate or smuggler
    /// (woniu captain tables: their captains drop them) [estimate: rate].</summary>
    public int DrawingPercent { get; set; } = 15;
    /// <summary>The pirates whose amity sinking a nation's ship raises (Tortuga: BBO EBookInfo "Destroy White trading ships and
    /// navy ships to gain amity with pirates"; Tristan: Agate trading ships +5 Tortuga amity).</summary>
    public string PirateNation { get; set; } = "Caribbean Pirates";
    /// <summary>The pirate force a sunk ship of a nation credits instead of PirateNation (0.70 ebooktask [EB030802]: three pirate
    /// forces, the Crete Pirates of the Mediterranean (Babarosa II), the Corsica Pirates and the Caribbean pirates; [EB030803]:
    /// the Caribbean pirates' quests attack Spain). The Mediterranean nations' ships credit the Crete Pirates [estimate: by
    /// region], so the pirate ladder at the Crete court can be climbed from its -100 start.</summary>
    public Dictionary<string, string> PirateForces { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Nation of each port (economy.json place); ports without one launch no national traffic.</summary>
    public Dictionary<string, string> Nations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<SeaTrafficClass> Classes { get; set; } = [];
    public string Source { get; set; } = "";
}

/// <summary>One class of ambient ships (Role: Trade, Convoy, Patrol, Escort, Smuggler).</summary>
public sealed class SeaTrafficClass
{
    public string Key { get; set; } = "";
    public string Role { get; set; } = "Trade";
    public List<SeaTrafficTier> Tiers { get; set; } = [];
    /// <summary>Origin ports (economy.json places); empty = every port with a nation. Destination: one of the
    /// Neighbours nearest ports on the same map.</summary>
    public List<string> Ports { get; set; } = [];
    public int Neighbours { get; set; } = 2;
    /// <summary>Fixed lanes [from, to] instead of origin + neighbour (long-range convoys to the trade centres).</summary>
    public List<List<string>> Lanes { get; set; } = [];
    /// <summary>Smugglers: the pirate bases they sail from.</summary>
    public List<SeaTrafficBase> Bases { get; set; } = [];
    /// <summary>Ships cruising inside an area instead of a lane (the Caribbean convoys around Tortuga): x, z, radius.</summary>
    public float[] Area { get; set; } = [];
    public string AreaNation { get; set; } = "";
    /// <summary>Ships of this class afloat on one world map, by day and by night.</summary>
    public int CountDay { get; set; } = 4;
    public int CountNight { get; set; } = 4;
    public int SpeedPercent { get; set; } = 100;
    /// <summary>Pirate kind for hull, guns and armour (seacombat.json Kinds).</summary>
    public string Kind { get; set; } = "Smuggling";
    /// <summary>Attacks captains with notoriety or negative amity with its nation (all national NPCs, zt2).</summary>
    public bool Hostile { get; set; }
    /// <summary>World-map radius within which a hostile ship goes for such a captain (0 = OceanAggroRadius: "in firing range").</summary>
    public float ChaseRadius { get; set; }
    /// <summary>A city fleet (patrols, frigates): attacking one earns notoriety (0.70 Suspend.ini Other_000010503).</summary>
    public bool CityFleet { get; set; }
    /// <summary>Carries trade goods of its origin (or for smugglers: of the nearby ports); amount per tier rank.</summary>
    public bool Cargo { get; set; }
    public int CargoPerRank { get; set; } = 1;
    /// <summary>Sail cloth (ships.json Dyes): 2920003 the black sail of the smugglers.</summary>
    public int SailCloth { get; set; }
    public string Source { get; set; } = "";
    public string Confidence { get; set; } = "";
}

public sealed class SeaTrafficTier
{
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public int Rank { get; set; } = 1;
    public int Model { get; set; }
    /// <summary>The NPC's "importance" (zt2-1): amity lost per attack, reputation and enemy amity per kill [estimate: = rank,
    /// anchored on Tristan's Agate +5].</summary>
    public int Importance { get; set; } = 1;
    public int Weight { get; set; } = 1;
    /// <summary>Only from these ports / nations (empty = all of the class).</summary>
    public List<string> Ports { get; set; } = [];
    public List<string> Nations { get; set; } = [];
}

/// <summary>A pirate base that sends smugglers: the faction (amity key), its name prefix and the region's ranks.</summary>
public sealed class SeaTrafficBase
{
    public string Faction { get; set; } = "";
    public string Prefix { get; set; } = "";
    public int Map { get; set; } = 1000001;
    public float X { get; set; }
    public float Z { get; set; }
    public int MinRank { get; set; } = 1;
    public int MaxRank { get; set; } = 2;
    public string Source { get; set; } = "";
}
