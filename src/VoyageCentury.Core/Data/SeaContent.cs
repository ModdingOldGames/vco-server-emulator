using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>Movement and fighting rules of NPC ships that sail (seacombat.json "Ai"; numbers are [server] choices).</summary>
public sealed class SeaAiRules
{
    /// <summary>Period of the AI clock: steering, firing, ramming, boarding.</summary>
    public int TickMilliseconds { get; set; } = 500;
    /// <summary>Patrolling ships sail at this share of their speed; chasing and fleeing ships at full speed.</summary>
    public int PatrolSpeedPercent { get; set; } = 55;
    /// <summary>Default aggro radius of an aggressive ship: base + per rank (sea units).</summary>
    public float AggroRadiusBase { get; set; } = 70f;
    public float AggroRadiusPerRank { get; set; } = 6f;
    /// <summary>A chase breaks off when the ship is this far from its home (instance and patrol ships).</summary>
    public float LeashRadius { get; set; } = 240f;
    /// <summary>Patrol: wander within this radius of home, pausing between legs.</summary>
    public float WanderRadius { get; set; } = 80f;
    public int WanderPauseMinSeconds { get; set; } = 3;
    public int WanderPauseMaxSeconds { get; set; } = 10;
    /// <summary>Below this hull share the ship stops fighting and runs (bosses never run).</summary>
    public int FleeHullPercent { get; set; } = 20;
    /// <summary>Distance kept to the target while manoeuvring, as a share of the cannon range.</summary>
    public int StandOffPercent { get; set; } = 60;
    /// <summary>Seconds between two steering orders while chasing (a new order is sent sooner when the goal moved far).</summary>
    public float SteerSeconds { get; set; } = 1.5f;
    /// <summary>Back home after a broken-off chase, a ship is repaired to full after this many seconds.</summary>
    public int RepairAtHomeSeconds { get; set; } = 20;
    /// <summary>Rate of turn of NPC ships by rank (tenths of a degree per second, first entry = rank 1), measured on BBO
    /// (docs/bbo-sea-1229.md): Armed ships 60 / 60 / 60 / 70 / 70 / 70 at ranks 1-6 and 80 at rank 8, Raiding ships 60 to 100
    /// at ranks 1-5, named captains (bosses) 90 to 140 at ranks 4-10. Ranks not seen take their neighbour's [estimate].</summary>
    public List<int> ArmedTurnRates { get; set; } = [60, 60, 60, 70, 70, 70, 70, 80, 80, 80];
    public List<int> RaidingTurnRates { get; set; } = [60, 70, 80, 90, 100, 100, 100, 100, 100, 100];
    public List<int> BossTurnRates { get; set; } = [90, 90, 90, 90, 100, 110, 120, 130, 140, 140];
    /// <summary>Every other ship (merchants, smugglers, navy, defenders): BBO's Smuggling ship and flagships turn at 60-70.</summary>
    public int TurnRate { get; set; } = 60;

    /// <summary>Rate of turn of a ship with a whole hull (tenths of a degree per second).</summary>
    public int TurnTenths(SeaNpcDefinition ship)
    {
        List<int> rates = ship.Boss ? BossTurnRates : ship.Kind == "Raiding" ? RaidingTurnRates : ship.Kind == "Armed" ? ArmedTurnRates : [];
        return rates.Count == 0 ? TurnRate : rates[Math.Clamp(ship.Rank - 1, 0, rates.Count - 1)];
    }

