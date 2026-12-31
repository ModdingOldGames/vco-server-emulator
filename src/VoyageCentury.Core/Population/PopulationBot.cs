using System.Text.Json.Serialization;

namespace VoyageCentury.Core.Population;

/// <summary>Level of detail of a population bot.</summary>
public enum BotTier
{
    /// <summary>Server-side activity timeline only.</summary>
    Abstract,
    /// <summary>A headless client is logging in for it.</summary>
    Promoting,
    /// <summary>A headless client with a persona brain plays it (a real session).</summary>
    Full,
    /// <summary>Its client is logging out; the abstract timeline resumes from the saved character.</summary>
    Demoting,
}

/// <summary>What an abstract bot is doing: where (scene and spot, or a leg between two spots), from when to when, and what.</summary>
public sealed class PopulationActivity
{
    public string Kind { get; set; } = "";
    /// <summary>Where it happens (for a voyage: the sea scene of the leg).</summary>
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>Voyages: the end of the leg (the position moves from X,Z to ToX,ToZ over the activity).</summary>
    public float ToX { get; set; }
    public float ToZ { get; set; }
    public bool AtSea { get; set; }
    /// <summary>Unix seconds (simulation clock).</summary>
    public long Start { get; set; }
    public long End { get; set; }
    /// <summary>Activity specific: the monster scene's ground id, quest id, node id, recipe, trade good, destination port...</summary>
    public string Target { get; set; } = "";
    /// <summary>Hunting: the prey's name. A monster's number moves when a scene gets more or fewer of them, so a saved hunt goes by
    /// scene and name (ActivitySimulator.PreyOf); empty in saves from before 2026-12-31.</summary>
    public string Prey { get; set; } = "";
    public int Amount { get; set; }
    public long Value { get; set; }
    /// <summary>Accrual rates per simulated second (kills, attempts, experience...).</summary>
    public double Rate { get; set; }
    public double Carry { get; set; }
    /// <summary>The scene the voyage ends in (trade runs, sea hunts) or 0.</summary>
    public int ToScene { get; set; }

    public double Progress(long now) => End <= Start ? 1 : Math.Clamp((now - Start) / (double)(End - Start), 0, 1);

    public override string ToString() => $"{Kind} {Target} in {Scene}";
}

/// <summary>
/// One population character's state beyond its CharacterRecord (the record, in the account store, holds levels, money,
/// items, ship, quests, guild and location like any player's): persona, presence, the running activity and life counters.
/// </summary>
public sealed class PopulationBot
{
    public string Name { get; set; } = "";
    public string Account { get; set; } = "";
    public string Persona { get; set; } = "";
    public int Seed { get; set; }
    public long Created { get; set; }
    /// <summary>Chronotype: hours this bot's day is shifted against the presence curve (-3..3).</summary>
    public int Shift { get; set; }
    public bool Online { get; set; }
    public long SessionEnd { get; set; }
    public long NextPresenceCheck { get; set; }
    /// <summary>Earliest time of the next errand (learning, shopping, guild, mail).</summary>
    public long NextErrand { get; set; }
    /// <summary>No unloading trip before this (a bag that stays heavy after one: only kept articles left).</summary>
    public long NextUnload { get; set; }

    /// <summary>Close to the run load, or past it, after an unload that found nothing more to part with (worn gear, tools,
    /// quest articles): no further try before this time.</summary>
    public long OverloadedUntil { get; set; }
    /// <summary>The session end that was put off for a trip to unload an overfull bag (one trip a session).</summary>
    public long LogoffUnload { get; set; }
    /// <summary>When the next idle spell in town is due (ActivitySimulator.IdleSpell; 0 = not drawn yet).</summary>
    public long NextIdle { get; set; }
    /// <summary>No errand check (lessons, gear, ships: scans of shops and auction lots) before this.</summary>
    [JsonIgnore] public long NextErrandCheck { get; set; }
    /// <summary>When its achievements are looked at again (ActivitySimulator.Achieve).</summary>
    [JsonIgnore] public long NextAchievements { get; set; }
    /// <summary>HP as a share of the maximum (the abstract body; full bots read it from the session).</summary>
    public double Hp { get; set; } = 1;
    public PopulationActivity? Activity { get; set; }
    /// <summary>Simulation clock of the last accrual (unix seconds).</summary>
    public long Clock { get; set; }
    public string Skill { get; set; } = "";
    public string Craft { get; set; } = "";
    /// <summary>The weapon skill the bot fights with and the profession (WorkRoute 1-5) it takes at total level 30, drawn once
    /// for a new character (<see cref="BotProfession"/>). Empty / 0: a bot from before 2026-12-24, which keeps the weapon of
    /// its seed and the profession of its persona.</summary>
    public string Weapon { get; set; } = "";
    public int Profession { get; set; }
    /// <summary>It means to hold a second weapon beside its sword or falchion (<see cref="BotProfession.PairPercent"/>).</summary>
    public bool Pair { get; set; }
    /// <summary>The skill of what it means to hold in the off hand: Shooting for a pistol, Swordsmanship or Falchion for an off-hand
    /// blade; empty until it is settled (<see cref="BotProfession.SecondWeapon"/>).</summary>
    public string Second { get; set; } = "";
    /// <summary>It carries a weapon of its second skill until its next errand, to train that.</summary>
    public bool Training { get; set; }
    /// <summary>Drawn with the plans of 2026-12-26 (<see cref="BotProfession.Draw"/>): its deviations are its own from birth. An
    /// older bot changes over at its next lesson, purchase and rebuild.</summary>
    public bool Planned { get; set; }
    public string HomePort { get; set; } = "";

