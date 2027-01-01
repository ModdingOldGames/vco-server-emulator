using System.Text.Json;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

public sealed class SeaNpcDefinition
{
    public const int PearlWhiteSailCloth = 2920001;
    public const int PirateBlackSailCloth = 2920003;

    public int Id { get; set; }
    public int Scene { get; set; }
    /// <summary>Copy of the scene the ship sails in (sea battlefields run as copies of a host scene, SeaWorld.Battlefields); 0 = the scene itself.</summary>
    public int Copy { get; set; }
    public int Model { get; set; } = 2011001;
    public string Name { get; set; } = "Pirate";
    public int Level { get; set; } = 1;
    public int Hull { get; set; } = 400;
    public int Sail { get; set; } = 300;
    public int Sailors { get; set; } = 30;
    public int Cannons { get; set; } = 2;
    public string Cannon { get; set; } = "IDName00000579";
    public string Ammunition { get; set; } = "IDName00000333";
    public int ArmourHull { get; set; }
    public int ArmourSail { get; set; }
    public int HitPercent { get; set; } = 60;
    public int Gold { get; set; } = 100;
    public int Reputation { get; set; }
    public int RespawnSeconds { get; set; } = 60;
    public int SailCloth { get; set; } = PearlWhiteSailCloth;
    /// <summary>S/Flag: a texture of object/flags/flags (0 = the white cross on red).</summary>
    public int Flag { get; set; }
    /// <summary>S/Color: the hull's colour variant.</summary>
    public int Color { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public int Heading { get; set; }

    // ---- sailing AI (docs/sea-combat.md). A ship without "Ai" holds its station and only answers fire (sieges, tests).

    /// <summary>"" or "Station": holds its spot; "Patrol": wanders near home, fights when attacked; "Hunter": also attacks
    /// players within its aggro radius.</summary>
    public string Ai { get; set; } = "";
    public int Rank { get; set; }
    /// <summary>Smuggling, Raiding or Armed (client task names).</summary>
    public string Kind { get; set; } = "";
    /// <summary>Full speed (sea units per second); 0 = 9.</summary>
    public float Speed { get; set; }
    /// <summary>Hunters notice players this close (0 = the rank's default).</summary>
    public float AggroRadius { get; set; }
    /// <summary>Chases break off this far from home (0 = the AI default).</summary>
    public float LeashRadius { get; set; }
    /// <summary>Patrol radius around home (0 = the AI default).</summary>
    public float WanderRadius { get; set; }
    /// <summary>Hull share below which the ship runs (-1 = the AI default, 0 = never).</summary>
    public int FleePercent { get; set; } = -1;
    public bool Rams { get; set; }
    public bool Boards { get; set; }
    public bool CarriesCargo { get; set; }
    public bool Elite { get; set; }
    public bool Boss { get; set; }
    /// <summary>Named loot table in seacombat.json (empty: the rank's salvage).</summary>
    public string Loot { get; set; } = "";
    /// <summary>Sea instance key, when the ship belongs to one.</summary>
    public string Instance { get; set; } = "";
    /// <summary>Navy ship (attacks wanted players, spares pirates).</summary>
    public bool Navy { get; set; }
    /// <summary>Encounter ships: removed for good once sunk, escaped or idle.</summary>
    public bool Transient { get; set; }
    public int ExperiencePercent { get; set; } = 100;
    /// <summary>Sea Battle experience of a hit on this ship, percent of Skills.SeaBattleExperiencePerDamage; it scales the
    /// sinking's experience too. Set from the pirate rank (seacombat.json Ranks ExperiencePercent): the ladder's hull and sails
    /// were brought down to BBO's (docs/research/pirate-ship-hp.md) and this keeps the experience per minute of fighting where it was.</summary>
    public int HitExperiencePercent { get; set; } = 100;
    /// <summary>Only attacks captains carrying trade goods (lured bosses).</summary>
    public bool LuredByCargo { get; set; }
    /// <summary>Patrol waypoints (x, z) sailed in turn instead of wandering.</summary>
    public List<float[]> Route { get; set; } = [];
    /// <summary>A battle copy: the world-map ship it stands for (hidden while the copy fights).</summary>
    public int OriginId { get; set; }
    /// <summary>World-map ship respawn drawn between RespawnSeconds and this.</summary>
    public int RespawnMaxSeconds { get; set; }

    // ---- ambient traffic on the world maps (SeaWorld.Traffic, seacombat.json Traffic)

    /// <summary>Traffic class key ("" = not traffic).</summary>
    public string Traffic { get; set; } = "";
    /// <summary>Trade, Convoy, Patrol, Escort or Smuggler.</summary>
    public string TrafficRole { get; set; } = "";
    /// <summary>The nation (or pirate faction) whose ship it is: attacking it costs amity with it.</summary>
    public string Nation { get; set; } = "";
    /// <summary>The NPC's importance (zt2-1): amity per attack, reputation and enemy amity per kill.</summary>
    public int Importance { get; set; }
    /// <summary>A city fleet ship (patrol, frigate): attacking it earns notoriety.</summary>
    public bool CityFleet { get; set; }
    /// <summary>Goes for captains with notoriety or negative amity with its nation.</summary>
    public bool TrafficHostile { get; set; }
    /// <summary>Trade goods in the hold (item keys) and how many a sinking yields at most.</summary>
    public List<string> CargoGoods { get; set; } = [];
    public int CargoAmount { get; set; }
    /// <summary>Where the ship is bound (port name) for messages and tests.</summary>
    public string Destination { get; set; } = "";

    /// <summary>The bounty this ship stands for (its battle copy shares it): only the holder and his party see it; null = everybody's.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Sessions.BountyTarget? Bounty { get; set; }

    /// <summary>A ship of a quest battle (SeaWorld.QuestBattles): the battle's name, her side, whether she fights, and whether
    /// she may no longer be fired on (a fishing boat once the last page has come, an ally that dropped out).</summary>
    public string Battle { get; set; } = "";
    public SeaBattleSide BattleSide { get; set; }
    public bool Fights { get; set; } = true;
    public bool Protected { get; set; }
    /// <summary>Her captain's own name on the boarding deck (BoardingDirectory.CaptainName; empty: by her rank).</summary>
    public string Captain { get; set; } = "";
    /// <summary>The figure of that captain on the deck (0: BoardingRules.NpcCaptainModel and its table by rank).</summary>
    public int CaptainModel { get; set; }
    /// <summary>A ship a quest wants boarded (sea-battles.json KeepAfloat): fire, rams and mines of anyone leave her at this share
    /// of hull and crew (0: none); there she lies still, sails shot away, until she is boarded [server, coordinator 2026-12-26].</summary>
    public int KeepAfloatPercent { get; set; }

    public SeaNpcDefinition Clone() => (SeaNpcDefinition)MemberwiseClone();

    public bool Sails => Ai.Length > 0 && !string.Equals(Ai, "Station", StringComparison.OrdinalIgnoreCase);

    public bool Aggressive => string.Equals(Ai, "Hunter", StringComparison.OrdinalIgnoreCase);
}

public sealed class AmmunitionDefinition
{
    public string Name { get; set; } = "";
    public int ShellType { get; set; } = 1;
    public double Hull { get; set; } = 1.4;
    public double Sailor { get; set; } = 0.03;
    public double Sail { get; set; } = 1.4;
    public int Price { get; set; } = 3;
    public int Lot { get; set; } = 10;
    public int Photo { get; set; } = 190104;
    public bool Sold { get; set; }
    /// <summary>Sea battle accidents a hit may cause (client buff keys: BF2052 Ignite, BF2051 Chaos, BF2053 Leak, BF2056
    /// Smoke, BF2054 Damage Square Sail, BF2055 Damage Rudder; research sec2 + the route passive texts).</summary>
    public List<string> Accidents { get; set; } = [];
    /// <summary>The route passive that deepens them (Canister / Chain Canister / Armour Piercing Ball Knowledge).</summary>
    public string AccidentStunt { get; set; } = "";
    /// <summary>Chance a hitting volley causes them before the passive [server].</summary>
    public int AccidentPercent { get; set; } = 10;
}

public sealed class CannonDefinition
{
    public string Name { get; set; } = "";
    public int Model { get; set; } = 2500001;
    public int Grade { get; set; } = 1;
    public int Attack { get; set; } = 10;
    public float Range { get; set; } = 150f;
    public float FireAngle { get; set; } = 90f;
    public float ReloadSeconds { get; set; } = 5f;
    public float BallSpeed { get; set; } = 60f;
    /// <summary>Gun elevation in degrees. 0 (every shipped cannon): the elevation is the one whose ballistic range is
    /// <see cref="Range"/> at <see cref="BallSpeed"/>, so the range stays as designed; a positive value derives the range from
    /// the speed and this elevation instead (Ballistics, docs/sea-and-sky.md "Ballistics").</summary>
    public float Elevation { get; set; }
    public int Weight { get; set; } = 3;
    public int Price { get; set; } = 50;
    public int Photo { get; set; } = 160101;
    public bool Sold { get; set; }