    public float RamReach { get; set; } = 12f;
    /// <summary>Open water an NPC ship keeps between her hull and another (SeaWorld.Hulls.cs) [estimate].</summary>
    public float KeepClearDistance { get; set; } = 4f;
    public int RamSeconds { get; set; } = 20;
    /// <summary>Ramming is a charge (SeaWorld.Ram.cs): from RamReach the rammer sails at RamChargeSpeedPercent of her
    /// speed over RamAccelerationSeconds, strikes when her track point is RamContactDistance from the target's and breaks
    /// off after RamChargeSeconds without contact [estimate, as PvpRules].</summary>
    public int RamChargeSpeedPercent { get; set; } = 100;
    public float RamAccelerationSeconds { get; set; } = 0.8f;
    public float RamContactDistance { get; set; } = 7f;
    public float RamChargeSeconds { get; set; } = 10f;
    public float BoardReach { get; set; } = 14f;
    /// <summary>Boarders throw their hooks at BoardReach; both ships are hauled together to BoardAlongsideDistance over
    /// GrapplePullSeconds before the crews fight [estimate, as PvpRules].</summary>
    public float GrapplePullSeconds { get; set; } = 2.5f;
    public float BoardAlongsideDistance { get; set; } = 6f;
    public int BoardSeconds { get; set; } = 30;
    public int BoardingRounds { get; set; } = 3;
    /// <summary>Raiders board only with this many sailors per 100 of the target's healthy crew (130 = a third more) [server].</summary>
    public int BoardCrewAdvantagePercent { get; set; } = 130;
    /// <summary>... and only after this many seconds of fighting, unless the target's hull is already below BoardTargetHullPercent:
    /// the guns soften a ship before the grapples fly (2007 boarding came after the broadsides) [server].</summary>
    public int BoardAfterSeconds { get; set; } = 45;
    public int BoardTargetHullPercent { get; set; } = 50;
    /// <summary>Degrees added to half the cannon's FireAngle when an NPC ship checks its arc [server].</summary>
    public float FireArcSlackDegrees { get; set; } = 3f;
    /// <summary>Captains with any notoriety are not attacked by NPC pirate ships (0.70 Suspend.ini Other_000010503: "when
    /// Notoriety is 0, you will be attacked by Pirates NPC"); the wanted (notoriety at the pirate mark) meet the navy.</summary>
    public bool PiratesSpareWanted { get; set; } = true;
}

