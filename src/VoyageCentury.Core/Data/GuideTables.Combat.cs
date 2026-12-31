using System.Globalization;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

// Guide tables about land combat, PvP and instances (docs/guides/land-combat.md, pvp.md, instances.md).
public static partial class GuideTables
{
    /// <summary>The five land fighting skills, in the order the guides list them.</summary>
    private static readonly string[] CombatFightingSkills = ["SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];

    private static string CombatSeconds(int milliseconds) => (milliseconds / 1000.0).ToString("0.0#", CultureInfo.InvariantCulture) + " s";

    private static string CombatMetres(float metres) => metres.ToString("0.#", CultureInfo.InvariantCulture) + " m";

    private static string CombatSigned(int value) => value > 0 ? "+" + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);

    private static string CombatDay(int day) => ((DayOfWeek)Math.Clamp(day, 0, 6)).ToString();

    private static string CombatMinutes(int minutes) => minutes % 60 == 0
        ? $"{minutes / 60} h"
        : $"{minutes / 60} h {minutes % 60} min";

    // ------------------------------------------------------------------ land-combat.md

    /// <summary>The fighting skills: swing interval, reach against monsters and players, hit bonus, share of the armour's defence.</summary>
    [GuideTable("combat-weapons")]
    private static string CombatWeapons(Context context, string args)
    {
        CombatRuleSet combat = context.Rules.Combat;
        PvpRules pvp = context.Rules.Pvp;
        return Table(["Fighting skill", "Swing every", "Reach (monsters)", "Reach (players)", "Hit rating bonus", "Armour defence counted"],
            CombatFightingSkills.Select(skill => new object?[]
            {
                Link("skill", skill, context.Name(skill)),
                CombatSeconds(combat.AttackMilliseconds.GetValueOrDefault(skill, 700)),
                CombatMetres(combat.AttackReach.TryGetValue(skill, out float reach) ? reach : combat.MeleeReach),
                CombatMetres(skill == "SKILL_SHOT" ? pvp.ShootingReach : pvp.MeleeReach),
                CombatSigned(combat.HitBonus.GetValueOrDefault(skill)),
                $"{100 + combat.DefencePercent.GetValueOrDefault(skill)}%",
            }));
    }

    /// <summary>Average damage of one ordinary blow (before the random spread) for a few attack and defence values.</summary>
    [GuideTable("combat-damage")]
    private static string CombatDamage(Context context, string args)
    {
        CombatRuleSet combat = context.Rules.Combat;
        int[] defences = [0, 10, 25, 50, 100, 200, 400];
        int[] attacks = [5, 10, 25, 50, 100, 200, 400, 600];
        var header = new List<string> { "Your attack" };
        header.AddRange(defences.Select(d => "Defence " + d.ToString(CultureInfo.InvariantCulture)));
        var rows = new List<object?[]>();
        foreach (int attack in attacks)
        {
            var row = new List<object?> { attack };
            foreach (int defence in defences) row.Add(Math.Max(1, (int)Math.Round(CombatRules.Raw(combat, attack, defence))));
            rows.Add(row.ToArray());
        }
        return Table(header, rows);
    }

    /// <summary>The special skills (stunts) of the five fighting skills: use, top level, effect at level 1 and at the top level.</summary>
    [GuideTable("combat-stunts")]
    private static string CombatStunts(Context context, string args)
    {
        var inputs = new StuntEffects.Inputs(context.Rules, new ShipRules(), new EncounterRules(), 0);
        var rows = new List<object?[]>();
        foreach (string skill in CombatFightingSkills)
            foreach (UniqueSkillDefinition stunt in ClientSession.UniqueSkills.Where(d => d.Skill == skill).OrderBy(d => d.Key, StringComparer.Ordinal))
            {
                if (StuntEffects.For(stunt.Key, inputs) is not { } info) continue;
                rows.Add(
                [
                    Link("skill", stunt.Key, context.Name(stunt.Key)),
                    context.Name(skill),
                    stunt.Active ? $"{stunt.SpCost} SP, every {stunt.CooldownText(info.MaxLevel)}" : "passive",
                    info.MaxLevel,
                    info.Levels.Count > 0 ? info.Levels[0] : "",
                    info.Levels.Count > 1 ? info.Levels[^1] : "",
                ]);
            }
        return Table(["Special skill", "Skill", "Use", "Top level", "At level 1", "At top level"], rows);
    }

