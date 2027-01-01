namespace VoyageCentury.Core.Data;

/// <summary>
/// Player-versus-player rules (rules.json "Pvp"). The behaviour follows the official 2007 Voyage Century FAQ
/// (voyagecenturyonline.com/faq.php, archived 2007): PK is forbidden in cities and ports and allowed elsewhere (Ctrl+click or
/// the Attack shortcut); players below a certain level cannot be attacked; killing ordinary players raises notoriety, and
/// notorious captains are taken by the guards and sent to prison; imprisonment is at least two hours for one kill and
/// squared for several; a reward offered for a player lasts until he dies; items carried drop on death; pirates (wanted by a
/// country) are arrested in ports but have their own city. The numbers marked [server rule] are not documented anywhere and
/// were chosen here. See docs/pvp.md.
/// </summary>
public sealed class PvpRules
{
    /// <summary>Scene id suffixes where players can never attack each other outside a duel (1/11 city, 2/12 dock, 4-7 tavern,
    /// prison, church, yard) [FAQ: "city, port and etc."].</summary>
    public int[] SafeSuffixes { get; set; } = [1, 2, 4, 5, 6, 7, 11, 12];

    /// <summary>Scene groups that are always safe (1900 prologue, 1999 test copy of Athens).</summary>
    public int[] SafeGroups { get; set; } = [1900, 1999];

    /// <summary>Players whose total skill level is below this cannot attack or be attacked [FAQ: "below certain level"; value: server rule].</summary>
    public int ProtectedBelowLevel { get; set; } = 20;

    /// <summary>Attacking a player needs the PK switch on (the client's "PK Switch" property and PK state icon).</summary>
    public bool RequirePkSwitch { get; set; } = true;

    /// <summary>Notoriety added for killing an ordinary (not notorious) player outside a duel [FAQ: notoriety increases].</summary>
    public int NotorietyPerMurder { get; set; } = 1;

    /// <summary>At this notoriety a captain is wanted by the country: a pirate [FAQ: "wanted by at least one country"; value: server rule].</summary>
    public int PirateAtNotoriety { get; set; } = 3;


    /// <summary>One point of notoriety fades after this many minutes online [server rule]; 0 = never.</summary>
    public int NotorietyDecayMinutes { get; set; } = 120;

    /// <summary>Prison minutes for one murder; several murders square it: minutes = this x notoriety^2 [FAQ: at least two hours, squared].
    /// The term is served in online time: only minutes the prisoner is logged in count (CharacterRecord.PrisonSecondsLeft)
    /// [BBO 203 help EBookInfo.ini line 78: release after "online hours"; the 0.70 client says nothing; adopted, the slow way].</summary>
    public int PrisonMinutesPerMurder { get; set; } = 120;

    /// <summary>The longest prison term in online minutes; 0 = no cap [Reborn, 2026-12-26: meant to be played alone; 2007 knows no
    /// cap]. A term longer than this from before is brought down to it (ClientSession.TickPrison).</summary>
    public int PrisonMinutesMax { get; set; } = 480;

    /// <summary>Resipiscence (Command window fun31): standing still this long turns a Pink name Blue; moving or being attacked
    /// stops it [client: 0.70 Suspend.ini [Resipiscence1] "Click to turn the pink name player back into blue name state in 3
    /// minutes. Resipiscence will be stopped if the player moves or be attacked during the process", state ResipiscenceT].</summary>
    public int ResipiscenceSeconds { get; set; } = 180;

    /// <summary>The prison scene (the client has one: 1024005 Athens Prison) and where the released prisoner walks out.</summary>
    public int PrisonScene { get; set; } = 1024005;
    public int ReleaseScene { get; set; } = 1024001;

    /// <summary>Cities whose guards do not arrest pirates (pirates have their own city) [FAQ]; 1521 = Tortue.</summary>
    public int[] PirateHavenGroups { get; set; } = [1521];

