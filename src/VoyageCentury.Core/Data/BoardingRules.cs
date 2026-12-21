namespace VoyageCentury.Core.Data;

/// <summary>A point on the boarding deck (scene 1016014 local X/Y/Z).</summary>
public sealed class DeckPoint
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }

    public DeckPoint() { }

    public DeckPoint(float x, float y, float z) => (X, Y, Z) = (x, y, z);
}

/// <summary>One of the two ships drawn on the deck: where its captain arrives, where its five crew representatives stand and
/// where its mast is attacked.</summary>
public sealed class DeckShipLayout
{
    public DeckPoint Start { get; set; } = new();
    public List<DeckPoint> Crew { get; set; } = [];
    public DeckPoint Mast { get; set; } = new();
    /// <summary>Where the sailor fight is fought when this ship is the player captain's: both crews form up in lines on
    /// either side of this point before they close (null: the start) [Reborn choice: about 7 m from the start towards the
    /// middle of the two decks, where the client turns the camera on arrival (WorldController.FaceDeckMiddle), not the far
    /// ends of both decks].</summary>
    public DeckPoint? Front { get; set; }
}

/// <summary>
/// The boarding deck fight (docs/research/boarding.md; research BBO-REA-Stats/boarding HANDOVER.md). After a successful haul
/// both captains are moved into a managed copy of scene 1016014 (0.70 maptype 6, the only map with the sailor order panel),
/// fight on foot with a captain and up to five sailor representatives per side, and return to their saved sea position.
/// Values marked [estimate] have no 0.70 source (captain and sailor stats, hooks, mast link, casualty conversion) and are
/// Reborn choices kept in line with 0.70 land monsters of the ship's level; [client] values are read from the 0.70 files.
/// </summary>
public sealed class BoardingRules
{
    /// <summary>Deck fights on (false: the old calculated crew rounds at sea, ClientSession.Board).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The boarding deck: 0.70 map/1016014.ini maptype 6 [client].</summary>
    public int DeckScene { get; set; } = 1016014;

    /// <summary>Player against player boardings on the deck. Off: PvP keeps the calculated crew rounds (not yet tested on the
    /// deck; ship ownership transfer has no verified rule).</summary>
    public bool PlayerVersusPlayer { get; set; }

    /// <summary>The attacker takes the ship of locator "start" (Layouts[0]), the defender "start1" (Layouts[1]). No observation
    /// binds a start to the attacker [estimate, reversible].</summary>
    public bool AttackerOnStart { get; set; } = true;

    /// <summary>The two ships of 1016014: starts nudged off the geometry (start) or onto the floor (start1), man01-05 and
    /// man06-10 crew marks, all tested for clearance and links (research deck.json) [client + probe]. Mast points: the foot
    /// of each ship's mast in the deck model (rays at the mast base from two camera angles in game, 2026-12-20: side 0 about
    /// 23.4,-4.6..-5.2, side 1 about -0.8,-3.3; the 0.70 deck minimap 1016014.bmp shows side 1's mast and yard there too)
    /// [client geometry]; the earlier (21,5) / (0,5) were open deck with no mast.</summary>
    public List<DeckShipLayout> Layouts { get; set; } =
    [
        new DeckShipLayout
        {
            Start = new DeckPoint(15.97f, 4.763f, -12.4f),
            Crew = [new(19.43f, 2.41f, 14.86f), new(21.397f, 2.461f, 19.817f), new(21.208f, 2.403f, 10.521f), new(19.94f, 2.42f, 0.298f), new(20.905f, 2.407f, -3.541f)],
            Mast = new DeckPoint(23.5f, 2.5f, -4.8f),
            Front = new DeckPoint(12.5f, 2.5f, -5.5f),
        },
        new DeckShipLayout
        {
            Start = new DeckPoint(2.737f, 2.688f, -6.986f),
            Crew = [new(3.35f, 2.512f, 3.142f), new(4.326f, 2.516f, 21.091f), new(5.216f, 2.513f, 14.294f), new(3.082f, 2.516f, 17.98f), new(4.898f, 2.564f, -0.263f)],
            Mast = new DeckPoint(-0.7f, 2.6f, -3.2f),
            Front = new DeckPoint(5f, 2.6f, -2.5f),
        },
    ];

