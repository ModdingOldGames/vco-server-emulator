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
/// where its steering wheel is attacked.</summary>
public sealed class DeckShipLayout
{
    public DeckPoint Start { get; set; } = new();
    public List<DeckPoint> Crew { get; set; } = [];
    public DeckPoint Wheel { get; set; } = new();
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

    /// <summary>The two ships of 1016014: man01-05 and man06-10 crew marks, tested for clearance and links (research deck.json)
    /// [client + probe], and the same ten places BBO's server gives the two crews (BBO-DeepResearch deck-169-*.json, sessions
    /// 169-250). Starts: where BBO puts the boarding captain in all 7 fresh deck entries, (24.51, 2.77, -25.09) by his own
    /// steering wheel at the stern, and the enemy captain, (0.35, 2.78, -14.6) by hers (docs/research/bbo-deep/sea.md; before:
    /// the 0.70 locators start / start1, nudged off the geometry). Wheel points: BBO's "steering wheel" objects (model
    /// 4000274, the 0.70 objects/4000274.ini helm marker, kind 8), the research character's at (24.42, 2.72, -24.24) with his hull's 2,088/2,090
    /// HP and the Crete Peg Leg captain's at (-0.01, 4.72, -13.79) with 400/400, his hull (deck-169 snapshots) [BBO]. Before
    /// 2026-12-21 the sailors' order 1 went for the mast foot (23.5, -4.8) / (-0.7, -3.2) with the sails' points.</summary>
    public List<DeckShipLayout> Layouts { get; set; } =
    [
        new DeckShipLayout
        {
            Start = new DeckPoint(24.51f, 2.77f, -25.09f),
            Crew = [new(19.43f, 2.41f, 14.86f), new(21.397f, 2.461f, 19.817f), new(21.208f, 2.403f, 10.521f), new(19.94f, 2.42f, 0.298f), new(20.905f, 2.407f, -3.541f)],
            Wheel = new DeckPoint(24.42f, 2.72f, -24.24f),
            Front = new DeckPoint(12.5f, 2.5f, -5.5f),
        },
        new DeckShipLayout
        {
            Start = new DeckPoint(0.35f, 2.78f, -14.6f),
            Crew = [new(3.35f, 2.512f, 3.142f), new(4.326f, 2.516f, 21.091f), new(5.216f, 2.513f, 14.294f), new(3.082f, 2.516f, 17.98f), new(4.898f, 2.564f, -0.263f)],
            Wheel = new DeckPoint(-0.01f, 4.72f, -13.79f),
            Front = new DeckPoint(5f, 2.6f, -2.5f),
        },
    ];

    /// <summary>Where the grappling hooks hold the ships together: BBO shows four "pothooks" of the boarding captain along his
    /// own rail (deck-169 snapshots, sessions 169-250; before: three at the seam, x 9.5) [BBO].</summary>
    public List<DeckPoint> Hooks { get; set; } = [new(14.86f, 2.72f, 0.68f), new(16.1f, 2.72f, -13.35f), new(16.56f, 2.72f, -17.75f), new(14.75f, 2.72f, 13.68f)];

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

    /// <summary>Sailors sent at the wheel or a hook stand round it on a ring of this radius, each on his own place [Reborn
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

    /// <summary>BBO's deck crew rule (7 boardings, both sides alike, docs/research/bbo-deep/sea.md): every one of a side's
    /// sailors has SoldierHpPerSailor x the ship's healthy crew in HP (25 crew: 75 HP each; 20: 60; 30: 90), SoldierAttackPercent
    /// of his captain's attack, and his captain's defence, hit and dodge. The NPC captain keeps the 0.70 estimate below
    /// (Captain*Percent of the land monsters of the ship's level); the player's sailors follow the player's own land stats.
    /// Off: the older Reborn estimate (land monsters of the sailors' level, scaled by the share of the crew).</summary>
    public bool CrewFromCaptain { get; set; } = true;
    public int SoldierHpPerSailor { get; set; } = 3;
    public int SoldierAttackPercent { get; set; } = 50;

    /// <summary>Each representative stands for his share of the healthy crew (wounded sailors do not fight): his HP and attack
    /// are one land monster's x share / ReferenceSailorsPerRep, between ShareFloorPercent and ShareCapPercent. "Sailor strength
    /// related to the captain and healthy complement" (17173) [estimate: the scale]. A 30-crew starter ship (6 a rep) fights
    /// at 100 %, a 120-crew ship at 250 % (cap), a 10-crew one at 50 % (floor).</summary>
    public int ReferenceSailorsPerRep { get; set; } = 6;
    public int ShareFloorPercent { get; set; } = 50;
    public int ShareCapPercent { get; set; } = 250;