    /// <summary>
    /// City guards at the suburb gates (CityGuards, GUARD-01): on/off, look and numbers [estimate: no 0.70 scene places a guard;
    /// strong enough that a notorious captain of the middle game cannot fight his way past them]. The models are 0.70
    /// NPC soldiers by city (GuardLooks), each with a musket in hand as the namelist's "Special Fire Gun for Guards"
    /// suggests and the Dakar Dungeon Guards carry one in BBO [BBO].
    /// </summary>
    public bool CityGuards { get; set; } = true;
    public int GuardModel { get; set; } = 3201047;
    /// <summary>Guard look by the culture of the city (town-chatter.json "Cities"), for the cities BBO shows no guard in
    /// (GuardLooks; docs/research/town-guards.md "Looks"). 3201011 the blue coat of Oslo, Seville and Genoa, 3202010 the guard of
    /// Istanbul and Tripoli, 3205009 the Dakar Dungeon Guards, 3205024 the constable of Quanzhou, 3205105 the spearman of Seoul,
    /// 3205042 the footman of Nagasaki and Edo [BBO]; 3205130 and 3206129 for India and South-East Asia picked by eye [estimate].</summary>
    public Dictionary<string, int> GuardModelByCulture { get; set; } = new()
    {
        ["north"] = 3201011, ["atlantic"] = 3201011, ["mediterranean"] = 3201011,
        ["ottoman"] = 3202010, ["maghreb"] = 3202010, ["arabia"] = 3202010,
        ["africa"] = 3205009, ["india"] = 3205130, ["southeast"] = 3206129,
        ["china"] = 3205024, ["korea"] = 3205105, ["japan"] = 3205042,
    };
    /// <summary>The guard's gun in the right hand (the 0.70 Musket mesh, IDName00003562 WearModel) and the long-gun stance and
    /// clips (ActionSet 6, as a player with a long gun) [BBO: the Dungeon Guards hold a musket].</summary>
    public int GuardWeapon { get; set; } = 4000191;
    public int GuardActionSet { get; set; } = 6;
    /// <summary>How far a guard shoots (m) [estimate: inside the 12 m gun reach of the players].</summary>
    public float GuardShotReach { get; set; } = 10f;
    /// <summary>Guard models with a pike in their own mesh, which hides the musket: they close to CombatRuleSet.MeleeReach and thrust
    /// (owner decision 2026-12-23: the Korean soldier stays, but does not stab the air from ten metres).</summary>
    public List<int> GuardPikeModels { get; set; } = [3205105];
    public int GuardLevel { get; set; } = 80;
    /// <summary>Guard HP, attack and defence: BBO's live guards halved (BBO-Atlas: MaxHP 20,000, AT 2,000, DF 2,500 on every guard of
    /// the 203 server; BBO's land figures run at about twice 0.70's, docs/research/bbo-atlas-spawns.md) [bbo-live / 2, owner
    /// decision 2026-12-21]. A shot of 1,000 against a middle-game defence takes 900+ HP: a marked captain is arrested in a few
    /// shots and cannot shoot his way through 10,000 HP behind a defence of 1,250.</summary>
    public int GuardHp { get; set; } = 10000;
    public int GuardAttack { get; set; } = 1000;
    public int GuardDefence { get; set; } = 1250;
    public int GuardHit { get; set; } = 400;
    public int GuardDodge { get; set; } = 60;
    public int GuardRespawnSeconds { get; set; } = 300;
    /// <summary>How far from the gate the second pair stands, along the road into the suburb (m) [estimate].</summary>
    public float GuardPatrolDistance { get; set; } = 18f;
    /// <summary>How far a guard sees a notorious captain or an enemy of its nation (m) [estimate].</summary>
    public float GuardSight { get; set; } = 16f;
    /// <summary>Town guards (docs/research/town-guards.md): the BBO posts of the cities and docks stand too (CityGuards); where
    /// they do, they take a marked captain themselves instead of the arrest on entry [owner decision 2026-12-21].</summary>
    public bool TownGuards { get; set; } = true;
    /// <summary>How far a guard follows a captain from its post before it gives up and walks back (m) [estimate]. A patrol's
    /// "post" is the point of its loop where it left it.</summary>
    public float GuardLeash { get; set; } = 30f;
    /// <summary>
    /// Guard patrols (owner decision 2026-12-21, docs/research/town-guards.md "Patrols"): besides the standing posts, guards walk
    /// loops through the gates, quays, market and open squares of each town with town guards (CityGuards.InstallPatrols,
    /// World.Patrol). One loop per PatrolArea m² of the town's reachable walk grid, at least PatrolsMin, at most PatrolsMax;
    /// every PatrolPairEvery-th loop is walked by two, the second PatrolPairGap m behind. A stop is an open square when it has
    /// PatrolSquareRoom m to the nearest wall; a loop has at most PatrolStopsMax stops and is PatrolLengthMin..PatrolLengthMax m
    /// long. Pace PatrolSpeed (a calm stroll like the townsfolk's 1.0-1.45 m/s walkers of the Unity client's TownLife, below
    /// the monsters' 1.4 m/s walk; owner rc10: the patrols looked to march at about 2 m/s), legs of up to PatrolLegSeconds, a pause of
    /// PatrolPauseMin..MaxSeconds at each stop with a look to either side. All [estimate]; BBO shows only standing guards with
    /// short beats.
    /// </summary>
    public bool GuardPatrols { get; set; } = true;
    public float PatrolArea { get; set; } = 9000f;
    public int PatrolsMin { get; set; } = 2;
    public int PatrolsMax { get; set; } = 4;
    public int PatrolPairEvery { get; set; } = 2;
    public float PatrolPairGap { get; set; } = 1.6f;
    public float PatrolSquareRoom { get; set; } = 5f;
    public int PatrolStopsMax { get; set; } = 5;
    public float PatrolLengthMin { get; set; } = 40f;
    public float PatrolLengthMax { get; set; } = 420f;
    public float PatrolSpeed { get; set; } = 1.2f;
    public int PatrolLegSeconds { get; set; } = 3;
    public int PatrolPauseMinSeconds { get; set; } = 3;
    public int PatrolPauseMaxSeconds { get; set; } = 7;
    /// <summary>How far a guard keeps after a captain it chases before it loses him (m; monsters: CombatRuleSet.MonsterReach 14,
    /// less than the guard's sight) [estimate].</summary>
    public float GuardPursuit { get; set; } = 24f;