    /// <summary>Where the grappling hooks hold the ships together: along the seam between the hulls (x about 9.5) [estimate:
    /// the number of hooks and their places are not known].</summary>
    public List<DeckPoint> Hooks { get; set; } = [new(9.5f, 2.5f, -8f), new(9.5f, 2.5f, 5f), new(9.5f, 2.5f, 20f)];

    /// <summary>Sailor representatives per side: "each captain with five sailors" (17173 skills page) and the two sets of five
    /// man labels [high]; fewer when fewer healthy sailors are aboard.</summary>
    public int SailorsPerSide { get; set; } = 5;

    /// <summary>A sailor on "attack the sailors" forms up on his side's front (DeckShipLayout.Front) first, unless an enemy
    /// is within this many metres: then he goes for him at once [Reborn choice].</summary>
    public float EngageMetres { get; set; } = 0f;

    /// <summary>Each side's line stands this many metres from the Front, towards its own ship [Reborn choice].</summary>
    public float FrontLineMetres { get; set; } = 1.5f;

    /// <summary>Metres between the men in the line on the front [Reborn choice].</summary>
    public float MusterSpacingMetres { get; set; } = 1.4f;

    /// <summary>Sailors sent at the mast or a hook stand round it on a ring of this radius, each on his own place [Reborn
    /// choice: within melee reach, not all on one spot].</summary>
    public float TargetRingMetres { get; set; } = 1.5f;

    /// <summary>The two lines hold until the enemy has formed up too, at most this many seconds after the fight began; then
    /// they close [Reborn choice].</summary>
    public int MusterSeconds { get; set; } = 12;

    /// <summary>Land monsters within this many levels of the ship's level give the sailors' stats (median HP, attack, defence,
    /// hit, dodge, kill EXP) [estimate: no 0.70 deck actor stats].</summary>
    public int StatLevelBand { get; set; } = 2;

    /// <summary>The captain against his own sailors, in percent: HP, attack, defence and kill EXP [estimate: the 0.70 elite to
    /// normal ratios of the same level, Wolf Lord / Jackal L15 360/90 HP 30/12 AT, Mad Blacksmith / Goat L10]. Attack is softened
    /// from the elite 220 % to 160 % [Reborn tuning, in-game check 2026-12-19: at 220 % a level-20 swordsman with the starter
    /// gear fell to the Peg Leg captain (L8) in 20 s while his crew, having won the sailor fight, had the captain at 20 % HP;
    /// quest 760 (levels 1-20) asks for two of them].</summary>
    public int CaptainHpPercent { get; set; } = 400;
    public int CaptainAttackPercent { get; set; } = 160;
    public int CaptainDefencePercent { get; set; } = 200;
    public int CaptainKillExpPercent { get; set; } = 500;

    /// <summary>Each representative stands for his share of the healthy crew (wounded sailors do not fight): his HP and attack
    /// are one land monster's x share / ReferenceSailorsPerRep, between ShareFloorPercent and ShareCapPercent. "Sailor strength
    /// related to the captain and healthy complement" (17173) [estimate: the scale]. A 30-crew starter ship (6 a rep) fights
    /// at 100 %, a 120-crew ship at 250 % (cap), a 10-crew one at 50 % (floor).</summary>
    public int ReferenceSailorsPerRep { get; set; } = 6;
    public int ShareFloorPercent { get; set; } = 50;
    public int ShareCapPercent { get; set; } = 250;

    /// <summary>The captain's own fighting level drills his sailors: +N % attack and accuracy a level [estimate].</summary>
    public int CrewAttackPercentPerCaptainLevel { get; set; } = 1;

    /// <summary>Of the crew a fallen representative stood for, this percent is killed, the rest wounded [estimate].</summary>
    public int KilledPercent { get; set; } = 25;

    /// <summary>The player's own sailors are as good as land monsters of his Sea Battle level, between these bounds [estimate].</summary>
    public int PlayerSailorMinLevel { get; set; } = 1;

