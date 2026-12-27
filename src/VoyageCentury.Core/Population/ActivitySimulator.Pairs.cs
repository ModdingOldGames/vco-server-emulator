using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Two weapons for the bots (docs/bots.md "Two weapons"): a share of them, by profession (<see cref="BotProfession.PairPercent"/>),
/// means to hold a pistol beside its sword or falchion. Those train Shooting as a second weapon skill, hunting with a gun for a
/// while, and buy a pistol for the off hand once both skills are high enough, by the players' rules
/// (RecordProgress.MayHoldPair, rules.json Combat).
/// </summary>
public sealed partial class ActivitySimulator
{
    private const string Shooting = "SKILL_SHOT";

    /// <summary>Level of its blade from which a bot starts on the second weapon skill.</summary>
    public const int SecondSkillFrom = 25;

    /// <summary>A pistol for the off hand must have at least this share of the main weapon's attack, percent.</summary>
    public const int OffHandAttackPercent = 40;

    /// <summary>A one-handed blade may be this much weaker (percent of the two-handed one's attack) when it makes room for the pistol.</summary>
    public const int OneHandedAttackPercent = 85;

    /// <summary>Bots leave this many pistol lots at the auction house to the players.</summary>
    public const int PistolLotsLeft = 3;

    private bool Pairs(PopulationBot bot) => Plans && bot.Pair && bot.Weapon is "SKILL_SWORD" or "SKILL_FALCHION";

    /// <summary>The skills are there: the bot now wants a one-handed blade and a pistol.</summary>
    private bool PairReady(PopulationBot bot, CharacterRecord record)
        => Pairs(bot) && !bot.Training && _progress.SkillLevel(record, bot.Weapon) >= Data.Rules.Combat.OffHandSkillLevel
           && _progress.SkillLevel(record, Shooting) >= Data.Rules.Combat.OffHandSkillLevel;

    /// <summary>The skill whose weapon the bot carries now: its main one, or Shooting while it trains that.</summary>
    private string HeldWeaponSkill(PopulationBot bot, CharacterRecord record)
        => bot.Training && Pairs(bot) && _progress.SkillLevel(record, Shooting) > 0 ? Shooting : MainWeaponSkill(bot, record);

    /// <summary>What a new weapon of this skill has to beat; for a bot ready for two weapons a two-handed blade counts a little less.</summary>
    private int AttackToBeat(PopulationBot bot, CharacterRecord record, string skill)
    {
        if (_progress.FightSkill(record) != skill) return 0;
        int attack = _progress.WeaponAttack(record);
        return PairReady(bot, record) && _progress.WornWeapon(record) is { } worn && !ClientSession.OneHanded(worn) ? attack * OneHandedAttackPercent / 100 : attack;
    }

    private bool HandsFit(PopulationBot bot, CharacterRecord record, string item) => !PairReady(bot, record) || ClientSession.OneHanded(item);

    /// <summary>
    /// The weapon for the time until the next errand: a bot that means to hold two trains Shooting now and then until it is
    /// high enough. The weapon it does not carry waits in its warehouse. It only changes when it has or can buy one of the other kind.
    /// </summary>
    private void ChooseTraining(PopulationBot bot, CharacterRecord record, Random random)
    {
        bool train = Pairs(bot) && Wants();
        if (train == bot.Training) return;
        bot.Training = train;
        string skill = HeldWeaponSkill(bot, record);
        ItemStack? kept = record.Warehouse?.Values.Where(s => Holds(s, skill)).MaxBy(s => Worn(s, "AddAT"));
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
            int second = _progress.SkillLevel(record, Shooting), main = _progress.SkillLevel(record, bot.Weapon), goal = Data.Rules.Combat.OffHandSkillLevel;
            if (second == 0 || second >= goal || main < SecondSkillFrom) return false;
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

    /// <summary>A pistol for the off hand better than the one there: carried, from a shop or from the auction house.</summary>
    private void EquipOffHand(PopulationBot bot, CharacterRecord record, long at, Random random)
    {
        if (!PairReady(bot, record) || _progress.WornWeapon(record) is not { } main) return;
        int least = Math.Max(OffHandStat(record), _progress.WeaponAttack(record) * OffHandAttackPercent / 100 - 1);
        bool Fits(string item) => ItemCatalog.Text(item, "NeedSkill") == Shooting && MayWear(record, item) && _progress.MayHoldPair(record, main, item);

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
        List<AuctionLot> lots = GearLots(record).Where(lot => ItemCatalog.Text(lot.Item, "NeedSkill") == Shooting && ClientSession.OneHanded(lot.Item)).ToList();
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

    /// <summary>Damage a second and the share of it the off-hand pistol deals, against this monster (ClientSession.DualWield.cs: a
    /// loaded pistol fires in place of one swing; both hands' blows by the rules' percentages).</summary>
    private (double PerSecond, double OffHandShare) PairDamage(CharacterRecord record, MonsterDefinition monster, double mainBlow, double swing)
    {
        if (ClientSession.OffHandOf(record.Bags?.GetValueOrDefault(ViewId.Equipped)) is not { } pistol) return (mainBlow / swing, 0);
        CombatRuleSet combat = Data.Rules.Combat;
        double attack = combat.BaseAttack + combat.SkillAttack(Math.Max(1, _progress.SkillLevel(record, Shooting)))
            + Math.Min(Worn(pistol, "AddAT"), _progress.WeaponAttack(record) * combat.OffHandAttackCapPercent / 100);
        double hit = Math.Clamp(combat.BaseHitRatio + combat.HitBonus.GetValueOrDefault(Shooting) - monster.Dodge, combat.HitFloorPercent, 100) / 100.0;
        double shot = Math.Max(1, CombatRules.Raw(combat, (int)attack, monster.Defence) * combat.OffHandShotPercent / 100.0) * hit;
        double shots = 1 / Math.Max(swing, combat.OffHandReloadSeconds), swings = Math.Max(0, 1 / swing - shots);
        double main = swings * mainBlow * combat.PairDamagePercent / 100.0, off = shots * shot;
        return (main + off, off / (main + off));
    }

    /// <summary>The share of a kill the off-hand pistol did: each blow trains its own weapon's skill.</summary>
    private double OffHandShare(CharacterRecord record, MonsterDefinition prey)
    {
        if (OffHandStat(record) == 0) return 0;
        CombatRuleSet combat = Data.Rules.Combat;
        string skill = _progress.FightSkill(record);
        return PairDamage(record, prey, MainBlow(record, skill, prey), combat.AttackMilliseconds.GetValueOrDefault(skill, 1000) / 1000.0).OffHandShare;
    }
}