/// <summary>Random encounters at sea (seacombat.json "Encounters").</summary>
public sealed class EncounterRules
{
    public bool Enabled { get; set; } = true;
    /// <summary>Chance (percent) per 100 units sailed, before the region's danger and the cargo factor.</summary>
    public double ChancePercentPer100Units { get; set; } = 2.5;
    /// <summary>Danger of waters outside every battlefield region (percent of the base chance).</summary>
    public int OpenSeaDangerPercent { get; set; } = 40;
    /// <summary>The 2007 task texts: "take goods to sail off, or pirates won't appear". Without trade goods aboard the chance
    /// is cut to this share (0 = pirates only ever come for cargo).</summary>
    public int WithoutCargoPercent { get; set; } = 20;
    public int CooldownSeconds { get; set; } = 120;
    /// <summary>Encounters only in these scene kinds: the high seas (1000001/1000003) and offshore scenes.</summary>
    public List<int> OceanScenes { get; set; } = [1000001, 1000003];
    public bool InOffshoreScenes { get; set; } = true;
    /// <summary>How far from the captain a fight's ships appear: beyond every ordinary gun (Cannon 150, Howitzer 195), so both
    /// sides see one another and sail a few seconds before the first shot (Soldier96 2026-12-26: 75 started in the middle of
    /// the fire). The first ship ahead of him or abeam, never behind his back; the rest of a group fanned out behind it.</summary>
    public float SpawnDistance { get; set; } = 220f;
    /// <summary>Encounter ships give up when their quarry is this far away (it escaped): the start distance plus the same way to
    /// flee as before (320 - 75 = 245).</summary>
    public float EscapeDistance { get; set; } = 465f;
    /// <summary>Pirates sighted but not yet engaged: the captain slips away this far from where they were sighted (unchanged
    /// by the start distance).</summary>
    public float SlipDistance { get; set; } = 320f;
    /// <summary>Encounter ships left without a fight vanish after this long.</summary>
    public int DespawnSeconds { get; set; } = 300;
    /// <summary>IGG Newbie FAQ: "You can choose to bribe, or you can choose to attack."</summary>
    public bool BribeEnabled { get; set; } = true;
    public int BribeSilverPerLevel { get; set; } = 25;
    public int AnswerSeconds { get; set; } = 20;
    /// <summary>"If the pirate ship's level is low, you can threaten it": pirates this many levels below the captain's Sea
    /// Battle level turn away on their own.</summary>
    public int ThreatenLevelMargin { get; set; } = 20;
    /// <summary>IGG "Fight in a Sea Battle": "When the battle begins, it will turn into the scene in offing" — a battle on the
    /// high seas is fought in the offshore scene of the nearest port.</summary>
    public bool PullIntoOffshore { get; set; } = true;
    /// <summary>SEA-03: a battle begun on the High Seas is fought in its own copy of the open-sea scene
    /// (<see cref="OpenSeaScene"/>) with only the engaged ships, not in the nearest port's offshore scene [server].</summary>
    public bool OpenSeaBattles { get; set; } = true;
    /// <summary>The 0.70 open-sea scene the battle copies use (1900001, also the Sea Battlefields' host).</summary>
    public int OpenSeaScene { get; set; } = 1900001;
    /// <summary>Wanted players (pirates) meet navy patrol ships instead of pirates.</summary>
    public bool WantedMeetNavy { get; set; } = true;
    /// <summary>Players under this total level are never ambushed (0 = off).</summary>
    public int ProtectedBelowTotalLevel { get; set; }
    /// <summary>Ship types that attack in encounters: raiders only (BBO; owner's decision 2026-12-25). Smugglers sail at night
    /// and near the pirate bases and leave captains alone; "Armed Ships spawn only in the Sea Battlefields and Adventure Island
    /// offshores, never on the high seas" (17173 zt2, research table sec2).</summary>
    public List<string> EncounterKinds { get; set; } = ["Raiding"];
    /// <summary>Ship types a captain can sight because an open task of his asks for them (SeaWorld.QuestShipFor): the task's
    /// ship keeps her distance and fights only when he gives chase, whatever his own ship's level [server].</summary>
    public List<string> QuestShipKinds { get; set; } = ["Raiding", "Smuggling"];
    /// <summary>Such a ship keeps the name and look the task asks for, but fights, pays and drops as a pirate of at most the
    /// captain's ship level (a starter ship counts as 1), so a task can be finished with the ship its captain sails [server].</summary>
    public bool QuestShipRankCappedByShip { get; set; } = true;
    /// <summary>Chance (percent per 100 units, times the region's danger, whatever the hold carries) to sight such a ship. A little
    /// above the attacks' own 2.5: a group of 1-3 raiders or smugglers used to bring 1.14 raiders a time, one ship comes now, so
    /// no task takes longer than it did [server].</summary>
    public double QuestShipChancePercentPer100Units { get; set; } = 3;
    /// <summary>Such a ship is sighted at the latest after this long under way in her waters, whatever the dice say (0 = dice only).
    /// The dice go by distance, and on the world map a ship makes a fraction of the units she makes offshore [server].</summary>
    public int QuestShipSureSeconds { get; set; } = 600;
    /// <summary>Attackers are never of a higher rank than the captain's ship level (a starter ship counts as 1), whatever the
    /// region's lowest rank and the goods aboard (BBO; owner's decision 2026-12-25).</summary>
    public bool RankCappedByShip { get; set; } = true;
    /// <summary>The Negotiation stunt (US_NEGOTIATE, 交涉术) "reduces the silver bribe demanded by NPC pirate raiders":
    /// percent off per stunt level, at most MaxNegotiationPercent [server numbers].</summary>
    public int NegotiationPercentPerLevel { get; set; } = 5;
    public int MaxNegotiationPercent { get; set; } = 50;
    /// <summary>Fixed RNG seed for encounters (0 = random).</summary>
    public int Seed { get; set; }
    /// <summary>Without trade goods aboard the pirates are opportunists sized to the captain: rank at most his ship's level
    /// (ships.json tier, 0 = starter ship) + this, from his Sea Battle level (1 + level / 12), and the region's lowest rank is
    /// not enforced (the IGG FAQ ties the rank to the goods; with none aboard the rank is ours) [server].</summary>
    public int NoCargoRankAboveShipTier { get; set; } = 1;
    /// <summary>Encounters from this rank on are 1-3 ships, below it a single one [server]; 0 = always a single ship (BBO;
    /// owner's decision 2026-12-25).</summary>
    public int GroupsFromRank { get; set; } = 0;
}

/// <summary>One rank of the pirate ladder (client ship-captain names, IDName00005019-5031) with its ship's numbers.</summary>
public sealed class PirateRank
{
    public int Rank { get; set; }
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public int Level { get; set; } = 1;
    public int Model { get; set; } = 2011001;
    public int Hull { get; set; } = 400;
    public int Sail { get; set; } = 300;
    public int Sailors { get; set; } = 30;
    public int Cannons { get; set; } = 2;
    public string Cannon { get; set; } = "IDName00000579";
    public string Ammunition { get; set; } = "IDName00000333";
    public int HitPercent { get; set; } = 55;
    public int ArmourHull { get; set; }
    public int ArmourSail { get; set; }
    public float Speed { get; set; } = 9f;
    public int Gold { get; set; } = 150;
    public int Reputation { get; set; } = 10;
    /// <summary>Sea Battle experience per point of damage (and of the sinking) against this rank, percent: the ladder's hull and
    /// sails follow BBO's (docs/research/pirate-ship-hp.md) and fights are shorter: this keeps the experience per minute of
    /// fighting where the older, sturdier ladder had it [server].</summary>
    public int ExperiencePercent { get; set; } = 100;
    /// <summary>Hull share under which this rank's pirates run (0 = they fight to the end, -1 = Ai.FleeHullPercent). Rank 1 stays:
    /// a beginner's guns cannot finish a ship that runs, and only sunk ships count for his first sea tasks (SEA-07) [server].</summary>
    public int FleePercent { get; set; } = -1;
}