    /// <summary>A player killed outside a duel drops one unequipped bag article to the killer [FAQ: items drop on death].</summary>
    public bool DropArticleOnDeath { get; set; } = true;

    /// <summary>Reputation share a killer of a pirate earns as a bounty hunter (percent of the pirate's reputation, at least 10) [server rule].</summary>
    public int PirateHunterReputationPercent { get; set; } = 5;

    /// <summary>Smallest reward a player can offer for another's head [server rule].</summary>
    public int MinimumBounty { get; set; } = 1000;

    /// <summary>Melee and shooting reach for attacks on players (units) [server rule].</summary>
    public float MeleeReach { get; set; } = 3.5f;
    public float ShootingReach { get; set; } = 14f;

    /// <summary>Duels: request lifetime, fight time limit, distance at which the duel is forfeited [server rules]. Duels are
    /// allowed in safe scenes too, never in the prison or the prologue; nobody dies (the loser keeps 1 HP).</summary>
    public int DuelRequestSeconds { get; set; } = 30;
    public int DuelSeconds { get; set; } = 180;
    public float DuelLeash { get; set; } = 60f;

    /// <summary>Sea: ram and grapple reach (units) and boarding rounds [server rules; the wiki: ram damage grows with speed].</summary>
    public float RamReach { get; set; } = 500f;
    public float GrappleReach { get; set; } = 25f;
    public int BoardingRounds { get; set; } = 5;

    /// <summary>Durability a ram loses per successful ram, as a percent of the hull damage it dealt (0.70: "durability drops after
    /// each successful ram", 52pk; amount [estimate]: a level-1 ram of 650 on a level-1 ship lasts about 15 rams. 100 before the damage went up to BBO's, whose rams showed no wear at all over 18 charges).</summary>
    public int RamWearPercentOfDamage { get; set; } = 20;

    /// <summary>Durability a grappling hook loses per boarding [estimate: a level-1 hook of 650 lasts 10 boardings].</summary>
    public int HookWearPerBoarding { get; set; } = 65;

    /// <summary>Ramming is a charge (ClientSession.SeaRam.cs): the ship sails at the target with this share of her cruise
    /// speed, gathering way over RamAccelerationSeconds, and strikes when her track point is RamContactDistance from the
    /// target's (bow against the side: about half a hull length plus half a beam; the 0.70 ship inis give RADIUS 6); a
    /// target not reached within RamChargeSeconds slips away. After the blow she rebounds RamRecoilDistance over
    /// RamRecoilSeconds and loses way. 0.70 sets the rammer's Bumping state (zhuangji effect model) and plays SpecialEffect
    /// "bump" (sound 275) [client]; the charge itself and these numbers are [estimate]: "damage depends on the speed of your
    /// ship" (2007 guide) means the ship has to sail into the enemy. Since 2026-12-29 as measured on BBO (103 hits of 128 tries,
    /// docs/bbo-sea-1229.md): no sprint (was 160 %) and no faster bow (was 200 %), charges from 109 to 595 units off (was 18),
    /// 5 to 48 seconds long (was 10 at most).</summary>
    public int RamChargeSpeedPercent { get; set; } = 100;
    public float RamAccelerationSeconds { get; set; } = 0.8f;
    public float RamContactDistance { get; set; } = 7f;
    public float RamChargeSeconds { get; set; } = 60f;
    public float RamRecoilDistance { get; set; } = 3f;
    public float RamRecoilSeconds { get; set; } = 1.5f;

