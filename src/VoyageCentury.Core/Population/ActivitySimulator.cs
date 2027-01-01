using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using OpenVCO.Bots.Personas;
using OpenVCO.Bots.Behaviours;

namespace VoyageCentury.Core.Population;

/// <summary>
/// The abstract activity timeline of a population bot: picks the next activity from its persona, level and wallet, accrues
/// its outcome over (simulated) time and applies it to the bot's CharacterRecord. Outcomes come from the server's own
/// rules as statistical approximations (docs/bots.md "Abstract simulation"): kill time from the monster's HP and the bot's
/// attack, combat experience = per hit damage / max HP x kill EXP + the kill EXP (2 x kill EXP a kill; old rule without one), silver Gold..GoldMax, the monster's loot
/// table; quest rewards as defined; gathering chance and work experience as TryGatherAt; recipes as MakingItem; trade runs at
/// the market model's prices (bots move the market like players), sailing time from the world-map distance, Voyage and
/// Eloquence experience by the session rules; the risk of dying or sinking from the fight odds.
/// </summary>
public sealed partial class ActivitySimulator
{
    public const string Grind = "Grind", Quest = "Quest", Gather = "Gather", Craft = "Craft", TradeBuy = "TradeBuy", Voyage = "Voyage",
        TradeSell = "TradeSell", SeaHunt = "SeaHunt", Auction = "Auction", Arena = "Arena", Event = "Event", Idle = "Idle", Rest = "Rest",
        Errand = "Errand", Offline = "Offline", Settle = "Settle", Unload = "Unload";

    /// <summary>A bag past this share of the most a character carries running sends the bot to town to get rid of articles
    /// (auction house, shop, warehouse) until it is down to <see cref="UnloadTo"/>.</summary>
    public const float HeavyShare = 0.75f, UnloadTo = 0.5f;

    /// <summary>A bag with this few free slots (of 18) is unloaded as well, until this many are free; when only kept articles
    /// are left in it the bot looks again after six hours [server choice].</summary>
    public const int CrowdedSlots = 2, RoomySlots = 6, CrowdedRetrySeconds = 6 * 3600;
    private const float NearLine = 0.1f;
    /// <summary>Potions of one kind a bot keeps when it unloads (the surplus is sold).</summary>
    public const int MedicineKept = 20;