/// <summary>Ship type of a pirate (client task names: Smuggling, Raiding, Armed Ship) as multipliers on its rank.</summary>
public sealed class PirateKind
{
    public string Name { get; set; } = "";
    public int HullPercent { get; set; } = 100;
    public int CannonsPercent { get; set; } = 100;
    public int SpeedPercent { get; set; } = 100;
    public int GoldPercent { get; set; } = 100;
    public int ArmourPercent { get; set; } = 100;
    public bool Rams { get; set; }
    public bool Boards { get; set; }
    /// <summary>Salvage includes trade goods of the rank's level (smugglers carry cargo).</summary>
    public bool Cargo { get; set; }
    /// <summary>Relative weight when an encounter picks a kind.</summary>
    public int Weight { get; set; } = 1;
}

/// <summary>Multipliers for elite ships and bosses.</summary>
public sealed class ShipGrade
{
    public int HullPercent { get; set; } = 100;
    public int CannonsPercent { get; set; } = 100;
    public int SailorsPercent { get; set; } = 100;
    public int GoldPercent { get; set; } = 100;
    public int HitBonus { get; set; }
    public int ExperiencePercent { get; set; } = 100;
}

/// <summary>A battlefield region (client names "Crete Battlefield" ... IDName00006060-6110): where its pirates appear and
/// how strong they are.</summary>
public sealed class SeaRegion
{
    public string Key { get; set; } = "";
    /// <summary>Prefix of ship names ("Crete" -> "Crete Peg Leg Raiding Ship").</summary>
    public string ShipPrefix { get; set; } = "";
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public int MinRank { get; set; } = 1;
    public int MaxRank { get; set; } = 2;
    public int DangerPercent { get; set; } = 100;
    /// <summary>Ports (economy.json places) whose world-map marks and offshore scenes make up the region.</summary>
    public List<string> Ports { get; set; } = [];
    /// <summary>World-map radius around each anchor port.</summary>
    public float Radius { get; set; } = 160f;
    /// <summary>Offshore scene groups (scene / 1000) of islands without a port that belong to the region (Crete 1505).</summary>
    public List<int> Groups { get; set; } = [];
    public string Source { get; set; } = "";
}

public sealed class SeaInstanceFleet
{
    public int Rank { get; set; } = 1;
    public string Kind { get; set; } = "Raiding";
    public int Count { get; set; } = 3;
    /// <summary>Name override (default: region prefix + rank + kind).</summary>
    public string Name { get; set; } = "";
    public bool Elite { get; set; }
    public string Loot { get; set; } = "";
    public int RespawnSeconds { get; set; } = 180;
}

public sealed class SeaInstanceBoss
{
    public string Name { get; set; } = "";
    public int Rank { get; set; } = 4;
    public string Kind { get; set; } = "Armed";
    public int Model { get; set; }
    public string Cannon { get; set; } = "";
    public string Loot { get; set; } = "";
    public int RespawnSeconds { get; set; } = 1200;
    public string Source { get; set; } = "";
}

/// <summary>A sea instance: pirate waters with fleets, elites and a boss, hosted in a client 1.21 sea scene.</summary>
public sealed class SeaInstance
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int Scene { get; set; }
    public string Region { get; set; } = "";
    /// <summary>Ship name prefix (default: the region's).</summary>
    public string ShipPrefix { get; set; } = "";
    /// <summary>Zone centre; NaN = placed automatically (open main water far from every scene link).</summary>
    public float X { get; set; } = float.NaN;
    public float Z { get; set; } = float.NaN;
    public float Radius { get; set; } = 90f;
    public int MinSeaBattleLevel { get; set; }
    public int RecommendedTeam { get; set; } = 1;
    /// <summary>Every this many minutes the instance is restored (all ships afloat at home) once no player is inside.</summary>
    public int ResetMinutes { get; set; } = 60;
    public List<SeaInstanceFleet> Fleets { get; set; } = [];
    public SeaInstanceBoss? Boss { get; set; }
    public string Source { get; set; } = "";
}

