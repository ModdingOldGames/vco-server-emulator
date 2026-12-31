using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Two weapons for the bots (docs/bots.md "Two weapons"): a share of them, by profession (<see cref="BotProfession.PairPercent"/>),
/// means to hold a second one-handed weapon (<see cref="BotProfession.SecondWeapon"/>) beside its sword, falchion or pistol. Those
/// train a second weapon skill, hunting with such a weapon for a while (a blade of the main weapon's own kind needs none), and buy
/// the pistol or blade for the off hand once both skills are high enough, by the players' rules
/// (RecordProgress.MayHoldPair, rules.json Combat).
/// </summary>
public sealed partial class ActivitySimulator
{
    private const string Shooting = "SKILL_SHOT";

    /// <summary>The level of both weapon skills from which bots hold two weapons.</summary>
    private int PairLevel => Math.Max(Data.Rules.Combat.OffHandSkillLevel, Data.Rules.Combat.OffHandBotSkillLevel);

    /// <summary>Level of its blade from which a bot starts on the second weapon skill, earlier when bots pair earlier.</summary>
    public const int SecondSkillFrom = 25;

    /// <summary>A pistol for the off hand must have at least this share of the main weapon's attack, percent.</summary>
    public const int OffHandAttackPercent = 40;

    /// <summary>A one-handed blade may be this much weaker (percent of the two-handed one's attack) when it makes room for the pistol.</summary>
    public const int OneHandedAttackPercent = 85;

    /// <summary>Bots leave this many lots of pistols, and of off-hand blades, at the auction house to the players.</summary>
    public const int PistolLotsLeft = 3;

    /// <summary>The skill of the second weapon this bot means to hold.</summary>
    private string Second(PopulationBot bot, CharacterRecord record)
        => bot.Second.Length > 0 ? bot.Second : BotProfession.SecondWeapon(bot, OffHandStat(record) > 0 && OffHandSkill(record) == Shooting ? 100 : _progress.SkillLevel(record, Shooting));

    private static string OffHandSkill(CharacterRecord record)
        => ClientSession.OffHandOf(record.Bags?.GetValueOrDefault(ViewId.Equipped)) is { } off ? ClientSession.WeaponSkill(off.Name) : "";

    private static bool HoldsBlade(CharacterRecord record)
        => ClientSession.OffHandOf(record.Bags?.GetValueOrDefault(ViewId.Equipped)) is { } off && ClientSession.OneHandedBlade(off.Name);

    private bool Pairs(PopulationBot bot) => Plans && bot.Pair && bot.Weapon is "SKILL_SWORD" or "SKILL_FALCHION" or Shooting;

    /// <summary>The skills are there: the bot now wants a one-handed blade and a weapon for the off hand.</summary>
    private bool PairReady(PopulationBot bot, CharacterRecord record)
        => Pairs(bot) && !bot.Training && _progress.SkillLevel(record, bot.Weapon) >= PairLevel
           && _progress.SkillLevel(record, Second(bot, record)) >= SecondSkillGoal(Second(bot, record));

    /// <summary>How far a bot trains its second weapon skill: to the level a pair asks for, or to that of the first one-handed weapon the
    /// shops have for it (axes: the Panheaded Axe, 61).</summary>
    private int SecondSkillGoal(string skill)
        => Math.Max(PairLevel, _world.Weapons.Where(w => w.Skill == skill && ClientSession.OneHanded(w.Item) && w.Attack >= 5).Select(w => w.Level).DefaultIfEmpty(0).Min());

    /// <summary>The skill whose weapon the bot carries now: its main one, or the second while it trains that.</summary>
    private string HeldWeaponSkill(PopulationBot bot, CharacterRecord record)
        => bot.Training && Pairs(bot) && _progress.SkillLevel(record, Second(bot, record)) > 0 ? Second(bot, record) : MainWeaponSkill(bot, record);

    /// <summary>What a new weapon of this skill has to beat; for a bot ready for two weapons a two-handed blade counts a little less.</summary>
    private double AttackToBeat(PopulationBot bot, CharacterRecord record, string skill)
    {
        if (_progress.FightSkill(record) != skill) return 0;
        double attack = WornWorth(record, 1);
        return PairReady(bot, record) && _progress.WornWeapon(record) is { } worn && !ClientSession.OneHanded(worn) ? Math.Floor(attack * OneHandedAttackPercent / 100) : attack;
    }

