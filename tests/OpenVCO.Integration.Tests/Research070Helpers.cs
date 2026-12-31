using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace OpenVCO.Integration.Tests;

/// <summary>Set-up helpers for the 0.70 research rules (professions by level, fleets inside guilds).</summary>
internal static class Research070Helpers
{
    /// <summary>A boss-fight fighter from a session as the server computes it: worn stats (active item skills not counted,
    /// they go in Skills and are used in the fight), potions, and Tornado Slash at its top level for a Sea Rover with a close
    /// combat weapon (the route's area stunt, as a level-120 player of the route has it).</summary>
    public static SimFighter Fighter(ServerContext context, ClientSession s, string role, bool potions = true, int? attackMs = null)
    {
        WorkStunt? tornado = s.Character.WorkRoute == 3 && s.FightingSkill() is not ("SKILL_SHOT" or "SKILL_HAND") ? WorkStuntCatalog.Find("WORK_USKILL_XFZ") : null;
        return new SimFighter
        {
            Name = s.Name, Role = role, MaxHp = s.MaxHp, MaxSp = s.MaxSp, Attack = s.Properties.Int("AT"), Defence = s.Properties.Int("DF"),
            Hit = s.Properties.Int("HitRatio"), Dodge = s.Properties.Int("DodgeRatio"),
            AttackMilliseconds = attackMs ?? context.Data.Rules.Combat.AttackMilliseconds.GetValueOrDefault(s.FightingSkill(), 700),
            DamageReducePercent = s.BuffEffect("DamageReducePercent") - s.BuffEffect("DamageTakenPercent"), BlowPercent = s.OwnBlowPercent, Stunner = role == "ranged",
            Potions = potions ? PotionSupply(context.Data) : [], PotionPulse = PotionPulse(context.Data, s),
            Skills = SimFighter.SkillsOf(s),
            AreaPercent = tornado == null ? 0 : s.TornadoPercent(tornado.MaxLevel), AreaSp = tornado?.SpCost ?? 0,
            AreaCooldownSeconds = tornado == null ? 0 : Math.Max(tornado.CooldownSeconds, 1), AreaRadius = ClientSession.TornadoRadius,
        };
    }

    /// <summary>Sets a skill's level directly (core skills in Character.Skills, others in LearnedSkills).</summary>
    public static void SetSkill(ServerContext context, ClientSession session, string key, int level)
    {
        int id = context.Data.Creation.Skills.IndexOf(key);
        if (id >= 0)
        {
            SkillEntry? entry = session.Character.Skills.FirstOrDefault(s => s.Id == id);
            if (entry == null) session.Character.Skills.Add(new SkillEntry { Id = id, Level = level });
            else entry.Level = level;
        }
        else session.Character.LearnedSkills[key] = level;
    }

    /// <summary>Sets the vocation (0.70 profession) level directly, without the level-up lines (gates, route points, HP).</summary>
    public static void SetVocation(ServerContext context, ClientSession session, int level)
    {
        session.Character.VocationExp = context.Data.Rules.Vocation.TotalAt(level);
        session.RefreshStats();
        session.RefreshWorkProperties();
    }

    /// <summary>Lasting HP potions, instant HP potions and lasting SP potions a fighter takes into an instance run.</summary>
    public const int HpPotionsCarried = 20, InstantPotionsCarried = 5, SpPotionsCarried = 20;

    /// <summary>The potion supply of a level-120 fighter: the strongest lasting HP potion, the strongest instant one and the
    /// strongest SP potion of the goods (GoodsDefinition, with the article's CoolingKind / CoolTime), HpPotionsCarried /
    /// InstantPotionsCarried / SpPotionsCarried of each (one bag slot a kind, bought before the run).</summary>
    public static List<SimPotion> PotionSupply(GameData data)
    {
        SimPotion Make(KeyValuePair<string, GoodsDefinition> pair, int carried) => new()
        {
            Name = pair.Key, Heal = pair.Value.Heal, Sp = pair.Value.Sp, Instant = pair.Value.Instant, Carried = carried,
            CoolingKind = ItemCatalog.Number(pair.Key, "CoolingKind"), CoolMilliseconds = ItemCatalog.Number(pair.Key, "CoolTime"),
        };
        var goods = data.Items.Goods.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList();
        var supply = new List<SimPotion>();
        if (goods.Where(p => p.Value.Heal > 0 && !p.Value.Instant).OrderByDescending(p => p.Value.Heal).FirstOrDefault() is { Key: not null } lasting)
            supply.Add(Make(lasting, HpPotionsCarried));
        if (goods.Where(p => p.Value.Heal > 0 && p.Value.Instant).OrderByDescending(p => p.Value.Heal).FirstOrDefault() is { Key: not null } instant)
            supply.Add(Make(instant, InstantPotionsCarried));
        if (goods.Where(p => p.Value.Sp > 0 && !p.Value.Instant).OrderByDescending(p => p.Value.Sp).FirstOrDefault() is { Key: not null } refresh)
            supply.Add(Make(refresh, SpPotionsCarried));
        return supply.Select(p => p.Fresh()).ToList();
    }

    /// <summary>A lasting potion's HP / SP a second for the session (ClientSession.PulsePotions).</summary>
    public static int PotionPulse(GameData data, ClientSession session)
        => data.Rules.Character.PotionPerSecond + data.Rules.Character.PotionPerHealingLevel * session.UniqueSkillLevel("US_HEAL");

    /// <summary>Founds a guild for the session on the server (relaxed founding rules, restored afterwards).</summary>
    public static Guild FoundGuild(ServerContext context, ClientSession session, string name)
    {
        GuildRules rules = context.Data.Rules.Guild;
        (int level, int fee, bool supporters) = (rules.FounderSkillLevel, rules.CreationFee, rules.RequireSupporters);
        try
        {
            rules.FounderSkillLevel = 1;
            rules.CreationFee = 1000;
            rules.RequireSupporters = false;
            session.SetMoney(session.Money + 1_000_000);
            GuildDirectory.OfferCreation(session, 0);
            GuildDirectory.Create(session, name, 3, "Test");
            return GuildDirectory.Find(context, name) ?? throw new InvalidOperationException($"guild {name} not founded");
        }
        finally
        {
            (rules.FounderSkillLevel, rules.CreationFee, rules.RequireSupporters) = (level, fee, supporters);
        }
    }
}