/// <summary>
/// NPC ships on the world map (seacombat.json "WorldSpawns", research table sec2_sea_npcs_and_bosses): battlefield armed
/// ships and flagships, the 14 trade-goods-lured pirate bosses and the 6 patrolling sea world bosses. Touching one moves
/// the fight to the nearest offshore scene (docs/sea-combat.md).
/// </summary>
public sealed class WorldShipSpawn
{
    public string Key { get; set; } = "";
    /// <summary>Battlefield, Flagship, LuredBoss, WorldBoss.</summary>
    public string Group { get; set; } = "";
    /// <summary>Name override (default: prefix + rank + kind).</summary>
    public string Name { get; set; } = "";
    public string Prefix { get; set; } = "";
    /// <summary>World map scene; 0 = the map of the nearest economy port to the first point.</summary>
    public int Scene { get; set; }
    /// <summary>One ship per point (x, z on the world map); a route's waypoints when RoutePorts is empty and Patrols.</summary>
    public List<float[]> Points { get; set; } = [];
    /// <summary>Rank per point (cycled).</summary>
    public List<int> Ranks { get; set; } = [1];
    public string Kind { get; set; } = "Armed";
    public int Hull { get; set; }
    public int Sail { get; set; }
    public int Sailors { get; set; }
    public bool Elite { get; set; }
    public bool Boss { get; set; }
    /// <summary>Only attacks captains carrying trade goods (the lured bosses).</summary>
    public bool LuredByCargo { get; set; }
    /// <summary>Hunts captains that come close (battlefields); false = only fights when attacked.</summary>
    public bool Aggressive { get; set; } = true;
    /// <summary>Patrol route through these ports (economy.json places), back and forth.</summary>
    public List<string> RoutePorts { get; set; } = [];
    public int RespawnSeconds { get; set; } = 120;
    /// <summary>Respawn is drawn between RespawnSeconds and this (0 = fixed).</summary>
    public int RespawnMaxSeconds { get; set; }
    /// <summary>Minutes after server start before the first spawn (the world bosses' post-maintenance timers).</summary>
    public int FirstSpawnMinutes { get; set; }
    public string Cannon { get; set; } = "";
    public int Model { get; set; }
    public string Loot { get; set; } = "";
    public string Source { get; set; } = "";
    public string Confidence { get; set; } = "";
}

/// <summary>A world-map entrance of a sea battlefield: the guide's zone point, entered by sailing into it. Each entrance
/// leads into its own copy of the battlefield (a Chinese closed-test patch note, year not given: "the four entrances of a
/// region no longer share one scene"), with pirates of its rank.</summary>
public sealed class BattlefieldEntrance
{
    public float X { get; set; }
    public float Z { get; set; }
    /// <summary>Pirate rank of the copy behind this entrance (the guide's ring band).</summary>
    public int Rank { get; set; } = 1;
}

/// <summary>
/// A Sea Battlefield as an instanced sea area (seacombat.json "Battlefields", docs/sea-combat.md 4c): world-map entrances
/// marked with the blue anchor, a copy of a host sea scene per entrance shared by every captain who sails in, endless pirates
/// of the entrance's rank thicker towards the centre (the wreck), a flagship on a long timer, the Leave button.
/// </summary>
public sealed class SeaBattlefield
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Client name key (IDName00006060-6110 "... Battlefield").</summary>
    public string NameKey { get; set; } = "";
    /// <summary>The pirates in the entry line "Here is a beachhead of [Crete Pirates]".</summary>
    public string Pirates { get; set; } = "";
    /// <summary>Name over the entrance marks; empty = the battlefield's 0.70 name (Name, e.g. IDName00006069 "Crete
    /// Battlefield"). It used BBO's later "Cretan Pirates Instance" label; 0.70 has no sea instances, only these battlefields
    /// (Soldier96 2026-12-18 BATTLEFIELD-01) [client].</summary>
    public string InstanceName { get; set; } = "";
    public string MarkName => InstanceName.Length > 0 ? InstanceName : Name.Length > 0 ? Name : $"{Pirates} Battlefield";
    /// <summary>Ship name prefix ("Crete" -> "Crete Peg Leg Armed Ship").</summary>
    public string Prefix { get; set; } = "";
    /// <summary>World map of the entrances.</summary>
    public int Map { get; set; } = 1000001;
    /// <summary>The 0.70 map2 marker (wx, wz) of the battlefield's name: where the minimap and the world map label it.</summary>
    public float MarkX { get; set; }
    public float MarkZ { get; set; }
    public List<BattlefieldEntrance> Entrances { get; set; } = [];
    /// <summary>Sea scene that hosts the copies (0 = BattlefieldRules.HostScene).</summary>
    public int HostScene { get; set; }
    public string Kind { get; set; } = "Armed";
    /// <summary>Flagship: in the copy of the hardest entrance (highest rank, first such).</summary>
    public SeaInstanceBoss? Flagship { get; set; }
    public int FlagshipRespawnMaxSeconds { get; set; }
    /// <summary>World-map ship spawns (WorldSpawns keys) the battlefield replaces: its ring ships and flagship move inside.</summary>
    public List<string> Replaces { get; set; } = [];
    public int MinSeaBattleLevel { get; set; }
    public string Source { get; set; } = "";
    public string Confidence { get; set; } = "";
}