    /// <summary>How land monsters behave: aggro, chase, swing, flight, recovery, corpse, claim and respawn rules.</summary>
    [GuideTable("combat-monster-rules")]
    private static string CombatMonsterRules(Context context, string args)
    {
        CombatRuleSet combat = context.Rules.Combat;
        int fastest = 100 - combat.RespawnMinPercent;
        object?[][] rows =
        [
            ["An aggressive monster attacks you within", CombatMetres(combat.AggroRadius)],
            ["Outside the dungeons it gives up on you beyond", CombatMetres(combat.MonsterReach)],
            ["In a dungeon it follows you until it has not caught up with you for", combat.Follow.Seconds.ToString("0.#", CultureInfo.InvariantCulture) + " s"],
            ["Chase speed", combat.MonsterChaseSpeed.ToString("0.#", CultureInfo.InvariantCulture) + " m/s"],
            ["A monster strikes every", CombatSeconds(CombatRules.MonsterBlowPace(combat, combat.MonsterAttackMilliseconds))],
            ["A timid monster runs away below", $"{combat.FleeHpPercent}% HP, {CombatMetres(combat.FleeDistance)} away"],
            ["Out of a fight it recovers", $"10% of its HP every {context.Rules.Character.RegenerationSeconds} s"],
            ["Idle monsters wander up to", CombatMetres(combat.MonsterWanderRadius) + " from their spot"],
            ["Peaceful animals in the suburbs wander up to", CombatMetres(combat.SuburbAnimalWanderRadius) + " from their spot"],
            ["Your claim on a monster (yellow name) lasts", $"{combat.OwnershipSeconds} s after your last hit"],
            ["A corpse (and its spoils) stays", $"{combat.CorpseSeconds} s (some monsters longer)"],
            ["Respawn is faster with more players in the area", $"-{combat.RespawnPercentPerExtraPlayer}% per extra player, at most -{fastest}%"],
        ];
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>The first monsters around Athens (the hand-made beginner spawns): one row per kind and place.</summary>
    [GuideTable("combat-beginners")]
    private static string CombatBeginners(Context context, string args)
    {
        var kinds = context.Data.Monsters.Values
            .Where(m => m.Id < 1000 && !m.Guard && m.Boss.Length == 0 && m.SummonedBy.Length == 0)
            .GroupBy(m => (m.Name, m.Scene))
            .Select(g => g.OrderBy(m => m.Id).First())
            .OrderBy(m => m.Level).ThenBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Scene)
            .Take(30);
        return Table(["Monster", "Where", "Level", "HP", "Attack", "Defence", "Kill EXP", "Silver", "Attacks first"],
            kinds.Select(m => new object?[]
            {
                Link("monster", m.Id, m.Name),
                Link("scene", m.Scene, context.Scene(m.Scene)),
                m.Level,
                m.Hp,
                m.Attack,
                m.Defence,
                m.KillExp,
                m.GoldMax > m.Gold ? $"{Cell(m.Gold)}-{Cell(m.GoldMax)}" : Cell(m.Gold),
                m.Aggressive,
            }));
    }

