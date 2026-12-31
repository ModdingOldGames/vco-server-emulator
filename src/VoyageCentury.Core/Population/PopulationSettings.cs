namespace VoyageCentury.Core.Population;

/// <summary>
/// The living population (docs/bots.md "Population"): a pool of persistent bot characters that progress like players.
/// Most of them are ABSTRACT (a statistical activity timeline on the server); the ones near a real player are FULL
/// (headless game clients driven by persona brains, see <see cref="FullBotHost"/>).
/// </summary>
public sealed class PopulationSettings
{
    /// <summary>Run the population (off by default; the console exe takes --population N).</summary>
    public bool Enabled { get; set; }

    /// <summary>Number of population characters.</summary>
    public int Size { get; set; } = 200;

    /// <summary>Account prefix of the population ("" = Bots.AccountPrefix + "pop", so the sessions count as bots).</summary>
    public string AccountPrefix { get; set; } = "";

    /// <summary>Persona key -> share of the population (keys of OpenVCO.Bots PersonaCatalog).</summary>
    public Dictionary<string, double> PersonaMix { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["grinder"] = 0.22, ["trader"] = 0.18, ["gatherer"] = 0.14, ["crafter"] = 0.10, ["adventurer"] = 0.14, ["pirate"] = 0.10,
        ["socialite"] = 0.12,
    };

    /// <summary>
    /// Progress multiplier of abstract activities: 1 = a focused player doing nothing but the activity; the default 0.6 is a
    /// typical player's mix of focus, chat, menus and idling. Raise it for a faster world, lower it for a slower one.
    /// </summary>
    public double Pacing { get; set; } = 0.6;

    /// <summary>
    /// Idle spells in town (ActivitySimulator.IdleSpell, LoiterBehaviour in the full tier): bots stand about, sit, browse and
    /// chat for about their persona's Idleness share of online time (more in the evening), at log-in and before logging off.
    /// </summary>
    public bool IdleSpells { get; set; } = true;

    /// <summary>New bots draw a profession and a weapon that mostly fits it (BotProfession). False: the profession by persona
    /// and the weapon by chance, as before. Also whether bots train, spend their points and choose ships by their profession
    /// (BotPlan).</summary>
    public bool ProfessionWeapons { get; set; } = true;

    /// <summary>Whether the bots that hunt on their own choose monsters that look like people too (skeletons, cavemen, Vikings, tigers: 41 % of the
    /// spots). Off, as they always did: their spoils and the market's prices were measured so. A bot in a captain's party fights every
    /// monster he fights, and every bot defends itself, whatever this says.</summary>
    public bool HuntPeopleShapedMonsters { get; set; } = false;

    /// <summary>Most full (client-driven) bots at once.</summary>
    public int MaxFullBots { get; set; } = 20;

    /// <summary>
    /// A city, dock or suburb a real player is in always has at least this many bots in it: when fewer are there, abstract
    /// bots (from anywhere, brought online if needed) arrive out of the player's sight and walk in to idle nearby
    /// ("HangAround" errand). 0 = off. Counts against nothing: the crowd comes on top of <see cref="MaxFullBots"/>.
    /// </summary>
    public int MinBotsAroundPlayer { get; set; } = 5;

    /// <summary>
    /// The town crowd is EPHEMERAL: throwaway characters made for the player at hand, grown (a quiet simulated head start)
    /// to a total level within &lt;see cref="CrowdLevelRange"/&gt; of the player's, so a player always finds people of their own
    /// level to party with, however far they or the persistent population have levelled. They are never saved and vanish
    /// once nobody watches them; adding one to the friend list makes it a persistent population character. Off: the crowd is
    /// taken from the persistent population (any level).
    /// </summary>
    public bool EphemeralCrowd { get; set; } = true;

    /// <summary>Level band of the crowd: the player's total level plus or minus this share of it (at least 3 levels).</summary>
    public double CrowdLevelRange { get; set; } = 0.2;

    /// <summary>Share of one core a growing crowd bot may use: one grows at a time and rests between its slices (server speed,
    /// 2026-12-30: five at once kept one core full for minutes for a captain of total level 330).</summary>
    public double CrowdGrowShare { get; set; } = 0.25;

    /// <summary>Minutes a crowd bot that walked off waits, out of the world, to come again for another crowd of its band (0 = it
    /// is forgotten at once, as before).</summary>
    public int CrowdReserveMinutes { get; set; } = 30;

    /// <summary>Most crowd bots waiting at once (the oldest are forgotten first).</summary>
    public int CrowdReserveMax { get; set; } = 20;

    /// <summary>Longest simulated head start an ephemeral bot gets to reach its level (days).</summary>
    public int EphemeralHeadStartDaysMax { get; set; } = 240;

    /// <summary>
    /// Most persistent characters logged in at once (0 = no cap). Bots due to log in while the cap is reached stay offline
    /// until a session ends, so who is online rotates over the day like a real player base.
    /// </summary>
    public int MaxOnline { get; set; } = 500;

    /// <summary>Distance band (m) from every real player in the scene where crowd bots appear, out of sight where possible.</summary>
    public float CrowdSpawnMin { get; set; } = 55f;
    public float CrowdSpawnMax { get; set; } = 110f;