    /// <summary>The shipyards (ShipyardPort.Place) that sell it; empty = every shipyard (the grade-1 Cannon). SHOP-02 (Soldier96
    /// 2026-12-24 "the cannons are all level 1"): only the grade-1 gun was sold, everywhere; the higher grades go to the ports
    /// the period sources name (docs/values/sea.csv, "cannon shelves").</summary>
    public List<string> Ports { get; set; } = [];

    /// <summary>Whether the shipyard of <paramref name="place"/> sells it.</summary>
    public bool SoldAt(string? place) => Sold && (Ports.Count == 0 || (place != null && Ports.Contains(place, StringComparer.OrdinalIgnoreCase)));
}

public sealed class SailClothDefinition
{
    public int Cloth { get; set; }
    public string Name { get; set; } = "";
    public string Item { get; set; } = "";
    public int Price { get; set; } = 100;
}

public sealed class ShipRules
{
    public int HullMax { get; set; } = 400;
    public int CannonsPerSide { get; set; } = 2;
    public int StartCannonsPerSide { get; set; } = 2;
    public int StartAmmunition { get; set; } = 100;
    /// <summary>Silver a recruit costs at a Docker or tavern (treating a wounded one costs half that at the docks, a quarter at a
    /// tavern: WoundedSailorCost). BBO charged 300 a recruit and 150 a treatment (BBO live, 10 hires, 13 treated for 1,950;
    /// docs/research/bbo-deep/econ.md); Reborn takes half: 150 and 75 [owner decision 2026-12-21]. Was 20 [estimate].</summary>
    public int SailorPrice { get; set; } = 150;
    public int SailorsMax { get; set; } = 30;
    public int RepairPricePerPoint { get; set; } = 2;
    /// <summary>Silver a new name for the ship costs, at the Shipyard Boss as in the ship window: nothing [our decision
    /// 2026-12-26]. Was 50 [estimate; no price in the 0.70 data], which only the shipyard mentioned.</summary>
    public int RenamePrice { get; set; } = 0;
    public int PortScene { get; set; } = 1001001;
    public int SinkSeconds { get; set; } = 30;
    public int AggroSeconds { get; set; } = 30;
    public float BroadsideScatter { get; set; } = 6f;
    /// <summary>Height of the gun ports above the water (m): the ballistic range and flight time start there.</summary>
    public float CannonHeight { get; set; } = 2.5f;
    /// <summary>One game day in real seconds (24 game hours of rules.json Clock.HourSeconds = 60): the unit of the ship sheet's
    /// "Last for N days at sea" (Suspend.ini, SupplyDay) and of the low-provisions warning.</summary>
    public int SupplyDaySeconds { get; set; } = 1440;
    /// <summary>
    /// Seconds between two meals of the crew at sea ("Each Time Decrease", Suspend.ini SupplyCost): 30. hhsj.17173.com
    /// 2007-11-17 (research-070 items/extra_world_facts.csv row 238, the 52pk 2008/2010 reposts in v6/rules_found.csv row 71):
    /// "provisions consumed per minute = provisions consumed each time x 2". Soldier96 rc8/rc10: a meal every 24 and then
    /// every 4 real minutes looked like no consumption at all on the high seas.
    /// </summary>
    public int SupplyMealSeconds { get; set; } = 30;
    /// <summary>Sailors one provision feeds a meal at full sail, wounded ones included (SupplyCost = crew / this, rounded up).
    /// 1: "each time = current sailors" (17173 2007), and BBO took exactly healthy + wounded sailors at every one of 628
    /// meals on the high seas, moving or stopped (docs/research/bbo-deep/sea.md). Was 10 [estimate]: the high seas looked
    /// like no consumption at all. A provision weighs 0.1 (BBO BaseWeight; itemprops.json), so the hold carries as much
    /// food per minute as before.</summary>
    public int SailorsPerProvision { get; set; } = 1;
    /// <summary>Meals one "day" of the ship sheet's SupplyDay stands for (BBO: ceil(provisions / (SupplyCost x 2)), 1,748 of
    /// 1,749 readings): the "less than two days" warning comes when four meals are left. Game days (SupplyDaySeconds) still
    /// time the bots' rations.</summary>
    public int SupplyDayMeals { get; set; } = 2;
    /// <summary>The wind at sea: level, direction and their effect on a ship's speed (WindRules, Sessions.SeaWind).</summary>
    public WindRules Wind { get; set; } = new();
    /// <summary>Share of a full-sail meal the crew eats with the sails all the way down (and at anchor, not under way), in
    /// percent; sail levels in between scale linearly. 17173 2007: "sails fully lowered, each time ~ current sailors x 0.09";
    /// IGG 2009: lowering the sail decreases the provision consumption.</summary>
    public int LowSailSupplyPercent { get; set; } = 9;
    /// <summary>Full-sail meals of the crew needed aboard to leave port [Soldier96 rc6 SHIP-04: "a minimum is required to leave
    /// port"]: 6, the 17173 2007 "minimum provisions to leave port = current sailors x 6" against its "each time = current
    /// sailors" (the same ratio as SailorsPerProvision scales). A 0.70 starter (30 provisions, 10 sailors) needs 6.
    /// 0 = no minimum.</summary>
    public int MinProvisionMeals { get; set; } = 6;
    /// <summary>Real minutes before the food runs out, at the present sail, from which the client shows 0.70's provisions icon
    /// (ours, 2027-01-01; 0.70: below three "days" = two minutes at full sail, which still holds as the latest).</summary>
    public int LowProvisionMinutes { get; set; } = 10;
    /// <summary>A ship whose full hold of food lasts less than LowProvisionMinutes times this is warned from this part of it: 3 = a third.</summary>
    public int LowProvisionHoldPart { get; set; } = 3;
    /// <summary>The icon goes out again only when the food lasts this much longer than where it began, in percent ...</summary>
    public int LowProvisionMarginPercent { get; set; } = 25;
    /// <summary>... and has done so for this many seconds (a short stop, a turn with the sails down).</summary>
    public int LowProvisionCalmSeconds { get; set; } = 10;
    /// <summary>Game days of full-sail rations the server tops a BotDirector bot up to when it sets sail [server rule: bots keep
    /// sailing their routes without a Docker visit].</summary>
    public int BotProvisionDays { get; set; } = 2;
    public float PursuitSpeedFactor { get; set; } = 1.25f;
    public float FullSpeedFactor { get; set; } = 1.5f;
    public int BaseHitPercent { get; set; } = 60;
    public int HitPercentPerCannonFightLevel { get; set; } = 3;
    public int GuardDamagePercent { get; set; } = 120;
    public int GuardHullTakenPercent { get; set; } = 80;
    public int PursuitHullTakenPercent { get; set; } = 120;
    public int PursuitHitPenalty { get; set; } = 15;
    public int FullSpeedSailPercent { get; set; } = 60;
    public bool LoseCannonsOnSinking { get; set; } = true;
    public int SunkDurability { get; set; } = 1;
    /// <summary>A captain who cannot pay the repair of a wreck gets it patched for what he has, up to this share of the hull
    /// (2007 FAQ: a sunk ship is kept at durability 1 and must be repaired before sailing; the free patch keeps a broke
    /// captain from being stranded [server rule]).</summary>
    public int EmergencyRepairPercent { get; set; } = 25;
    /// <summary>Share of the crew limit that swims ashore after a sinking when no healthy sailor is left [server rule].</summary>
    public int SurvivorPercent { get; set; } = 25;
    public int SinkReputationLossPercent { get; set; } = 1;
    public int FreeServiceTier { get; set; }
    /// <summary>Ships up to this level have hull and sails repaired free (the starter ship's sailors are free as well:
    /// FreeServiceTier). IGG forum 2013: "free for level 1 ships" [later era, low]; keeps a beginner who was sunk in his first
    /// rebuilt ship from being worse off than before (SEA-07).</summary>
    public int FreeRepairTier { get; set; } = 1;
    public float MinimumSpeed { get; set; } = 3f;
    public int OverloadPercent { get; set; } = 70;
    public int ReferencePropulsion { get; set; } = 60;
    public float PropulsionWeight { get; set; } = 0.5f;
    public float NoSailSpeedFactor { get; set; } = 0.3f;
    public float NoCrewSpeedFactor { get; set; } = 0.3f;
    public float FullLoadSpeedFactor { get; set; } = 0.5f;
    public float WreckedTurnFactor { get; set; } = 0.7f;
    /// <summary>Sail durability share (percent) below which the ship starts to slow down (see CombatRules.ShipSpeed).</summary>
    public int SailSlowdownPercent { get; set; } = 66;
    /// <summary>Share of the crew limit (percent, plus one sailor) that sails the ship at full speed.</summary>
    public int FullSpeedCrewPercent { get; set; } = 42;
    /// <summary>Tenths of a degree a second per point of a ship's Turning (0.70 ship data): 10, as BBO's server sends for eight
    /// ship types of 6 to 12 points (21,500 reports, docs/bbo-sea-1229.md); was 30 [estimate], three times too fast.</summary>
    public int TurnRatePerPoint { get; set; } = 10;