    /// <summary>Grappling: the hooks fly (SpecialEffect "hook"), both ships stop and are hauled together until their track
    /// points are BoardAlongsideDistance apart, over GrapplePullSeconds, and only then the boarding fight is fought [estimate:
    /// no 0.70 number; the client shows the lines and the boarding].</summary>
    public float GrapplePullSeconds { get; set; } = 2.5f;
    public float BoardAlongsideDistance { get; set; } = 6f;

    /// <summary>Server events (May 1st tasks). Enabled: offered in their window (May 1-7); AlwaysOn: offered all year.</summary>
    public bool EventsEnabled { get; set; } = true;
    public bool EventsAlwaysOn { get; set; }

    // The guild war declaration fee is SiegeRules.WarDeclareFee (GuildDirectory.Relate); PvpRules no longer carries a second,
    // unused figure.

    public static readonly PvpRules Default = new();

    /// <summary>True when the scene allows player attacks outside duels.</summary>
    public bool OpenFor(int scene)
        => scene / 1000 == 1000 || (!SafeSuffixes.Contains(scene % 1000) && !SafeGroups.Contains(scene / 1000) && scene != PrisonScene);

    /// <summary>Guarded scenes: cities and docks whose guards arrest notorious captains (not the pirate havens, and not the high seas:
    /// 1000001 ends like a city, so until 2027-01-01 a marked captain was arrested on the open sea).</summary>
    public bool Guarded(int scene, bool pirate)
        => scene / 1000 != 1000 && (scene % 1000) is 1 or 2 or 11 or 12 && !SafeGroups.Contains(scene / 1000) && !(pirate && PirateHavenGroups.Contains(scene / 1000));

    public static int PrisonMinutes(PvpRules rules, int murders)
    {
        long counted = Math.Max(1, murders);
        double minutes = (double)rules.PrisonMinutesPerMurder * counted * counted;
        return (int)Math.Min(minutes, rules.PrisonMinutesMax > 0 ? rules.PrisonMinutesMax : int.MaxValue / 60);
    }

    /// <summary>Murders behind a notoriety (Red = 2 after the first kill, +1 per further kill; Pink = 1 is an attack only).</summary>
    public static int Murders(PvpRules rules, int notoriety) => Math.Max(1, notoriety - rules.RedNotoriety + 1);

    // Name colours, reputation on attack and kill (RESEARCH_REPORT_2007.md 6.1; 17173 zt2-1.htm and guide/48.htm, 2005 open
    // beta, high). The 2007 English FAQ only says "notoriety increases"; the colour stages are the Chinese guide's.

    /// <summary>Notoriety of a captain who attacked an ordinary (Blue) player: Pink name, cleared at a church priest.</summary>
    public int PinkNotoriety { get; set; } = 1;

    /// <summary>Notoriety after killing a Blue player (Red name, a murderer); a Red killer gains +1 per further Blue victim.</summary>
    public int RedNotoriety { get; set; } = 2;

    /// <summary>An attack on a Blue player of lower reputation costs this percent of the reputation difference.</summary>
    public int AttackReputationPercent { get; set; } = 5;

    /// <summary>A player killed by a player loses this percent of reputation to the system ...</summary>
    public int KillReputationDestroyedPercent { get; set; } = 3;

    /// <summary>... and then this percent of the rest to the killer.</summary>
    public int KillReputationTransferPercent { get; set; } = 5;

    /// <summary>Donation to a priest that clears a Pink name at once ("Confess", /confess) [17173 zt2-1 2005: the church clears
    /// a pink name; fee: server]. The free way is Resipiscence (ResipiscenceSeconds).</summary>
    public int ConfessionFee { get; set; } = 1000;
}