    private bool HandsFit(PopulationBot bot, CharacterRecord record, string item) => !PairReady(bot, record) || ClientSession.OneHanded(item);

    /// <summary>
    /// The weapon for the time until the next errand: a bot that means to hold two trains the second skill now and then until it is
    /// high enough. The weapon it does not carry waits in its warehouse. It only changes when it has or can buy one of the other kind.
    /// </summary>
    private void ChooseTraining(PopulationBot bot, CharacterRecord record, Random random)
    {
        bool train = Pairs(bot) && Wants();
        if (train == bot.Training) return;
        bot.Training = train;
        string skill = HeldWeaponSkill(bot, record);
        ItemStack? kept = record.Warehouse?.Values.Where(s => Holds(s, skill)).MaxBy(s => GearWorth(record, s, 1));
        bool carried = record.Items?.Values.Any(s => Holds(s, skill)) == true;
        if (_progress.FightSkill(record) == skill && _progress.WornWeapon(record) != null) return;
        if ((kept == null && !carried && NextWeapon(bot, record) == null) || !PutAway())
        {
            bot.Training = !train;
            return;
        }
        if (kept == null) return; // WearBestCarried or NextWeapon follow in the same errand
        record.Warehouse!.Remove(record.Warehouse.First(pair => ReferenceEquals(pair.Value, kept)).Key);
        SellOff(record, _progress.Wear(record, kept.Name, kept));

        bool Wants()
        {
            if (Second(bot, record) == bot.Weapon) return false;
            int second = _progress.SkillLevel(record, Second(bot, record)), main = _progress.SkillLevel(record, bot.Weapon), goal = SecondSkillGoal(Second(bot, record));
            if (second == 0 || second >= goal || main < Math.Min(SecondSkillFrom, PairLevel)) return false;
            return main >= goal ? random.Next(3) < 2 : second < main - 10 && random.Next(2) == 0;
        }

        bool Holds(ItemStack stack, string weapon)
            => stack.Amount == 1 && ItemCatalog.Number(stack.Name, "Kind") is >= 5 and <= 8 && ItemCatalog.Text(stack.Name, "NeedSkill") == weapon && MayWear(record, stack.Name);

        bool PutAway()
        {
            _progress.EnsureBags(record);
            Dictionary<int, ItemStack> worn = record.Bags![ViewId.Equipped];
            if (ClientSession.MainWeapon(worn) is not { } old) return true;
            int free = Enumerable.Range(1, BagSpace.Capacity(record)).FirstOrDefault(slot => !record.Items!.ContainsKey(slot));
            if (free == 0) return false;
            int cell = worn.First(pair => ReferenceEquals(pair.Value, old)).Key;
            record.Items![free] = old;
            if (!_progress.Store(record, free))
            {
                record.Items.Remove(free);
                return false;
            }
            worn.Remove(cell);
            return true;
        }
    }

    private static int OffHandStat(CharacterRecord record) => ClientSession.OffHandOf(record.Bags?.GetValueOrDefault(ViewId.Equipped)) is { } off ? Worn(off, "AddAT") : 0;

    /// <summary>A pistol or blade for the off hand better than the one there: carried, from a shop or from the auction house.</summary>
    private void EquipOffHand(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        if (!PairReady(bot, record) || _progress.WornWeapon(record) is not { } main) return;
        int least = Math.Max(OffHandStat(record), _progress.WeaponAttack(record) * OffHandAttackPercent / 100 - 1);
        string second = Second(bot, record);
        bool Fits(string item) => ItemCatalog.Text(item, "NeedSkill") == second && MayWear(record, item) && _progress.MayHoldPair(record, main, item);

        if (record.Items?.Values.Where(s => s.Amount > 0 && Fits(s.Name) && Worn(s, "AddAT") > least).MaxBy(s => Worn(s, "AddAT")) is { } carried)
        {
            if (ItemQuality.Distinct(carried)) RemoveStack(record, carried);
            else _progress.RemoveItem(record, carried.Name, 1);
            Hold(carried.Name, carried);
            bot.Note($"put a {Data.NameOf(carried.Name)} into the off hand", at);
            least = OffHandStat(record);
        }
        long budget = (long)(Purse(bot, record) * 0.25);
        var offers = _world.Weapons.Where(w => w.Price <= budget && w.Attack > least && Fits(w.Item)).Select(w => new GearOffer(w.Item, w.Price, w.Attack, null)).ToList();
        List<AuctionLot> lots = GearLots(record).Where(lot => ItemCatalog.Text(lot.Item, "NeedSkill") == second && ClientSession.OneHanded(lot.Item)).ToList();
        if (lots.Count > PistolLotsLeft)
            offers.AddRange(lots.Where(lot => lot.Price <= budget && LotStat(lot, "AddAT") > least && Fits(lot.Item)).Select(lot => new GearOffer(lot.Item, lot.Price, LotStat(lot, "AddAT"), lot)));
        if (Pick(offers, random) is not { } offer) return;
        Hold(offer.Item, Pay(record, offer, at));
        bot.GearBought++;
        bot.Note($"bought a {Data.NameOf(offer.Item)} for the off hand{(offer.Lot != null ? " at the auction house" : "")}", at);

        void Hold(string item, ItemStack? copy)
        {
            if (_progress.WearOffHand(record, item, copy, out string? removed) && removed != null) SellOff(record, [removed]);
        }
    }