    // ---- firing arcs and crew (docs/sea-combat.md "Crew, arcs and pacing")

    /// <summary>Degrees added to half a cannon's FireAngle when the server checks a player's broadside: the client's turning
    /// ship and the server's dead reckoning disagree by a few degrees while the ship turns [server].</summary>
    public float FireArcSlackDegrees { get; set; } = 3f;
    /// <summary>How far from the ship a mine may be placed (scene units). The client's aiming disc shows only while the point
    /// under the cursor is closer than this ((shipX - x)² + (shipZ - z)² &lt; reach², BBO 203 DPutSeaBomb, which takes the reach
    /// from the server's "scShowBombArea reach" script); the server refuses a point at or beyond it. The value is [server]:
    /// the 0.70 client has no aimed placement and no source gives BBO's reach (docs/research/bbo-sea-combat-rea.md).</summary>
    public float MineReach { get; set; } = 100f;
    /// <summary>Wounded sailors recover every this many seconds (a game half-hour at Clock.HourSeconds 60) [server].</summary>
    public int CrewRecoverySeconds { get; set; } = 30;
    /// <summary>Share of the wounded (at least one sailor) that recovers per period at sea, out of combat [server].</summary>
    public int CrewRecoveryPercentAtSea { get; set; } = 5;
    /// <summary>The same in port (any land scene): ashore the wounded are tended [server].</summary>
    public int CrewRecoveryPercentInPort { get; set; } = 25;
    /// <summary>The captain's doctoring: percent added per level of the Medicine skill (SKILL_LEECHCRAFT, 医术) [server].</summary>
    public int CrewRecoveryPercentPerDoctorLevel { get; set; } = 1;
    /// <summary>No recovery at sea within this many seconds of being hit.</summary>
    public int CrewRecoveryCalmSeconds { get; set; } = 20;
    /// <summary>A ship whose healthy crew is all down cannot work her guns; she is lost only when her hull is gone or boarders
    /// beat the last man (no "sunk by the next hit" with hull left).</summary>
    public bool GunsNeedHealthyCrew { get; set; } = true;