    /// <summary>The player's sailors fight at least at this share of their captain's land level (his fighting skill)
    /// [Reborn estimate: a level-15 swordsman's crew at level 7 meets the level-8 Peg Leg crew about evenly].</summary>
    public int PlayerSailorCaptainLevelPercent { get; set; } = 50;
    public int PlayerSailorMaxLevel { get; set; } = 120;

    /// <summary>The mast is the ship's rigging: its points are the ship's current sail durability, and what is left of it is
    /// her sails after the fight (a mast hacked down: sails at 0, she cannot flee). A representative's blow takes this permille
    /// of the full sails, times his share [estimate: five average reps fell a sound mast in about 70 s].</summary>
    public int MastHitPermille { get; set; } = 6;

    /// <summary>Points of each grappling line: HookBasePoints + HookPointsPerGrade x the thrower's hook grade (item Level; an
    /// NPC raider's rank), times the hook's durability left (at least HookMinDurabilityPercent) [estimate: three grade-1 lines
    /// take five average reps about 40 s].</summary>
    public int HookBasePoints { get; set; } = 400;
    public int HookPointsPerGrade { get; set; } = 100;
    public int HookMinDurabilityPercent { get; set; } = 25;

    /// <summary>Points a representative's blow takes off a line, times his share of the crew [estimate; in-game check
    /// 2026-12-19: at 8 points four reps took 130 s on three grade-1 lines of 390 (about 78 % durability), so 12: about
    /// 50 s for five reps, 85 s for four].</summary>
    public int HookBlowPoints { get; set; } = 12;

    /// <summary>An NPC defending its ship orders its sailors at the hooks when its living sailors fall below this percent of
    /// the boarders' [Reborn AI].</summary>
    public int NpcCutHooksPercent { get; set; } = 34;

    /// <summary>The balance model (SeaBattleSim) counts a boarding as this many seconds out of the gun fight [estimate: the
    /// 30-90 s a deck fight takes; measured 73-74 s for sound hooks or mast by five average reps].</summary>
    public int SimDeckSeconds { get; set; } = 60;

    /// <summary>Seconds after the end before both captains are back at sea: "about 10 s to automatic exit after combat"
    /// (17173 tactics guide 2.4) [medium].</summary>
    public int ExitSeconds { get; set; } = 10;

    /// <summary>A fight still running after this long is broken off (the ships drift apart) [server].</summary>
    public int MaxFightSeconds { get; set; } = 900;

    /// <summary>Models of the deck actors. 0.70 has no deck sailor model (only the label lfnpc_player_sailor "甲板水手" in
    /// mapped.ini / namelist.idres; Summon Sailors BF0871 and the Sailor summoning flag DJ003168 restore crew counts, no actor;
    /// no sailor creature or port NPC exists): the enemy are the 0.70 pirate land monsters (Pirate Saberer captain with a
    /// falchion, Pirate Swordsman with a sword and Pirate Sharp Shooter with a pistol, MonsterArms), the player's own sailors
    /// the stock 0.70 man and woman (Creation roles 3001001 / 3001002) in the 0.70 Sailor Uniform and Sailor Hat with a
    /// Sailor Scimitar [Reborn choice from 0.70 assets; no camp Babarosa model, no custom character pack].</summary>
    public int NpcCaptainModel { get; set; } = 3205069;
    public List<int> NpcSailorModels { get; set; } = [3205066, 3205070];
    public List<int> PlayerSailorRoles { get; set; } = [3001001, 3001002, 3001001, 3001001, 3001002];
    public string PlayerSailorUniform { get; set; } = "IDName00000659";
    public string PlayerSailorUniformFemale { get; set; } = "IDName00000660";
    public string PlayerSailorHat { get; set; } = "IDName00000501";
    public string PlayerSailorHatFemale { get; set; } = "IDName00000531";
    public string PlayerSailorWeapon { get; set; } = "IDName00000402";
    /// <summary>ActionSet of the scimitar (a falchion: 2, as MonsterArms).</summary>
    public int PlayerSailorActionSet { get; set; } = 2;
}