    /// <summary>
    /// Instanced PvP fill (docs/bots.md "Arena and battleground bots"): a real player who queues for an arena match (solo or
    /// team, land or sea), enters an arena cup, the Roman Arena or fights a colony siege gets ephemeral bots of their level
    /// band to fight with and against, so the activity starts without a second real player. Needs FullBots.
    /// </summary>
    public bool ArenaBots { get; set; } = true;

    /// <summary>Seconds a real player waits in an arena queue for other real players before bots are made for the match.</summary>
    public int ArenaFillSeconds { get; set; } = 15;

    /// <summary>The Roman Arena keeps at least this many bots fighting while a real player is in it.</summary>
    public int RomanArenaBots { get; set; } = 5;

    /// <summary>An arena cup with a real entrant is filled up to this many entrants (2-16) shortly before it starts.</summary>
    public int CupFillTo { get; set; } = 4;

    /// <summary>The cup fill starts this many seconds before the cup's start (the bots need a moment to log in).</summary>
    public int CupFillLeadSeconds { get; set; } = 90;

    /// <summary>A colony siege with a real fighter in the colony: each side is filled up to this many fighters (mercenaries).</summary>
    public int SiegeSideSize { get; set; } = 3;

    /// <summary>Promote bots at all (off: abstract only).</summary>
    public bool FullBots { get; set; } = true;

    /// <summary>A full bot no player has been near for this long goes back to abstract.</summary>
    public int DemoteGraceSeconds { get; set; } = 45;

    /// <summary>A full party bot that has not reached its leader's scene by itself after this long is brought there.</summary>
    public int FollowSummonSeconds { get; set; } = 40;

    /// <summary>Bots on the friend list of a real player who is online come online (in the world, as full bots) and stay
    /// online while that player is (exempt from the presence curve, MaxOnline and their bedtime).</summary>
    public bool FriendsStayOnline { get; set; } = true;

    /// <summary>After the last player who has the bot as a friend logs out, it stays online this long, then goes back to the
    /// normal rotation.</summary>
    public int FriendGraceSeconds { get; set; } = 600;

    /// <summary>At most this many friend-list bots are kept online in the world at once (on top of MaxFullBots).</summary>
    public int MaxFriendBots { get; set; } = 40;

    /// <summary>Period of the abstract simulation tick (real milliseconds).</summary>
    public int TickMilliseconds { get; set; } = 1000;

    /// <summary>The bots of one tick run in slices of at most this many milliseconds under the world lock; between them commands,
    /// fights and the world tick get the lock (0: all bots in one hold, as before 2026-12-29).</summary>
    public int TickSliceMilliseconds { get; set; } = 20;

    /// <summary>Bots take part in the running world events (event NPC visits, event kills).</summary>
    public bool WorldEvents { get; set; } = true;

    /// <summary>Abstract bots list loot and crafts at the auction house (real players can buy them).</summary>
    public bool Auctions { get; set; } = true;

    /// <summary>
    /// Abstract bots visit real players' open stalls: purchase rolls per stall scale with this multiplier, the number of
    /// online bots in that port who want the article, and how fair its price is (docs/bots.md "Buying at players' stalls").
    /// </summary>
    public double StallDemand { get; set; } = 1.0;

    /// <summary>Most purchases population bots make at one player's stall per hour.</summary>
    public int MaxStallPurchasesPerHour { get; set; } = 6;

    /// <summary>A stall price above this factor of the article's market value is overpriced: no bot buys it.</summary>
    public double FairPriceFactor { get; set; } = 1.25;

    /// <summary>Profit-driven bots switch to gathering or crafting an article whose market price pays well (docs/market-prices.md
    /// "Market drive"); off = activity choice ignores market prices.</summary>
    public bool MarketDrive { get; set; } = true;

    /// <summary>Bots buy pack animals and load them (docs/design/packanimal.md).</summary>
    public bool PackAnimals { get; set; } = true;

    /// <summary>Bots found and join guilds and contribute to them.</summary>
    public bool Guilds { get; set; } = true;

    /// <summary>Bots answer letters real players send them.</summary>
    public bool AnswerMail { get; set; } = true;

    /// <summary>
    /// Share of the population online per local hour (0-23): a player-like curve, low at night, peaking in the evening.
    /// Each bot has its own chronotype (shifted up to 3 hours) and plays sessions of 45 minutes to 4 hours.
    /// </summary>
    public double[] PresenceCurve { get; set; } =
    [
        0.10, 0.07, 0.05, 0.04, 0.04, 0.05, 0.08, 0.12, 0.16, 0.20, 0.24, 0.27,
        0.30, 0.30, 0.30, 0.32, 0.36, 0.42, 0.50, 0.56, 0.58, 0.52, 0.38, 0.20,
    ];

    /// <summary>New characters start with up to this many days of simulated play behind them (a level spread from day one).</summary>
    public int InitialAgeDaysMax { get; set; } = 21;

    /// <summary>
    /// A background start (the console server) runs the saved bots over the time the server was down, at most this many
    /// days (0 = no catch-up; the first tick then jumps the clocks).
    /// </summary>
    public int OfflineCatchUpDaysMax { get; set; } = 7;

    /// <summary>Random seed (0 = new every start).</summary>
    public int Seed { get; set; }

    /// <summary>Seconds between saves of the population state and the bots' characters.</summary>
    public int SaveSeconds { get; set; } = 60;

    /// <summary>Population state file (next to the guilds file unless absolute).</summary>
    public string File { get; set; } = "population.json";
}