    /// <summary>Storms on the high seas (docs/audit-discoveries-sea.md "Storms").</summary>
    public StormRules Storm { get; set; } = new();
}

/// <summary>
/// Sea storms on the high seas (docs/audit-discoveries-sea.md section 5). They drift over the world maps as clouds everybody
/// sees; a ship that sails into one enters the 0.70 storm scene 1900003 (its own rain, waves and dark sky in
/// ini/weather/1900003.ini), in a copy for her and her party. Sources: IGG "Sea Storm" guide (vc.igg.com aid=113, Wayback
/// 2009-02-28; research-070 igg-site/rules_found.csv row 89): keep away from dark clouds and lightning; hull and sails fall
/// sharply, sailors are wounded, the ship may sink, voyage experience rises; anchoring lowers the damage; one course for a
/// few minutes or waiting gets her out. 0.70 Suspend.ini ("HighSea or storm Scene"), names IDName00000330-332, chart object
/// 4000259. BBO recording of 2026-12-20 ("Wild storm", one visit, 11 hits) for the numbers marked [BBO].
/// </summary>
public sealed class StormRules
{
    public bool Enabled { get; set; } = true;
    /// <summary>The storm scene: 1900003 [0.70 client; BBO opens the same number].</summary>
    public int Scene { get; set; } = 1900003;
    /// <summary>The name key of the scene and of the cloud on the chart, "Wild storm" [0.70 client].</summary>
    public string NameKey { get; set; } = "IDName00000330";
    /// <summary>The cloud on the world map, 0.70 object 4000259 (particles blackcloud, blackcloud_flash, blackcloud_light).</summary>
    public int CloudModel { get; set; } = 4000259;
    /// <summary>Storms adrift on each world map while somebody sails it, along its sea lanes [server estimate].</summary>
    public int PerMap { get; set; } = 28;
    /// <summary>Drift of a storm, world-map units a second [BBO: 151 measurements, 0.196-0.203].</summary>
    public float DriftSpeed { get; set; } = 0.2f;
    /// <summary>A storm blows itself out after this long and another rises elsewhere [server estimate].</summary>
    public int LifeMinSeconds { get; set; } = 600;
    public int LifeMaxSeconds { get; set; } = 1200;
    /// <summary>A ship under way this close to the centre is drawn in [server estimate; BBO ships passed at 4.6 unharmed].</summary>
    public float Radius { get; set; } = 4.5f;
    /// <summary>The captain is warned of a storm on his course within this distance (about 28 s of sailing) [server estimate].</summary>
    public float WarnDistance { get; set; } = 45f;
    /// <summary>Storms keep this far from ports, and half of it from battlefield marks and drifters [server estimate].</summary>
    public float PortClearance { get; set; } = 25f;
    /// <summary>No storms in the regions whose pirates start at this rank or below (Crete and Corsica: the first voyages) [server].</summary>
    public int QuietRegionRank { get; set; } = 1;
    /// <summary>Party members within this distance on the chart go in together [server estimate].</summary>
    public float PartyDistance { get; set; } = 30f;
    /// <summary>No storm takes the ship again for this long after she got out [server estimate].</summary>
    public int CalmSeconds { get; set; } = 120;
    /// <summary>The storm starts this long after the scene change when the client does not report the loaded scene (0x0f) [server].</summary>
    public int LoadGraceSeconds { get; set; } = 12;
    /// <summary>Damage period in the storm [BBO 10.3 s].</summary>
    public int TickSeconds { get; set; } = 10;
    /// <summary>Hull and sail durability lost per period under way, percent of the maximum [server estimate].</summary>
    public float HullPercentPerTick { get; set; } = 4f;
    public float SailPercentPerTick { get; set; } = 6f;
    /// <summary>Chance per period that a healthy sailor is wounded under way [server estimate; BBO 0-2 a hit]. None at anchor [BBO].</summary>
    public int WoundChancePercent { get; set; } = 60;
    /// <summary>Damage at anchor (ship stopped), percent of the sailing damage [server estimate; BBO about 10]. It never sinks her.</summary>
    public int AnchoredDamagePercent { get; set; } = 30;
    /// <summary>Seconds of sailing on one course that bring the ship out ("a few minutes") [server estimate].</summary>
    public int EscapeSailSeconds { get; set; } = 120;
    /// <summary>Course changes within this many degrees still count as one direction [server estimate].</summary>
    public int SteadyCourseDegrees { get; set; } = 30;
    /// <summary>Seconds at anchor after which the storm has passed [BBO: "waiting for 5 minutes"].</summary>
    public int EscapeAnchorSeconds { get; set; } = 300;
    /// <summary>Seconds before the Leave button takes the ship out [BBO: about 31 s].</summary>
    public int LeaveSeconds { get; set; } = 30;
    /// <summary>Voyage experience factor while sailing in a storm: "double EXP under storms; four times Voyage EXP" (mmorpg.com
    /// forum, May 2007, hearsay - research-070 forums-en/rules_found.csv row 34); the slower double is used.</summary>
    public int VoyageExperienceFactor { get; set; } = 2;
    /// <summary>A storm the Sea Mermaid keeps off, at any time in it, pays nothing for its danger (owner 2026-12-29;
    /// ClientSession.SeaMermaid).</summary>
    public bool MermaidForfeitsReward { get; set; } = true;
    /// <summary>Seconds of the raised experience per captain in every ExperienceWindowSeconds, so that chasing storms trains no
    /// faster than the storms before (about 1.7 an hour of 2 minutes each) [server choice].</summary>
    public int ExperienceSeconds { get; set; } = 120;
    public int ExperienceWindowSeconds { get; set; } = 2400;
    /// <summary>The scene state in the storm: WeatherType 5 (heavy cloud) and a gale, the top of the 0.70 0-12 wind scale;
    /// OpenVCO's client draws rain, lightning and thunder for it.</summary>
    public int WeatherType { get; set; } = 5;
    public float WindLevel { get; set; } = 12f;
}

public sealed class SeaData
{
    public ShipRules Rules { get; set; } = new();
    public List<SeaNpcDefinition> Ships { get; set; } = [];
    public List<AmmunitionDefinition> Ammunition { get; set; } = [];
    public List<CannonDefinition> Cannons { get; set; } = [];
    public List<SailClothDefinition> SailCloths { get; set; } = [];