/// <summary>Rules shared by every battlefield (seacombat.json "BattlefieldRules"; numbers are [estimate] unless noted).</summary>
public sealed class BattlefieldRules
{
    public bool Enabled { get; set; } = true;
    /// <summary>0.70 sea scene that hosts the copies: the open-sea scene 1900001 (VIDICON huge, FOGTYPE sea, one round open sea).</summary>
    public int HostScene { get; set; } = 1900001;
    /// <summary>World-map reach of an entrance (world-map units, about 1/20 of a sea scene).</summary>
    public float EntranceRadius { get; set; } = 3f;
    /// <summary>A player's ship lying still on an entrance this long is told to click the anchor (0 = never) [server].</summary>
    public int EntranceHintSeconds { get; set; } = 6;
    /// <summary>Radius of the pirate waters in the host scene; ships are placed in three bands around the centre (the wreck).</summary>
    public float Radius { get; set; } = 220f;
    /// <summary>Ships per band (inner, middle, outer): the inner band is the smallest, so the pirates are thickest there
    /// (2004 Crete guide: "the closer to the wreck, the more pirates").</summary>
    public int InnerShips { get; set; } = 3;
    public int MiddleShips { get; set; } = 3;
    public int OuterShips { get; set; } = 2;
    /// <summary>A sunk pirate comes back after a time drawn between these (endless spawning).</summary>
    public int RespawnSeconds { get; set; } = 90;
    public int RespawnMaxSeconds { get; set; } = 180;
    /// <summary>Centre of the pirate waters in the host scene (null = found on the scene's water). 1900001 is one round open
    /// sea 50 000 units across; the prologue ship starts at (2598, 1500) [client scene data].</summary>
    public float? CentreX { get; set; }
    public float? CentreZ { get; set; }
    /// <summary>Captains arrive this far from the centre, on its south side, facing it.</summary>
    public float ArrivalDistance { get; set; } = 320f;
    /// <summary>The Leave button works after this many seconds without being attacked: 10, the 0.70 button's grey tooltip
    /// Other_00001057 and BBO (LeaveState enabled 10.1-10.5 s after entering a battle, greyed spans of 10 s and more after
    /// hits, 75 transitions; docs/research/bbo-deep/sea.md). Was 30 (Chinese closed-test patch note).</summary>
    public int LeaveQuietSeconds { get; set; } = 10;
    /// <summary>The entry line (BBO chat log 2026-12-13; {0} = the battlefield's pirates).</summary>
    public string EntryText { get; set; } = "Here is a beachhead of [{0}]. Be careful of battleship ambushes.";
    /// <summary>World-map marker object: the 0.70 world-map anchor ring 4000256 (锚特效, the glowing blue anchor on a blue
    /// ring that also marks the world-map ports), as BBO marks its battlefield entrances (user's BBO screenshot 2026-12-13:
    /// "Cretan Pirates Instance" over that anchor at the Crete battlefield).</summary>
    public int MarkerModel { get; set; } = 4000256;
}

/// <summary>A drop of a sea loot table; Photo overrides the item's own icon (the beta's drawings have none).</summary>
public sealed class SeaLootDrop
{
    public string Item { get; set; } = "";
    public int Amount { get; set; } = 1;
    public int ChancePercent { get; set; } = 100;
    public int Photo { get; set; }
}

/// <summary>What the wreck of any pirate ship of a rank can give besides its silver (seacombat.json Finds; DROP-03): round shot
/// always, now and then other shot, a gun, a figurehead, a plate of armour, a hook or thrower, a kit. Shot and its amounts at
/// ranks 1-6 as on BBO (202 wrecks, docs/bbo-sea-1229.md); the rest rarer than there, so that what a shop pays for it stays
/// below the ship's own silver (docs/sea-combat.md section 6).</summary>
public sealed class SeaFinds
{
    public int Rank { get; set; }
    public int ShotMin { get; set; }
    public int ShotMax { get; set; }
    public List<string> Guns { get; set; } = [];
    public double GunPercent { get; set; }
    public double FigureheadPercent { get; set; }
    public double ArmourPercent { get; set; }
    public double FittingPercent { get; set; }
    public double KitPercent { get; set; }
}