    private static readonly string[] GatherSkills = ["SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING", "SKILL_HALIEUTICS"];
    private static readonly string[] CraftSkills = ["SKILL_FOUNDRY", "SKILL_SEWING", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING"];
    private static readonly string[] GuildNames =
    [
        "Argonauts", "SeaWolves", "Windrose", "BlueAnchor", "GoldenFleece", "Mariners", "TideRiders", "NorthStar", "SaltBrothers",
        "IronKeel", "Corsairs", "Navigators", "CrimsonSail", "Leviathan", "Meridian",
    ];
    /// <summary>Tenets of bot guilds (GUILD-01: every bot guild said "Founded by X. All sailors welcome.") [server].</summary>
    private static readonly string[] GuildTenets =
    [
        "Traders of the Mediterranean. We share routes and prices; members help each other fill the hold.",
        "We hunt pirates from Crete to the Caribbean. Gunners and swordsmen welcome.",
        "A guild of explorers: discoveries, maps and treasure. Patience required, glory guaranteed.",
        "Craftsmen and gatherers. Bring ore, timber and cloth; leave with ships and steel.",
        "Northern sailors from the Baltic and the North Sea. Cold water, warm hearts.",
        "Friends first, fleet second. New captains are taught the ropes.",
        "Merchants of fortune. Contribution counts; idlers are left in port.",
        "We sail together on Sundays and fight together every day. Be polite in guild chat.",
        "Shipwrights and navigators. Our docks build the fastest hulls in Europe.",
        "Adventurers bound for the New World. Ask for an escort before your first crossing.",
    ];

    /// <summary>0.70 guild emblems: TEXTURES/interface/ConFlag/0.tga to 30.tga.</summary>
    public const int BotGuildFlags = 31;
    private readonly ServerContext _context;
    private readonly PopulationWorld _world;
    private readonly PopulationSettings _settings;
    private readonly RecordProgress _progress;
    private readonly Dictionary<string, Persona> _personas = new(StringComparer.OrdinalIgnoreCase);

    public ActivitySimulator(ServerContext context, PopulationWorld world, PopulationSettings settings, RecordProgress progress)
    {
        _context = context;
        _world = world;
        _settings = settings;
        _progress = progress;
        _v070 = context.Settings.EffectiveClientVersion == "0.70";
    }

    private readonly bool _v070;

    private GameData Data => _context.Data;
    private SkillRules Skills => Data.Rules.Skills;
    public RecordProgress Progress => _progress;

    /// <summary>
    /// Quiet runs (ephemeral bots' head starts): nothing that outlives the character, no auction lots listed or bought, no
    /// guilds, letters or world-event counters.
    /// </summary>
    public bool Quiet { get; set; }

    private bool Market => _settings.Auctions && !Quiet;

    /// <summary>Persistent characters online now (BotPopulation sets it each tick; logins and logouts keep it current).</summary>
    public int OnlineCount { get; set; }

    /// <summary>The online cap (PopulationSettings.MaxOnline) applies to logins from this simulated time on (head starts
    /// and catch-ups in the past are not capped).</summary>
    public long CapFrom { get; set; } = long.MaxValue;

    public Persona PersonaOf(PopulationBot bot)
    {
        if (!_personas.TryGetValue(bot.Persona, out Persona? persona))
        {
            try { persona = PersonaCatalog.ByKey(bot.Persona); }
            catch (ArgumentException) { persona = PersonaCatalog.Adventurer(); }
            _personas[bot.Persona] = persona;
        }
        return persona;
    }

    // ------------------------------------------------------------------ presence

    /// <summary>Logs the bot in or out by the presence curve (sessions of 45-240 minutes; checked every 15 minutes).</summary>
    public void UpdatePresence(PopulationBot bot, long now, Random random, bool pinned)
    {
        if (pinned)
        {
            bot.Online = true;
            return;
        }
        if (bot.Online && now >= bot.SessionEnd)
        {
            bot.Online = false;
            if (!bot.Ephemeral) OnlineCount = Math.Max(0, OnlineCount - 1);
            bot.NextPresenceCheck = now + 3600;
            return;
        }
        if (bot.Online || now < bot.NextPresenceCheck) return;
        bot.NextPresenceCheck = now + 900;
        int hour = (DateTimeOffset.FromUnixTimeSeconds(now).ToLocalTime().Hour + bot.Shift + 24) % 24;
        double[] curve = _settings.PresenceCurve.Length == 24 ? _settings.PresenceCurve : new PopulationSettings().PresenceCurve;
        // Mean session 140 min, checks every 15 min while offline: this chance keeps the online share near the curve.
        double share = Math.Clamp(curve[hour], 0, 0.95);
        double chance = share / (1 - share) * 15.0 / 140.0;
        if (random.NextDouble() >= chance) return;
        // The server is "full": wait for a free slot (checked again in 15 minutes).
        if (_settings.MaxOnline > 0 && now >= CapFrom && OnlineCount >= _settings.MaxOnline) return;
        bot.Online = true;
        if (!bot.Ephemeral) OnlineCount++;
        bot.SessionEnd = now + random.Next(45, 241) * 60L;
    }

    /// <summary>A player whose bag slows him to a walk takes it to town before he logs off; the bots went offline with it in
    /// the middle of a hunt, and nine in ten overloaded ones were offline. One trip a session: what he still carries after it
    /// he keeps. Not from the open sea: the bag waits for the next port.</summary>
    private void UnloadBeforeLogoff(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        if (!bot.Online || now < bot.SessionEnd || bot.Activity is { AtSea: true } || bot.LogoffUnload == bot.SessionEnd || !Overloaded(record)) return;
        bot.Activity = Place(Unload, CityOf(Location(bot, record, now).Scene, random), now, now + random.Next(120, 300));
        bot.SessionEnd = bot.LogoffUnload = bot.Activity.End;
    }

    // ------------------------------------------------------------------ run

    /// <summary>Runs the bot's timeline from its clock to <paramref name="now"/> (abstract tier only).</summary>
    public void Run(PopulationBot bot, CharacterRecord record, long now, Random random, bool pinned = false)
    {
        if (bot.Clock == 0) bot.Clock = now;
        long t = bot.Clock;
        int guard = 0;
        for (; guard < 400 && t < now; guard++)
        {
            if (!pinned) UnloadBeforeLogoff(bot, record, t, random);
            UpdatePresence(bot, t, random, pinned);
            if (!bot.Online)
            {
                if (bot.Activity?.Kind != Offline)
                {
                    bot.Activity = Place(Offline, Location(bot, record, t), t, t + 3600);
                    bot.Note("logs off", t);
                }
                Regenerate(bot, record, now - t);
                t = Math.Min(now, Math.Max(t + 1, bot.NextPresenceCheck));
                bot.Activity.End = t;
                continue;
            }
            PopulationActivity activity = bot.Activity is { Kind: not Offline } running ? running : Decide(bot, record, t, random);
            bot.Activity = activity;
            long until = Math.Min(now, activity.End);
            Accrue(bot, record, activity, t, until, random);
            t = Math.Max(until, t + 1);
            if (bot.Activity != activity) continue; // ended early (death, full bag)
            if (t >= activity.End)
            {
                PopulationActivity? next = Finish(bot, record, activity, t, random);
                bot.Activity = next;
                Achieve(bot, record, t, now);
            }
        }
        KeepPets(bot, record, bot.Clock, now, random);
        KeepPackAnimal(bot, record, bot.Clock, now, random);
        bot.Clock = now;
        LastSteps = guard;
    }

    /// <summary>Steps the last <see cref="Run"/> took (400: it gave up before catching up; the health line counts them).</summary>
    public int LastSteps { get; private set; }

    private static PopulationActivity Place(string kind, (int Scene, float X, float Y, float Z) at, long start, long end)
        => new() { Kind = kind, Scene = at.Scene, X = at.X, Y = at.Y, Z = at.Z, ToX = at.X, ToZ = at.Z, Start = start, End = end };

    /// <summary>Where the bot is at time t: on a voyage leg, between its ends; otherwise at its activity's spot.</summary>
    public (int Scene, float X, float Y, float Z) Location(PopulationBot bot, CharacterRecord record, long t)
    {
        if (bot.Activity is { } a && a.Scene != 0)
        {
            double p = a.Progress(t);
            return (a.Scene, (float)(a.X + (a.ToX - a.X) * p), a.Y, (float)(a.Z + (a.ToZ - a.Z) * p));
        }
        float[] at = record.Position is { Length: 3 } saved ? saved : [_context.Settings.World.StartX, _context.Settings.World.StartY, _context.Settings.World.StartZ];
        return (record.Scene != 0 ? record.Scene : _context.Settings.World.StartScene, at[0], at[1], at[2]);
    }

    /// <summary>A short activity where the bot is now (after a demotion: the bot carries on from the very spot it was left).</summary>
    public PopulationActivity SettleHere(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        float[] at = record.Position is { Length: 3 } saved ? saved : [0, 0, 0];
        var activity = Place(Settle, (record.Scene, at[0], at[1], at[2]), now, now + random.Next(60, 240));
        return activity;
    }

    private void Regenerate(PopulationBot bot, CharacterRecord record, long seconds)
    {
        if (seconds <= 0) return;
        CharacterRules rules = Data.Rules.Character;
        double perSecond = rules.HpRegenerationPermille / 1000.0 / Math.Max(1, rules.RegenerationSeconds) * RecoveryFactor(record, GearEffects.HpRecovery);
        bot.Hp = Math.Min(1, bot.Hp + perSecond * seconds);
    }

    // ------------------------------------------------------------------ choice

    /// <summary>How much a bot likes an activity: its persona's share, leaning a little towards its profession's own work.</summary>
    private double W(PopulationBot bot, string behaviour)
        => PersonaOf(bot).Weight(behaviour) + (Plans ? BotPlan.Lean(Profession(bot), behaviour) : 0);

    /// <summary>Bots learn, spend points and sail by their profession (PopulationSettings.ProfessionWeapons, 0.70 only).</summary>
    private bool Plans => _settings.ProfessionWeapons && _v070;

    private static int Profession(PopulationBot bot) => bot.Profession > 0 ? bot.Profession : BotProfession.Former(bot.Persona);

    /// <summary>The class of ship the bot rebuilds towards.</summary>
    public int ShipClass(PopulationBot bot) => Plans ? BotProfession.ShipClass(bot, Data.Rules.Vocation) : ShipClasses.ForPersona(bot.Persona, bot.Seed);

    /// <summary>The profession a bot may take now; 0 for one that takes its time or never does (BotProfession.RouteFrom).</summary>
    public int ProfessionDue(PopulationBot bot)
        => Plans && BotProfession.RouteFrom(bot) > BotProfession.RouteLevel ? 0 : Profession(bot);

    /// <summary>The strongest monster a bot dares: a sixth of all its skills, and for a trained fighter at least what still pays his
    /// weapon in full (SkillRules.LevelGapFree below it), or a specialist would hunt far below himself for a tenth of the experience.</summary>
    public int MaxMonsterLevel(CharacterRecord record)
    {
        int weapon = _progress.SkillLevel(record, _progress.FightSkill(record));
        return Math.Max(_progress.TotalLevel(record) / 6, weapon >= Skills.LevelGapFromLevel ? weapon - Skills.LevelGapFree : 0);
    }

    public PopulationActivity Decide(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        var here = Location(bot, record, now);
        if (bot.Hp < 0.5) return Place(Rest, CityOf(here.Scene, random), now, now + random.Next(180, 480));
        if (IdleSpell(bot, now, random) is long idle) return Tagged(Place(Idle, CityOf(here.Scene, random), now, now + idle), _idleWhy);
        if (now >= bot.NextErrand && now >= bot.NextErrandCheck && (ErrandDue(bot, record) || (bot.NextErrandCheck = now + 1800) < 0))
        {
            bot.NextErrand = now + 1800;
            return Place(Errand, CityOf(here.Scene, random), now, now + random.Next(120, 300));
        }
        // past the run load a player unloads (sells, stores, throws away) before walking on, whenever his last unload was
        if (now >= bot.NextUnload && StillFull(record, now) || Overloaded(record) && now >= bot.OverloadedUntil)
            return Place(Unload, CityOf(here.Scene, random), now, now + random.Next(120, 300));
        var options = new List<(string Kind, double Weight)>();
        int maxLevel = MaxMonsterLevel(record);
        if (_world.Grounds.Any(g => g.MinLevel <= maxLevel)) options.Add((Grind, W(bot, "Grind")));
        options.Add((Quest, W(bot, "Quest") + 0.15));
        if (GatherSkills.Any(skill => _progress.SkillLevel(record, skill) > 0))
        {
            // a captain making his own ship timber and metal spends a good part of his time at the logging and mining districts
            HashSet<string> forShip = ShipSkillsWanted(bot, record);
            options.Add((Gather, W(bot, "Gather") + (forShip.Any(skill => _progress.SkillLevel(record, skill) > 0) ? ShipGatherWeight : 0)));
        }
        if (CraftableRecipe(record) != null || record.Money >= 500 && CraftSkills.Any(skill => _progress.SkillLevel(record, skill) > 0))
            options.Add((Craft, W(bot, "Craft")));
        if (_world.Ports.Count >= 2 && record.Money >= 300) options.Add((TradeBuy, W(bot, "Trade")));
        options.Add((SeaHunt, W(bot, "Pirate")));
        if (Market && Sellable(bot, record, now).Count() >= 3) options.Add((Auction, W(bot, "Stall") + 0.3 * W(bot, "SellLoot")));
        if (_progress.TotalLevel(record) >= 20) options.Add((Arena, 0.06 * (W(bot, "Grind") + W(bot, "Pirate") + W(bot, "Socialize"))));
        if (_settings.WorldEvents && !Quiet && EventSpots().Count > 0) options.Add((Event, 0.25));
        AddPursuits(options, bot, record, now);
        AddMarketDrive(options, bot, record, now, random);
        // Idle spells come from the persona's idle budget (IdleSpell above); a small share is left to the roll for variety.
        options.Add((Idle, 0.05));
        // An activity that cannot be planned (no quest open, no route, nothing to gather) gives way to the next choice: a
        // player who finds nothing to do here does something else, rather than standing about (that was a third of all
        // online time before the idle budget, 2026-12-12).
        for (int attempt = 0; attempt < 3 && options.Count > 0; attempt++)
        {
            double total = options.Sum(o => Math.Max(0, o.Weight));
            double roll = random.NextDouble() * total;
            string kind = Idle;
            foreach ((string k, double weight) in options)
            {
                roll -= Math.Max(0, weight);
                if (roll <= 0) { kind = k; break; }
            }
            if (kind == Idle) return Tagged(Place(Idle, CityOf(here.Scene, random), now, now + random.Next(300, 1200)), "roll");
            PopulationActivity? activity = kind switch
            {
                Grind => PlanGrind(bot, record, now, random),
                Quest => PlanQuest(bot, record, now, random),
                Gather => PlanGather(bot, record, now, random),
                Craft => PlanCraft(bot, record, now, random),
                TradeBuy => PlanTrade(bot, record, here.Scene, now, random),
                SeaHunt => PlanSeaHunt(bot, record, here.Scene, now, random),
                Auction => Place(Auction, CityOf(here.Scene, random), now, now + random.Next(180, 420)),
                Arena => Place(Arena, CityOf(here.Scene, random), now, now + random.Next(420, 900)),
                Event => PlanEvent(now, random),
                _ => PlanPursuit(kind, bot, record, here.Scene, now, random),
            };
            if (activity != null) return activity;
            options.RemoveAll(o => o.Kind == kind);
        }
        return Tagged(Place(Idle, CityOf(here.Scene, random), now, now + random.Next(120, 420)), "nothing to do");
    }

    /// <summary>Why the last idle spell IdleSpell started (the Idle activity's Target, for reports).</summary>
    private string _idleWhy = "";

    /// <summary>The activity with its Target set (Idle: why the bot idles, for reports).</summary>
    private static PopulationActivity Tagged(PopulationActivity activity, string target)
    {
        activity.Target = target;
        return activity;
    }

    /// <summary>
    /// Seconds of an idle spell in town to start now, or null (players are not efficient all the time; LoiterBehaviour is the
    /// full tier's side): some bots stand about for 2-10 minutes right after logging in, some linger for the last minutes
    /// before logging off, and otherwise a spell of 2-25 minutes (log-uniform) comes whenever the persona's budget is due:
    /// <see cref="IdleBudget.Share"/> (Persona.Idleness x the bot's hour of the day, more in the evening) with the gap after
    /// a spell drawn as <see cref="IdleBudget.WorkGap"/>, so idle spells are about that share of online time.
    /// </summary>
    private long? IdleSpell(PopulationBot bot, long now, Random random)
    {
        if (!_settings.IdleSpells) return null;
        int hour = (DateTimeOffset.FromUnixTimeSeconds(now).ToLocalTime().Hour + bot.Shift + 24) % 24;
        double share = IdleBudget.Share(PersonaOf(bot), hour);
        if (share <= 0) return null;
        long spell;
        long left = bot.SessionEnd - now;
        if (bot.Activity?.Kind == Offline && random.NextDouble() < Math.Min(0.4, share * 1.2)) (spell, _idleWhy) = (random.Next(120, 601), "logged in");
        else if (left is > 120 and < 1200 && bot.NextIdle < bot.SessionEnd && random.NextDouble() < Math.Min(0.4, share * 1.2)) (spell, _idleWhy) = (left, "logging off");
        else if (bot.NextIdle == 0)
        {
            bot.NextIdle = now + (long)Math.Min(IdleBudget.WorkGap(random, 600, share), 7 * 86400);
            return null;
        }
        else if (now >= bot.NextIdle) (spell, _idleWhy) = ((long)(120 * Math.Pow(12.5, random.NextDouble())), "budget");
        else return null;
        bot.NextIdle = now + spell + (long)Math.Min(IdleBudget.WorkGap(random, spell, share), 7 * 86400);
        return spell;
    }

    private (int Scene, float X, float Y, float Z) CityOf(int scene, Random random)
    {
        (int s, float x, float z) = _world.CitySpot(scene);
        if (s == 0) return (_context.Settings.World.StartScene, _context.Settings.World.StartX, _context.Settings.World.StartY, _context.Settings.World.StartZ);
        return (s, x + (float)(random.NextDouble() * 6 - 3), 0, z + (float)(random.NextDouble() * 6 - 3));
    }

    // ------------------------------------------------------------------ grinding

    private (double KillSeconds, double DamagePerKill) Fight(CharacterRecord record, MonsterDefinition monster)
    {
        CombatRuleSet combat = Data.Rules.Combat;
        string skill = _progress.FightSkill(record);
        int level = Math.Max(1, _progress.SkillLevel(record, skill));
        double hit = MainHit(skill, monster);
        double perHit = MainBlow(record, skill, monster);
        double swing = combat.AttackMilliseconds.GetValueOrDefault(skill, 1000) / 1000.0;
        // both weapons of a bot that holds two
        double perSecond = PairDamage(record, monster, perHit, swing);
        bool pair = OffHandStat(record) > 0;
        // The weapon's stunts take a little off each fight (StuntDamagePerKill).
        double stunts = StuntDamagePerKill(record, skill, perHit / Math.Max(0.01, hit) * (pair ? combat.PairStuntPercent / 100.0 : 1), monster.Hp / perSecond, monster.Hp);
        // + finding and walking up to the next one, looting, the odd pause: what separates a player's kill rate from DPS.
        double killSeconds = (monster.Hp - stunts) / perSecond + KillOverheadSeconds;
        // ClientSession.ComputeStats: DF = the worn armour's AddDF in the weapon's stance (rules.json Combat.DefencePercent: gun
        // 0.3, axe 0.8, falchion 1.2; two weapons PairArmourPercent and no extra), bare hands adding half their level
        int hand = Math.Max(1, _progress.SkillLevel(record, "SKILL_HAND"));
        int stance = combat.DefencePercent.GetValueOrDefault(skill);
        double defence = _progress.WornDefence(record) * (pair ? combat.PairArmourPercent * (100 + Math.Min(0, stance)) / 100.0 : Math.Max(0, 100 + stance)) / 100.0
                         + (skill == "SKILL_HAND" ? hand / 2 : 0);
        double taken = Math.Max(1, CombatRules.Raw(combat, monster.Attack, (int)defence)) * combat.MonsterHitBase / 100.0 * TakenFactor(record);
        double damage = taken * (killSeconds - KillOverheadSeconds) / Math.Max(0.5, combat.MonsterAttackMilliseconds / 1000.0);
        return (killSeconds, damage);
    }

    private double MainHit(string skill, MonsterDefinition monster)
        => Math.Clamp(Data.Rules.Combat.BaseHitRatio + Data.Rules.Combat.HitBonus.GetValueOrDefault(skill) - monster.Dodge, Data.Rules.Combat.HitFloorPercent, 100) / 100.0;

    /// <summary>What one swing of the weapon hand deals on average: ClientSession.ComputeStats' AT (BaseAttack + the fighting skill's
    /// SkillAttack + the worn weapon's AddAT) in the server's damage formula (CombatRules.Raw: A^2 / (A + D + DefenceOffset)), at
    /// least 1 a blow as CombatRules.Damage.</summary>
    private double MainBlow(CharacterRecord record, string skill, MonsterDefinition monster)
    {
        CombatRuleSet combat = Data.Rules.Combat;
        double attack = combat.BaseAttack + combat.SkillAttack(Math.Max(1, _progress.SkillLevel(record, skill))) + _progress.WeaponAttack(record);
        int weight = _progress.WornWeapon(record) is { } worn && ClientSession.Heavy(worn) ? combat.HeavyWeaponPercent : 100;
        return Math.Max(1, CombatRules.Raw(combat, (int)attack, monster.Defence)) * MainHit(skill, monster) * weight / 100;
    }

    /// <summary>
    /// Damage the weapon's stunts add to one kill (docs/bots.md "Special skills"): the SP a fighter regains over the kill
    /// (fight and overhead, ClientSession.Regenerate: 5 % of the SP every 6 s) spent as the rotation spends it - Sniping
    /// (30 SP, every 6 s at most) one blow + 10 % a level, else the strike stunt (100 SP) one blow that cannot miss
    /// (docs/special-skills.md). At most a quarter of the monster's HP [estimate: modest on purpose, the stunts make a
    /// grinder a little faster, not a different game].
    /// </summary>
    private double StuntDamagePerKill(CharacterRecord record, string skill, double blow, double fightSeconds, int monsterHp)
    {
        if (skill == "SKILL_HAND") return 0;
        int Learned(string key) => record.UniqueSkills.FirstOrDefault(e => e.Key == key)?.Level ?? 0;
        int sniping = skill == "SKILL_SHOT" ? Learned("US_SHOT3") : 0;
        int strike = Learned("US_" + skill["SKILL_".Length..] + "1");
        if (sniping == 0 && strike == 0) return 0;
        CharacterRules body = Data.Rules.Character;
        int maxSp = body.BaseSp + body.SpPerMedicineLevel * _progress.SkillLevel(record, "SKILL_LEECHCRAFT");
        double cycle = fightSeconds + KillOverheadSeconds;
        double sp = maxSp * body.SpRegenerationPermille / 1000.0 / Math.Max(1, body.RegenerationSeconds) * cycle * RecoveryFactor(record, GearEffects.SpRecovery);
        double damage = sniping > 0
            ? Math.Min(sp / 30, cycle / 6) * blow * (100 + Data.Rules.Combat.SnipingBonusPercentPerLevel * sniping) / 100.0
            : sp / 100 * blow;
        return Math.Min(damage, monsterHp * 0.25);
    }

    /// <summary>Seconds a player spends per kill beyond the fight itself (search, walk, loot, pause). Calibrated on the Q3
    /// benchmarks of data/game/research/gaps3_leveling: with the server's swing pace (fights of 1.5-14 s for an on-level
    /// character, InstanceBalanceTests) 8 s puts the kills per hour of every solo band inside or next to the researched
    /// 150-450 an hour (the research's own kill times, 2-30 s at a 1.5-2.0 s swing, leave 4-6 s) [estimate].</summary>
    public const double KillOverheadSeconds = 8;

    /// <summary>Kills an hour of a grinder whose fights last killSeconds.</summary>
    public static double KillsPerHour(double killSeconds) => 3600 / (Math.Max(0, killSeconds) + KillOverheadSeconds);

    /// <summary>Combat experience of one whole solo kill (ClientSession.HitExperience summed over the fight + the kill EXP):
    /// twice the kill EXP; monsters without one keep the old damage x (level + 1) x CombatExperiencePerDamage rule.</summary>
    public static long KillExperience(MonsterDefinition prey, SkillRules skills)
        => prey.KillExp > 0 ? 2L * prey.KillExp : (long)prey.Hp * (prey.Level + 1) * skills.CombatExperiencePerDamage;

    /// <summary>The share of a monster's experience at the bot's weapon level, as for a player (SkillRules.LevelGapPercent).</summary>
    private int LevelGapPercent(CharacterRecord record, MonsterDefinition prey)
        => Skills.LevelGapPercent(_progress.SkillLevel(record, _progress.FightSkill(record)), prey.Level);

    private int MaxHp(CharacterRecord record)
        => Data.Rules.Character.BaseHp + Data.Rules.Character.HpPerBareHandedLevel * Math.Max(1, _progress.SkillLevel(record, "SKILL_HAND"));

    private PopulationActivity? PlanGrind(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        int max = MaxMonsterLevel(record);
        int home = Location(bot, record, now).Scene / 1000;
        // the prey a player picks: the most experience an hour counting the rest its blows ask for (HP regained at the body's
        // rate), not merely the highest level in reach; one that takes over 60 % of the HP a kill is left alone, a ground away
        // from home pays for the walk (x0.85), a little noise keeps the bots apart
        CharacterRules body = Data.Rules.Character;
        double regen = body.HpRegenerationPermille / 1000.0 / Math.Max(1, body.RegenerationSeconds) * RecoveryFactor(record, GearEffects.HpRecovery);
        double maxHp = Math.Max(1, MaxHp(record));
        (HuntingGround Ground, MonsterDefinition Prey)? best = null;
        double bestRate = 0;
        foreach (HuntingGround g in _world.Grounds.Where(g => g.MinLevel <= max))
            foreach (MonsterDefinition m in g.Monsters.Where(m => m.Level <= max).DistinctBy(m => m.Name))
            {
                (double seconds, double damage) = Fight(record, m);
                double share = damage / maxHp;
                if (share > 0.6) continue;
                double rate = m.KillExp * LevelGapPercent(record, m) / 100.0 / (seconds + share / regen) * (g.Scene / 1000 == home ? 1 : 0.85) * (0.9 + random.NextDouble() * 0.2);
                if (rate > bestRate) (bestRate, best) = (rate, (g, m));
            }
        if (best is not { } pick) return null;
        (HuntingGround ground, MonsterDefinition prey) = pick;
        (double killSeconds, _) = Fight(record, prey);
        var activity = Place(Grind, (ground.Scene, ground.X + random.Next(-6, 7), prey.Y, ground.Z + random.Next(-6, 7)), now, now + random.Next(900, 2400));
        activity.Target = prey.Id.ToString();
        activity.Prey = prey.Name;
        activity.Rate = _settings.Pacing / killSeconds;
        return activity;
    }

    /// <summary>What a saved hunt is after: the kind of that name in its scene. An older save has only the number: it counts when it is
    /// one of those that never move and stands in the hunt's scene; else the hunt runs out (40 minutes at most) without another kill.</summary>
    public static MonsterDefinition? PreyOf(MonsterTable monsters, PopulationActivity hunt)
    {
        MonsterDefinition? numbered = int.TryParse(hunt.Target, out int id) && monsters.TryGetValue(id, out MonsterDefinition? m) && m.Scene == hunt.Scene ? m : null;
        if (hunt.Prey.Length == 0) return numbered is { Further: false } ? numbered : null;
        return numbered?.Name == hunt.Prey ? numbered : monsters.InScene(hunt.Scene).FirstOrDefault(k => k.Name == hunt.Prey && k.SummonedBy.Length == 0);
    }

    private void AccrueGrind(PopulationBot bot, CharacterRecord record, PopulationActivity a, long seconds, long at, Random random)
    {
        if (PreyOf(Data.Monsters, a) is not { } prey) return;
        a.Carry += a.Rate * seconds;
        (double _, double damage) = Fight(record, prey);
        double hpShare = damage / Math.Max(1, MaxHp(record));
        string skill = _progress.FightSkill(record);
        while (a.Carry >= 1)
        {
            a.Carry -= 1;
            if (!KillOne(bot, record, prey, hpShare, skill, at, random)) return;
            a.Amount++;
            if (Heavy(record) && StillFull(record, at) && (at >= bot.NextUnload || Overloaded(record))) { a.End = at; return; }
            if (bot.Hp < 0.35)
            {
                a.End = at; // rest before the next fight
                return;
            }
        }
        Regenerate(bot, record, seconds / 3);
    }

    /// <summary>
    /// One kill as a player's: the damage taken (a fight goes wrong now and then: the spread of the damage decides whether the
    /// bot is knocked out), the fighting skill's experience (and the bare hands' share), the monster's silver and loot table,
    /// and what a kill gives besides (treasure map pieces, the creature's discovery: OnLandKill). False when knocked out.
    /// </summary>
    private bool KillOne(PopulationBot bot, CharacterRecord record, MonsterDefinition prey, double hpShare, string skill, long at, Random random)
    {
        double taken = hpShare * (0.5 + random.NextDouble());
        if (taken >= bot.Hp)
        {
            Die(bot, record, at, $"knocked out by a {prey.Name}");
            return false;
        }
        bot.Hp -= taken;
        bot.Kills++;
        DeedKill(record, prey);
        int gap = LevelGapPercent(record, prey);
        long experience = KillExperience(prey, Skills) * gap / 100;
        // kills pay vocation EXP directly (VocationRules.KillShare), their skill EXP does not count again (as for a player)
        if (skill == _progress.FightSkill(record) && OffHandSkill(record) is { Length: > 0 } second && second != skill) PairExperience(record, skill, second, prey);
        else _progress.GainExperience(record, skill, experience, vocationShare: false);
        if (skill != "SKILL_HAND") _progress.GainExperience(record, "SKILL_HAND", experience * Skills.BareHandedSharePercent / 100, vocationShare: false);
        _progress.GainVocation(record, Data.Rules.Vocation.KillShare(prey, record.PaidWeapon(skill), record.PaidRoute) * gap / 100);
        int gold = prey.GoldMax > prey.Gold ? random.Next(prey.Gold, prey.GoldMax + 1) : prey.Gold;
        _progress.AddMoney(record, gold);
        bot.SilverEarned += gold;
        foreach (LootDrop drop in _world.Gameplay.LootFor(prey))
            if (drop.Item.Length > 0 && random.Next(100) < drop.ChancePercent) _progress.AddItem(record, drop.Item, Math.Max(1, drop.Amount), FoundGoods.Is(drop.Item));
        if (_world.Gameplay.OutfitsOf(prey) is { } outfits && random.Next(100) < outfits.ChancePercent
            && outfits.For(CharacterSex.IsFemale(record), record.WorkRoute) is { Count: > 0 } pieces && pieces[random.Next(pieces.Count)] is { } outfit) _progress.AddItem(record, outfit, 1, FoundGoods.Is(outfit));
        if (PackBook.DropOf(prey) is { Items.Count: > 0 } packs && random.Next(100) < packs.ChancePercent) _progress.AddItem(record, packs.Items[random.Next(packs.Items.Count)], 1);
        OnLandKill(bot, record, prey, at, random);
        return true;
    }

    private void Die(PopulationBot bot, CharacterRecord record, long at, string why)
    {
        bot.Deaths++;
        bot.Hp = 0.2;
        record.Reputation -= record.Reputation * Data.Rules.Character.DeathReputationLossPercent / 100;
        bot.Note(why, at);
        if (bot.Activity != null) bot.Activity.End = at;
    }

    // ------------------------------------------------------------------ quests

    private bool Done(CharacterRecord record, int id) => record.CompletedQuests.Any(q => q.Id == id);

    private bool Eligible(CharacterRecord record, QuestDefinition quest, long now)
    {
        // the companies' stories are told in conversations: for players
        if (quest.Company.Length > 0 || quest.OfferTalk.Count > 0 || QuestBook.For(_context.Settings).IsHidden(quest.Id)) return false;
        if (quest.MoveRequired > 0 && (Flagship(record).LevelMove < quest.MoveRequired
            || (quest.AllianceGroup.Length > 0 && record.CompletedQuests.Any(p =>
                QuestBook.For(_context.Settings).Find(p.Id)?.AllianceGroup == quest.AllianceGroup)))) return false;
        QuestProgress? done = record.CompletedQuests.LastOrDefault(q => q.Id == quest.Id);
        if (done != null && !quest.Repeatable && quest.CooldownHours <= 0) return false;
        if (done != null && quest.CooldownHours > 0 && now - done.At < quest.CooldownHours * 3600L) return false;
        // its place in the chain, as for a player (QuestBook.StepReached)
        if (!QuestBook.For(_context.Settings).StepReached(quest, id => Done(record, id))) return false;
        if (quest.StepOf != 0 && record.Quests.Any(q => q.Id == quest.StepOf)) return false;
        if (quest.Event.Length > 0 && !EventQuestOpen(quest, now)) return false;
        if (QuestBook.SkillGates(quest, key => QuestSkillLevel(record, key)).Any(gate => gate.Have < gate.Want)) return false;
        // the quest level window reads the vocation (0.70 profession) level, by the player's rule (a chain begun inside its
        // window goes on past it)
        if (!QuestBook.For(_context.Settings).LevelWindowOpen(quest, _progress.VocationLevel(record), id => Done(record, id))) return false;
        // a large sum is a player's own choice (ClientSession.AskForFee): no bot pays it
        if (quest.Fee > record.Money || quest.Fee >= ClientSession.AskSilverFrom) return false;
        return QuestDoable(record, quest);
    }

    private PopulationActivity? PlanQuest(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        int home = Location(bot, record, now).Scene / 1000;
        // A player passes over a long quest that pays far less than his own hunting would in the same time (423 Support Front
        // Line: 300 drops for 4,900 EXP): short story steps always count, a long one when it pays a third of the grind's rate.
        double grind = GrindExpPerSecond(record) * 60;
        var candidates = _world.Quests.Where(q => Eligible(record, q.Quest, now)
            && (QuestMinutes(record, q.Quest) <= 30 || QuestExpValue(q.Quest) / QuestMinutes(record, q.Quest) >= grind / 3)).ToList();
        if (candidates.Count == 0) return null;
        // Mostly the story of this port (one of its three lowest ids, so bots do not all take them in the same order), now
        // and then any quest the bot qualifies for.
        var local = candidates.Where(c => c.Scene / 1000 == home).OrderBy(c => c.Quest.Id).Take(3).ToList();
        var (quest, scene, x, z) = local.Count > 0 && random.NextDouble() < 0.6
            ? local[random.Next(local.Count)]
            : candidates[random.Next(candidates.Count)];
        double minutes = QuestMinutes(record, quest);
        var activity = Place(Quest, (scene, x + random.Next(-3, 4), 0, z + random.Next(-3, 4)), now, now + (long)(minutes * 60 / Math.Max(0.1, _settings.Pacing)) + random.Next(30, 120));
        activity.Target = quest.Id.ToString();
        return activity;
    }

    private double QuestMinutes(CharacterRecord record, QuestDefinition quest) => quest.Kind switch
    {
        QuestKind.Talk => 3,
        QuestKind.Visit => 8,
        QuestKind.Deliver => 9,
        QuestKind.Kill => 4 + QuestHuntMinutes(record, quest),
        // a guild order of several goods has their number as its Count: its time goes by the pieces, as with a single good
        QuestKind.Bring => 4 + (quest.Category == "Merchant" ? BringItems(quest).Sum(i => i.Count) : quest.Count) * 0.5 + QuestHuntMinutes(record, quest),
        QuestKind.Board or QuestKind.Dig => 6 + QuestHuntMinutes(record, quest),
        _ => 5,
    };

    /// <summary>A quest's EXP as vocation EXP: Profession EXP whole, a skill's at the vocation share (74 %).</summary>
    private double QuestExpValue(QuestDefinition quest)
        => quest.Experience * (quest.Skill is "PROFESSION" or "" ? 1.0 : Data.Rules.Vocation.SkillSharePercent / 100.0);

    /// <summary>The fighting skill EXP a second the bot's best prey gives (PlanGrind's choice, without the noise).</summary>
    private double GrindExpPerSecond(CharacterRecord record)
    {
        int max = MaxMonsterLevel(record);
        double best = 0;
        foreach (MonsterDefinition m in _world.Grounds.Where(g => g.MinLevel <= max).SelectMany(g => g.Monsters).Where(m => m.Level <= max).DistinctBy(m => m.Name))
        {
            (double seconds, double damage) = Fight(record, m);
            if (damage / Math.Max(1, MaxHp(record)) > 0.6) continue;
            best = Math.Max(best, m.KillExp * LevelGapPercent(record, m) / 100.0 / seconds);
        }
        return best * Data.Rules.Vocation.SkillSharePercent / 100.0;
    }

    private void FinishQuest(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        QuestDefinition? quest = QuestBook.For(_context.Settings).Find(int.Parse(a.Target));
        if (quest == null || !Eligible(record, quest, at)) return;
        // the objective as a player does it (kills fought, quest articles hunted, articles bought): false = not done
        if (!DoQuestObjective(bot, record, quest, at, random)) return;
        if (quest.Fee > 0) _progress.AddMoney(record, -quest.Fee);
        _progress.AddMoney(record, quest.Gold);
        bot.SilverEarned += quest.Gold;
        // "Profession Exp" is vocation experience (the same rule as a player's, ClientSession.GainQuestExperience)
        if (quest.Experience > 0 && quest.Skill.Length > 0) _progress.GainQuestExperience(record, quest.Skill, quest.Experience);
        foreach ((string skill, int amount) in quest.SkillRewards) _progress.GainQuestExperience(record, skill, amount);
        record.Reputation += quest.Reputation;
        // amity by nation, as a player's (ClientSession.QuestAmity)
        Nations.EnsureStart(record, Data.Rules.Nobility);
        string giverNation = Data.Npcs.TryGetValue(quest.Giver, out NpcDefinition? giver) ? NationOf(giver.Scene) : "";
        foreach ((string nation, int amount) in QuestAmityTable.For(_context.Settings).Credits(quest, giverNation.Length > 0 ? giverNation : Nations.NationOf(record, Data.Rules.Nobility)))
            Nations.Add(record, nation, amount);
        var chooser = new QuestRewards.Chooser(CharacterSex.IsFemale(record), Data.Research070.Profession(record.WorkRoute)?.Name ?? "", "",
            skill => _progress.SkillLevel(record, skill), Data.NameOf);
        foreach (QuestItem item in QuestRewards.Granted(quest, chooser)) _progress.AddItem(record, item.Name, Math.Max(1, item.Amount), FoundGoods.Is(item.Name));
        record.CompletedQuests.RemoveAll(done => done.Id == quest.Id);
        record.CompletedQuests.Add(new QuestProgress { Id = quest.Id, Count = 1, At = at });
        bot.QuestsDone++;
        bot.Count("quest:" + (quest.Event.Length > 0 ? "Event" : quest.Category.Length > 0 ? quest.Category : quest.Kind.ToString()));
        bot.Note($"completed quest {quest.Id} {quest.Name}", at);
    }

    // ------------------------------------------------------------------ gathering and crafting

    /// <summary>How strongly a grower by trade prefers a field to other gathering, and up to which Planting level (the first
    /// that opens crops of level 3) [estimate, checked with BotSupplyTests].</summary>
    private const double GrowerLean = 0.75;
    private const int GrowerUntil = 21;

    private PopulationActivity? PlanGather(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        int home = Location(bot, record, now).Scene / 1000;
        // the raw ore and logs of the timber and metal the next ship rebuild lacks, where the bot can process them itself
        HashSet<string> forShip = ShipMaterialInputs(record);
        // the skills that make the rest of it (trained up at whatever node the skill can work)
        HashSet<string> shipSkills = ShipSkillsWanted(bot, record);
        // a fisher from before the nets (2026-12) buys the Inferior Fishing Net at a shipyard, as a player has to
        if (_progress.SkillLevel(record, "SKILL_HALIEUTICS") > 0 && !ClientSession.FishingNets.Any(net => Owned(record, net))
            && Data.PriceOf(ClientSession.FishingNets[0]) is > 0 and var netPrice && record.Money >= netPrice * 2 && _progress.FreeSlots(record) > 0)
        {
            _progress.AddMoney(record, -netPrice);
            _progress.AddItem(record, ClientSession.FishingNets[0], 1);
        }
        foreach (string skill in GatherSkills) UpgradeGatherTool(bot, record, skill, now);
        // a grower by trade stays at its fields through the first crops, so that the market gets those of level 2 too
        bool growing = Plans && bot.Skill == "SKILL_PLANTING" && _progress.SkillLevel(record, "SKILL_PLANTING") <= GrowerUntil;
        ResourceNode? node = _world.Nodes.Where(n => _progress.SkillLevel(record, n.Skill) > 0 && (n.Tools.Count == 0 || n.Tools.Any(tool => Owned(record, tool))))
            .OrderBy(n => (n.Scene / 1000 == home ? 0 : 1) + random.NextDouble() - (n.Yields.Any(y => forShip.Contains(y.Item)) ? 1.5 : 0)
                          - (shipSkills.Contains(n.Skill) ? 1.0 : 0)
                          - (growing && n.Skill == "SKILL_PLANTING" ? GrowerLean : 0)
                          - (bot.MarketFocusKind == Gather && n.Yields.Any(y => y.Item == bot.MarketFocus) ? 3 : 0)).FirstOrDefault();
        if (node == null || _progress.FreeSlots(record) <= 0 && node.Yields.All(y => _progress.Count(record, y.Item) == 0)) return null;
        GatheringRules rules = _world.Gameplay.Gathering;
        CharacterRules body = Data.Rules.Character;
        double spPerSecond = 100.0 * body.SpRegenerationPermille / 1000.0 / Math.Max(1, body.RegenerationSeconds);
        double attemptSeconds = Math.Max(rules.Interval(node.Skill) / 1000.0, rules.SpCost / Math.Max(0.01, spPerSecond)) + (node.Skill == "SKILL_PLANTING" ? 4 : 0);
        var activity = Place(Gather, (node.Scene, node.X + random.Next(-4, 5), node.Y, node.Z + random.Next(-4, 5)), now, now + random.Next(900, 2100));
        activity.Target = node.Id;
        activity.Rate = _settings.Pacing / attemptSeconds;
        return activity;
    }

    /// <summary>
    /// A gatherer whose skill has outgrown its tool (an Inferior tool stops at material level 3, a plain one at 7; a level-L
    /// material needs the skill at 1 + 10 (L - 1)) buys the next tier a shop sells (Pickaxe 17,000, High-level 70,000 ...),
    /// as a player does, when it has twice the price: without it no bot would ever gather the level 4+ ores, logs and fish
    /// that the NPC shops no longer sell (gatherables are bot-economy only, docs/market-prices.md).
    /// </summary>
    private void UpgradeGatherTool(PopulationBot bot, CharacterRecord record, string skill, long now)
    {
        int level = _progress.SkillLevel(record, skill);
        if (level <= 0) return;
        _gatherTools ??= GatherSkills.ToDictionary(s => s, s => ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "GatherSkill") == s && _world.ShopItems.Contains(n)).ToList());
        List<string> tools = _gatherTools[skill];
        if (tools.Count == 0) return;
        static int Cap(string tool) => ClientSession.ToolLevelCap(tool) is > 0 and var cap ? cap : int.MaxValue;
        int owned = tools.Concat(ClientSession.FishingNets).Where(t => Owned(record, t)).Select(Cap).DefaultIfEmpty(0).Max();
        int reach = 1 + (level - 1) / Math.Max(1, _world.Gameplay.Gathering.LevelsPerMaterialLevel);
        // Ore Study / Lumber Study open the grades before the skill does (GatheringRules.StudyOpensGrade)
        if (_world.Gameplay.Gathering.StudyOpensGrade && ClientSession.StudyStunt(skill) is { } studyKey)
            reach = Math.Max(reach, record.UniqueSkills.FirstOrDefault(e => e.Key == studyKey)?.Level ?? 1);
        if (owned >= reach) return;
        string? next = tools.Where(t => Cap(t) > owned && ItemCatalog.Number(t, "NeedSkillLevel") <= level && Data.PriceOf(t) > 0)
            .OrderBy(t => Cap(t)).FirstOrDefault();
        if (next == null || record.Money < (long)Data.PriceOf(next) * 2 || _progress.FreeSlots(record) <= 0) return;
        _progress.AddMoney(record, -Data.PriceOf(next));
        _progress.AddItem(record, next, 1);
        bot.Note($"bought a {Data.NameOf(next)} for {Data.PriceOf(next)} ({skill} {level})", now);
    }

    private Dictionary<string, List<string>>? _gatherTools;

    /// <summary>
    /// After a gathering run a miner smelts and a lumberjack saws about half of the raw ore / logs it carries that its skill
    /// can process (the gathering skills' own recipes: Impure Mineral x3 -> Pig Iron, Level 1 log x3 -> Level 1 Timber, ...;
    /// the players' rules, FinishCraft), so the market gets both the raw yield and the processed metal and timber that the NPC
    /// smiths no longer sell (gatherables are bot-economy only, docs/market-prices.md) [server choice: the half].
    /// </summary>
    private void ProcessHarvest(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        FetchShipMaterials(bot, record);
        HashSet<string> forShip = ShipMaterialsMissing(record);
        Func<string, int> spare = SpareArticles(record);
        foreach (RecipeDefinition recipe in _world.Recipes.Where(r => GatherSkills.Contains(r.Category) && _progress.SkillLevel(record, r.Category) >= Math.Max(1, r.SkillLevel))
                     .OrderByDescending(r => forShip.Contains(r.Name) ? 1 : 0).ThenByDescending(r => r.SkillLevel))
        {
            int batches = recipe.Ingredients.Min(i => spare(i.Name) / Math.Max(1, i.Amount));
            if (batches <= 0) continue;
            // what the next ship rebuild lacks is processed first (the captain's own timber and metal), only as much as it
            // lacks; the rest is shared like any harvest (half processed, half sold raw), so a captain's own sawing does
            // not keep every log off the market (MarketPricesTests price spike)
            int own = forShip.Contains(recipe.Name) ? Math.Min(batches, (ShipMaterialShort(record, recipe.Name) + Math.Max(1, recipe.Amount) - 1) / Math.Max(1, recipe.Amount)) : 0;
            int amount = own + (batches - own + 1) / 2;
            FinishCraft(bot, record, new PopulationActivity { Kind = Craft, Target = recipe.Name, Amount = amount }, at, random);
        }
    }

    /// <summary>Highest material level the best tool owned for the node reaches (ClientSession.ToolLevelCap: Inferior 3,
    /// plain 7, High-level any); no cap at a node without tools. A bot is taken to hold its best tool while it works.</summary>
    private int ToolCap(CharacterRecord record, ResourceNode node)
        => node.Tools.Count == 0 ? int.MaxValue
            : node.Tools.Where(tool => Owned(record, tool)).Select(tool => ClientSession.ToolLevelCap(tool) is > 0 and var cap ? cap : int.MaxValue)
                .DefaultIfEmpty(0).Max();

    private bool Owned(CharacterRecord record, string item)
        => _progress.Count(record, item) > 0 || (record.Bags?.Values.Any(bag => bag.Values.Any(stack => stack.Name == item)) ?? false);

    private void AccrueGather(PopulationBot bot, CharacterRecord record, PopulationActivity a, long seconds, long at, Random random)
    {
        ResourceNode? node = _world.Nodes.FirstOrDefault(n => n.Id == a.Target);
        if (node == null) return;
        GatheringRules rules = _world.Gameplay.Gathering;
        int toolCap = ToolCap(record, node);
        // Ore Study / Lumber Study open the material levels, as for a player (ClientSession.GatherStudyLevel)
        int study = ClientSession.StudyStunt(node.Skill) is { } studyKey ? Math.Max(1, record.UniqueSkills.FirstOrDefault(e => e.Key == studyKey)?.Level ?? 0) : int.MaxValue;
        a.Carry += a.Rate * seconds;
        while (a.Carry >= 1)
        {
            a.Carry -= 1;
            int level = _progress.SkillLevel(record, node.Skill);
            if (!node.Yields.Any(y => rules.CanCollect(y.Level, level, study, toolCap))) { a.End = at; return; }
            NodeYield yield = GatheringRules.Sample(node.Yields, random.NextDouble());
            if (!rules.CanCollect(yield.Level, level, study, toolCap)) continue;
            if (random.Next(100) >= rules.Chance(level, yield.Level, node.Skill))
            {
                if (rules.FailureExperience(Skills.WorkExperienceAt(yield.Level)) is > 0 and int consolation) _progress.GainExperience(record, node.Skill, consolation);
                continue;
            }
            if (!_progress.AddItem(record, yield.Item, 1)) { a.End = at; return; }
            bot.Gathered++;
            if (node.Skill switch { "SKILL_LUMBER" => "wood", "SKILL_MINING" => "ore", "SKILL_HALIEUTICS" => "fish", _ => null } is { } deed) AchievementMeasures.Count(record, deed);
            a.Amount++;
            _progress.GainExperience(record, node.Skill, Skills.WorkExperienceAt(yield.Level));
            // a player stops before the harvest makes them walk, and goes to store or sell it (Unload); with nowhere to put
            // it (warehouse full, no buyer: NextUnload later) he goes on gathering up to the run load, not past it (a bag
            // that worn gear, tools and a working supply keep over the heavy line stopped every stroke at once, and the
            // bot never gathered again)
            if (Heavy(record) && StillFull(record, at) && (Overloaded(record) || at >= bot.NextUnload)) { a.End = at; return; }
        }
    }

    // ------------------------------------------------------------------ crafting rules (the players' rules, ClientSession.Crafting)

    private RecipeBook Book => RecipeBook.For(_context.Settings);

    /// <summary>Chance a look for work turns up a drawing that only quests and pirates give (recipes.json DrawingSources) [estimate].</summary>
    public const int FoundDrawingPercent = 3;

    /// <summary>The drawing is learned (or the recipe needs none).</summary>
    private bool KnowsRecipe(CharacterRecord record, RecipeDefinition recipe)
        => !Book.Rules.DrawingsRequired || recipe.KnownWith(record.Drawings);

    /// <summary>A craft tool the record owns (worn or in the bag) that serves the recipe; "" when the craft needs none.</summary>
    private string? OwnedTool(CharacterRecord record, RecipeDefinition recipe)
    {
        if (!Book.NeedsTool(recipe)) return "";
        IEnumerable<ItemStack> worn = record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? w) ? w.Values : [];
        return (record.Items?.Values ?? Enumerable.Empty<ItemStack>()).Concat(worn).Select(stack => stack.Name).FirstOrDefault(name => Book.ToolFits(name, recipe));
    }

    /// <summary>The cheapest shop tool that serves the recipe and that the record may hold (NeedSkillLevel).</summary>
    private string? ShopTool(CharacterRecord record, RecipeDefinition recipe)
        => RecipeBook.ToolsOf(recipe.Category).FirstOrDefault(tool => _world.ShopItems.Contains(tool) && Book.ToolFits(tool, recipe)
            && _progress.SkillLevel(record, recipe.Category) >= RecipeBook.ToolSkillLevel(tool));

    private int CraftStuntLevel(CharacterRecord record, RecipeDefinition recipe)
        => Book.Rules.SuccessStunts.TryGetValue(recipe.Category, out string? stunt) ? record.UniqueSkills.FirstOrDefault(u => u.Key == stunt)?.Level ?? 0 : 0;

    /// <summary>[estimate] Bags or ship chests a bot makes at one go, and open auction lots of one at which bots stop making
    /// more: each character needs one of a size, ever, so a stack of them would only push the crafters' prices down.</summary>
    private const int SlotItemBatch = 2, SlotItemLots = 4;

    /// <summary>True for a bag or ship chest nobody needs another of now: the bot holds one unsold or the auction house has
    /// enough.</summary>
    private bool SlotItemGlut(CharacterRecord record, string item)
        => BagSpace.Find(item) != null && (_progress.Count(record, item) > 0
            || Market && Systems070Directory.Of(_context).Lots.Count(lot => lot.Item == item && lot.Amount > 0) >= SlotItemLots);

    /// <summary>What the bot carries of an article beyond what its open quests ask for: a crafter does not work the cloth he
    /// was sent to bring into a coat.</summary>
    private Func<string, int> SpareArticles(CharacterRecord record)
    {
        QuestBook book = QuestBook.For(_context.Settings);
        var owed = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((string item, int count) in record.Quests.Select(book.TaskOf).OfType<QuestDefinition>().SelectMany(BringItems))
            owed[item] = owed.GetValueOrDefault(item) + count;
        return item => Math.Max(0, _progress.Count(record, item) - owed.GetValueOrDefault(item));
    }

    private RecipeDefinition? CraftableRecipe(CharacterRecord record, Random? random = null)
    {
        Func<string, int> spare = SpareArticles(record);
        var can = _world.Recipes.Where(r => _progress.SkillLevel(record, r.Category) >= r.SkillLevel && KnowsRecipe(record, r) && OwnedTool(record, r) != null && !SlotItemGlut(record, r.Name)
                                            && r.Ingredients.All(i => spare(i.Name) >= i.Amount)).ToList();
        if (can.Count == 0) return null;
        // what the next ship rebuild still lacks (timber, metal, a mast or a helm) is made first
        HashSet<string> forShip = ShipMaterialsMissing(record);
        var wanted = can.Where(r => forShip.Contains(r.Name)).ToList();
        if (wanted.Count > 0) return wanted[(random ?? Random.Shared).Next(wanted.Count)];
        int top = can.Max(r => r.SkillLevel);
        var best = can.Where(r => r.SkillLevel >= top - 5).ToList();
        return best[(random ?? Random.Shared).Next(best.Count)];
    }

    /// <summary>Other sellers' auction lots of an article, cheapest first.</summary>
    private List<AuctionLot> LotsOf(CharacterRecord record, string item)
        => Market
            ? Systems070Directory.Of(_context).Lots.Where(lot => lot.Item == item && lot.Amount > 0 && lot.Password.Length == 0
                                                              && !lot.Seller.Equals(record.Name, StringComparison.OrdinalIgnoreCase)
                                                              && FoundGoods.BotMayPay(item, lot.Found, lot.Price)
                                                              && Pricing.BotMayPay(item, lot.Price, Ledger.PriceOf(item)))
                .OrderBy(lot => lot.Price).ToList()
            : [];

    /// <summary>
    /// A recipe of a crafting skill the bot has whose missing materials it can buy - at a shop (pig iron, timber, cloth,
    /// moulds) or from other characters' auction lots (rabbit hair, leather, jute: hunters' and gatherers' loot) - within a
    /// third of its silver: one of the recipes near the top of its skill, at random, so crafters do not all make the same
    /// thing. The materials are bought (silver out, lots paid to their sellers, articles into the bag) for a few batches.
    /// </summary>
    private RecipeDefinition? BuyMaterials(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        var lotStock = new Dictionary<string, List<AuctionLot>>();
        List<AuctionLot> Lots(string item) => lotStock.TryGetValue(item, out var l) ? l : lotStock[item] = LotsOf(record, item);
        Func<string, int> Have = SpareArticles(record);
        bool Obtainable(RecipeIngredient i) => Have(i.Name) >= i.Amount || _world.ShopItems.Contains(i.Name) || Lots(i.Name).Sum(l => l.Amount) + Have(i.Name) >= i.Amount;
        // the drawing and the tool can be bought too (shops: drawings beside their articles, tools at smiths, tailors, item stores);
        // a drawing no shop sells (quest rewards, pirate spoils: recipes.json DrawingSources) turns up now and then, standing in
        // for the quests and sea fights the simulation does not play out [estimate: FoundDrawingPercent a look]
        var found = new Dictionary<string, bool>(StringComparer.Ordinal);
        bool Found(string drawing) => found.TryGetValue(drawing, out bool f) ? f
            : found[drawing] = Book.DrawingSources.ContainsKey(drawing) && random.Next(100) < FoundDrawingPercent;
        var can = _world.Recipes.Where(r => CraftSkills.Contains(r.Category) && _progress.SkillLevel(record, r.Category) >= Math.Max(1, r.SkillLevel) && !SlotItemGlut(record, r.Name)
                                            && (KnowsRecipe(record, r) || _world.ShopItems.Contains(r.Drawing) || Found(r.Drawing))
                                            && (OwnedTool(record, r) != null || ShopTool(record, r) != null)
                                            && r.Ingredients.All(Obtainable)).ToList();
        if (can.Count == 0) return null;
        int top = can.Max(r => r.SkillLevel);
        var best = can.Where(r => r.SkillLevel >= top - 10).ToList();
        RecipeDefinition recipe = FocusRecipe(bot, can) ?? best[random.Next(best.Count)];
        // cost of n batches: shop articles at the shop price, the rest from the cheapest lots; null when the lots run short
        long? Cost(int n)
        {
            long total = 0;
            foreach (RecipeIngredient i in recipe.Ingredients)
            {
                int missing = Math.Max(0, i.Amount * n - Have(i.Name));
                if (missing == 0) continue;
                if (_world.ShopItems.Contains(i.Name)) { total += (long)Data.PriceOf(i.Name) * missing; continue; }
                foreach (AuctionLot lot in Lots(i.Name))
                {
                    int take = Math.Min(missing, lot.Amount);
                    total += lot.Price * take;
                    missing -= take;
                    if (missing == 0) break;
                }
                if (missing > 0) return null;
            }
            return total;
        }
        string? tool = OwnedTool(record, recipe) == null ? ShopTool(record, recipe) : null;
        string? drawing = KnowsRecipe(record, recipe) ? null : recipe.Drawing;
        long setup = (tool != null ? Data.PriceOf(tool) : 0L) + (drawing != null && _world.ShopItems.Contains(drawing) ? Data.PriceOf(drawing) : 0L);
        int batches = BagSpace.Find(recipe.Name) != null ? SlotItemBatch : random.Next(4, 11);
        while (batches > 0 && (Cost(batches) is not { } c || c + setup > record.Money / 3)) batches--;
        if (batches == 0) return null;
        long cost = setup;
        if (tool != null && !_progress.AddItem(record, tool, 1)) return null;
        if (drawing != null) record.Drawings.Add(drawing); // bought (or found) and studied at once
        Systems070Directory house = Systems070Directory.Of(_context);
        foreach (RecipeIngredient i in recipe.Ingredients)
        {
            int missing = Math.Max(0, i.Amount * batches - Have(i.Name));
            if (missing == 0) continue;
            if (_world.ShopItems.Contains(i.Name))
            {
                if (!_progress.AddItem(record, i.Name, missing)) return null;
                cost += (long)Data.PriceOf(i.Name) * missing;
                continue;
            }
            foreach (AuctionLot lot in Lots(i.Name).ToList())
            {
                int take = Math.Min(missing, lot.Amount);
                if (take <= 0) continue;
                if (!_progress.AddItem(record, i.Name, take)) return null;
                house.Sell(lot, take, save: false, buyer: record.Name, at: now);
                house.PaySeller(lot, lot.Price * take, save: false);
                cost += lot.Price * take;
                missing -= take;
                if (missing == 0) break;
            }
        }
        _progress.AddMoney(record, -cost);
        bot.Note($"bought materials for {batches} x {Data.NameOf(recipe.Name)} ({cost} silver)", now);
        return recipe;
    }

    private PopulationActivity? PlanCraft(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        RecipeDefinition? recipe = FocusRecipe(bot, CraftableRecipes(record)) ?? CraftableRecipe(record, random) ?? BuyMaterials(bot, record, now, random);
        if (recipe == null) return null;
        Func<string, int> spare = SpareArticles(record);
        int batches = recipe.Ingredients.Min(i => spare(i.Name) / Math.Max(1, i.Amount));
        batches = Math.Clamp(batches, 1, BagSpace.Find(recipe.Name) != null ? SlotItemBatch : 12);
        var activity = Place(Craft, CityOf(Location(bot, record, now).Scene, random), now, now + (long)(batches * (recipe.Seconds + 6) / Math.Max(0.1, _settings.Pacing)) + 60);
        activity.Target = recipe.Name;
        activity.Amount = batches;
        return activity;
    }

    private void FinishCraft(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        RecipeBook book = RecipeBook.For(_context.Settings);
        if (!book.ByName.TryGetValue(a.Target, out RecipeDefinition? recipe)) return;
        Func<string, int> spare = SpareArticles(record);
        for (int i = 0; i < a.Amount; i++)
        {
            if (!recipe.Ingredients.All(ing => spare(ing.Name) >= ing.Amount)) break;
            if (!KnowsRecipe(record, recipe) || OwnedTool(record, recipe) == null) break;
            int level = _progress.SkillLevel(record, recipe.Category);
            bool success = random.Next(100) < book.Chance(recipe, level, CraftStuntLevel(record, recipe));
            int loss = success ? 100 : book.FailureLossPercent(recipe);
            foreach (RecipeIngredient ingredient in recipe.Ingredients)
                _progress.RemoveItem(record, ingredient.Name, ingredient.Amount * loss / 100);
            int experience = Skills.WorkExperienceAt(Math.Max(1, recipe.SkillLevel));
            if (!success)
            {
                AchievementMeasures.Count(record, "fumble");
                _progress.GainExperience(record, recipe.Category, experience / 4);
                continue;
            }
            _progress.GainExperience(record, recipe.Category, experience);
            // crafted gear rolls the players' "Fine work" bonus (ItemQuality.RollCraftBonus) and keeps it, one copy per slot
            if (ItemQuality.BonusStat(recipe.Name).Length > 0
                && ItemQuality.RollCraftBonus(Data.Rules.Economy.FineWork, recipe.Name, level, recipe.SkillLevel, random) is { } bonus)
            {
                bool stored = true;
                for (int piece = 0; piece < Math.Max(1, recipe.Amount) && stored; piece++)
                    stored = _progress.AddCopy(record, new ItemStack { Name = recipe.Name, Amount = 1, Bonus = new(bonus) });
                if (!stored) break;
                if (bonus.Values.Any(points => points > Data.Rules.Economy.FineWork.Least)) AchievementMeasures.Count(record, "fine");
            }
            else if (!_progress.AddItem(record, recipe.Name, Math.Max(1, recipe.Amount))) break;
            bot.Crafted++;
            AchievementMeasures.Count(record, "craft");
            AchievementMeasures.Sewn(record, PackBook, recipe.Name);
            if (at >= bot.NextUnload && Heavy(record) && StillFull(record, at)) break;
        }
        bot.Note($"crafted {Data.NameOf(a.Target)}", at);
        WearBestCarried(bot, record, at);
    }

    // ------------------------------------------------------------------ trade runs and sea

    private int BuyPrice(TradePort port, string item)
    {
        MarketRules rules = _world.Gameplay.Market;
        long price = port.Market.Produces.TryGetValue(item, out int local) && local > 0 ? local : Data.PriceOf(item);
        return (int)Math.Max(1, price * _context.World.Market.FactorPermille(port.Market.Place, item, rules) / 1000);
    }

    /// <summary>What the port's Trader pays for this stack: half the list price for found goods, as for a player's.</summary>
    private int SellPrice(TradePort port, ItemStack stack)
        => stack.Found && FoundGoods.Is(stack.Name) ? FoundGoods.PriceOf(stack.Name) : SellPrice(port, stack.Name);

    /// <summary>What a shop pays a bot for this piece: a tenth for found high-level gear, as for a player's.</summary>
    private int ShopPays(ItemStack stack) => stack.Found && FoundGoods.IsGear(stack.Name) ? FoundGoods.PriceOf(stack.Name) : Data.SellBackOf(stack.Name);

    private int SellPrice(TradePort port, string item)
    {
        MarketRules rules = _world.Gameplay.Market;
        int basePrice = Data.PriceOf(item);
        long price;
        if (port.Market.Produces.TryGetValue(item, out int local)) price = (long)(local > 0 ? local : basePrice) * rules.SellBackPercent / 100;
        else
        {
            float? distance = _world.Gameplay.DistanceFromProducer(item, port.Market);
            int premium = rules.PremiumPercent(distance);
            price = (long)basePrice * (100 + premium) / 100;
        }
        price = price * _context.World.Market.FactorPermille(port.Market.Place, item, rules) / 1000;
        return (int)Math.Max(1, price * (100 - Data.Rules.Economy.TradeTaxPercent) / 100);
    }

    /// <summary>The hold's free load as ClientSession counts it (TradeRules.HoldLoadMax less what the hold carries).</summary>
    private double FreeHold(CharacterRecord record)
    {
        OwnedShip ship = _progress.ActiveShip(record, _context.Settings.World.ShipModel, _world.Yard.Rules.Port);
        ShipDefinition? type = _world.Yard.Find(ship.Model);
        int max = TradeRules.HoldLoadMax(type?.Load ?? 300, _world.Yard.Rules.StructureLoad, ship.LevelLoad, 0, Learned(record, "US_HALIEUTICS2"));
        float provisions = record.Items?.Values.Where(s => s.Name == ClientSession.ProvisionItem).Sum(RecordProgress.Weight) ?? 0;
        return Math.Max(0, max - RecordProgress.HoldWeight(record) - provisions);
    }

    /// <summary>A trade run the simulator buys (for the replay test: TradeReplayTests).</summary>
    public sealed record SimulatedTrade(string Captain, string Goods, int Units, int Purchasing, double FreeHold);

    /// <summary>Raised for every simulated purchase of trade goods (PlanTrade).</summary>
    public event Action<SimulatedTrade>? TradePlanned;

    private static int Learned(CharacterRecord record, string key) => record.UniqueSkills.FirstOrDefault(e => e.Key == key)?.Level ?? 0;

    /// <summary>
    /// The pirates of a trade passage as the session meets them (SeaWorld.BeginEncounter, TradeRules): encounters by the
    /// distance sailed, the rank by the goods' level within the region of the destination, weak pirates turning away from a
    /// strong Sea Battle, the bribe paid when the purse holds it and the fight would be lost; a lost fight costs a quarter of
    /// the cargo (the session: the hold is plundered), a won one Sea Battle experience as for a sunk pirate.
    /// </summary>
    private void MeetPirates(PopulationBot bot, CharacterRecord record, PopulationActivity a, TradePort to, long at, Random random)
    {
        SeaCombatData combat = _seaCombat ??= SeaContent.Load(_context.Settings);
        EncounterRules rules = combat.Encounters;
        TradePort? from = _world.Ports.FirstOrDefault(p => p.Scene == record.LastPort);
        double distance = from != null ? _world.Distance(from, to) : 500;
        double expected = TradeRules.ExpectedEncounters(rules, distance);
        int meetings = (int)expected + (random.NextDouble() < expected - Math.Floor(expected) ? 1 : 0);
        SeaRegion? region = combat.Regions.FirstOrDefault(r => r.Ports.Contains(to.Market.Place, StringComparer.OrdinalIgnoreCase))
                            ?? (from == null ? null : combat.Regions.FirstOrDefault(r => r.Ports.Contains(from.Market.Place, StringComparer.OrdinalIgnoreCase)));
        int seaBattle = _progress.SkillLevel(record, "SKILL_SEABATTLE");
        for (int i = 0; i < meetings && a.Amount > 0; i++)
        {
            int rank = TradeRules.CapByShip(rules, TradeRules.LadenRank(Math.Max(1, ItemCatalog.Number(a.Target, "Level", 1)), region?.MinRank ?? 1, region?.MaxRank ?? 4), FlagshipTier(record));
            PirateRank pirate = combat.RankOf(rank);
            if (TradeRules.TurnsAway(rules, seaBattle, pirate.Level)) continue;
            int ships = TradeRules.Attackers(rules, rank, random);
            int bribe = TradeRules.Bribe(rules, pirate.Level, ships, Learned(record, "US_NEGOTIATE"));
            bool wins = seaBattle >= pirate.Level && random.NextDouble() < 0.5 + 0.05 * (seaBattle - pirate.Level) / ships;
            if (wins)
            {
                // as for a ship sunk on a pirate hunt (SinkOne): its hull in damage, at the rank's experience share
                int hull = pirate.Hull * (combat.Kinds.FirstOrDefault(k => rules.EncounterKinds.Contains(k.Name))?.HullPercent ?? 100) / 100;
                _progress.GainExperience(record, "SKILL_SEABATTLE", (long)hull * ships * Skills.SeaBattleExperiencePerDamage * Math.Max(0, pirate.ExperiencePercent) / 100);
                bot.Note($"fought off {ships} {pirate.Name} pirate ship(s)", at);
            }
            else if (rules.BribeEnabled && record.Money >= bribe)
            {
                _progress.AddMoney(record, -bribe);
                bot.Note($"paid {bribe} silver to {ships} {pirate.Name} pirate ship(s)", at);
            }
            else
            {
                int lost = Math.Max(1, a.Amount / 4);
                a.Amount -= lost;
                bot.Note($"pirates took {lost} {Data.NameOf(a.Target)}", at);
            }
        }
    }

    private SeaCombatData? _seaCombat;

    private PopulationActivity? PlanTrade(PopulationBot bot, CharacterRecord record, int scene, long now, Random random)
    {
        TradePort? from = _world.PortNear(scene);
        if (from == null) return null;
        (TradePort To, string Item, int Buy, int Sell)? best = null;
        double bestScore = 0;
        foreach (TradePort to in _world.Ports)
        {
            if (to == from) continue;
            float distance = _world.Distance(from, to);
            if (distance > 3000) continue;
            foreach (string item in from.Market.Produces.Keys)
            {
                // the Purchasing gate the trader applies (TradeRules.MayPurchase, ClientSession.MostBuyable)
                if (!TradeRules.MayPurchase(item, Learned(record, "US_TRADE"))) continue;
                int buy = BuyPrice(from, item), sell = SellPrice(to, item);
                double score = (sell - buy) / (90 + distance / 10.0) * (0.8 + random.NextDouble() * 0.4);
                if (score > bestScore) { bestScore = score; best = (to, item, buy, sell); }
            }
        }
        if (best is not { } run) return null;
        // by weight, as the trader's offer (TradeRules.UnitsByWeight, ClientSession.RoomFor)
        int units = (int)Math.Min(TradeRules.UnitsByWeight(run.Item, FreeHold(record), 9999), record.Money * 0.8 / Math.Max(1, run.Buy));
        if (units < 5) return null;
        TradePlanned?.Invoke(new SimulatedTrade(record.Name, run.Item, units, Learned(record, "US_TRADE"), FreeHold(record)));
        var activity = Place(TradeBuy, (from.Scene, from.X + random.Next(-3, 4), 0, from.Z + random.Next(-3, 4)), now, now + random.Next(120, 300));
        activity.Target = run.Item;
        activity.Amount = units;
        activity.Value = run.Buy;
        activity.ToScene = run.To.Scene;
        _progress.AddMoney(record, -(long)units * run.Buy);
        _context.World.Market.Add(from.Market.Place, run.Item, -units, _world.Gameplay.Market);
        record.LastPort = from.Scene;
        bot.Note($"buys {units} {Data.NameOf(run.Item)} in {from.Market.Place} for {run.To.Market.Place}", now);
        return activity;
    }

    private PopulationActivity? StartVoyage(PopulationBot bot, CharacterRecord record, PopulationActivity buy, long now, Random random)
    {
        TradePort? from = _world.Ports.FirstOrDefault(p => p.Scene == buy.Scene) ?? _world.PortNear(buy.Scene);
        TradePort? to = _world.Ports.FirstOrDefault(p => p.Scene == buy.ToScene);
        if (from == null || to == null) return null;
        PopulationActivity voyage = Sail(record, from, to, now);
        voyage.Target = buy.Target;
        voyage.Amount = buy.Amount;
        voyage.Value = buy.Value;
        bot.Voyages++;
        return voyage;
    }

    /// <summary>A voyage leg between two market ports: sailing time from the world-map distance.</summary>
    private PopulationActivity Sail(CharacterRecord record, TradePort from, TradePort to, long now)
    {
        float distance = _world.Distance(from, to);
        bool sameMap = to.Market.Map == from.Market.Map;
        // the wind (SeaWind) on the course from port to port as it blows now; between maps its mean over all courses
        float wind = sameMap && (MathF.Abs(to.Market.X - from.Market.X) > 1e-3f || MathF.Abs(to.Market.Z - from.Market.Z) > 1e-3f)
            ? SeaWind.Of(_context).SpeedFactor(from.Market.Map, ShipManeuver.Tenths(Math.Atan2(to.Market.X - from.Market.X, to.Market.Z - from.Market.Z)))
            : (float)(1.0 / SeaWind.Averages(SeaWind.Of(_context).Rules).MeanTime);
        long seconds = SailingSeconds(record, distance, wind);
        return new PopulationActivity
        {
            Kind = Voyage, Scene = from.Market.Map, X = from.Market.X, Z = from.Market.Z, ToX = sameMap ? to.Market.X : from.Market.X,
            ToZ = sameMap ? to.Market.Z : from.Market.Z, AtSea = true, Start = now, End = now + seconds, ToScene = to.Scene,
        };
    }

    private int SailMaxOf(OwnedShip ship, ShipDefinition type)
    {
        FleetRules fleet = _world.Yard.Rules;
        return ShipParts.SailMax(fleet, ship, type.Sail + fleet.ManeuverSail * (ship.LevelMove - 1) + fleet.WeaponSail * (ship.LevelFight - 1));
    }

    private long SailingSeconds(CharacterRecord record, float distance, float wind = 1f)
    {
        OwnedShip ship = Flagship(record);
        ShipRules rules = SeaNpcs.Load(_context.Settings).Rules;
        ShipDefinition type = _world.Yard.Find(ship.Model) ?? new ShipDefinition { Sailors = rules.SailorsMax };
        int sailMax = SailMaxOf(ship, type);
        int sail = record.ShipSail < 0 ? sailMax : record.ShipSail;
        // Offscreen estimates use normal stance, full sail orders and no cargo penalty.
        float cruise = CombatRules.ShipSpeed(rules, _context.Settings.World.ShipSpeed, type.Triangular + type.Square + type.Oar,
            1f, sail, sailMax, record.Sailors, Math.Max(1, type.Sailors), 0, type.Load, 1f);
        return Math.Max(1L, (long)Math.Ceiling(distance / (_context.Settings.World.WorldMapCoordinateSpeed(cruise) * MathF.Max(0.1f, wind))));
    }

    private void AccrueSea(PopulationBot bot, CharacterRecord record, PopulationActivity a, long seconds, long at, Random random)
    {
        // Same per-hull training as ClientSession.GainVoyageExperience.
        a.Carry += seconds * _settings.Pacing / Math.Max(1, Skills.VoyageExperienceSeconds);
        int steps = (int)a.Carry;
        a.Carry -= steps;
        if (steps > 0)
        {
            var tick = Skills.SailingTick(_world.Yard.Find(Flagship(record).Model));
            _progress.GainExperience(record, "SKILL_NAVIGATE", (long)steps * tick.Voyage);
            _progress.GainShipExperience(record, ShipAttribute.Move, (long)steps * tick.Maneuver);
        }
        if (a.Kind != SeaHunt) return;
        // Hunting: each sunk ship is its hull in damage dealt (SeaBattleExperiencePerDamage), salvage silver, a risk of sinking.
        int sea = Math.Max(1, _progress.SkillLevel(record, "SKILL_SEABATTLE"));
        a.Value += seconds;
        double perShip = 240 / Math.Max(0.1, _settings.Pacing);
        while (a.Value >= perShip)
        {
            a.Value -= (long)perShip;
            int hull = 300 + 60 * sea;
            if (random.NextDouble() < 0.03 / Math.Sqrt(sea))
            {
                bot.Sinkings++;
                AchievementMeasures.Count(record, "wrecked");
                bot.Note("sunk at sea", at);
                _progress.AddMoney(record, -Math.Min(record.Money, 200L * sea));
                a.End = at;
                bot.Hp = 0.3;
                return;
            }
            _progress.GainExperience(record, "SKILL_SEABATTLE", (long)hull * Skills.SeaBattleExperiencePerDamage);
            int salvage = random.Next(40, 160) * sea;
            _progress.AddMoney(record, salvage);
            bot.SilverEarned += salvage;
            record.ShipsSunk++;
            a.Amount++;
            OnShipSunk(bot, record, at, random);
        }
    }

    private PopulationActivity? PlanSeaHunt(PopulationBot bot, CharacterRecord record, int scene, long now, Random random)
    {
        TradePort? port = _world.PortNear(scene);
        if (port == null) return null;
        double angle = random.NextDouble() * Math.PI * 2;
        var activity = new PopulationActivity
        {
            Kind = SeaHunt, Scene = port.Market.Map, X = port.Market.X, Z = port.Market.Z,
            ToX = port.Market.X + (float)Math.Cos(angle) * 120, ToZ = port.Market.Z + (float)Math.Sin(angle) * 120, AtSea = true,
            Start = now, End = now + random.Next(1200, 2700), ToScene = port.Scene,
        };
        bot.Voyages++;
        return activity;
    }

    private void FinishTradeSell(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at)
    {
        TradePort? to = _world.Ports.FirstOrDefault(p => p.Scene == a.Scene);
        if (to == null) return;
        int price = SellPrice(to, a.Target);
        long income = (long)price * a.Amount;
        long profit = income - a.Value * a.Amount;
        _progress.AddMoney(record, income);
        _context.World.Market.Add(to.Market.Place, a.Target, a.Amount, _world.Gameplay.Market);
        if (profit > 0) _progress.GainExperience(record, "SKILL_SPEECHCRAFT", profit * Skills.EloquenceExperiencePerProfit);
        bot.TradeProfit += profit;
        AchievementMeasures.Count(record, "profit", profit);
        if (profit > 0)
        {
            AchievementMeasures.Meet(record, "goods", a.Target);
            AchievementMeasures.Meet(record, "markets", to.Market.Place);
        }
        else if (profit < 0) AchievementMeasures.Count(record, "loss");
        bot.SilverEarned += Math.Max(0, profit);
        // a sale earns amity with the port's nation [server, as before but per nation]
        Nations.EnsureStart(record, Data.Rules.Nobility);
        Nations.Add(record, NationOf(to.Scene), 1);
        record.LastPort = to.Scene;
        bot.Note($"sells {a.Amount} {Data.NameOf(a.Target)} in {to.Market.Place}: profit {profit}", at);
    }

    // ------------------------------------------------------------------ events

    private List<(int Scene, float X, float Y, float Z)> EventSpots()
    {
        var spots = new List<(int, float, float, float)>();
        try
        {
            foreach (GameEventDefinition definition in EventDirectory.Of(_context).Running)
                foreach (EventNpc npc in definition.Npcs)
                    if (npc.Id != 0 && Data.Npcs.TryGetValue(npc.Id, out NpcDefinition? placed))
                        spots.Add((placed.Scene, placed.X, placed.Y, placed.Z));
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException)
        {
        }
        return spots;
    }

    private PopulationActivity? PlanEvent(long now, Random random)
    {
        List<(int Scene, float X, float Y, float Z)> spots = EventSpots();
        if (spots.Count == 0) return null;
        (int scene, float x, float y, float z) = spots[random.Next(spots.Count)];
        return Place(Event, (scene, x + random.Next(-4, 5), y, z + random.Next(-4, 5)), now, now + random.Next(600, 1500));
    }

    // ------------------------------------------------------------------ accrual and endings

    private void Accrue(PopulationBot bot, CharacterRecord record, PopulationActivity a, long from, long to, Random random)
    {
        long seconds = to - from;
        if (seconds <= 0) return;
        switch (a.Kind)
        {
            case Grind:
                AccrueGrind(bot, record, a, seconds, to, random);
                break;
            case Gather:
                AccrueGather(bot, record, a, seconds, to, random);
                Regenerate(bot, record, seconds);
                break;
            case Voyage:
            case SeaHunt:
            case Explore:
                AccrueSea(bot, record, a, seconds, to, random);
                break;
            default:
                Regenerate(bot, record, seconds);
                break;
        }
        if (!a.AtSea)
        {
            record.Scene = a.Scene;
            (int _, float x, float y, float z) = Location(bot, record, to);
            record.Position = [MathF.Round(x, 2), MathF.Round(y, 2), MathF.Round(z, 2)];
        }
    }

    private PopulationActivity? Finish(PopulationBot bot, CharacterRecord record, PopulationActivity a, long at, Random random)
    {
        bot.Count(a.Kind);
        if (!a.AtSea) DeedPlace(record, a.Scene);
        switch (a.Kind)
        {
            case Grind:
                if (a.Amount > 0) bot.Note($"hunted {a.Amount} x {(a.Prey.Length > 0 ? a.Prey : PreyOf(Data.Monsters, a)?.Name ?? "monsters")}", at);
                return null;
            case Quest:
                FinishQuest(bot, record, a, at, random);
                return null;
            case Gather:
                if (a.Amount > 0) bot.Note($"gathered {a.Amount}", at);
                ProcessHarvest(bot, record, at, random);
                return null;
            case Craft:
                FinishCraft(bot, record, a, at, random);
                return null;
            case TradeBuy:
                return StartVoyage(bot, record, a, at, random);
            case Voyage:
            {
                TradePort? to = _world.Ports.FirstOrDefault(p => p.Scene == a.ToScene);
                if (to == null) return null;
                if (record.LastPort != to.Scene) AchievementMeasures.Count(record, "voyage");
                DeedPlace(record, to.Scene);
                if (a.Amount > 0 && a.Target != RebuildTrip) MeetPirates(bot, record, a, to, at, random);
                if (a.Target == RebuildTrip)
                {
                    // in the rebuild port: the errand rebuilds the flagship
                    record.LastPort = to.Scene;
                    return Place(Errand, (to.Scene, to.X + random.Next(-3, 4), 0, to.Z + random.Next(-3, 4)), at, at + random.Next(120, 300));
                }
                var sell = Place(TradeSell, (to.Scene, to.X + random.Next(-3, 4), 0, to.Z + random.Next(-3, 4)), at, at + random.Next(120, 300));
                sell.Target = a.Target;
                sell.Amount = a.Amount;
                sell.Value = a.Value;
                return sell;
            }
            case TradeSell:
                FinishTradeSell(bot, record, a, at);
                return null;
            case SeaHunt:
                if (a.Amount > 0) bot.Note($"sank {a.Amount} pirate ship(s)", at);
                if (_world.Ports.FirstOrDefault(p => p.Scene == a.ToScene) is { } home) record.LastPort = home.Scene;
                return null;
            case Auction:
                ListAtAuction(bot, record, at, random);
                return null;
            case Arena:
                FightArena(bot, record, at, random);
                return null;
            case Event:
                FinishEvent(bot, record, a, at, random);
                return null;
            case Errand:
                return RunErrand(bot, record, at, random);
            case Unload:
                UnloadBag(bot, record, at, random);
                return null;
            default:
                return FinishPursuit(bot, record, a, at, random);
        }
    }

    // ------------------------------------------------------------------ auction, arena

    private static readonly HashSet<string> Keep = ["IDName00004391", ClientSession.ProvisionItem];

    private IEnumerable<ItemStack> Sellable(PopulationBot bot, CharacterRecord record, long now)
    {
        HashSet<string> ship = ShipMaterialsKept(bot, record);
        ship.UnionWith(QuestArticles(record, now));
        return (record.Items?.Values ?? Enumerable.Empty<ItemStack>())
            .Where(stack => stack.Pet == null && stack.Amount > 0 && !KeepsArticle(record, stack.Name) && !Pricing.IsProvision(stack.Name) && !ship.Contains(stack.Name) && !Skills.GrantedTools.ContainsValue(stack.Name) && Data.PriceOf(stack.Name) > 0
                             && ItemCatalog.Text(stack.Name, "GoodsType") != "Medicine"
                             && !RecordProgress.IsGoods(stack.Name)); // trade goods go to a port's market (UnloadBag)
    }

    private void ListAtAuction(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        Systems070Directory house = Systems070Directory.Of(_context);
        house.ExpireLots();
        int mine = house.Lots.Count(lot => lot.Seller.Equals(record.Name, StringComparison.OrdinalIgnoreCase));
        foreach (ItemStack stack in Sellable(bot, record, at).OrderByDescending(s => s.Name == bot.MarketFocus ? 1 : 0)
                     .ThenByDescending(s => Data.PriceOf(s.Name) * s.Amount).Take(3).ToList())
        {
            if (mine >= Systems070Directory.LotsPerSeller) break;
            // The market model (docs/market-prices.md): the bot's own asking price around the article's market price by its
            // personality (MarketPriceRules.Ask), within the hard rules - never under what an NPC shop pays, never over the shop
            // price + the convenience premium. The ledger undercuts the lot as it ages (MarketLedger.RepriceBotLots).
            // a crafted bonus copy asks the plain ask times its value factor and keeps its bonus in the lot (ItemQuality)
            bool distinct = ItemQuality.Distinct(stack);
            long price = BotAsk(bot, record, stack.Name, distinct ? stack : null);
            int amount = stack.Amount;
            if (distinct) RemoveStack(record, stack);
            else _progress.RemoveItem(record, stack.Name, amount);
            house.List(record.Name, stack.Name, stack.Photo != 0 ? stack.Photo : Data.PhotoOf(stack.Name), amount, Math.Max(1, price), 24, listedAt: at, save: false,
                copy: distinct ? stack : null);
            bot.LotsListed++;
            mine++;
        }
        bot.Note("listed articles at the auction house", at);
    }

    private bool Heavy(CharacterRecord record) => _progress.Load(record) >= _progress.LoadMax(record) * HeavyShare;
    /// <summary>The bag has (nearly) no slot left, however light it is: single odd finds fill it, and a bot with no free slot
    /// gathers nothing.</summary>
    private bool Crowded(CharacterRecord record) => _progress.FreeSlots(record) <= CrowdedSlots;
    private bool Overloaded(CharacterRecord record) => _progress.Load(record) * 100 > _progress.LoadMax(record) * Data.Rules.Character.RunLoadPercent;


    /// <summary>
    /// A heavy or full bag in town: the most valuable articles go up at the auction house, crafting materials the bot can use go to
    /// its warehouse, the rest is sold to a shop (sell-back price; what no shop buys is stored), heaviest first, until the
    /// bag is down to <see cref="UnloadTo"/> of the load. Tools and provisions stay.
    /// </summary>
    private void UnloadBag(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        UnloadBagOnce(bot, record, at, random);
        // what the pack animal carried goes the same way, a bagful at a time
        for (int round = 0; round < 4 && TakeOffAnimal(record); round++) UnloadBagOnce(bot, record, at, random);
    }

    private void UnloadBagOnce(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        if (record.Items == null) return;
        float before = _progress.Load(record), max = _progress.LoadMax(record);
        bool crowded = Crowded(record);
        int lots = bot.LotsListed;
        if (Market) ListAtAuction(bot, record, at, random);
        // the raw ore and logs a gatherer processes are not kept back: it smelts / saws its share when it stops gathering
        // (ProcessHarvest) and the rest goes up for sale like any other gatherable
        HashSet<string> materials = _world.Recipes.Where(r => _progress.SkillLevel(record, r.Category) > 0 && !GatherSkills.Contains(r.Category))
            .SelectMany(r => r.Ingredients).Select(i => i.Name).ToHashSet();
        materials.UnionWith(ShipMaterialsKept(bot, record)); // kept for the next ship rebuild: stored, not sold
        HashSet<string> quest = QuestArticles(record, at); // carried on, neither sold nor stored
        if (Market) ListMaterials(bot, record, [.. materials, .. quest], at);
        lots = bot.LotsListed - lots;
        long income = 0;
        int sold = 0, stored = 0;
        // potions and provisions: a player keeps a working supply and sells the surplus loot
        foreach (ItemStack stack in record.Items.Values.Where(s => ItemCatalog.Text(s.Name, "GoodsType") == "Medicine" && s.Amount > MedicineKept).ToList())
        {
            int surplus = stack.Amount - MedicineKept;
            stack.Amount = MedicineKept;
            income += (long)Data.SellBackOf(stack.Name) * surplus;
            sold++;
        }
        TradePort? market = _world.PortNear(record.Scene);
        foreach ((int slot, ItemStack stack) in record.Items.Where(pair => pair.Value.Pet == null && !KeepsArticle(record, pair.Value.Name) && !Skills.GrantedTools.ContainsValue(pair.Value.Name)
                         && !quest.Contains(pair.Value.Name) && ItemCatalog.Text(pair.Value.Name, "GoodsType") != "Medicine")
                     .OrderByDescending(pair => RecordProgress.CarriedWeight(pair.Value)).ToList())
        {
            if (_progress.Load(record) <= max * UnloadTo) break;
            if (RecordProgress.CarriedWeight(stack) <= 0) continue;
            // trade goods (wool, antlers, ore sold by the load) go to the port market, articles to a shop at the sell-back price
            bool goods = ItemCatalog.Number(stack.Name, "ItemType") == VoyageCentury.Core.Protocol.Packets.SeaPackets.ItemTypeGoods;
            int price = goods && market != null ? SellPrice(market, stack) : ShopPays(stack);
            if ((materials.Contains(stack.Name) || price <= 0) && _progress.Store(record, slot)) { stored++; continue; }
            if (price <= 0) continue;
            income += (long)price * stack.Amount;
            record.Items.Remove(slot);
            sold++;
        }
        // the hold: goods past the flagship's Loading Capacity (records from before 2026-12-25, when a bot's finds went there) go
        // to this port's market, heaviest first
        int holdMax = _world.Yard.Find(Flagship(record).Model)?.Load ?? 0;
        if (market != null && holdMax > 0 && record.Bags?.GetValueOrDefault(ViewId.Cargo) is { } hold)
            foreach ((int slot, ItemStack stack) in hold.Where(pair => RecordProgress.IsGoods(pair.Value.Name))
                         .OrderByDescending(pair => RecordProgress.Weight(pair.Value)).ToList())
            {
                if (RecordProgress.HoldWeight(record) <= holdMax) break;
                income += (long)SellPrice(market, stack) * stack.Amount;
                hold.Remove(slot);
                sold++;
            }
        // a bag short of slots: the least valuable odd finds first, sold to a shop, stored where no shop buys them, thrown away
        // when the warehouse is full too. What he works, heals, digs or finishes a quest with stays (InUse); the materials he
        // keeps go to the warehouse.
        int discarded = 0;
        if (crowded && _progress.FreeSlots(record) < RoomySlots)
        {
            foreach ((int slot, ItemStack stack) in record.Items.Where(pair => !InUse(record, pair.Value, quest))
                         .OrderBy(pair => (long)Data.PriceOf(pair.Value.Name) * pair.Value.Amount).ToList())
            {
                if (_progress.FreeSlots(record) >= RoomySlots) break;
                bool kept = materials.Contains(stack.Name);
                int price = market != null && RecordProgress.IsGoods(stack.Name) ? SellPrice(market, stack) : ShopPays(stack);
                if ((kept || price <= 0) && _progress.Store(record, slot)) { stored++; continue; }
                if (kept) continue;
                record.Items.Remove(slot);
                if (price <= 0) { discarded++; continue; }
                income += (long)price * stack.Amount;
                sold++;
            }
        }
        if (income > 0) _progress.AddMoney(record, income);
        // still too heavy with its own craft materials (no warehouse room, no shop buys them): the surplus goes up at the
        // auction house as well, as a player sells what he cannot carry
        if (Market && _progress.Load(record) > max * UnloadTo) ListMaterials(bot, record, quest, at);
        // nothing buys or stores the rest and the bag still slows the bot to a walk: it throws away the heaviest junk (keeping
        // a working supply of potions and food, tools and treasure pieces), as a player drops what he cannot sell
        int dropped = discarded;
        foreach ((int slot, ItemStack stack) in record.Items.Where(pair => pair.Value.Pet == null && !KeepsArticle(record, pair.Value.Name)
                         && !Skills.GrantedTools.ContainsValue(pair.Value.Name) && !quest.Contains(pair.Value.Name)).OrderByDescending(pair => RecordProgress.CarriedWeight(pair.Value)).ToList())
        {
            if (_progress.Load(record) < max * HeavyShare) break;
            bool supply = ItemCatalog.Text(stack.Name, "GoodsType") is "Medicine" or "Provision";
            if (supply && stack.Amount <= MedicineKept) continue;
            if (supply) stack.Amount = MedicineKept;
            else record.Items.Remove(slot);
            dropped++;
        }
        // heavy clothes and arms worn with a full working supply can still pass the run load: the supply gives way
        foreach (ItemStack stack in record.Items.Values.Where(s => ItemCatalog.Text(s.Name, "GoodsType") is "Medicine" or "Provision" && ItemCatalog.Weight(s.Name) > 0)
                     .OrderByDescending(RecordProgress.Weight).ToList())
        {
            if (!Overloaded(record)) break;
            float over = _progress.Load(record) - max * Data.Rules.Character.RunLoadPercent / 100f;
            int less = Math.Min(stack.Amount - 1, (int)Math.Ceiling(over / ItemCatalog.Weight(stack.Name)));
            if (less <= 0) continue;
            stack.Amount -= less;
            dropped++;
        }
        float after = _progress.Load(record);
        // what he wears and keeps leaves him close under a line: the next fang or log takes him over it again, so he waits an
        // hour before the next trip (one bot made 650 in a month, most of them for one or two finds)
        if (after >= max * (HeavyShare - NearLine)) bot.NextUnload = at + 3600;
        if (after >= max * (Data.Rules.Character.RunLoadPercent / 100f - NearLine)) bot.OverloadedUntil = at + 3600;
        // not every few minutes: the ship materials he fetches back fill a bag again, and one of kept articles only stays full
        if (crowded) bot.NextUnload = Math.Max(bot.NextUnload, at + (Crowded(record) ? CrowdedRetrySeconds : 3600));
        bot.Note($"unloaded the bag ({before:F0} -> {after:F0} of {max:F0}): {lots} lot(s), sold {sold} for {income}, stored {stored}" + (dropped > 0 ? $", threw away {dropped}" : ""), at);
    }

    /// <summary>Stays in a bag short of slots: a pet's whistle, treasure pieces and findings still to authenticate
    /// (KeepsArticle), medicine and provisions, the tools of a trade he knows and the articles of his quests.</summary>
    private bool InUse(CharacterRecord record, ItemStack stack, HashSet<string> quest)
    {
        if (stack.Pet != null || KeepsArticle(record, stack.Name) || quest.Contains(stack.Name)) return true;
        if (ItemCatalog.Text(stack.Name, "GoodsType") is "Medicine" or "Provision" || Pricing.IsProvision(stack.Name)) return true;
        if (Skills.GrantedTools.ContainsValue(stack.Name) || ClientSession.FishingNets.Contains(stack.Name)) return true;
        return new[] { "GatherSkill", "CraftSkill" }.SelectMany(key => ItemCatalog.Text(stack.Name, key).Split(','))
            .Any(skill => skill.Length > 0 && _progress.SkillLevel(record, skill) > 0);
    }

    /// <summary>What the open quests ask for or handed over, and the quest drops of quests not done yet (an attempt that failed
    /// goes on from what it has). An event quest counts only while its event is on: the July fishing contest (96, a hundred
    /// Anchovies) filled half the bags all year round.</summary>
    private HashSet<string> QuestArticles(CharacterRecord record, long now)
    {
        QuestBook book = QuestBook.For(_context.Settings);
        var open = record.Quests.Select(book.TaskOf).OfType<QuestDefinition>()
            .SelectMany(q => BringItems(q).Select(i => i.Item).Concat(q.GiveItems.Select(i => i.Name)));
        var drops = _world.Quests.Where(q => q.Quest.Drops.Count > 0 && !Done(record, q.Quest.Id) && (q.Quest.Event.Length == 0 || EventQuestOpen(q.Quest, now))).SelectMany(q => q.Quest.Drops.Select(d => d.Item));
        return open.Concat(drops).Where(item => item.Length > 0).ToHashSet();
    }

    /// <summary>
    /// Craft materials no shop sells (rabbit hair, leather, jute...) and the gatherables (ore, logs, pig iron, timber, fish,
    /// plants: bot-economy only) that the bot does not use itself go up at the auction house around their market price, where
    /// crafters and players buy them, rather than to a shop.
    /// </summary>
    private void ListMaterials(PopulationBot bot, CharacterRecord record, HashSet<string> own, long at)
    {
        Systems070Directory house = Systems070Directory.Of(_context);
        int mine = house.Lots.Count(lot => lot.Seller.Equals(record.Name, StringComparison.OrdinalIgnoreCase));
        foreach (ItemStack stack in record.Items!.Values.Where(s => (_world.CraftMaterials.Contains(s.Name) || _world.Gatherables.Contains(s.Name)) && !own.Contains(s.Name) && !Pricing.IsProvision(s.Name)
                     && !RecordProgress.IsGoods(s.Name)).ToList())
        {
            if (mine >= Systems070Directory.LotsPerSeller) break;
            long price = BotAsk(bot, record, stack.Name);
            int amount = stack.Amount;
            _progress.RemoveItem(record, stack.Name, amount);
            house.List(record.Name, stack.Name, stack.Photo != 0 ? stack.Photo : Data.PhotoOf(stack.Name), amount, price, 24, listedAt: at, save: false);
            bot.LotsListed++;
            mine++;
        }
    }

    // ------------------------------------------------------------------ errands: learning, shopping, ships, nobility, guild, mail

    private IEnumerable<string> SkillPlan(PopulationBot bot)
        => Plans ? TradePlan(bot).Append(PlannedWeapon(bot)).Concat(BotPlan.Lessons(Profession(bot), bot.Skill)).Concat(Pairs(bot) ? [bot.Second.Length > 0 ? bot.Second : Shooting] : []) : TradePlan(bot);

    /// <summary>What the persona's own work needs, and the weapon.</summary>
    private IEnumerable<string> TradePlan(PopulationBot bot)
    {
        switch (bot.Persona)
        {
            case "grinder": return ["SKILL_LEECHCRAFT", PlannedWeapon(bot)];
            case "trader": return ["SKILL_SHIPBUILDING", bot.Skill];
            case "gatherer": return [bot.Skill, bot.Craft, .. SideTrade(bot, 3)];
            case "crafter": return [bot.Skill, bot.Craft, .. SideTrade(bot, 3)];
            case "pirate": return [PlannedWeapon(bot)];
            case "adventurer": return [bot.Skill, "SKILL_LEECHCRAFT", PlannedWeapon(bot), .. SideTrade(bot, 4)];
            default: return ["SKILL_LEECHCRAFT", PlannedWeapon(bot), bot.Skill, .. SideTrade(bot, 4)];
        }
    }

    /// <summary>
    /// The weapon a bot fights with, drawn once with its profession (<see cref="BotProfession"/>); a bot from before that
    /// keeps the one of its seed.
    /// </summary>
    public static string PlannedWeapon(PopulationBot bot) => bot.Weapon.Length > 0 ? bot.Weapon : BotProfession.FormerWeapon(bot);

    /// <summary>
    /// A new character holds a weapon of its planned kind from the start, as a player who picks the gun or the axe at the
    /// first skill master does: that skill at level 1 and the cheapest level-1 weapon of it, worn in place of the starter one.
    /// </summary>
    public void Arm(PopulationBot bot, CharacterRecord record, long now)
    {
        if (_settings.ProfessionWeapons)
        {
            BotProfession.Draw(bot, Data.Rules.Vocation);
            BotProfession.KeepPace(bot, record);
        }
        string skill = PlannedWeapon(bot);
        if (_progress.FightSkill(record) == skill) return;
        Weapon? first = _world.Weapons.Where(w => w.Skill == skill && w.Level <= 1).OrderBy(w => w.Price).FirstOrDefault();
        if (first == null) return;
        if (_progress.SkillLevel(record, skill) == 0) _progress.SetSkillLevel(record, skill, 1);
        if (!_progress.AddItem(record, first.Item, 1)) return;
        WearBestCarried(bot, record, now);
    }

    /// <summary>
    /// A second trade, learned once the first plan is done (players pick up more than one): from the bot's seed, one bot in
    /// <paramref name="oneIn"/> of the persona takes up tailoring (by way of planting, Sewing needs Planting 5), the next one
    /// smithing, the next ship building; the rest none. Tailors are the only makers of armour above the shops' starter
    /// clothes, so every world gets some.
    /// </summary>
    private static string[] SideTrade(PopulationBot bot, int oneIn)
        => ((bot.Seed & 0x7fffffff) % (oneIn * 3)) switch
        {
            0 => ["SKILL_PLANTING", "SKILL_SEWING"],
            1 when oneIn <= 3 => ["SKILL_MINING", "SKILL_FOUNDRY"],
            2 when oneIn <= 3 => ["SKILL_LUMBER", "SKILL_SHIPBUILDING"],
            _ => (bot.Seed & 0x7fffffff) % oneIn == 0 ? ["SKILL_PLANTING", "SKILL_SEWING"] : [],
        };

    private SkillLesson? NextLesson(PopulationBot bot, CharacterRecord record)
    {
        // the persona's plan, then the gathering skills that make the next ship rebuild's timber and metal (ShipSkillsWanted)
        foreach (string key in SkillPlan(bot).Concat(ShipSkillsWanted(bot, record)).Where(k => k.Length > 0))
        {
            if (_progress.SkillLevel(record, key) > 0) continue;
            SkillLesson? lesson = _world.Lessons.FirstOrDefault(l => l.Key == key);
            if (lesson == null) continue;
            if (lesson.Requires.Length > 0 && _progress.SkillLevel(record, lesson.Requires) < lesson.RequiredLevel) continue;
            if (lesson.AnyBattleSkill && !new[] { "SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" }.Any(s => _progress.SkillLevel(record, s) >= lesson.RequiredLevel)) continue;
            return lesson;
        }
        return null;
    }

    private static string[] WeaponSkills => BotProfession.Weapons;

    /// <summary>
    /// The weapon skill a bot builds on: the first one of its persona's plan it has learned (grinders take up the falchion,
    /// pirates the gun), else the skill of the weapon it holds, else its best one. A bot that learned a new weapon skill
    /// switches to a weapon of it.
    /// </summary>
    private string MainWeaponSkill(PopulationBot bot, CharacterRecord record)
    {
        // a new bot fights with the weapon it drew, also a trader or crafter, whose plan names none
        if (bot.Weapon.Length > 0 && _progress.SkillLevel(record, bot.Weapon) > 0) return bot.Weapon;
        foreach (string key in SkillPlan(bot))
            if (WeaponSkills.Contains(key) && _progress.SkillLevel(record, key) > 0) return key;
        string worn = _progress.FightSkill(record);
        if (WeaponSkills.Contains(worn)) return worn;
        return WeaponSkills.Where(key => _progress.SkillLevel(record, key) > 0).OrderByDescending(key => _progress.SkillLevel(record, key)).FirstOrDefault() ?? "SKILL_SWORD";
    }

    /// <summary>A piece of gear on offer: a shop article (Lot null) or another seller's auction lot.</summary>
    private sealed record GearOffer(string Item, long Price, double Stat, AuctionLot? Lot);

    /// <summary>Auction lots of wearables other characters put up (crafters sell what they make), cheapest first.</summary>
    private IEnumerable<AuctionLot> GearLots(CharacterRecord record)
        => Market
            ? Systems070Directory.Of(_context).Lots.Where(lot => lot.Amount > 0 && !lot.Seller.Equals(record.Name, StringComparison.OrdinalIgnoreCase)
                                                              && RecordProgress.GearClass(lot.Item) != 0 && lot.Password.Length == 0
                                                              && FoundGoods.BotMayPay(lot.Item, lot.Found, lot.Price)
                                                              && Pricing.BotMayPay(lot.Item, PlainPrice(lot), Ledger.PriceOf(lot.Item)))
            : [];

    /// <summary>A lot's price for one piece as a plain new copy would cost (a bonus copy's price over its value factor): the
    /// premium cap binds the base part; the bonus has its own cap (ItemQuality.MaxBonusMarkup).</summary>
    private long PlainPrice(AuctionLot lot)
        => lot.HasQuality ? (long)Math.Round(lot.Price / Math.Max(0.01, Ledger.QualityFactor(lot.Copy(1)))) : lot.Price;

    /// <summary>A bag copy's stat as worn: the catalogue value plus its crafted bonus.</summary>
    private static int Worn(ItemStack stack, string stat) => ItemCatalog.Number(stack.Name, stat) + (stack.Bonus?.GetValueOrDefault(stat) ?? 0);

    /// <summary>The lot's stat as worn: the catalogue value plus its crafted bonus.</summary>
    private static int LotStat(AuctionLot lot, string stat) => ItemCatalog.Number(lot.Item, stat) + (lot.Bonus?.GetValueOrDefault(stat) ?? 0);

    /// <summary>Takes one exact bag stack out (a bonus copy, not whichever stack of the article comes first).</summary>
    private static void RemoveStack(CharacterRecord record, ItemStack stack)
    {
        if (record.Items == null) return;
        int slot = record.Items.FirstOrDefault(pair => ReferenceEquals(pair.Value, stack)).Key;
        if (slot != 0) record.Items.Remove(slot);
    }

    private bool MayWear(CharacterRecord record, string item)
    {
        // articles of one profession, as ClientSession.MeetsProfession
        if (ItemCatalog.Number(item, "NeedWork") is not 0 and var work && record.WorkRoute != work || _progress.VocationLevel(record) < ItemCatalog.Number(item, "NeedWorkLevel")) return false;
        // one of several skills, as ClientSession.MeetsRequirements
        if (ItemCatalog.Text(item, "NeedAnySkill") is { } any && any.Contains(',') && !any.Split(',').Any(key => _progress.SkillLevel(record, key) >= Math.Max(1, ItemCatalog.Number(item, "NeedAnySkillLevel")))) return false;
        return ItemCatalog.RequiredSkills(item).TrueForAll(need => _progress.SkillLevel(record, need.Skill) >= need.Level);
    }

    private static GearOffer? Pick(List<GearOffer> offers, Random? random)
    {
        if (offers.Count == 0) return null;
        double best = offers.Max(o => o.Stat);
        var top = offers.Where(o => o.Stat == best).ToList();
        return top[(random ?? Random.Shared).Next(top.Count)];
    }

    /// <summary>A better weapon of the bot's main weapon skill, from a shop or the auction house, within 40 % of its silver.</summary>
    private GearOffer? NextWeapon(PopulationBot bot, CharacterRecord record, Random? random = null)
    {
        string skill = HeldWeaponSkill(bot, record);
        int level = _progress.SkillLevel(record, skill);
        double current = AttackToBeat(bot, record, skill);
        long budget = (long)(Purse(bot, record) * 0.4);
        var offers = _world.Weapons.Where(w => w.Skill == skill && w.Level <= level && w.Price <= budget && GearWorth(record, w.Item, null, 1) > current && HandsFit(bot, record, w.Item))
            .Select(w => new GearOffer(w.Item, w.Price, GearWorth(record, w.Item, null, 1), null)).ToList();
        offers.AddRange(DearWeapons(bot, record, skill, Math.Max(current, offers.Select(o => o.Stat).DefaultIfEmpty().Max())));
        offers.AddRange(GearLots(record).Where(lot => RecordProgress.GearClass(lot.Item) == 1 && ItemCatalog.Text(lot.Item, "NeedSkill") == skill
                                                     && MayWear(record, lot.Item) && GearWorth(record, lot.Item, lot.Bonus, 1) > current && lot.Price <= budget && HandsFit(bot, record, lot.Item))
            .Select(lot => new GearOffer(lot.Item, lot.Price, GearWorth(record, lot.Item, lot.Bonus, 1), lot)));
        return Pick(offers, random);
    }

    /// <summary>
    /// Better clothes or a better hat than the bot wears, from a shop or the auction house (what crafters made), among what
    /// its skills allow and cut for its sex, within a quarter of its silver: the best defence it can afford, one of the best
    /// at random (players do not all wear the same coat).
    /// </summary>
    private GearOffer? NextArmour(PopulationBot bot, CharacterRecord record, int gearClass, Random? random = null)
    {
        double current = WornWorth(record, gearClass);
        bool female = CharacterSex.IsFemale(record);
        long budget = (long)(Purse(bot, record) * 0.25);
        var offers = _world.Armours.Where(a => a.GearClass == gearClass && a.Price <= budget && GearWorth(record, a.Item, null, gearClass) > current && ForSex(a.Item, female)
                                               && (a.Skill.Length == 0 || _progress.SkillLevel(record, a.Skill) >= a.Level)
                                               && ProfessionOutfits.Fits(a.Item, record.WorkRoute))
            .Select(a => new GearOffer(a.Item, a.Price, GearWorth(record, a.Item, null, gearClass), null)).ToList();
        offers.AddRange(GearLots(record).Where(lot => RecordProgress.GearClass(lot.Item) == gearClass && ForSex(lot.Item, female) && MayWear(record, lot.Item)
                                                     && GearWorth(record, lot.Item, lot.Bonus, gearClass) > current && lot.Price <= budget)
            .Select(lot => new GearOffer(lot.Item, lot.Price, GearWorth(record, lot.Item, lot.Bonus, gearClass), lot)));
        offers.RemoveAll(offer => KeepsOutfit(record, offer.Item));
        return Pick(offers, random);
    }

    /// <summary>Puts on better gear the bag already holds (what the bot crafted or looted), class by class.</summary>
    private void WearBestCarried(PopulationBot bot, CharacterRecord record, long at)
    {
        if (record.Items == null) return;
        foreach (string used in _progress.UseSlotItems(record)) bot.Note($"used a {Data.NameOf(used)}: {BagSpace.Capacity(record)} bag slots", at);
        bool female = CharacterSex.IsFemale(record);
        string main = HeldWeaponSkill(bot, record);
        foreach (int gearClass in new[] { 1, 2, 3 })
        {
            double current = gearClass == 1 ? AttackToBeat(bot, record, main) : WornWorth(record, gearClass);
            var best = record.Items.Where(pair => pair.Value.Amount > 0 && RecordProgress.GearClass(pair.Value.Name) == gearClass && MayWear(record, pair.Value.Name)
                                                  && (gearClass != 1 || ItemCatalog.Text(pair.Value.Name, "NeedSkill") == main && HandsFit(bot, record, pair.Value.Name))
                                                  && (gearClass == 1 || ForSex(pair.Value.Name, female) && !KeepsOutfit(record, pair.Value.Name))
                                                  && GearWorth(record, pair.Value, gearClass) > current)
                .OrderByDescending(pair => GearWorth(record, pair.Value, gearClass)).FirstOrDefault();
            if (best.Value == null) continue;
            if (ItemQuality.Distinct(best.Value)) RemoveStack(record, best.Value);
            else _progress.RemoveItem(record, best.Value.Name, 1);
            SellOff(record, _progress.Wear(record, best.Value.Name, ItemQuality.Distinct(best.Value) ? best.Value : null));
            bot.Note($"put on {Data.NameOf(best.Value.Name)}", at);
        }
        // a badge a quest or a find gave it, while its cell is empty (bots buy none)
        if (Plans && record.Bags?.GetValueOrDefault(ViewId.Equipped)?.ContainsKey(ClientSession.BadgeSlot) != true
            && record.Items.Values.Where(s => s.Amount > 0 && ItemCatalog.Text(s.Name, "WearProp") == "Badge" && MayWear(record, s.Name) && ForSex(s.Name, female))
                .OrderByDescending(s => Data.PriceOf(s.Name)).FirstOrDefault() is { } badge)
        {
            if (ItemQuality.Distinct(badge)) RemoveStack(record, badge);
            else _progress.RemoveItem(record, badge.Name, 1);
            _progress.Wear(record, badge.Name, ItemQuality.Distinct(badge) ? badge : null);
            bot.Note($"put on {Data.NameOf(badge.Name)}", at);
        }
    }

    /// <summary>Pays for a piece of gear (an auction lot pays its seller) and wears it; what it replaces is sold.</summary>
    private void BuyAndWear(PopulationBot bot, CharacterRecord record, GearOffer offer, long at)
    {
        SellOff(record, _progress.Wear(record, offer.Item, Pay(record, offer, at)));
        bot.GearBought++;
        bot.Note($"bought {Data.NameOf(offer.Item)}{(offer.Lot != null ? " at the auction house" : "")}", at);
    }

    /// <summary>Pays for an offer; the copy with its crafted bonus when it is one.</summary>
    private ItemStack? Pay(CharacterRecord record, GearOffer offer, long at)
    {
        _progress.AddMoney(record, -offer.Price);
        ItemStack? copy = offer.Lot is { HasQuality: true } quality ? quality.Copy(1) : null;
        if (offer.Lot is { } lot)
        {
            Systems070Directory house = Systems070Directory.Of(_context);
            house.Sell(lot, 1, save: false, buyer: record.Name, at: at);
            house.PaySeller(lot, offer.Price, save: false);
        }
        return copy;
    }

    /// <summary>Male / female variants of an outfit share their models; the name says whom the cut is for (ItemSex, the rule
    /// ClientSession.MayWear applies to players).</summary>
    private bool ForSex(string item, bool female) => ItemSex.Fits(ItemCatalog.NeedSex(item) ?? ItemSex.Of(Data.NameOf(item)), female);

    private void SellOff(CharacterRecord record, IEnumerable<string> items)
    {
        foreach (string old in items) _progress.AddMoney(record, Data.SellBackOf(old));
    }

    // ------------------------------------------------------------------ ships: the shipyard's hulls, the flagship rebuilt level by level

    /// <summary>Voyage target of a trip to a yard that rebuilds the flagship's next level.</summary>
    public const string RebuildTrip = "RebuildTrip";

    /// <summary>The flagship (a beginner ship when the record has no fleet yet, as ClientSession.EnsureFleet).</summary>
    private OwnedShip Flagship(CharacterRecord record) => _progress.ActiveShip(record, _context.Settings.World.ShipModel, _world.Yard.Rules.Port);

    private int FlagshipTier(CharacterRecord record) => _world.Yard.Find(Flagship(record).Model)?.Tier ?? 0;

    /// <summary>
    /// A new hull from a shipyard under the players' rule (ClientSession.ShipsSoldHere): only the levels of
    /// FleetRules.SoldTiers are for sale (0.70: the beginner ship alone, so nobody buys his way past it), of the bot's class,
    /// a ship it may command, within half its silver. Bigger ships come from rebuilding (<see cref="NextRebuild"/>).
    /// </summary>
    private ShipDefinition? NextShip(PopulationBot bot, CharacterRecord record)
    {
        int tier = FlagshipTier(record);
        int kind = ShipClass(bot);
        List<int> sold = _world.Yard.Rules.SoldTiers;
        return _world.Ships.Where(s => s.Tier == tier + 1 && (sold.Count == 0 || sold.Contains(s.Tier)) && s.Kind == kind && s.Price <= record.Money * 0.5
                                       && ShipRebuildRules.Refusal(s, key => _progress.SkillLevel(record, key), record.WorkRoute, Data).Length == 0)
            .OrderBy(s => s.Price).FirstOrDefault();
    }

    /// <summary>
    /// The flagship's next rebuild: the ship of the bot's class (ShipClasses: traders merchant ships, sea fighters battle
    /// ships, explorers adventure ships) one level up, as the yard offers it (ShipRebuildRules.Offers: a profession flagship
    /// only to its profession, and that one first), with the level's rebuild step.
    /// </summary>
    private (ShipDefinition Target, RebuildStep Step)? NextRebuild(PopulationBot bot, CharacterRecord record)
    {
        int tier = FlagshipTier(record) + 1;
        if (_world.Yard.FindRebuild(tier) is not { } step) return null;
        int kind = ShipClass(bot);
        // a ship from before the professions' plans goes on in its old class until it is fit for the new one
        if (!bot.Planned && ShipRebuildRules.Attribute(Flagship(record), kind).Level < step.AttributeLevel
            && ShipClasses.ForPersona(bot.Persona, bot.Seed) is var old && ShipRebuildRules.Attribute(Flagship(record), old).Level >= step.AttributeLevel) kind = old;
        ShipDefinition? target = ShipRebuildRules.Offers(_world.Yard, tier, record.WorkRoute).Where(s => s.Kind == kind)
            .OrderByDescending(s => s.Profession).ThenBy(s => s.Model).FirstOrDefault();
        return target == null ? null : (target, step);
    }

    /// <summary>What only skills and time at sea give (ClientSession.RebuildShip's first checks): the captain may command the
    /// target (Voyage, Eloquence or Sea Battle, profession) and the flagship's attribute of the target's class has the step's level.</summary>
    private bool QualifiedFor(CharacterRecord record, ShipDefinition target, RebuildStep step)
        => ShipRebuildRules.Refusal(target, key => _progress.SkillLevel(record, key), record.WorkRoute, Data).Length == 0
           && DiscoveryData.CanRefitRaider(target, record.Discoveries)
           && ShipRebuildRules.Attribute(Flagship(record), target.Kind).Level >= step.AttributeLevel;

    private List<KeyValuePair<string, int>> RebuildMaterials(ShipDefinition target, RebuildStep step)
        => ShipRebuildRules.Materials(_world.Yard.Rules, Data, step, target.Tier);

    /// <summary>The materials of the flagship's next rebuild once the captain qualifies for it (timber, metal, mast, helm):
    /// kept in the bag or the warehouse, never sold or listed. Before that they are sold like any article, so the
    /// gatherers' timber and ore reach the captains who are ready.</summary>
    private HashSet<string> ShipMaterialsKept(PopulationBot bot, CharacterRecord record)
    {
        if (NextRebuild(bot, record) is not { } next || !QualifiedFor(record, next.Target, next.Step)) return [];
        HashSet<string> kept = RebuildMaterials(next.Target, next.Step).Select(pair => pair.Key).ToHashSet();
        // and the raw ore and logs a captain who gathers for it processes himself (any level of the skill: he trains on)
        HashSet<string> missing = ShipMaterialsMissing(record);
        kept.UnionWith(_world.Recipes.Where(r => missing.Contains(r.Name) && GatherSkills.Contains(r.Category) && _progress.SkillLevel(record, r.Category) > 0)
            .SelectMany(r => r.Ingredients).Select(i => i.Name));
        return kept;
    }

    /// <summary>The ship materials and their raw ore and logs (ShipMaterialsKept) that an unload stored in the warehouse come
    /// back into the bag, to be processed and built into the ship: as much as leaves it short of the heavy line and of a full
    /// bag. (All of it at once overloaded him again, and he went back to the warehouse every ten minutes.)</summary>
    private void FetchShipMaterials(PopulationBot bot, CharacterRecord record)
    {
        if (record.Warehouse is not { Count: > 0 } warehouse) return;
        HashSet<string> kept = ShipMaterialsKept(bot, record);
        if (kept.Count == 0) return;
        foreach ((int slot, ItemStack stack) in warehouse.Where(pair => kept.Contains(pair.Value.Name)).ToList())
        {
            if (_progress.FreeSlots(record) <= CrowdedSlots + 1 && _progress.Count(record, stack.Name) == 0) continue;
            float unit = ItemCatalog.Weight(stack.Name), room = _progress.LoadMax(record) * HeavyShare - _progress.Load(record) - 1;
            int amount = unit <= 0 ? stack.Amount : Math.Min(stack.Amount, (int)(room / unit));
            if (amount <= 0 || !_progress.AddItem(record, stack.Name, amount)) continue;
            if ((stack.Amount -= amount) <= 0) warehouse.Remove(slot);
        }
    }

    /// <summary>In the bag or stored in the warehouse (FetchShipMaterials brings it back for the rebuild).</summary>
    private int Held(CharacterRecord record, string item)
        => _progress.Count(record, item) + (record.Warehouse?.Values.Where(stack => stack.Name == item).Sum(stack => stack.Amount) ?? 0);

    /// <summary>Takes <paramref name="count"/> from the bag, the rest from the warehouse (the yard is in port, as is the
    /// warehouse keeper).</summary>
    private void TakeHeld(CharacterRecord record, string item, int count)
    {
        int fromBag = Math.Min(count, _progress.Count(record, item));
        if (fromBag > 0) _progress.RemoveItem(record, item, fromBag);
        count -= fromBag;
        if (count <= 0 || record.Warehouse == null) return;
        foreach ((int slot, ItemStack stack) in record.Warehouse.Where(pair => pair.Value.Name == item).ToList())
        {
            int take = Math.Min(count, stack.Amount);
            stack.Amount -= take;
            count -= take;
            if (stack.Amount <= 0) record.Warehouse.Remove(slot);
            if (count <= 0) break;
        }
    }

    /// <summary>Extra Gather weight (on top of the persona's) of a captain gathering his own ship timber and metal [server choice].</summary>
    private const double ShipGatherWeight = 1.5;

    /// <summary>
    /// The gathering skills (Lumber: logs sawn into timber; Mining: ore smelted into metal, the 0.70 recipes of those skills)
    /// a captain takes up and trains to make his next rebuild's timber and metal himself, rather than buy them: the rebuild is
    /// otherwise within reach (skills, the class's ship attribute), the materials cannot be had now (no shop, no lots) or cost
    /// more silver than he has, and he is one who would rather work for them (gatherers and crafters always, two in three
    /// of the others, by seed: some prefer to save and wait for the market) [server choice]. Buying wins whenever the silver
    /// covers it (the errand buys at once). The skill levels the materials need (Level 2 Timber: Lumber 11 and level 2 logs;
    /// Pure Iron: Mining 11 and Iron Ore, level 2, dug from Ore Study 2, Mining 7) come with the gathering itself, so it takes days, not hours.
    /// </summary>
    private HashSet<string> ShipSkillsWanted(PopulationBot bot, CharacterRecord record)
    {
        if (NextRebuild(bot, record) is not { } next || !QualifiedFor(record, next.Target, next.Step)) return [];
        bool willing = bot.Persona is "gatherer" or "crafter" || (bot.Seed & 0x7fffffff) % 3 != 0;
        if (!willing) return [];
        List<KeyValuePair<string, int>> materials = RebuildMaterials(next.Target, next.Step);
        if (BuyShipMaterials(record, materials, buy: false) is { } cost && record.Money >= next.Step.Silver + cost) return [];
        HashSet<string> missing = materials.Where(pair => Held(record, pair.Key) < pair.Value).Select(pair => pair.Key).ToHashSet();
        return _world.Recipes.Where(r => missing.Contains(r.Name) && GatherSkills.Contains(r.Category)).Select(r => r.Category).ToHashSet();
    }

    /// <summary>
    /// Diagnostics (GM console, reports): the flagship and what its next rebuild still waits for - skills, the class's
    /// attribute, silver, materials no shop or lot offers, the port.
    /// </summary>
    public string ShipOutlook(PopulationBot bot, CharacterRecord record)
    {
        OwnedShip owned = Flagship(record);
        ShipDefinition? type = _world.Yard.Find(owned.Model);
        string now = $"{type?.Label ?? owned.Model.ToString()} (level {type?.Tier ?? 0}; structure {owned.LevelLoad}, maneuverability {owned.LevelMove}, military {owned.LevelFight})";
        if (NextRebuild(bot, record) is not { } next) return now + ": no further rebuild of its class";
        (ShipDefinition target, RebuildStep step) = next;
        var waits = new List<string>();
        string refusal = ShipRebuildRules.Refusal(target, key => _progress.SkillLevel(record, key), record.WorkRoute, Data);
        if (refusal.Length > 0) waits.Add(refusal);
        (int attribute, string name) = ShipRebuildRules.Attribute(owned, target.Kind);
        if (attribute < step.AttributeLevel) waits.Add($"{name} {attribute}/{step.AttributeLevel}");
        List<KeyValuePair<string, int>> materials = RebuildMaterials(target, step);
        long? cost = BuyShipMaterials(record, materials, buy: false);
        if (cost == null)
            waits.Add("materials: " + string.Join(", ", materials.Where(m => Held(record, m.Key) < m.Value && ShopPrice(m.Key) == 0)
                .Select(m => $"{m.Value - Held(record, m.Key)} x {Data.NameOf(m.Key)}")));
        else if (record.Money < step.Silver + cost) waits.Add($"silver {record.Money}/{step.Silver + cost}");
        return $"{now} -> {target.Label}: {(waits.Count == 0 ? "ready (" + string.Join("/", step.Cities) + ")" : string.Join("; ", waits))}";
    }

    /// <summary>The next rebuild's materials the bag still lacks (crafters and processors make these first).</summary>
    private HashSet<string> ShipMaterialsMissing(CharacterRecord record)
    {
        int tier = FlagshipTier(record) + 1;
        return _world.Yard.FindRebuild(tier) is { } step
            ? ShipRebuildRules.Materials(_world.Yard.Rules, Data, step, tier).Where(pair => Held(record, pair.Key) < pair.Value).Select(pair => pair.Key).ToHashSet()
            : [];
    }

    /// <summary>How many of an article the next rebuild still lacks (0 when it has them or no rebuild is next).</summary>
    private int ShipMaterialShort(CharacterRecord record, string item)
    {
        int tier = FlagshipTier(record) + 1;
        if (_world.Yard.FindRebuild(tier) is not { } step) return 0;
        int need = ShipRebuildRules.Materials(_world.Yard.Rules, Data, step, tier).Where(pair => pair.Key == item).Sum(pair => pair.Value);
        return Math.Max(0, need - Held(record, item));
    }

    /// <summary>Ingredients of the recipes that make what the next rebuild still lacks, among the recipes the bot's skills
    /// allow (a miner's ore for pure iron, a lumberjack's logs for timber).</summary>
    private HashSet<string> ShipMaterialInputs(CharacterRecord record)
    {
        HashSet<string> missing = ShipMaterialsMissing(record);
        return missing.Count == 0
            ? []
            : _world.Recipes.Where(r => missing.Contains(r.Name) && _progress.SkillLevel(record, r.Category) >= Math.Max(1, r.SkillLevel))
                .SelectMany(r => r.Ingredients).Select(i => i.Name).ToHashSet();
    }

    /// <summary>
    /// Silver set aside for a rebuild the captain qualifies for: the yard's fee and the materials still to buy. Gear waits
    /// while a ship is saved up for (the slow game); lessons do not (they are what a captain needs to command her).
    /// </summary>
    private long ShipReserve(PopulationBot bot, CharacterRecord record)
    {
        if (NextRebuild(bot, record) is not { } next || !QualifiedFor(record, next.Target, next.Step)) return 0;
        return next.Step.Silver + (BuyShipMaterials(record, RebuildMaterials(next.Target, next.Step), buy: false) ?? 0);
    }

    /// <summary>Silver a bot spends on gear: what is not set aside for its ship.</summary>
    private long Purse(PopulationBot bot, CharacterRecord record) => Math.Max(0, record.Money - ShipReserve(bot, record));

    /// <summary>
    /// The price a player pays at a shop for a rebuild material: the shipyard's supply list (FleetRules supplies: timber and
    /// metal of level 1, at the smith's BBO price) or an NPC shop's shelf (GameData.ShopPriceOf), the cheapest; 0 = no shop
    /// sells it. Masts and helms are Ship Building products no shop sells (ClientSession.ShipPartsSoldHere).
    /// </summary>
    private int ShopPrice(string item)
    {
        int best = 0;
        void Offer(int price)
        {
            if (price > 0 && (best == 0 || price < best)) best = price;
        }
        if (_world.Yard.FindSupply(item) is { } supply) Offer(supply.Price);
        if (_world.ShopItems.Contains(item)) Offer(Data.ShopPriceOf(item));
        return best;
    }

    /// <summary>
    /// What the missing materials of a rebuild cost (null = some cannot be had now): other sellers' auction lots cheaper than
    /// the shop first, cheapest first (the gatherers undercut the smith's and the yard's BBO price of timber and metal by far,
    /// docs/market-prices.md section 8), then the shop at the shop price; what the bot gathered, processed
    /// or crafted itself is in the bag already. Quiet runs (ephemeral head starts may not touch the auction house) buy from
    /// "other players" at 130 % of the base price, the middle of the population's own asking range at the auction house
    /// (ListAtAuction: 110-150 %) [server choice], when that is cheaper than the shop. With <paramref name="buy"/> the lots'
    /// sellers are paid, the silver is taken and the articles bought are counted in <paramref name="bought"/>: they go
    /// straight into the rebuild at the yard (RebuildErrand), not through the bag, so a full bag does not stop the rebuild.
    /// </summary>
    private long? BuyShipMaterials(CharacterRecord record, List<KeyValuePair<string, int>> materials, bool buy, Dictionary<string, int>? bought = null)
    {
        var purchases = new List<(string Item, int Amount, long Cost, AuctionLot? Lot)>();
        foreach ((string item, int count) in materials)
        {
            int missing = Math.Max(0, count - Held(record, item));
            if (missing == 0) continue;
            int shop = ShopPrice(item);
            foreach (AuctionLot lot in LotsOf(record, item))
            {
                if (shop > 0 && lot.Price >= shop) break; // the lots are cheapest first: the shop is no dearer from here on
                int take = Math.Min(missing, lot.Amount);
                if (take <= 0) continue;
                purchases.Add((item, take, lot.Price * take, lot));
                missing -= take;
                if (missing == 0) break;
            }
            long others = (long)Data.PriceOf(item) * 13 / 10;
            if (missing > 0 && Quiet && others > 0 && (shop == 0 || others < shop))
            {
                purchases.Add((item, missing, others * missing, null));
                missing = 0;
            }
            if (missing > 0 && shop > 0)
            {
                purchases.Add((item, missing, (long)shop * missing, null));
                missing = 0;
            }
            if (missing > 0) return null;
        }
        long total = purchases.Sum(p => p.Cost);
        if (!buy) return total;
        if (total > record.Money) return null;
        Systems070Directory house = Systems070Directory.Of(_context);
        foreach ((string item, int amount, long cost, AuctionLot? lot) in purchases)
        {
            if (bought != null) bought[item] = bought.GetValueOrDefault(item) + amount;
            else if (!_progress.AddItem(record, item, amount)) return null;
            _progress.AddMoney(record, -cost);
            if (lot == null) continue;
            house.Sell(lot, amount, save: false, buyer: record.Name);
            house.PaySeller(lot, cost, save: false);
        }
        return total;
    }

    /// <summary>A rebuild the bot can pay for now (its fee and every material to be had), wherever it is.</summary>
    private bool RebuildReady(PopulationBot bot, CharacterRecord record)
        => NextRebuild(bot, record) is { } next && QualifiedFor(record, next.Target, next.Step)
           && BuyShipMaterials(record, RebuildMaterials(next.Target, next.Step), buy: false) is { } cost && record.Money >= next.Step.Silver + cost;

    /// <summary>
    /// The flagship rebuilt one level under the rules of ClientSession.RebuildShip (ShipRebuildRules): the attribute of the
    /// target's class at the step's level, Voyage and the second skill, the yard's silver, the timber, metal, mast and helm,
    /// at a yard that rebuilds that level. Short of silver or of materials to be had: nothing (the bot saves, gathers and
    /// crafts on). Ready in a port that cannot do it: returns the voyage to the nearest one that can; the bot rebuilds there.
    /// The rebuilt ship keeps her name, attribute levels and experience, takes plain sail cloth and is fully repaired.
    /// </summary>
    private PopulationActivity? RebuildErrand(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        if (NextRebuild(bot, record) is not { } next || !QualifiedFor(record, next.Target, next.Step)) return null;
        (ShipDefinition target, RebuildStep step) = next;
        List<KeyValuePair<string, int>> materials = RebuildMaterials(target, step);
        if (BuyShipMaterials(record, materials, buy: false) is not { } cost || record.Money < step.Silver + cost) return null;
        FleetRules rules = _world.Yard.Rules;
        string place = _world.Gameplay.ShipyardOf(record.Scene)?.Place ?? "";
        if (!ShipRebuildRules.YardRebuilds(rules, step, place)) return RebuildVoyage(bot, record, step, target, at, random);
        // what is bought here goes into the ship at once (a captain with a full bag still rebuilds: in the 30-day run of
        // 2026-12-17 every captain "ready" at the end had a full bag and sailed to the yard again and again)
        var bought = new Dictionary<string, int>(StringComparer.Ordinal);
        if (BuyShipMaterials(record, materials, buy: true, bought) == null) return null;
        if (materials.Any(pair => Held(record, pair.Key) + bought.GetValueOrDefault(pair.Key) < pair.Value) || record.Money < step.Silver) return null;
        foreach ((string item, int count) in materials) TakeHeld(record, item, Math.Max(0, count - bought.GetValueOrDefault(item)));
        _progress.AddMoney(record, -step.Silver);
        OwnedShip owned = Flagship(record);
        string was = _world.Yard.Find(owned.Model)?.Label ?? "ship";
        owned.Model = target.Model;
        ShipParts.Clear(owned);
        owned.SailCloth = rules.SailClothOf(target);
        owned.Hull = -1;
        owned.Sail = -1;
        record.SailCloth = rules.SailClothOf(target);
        record.ShipHull = -1;
        record.ShipSail = -1;
        bot.ShipsRebuilt++;
        AchievementMeasures.Count(record, "rebuild");
        bot.Note($"rebuilt the {was} into a {target.Label} (level {target.Tier}) in {place} for {step.Silver} silver", at);
        return null;
    }

    /// <summary>Share (percent) of the visits at which a captain buys a mast or helm he lacks, and of his silver he pays for one at most
    /// [estimate].</summary>
    private const int PartBuyPercent = 25;
    private const int PartPursePercent = 5;

    private IEnumerable<(string Part, string Item)> PartsWanted(CharacterRecord record)
        => new[] { ShipParts.Mast, ShipParts.Helm }.Where(part => ShipParts.Fitted(Flagship(record), part) == 0)
            .Select(part => (part, ShipParts.KeyFor(Data, part, FlagshipTier(record)) ?? "")).Where(wanted => wanted.Item2.Length > 0);

    /// <summary>
    /// The shipwright fits a mast and a helm of the flagship's level as he does for a player (Data/ShipParts.cs): what the captain
    /// holds at once, now and then one from the auction house. Free, in a port with a shipyard, gone at the next rebuild.
    /// </summary>
    private void FitShipParts(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        if (_world.Gameplay.ShipyardOf(record.Scene) == null) return;
        foreach ((string part, string item) in PartsWanted(record).ToList())
        {
            if (Held(record, item) == 0)
            {
                List<KeyValuePair<string, int>> one = [new(item, 1)];
                if (random.Next(100) >= PartBuyPercent || BuyShipMaterials(record, one, buy: false) is not { } cost || cost > record.Money * PartPursePercent / 100) continue;
                if (BuyShipMaterials(record, one, buy: true, new Dictionary<string, int>(StringComparer.Ordinal)) == null) continue;
            }
            else TakeHeld(record, item, 1);
            OwnedShip ship = Flagship(record);
            ShipDefinition? type = _world.Yard.Find(ship.Model);
            int before = type == null ? 0 : SailMaxOf(ship, type);
            ShipParts.Fit(ship, part, ShipParts.LevelFor(FlagshipTier(record)));
            if (type != null) record.ShipSail = ShipParts.SameShare(record.ShipSail, before, SailMaxOf(ship, type));
            bot.Note($"had a {Data.NameOf(item)} fitted", at);
        }
    }

    /// <summary>
    /// A voyage to the nearest market port whose shipyard rebuilds the step's level (by the world-map distance), ending in an
    /// errand there; null when no such port is known.
    /// </summary>
    private PopulationActivity? RebuildVoyage(PopulationBot bot, CharacterRecord record, RebuildStep step, ShipDefinition target, long at, Random random)
    {
        FleetRules rules = _world.Yard.Rules;
        TradePort? from = _world.PortNear(record.Scene);
        if (from == null) return null;
        TradePort? to = _world.Gameplay.Shipyards.Where(yard => ShipRebuildRules.YardRebuilds(rules, step, yard.Place))
            .SelectMany(yard => _world.Ports.Where(port => _world.Gameplay.ShipyardOf(port.Scene) == yard))
            .OrderBy(port => _world.Distance(from, port)).ThenBy(port => port.Scene).FirstOrDefault();
        if (to == null) return null;
        if (to == from)
        {
            // the yard is in this port's town: walk over (unless the bot already stands in that town)
            if (_world.Gameplay.SamePort(record.Scene, to.Scene)) return null;
            return Place(Errand, (to.Scene, to.X + random.Next(-3, 4), 0, to.Z + random.Next(-3, 4)), at, at + random.Next(120, 300));
        }
        PopulationActivity voyage = Sail(record, from, to, at);
        voyage.Target = RebuildTrip;
        record.LastPort = from.Scene;
        bot.Voyages++;
        bot.Note($"sails for {to.Market.Place} to rebuild into a {target.Label}", at);
        return voyage;
    }

    private bool ErrandDue(PopulationBot bot, CharacterRecord record)
    {
        if (record.Bank > 0 || record.Parcels.Count > 0) return true;
        if (_settings.AnswerMail && !Quiet && record.Letters.Any(l => !l.Delivered)) return true;
        if (NextLesson(bot, record) is { } lesson && lesson.Price <= record.Money * 0.6) return true;
        if (NextWeapon(bot, record) != null || NextShip(bot, record) != null || RebuildReady(bot, record)) return true;
        if (NextOutfit(bot, record, 2) != null || NextOutfit(bot, record, 3) != null) return true;
        if (NextArmour(bot, record, 2) != null || NextArmour(bot, record, 3) != null) return true;
        if (_world.Gameplay.ShipyardOf(record.Scene) != null && PartsWanted(record).Any(wanted => Held(record, wanted.Item) > 0)) return true;
        if (Promotable(record) != null) return true;
        NobilityRules nobility = Data.Rules.Nobility;
        if (record.Rank < nobility.MaxRank && record.Reputation >= nobility.Reputation(record.Rank + 1) && record.Money >= nobility.Fee(record.Rank + 1) * 1.5
            && CourtFor(record) != null) return true;
        return _settings.Guilds && !Quiet && record.Guild.Length == 0 && _progress.TotalLevel(record) >= 25;
    }

    /// <summary>The nation of a scene (ClientSession.NationOfScene).</summary>
    private string NationOf(int scene) => Nations.OfScene(_world.Gameplay, _traffic ??= SeaContent.Load(_context.Settings).Traffic, Data.Rules.Nobility, scene);

    private SeaTrafficRules? _traffic;

    /// <summary>A court that would grant this record its next title on amity: the one whose nation it likes most.</summary>
    private NobleCourt? CourtFor(CharacterRecord record)
    {
        NobilityRules nobility = Data.Rules.Nobility;
        Nations.EnsureStart(record, nobility);
        int need = nobility.RequireAmity ? nobility.Amity(record.Rank + 1) : int.MinValue;
        return Data.Courts.Values.Where(court => Nations.Of(record, court.Nation) >= need)
            .OrderByDescending(court => Nations.Of(record, court.Nation)).ThenBy(court => court.Nation == Nations.NationOf(record, nobility) ? 0 : 1).FirstOrDefault();
    }

    private string? Promotable(CharacterRecord record)
    {
        if (record.AdvancedSkills.Count >= Skills.PromotedSkillLimit) return null;
        int fee = record.AdvancedSkills.Count >= Skills.FreePromotions ? Skills.PaidPromotionFee : Skills.PromotionFee;
        if (fee > record.Money) return null;
        return _progress.SkillKeys(record).FirstOrDefault(key => !record.AdvancedSkills.Contains(key) && _progress.SkillLevel(record, key) >= Skills.PhaseOneCap);
    }

    private PopulationActivity? RunErrand(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        if (record.Bank > 0)
        {
            _progress.AddMoney(record, record.Bank);
            record.Bank = 0;
        }
        foreach (ParcelEntry parcel in record.Parcels.ToList())
            if (_progress.AddItem(record, parcel.Item.Name, Math.Max(1, parcel.Item.Amount), parcel.Item.Found)) record.Parcels.Remove(parcel);
        if (Plans) BotProfession.Adopt(bot, record, _progress.FightSkill(record), _progress.SkillLevel(record, _progress.FightSkill(record)), Data.Rules.Vocation);
        if (NextLesson(bot, record) is { } lesson && lesson.Price <= record.Money * 0.6)
        {
            _progress.AddMoney(record, -lesson.Price);
            _progress.Learn(record, lesson.Key);
            bot.LessonsTaken++;
            bot.Note($"learned {lesson.Key}", at);
        }
        if (Promotable(record) is { } promoted)
        {
            int fee = record.AdvancedSkills.Count >= Skills.FreePromotions ? Skills.PaidPromotionFee : Skills.PromotionFee;
            _progress.AddMoney(record, -fee);
            record.AdvancedSkills.Add(promoted);
            bot.Note($"opened the second phase of {promoted}", at);
        }
        ChooseTraining(bot, record, random);
        LearnStunts(record);
        StockPotions(record);
        WearBestCarried(bot, record, at);
        // the ship first: a hull a shipyard sells, else the flagship rebuilt (or the voyage to a yard that can); gear is
        // bought with what is not set aside for the ship
        if (NextShip(bot, record) is { } ship)
        {
            _progress.AddMoney(record, -ship.Price);
            RecordProgress.AddFlagship(record, new OwnedShip { Model = ship.Model, Port = _world.Yard.Rules.Port }, Math.Min(_world.Yard.Rules.BotFleetMax, _world.Yard.Rules.FleetMax));
            bot.ShipsBought++;
            bot.Note($"bought a ship of level {ship.Tier}", at);
        }
        FetchShipMaterials(bot, record);
        PopulationActivity? trip = RebuildErrand(bot, record, at, random);
        if (trip == null) FitShipParts(bot, record, at, random);
        if (NextWeapon(bot, record, random) is { } weapon) BuyAndWear(bot, record, weapon, at);
        EquipOffHand(bot, record, at, random);
        foreach (int gearClass in new[] { 2, 3 })
            if ((NextOutfit(bot, record, gearClass) ?? NextArmour(bot, record, gearClass, random)) is { } armour) BuyAndWear(bot, record, armour, at);
        NobilityRules nobility = Data.Rules.Nobility;
        int next = record.Rank + 1;
        if (next <= nobility.MaxRank && record.Reputation >= nobility.Reputation(next) && record.Money >= nobility.Fee(next) * 1.5
            && CourtFor(record) is { } court)
        {
            // at a ruler whose nation likes the bot enough, as a player applies (ClientSession.ApplyForNobility)
            string title = nobility.Title(next, nobility.Ladder(court.Nation));
            _progress.AddMoney(record, -nobility.Fee(next));
            record.Rank = next;
            if (!record.Titles.Contains(title)) record.Titles.Add(title);
            bot.Note($"became a {title} at the court of {court.Name} in {court.City}", at);
        }
        // 0.70 development route (SelectWork): chosen once the character has found its feet, by persona [server choice].
        if (record.WorkRoute == 0 && _progress.TotalLevel(record) >= (Plans ? BotProfession.RouteFrom(bot) : BotProfession.RouteLevel) && _v070)
        {
            record.WorkRoute = Profession(bot);
            bot.Note($"follows the {ClientSession.WorkRoutes[record.WorkRoute]} route", at);
        }
        if (Plans && BotPlan.Spend(record, Data.Research070.Profession(record.WorkRoute), _progress.VocationLevel(record), MainWeaponSkill(bot, record), key => _progress.SkillLevel(record, key), PairReady(bot, record) && bot.Second == Shooting) is { Count: > 0 } raised)
            bot.Note($"spent profession points on {string.Join(", ", raised)}", at);
        if (_settings.Guilds && !Quiet) GuildErrand(bot, record, at, random);
        if (_settings.AnswerMail && !Quiet) AnswerLetters(bot, record, at);
        return trip;
    }

    /// <summary>
    /// Special skills as a player buys them from the Skill Tutor (ClientSession.LearnUniqueSkill's rules: a stunt point per
    /// level of its skill, stunt level L at skill 6L - 5, the termination at 40 and level 1 only, the late crafting stunts at
    /// 60, 300 silver x the next level), one level per stunt at each visit and only with twice the price in the purse (slow
    /// game). Order: the weapon's strike, its stance, the termination, then the passive; Sea Battle's Ramming / Grappling and
    /// gun passive, Navigation's Full Speed and Alert, Shipbuilding's Combat repairing, Foundry's Hammer, bare-hand passives.
    /// </summary>
    private void LearnStunts(CharacterRecord record)
    {
        string fight = _progress.FightSkill(record);
        if (fight != "SKILL_HAND")
        {
            string weapon = fight["SKILL_".Length..];
            RaiseStunts(record, fight, [$"US_{weapon}1", $"US_{weapon}3", $"US_{weapon}4", $"US_{weapon}2"]);
            // Shooting's work with the off-hand pistol; the termination asks to stand still and is left out
            string second = OffHandStat(record) > 0 ? OffHandSkill(record) : "";
            if (second == Shooting) RaiseStunts(record, Shooting, ["US_SHOT3", "US_SHOT1", "US_SHOT2"]);
            else if (second.Length > 0 && second != fight)
            {
                string blade = second["SKILL_".Length..];
                RaiseStunts(record, second, [$"US_{blade}1", $"US_{blade}4", $"US_{blade}2"]);
            }
        }
        RaiseStunts(record, "SKILL_HAND", ["US_HAND2", "US_HAND3"]);
        RaiseStunts(record, "SKILL_SEABATTLE", ["US_CANNON", "US_BUMP", "US_HOOK"]);
        RaiseStunts(record, "SKILL_NAVIGATE", ["US_SPEEDUP", "US_ATTACK"]);
        // Eloquence's points: Purchasing first (the goods levels a trader sells, TradeRules.MayPurchase), then Negotiation
        RaiseStunts(record, "SKILL_SPEECHCRAFT", ["US_TRADE", "US_NEGOTIATE"]);
        RaiseStunts(record, "SKILL_SHIPBUILDING", ["US_SHIPBUILDING3"]);
        RaiseStunts(record, "SKILL_FOUNDRY", ["US_FOUNDRY4"]);
        // Botany Study opens the seed levels (a level-L seed needs Botany Study L, docs/systems-070.md Planting)
        RaiseStunts(record, "SKILL_PLANTING", ["US_PLANTING2"]);
        // Ore Study / Lumber Study open the ore and log levels the same way (ClientSession.ProfessionStunts)
        RaiseStunts(record, "SKILL_MINING", ["US_MINING2"]);
        RaiseStunts(record, "SKILL_LUMBER", ["US_LUMBER2"]);
        if (_progress.SkillLevel(record, "SKILL_LEECHCRAFT") > 0 && record.UniqueSkills.All(e => e.Key != "US_HEAL"))
            record.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HEAL", Level = 1 });
    }

    /// <summary>HP potions a fighter carries into its hunts, and SP potions once it uses special skills (docs/bots.md
    /// "Special skills": the full tier's bots drink them; the abstract tier only carries them) [server choice].</summary>
    public const int HpPotionsCarried = 5, SpPotionsCarried = 2;

    /// <summary>Buys potions up to the carried numbers from what the shops sell, the best kind that costs at most a twentieth
    /// of the purse for the lot (lasting ones: the instant kinds are for emergencies and dear).</summary>
    private void StockPotions(CharacterRecord record)
    {
        string fight = _progress.FightSkill(record);
        if (_progress.SkillLevel(record, fight) < 10) return;
        Buy(g => g.Heal > 0 && !g.Instant, g => g.Heal, HpPotionsCarried);
        if (fight != "SKILL_HAND" && record.UniqueSkills.Any(e => ClientSession.StuntSkill(e.Key) == fight))
            Buy(g => g.Sp > 0, g => g.Sp, SpPotionsCarried);

        void Buy(Func<GoodsDefinition, bool> kind, Func<GoodsDefinition, int> worth, int carried)
        {
            int have = record.Items?.Values.Where(s => Data.Items.Goods.TryGetValue(s.Name, out GoodsDefinition? g) && kind(g)).Sum(s => s.Amount) ?? 0;
            int need = carried - have;
            if (need <= 0) return;
            KeyValuePair<string, GoodsDefinition> pick = Data.Items.Goods
                .Where(g => kind(g.Value) && g.Value.Price > 0 && _world.ShopItems.Contains(g.Key) && (long)g.Value.Price * need * 20 <= record.Money)
                .OrderByDescending(g => worth(g.Value)).FirstOrDefault();
            if (pick.Key == null || !_progress.AddItem(record, pick.Key, need)) return;
            _progress.AddMoney(record, -(long)pick.Value.Price * need);
        }
    }

    private void RaiseStunts(CharacterRecord record, string skill, string[] keys)
    {
        int level = _progress.SkillLevel(record, skill);
        if (level <= 0) return;
        foreach (string key in keys)
        {
            if (ClientSession.StuntSkill(key) != skill) continue;
            int spent = record.UniqueSkills.Where(e => ClientSession.StuntSkill(e.Key) == skill).Sum(e => e.Level);
            if (Skills.StuntPoints(level) - spent <= 0) return;
            UniqueSkillEntry? entry = record.UniqueSkills.FirstOrDefault(e => e.Key == key);
            int next = (entry?.Level ?? 0) + 1;
            if (next > ClientSession.StuntLevelCap(Skills, key) || level < ClientSession.StuntSkillNeeded(Skills, key, next)) continue;
            long price = Skills.StuntPrice(next);
            if (record.Money < price * 2) return;
            _progress.AddMoney(record, -price);
            if (entry == null) record.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = 1 });
            else entry.Level++;
        }
    }

    /// <summary>A bot guild's tenet and symbol (GUILD-01): one of the tenets, one of the 0.70 emblems 0-30.</summary>
    public static (string Tenet, int Flag) BotGuildLook(Random random) => (GuildTenets[random.Next(GuildTenets.Length)], random.Next(BotGuildFlags));

    private void GuildErrand(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        if (record.Guild.Length > 0)
        {
            Guild? own = GuildDirectory.Find(_context, record.Guild);
            if (own?.Member(record.Name) == null) { record.Guild = ""; return; } // disbanded, or dismissed while it was away
            // guilds bots founded before GUILD-01 kept the generic tenet and no symbol: give them both once
            if (own.Members.FirstOrDefault(m => m.Duty == GuildDuty.Leader)?.Name == record.Name && own.Tenet.EndsWith(". All sailors welcome.", StringComparison.Ordinal))
            {
                (own.Tenet, own.Flag) = BotGuildLook(random);
                GuildDirectory.SaveAll();
            }
            int gift = (int)Math.Min(5000, record.Money / 100);
            if (gift >= 100)
            {
                _progress.AddMoney(record, -gift);
                GuildDirectory.AddFund(own, gift);
                if (own.Member(record.Name) is { } member)
                {
                    member.Contribution += gift / Math.Max(1, _context.Data.Rules.Guild.SilverPerContribution);
                    member.SkillLevel = _progress.TotalLevel(record);
                }
                GuildDirectory.SaveAll();
            }
            // a gatherer or smelter hands in a commercialization task now and then (GuildProgress): level n of its best
            // mining / timber-felling skill tier, n commercialization and 50 n contribution [server: rate]
            int gathering = Math.Max(_progress.SkillLevel(record, "SKILL_MINING"), _progress.SkillLevel(record, "SKILL_LUMBER"));
            if (gathering > 0 && random.NextDouble() < 0.25)
            {
                int level = Math.Clamp(gathering / 10 + 1, 1, 10);
                GuildProgress.AddCommerce(_context, own, level);
                if (own.Member(record.Name) is { } worker) worker.Contribution += level * _context.Data.Rules.Guild.TaskContributionPerLevel;
                GuildDirectory.SaveAll();
            }
            return;
        }
        if (_progress.TotalLevel(record) < 25) return;
        IReadOnlyList<Guild> guilds = GuildDirectory.All(_context);
        bool founder = bot.Persona is "socialite" or "adventurer" or "trader";
        int botGuilds = guilds.Count(g => g.Members.Count > 0 && g.Members.All(m => m.Name == record.Name || IsPopulation?.Invoke(m.Name) == true));
        if (founder && record.Money >= GuildDirectory.CreationFee * 1.5 && botGuilds < Math.Max(1, _settings.Size / 20) && random.NextDouble() < 0.5)
        {
            string? name = GuildNames.OrderBy(_ => random.Next()).FirstOrDefault(n => GuildDirectory.Find(_context, n) == null);
            if (name != null)
            {
                _progress.AddMoney(record, -GuildDirectory.CreationFee);
                Guild? founded = GuildDirectory.Found(_context, name, new GuildMember { Name = record.Name, Duty = GuildDuty.Leader, Contribution = GuildDirectory.FounderContribution, Photo = record.Face, SkillLevel = _progress.TotalLevel(record) },
                    BotGuildLook(random).Tenet, GuildDirectory.CreationFee);
                // a symbol of the 0.70 guild emblems (TEXTURES/interface/ConFlag/0-30) like a player picks at the official
                if (founded != null) { founded.Flag = BotGuildLook(random).Flag; GuildDirectory.SaveAll(); }
                record.Guild = name;
                bot.Note($"founded the guild {name}", at);
                return;
            }
        }
        Guild? open = guilds.Where(g => !g.ApplyClosed && g.Members.Count < g.MemberLimit && g.Members.Count > 0).OrderBy(_ => random.Next()).FirstOrDefault();
        if (open == null) return;
        bool botGuild = open.Members.All(m => IsPopulation?.Invoke(m.Name) == true);
        var me = new GuildMember { Name = record.Name, Duty = GuildDuty.Member, Photo = record.Face, SkillLevel = _progress.TotalLevel(record) };
        if (botGuild)
        {
            open.Members.Add(me);
            record.Guild = open.Name;
            bot.Note($"joined the guild {open.Name}", at);
        }
        else if (open.Applicant(record.Name) == null && open.Applicants.Count < GuildDirectory.ApplicantLimit && random.NextDouble() < 0.3)
        {
            open.Applicants.Add(me);
            bot.Note($"applied to the guild {open.Name}", at);
        }
        GuildDirectory.SaveAll();
    }

    /// <summary>Set by the population: whether a character name belongs to a population bot.</summary>
    public Func<string, bool>? IsPopulation { get; set; }

    private void AnswerLetters(PopulationBot bot, CharacterRecord record, long at)
    {
        foreach (LetterEntry letter in record.Letters.Where(l => !l.Delivered).ToList())
        {
            letter.Delivered = true;
            if (IsPopulation?.Invoke(letter.Sender) == true) continue;
            CharacterRecord? sender = MailDirectory.Find(_context, letter.Sender);
            if (sender == null || sender.Letters.Count >= ClientSession.MostLetters) continue;
            string doing = bot.Activity?.Kind ?? "sailing";
            string text = $"Thanks for your letter! I'm busy with {doing.ToLowerInvariant()} these days. Fair winds, {record.Name}";
            text = Commands.TypedText.Cut(text, LetterPaper.MaxLength);
            sender.Letters.Add(new LetterEntry
            {
                Id = sender.NextLetterId++, Sender = record.Name, PaperType = LetterPaper.PaperType,
                Date = DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), Content = text,
            });
            _context.World.FindPlayer(sender.Name)?.AnnounceLetters();
            bot.LettersAnswered++;
        }
    }
}