    /// <summary>Debuffs land monsters put on you: who casts them, the chance per blow that lands, what they do.</summary>
    [GuideTable("combat-debuffs")]
    private static string CombatDebuffs(Context context, string args)
    {
        (string Who, string Key, int Chance, int Seconds)[] sources =
        [
            ("Venomous monsters (snakes, spiders, scorpions, toads, wasps...)", "ZhongDu1", ClientSession.MonsterPoisonPercent, 0),
            ("Crabs, turtles, frogs, slimes, jellyfish, octopus", "HuanMan1", ClientSession.MonsterSlowPercent, 0),
            ("Bosses and leaders", "BF0551", ClientSession.BossDebuffPercent, ClientSession.BossDebuffSeconds),
            ("Bosses and leaders", "BF0552", ClientSession.BossDebuffPercent, ClientSession.BossDebuffSeconds),
            ("Bosses and leaders", "BF0559", ClientSession.BossDebuffPercent, ClientSession.BossDebuffSeconds),
            ("Bosses and leaders", "BF0553", ClientSession.BossDebuffPercent, ClientSession.BossStunSeconds),
        ];
        var rows = new List<object?[]>();
        foreach ((string who, string key, int chance, int seconds) in sources)
        {
            if (context.Data.Buffs.Find(key) is not { } buff) continue;
            bool boss = seconds > 0;
            rows.Add(
            [
                who,
                buff.Title,
                buff.Text,
                boss ? $"{seconds} s" : $"{buff.Seconds} s",
                boss ? $"{chance}% of blows (one of the four)" : $"{chance}% of blows",
            ]);
        }
        return Table(["Cast by", "Debuff", "Effect", "Lasts", "Chance"], rows);
    }

    // ------------------------------------------------------------------ pvp.md