    public int Kills { get; set; }
    public int QuestsDone { get; set; }
    public int Voyages { get; set; }
    public int Deaths { get; set; }
    public int Sinkings { get; set; }
    public int Crafted { get; set; }
    public int Gathered { get; set; }
    public int LotsListed { get; set; }
    public int LessonsTaken { get; set; }
    public int GearBought { get; set; }
    public int ShipsBought { get; set; }
    /// <summary>Flagship rebuilds (one level each).</summary>
    public int ShipsRebuilt { get; set; }
    public long TradeProfit { get; set; }
    public long SilverEarned { get; set; }
    public int Promotions { get; set; }
    public int LettersAnswered { get; set; }
    public int StallPurchases { get; set; }
    public List<string> History { get; set; } = [];
    /// <summary>What the bot has done, by activity kind and outcome ("Quest", "quest:Adventurer", "dig", "discovery", "arena win"...):
    /// the participation counts of docs/bots.md "Activity coverage".</summary>
    public Dictionary<string, int> Tally { get; set; } = [];

    /// <summary>Market drive (ActivitySimulator.Market.cs, docs/market-prices.md): the article the bot is producing to sell
    /// because its market price pays, how (Gather / Craft), until when it is committed (and, with no focus, when it looks
    /// again) and the profit per hour it expected.</summary>
    public string MarketFocus { get; set; } = "";
    public string MarketFocusKind { get; set; } = "";
    public long MarketFocusUntil { get; set; }
    public double MarketFocusProfit { get; set; }

    public void Count(string key, int amount = 1) => Tally[key] = Tally.GetValueOrDefault(key) + amount;

    /// <summary>A throwaway crowd character (PopulationSettings.EphemeralCrowd): never saved, discarded when it leaves the world.</summary>
    [JsonIgnore] public bool Ephemeral { get; set; }
    /// <summary>Ephemeral bots: the real player it was made for.</summary>
    [JsonIgnore] public string CrowdFor { get; set; } = "";
    /// <summary>Ephemeral bots: the total level its head start aimed at (the target it was grown for), 0 if none.</summary>
    [JsonIgnore] public int CrowdAim { get; set; }
    /// <summary>Ephemeral bots: its whole head start ran out below <see cref="CrowdAim"/>; it counts for a crowd of that aim
    /// (BotPopulation.CountsForBand), its level honestly earned.</summary>
    [JsonIgnore] public bool CrowdSpent { get; set; }

    [JsonIgnore] public BotTier Tier { get; set; }
    [JsonIgnore] public long TierSince { get; set; }
    /// <summary>Real time (TickCount64) a real player last saw this bot (full bots), for the demotion grace.</summary>
    [JsonIgnore] public long LastWatched { get; set; }
    /// <summary>Keep full at least until (TickCount64): a pending invitation.</summary>
    [JsonIgnore] public long KeepFullUntil { get; set; }
    [JsonIgnore] public string PendingInviter { get; set; } = "";
    /// <summary>Where a promotion puts the session at sea (0 = land).</summary>
    [JsonIgnore] public (int Scene, float X, float Z) SeaHandover { get; set; }
    [JsonIgnore] public long LeaderApartSince { get; set; }
    /// <summary>
    /// GM / QA errand for the next promotion (not saved): "StallNow" opens a stall at once and keeps it open for
    /// <see cref="ErrandMinutes"/>; "Guard" holds its post and attacks <see cref="Foes"/> (colony siege defenders).
    /// </summary>
    [JsonIgnore] public string Errand { get; set; } = "";

    /// <summary>"HangAround" errand: the town scene the bot was brought to and the place (a shop, an NPC, a spot) it idles around.</summary>
    [JsonIgnore] public (int Scene, float X, float Z) HangAnchor { get; set; }
    /// <summary>"HangAround" errand: how far it strolls from the anchor (m; 0 = HangAroundBehaviour's default): a few metres
    /// for a bot standing at a shop, more for one strolling about.</summary>
    [JsonIgnore] public float HangRadius { get; set; }
    [JsonIgnore] public int ErrandMinutes { get; set; }
    [JsonIgnore] public HashSet<string>? Foes { get; set; }
    /// <summary>Blackboard entries for the brain of its next promotion (arena bots: the PvP intel).</summary>
    [JsonIgnore] public Dictionary<string, object>? Memory { get; set; }
    /// <summary>Runs on the bot's session once it entered the world after the promotion (GM errands: travel, wares).</summary>
    [JsonIgnore] public Action<VoyageCentury.Core.Sessions.ClientSession>? OnEnter { get; set; }

    public void Note(string text, long now)
    {
        History.Add($"{DateTimeOffset.FromUnixTimeSeconds(now).ToLocalTime():MM-dd HH:mm} {text}");
        if (History.Count > 16) History.RemoveAt(0);
    }
}

public sealed class PopulationStore
{
    public List<PopulationBot> Bots { get; set; } = [];
    public int NextIndex { get; set; } = 1;

    /// <summary>What full bots remember of the players they talked to (OpenVCO.Bots Acquaintances; expired entries are not
    /// saved), so a restart does not forget (docs/bots.md "Interactivity").</summary>
    public List<OpenVCO.Bots.Behaviours.Acquaintances.Memory> Acquaintances { get; set; } = [];
}