    public AmmunitionDefinition? FindAmmunition(string name) => Ammunition.FirstOrDefault(entry => entry.Name == name);

    public CannonDefinition? FindCannon(string name) => Cannons.FirstOrDefault(entry => entry.Name == name);

    public CannonDefinition DefaultCannon => Cannons.Count > 0 ? Cannons[0] : new CannonDefinition { Name = "IDName00000579" };

    public AmmunitionDefinition DefaultAmmunition => Ammunition.Count > 0 ? Ammunition[0] : new AmmunitionDefinition { Name = "IDName00000333" };
}

public static class SeaNpcs
{
    private static readonly object Gate = new();
    private static SeaData? _data;

    public static SeaData Load(EmulatorSettings settings)
    {
        lock (Gate)
        {
            if (_data != null) return _data;
            string path = settings.Resolve("data\\game\\seanpcs.json");
            _data = File.Exists(path)
                ? JsonSerializer.Deserialize<SeaData>(File.ReadAllText(path), EmulatorSettings.Json) ?? new SeaData()
                : new SeaData();
            Dictionary<string, int> decided = GeneratedContent.DecidedPictures(settings);
            foreach (CannonDefinition cannon in _data.Cannons)
                if (decided.TryGetValue(cannon.Name, out int photo)) cannon.Photo = photo;
            return _data;
        }
    }
}