    /// <summary>The player-versus-player rules and their numbers.</summary>
    [GuideTable("pvp-rules")]
    private static string PvpRuleTable(Context context, string args)
    {
        PvpRules pvp = context.Rules.Pvp;
        object?[][] rows =
        [
            ["Newcomer protection: no PvP either way below total skill level", pvp.ProtectedBelowLevel],
            ["Reach of a blow / a shot at a player", $"{CombatMetres(pvp.MeleeReach)} / {CombatMetres(pvp.ShootingReach)}"],
            ["Attacking an innocent (blue) captain makes you", $"Pink (notoriety {pvp.PinkNotoriety})"],
            ["Killing an innocent captain makes you", $"Red (notoriety {pvp.RedNotoriety}), +{pvp.NotorietyPerMurder} per further murder"],
            ["Wanted as a pirate from notoriety", pvp.PirateAtNotoriety],
            ["Notoriety fades by 1 every", $"{CombatMinutes(pvp.NotorietyDecayMinutes)} online (not in prison)"],
            ["Attacking a blue captain of lower reputation costs", $"{pvp.AttackReputationPercent}% of the reputation gap"],
            ["A player killed by a player loses", $"{pvp.KillReputationDestroyedPercent}% of reputation, then {pvp.KillReputationTransferPercent}% of the rest to the killer"],
            ["Resipiscence turns a Pink name Blue after", $"{pvp.ResipiscenceSeconds / 60.0:0.#} min standing still, unattacked"],
            ["A Pink name is forgiven by a priest at once for", $"{Cell(pvp.ConfessionFee)} silver"],
            ["Prison terms count", "online time only"],
            ["Smallest reward you can put on a head", $"{Cell(pvp.MinimumBounty)} silver"],
            ["A duel lasts at most", $"{pvp.DuelSeconds} s"],
            ["A duellist who runs further than this loses", CombatMetres(pvp.DuelLeash)],
        ];
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>Prison terms by notoriety at the arrest (PvpRules.PrisonMinutes).</summary>
    [GuideTable("pvp-prison")]
    private static string PvpPrison(Context context, string args)
    {
        PvpRules pvp = context.Rules.Pvp;
        return Table(["Notoriety when arrested", "Counted murders", "Prison term"],
            Enumerable.Range(1, 6).Select(notoriety =>
            {
                int murders = PvpRules.Murders(pvp, notoriety);
                return new object?[] { notoriety, notoriety < pvp.RedNotoriety ? "none (attack only)" : murders.ToString(CultureInfo.InvariantCulture), CombatMinutes(PvpRules.PrisonMinutes(pvp, murders)) };
            }));
    }

    /// <summary>The city guards (suburb gates and town posts).</summary>
    [GuideTable("pvp-guards")]
    private static string PvpGuards(Context context, string args)
    {
        PvpRules pvp = context.Rules.Pvp;
        object?[][] rows =
        [
            ["Level", pvp.GuardLevel],
            ["HP", pvp.GuardHp],
            ["Attack / defence", $"{Cell(pvp.GuardAttack)} / {Cell(pvp.GuardDefence)}"],
            ["Hit / dodge rating", $"{Cell(pvp.GuardHit)} / {Cell(pvp.GuardDodge)}"],
            ["Spots wanted captains within", CombatMetres(pvp.GuardSight)],
            ["Shoots from", CombatMetres(pvp.GuardShotReach)],
            ["A pikeman (Korea) thrusts from", CombatMetres(context.Rules.Combat.MeleeReach)],
            ["Gives up a chase this far from his post", CombatMetres(pvp.GuardLeash)],
            ["Back after being killed", $"{pvp.GuardRespawnSeconds} s"],
        ];
        return Table(["Guard", "Value"], rows);
    }

    // ------------------------------------------------------------------ companies.md

    /// <summary>The ranks of one company (companies.json): title, skills and standing.</summary>
    [GuideTable("company-ranks")]
    private static string CompanyRanks(Context context, string args)
    {
        CompanyDefinition company = CompanyBook.For(context.Settings).Find(args.Trim())!;
        string second = company.SecondSkill == "WEAPON" ? "Best weapon skill" : context.Name(company.SecondSkill);
        return Table(["Rank", "Title", context.Name(company.MainSkill), second, "Standing"],
            company.Ranks.Select((r, i) => new object?[] { i + 1, r.Title, r.Main, r.Second, r.Standing }));
    }

    // ------------------------------------------------------------------ instances.md

    /// <summary>The land instances: way in, floors, entry rules, ticket, copy lifetime.</summary>
    [GuideTable("instances-list")]
    private static string InstancesList(Context context, string args)
    {
        InstanceData data = InstanceData.Load(context.Settings, context.Data.Scenes);
        return Table(["Instance", "Way in", "Floors", "Level", "Party", "Ticket", "Floor bosses also drop (your own copy)", "Copy closes after"],
            // the rooms of the companies' stories close with their task: nothing to plan for
            data.Instances.Where(i => i.LifetimeMinutes > 0).Select(i =>
            {
                string what = i.Skill.Length > 0 ? context.Name(i.Skill) : "Profession";
                string level = i.MaxLevel > 0 ? $"{what} {i.MinLevel}-{i.MaxLevel}" : $"{what} {i.MinLevel}+";
                string party = (i.TeamRequired ? "team of 2" : "alone or a team") + (i.TeamMax > 0 ? $", up to {i.TeamMax}" : "");
                string ticket = "";
                if (i.EntryItem.Length > 0)
                {
                    ticket = Link("item", i.EntryItem, context.Name(i.EntryItem));
                    if (context.Data.Items.Goods.TryGetValue(i.EntryItem, out GoodsDefinition? goods) && goods.Price > 1)
                        ticket += $" ({Cell(goods.ShopPrice > 0 ? goods.ShopPrice : goods.Price)} silver{(i.ConsumeEntryItem ? ", used up" : "")})";
                }
                return new object?[]
                {
                    i.Name,
                    Link("scene", i.Entry, context.Scene(i.Entry)),
                    i.Floors.Count,
                    level,
                    party,
                    ticket.Length > 0 ? ticket : "none",
                    i.FloorBossLoot.Count > 0
                        ? string.Join(", ", i.FloorBossLoot.Select(d => Link("item", d.Item, context.Name(d.Item)) + $" ({d.ChancePercent}%)"))
                        : "",
                    $"{i.LifetimeMinutes} min",
                };
            }));
    }

    /// <summary>The instance floor bosses with their tricks (research070.json Bosses, the monsters that carry them).</summary>
    [GuideTable("instances-bosses")]
    private static string InstancesBosses(Context context, string args)
    {
        Research070Rules research = context.Data.Research070;
        InstanceData instances = InstanceData.Load(context.Settings, context.Data.Scenes);
        var bosses = context.Data.Monsters.Values
            .Where(m => m.Boss.Length > 0 && research.Boss(m.Boss) != null)
            .OrderBy(m => m.Scene).ThenByDescending(m => m.Hp).ThenBy(m => m.Id);
        return Table(["Floor", "Boss", "Level", "HP", "What it does"],
            bosses.Select(m => new object?[]
            {
                Link("scene", m.Scene, context.Scene(m.Scene)),
                Link("monster", m.Id, m.Name),
                m.Level,
                m.Hp,
                CombatBossTricks(research.Boss(m.Boss)!, instances.Of(m.Scene)?.MonsterHpPercent ?? 100),
            }));
    }

    /// <summary>The boss's tricks; the helpers' HP as the floor has them (InstanceDefinition.MonsterHpPercent).</summary>
    private static string CombatBossTricks(BossRule rule, int hpPercent = 100)
    {
        var parts = new List<string>();
        int summonHp = (int)((long)rule.SummonHp * Math.Max(1, hpPercent) / 100);
        if (rule.SummonCount > 0 && !rule.SummonOnDeath && rule.SummonEverySeconds > 0)
            parts.Add($"calls {rule.SummonCount} helpers every {rule.SummonEverySeconds} s"
                + (rule.SummonBelowPercent < 100 ? $" once below {rule.SummonBelowPercent}% HP" : "")
                + (summonHp > 0 ? $" ({Cell(summonHp)} HP each)" : ""));
        if (rule.SummonOnDeath)
            parts.Add("rises again when it falls" + (summonHp > 0 ? $" ({Cell(summonHp)} HP)" : "")
                + (rule.DefenceLoss > 0 ? $"; the party loses {Cell(rule.DefenceLoss)} defence for {rule.DefenceLossSeconds} s" : ""));
        if (rule.ExecuteBelowHp > 0) parts.Add($"a blow on a target below {Cell(rule.ExecuteBelowHp)} HP kills");
        if (rule.AoePerSecond > 0 && rule.AoeEverySeconds > 0)
            parts.Add($"every {rule.AoeEverySeconds} s a storm of {Cell(rule.AoePerSecond)} HP a second for {rule.AoeSeconds} s within "
                + $"{CombatMetres(rule.AoeRadius)}, after a {rule.AoeWarningSeconds} s warning{(rule.AoeInterruptible ? "; a stun in the warning breaks it" : "")}");
        if (rule.SilenceSeconds > 0) parts.Add($"the storm silences for {rule.SilenceSeconds} s");
        if (rule.SleepSeconds > 0) parts.Add($"puts its target to sleep for {rule.SleepSeconds} s after each storm");
        return parts.Count == 0 ? "a plain, very strong fight" : string.Join("; ", parts);
    }

    /// <summary>Instance quests by id (args: quest ids): giver, levels, repeat, rewards.</summary>
    [GuideTable("instances-quests")]
    private static string InstancesQuests(Context context, string args)
    {
        var rows = new List<object?[]>();
        foreach (string word in args.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) || context.Quests.Find(id) is not { } quest) continue;
            string giver = context.Data.Npcs.TryGetValue(quest.Giver, out NpcDefinition? npc) ? Link("npc", npc.Id, npc.Label) : "";
            string levels = quest.MaxLevel > 0 ? $"{(quest.MinLevel > 0 ? quest.MinLevel : 1)}-{quest.MaxLevel}"
                : quest.MinLevel > 0 ? $"{quest.MinLevel}+"
                : "";
            var rewards = new List<string>();
            if (quest.Experience > 0)
                rewards.Add($"{Cell(quest.Experience)} {(quest.Skill is "" or "PROFESSION" ? "profession" : context.Name(quest.Skill))} EXP");
            if (quest.Gold > 0) rewards.Add($"{Cell(quest.Gold)} silver");
            foreach (QuestItem item in quest.RewardItems)
                rewards.Add((item.Amount > 1 ? $"{item.Amount} x " : "") + Link("item", item.Name, context.Name(item.Name)));
            rows.Add(
            [
                Link("quest", quest.Id, quest.Name),
                giver,
                levels,
                quest.CooldownHours > 0 ? $"every {quest.CooldownHours} h" : "once",
                rewards.Count > 0 ? string.Join(", ", rewards) : "",
            ]);
        }
        return Table(["Quest", "Given by", "Profession level", "Repeat", "Reward"], rows);
    }

    /// <summary>The arena events: queue matches, the Honor and Glory cups, the Roman Arena.</summary>
    [GuideTable("instances-arenas")]
    private static string InstancesArenas(Context context, string args)
    {
        ArenaRules070 arenas = context.Data.Research070.Arenas;
        string teams = string.Join(" or ", arenas.Glory.TeamSizes.Where(n => n >= ArenaDirectory.TeamMin).Select(n => $"{n} v {n}"));
        object?[][] rows =
        [
            [
                "Arena match", "any time (queue at the Arena Manager)", "anyone, 1 v 1, land or sea",
                $"best of {ArenaDirectory.DefaultSoloRounds} rounds; {ArenaDirectory.DefaultPrepSeconds} s to prepare, {ArenaDirectory.MatchSeconds / 60} min a round; time-out: more damage wins",
                $"win {ArenaDirectory.WinPoints} arena points and {Cell(ArenaDirectory.WinSilver)} silver; a loss gives {ArenaDirectory.LosePoints}",
            ],
            [
                "Team match", "any time (party leader queues)", $"parties of the same size, {teams}",
                "knocked-out fighters leave; the last side standing wins; time-out: more damage wins",
                $"each winner {ArenaDirectory.TeamWinPoints} arena points and {Cell(ArenaDirectory.WinSilver)} silver",
            ],
            [
                "Honor Arena cup (solo)", $"land {CombatDay(arenas.Honor.LandDay)} {arenas.Honor.LandHour:00}:00, sea {CombatDay(arenas.Honor.SeaDay)} {arenas.Honor.SeaHour:00}:00",
                $"profession level {arenas.Honor.MinLevel}+, {Cell(arenas.Honor.Fee)} silver fee (back if you withdraw before the start)",
                $"knock-out bracket of up to {ArenaDirectory.CupMaxEntrants}, seeded by arena points; matches as above",
                $"champion {ArenaDirectory.CupChampionPoints} points + {Cell(ArenaDirectory.CupChampionSilver)} silver, runner-up {ArenaDirectory.CupRunnerUpPoints} + {Cell(ArenaDirectory.CupRunnerUpSilver)}, semi-finalists {ArenaDirectory.CupSemiPoints}",
            ],
            [
                "Glory Arena cup (teams)", string.Join(" and ", arenas.Glory.Days.Select(CombatDay)) + $" {arenas.Glory.Hour:00}:00",
                $"parties, {teams}", $"knock-out bracket of up to {ArenaDirectory.CupMaxEntrants}",
                $"as the Honor cup, for every member of the party",
            ],
            [
                "Roman Arena", string.Join(", ", arenas.Roman.Days.Select(CombatDay)) + $" {arenas.Roman.StartHour:00}:00-{arenas.Roman.EndHour:00}:00",
                "anyone on foot", "free-for-all; a knocked-out fighter gets up elsewhere in the arena; most knock-outs wins, a tie goes to the lower land combat skills",
                $"title {arenas.Roman.Title} and {Cell(ArenaDirectory.RomanChampionSilver)} silver",
            ],
        ];
        return Table(["Event", "When", "Who", "How it is fought", "Reward"], rows);
    }
}
