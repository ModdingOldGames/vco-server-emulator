using System.Globalization;
using System.Text;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace OpenVCO.Integration.Tests;

/// <summary>One thing the quest audit found.</summary>
/// <param name="Check">ship, sailors, load, skill, source, silver, time, fight, twin, repeat, text, order, route.</param>
/// <param name="Grade">"stop" = the quest cannot be done as it is offered, "hard" = it can, but not sensibly, "note" = for the reader.</param>
public sealed record QuestFinding(int Quest, string Name, string Category, int Level, string Check, string Grade, string Detail);

/// <summary>
/// What a captain who is offered a quest can have by then, and what the quest asks of him (owner, round 1229: "can a player who is
/// offered it, at the lowest level it is offered at and with what they can have by then, finish it?"). Everything is computed
/// from the loaded world: levels and skills run down the chains, fights are the server's own simulators, seeded.
/// </summary>
public sealed class QuestAudit(ServerContext context, ClientSession session)
{
    private const string Potion = "IDName00003637";   // the 150 HP one every apothecary sells
    private const int Fights = 24, Duels = 200;
    public const int LongMinutes = 30;
    private static readonly string[] Weapons = ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];

    private readonly GameData _data = context.Data;
    private readonly GameplayData _gameplay = GameplayData.For(context.Settings);
    private readonly RecipeBook _recipes = RecipeBook.For(context.Settings);
    private readonly SeaCombatData _combat = SeaContent.Load(context.Settings);
    private readonly SeaData _sea = SeaNpcs.Load(context.Settings);
    private readonly ShipCatalogData _ships = ShipCatalog.Load(context.Settings);
    public QuestBook Book { get; } = QuestBook.For(context.Settings);
    public List<QuestFinding> Findings { get; } = [];

    public void Add(QuestDefinition q, string check, string grade, string detail)
        => Findings.Add(new QuestFinding(q.Id, q.Name, q.Category, LevelOf(q), check, grade, detail));

    // ---------------------------------------------------------------- what the captain has by then

    /// <summary>Before: the quests that must be done first; level and skills are the least he can have, silver what the line itself paid.</summary>
    private sealed record Captain(long Experience, int Level, Dictionary<string, int> Skills, long Silver);
    private readonly Dictionary<int, Captain> _captains = [];
    private readonly HashSet<int> _open = [];

    private Captain CaptainOf(QuestDefinition q)
    {
        if (_captains.TryGetValue(q.Id, out Captain? known)) return known;
        if (!_open.Add(q.Id)) return new Captain(0, 1, [], 0);
        var before = q.Prerequisites.Select(Book.Find).OfType<QuestDefinition>().Select(p => After(p)).ToList();
        IEnumerable<int> either = q.PrerequisiteAny.Count > 0 ? q.PrerequisiteAny : q.Prerequisites.Count == 0 ? Book.Predecessors[q.Id] : [];
        if (either.Select(Book.Find).OfType<QuestDefinition>().Select(p => After(p)).MinBy(c => c.Level) is { } least) before.Add(least);
        long experience = before.Count == 0 ? 0 : before.Max(c => c.Experience);
        var skills = new Dictionary<string, int>();
        foreach (var pair in before.SelectMany(c => c.Skills).Concat(q.MinSkills)) skills[pair.Key] = Math.Max(skills.GetValueOrDefault(pair.Key), pair.Value);
        if (q.MinWeapon > 0) skills["weapon"] = Math.Max(skills.GetValueOrDefault("weapon"), q.MinWeapon);
        int level = Math.Max(Math.Max(1, q.MinLevel), Math.Max(LevelAt(experience), before.Count == 0 ? 1 : before.Max(c => c.Level)));
        long silver = before.Count == 0 ? context.Settings.World.StartMoney : before.Max(c => c.Silver);
        _open.Remove(q.Id);
        return _captains[q.Id] = new Captain(experience, level, skills, silver);
    }

    private Captain After(QuestDefinition q)
    {
        Captain c = CaptainOf(q);
        long gain = (q.Skill == "PROFESSION" ? q.Experience : 0) + q.SkillRewards.GetValueOrDefault("PROFESSION");
        var skills = new Dictionary<string, int>(c.Skills);
        if (q.Kind == QuestKind.Skill && q.Skill.Length > 0) skills[q.Skill] = Math.Max(skills.GetValueOrDefault(q.Skill), q.Count);
        return new Captain(c.Experience + gain, Math.Max(c.Level, LevelAt(c.Experience + gain)), skills, c.Silver + q.Gold - Math.Max(0, q.Fee));
    }

    private int LevelAt(long experience)
    {
        int level = 1;
        while (level < 120 && _data.Rules.Vocation.TotalAt(level + 1) <= experience) level++;
        return level;
    }

    public int LevelOf(QuestDefinition q) => CaptainOf(q).Level;

    /// <summary>His weapon skill: the one asked for, else that of his level (VerneLineFightTests).</summary>
    public int WeaponOf(QuestDefinition q) => Math.Clamp(CaptainOf(q).Skills.GetValueOrDefault("weapon") is > 0 and int asked ? asked : LevelOf(q), 1, 120);

    // ---------------------------------------------------------------- land fights

    public readonly record struct Fight(int Best, int Behind, int Seconds, string Worst);
    private readonly Dictionary<(string, int, int, int), Fight> _fights = [];
    private readonly Dictionary<(string, int, int), SimFighter> _fighters = [];

    private SimFighter Fighter(string weapon, int level, int gear)
    {
        if (_fighters.TryGetValue((weapon, level, gear), out SimFighter? known)) return known;
        foreach (string other in Weapons.Where(w => w != weapon)) Research070Helpers.SetSkill(context, session, other, 1);
        InstanceBalanceTests.EquipFighter(session, 0, weapon, level, gear);
        return _fighters[(weapon, level, gear)] = Dressed(weapon);
    }

    /// <summary>The captain as he stands there, with ten potions.</summary>
    private SimFighter Dressed(string weapon)
    {
        GoodsDefinition goods = _data.Items.Goods[Potion];
        return new SimFighter
        {
            Name = weapon, Role = weapon == "SKILL_SHOT" ? "ranged" : "melee", MaxHp = session.MaxHp, MaxSp = session.MaxSp, Attack = session.Properties.Int("AT"), Defence = session.Properties.Int("DF"),
            Hit = session.Properties.Int("HitRatio"), Dodge = session.Properties.Int("DodgeRatio"),
            AttackMilliseconds = _data.Rules.Combat.AttackMilliseconds.GetValueOrDefault(weapon, 700),
            Potions = [new SimPotion { Name = Potion, Heal = goods.Heal, Carried = 10, CoolingKind = ItemCatalog.Number(Potion, "CoolingKind"), CoolMilliseconds = ItemCatalog.Number(Potion, "CoolTime") }],
            PotionPulse = Research070Helpers.PotionPulse(_data, session), Skills = SimFighter.SkillsOf(session),
        };
    }

    /// <summary>Fights won in percent against this monster and the aggressive ones that come with it, all four weapons together: in the best
    /// gear of the captain's level, and in gear ten levels older (Behind). Seconds: a won fight in the older gear.</summary>
    public Fight FightOf(MonsterDefinition monster, int level)
    {
        List<MonsterDefinition> company = CompanyOf(monster);
        var key = ($"{monster.Name}/{monster.Hp}/{monster.Attack}", level, company.Count, company.Sum(m => m.Attack));
        if (_fights.TryGetValue(key, out Fight known)) return known;
        BossRule? together = company.Count == 0 ? null : new BossRule { Key = "audit", Name = monster.Name, SummonCount = company.Count, SummonEverySeconds = 100_000, SummonBelowPercent = 99 };
        // seeds of the name, not of the id: ids move when a scene gets more or fewer monsters, and a close fight tipped over with them
        int luck = monster.Name.Sum(c => c);
        (int Won, long Seconds, int Of) Run(string weapon, int gear, int fights)
        {
            SimFighter fighter = Fighter(weapon, level, gear);
            (int won, long seconds) = (0, 0);
            for (int seed = 1; seed <= fights / 4; seed++)
            {
                SimResult r = new BossFightSim(_data.Rules.Combat, _data.Rules.Character, seed + luck).Run(monster, together, company, [fighter.Fresh()], 600);
                if (!r.Cleared || r.Deaths > 0) continue;
                won++;
                seconds += r.Seconds;
            }
            return (won, seconds, fights / 4);
        }
        int behindGear = Math.Max(1, level - 10);
        int fought = Fights;
        var best = Weapons.Select(w => Run(w, level, fought)).ToList();
        var behind = Weapons.Select(w => (Weapon: w, Run: Run(w, behindGear, fought))).ToList();
        // near the half that decides about hint and finding, ten times as many
        if (behind.Sum(b => b.Run.Won) * 100 / Fights is >= 25 and <= 75 || best.Sum(b => b.Won) * 100 / Fights is >= 25 and <= 75)
        {
            fought = 10 * Fights;
            best = Weapons.Select(w => Run(w, level, fought)).ToList();
            behind = Weapons.Select(w => (Weapon: w, Run: Run(w, behindGear, fought))).ToList();
        }
        int won = behind.Sum(b => b.Run.Won);
        var worst = behind.MinBy(b => b.Run.Won);
        return _fights[key] = new Fight(100 * best.Sum(b => b.Won) / fought, 100 * won / fought,
            won == 0 ? 600 : (int)(behind.Sum(b => b.Run.Seconds) / won), $"{worst.Weapon[6..].ToLowerInvariant()} {100 * worst.Run.Won / worst.Run.Of} %");
    }

    /// <summary>Fights won in percent with one weapon at this skill and gear, against all that stand beside the monster or (alone) it by itself.</summary>
    public int Wins(MonsterDefinition monster, string weapon, int skill, int gear, bool alone, int fights = 100, List<MonsterDefinition>? beside = null)
    {
        List<MonsterDefinition> company = beside ?? (alone ? [] : CompanyOf(monster));
        BossRule? together = company.Count == 0 ? null : new BossRule { Key = "audit", Name = monster.Name, SummonCount = company.Count, SummonEverySeconds = 100_000, SummonBelowPercent = 99 };
        return 100 * Enumerable.Range(1, fights).Count(seed => new BossFightSim(_data.Rules.Combat, _data.Rules.Character, seed + monster.Id)
            .Run(monster, together, company, [Fighter(weapon, skill, gear).Fresh()], 600) is { Cleared: true, Deaths: 0 }) / fights;
    }

    /// <summary>Fights won in percent by a captain alone in ordinary gear, the best of ten levels below him, all four weapons together:
    /// against this monster and those beside it, or (ownKind) only those of its own name.</summary>
    public int WinsInOrdinaryGear(MonsterDefinition monster, int level, bool ownKind = false, int fights = 200)
    {
        List<MonsterDefinition> company = CompanyOf(monster).Where(m => !ownKind || m.Name == monster.Name).ToList();
        BossRule? together = company.Count == 0 ? null : new BossRule { Key = "audit", Name = monster.Name, SummonCount = company.Count, SummonEverySeconds = 100_000, SummonBelowPercent = 99 };
        int won = Weapons.Sum(weapon => Enumerable.Range(1, fights / 4).Count(seed => new BossFightSim(_data.Rules.Combat, _data.Rules.Character, seed + monster.Id)
            .Run(monster, together, company, [Fighter(weapon, level, Math.Max(1, level - 10)).Fresh()], 600) is { Cleared: true, Deaths: 0 }));
        return 100 * won / fights;
    }

    public IReadOnlyList<MonsterDefinition> Neighbours(MonsterDefinition monster) => CompanyOf(monster);

    /// <summary>Fights won in percent by a captain and his companions, all of this level and in gear ten levels older, against the monster and
    /// those given beside it; the captain's weapon is each of the four in turn. Lives: he does not fall; all: nobody falls.</summary>
    public (int Lives, int All, int Seconds) PartyWins(MonsterDefinition monster, List<MonsterDefinition> beside, int level, int men, int fights = 100, int behind = 10)
    {
        BossRule? together = beside.Count == 0 ? null : new BossRule { Key = "audit", Name = monster.Name, SummonCount = beside.Count, SummonEverySeconds = 100_000, SummonBelowPercent = 99 };
        (int lives, int all, long seconds) = (0, 0, 0);
        for (int seed = 1; seed <= fights; seed++)
        {
            List<SimFighter> party = Enumerable.Range(0, men).Select(i => Fighter(Weapons[(seed + i) % Weapons.Length], level, Math.Max(1, level - behind)).Fresh("fighter" + i)).ToList();
            SimResult r = new BossFightSim(_data.Rules.Combat, _data.Rules.Character, seed + monster.Id).Run(monster, together, beside, party, 600);
            if (!r.Cleared) continue;
            seconds += r.Seconds;
            if (party[0].Deaths == 0) lives++;
            if (r.Deaths == 0) all++;
        }
        return (100 * lives / fights, 100 * all / fights, (int)(seconds / fights));
    }

    /// <summary>The five parts of a mixed party, the captain first: he strikes, one takes the blows, one heals (InstanceBalanceTests.Roles).</summary>
    private static readonly (string Role, int Route, string Weapon)[] Parts =
        [("melee", 1, "SKILL_SWORD"), ("tank", 2, "SKILL_AXE"), ("healer", 5, "SKILL_SWORD"), ("ranged", 4, "SKILL_SHOT"), ("melee", 3, "SKILL_FALCHION")];
    private readonly Dictionary<(int, int, int, bool), SimFighter> _members = [];

    public const string GoodHealing = "IDName00003641", GoodRecovery = "IDName00003653";
    public const int GoodCarried = 20;

    /// <summary>What a captain can have with him: the best healing and recovery potions the alchemists of the ordinary world make, twenty of each.
    /// (Research070Helpers.PotionSupply takes the strongest there are: Christmas cakes and the food of Seward.)</summary>
    public static List<SimPotion> GoodPotions(GameData data) => new[] { GoodHealing, GoodRecovery }.Select(name => new SimPotion
    {
        Name = name, Heal = data.HealOf(name), Sp = data.SpOf(name), Instant = data.InstantOf(name), Carried = GoodCarried,
        CoolingKind = ItemCatalog.Number(name, "CoolingKind"), CoolMilliseconds = ItemCatalog.Number(name, "CoolTime"),
    }).ToList();

    private SimFighter Member(int part, int level, int gear, bool supplied)
    {
        if (_members.TryGetValue((part, level, gear, supplied), out SimFighter? known)) return known;
        (string role, int route, string weapon) = Parts[part];
        foreach (string other in Weapons.Where(w => w != weapon)) Research070Helpers.SetSkill(context, session, other, 1);
        session.Character.WorkRoute = 0; // chosen once in the game; here one captain is dressed as each of the five in turn
        InstanceBalanceTests.EquipFighter(session, route, weapon, level, gear);
        SimFighter fighter = Research070Helpers.Fighter(context, session, role, potions: false);
        fighter.Potions.AddRange(supplied ? GoodPotions(_data) : Dressed(weapon).Potions);
        session.Character.WorkRoute = 0;
        session.RefreshStats();
        return _members[(part, level, gear, supplied)] = fighter;
    }

    /// <summary>Nine fights in ten won, the captain on his feet at the end? Mixed: a party with one who takes the blows and one who heals, else
    /// men with the four weapons. A boss fights by his own rules (area storms, helpers), any other foe with those beside it. Ends as soon as it is
    /// decided; Percent is of the fights fought. Supplied: with GoodPotions
    /// instead of ten ordinary ones each.</summary>
    public (bool Yes, int Percent, int Seconds) NineInTen(MonsterDefinition monster, int level, int men, bool mixed, int behind = 10, int fights = 40, bool all = false, bool supplied = false)
    {
        BossRule? rule = monster.Boss.Length > 0 ? _data.Research070.Boss(monster.Boss) : null;
        List<MonsterDefinition> beside = rule == null ? CompanyOf(monster) : _data.Monsters.InScene(monster.Scene).Where(m => m.SummonedBy == rule.Key).ToList();
        if (rule == null && beside.Count > 0) rule = new BossRule { Key = "audit", Name = monster.Name, SummonCount = beside.Count, SummonEverySeconds = 100_000, SummonBelowPercent = 99 };
        (int won, int fought, long seconds, int gear) = (0, 0, 0, Math.Max(1, level - behind));
        while (fought < fights && (all || (fought - won) * 10 <= fights))
        {
            int seed = ++fought;
            List<SimFighter> party = Enumerable.Range(0, men).Select(i => (mixed ? Member(i, level, gear, supplied) : Fighter(Weapons[(seed + i) % Weapons.Length], level, gear)).Fresh("fighter" + i)).ToList();
            SimResult r = new BossFightSim(_data.Rules.Combat, _data.Rules.Character, seed + monster.Id).Run(monster, rule, beside, party, 1800);
            if (!r.Cleared || party[0].Deaths > 0) continue;
            won++;
            seconds += r.Seconds;
        }
        return ((fought - won) * 10 <= fights, 100 * won / Math.Max(1, fought), (int)(seconds / Math.Max(1, won)));
    }

    public MonsterDefinition Easiest(string name) => _data.Monsters.Values.Where(m => m.Name == name).OrderBy(m => CompanyOf(m).Count).ThenBy(m => m.Id).First();

    /// <summary>The weapon skill from which a captain alone, in the best gear of that level, wins half the fights; 0 = never.</summary>
    private int AloneFrom(MonsterDefinition monster, int level, bool ordinaryGear = false)
    {
        int Won(int at) => ordinaryGear ? FightOf(monster, at).Behind : FightOf(monster, at).Best;
        if (Won(120) < 50) return 0;
        (int lost, int won) = (level, 120);
        while (won - lost > 1)
        {
            int at = (lost + won) / 2;
            if (Won(at) >= 50) won = at; else lost = at;
        }
        return won;
    }

    private string AloneWords(MonsterDefinition monster, int level) => AloneFrom(monster, level) is > 0 and int at ? $"; alone from {at}" : "; never alone";

    /// <summary>What data/game/quest-advice.json is to say: the foe that needs help or a better captain, and the ship that is needed.</summary>
    public SortedDictionary<int, QuestAdvice> Advice { get; } = [];

    private QuestAdvice AdviceOf(QuestDefinition q) => Advice.TryGetValue(q.Id, out QuestAdvice? had) ? had : Advice[q.Id] = new QuestAdvice();

    private void AdviseFight(QuestDefinition q, MonsterDefinition monster, int alone, int level)
    {
        QuestAdvice advice = AdviceOf(q);
        if (advice.Foe.Length > 0 && (advice.Alone == 0 || alone > 0 && alone <= advice.Alone)) return; // the hardest of them
        (advice.Foe, advice.FoeLevel, advice.Alone, advice.Party) = (monster.Name, monster.Level, alone, PartyFrom(monster, level));
        advice.Mixed = advice.Party == 0 ? 0 : MixedFrom(monster, level);
    }

    /// <summary>The weapon skill from which a captain and four companions in gear ten levels older win half the fights; 0 = they do at this level, 121 = never.</summary>
    private int PartyFrom(MonsterDefinition monster, int level)
    {
        int Won(int at) => PartyWins(monster, CompanyOf(monster), at, 5, 40).Lives;
        if (Won(level) >= 50) return 0;
        if (Won(120) < 50) return 121;
        (int lost, int won) = (level, 120);
        while (won - lost > 1)
        {
            int at = (lost + won) / 2;
            if (Won(at) >= 50) won = at; else lost = at;
        }
        return won;
    }

    /// <summary>The same with one who takes the blows and one who heals among them, and the potions for a great instance: nine fights in ten.</summary>
    private int MixedFrom(MonsterDefinition monster, int level)
    {
        bool Won(int at) => NineInTen(monster, at, 5, mixed: true, supplied: true).Yes;
        if (Won(level)) return 0;
        if (!Won(120)) return 121;
        (int lost, int won) = (level, 120);
        while (won - lost > 1)
        {
            int at = (lost + won) / 2;
            if (Won(at)) won = at; else lost = at;
        }
        return won;
    }

    private void AdviseShip(QuestDefinition q, int tier)
    {
        QuestAdvice advice = AdviceOf(q);
        advice.Ship = tier < 0 || advice.Ship < 0 ? -1 : Math.Max(advice.Ship, tier);
    }

    private readonly Dictionary<int, List<MonsterDefinition>> _company = [];

    /// <summary>The aggressive neighbours that see the captain who fights at this monster's place.</summary>
    private List<MonsterDefinition> CompanyOf(MonsterDefinition monster)
    {
        if (_company.TryGetValue(monster.Id, out var known)) return known;
        float reach = _data.Rules.Combat.AggroRadius;
        return _company[monster.Id] = _data.Monsters.InScene(monster.Scene).Where(m => m.Id != monster.Id && m.Aggressive && !m.Guard && m.Bounty == null && m.SummonedBy.Length == 0
            && Far(m.X, m.Z, monster.X, monster.Z) <= reach).OrderBy(m => m.Id).ToList();
    }

    public static float Far(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    // ---------------------------------------------------------------- the sea

    private readonly Dictionary<(int Tier, string Pirate), int> _duels = [];

    /// <summary>Duels won in percent: she sinks or runs. A quest counts the sunk ones; who runs is chased, or the next one is met.</summary>
    private int Beats(int tier, int seaBattle, SeaNpcDefinition pirate)
    {
        var key = (tier * 1000 + seaBattle, $"{pirate.Name}/{pirate.Hull}/{pirate.Cannons}/{pirate.Cannon}/{pirate.Sailors}");
        if (_duels.TryGetValue(key, out int known)) return known;
        SeaDuelCaptain me = SeaDuelCaptain.OnClass(_sea, _ships.FindClass(0, tier)!, seaBattle);
        var random = new Random(5);
        int won = Enumerable.Range(0, Duels).Count(_ => SeaBattleSim.Duel(_sea, _combat, me, pirate, random).Won);
        return _duels[key] = 100 * won / Duels;
    }

    private int Tiers => Enumerable.Range(0, 20).TakeWhile(t => _ships.FindClass(0, t) != null).Count();

    /// <summary>The biggest warship a captain of the quest can have: her Voyage level against his (the skill asked for, else his level).</summary>
    private int TierOf(QuestDefinition q)
    {
        int voyage = Math.Max(CaptainOf(q).Skills.GetValueOrDefault("SKILL_NAVIGATE"), LevelOf(q));
        return Enumerable.Range(0, Tiers).Last(t => _ships.FindClass(0, t)!.Voyage <= voyage);
    }

    private string ShipWords(int tier)
    {
        ShipClass c = _ships.FindClass(0, tier)!;
        long silver = _ships.Rebuilds.Where(r => r.Tier <= tier).Sum(r => (long)r.Silver);
        return $"warship level {tier} ({c.Sailors} sailors, hold {c.Load}, Voyage {c.Voyage}, rebuilt for {silver:N0} silver in all)";
    }

    /// <summary>The weakest ships of the name that sail.</summary>
    private List<SeaNpcDefinition> Ships(Func<string, bool> meant)
    {
        var found = SeaWorld.Of(context).Data.Ships.Where(s => meant(s.Name)).ToList();
        foreach (SeaRegion region in _combat.Regions)
            for (int rank = region.MinRank; rank <= region.MaxRank; rank++)
                foreach (PirateKind kind in _combat.Kinds)
                {
                    SeaNpcDefinition pirate = SeaContent.Pirate(_combat, 1, 0, region.ShipPrefix, rank, kind.Name, 0f, 0f);
                    if (meant(pirate.Name) || meant($"{(region.ShipPrefix.Length > 0 ? region.ShipPrefix + " " : "")}{_combat.RankOf(rank).Name} Ship Captain")) found.Add(pirate);
                }
        return found;
    }

    private void SeaFight(QuestDefinition q, string name, int count, Func<string, bool> meant)
    {
        if (Ships(meant).MinBy(s => (s.Rank, s.Hull)) is not { } ship) return;
        int have = TierOf(q);
        // a captain who has a ship of the level has fought with her (SeaBalanceTests: ten Sea Battle levels a ship level)
        int SeaBattle(int tier) => Math.Max(1, Math.Max(tier * 10, CaptainOf(q).Skills.GetValueOrDefault("SKILL_SEABATTLE")));
        int need = Enumerable.Range(0, Tiers).Append(-1).First(t => t < 0 || Beats(t, SeaBattle(t), ship) >= 50);
        if (need == 0) return;
        string words = need < 0 ? $"{count} x {name}: no warship beats {ship.Name} (hull {ship.Hull}) half the time"
            : $"{count} x {name}: the first ship beats {ship.Name} {Beats(0, SeaBattle(0), ship)} % of the time; {ShipWords(need)} is the first with half";
        AdviseShip(q, need);
        Add(q, "ship", need < 0 || need > have ? "stop" : "note", words + $"; his: level {have}");
    }

    // ---------------------------------------------------------------- articles

    /// <summary>How an article is had: seconds of work and silver for one, and the skills it takes.</summary>
    public sealed record Source(double Seconds, double Silver, string How, Dictionary<string, int> Skills);
    private readonly Dictionary<(string, int), Source?> _sources = [];
    private ILookup<string, (MonsterDefinition Monster, double PerKill)>? _loot;
    private ILookup<string, (ResourceNode Node, int Level, double Share)>? _nodes;
    private HashSet<string>? _shops;

    private Source? SourceOf(string item, int level, int depth = 0)
    {
        if (_sources.TryGetValue((item, level), out Source? known)) return known;
        _shops ??= _data.Npcs.Values.Where(n => n.Shop != null && n.Event.Length == 0 && n.Hidden.Length == 0).SelectMany(n => n.Shop!.Values).SelectMany(p => p).ToHashSet();
        _loot ??= _data.Monsters.Values.Where(m => m.Hp > 0 && m.Bounty == null && m.SummonedBy.Length == 0 && !m.Guard && _data.Scenes.Exists(m.Scene)).GroupBy(m => (m.Scene, m.Name, m.Level, m.Loot)).Select(g => g.First())
            .SelectMany(m => _gameplay.LootFor(m).Where(d => d.ChancePercent > 0).Select(d => (d.Item, Monster: m, PerKill: d.ChancePercent / 100.0 * (d.Amount + Math.Max(d.Amount, d.AmountMax)) / 2))).ToLookup(d => d.Item, d => (d.Monster, d.PerKill));
        _nodes ??= _gameplay.GatherPlaces().Where(n => n.Gives.Any()).SelectMany(n => GatheringRules.Distribution(n.Gives.ToList()).Select(d => (d.Yield.Item, Node: n, d.Yield.Level, Share: d.Probability))).ToLookup(d => d.Item, d => (d.Node, d.Level, d.Share));
        var ways = new List<Source>();
        if (_shops.Contains(item)) ways.Add(new Source(0, _data.ShopPriceOf(item), "shop", []));
        foreach ((ResourceNode node, int grade, double share) in _nodes[item].OrderBy(n => n.Node.Skill == "SKILL_HALIEUTICS" ? 1 : 0).ThenByDescending(n => n.Share).ThenBy(n => n.Level).Take(1))
        {
            bool plant = node.Skill == Crops070.Skill;
            int skill = plant ? 1 /* any level picks */ : 1 + (grade - 1) * _gameplay.Gathering.LevelsPerMaterialLevel;
            // a wild plant is chosen by the eye, not drawn: the walk to the next one is what takes the time
            ways.Add(new Source(plant ? 15 : _gameplay.Gathering.CooldownMilliseconds / 1000.0 / (share * _gameplay.Gathering.Chance(skill, grade, node.Skill) / 100.0), 0, $"{node.Skill[6..].ToLowerInvariant()} in {node.Scene}", skill > 1 ? new() { [node.Skill] = skill } : []));
        }
        foreach ((MonsterDefinition monster, double perKill) in _loot[item].Where(l => l.Monster.Level <= level + 3).OrderByDescending(l => l.PerKill / (l.Monster.Hp + 50)).Take(2))
        {
            Fight fight = FightOf(monster, level);
            if (fight.Behind < 50) continue;
            ways.Add(new Source(PerKill(monster, fight.Seconds) / perKill, 0, $"{monster.Name} ({perKill * 100:0} % a kill)", []));
        }
        Source? best = ways.OrderBy(w => w.Skills.Values.DefaultIfEmpty(0).Max() > level ? 1 : 0).ThenBy(w => w.Seconds + w.Silver / 20).FirstOrDefault();
        // sewn or forged when nothing gives it, or nothing gives it soon
        if ((best == null || best.Seconds > 300) && depth < 6)
        {
            _sources[(item, level)] = best; // a loop of recipes
            foreach (RecipeDefinition recipe in _recipes.All.Where(r => r.Name == item && r.Ingredients.Count > 0).OrderBy(r => r.SkillLevel).Take(2))
            {
                var parts = recipe.Ingredients.Select(i => (i.Amount, Of: SourceOf(i.Name, level, depth + 1))).ToList();
                if (parts.Any(p => p.Of == null)) continue;
                var skills = new Dictionary<string, int> { [recipe.Category] = recipe.SkillLevel };
                foreach (var pair in parts.SelectMany(p => p.Of!.Skills)) skills[pair.Key] = Math.Max(skills.GetValueOrDefault(pair.Key), pair.Value);
                int made = Math.Max(1, recipe.Amount);
                // a failed attempt takes the time of one, and its share of the materials
                double tries = 100.0 / (recipe.SuccessPercent > 0 ? recipe.SuccessPercent : 100), used = 1 + (tries - 1) * _recipes.FailureLossPercent(recipe) / 100.0;
                var craft = new Source((recipe.Seconds * tries + parts.Sum(p => p.Amount * p.Of!.Seconds) * used) / made, parts.Sum(p => p.Amount * p.Of!.Silver) * used / made, "made", skills);
                if (best == null || craft.Seconds < best.Seconds) best = craft;
                break;
            }
        }
        return _sources[(item, level)] = best;
    }

    /// <summary>What one article costs a captain of this level who makes or gathers it himself, seconds and silver; null = no source at once.</summary>
    public (double Seconds, double Silver, string How)? CostOf(string item, int level) => SourceOf(item, level) is { } source ? (source.Seconds, source.Silver, source.How) : null;

    /// <summary>The sources a captain of the quest's level does not have at once: another quest, a treasure, a discovery, a stronger creature
    /// or a boss (alone or with companions), a chest, a pirate's drawings, a find in a room, a recipe made of such things.</summary>
    private List<string> Elsewhere(string item, QuestDefinition q, int depth)
    {
        SourceOf(item, 1); // fills the tables
        var ways = new List<string>();
        foreach (QuestDefinition other in Book.Quests.Where(o => o.Id != q.Id && !Book.IsHidden(o.Id) && o.GiveItems.Concat(o.RewardItems).Any(i => i.Name == item)).OrderByDescending(o => o.Next == q.Id || q.Prerequisites.Contains(o.Id)).ThenBy(o => o.Id))
            ways.Add($"from quest {other.Id} \"{other.Name}\"");
        TreasureBook treasures = TreasureBook.For(context.Settings);
        if (treasures.Treasures.FirstOrDefault(t => t.Key == item && t.Spots.Any(treasures.Spots.ContainsKey)) is { } treasure) 
        {
            // while the task is open the first map of its level leads there (ClientSession.QuestFinds)
            int pieces = treasures.Rules.PiecesFor(treasure.Level);
            ways.Add($"the first treasure map of level {treasure.Level} or higher while the task is open: {pieces} pieces and {treasures.Rules.Cost(pieces) + (treasure.Level > 1 ? treasures.Rules.AuthenticateCost : 0):N0} silver");
        }
        foreach (DiscoveryDefinition found in DiscoveryBook.For(context.Settings).ById.Values.Where(d => d.Item == item && d.Route != "art" && d.Scene > 0)) ways.Add($"the discovery {found.Name} (grade {found.Grade}, scene {found.Scene})");
        foreach (var way in _loot![item].GroupBy(l => (l.Monster.Name, l.Monster.Level)).Select(g => g.MaxBy(l => l.PerKill)).OrderByDescending(l => l.Monster.Boss.Length == 0).ThenBy(l => l.Monster.Level).ThenByDescending(l => l.PerKill))
            ways.Add($"{way.Monster.Name} (level {way.Monster.Level}, {way.PerKill * 100:0.#} % a kill, {(AloneFrom(way.Monster, 1) is > 0 and int alone ? $"alone from {alone}" : "with companions")})");
        KeyRule070 keys = _data.Research070.Keys;
        foreach ((string table, int scene) in new[] { ("hurricane-6f-chest", keys.ChestScene), ("maya-3f-chest", World.MayanRescueFloor) })
            foreach (LootDrop drop in (_gameplay.LootTables.GetValueOrDefault(table) ?? []).Where(d => d.Item == item)) ways.Add($"the chests of scene {scene} ({drop.ChancePercent} %)");
        foreach (var room in RoomCatalog.Load(context.Settings).Entries.Where(r => r.Finds.Values.Any(f => f.Items.Any(i => i.Item == item)))) ways.Add($"a find in {room.Name}");
        foreach (DrawingDrop drop in _recipes.DrawingDrops.Where(d => d.Drawings.Contains(item) && d.Target.StartsWith("ship:", StringComparison.Ordinal)))
            if (_combat.WorldSpawns.Any(s => s.Name == drop.Target[5..]) || SeaWorld.Of(context).Data.Ships.Any(s => s.Name == drop.Target[5..])) ways.Add($"{drop.Target[5..]} at sea ({_combat.QuestDrawingPercent} % while the task is open, else {drop.ChancePercent:0.#} % for one of {drop.Drawings.Count} drawings)");
        if (depth < 4)
            foreach (RecipeDefinition recipe in _recipes.All.Where(r => r.Name == item && r.Ingredients.Count > 0).OrderBy(r => r.SkillLevel).Take(1))
            {
                var parts = recipe.Ingredients.Select(i => (i.Name, Of: SourceOf(i.Name, 120) is { } easy ? [easy.How] : Elsewhere(i.Name, q, depth + 1))).ToList();
                if (parts.All(p => p.Of.Count > 0)) ways.Add($"made with {recipe.Category[6..].ToLowerInvariant()} {recipe.SkillLevel} of {string.Join(" and ", parts.Select(p => $"{_data.NameOf(p.Name)} ({p.Of[0]})"))}");
            }
        return ways;
    }

    /// <summary>Seconds one kill takes: the fight and the walk to the next, or the wait until one is back.</summary>
    private double PerKill(MonsterDefinition monster, int fight)
    {
        int stand = _data.Monsters.InScene(monster.Scene).Count(m => m.Name == monster.Name);
        return Math.Max(fight + InstanceBalanceTests.WalkPerPullSeconds, monster.RespawnSeconds / (double)Math.Max(1, stand));
    }

    /// <summary>Seconds until one of a kind is back, where that one stands.</summary>
    private static double Wait(MonsterDefinition monster, List<MonsterDefinition> kind) => monster.RespawnSeconds / (double)Math.Max(1, kind.Count(m => m.Scene == monster.Scene && m.Name == monster.Name));

    /// <summary>A won fight; for one he cannot win yet that of the captain who can (the fight itself is a finding of its own), else a minute.</summary>
    private int SecondsOf(MonsterDefinition monster, Fight fight, int level)
        => fight.Behind > 0 ? fight.Seconds : AloneFrom(monster, level) is > 0 and int alone && FightOf(monster, alone) is { Behind: > 0 } won ? won.Seconds : 60;

    // ---------------------------------------------------------------- one quest

    public void Check(QuestDefinition q)
    {
        Captain captain = CaptainOf(q);
        int level = WeaponOf(q);
        double seconds = 0;
        var how = new List<string>();
        if (q.Kind is QuestKind.Kill or QuestKind.Board)
        {
            var wanted = q.Targets.Count > 0 ? q.Targets.Select(t => (t.Name, Count: Math.Max(1, t.Amount))).ToList()
                : [(Name: _data.Monsters.TryGetValue(q.Target, out MonsterDefinition? named) ? named.Name : q.TargetName, Count: Math.Max(1, q.Count))];
            foreach ((string name, int count) in wanted)
            {
                bool Meant(string creature) => q.Targets.Count > 0 ? QuestNames.CountsFor(q, name, creature) : QuestNames.Matches(name, creature);
                var land = q.Kind == QuestKind.Board ? [] : _data.Monsters.Values.Where(m => m.Hp > 0 && m.Bounty == null && !m.Guard && m.CountsFor(q.Id) && _data.Scenes.Exists(m.Scene) && Meant(m.Name)).ToList();
                if (land.Exists(m => m.SummonedBy.Length == 0)) land.RemoveAll(m => m.SummonedBy.Length > 0); // they come only when called
                if (land.Count == 0) { SeaFight(q, name, count, Meant); continue; }
                // nobody goes to one far above the others that count: the Giant Lizard of Mallorca (618, level 41), not Hurricane Island's Blood giant
                // lizard (98), whose name only holds it; Ulleung's Guarding Elftiger (853, level 64), not the one of the Mausoleum (98)
                int lowest = land.Min(m => m.Level);
                land.RemoveAll(m => m.Level > lowest + 20);
                // the easiest of them: he chooses where he fights
                // (not the tamable ones and the leaders that are back only after a quarter of an hour, when others of the kind stand about)
                if (land.Any(m => Wait(m, land) <= 120)) land.RemoveAll(m => Wait(m, land) > 300);
                var fights = land.OrderBy(m => (m.Hp + m.Attack * 20L) * (1 + CompanyOf(m).Count)).Take(3).Select(m => (Monster: m, Fight: FightOf(m, level))).ToList();
                var (monster, fight) = fights.MaxBy(f => (f.Fight.Behind, f.Fight.Best));
                // a foe that only the best gear beats is said too (coordinator 2026-12-30: whoever takes the quest must know before he accepts)
                if (fight.Best < 50) AdviseFight(q, monster, AloneFrom(monster, level), level);
                // a little over half is still close: said as well, and the link then leads to one that stands alone (64201: 54 %, beside a golem 16 %)
                else if (fight.Behind < 60) AdviseFight(q, monster, AloneFrom(monster, level, ordinaryGear: true), level);
                if (fight.Best < 50 || fight.Behind < 50)
                    Add(q, "fight", fight.Best < 50 ? "stop" : "hard", $"{monster.Name} (level {monster.Level}, {monster.Hp} HP, attack {monster.Attack}, scene {monster.Scene}{(CompanyOf(monster).Count is > 0 and int more ? $", {more} more beside it" : "")}) at weapon skill {level}: won {fight.Best} % in the best gear, {fight.Behind} % in gear ten levels older (worst: {fight.Worst}){(fight.Best < 50 ? AloneWords(monster, level) : "")}");
                double each = Math.Max(SecondsOf(monster, fight, level) + InstanceBalanceTests.WalkPerPullSeconds, Wait(monster, land));
                seconds += each * count;
                how.Add($"{count} {monster.Name} at {each:0} s");
            }
        }
        var needs = q.Kind is QuestKind.Bring or QuestKind.Kill ? q.Requires.Count > 0 ? q.Requires.Select(i => (i.Name, Count: Math.Max(1, i.Amount))).ToList()
            : q.Kind == QuestKind.Bring && q.Item.Length > 0 ? [(q.Item, Math.Max(1, q.Count))] : [] : [];
        double silver = Math.Max(0, q.Fee);
        foreach ((string item, int count) in needs)
        {
            if (q.GiveItems.Any(i => i.Name == item && i.Amount >= count)) continue;
            QuestDrop? drop = q.Drops.Where(d => d.Item == item && d.ChancePercent > 0).MaxBy(d => d.ChancePercent);
            if (drop != null) continue;
            if (SourceOf(item, level) is not { } source) 
            {
                List<string> ways = Elsewhere(item, q, 0);
                if (ways.Count == 0) Add(q, "source", "stop", $"{count} {_data.NameOf(item)}: nobody and nothing gives it");
                else Add(q, "source", "note", $"{count} {_data.NameOf(item)}: {string.Join("; ", ways.Take(3))}{(ways.Count > 3 ? $" (+{ways.Count - 3})" : "")}");
                continue;
            }
            foreach ((string skill, int rank) in source.Skills)
                if (rank > Math.Max(captain.Level, captain.Skills.GetValueOrDefault(skill)) && !WildForQuest(q, item))
                {
                    QuestAdvice advice = AdviceOf(q);
                    if (rank > advice.SkillLevel) (advice.Article, advice.Skill, advice.SkillLevel) = (item, skill, rank);
                    Add(q, "skill", "hard", $"{_data.NameOf(item)} ({source.How}) takes {skill} {rank}; nothing before the quest asks for it");
                }
            seconds += source.Seconds * count;
            silver += source.Silver * count;
            if (source.Seconds * count >= 60) how.Add($"{count} {_data.NameOf(item)} from {source.How}: {source.Seconds * count / 60:0} min");
        }
        if (seconds > LongMinutes * 60) Add(q, "time", seconds > 3 * 3600 ? "hard" : "note", $"about {(seconds < 5400 ? $"{seconds / 60:0} min" : $"{seconds / 3600:0.0} h")}: {string.Join("; ", how)}");
        // silver: what the line has paid until then, in the first twenty levels; later a captain earns his own
        bool young = captain.Level <= 20 || CostNamed.Contains(q.Id);
        if (silver > captain.Silver && young && silver > 20 * Math.Max(1000, captain.Silver))
        {
            double step = Math.Pow(10, Math.Floor(Math.Log10(silver)) - 1);
            AdviceOf(q).Silver = (long)(Math.Ceiling(silver / step) * step); // two digits: the prices of a day are not the point
        }
        if (silver > captain.Silver && young && silver > 2000) Add(q, "silver", silver > 20 * Math.Max(1000, captain.Silver) ? "hard" : "note", $"costs {silver:N0} silver; the start and the line before it gave {captain.Silver:N0}");

        // the ship: the sailors, the hold, the attribute
        int tier = TierOf(q);
        ShipClass mine = _ships.FindClass(0, tier)!, first = _ships.FindClass(0, 0)!;
        if (q.Sailors > first.Sailors)
        {
            int needed = Enumerable.Range(0, Tiers).First(t => _ships.FindClass(0, t)!.Sailors >= q.Sailors);
            Add(q, "sailors", "said", $"asks for {q.Sailors} sailors; the first ship holds {first.Sailors}, his best by then {mine.Sailors}; {ShipWords(needed)} is the first with room (a full crew counts, and the text says the number his ship holds)");
        }
        if (q.MoveRequired > 0) Add(q, "ship", "note", $"needs Maneuverability {q.MoveRequired}; the offer waits for it");
        // what he must fetch can be handed in by parts, and quest articles weigh nothing (economy-1229): only what he is handed at the start counts
        float weight = q.GiveItems.Sum(i => ItemCatalog.Weight(i.Name) * Math.Max(1, i.Amount));
        if (weight > mine.Load) Add(q, "load", "hard", $"what he is handed at the start weighs {weight:N0}; his best ship by then carries {mine.Load}");
    }

    /// <summary>The Jute and Flax of a beginner's task grow for him whatever his Planting (ClientSession.QuestPlants).</summary>
    private static bool WildForQuest(QuestDefinition q, string item) => Crops070.ByCrop(item) != null && QuestBookPlants.Contains(q.Id);
    private static readonly int[] QuestBookPlants = [746];
    /// <summary>Above level 20 and yet its cost is said: 240 pays 9,400 silver for figureheads of 180,000 each (coordinator 2026-12-29: the
    /// pay stays, the offer names the cost).</summary>
    private static readonly int[] CostNamed = [240];

    // ---------------------------------------------------------------- the chains

    /// <summary>What a task has the player do, without the numbers: two of these in a row are the same work twice.</summary>
    public string TaskOf(QuestDefinition q) => q.Kind switch
    {
        QuestKind.Kill or QuestKind.Board => $"{q.Kind}: " + string.Join(", ", (q.Targets.Count > 0 ? q.Targets.Select(t => t.Name) : [_data.Monsters.TryGetValue(q.Target, out MonsterDefinition? m) ? m.Name : q.TargetName]).Order()),
        QuestKind.Bring when q.Requires.Count > 0 => "Bring: " + string.Join(", ", q.Requires.Select(i => _data.NameOf(i.Name)).Order()),
        QuestKind.Bring => "Bring: " + _data.NameOf(q.Item),
        QuestKind.Visit => "Visit: " + q.Scene,
        QuestKind.Dig => "Dig: " + q.Spot,
        QuestKind.Battle => "Battle: " + q.TargetName,
        _ => "",
    };

    private static string Words(string text) => string.Join(' ', text.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A stall that gives another article for the same voucher at each step.</summary>
    private static bool Exchange(QuestDefinition a, QuestDefinition b)
        => a.Kind == QuestKind.Bring && b.Kind == QuestKind.Bring && (b.Event.Length > 0 || a.RewardItems.Count > 0 && b.RewardItems.Count > 0 && a.RewardItems[0].Name != b.RewardItems[0].Name);

    public void CheckChains(IReadOnlyList<QuestDefinition> offered)
    {
        var ids = offered.Select(q => q.Id).ToHashSet();
        var after = offered.SelectMany(q => q.Prerequisites.Append(0).Where(ids.Contains).Select(p => (Before: p, Quest: q)))
            .Concat(offered.Where(q => ids.Contains(q.Next)).Select(q => (Before: q.Id, Quest: Book.Find(q.Next)!))).Distinct().ToList();
        foreach ((int before, QuestDefinition q) in after)
        {
            QuestDefinition previous = Book.Find(before)!;
            if (previous == q) continue;
            string task = TaskOf(q);
            if (task.Length > 0 && task == TaskOf(previous) && !q.Prerequisites.Any(id => id != before && Book.Find(id) is { } other && TaskOf(other) != task)) Add(q, "repeat", q.Repeatable || q.CooldownHours > 0 || Exchange(previous, q) || q.Count >= previous.Count * 2.5 ? "note" : "hard", $"the same task as {previous.Id} \"{previous.Name}\" just before it ({task})");
        }
        // chains: whatever hangs together by prerequisites and next steps
        var root = offered.ToDictionary(q => q.Id, q => q.Id);
        int Root(int id) { while (root[id] != id) id = root[id] = root[root[id]]; return id; }
        foreach ((int before, QuestDefinition q) in after) root[Root(before)] = Root(q.Id);
        foreach (var chain in offered.GroupBy(q => Root(q.Id)).Where(c => c.Count() > 1))
        {
            foreach (var same in chain.Where(q => Text(q).Length > 0).GroupBy(Text).Where(g => g.Count() > 1))
                Add(same.Last(), "text", same.Last().Event.Length > 0 ? "note" : "hard", $"says word for word what {string.Join(", ", same.SkipLast(1).Select(q => $"{q.Id} \"{q.Name}\""))} says: \"{Cut(same.Key)}\"");
        }
        // twins: the same giver sends out for the same thing twice, in tasks a player has side by side
        foreach (var same in offered.Where(q => q.Giver != 0 && TaskOf(q).Length > 0 && q.CooldownHours == 0 && q.Event.Length == 0).GroupBy(q => (q.Giver, Task: TaskOf(q))).Where(g => g.Count() > 1))
        {
            var list = same.OrderBy(q => q.Id).ToList();
            for (int i = 1; i < list.Count; i++)
                if (list[i].Next != list[i - 1].Id && list[i - 1].Next != list[i].Id && !list[i].Prerequisites.Contains(list[i - 1].Id) && Math.Abs(LevelOf(list[i]) - LevelOf(list[i - 1])) <= 12)
                    Add(list[i], "twin", "note", $"the same giver asks the same in {list[i - 1].Id} \"{list[i - 1].Name}\" ({same.Key.Task})");
        }
        foreach (var same in offered.Where(q => q.CooldownHours == 0 && LevelOf(q) <= 30).GroupBy(q => Plain(q.Name)).Where(g => g.Count() > 1))
        {
            var list = same.OrderBy(q => q.Id).ToList();
            foreach (QuestDefinition q in list.Skip(1).Where(q => TaskOf(q).Length > 0 && TaskOf(q) == TaskOf(list[0])))
                Add(q, "twin", "note", $"same name and same task as {list[0].Id} (givers {list[0].Giver} and {q.Giver})");
        }
    }

    private string Text(QuestDefinition q) => q.Journal.Length > 0 ? Words(q.Journal) : ClientText.For(context.Settings.ResourcePath).Resolve(q.OfferKey) is { Length: > 0 } own ? Words(own) : q.Offer is "" or "Will you help me?" ? "" : Words(q.Offer);
    private static string Plain(string name) => name.Trim().ToLowerInvariant();
    private static string Cut(string text) => text.Length <= 80 ? text : text[..80] + "...";

    // ---------------------------------------------------------------- the table

    private static readonly (string Check, string Means)[] Checks =
    [
        ("fight", "a captain of the level it is offered at, alone, in the best gear of his level with ten potions, wins fewer than half (stop) or fewer than four fifths (hard) of the simulated fights"),
        ("ship", "it needs a better ship than the chain or the level has led to (stop: the fight is lost in the ship he has)"),
        ("sailors", "it asks for more sailors than his ship holds"),
        ("load", "what he is handed at the start weighs more than his ship carries"),
        ("skill", "an article needs a gathering or craft rank above the level of the quest"),
        ("source", "an article has no source a captain of the quest's level has at once: where it comes from (stop: nowhere)"),
        ("silver", "it costs more silver than he has by then"),
        ("time", "it takes over 30 minutes (note) or over 3 hours (hard)"),
        ("repeat", "the same task with the same target twice in a row in one chain"),
        ("text", "two quests of one chain say the same"),
        ("twin", "a quest asks what another quest of the same giver or beginner's line asks too"),
    ];

    /// <summary>docs/quest-audit.md: the two lists in short.</summary>
    public static void WriteReport(string root)
    {
        static List<string[]> Rows(string path)
        {
            var rows = new List<string[]>();
            if (!File.Exists(path)) return rows;
            foreach (string line in File.ReadLines(path).Skip(1))
            {
                var cells = new List<string>();
                var cell = new StringBuilder();
                bool quoted = false;
                foreach (char c in line)
                    if (c == '"') quoted = !quoted;
                    else if (c == ',' && !quoted) { cells.Add(cell.ToString()); cell.Clear(); }
                    else cell.Append(c);
                cells.Add(cell.ToString());
                rows.Add([.. cells]);
            }
            return rows;
        }
        var quests = Rows(Path.Combine(root, "docs", "quest-audit-quests.csv"));
        var routes = Rows(Path.Combine(root, "docs", "quest-audit-routes.csv"));
        var text = new StringBuilder("# Quests and routes: what the program finds\n\n");
        text.Append("Written by `QuestAuditTests`, `RouteAuditTests` and `QuestPlayAuditTests` (set `VCO_WRITE_QUEST_AUDIT=1`); do not edit by hand. The whole lists:\n[quest-audit-quests.csv](quest-audit-quests.csv), [quest-audit-routes.csv](quest-audit-routes.csv) and, for what stands at the end of each link,\non the way to it and behind its doors, [quest-audit-play.csv](quest-audit-play.csv).\n\n");
        text.Append("\"stop\": cannot be done as it stands. \"hard\": can be done, but not in a sensible way. \"note\": worth knowing.\nThe fights, prices and times are a model (BossFightSim, SeaBattleSim, the drop and shop tables), not play.\n\n");
        text.Append("## Quests\n\n| Check | stop | said | hard | note | Meaning |\n|---|---|---|---|---|---|\n");
        foreach ((string check, string means) in Checks)
        {
            int Of(string grade) => quests.Count(r => r[4] == check && r[5] == grade);
            text.Append(CultureInfo.InvariantCulture, $"| {check} | {Of("stop")} | {Of("said")} | {Of("hard")} | {Of("note")} | {means} |\n");
        }
        text.Append("\n\"said\": it is so, and the offer and the Voyage Log say it.\n");
        foreach (string grade in new[] { "stop", "said", "hard" })
        {
            text.Append(CultureInfo.InvariantCulture, $"\n### {grade}\n\n| Quest | Name | Level | Check | What |\n|---|---|---|---|---|\n");
            foreach (string[] r in quests.Where(r => r[5] == grade)) text.Append(CultureInfo.InvariantCulture, $"| {r[0]} | {r[1].Replace("|", "/")} | {r[3]} | {r[4]} | {r[6].Replace("|", "/")} |\n");
        }
        text.Append("\n## Routes and marks\n\nFrom Athens (bounties: from the city of the board), on the client's own atlas and walk grids, from every way into the last scene.\n\n| Kind | stop | hard | note |\n|---|---|---|---|\n");
        foreach (var kind in routes.GroupBy(r => r[0]).OrderBy(g => g.Key, StringComparer.Ordinal))
            text.Append(CultureInfo.InvariantCulture, $"| {kind.Key} | {kind.Count(r => r[4] == "stop")} | {kind.Count(r => r[4] == "hard")} | {kind.Count(r => r[4] == "note")} |\n");
        text.Append("\n| Kind | Id | Name | What | Grade |\n|---|---|---|---|---|\n");
        foreach (string[] r in routes.Where(r => r[4] != "note")) text.Append(CultureInfo.InvariantCulture, $"| {r[0]} | {r[1]} | {r[2].Replace("|", "/")} | {r[5].Replace("|", "/")} | {r[4]} |\n");
        File.WriteAllText(Path.Combine(root, "docs", "quest-audit.md"), text.ToString());
    }

    /// <summary>A strong foe or a better ship the server tells of is no silent demand: such a finding becomes "said". The advice may be
    /// out by ten levels or one ship level, so that a change to a monster does not ask for a new table at once.</summary>
    public void MarkSaid(IReadOnlyDictionary<int, QuestAdvice> shipped)
    {
        for (int i = 0; i < Findings.Count; i++)
        {
            QuestFinding f = Findings[i];
            if ((f.Grade, f.Check) is not (("stop", "fight" or "ship") or ("hard", "fight" or "skill" or "silver")) || !shipped.TryGetValue(f.Quest, out QuestAdvice? says) || !Advice.TryGetValue(f.Quest, out QuestAdvice? is_)) continue;
            bool good = f.Check == "silver" ? says.Silver >= is_.Silver / 2 && says.Silver > 0 : f.Check == "skill" ? says.SkillLevel >= is_.SkillLevel - 5 : f.Check == "fight"
                ? says.Foe.Length > 0 && (says.Alone == 0 || is_.Alone > 0 && says.Alone >= is_.Alone - 10) && says.Party >= is_.Party - 5
                : says.Ship < 0 || is_.Ship >= 0 && says.Ship >= is_.Ship - 1;
            if (good) Findings[i] = f with { Grade = "said" };
        }
    }

    public static string Csv(IEnumerable<QuestFinding> findings)
    {
        static string Cell(string s) => s.IndexOfAny([',', '"', '\n']) < 0 ? s : "\"" + s.Replace("\"", "\"\"").Replace("\r", "").Replace("\n", " ") + "\"";
        var text = new StringBuilder("quest,name,category,level,check,grade,detail\n");
        foreach (QuestFinding f in findings) text.Append(CultureInfo.InvariantCulture, $"{f.Quest},{Cell(f.Name)},{Cell(f.Category)},{f.Level},{f.Check},{f.Grade},{Cell(f.Detail)}\n");
        return text.ToString();
    }
}