/// <summary>seacombat.json: NPC ship AI, encounters, the pirate ladder, battlefield regions, sea instances and loot.</summary>
public sealed class SeaCombatData
{
    public SeaAiRules Ai { get; set; } = new();
    public EncounterRules Encounters { get; set; } = new();
    public List<PirateRank> Ranks { get; set; } = [];
    public List<PirateKind> Kinds { get; set; } = [];
    public List<SeaFinds> Finds { get; set; } = [];
    /// <summary>Chances of the other shot of a wreck: armour piercing, canister or chain, a quality kind (BBO: 39 %, 20 % and 7 %
    /// of 202 wrecks).</summary>
    public double PiercingPercent { get; set; } = 35;
    public double CanisterPercent { get; set; } = 15;
    public double QualityShotPercent { get; set; } = 5;
    /// <summary>Chance that a raider has provisions aboard (BBO: 7 of 30 raiders, none of the armed ships), and how many, in
    /// percent of the crew of her rank.</summary>
    public double ProvisionPercent { get; set; } = 25;
    public int ProvisionCrewPercent { get; set; } = 50;
    public ShipGrade Elite { get; set; } = new() { HullPercent = 200, CannonsPercent = 150, SailorsPercent = 150, GoldPercent = 300, HitBonus = 5, ExperiencePercent = 300 };
    public ShipGrade Boss { get; set; } = new() { HullPercent = 600, CannonsPercent = 200, SailorsPercent = 300, GoldPercent = 1000, HitBonus = 10, ExperiencePercent = 1000 };
    public List<SeaRegion> Regions { get; set; } = [];
    /// <summary>Ship name prefix and rank range outside every region.</summary>
    public string OpenSeaPrefix { get; set; } = "";
    public List<SeaInstance> Instances { get; set; } = [];
    public List<WorldShipSpawn> WorldSpawns { get; set; } = [];
    /// <summary>Sea Battlefields as instanced sea areas (SeaWorld.Battlefields).</summary>
    public List<SeaBattlefield> Battlefields { get; set; } = [];
    public BattlefieldRules BattlefieldRules { get; set; } = new();
    /// <summary>Ambient traffic on the world maps: trade ships, convoys, patrols, frigates, night smugglers (SeaWorld.Traffic).</summary>
    public SeaTrafficRules Traffic { get; set; } = new();
    /// <summary>World-map NPC ships: aggro and wander radius in world-map units (the map is about 1/20 of a sea scene).</summary>
    public float OceanAggroRadius { get; set; } = 8f;
    public float OceanWanderRadius { get; set; } = 4f;
    /// <summary>World-map units within which a world-map ship and a captain meet and the battle starts: the toy ships nearly
    /// touch. A hunter that has sighted a captain within OceanAggroRadius (or its ChaseRadius) sails at him until then, and a
    /// captain who clicked a ship sails after it until then. Soldier96 2026-12-18 SEA-05: the battle started from too far
    /// away ("it should be triggering if i reach him like really close"); the 0.70 files hold no radius [estimate].</summary>
    public float OceanContactRadius { get; set; } = 3f;
    /// <summary>A world-map target clicked for attack is pursued while within this radius (world-map units) and for at most
    /// OceanPursuitSeconds; the battle starts within OceanContactRadius [estimate; Soldier96 rc6 SEA-01, 2026-12-18 SEA-05].</summary>
    public float OceanPursuitRadius { get; set; } = 120f;
    public int OceanPursuitSeconds { get; set; } = 180;
    /// <summary>A captain who escapes from a world-map ship's battle sees it back on the map after this long.</summary>
    public int OceanReturnSeconds { get; set; } = 60;
    /// <summary>Navy ships sent after wanted players (client names "Patrol Warship" IDName00005709).</summary>
    public string NavyShipName { get; set; } = "Patrol Warship";
    /// <summary>Cannons that only NPC bosses carry (and drop): added to seanpcs.json's list.</summary>
    public List<CannonDefinition> Cannons { get; set; } = [];
    /// <summary>Named loot tables (elites, bosses); every other ship gets its rank's salvage.</summary>
    public Dictionary<string, List<SeaLootDrop>> Loot { get; set; } = [];
    /// <summary>Chance (percent) that a sunk Raiding or Armed ship yields materials of its level (cloth).</summary>
    public int MaterialPercent { get; set; } = 30;
    /// <summary>[OpenVCO] Chance (percent) that a named ship whose captain has a drawing gives it up while a task asks for that
    /// drawing (owner 2026-12-29); without the task it is one of ten to twelve at DrawingDrops.ChancePercent.</summary>
    public int QuestDrawingPercent { get; set; } = 30;
    /// <summary>Sea Battle experience for a sinking: the ship's hull x this / 100 (elite and boss grades multiply it).</summary>
    public int SinkExperiencePercentOfHull { get; set; } = 50;
    /// <summary>Protecting Flag items (SeaProtect buff, client Suspend.ini/suspend_goods.ini: "will not be robbed by NPC
    /// pirates within N hours"): item name -> hours. While it lasts no encounter starts and no pirate hunter goes for the
    /// captain (sea instances excepted: they are entered on purpose); navy ships still chase wanted captains.</summary>
    public Dictionary<string, int> ProtectingFlags { get; set; } = [];

