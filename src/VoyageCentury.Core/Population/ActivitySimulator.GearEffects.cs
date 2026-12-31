using System.Collections.Concurrent;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// The six percent effects of worn gear (Data/GearEffects.cs) for the bots: in their fights as the averages of what
/// ClientSession rolls, and in the choice of gear as the attack or defence that would do the same.
/// </summary>
public sealed partial class ActivitySimulator
{
    /// <summary>The effects of a piece count at most this share of its own attack or defence, so a clearly better piece always wins.</summary>
    public const int EffectWorthPercent = 10;

    private readonly ConcurrentDictionary<int, MonsterDefinition?> _preyAt = [];

    /// <summary>What the worn gear gives of one effect, under its ceiling (ClientSession.GearEffect); one gear class may be left out.</summary>
    private int GearEffect(CharacterRecord record, string effect) => Data.Rules.Combat.GearEffect(effect, WornPoints(record, effect));

    private static int WornPoints(CharacterRecord record, string stat, int without = 0)
        => record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            ? ClientSession.StatGear(worn).Where(item => without == 0 || RecordProgress.GearClass(item.Name) != without).Sum(item => Worn(item, stat))
            : 0;

    private double RecoveryFactor(CharacterRecord record, string effect) => (100 + GearEffect(record, effect)) / 100.0;

    private double TakenFactor(CharacterRecord record)
        => GearEffects.TakenFactor(Data.Rules.Combat, GearEffect(record, GearEffects.Reduction), GearEffect(record, GearEffects.Parry));

    /// <summary>
    /// What a weapon (gear class 1), clothes or a hat are worth to this bot, in points of attack or defence: the piece's own, and for the
    /// percent effects the points that would change a fight with an ordinary monster of the bot's level as much, as far as the
    /// other worn pieces leave room under the ceilings. Recovery only breaks a tie. A piece without effects is worth its own points.
    /// </summary>
    public double GearWorth(CharacterRecord record, string item, IReadOnlyDictionary<string, int>? bonus, int gearClass)
    {
        string stat = gearClass == 1 ? "AddAT" : "AddDF";
        int own = GearEffects.Points(item, bonus, stat);
        if (!GearEffects.Any(item, bonus)) return own;
        CombatRuleSet combat = Data.Rules.Combat;
        int Room(string effect)
        {
            int others = WornPoints(record, effect, gearClass);
            return combat.GearEffect(effect, others + GearEffects.Points(item, bonus, effect)) - combat.GearEffect(effect, others);
        }
        double tie = (Room(GearEffects.HpRecovery) + Room(GearEffects.SpRecovery)) / 1000.0;
        int level = Math.Max(1, _progress.SkillLevel(record, _progress.FightSkill(record)));
        if (own <= 0 || PreyAt(level) is not { } prey) return own + tie;
        double gain = GearEffects.BlowFactor(combat, Room(GearEffects.Critical), Room(GearEffects.Damage))
                      / GearEffects.TakenFactor(combat, Room(GearEffects.Reduction), Room(GearEffects.Parry));
        int before = gearClass == 1 ? combat.BaseAttack + combat.SkillAttack(level) + own : WornPoints(record, stat, gearClass) + own;
        // the enemy's blows shrink with the defence, the bot's grow with the attack
        double Blow(int more) => gearClass == 1 ? CombatRules.Raw(combat, before + more, prey.Defence) : 1 / Math.Max(0.01, CombatRules.Raw(combat, prey.Attack, before + more));
        double most = own * EffectWorthPercent / 100.0, goal = Blow(0) * gain;
        int points = 0;
        while (points < most && Blow(points) < goal) points++;
        // between two whole points
        double step = points == 0 ? 0 : Blow(points) - Blow(points - 1);
        double worth = points == 0 ? 0 : step <= 0 || Blow(points) < goal ? points : points - 1 + (goal - Blow(points - 1)) / step;
        return own + Math.Min(most, worth) + tie;
    }

    private double GearWorth(CharacterRecord record, ItemStack copy, int gearClass) => GearWorth(record, copy.Name, copy.Bonus, gearClass);

    /// <summary>The worth of what the bot wears of a gear class, 0 for nothing.</summary>
    private double WornWorth(CharacterRecord record, int gearClass)
        => record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            ? (gearClass == 1 ? ClientSession.StatGear(worn).Where(item => ItemCatalog.Number(item.Name, "Kind") is >= 5 and <= 8) : worn.Values.Where(item => RecordProgress.GearClass(item.Name) == gearClass))
                .Select(item => GearWorth(record, item, gearClass)).DefaultIfEmpty(0).Max()
            : 0;

    /// <summary>A monster of the hunting grounds nearest to this level.</summary>
    private MonsterDefinition? PreyAt(int level)
        => _preyAt.GetOrAdd(level, at => _world.Grounds.SelectMany(ground => ground.Monsters).DistinctBy(monster => monster.Name)
            .OrderBy(monster => Math.Abs(monster.Level - at)).ThenBy(monster => monster.Level).ThenBy(monster => monster.Name, StringComparer.Ordinal).FirstOrDefault());
}