    /// <summary>The captain's own fighting level drills his sailors: +N % attack and accuracy a level [estimate; only without
    /// CrewFromCaptain, where the captain's stats already carry his level].</summary>
    public int CrewAttackPercentPerCaptainLevel { get; set; } = 1;

    /// <summary>Of the crew a fallen representative stood for, this percent is killed, the rest wounded [estimate].</summary>
    public int KilledPercent { get; set; } = 25;

    /// <summary>The player's own sailors are as good as land monsters of his Sea Battle level, between these bounds [estimate].</summary>
    public int PlayerSailorMinLevel { get; set; } = 1;

    /// <summary>The player's sailors fight at least at this share of their captain's land level (his fighting skill)
    /// [Reborn estimate: a level-15 swordsman's crew at level 7 meets the level-8 Peg Leg crew about evenly].</summary>
    public int PlayerSailorCaptainLevelPercent { get; set; } = 50;
    public int PlayerSailorMaxLevel { get; set; } = 120;

    /// <summary>The steering wheel is the ship's hull: its points are the ship's current hull (BBO: the wheel's HP/MaxHP are
    /// the hull's, deck-169 snapshots), and what is left of it is her hull after the fight. A wheel smashed leaves the hull at
    /// 1 and the ship unable to get away (sails at 0), as the mast hacked down did before; BBO never showed a wheel destroyed.
    /// A representative's blow takes this permille of the full hull, times his share [estimate: five average reps smash a
    /// sound wheel in about 70 s, as the mast took; BBO's blows on the wheel were never observed].</summary>
    public int WheelHitPermille { get; set; } = 6;

    /// <summary>Points of each grappling line: HookBasePoints + HookPointsPerGrade x the thrower's hook grade (item Level; an
    /// NPC raider's rank), times the hook's durability left (at least HookMinDurabilityPercent) [estimate]. Four lines since
    /// BBO's four pothooks (was 3 x (400 + 100 a grade)): 300 + 75 a grade keeps the points of all lines together, so cutting
    /// free takes as long as before. BBO's pothooks show 75 HP each against its own deck damage; not comparable.</summary>
    public int HookBasePoints { get; set; } = 300;
    public int HookPointsPerGrade { get; set; } = 75;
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

    /// <summary>Models of the deck actors: the 0.70 people models BBO's server gives them (deck snapshots, 7 boardings,
    /// docs/research/bbo-deep/sea.md): the enemy sailors are all 3201053, the player's are drawn from 3201053 / 3201079 / 3201080
    /// / 3201081 / 3201082 / 3201084, the Peg Leg captain is 3201018 and the Iron Hand captain 3201056 (NpcCaptainModelByRank,
    /// rank 2). All have a 0.70 ini with weapon points, a mesh and a portrait icon. Before: the Pirate Saberer / Swordsman /
    /// Sharp Shooter land monsters and stock 0.70 roles in the Sailor Uniform.</summary>
    public int NpcCaptainModel { get; set; } = 3201018;
    public Dictionary<int, int> NpcCaptainModelByRank { get; set; } = new() { [2] = 3201056 };
    public List<int> NpcSailorModels { get; set; } = [3201053];
    public List<int> PlayerSailorModels { get; set; } = [3201053, 3201080, 3201081, 3201082, 3201084, 3201079];

    /// <summary>The deck sailors' weapons, as BBO hands them out on both sides: falchion 4000048 (ActionSet 2), sword 4000039
    /// (4), pistol 4000160 (5) and axe 4001230 (1, BBO holds it in the left hand; drawn in the right here, as MonsterArms). The
    /// captains carry the same pistol, the 0.70 Short Gun 4000160 with ActionSet 5 [owner 2026-12-26]. BBO gives them a long gun,
    /// the Long-barrel Gun 4000161 with ActionSet 6 in the left hand (11 of 11 sightings); ours held that one as a pistol.</summary>
    public List<DeckWeapon> SailorWeapons { get; set; } = [new(4000048, 2), new(4000039, 4), new(4000160, 5), new(4001230, 1)];
    public DeckWeapon CaptainWeapon { get; set; } = new(CaptainPistol, 5);

    /// <summary>The 0.70 Short Gun, 0.45 m.</summary>
    public const int CaptainPistol = 4000160;
}

/// <summary>A weapon a deck actor holds: the object drawn on s_weapon and the ActionSet of its clips.</summary>
public sealed class DeckWeapon
{
    public int Model { get; set; }
    public int ActionSet { get; set; }

    public DeckWeapon() { }

    public DeckWeapon(int model, int actionSet) => (Model, ActionSet) = (model, actionSet);
}