    /// <summary>Damage a second of both hands against this monster (ClientSession.DualWield.cs: a
    /// loaded pistol fires in place of one swing, a blade strikes after every OffHandBladeEvery-th; both hands' blows by the rules' percentages).</summary>
    private double PairDamage(CharacterRecord record, MonsterDefinition monster, double mainBlow, double swing)
    {
        CombatRuleSet combat = Data.Rules.Combat;
        int damage = GearEffect(record, GearEffects.Damage);
        mainBlow *= GearEffects.BlowFactor(combat, GearEffect(record, GearEffects.Critical), damage);
        if (ClientSession.OffHandOf(record.Bags?.GetValueOrDefault(ViewId.Equipped)) is not { } pistol) return mainBlow / swing;
        bool blade = ClientSession.OneHandedBlade(pistol.Name);
        string second = ItemCatalog.Text(pistol.Name, "NeedSkill");
        double attack = combat.BaseAttack + combat.SkillAttack(Math.Max(1, _progress.SkillLevel(record, second))) + Worn(pistol, "AddAT");
        double hit = Math.Clamp(combat.BaseHitRatio + combat.HitBonus.GetValueOrDefault(second) - monster.Dodge, combat.HitFloorPercent, 100) / 100.0;
        if (blade)
        {
            double share = combat.OffHandBladePercent * (ClientSession.Heavy(pistol.Name) ? combat.HeavyWeaponPercent : 100) / 100.0;
            double round = combat.OffHandBladeEvery * swing + combat.OffHandBladeMilliseconds / 1000.0;
            double mains = combat.OffHandBladeEvery * mainBlow * combat.PairDamagePercent / 100.0 / round;
            double cut = Math.Max(1, CombatRules.Raw(combat, (int)attack, monster.Defence) * share / 100.0) * hit * (100 + damage) / 100.0 / round; // only its skill's own passive makes a cut critical
            return mains + cut;
        }
        double shot = Math.Max(1, CombatRules.Raw(combat, (int)attack, monster.Defence) * combat.OffHandShotPercent / 100.0) * hit * (100 + damage) / 100.0; // an automatic shot never is a critical hit
        double shots = 1 / Math.Max(swing, combat.OffHandReloadSeconds), swings = Math.Max(0, 1 / swing - shots);
        double main = swings * mainBlow * combat.PairDamagePercent / 100.0, off = shots * shot;
        return main + off;
    }

    /// <summary>The players' rule for weapons of two schools (ClientSession.PairExperience): half of the kill for each skill, each with its
    /// own level gap and held to its own level when it is far below the other.</summary>
    private void PairExperience(CharacterRecord record, string main, string off, MonsterDefinition prey)
    {
        long whole = KillExperience(prey, Skills), second = whole * Math.Clamp(Skills.PairSecondExperiencePercent, 0, 100) / 100;
        int mainLevel = _progress.SkillLevel(record, main), offLevel = _progress.SkillLevel(record, off);
        Gain(main, whole - second, mainLevel, offLevel);
        Gain(off, second, offLevel, mainLevel);

        void Gain(string skill, long part, int level, int other)
            => _progress.GainExperience(record, skill, Skills.PairPart(part, level, other, 2 * BountyDirectory.Of(_context).WildAt(level).KillExp, whole)
                * Skills.LevelGapPercent(level, prey.Level) / 100, vocationShare: false);
    }
}