    public PirateRank RankOf(int rank)
    {
        if (Ranks.Count == 0) return new PirateRank { Rank = 1, Name = "Peg Leg" };
        return Ranks.FirstOrDefault(r => r.Rank == rank) ?? (rank < Ranks[0].Rank ? Ranks[0] : Ranks[^1]);
    }

    public PirateKind KindOf(string name)
        => Kinds.FirstOrDefault(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase)) ?? new PirateKind { Name = name };

    public SeaRegion? RegionOf(string key) => Regions.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));
}

public static class SeaContent
{
    /// <summary>Reads data/game/seacombat.json (a fresh copy per server: tests tune it at run time).</summary>
    public static SeaCombatData Load(EmulatorSettings settings)
    {
        string path = settings.Resolve("data\\game\\seacombat.json");
        if (!File.Exists(path)) return new SeaCombatData();
        try
        {
            return JsonSerializer.Deserialize<SeaCombatData>(File.ReadAllText(path), EmulatorSettings.Json) ?? new SeaCombatData();
        }
        catch (Exception exception)
        {
            Log.Warn("Sea", $"seacombat.json unreadable: {exception.Message}");
            return new SeaCombatData();
        }
    }

    /// <summary>A pirate ship of a rank and kind, named the client's way: "{prefix} {rank} {kind} Ship".</summary>
    public static SeaNpcDefinition Pirate(SeaCombatData data, int id, int scene, string prefix, int rank, string kind, float x, float z,
        string name = "", ShipGrade? grade = null)
    {
        PirateRank r = data.RankOf(rank);
        PirateKind k = data.KindOf(kind);
        grade ??= new ShipGrade();
        string shipName = name.Length > 0 ? name : $"{(prefix.Length > 0 ? prefix + " " : "")}{r.Name} {k.Name} Ship";
        return new SeaNpcDefinition
        {
            Id = id,
            Scene = scene,
            Model = r.Model,
            Name = shipName,
            Level = r.Level,
            Rank = r.Rank,
            Kind = k.Name,
            Hull = Math.Max(10, r.Hull * k.HullPercent / 100 * grade.HullPercent / 100),
            Sail = Math.Max(10, r.Sail * grade.HullPercent / 100),
            Sailors = Math.Max(5, r.Sailors * grade.SailorsPercent / 100),
            Cannons = Math.Max(1, r.Cannons * k.CannonsPercent / 100 * grade.CannonsPercent / 100),
            Cannon = r.Cannon,
            Ammunition = r.Ammunition,
            ArmourHull = r.ArmourHull * k.ArmourPercent / 100,
            ArmourSail = r.ArmourSail * k.ArmourPercent / 100,
            HitPercent = Math.Clamp(r.HitPercent + grade.HitBonus, 5, 100),
            Gold = Math.Max(1, r.Gold * k.GoldPercent / 100 * grade.GoldPercent / 100),
            Reputation = r.Reputation * Math.Max(1, grade.GoldPercent / 100),
            Speed = r.Speed * k.SpeedPercent / 100f,
            Rams = k.Rams,
            Boards = k.Boards,
            CarriesCargo = k.Cargo,
            FleePercent = r.FleePercent,
            ExperiencePercent = grade.ExperiencePercent,
            HitExperiencePercent = Math.Max(0, r.ExperiencePercent),
            SailCloth = SeaNpcDefinition.PirateBlackSailCloth,
            X = x,
            Z = z,
        };
    }
}
