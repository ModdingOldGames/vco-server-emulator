using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Two weapons (owner 2026-12-26, any one-handed weapon in either hand since 2026-12-29; docs/design/dual-wielding.md). The weapon in cell 1
/// is the main hand's: his stance, swing time and reach. The weapon in ViewId.OffHandSlot is the off hand's. One rule for every pair:
/// <list type="bullet">
/// <item>What a weapon gives its blow, attack and hit, counts in its own blows and in the special skills of its school. What it gives its
/// bearer (health, SP, dodge, defence, load, percent effects, item skills) counts from both.</item>
/// <item>A blade in the off hand strikes after every OffHandBladeEvery-th blow of the main hand; the next main blow waits
/// OffHandBladeMilliseconds for it, so the right arm rests while the left one strikes.</item>
/// <item>A pistol in the off hand fires when it is loaded (OffHandReloadSeconds), in place of one swing. It may miss and is never critical.
/// A shot of a special skill takes the place of a swing too and restarts the reload.</item>
/// <item>The price is the same for every pair (rules.json Combat, Pair...): main blows, special skills and armour count a share.</item>
/// <item>Each blow wears the weapon that dealt it; weapons of two schools share its experience half and half (PairExperience); passives for one weapon count for that weapon's blows. A special skill that
/// both weapons know is the main hand's.</item>
/// </list>
/// 0.70 knows no second weapon; every number is Reborn's own (rules.json Combat, docs/values/rules.csv).
/// </summary>
public sealed partial class ClientSession
{
    private const string Shooting = "SKILL_SHOT";

    /// <summary>A weapon that needs both hands (item property TwoHanded: most axes, long guns, giant swords, long blades).</summary>
    public static bool TwoHanded(string name) => ItemCatalog.Number(name, "TwoHanded") == 1;

    /// <summary>A weapon held in one hand.</summary>
    public static bool OneHanded(string name) => ItemCatalog.Number(name, "Kind") is >= 5 and <= 8 && !TwoHanded(name);

    /// <summary>A sword, falchion or axe held in one hand.</summary>
    public static bool OneHandedBlade(string name) => OneHanded(name) && ItemCatalog.Number(name, "Kind") != 8;

    /// <summary>These two may be worn together: both are held in one hand.</summary>
    public static bool MayPair(string main, string off) => OneHanded(main) && OneHanded(off);

    /// <summary>The worn articles that give stats: all, but no off-hand weapon without a partner.</summary>
    public static IEnumerable<ItemStack> StatGear(IReadOnlyDictionary<int, ItemStack> worn)
    {
        bool pair = OffHandOf(worn) != null;
        return worn.Where(entry => pair || entry.Key != ViewId.OffHandSlot).Select(entry => entry.Value);
    }

    /// <summary>The weapon (or tool) in the weapon hand: cell 1, else the first weapon worn outside the off hand.</summary>
    public static ItemStack? MainWeapon(IReadOnlyDictionary<int, ItemStack> worn)
        => worn.Where(pair => pair.Key != ViewId.OffHandSlot).OrderBy(pair => pair.Key).Select(pair => pair.Value)
            .FirstOrDefault(item => GatheringTool(item.Name) || ItemCatalog.Number(item.Name, "Kind") is >= 5 and <= 8);

    /// <summary>The off-hand weapon beside this main hand, null when there is none or the two are no pair.</summary>
    public static ItemStack? OffHandOf(IReadOnlyDictionary<int, ItemStack>? worn)
        => worn != null && worn.TryGetValue(ViewId.OffHandSlot, out ItemStack? off) && MainWeapon(worn) is { } main && MayPair(main.Name, off.Name) ? off : null;

    private Dictionary<int, ItemStack>? WornGear => Character.Bags?.GetValueOrDefault(ViewId.Equipped);

    /// <summary>The weapon in the off hand, if any (broken or not).</summary>
    public ItemStack? OffHandWeapon => OffHandOf(WornGear);

    private bool Broken(ItemStack item) => DurabilityMax(item.Name) > 0 && Durability(item) <= 0;

    /// <summary>The fighting skill of a one-handed weapon.</summary>
    public static string WeaponSkill(string name) => ItemCatalog.Number(name, "Kind") switch { 5 => "SKILL_SWORD", 6 => "SKILL_FALCHION", 7 => "SKILL_AXE", _ => Shooting };

    /// <summary>The skills of both weapons reach the level a pair asks for (one skill, when both blades use the same).</summary>
    private bool SkilledForPair(string main, string off)
        => SkillLevel(WeaponSkill(main)) >= Rule.Combat.OffHandSkillLevel && SkillLevel(WeaponSkill(off)) >= Rule.Combat.OffHandSkillLevel;

    private bool _offHandTold;

    /// <summary>What the two weapon skills lack for this pair, said to the player.</summary>
    private void TellPairSkills(string main, string off, SystemMessageKind kind = SystemMessageKind.Prompt)
    {
        string first = WeaponSkill(main), second = WeaponSkill(off);
        int level = Rule.Combat.OffHandSkillLevel;
        SystemMessage(first == second ? $"To hold a weapon in each hand you need {Context.Data.NameOf(first)} at Level {level}."
            : $"To hold a weapon in each hand you need {Context.Data.NameOf(first)} and {Context.Data.NameOf(second)} at Level {level}.", kind);
    }

    /// <summary>A weapon put on without naming a hand (right-click): it goes to the off hand when that is empty and the two make a pair,
    /// otherwise it takes the place of the main hand's. One who lacks only the skills is told once.</summary>
    private bool GoesToOffHand(string name)
    {
        if (WornGear is not { } worn || worn.ContainsKey(ViewId.OffHandSlot) || MainWeapon(worn) is not { } main || !MayPair(main.Name, name)) return false;
        if (SkilledForPair(main.Name, name)) return true;
        if (!_offHandTold)
        {
            TellPairSkills(main.Name, name, SystemMessageKind.Information);
            _offHandTold = true;
        }
        return false;
    }

    /// <summary>A weapon is dropped on the off-hand cell: true when it may go there now, else the reason is said.</summary>
    private bool MayHoldInOffHand(string name)
    {
        if (!OneHanded(name))
        {
            SystemMessage(TwoHanded(name) ? $"The {Context.Data.NameOf(name)} needs both hands." : "Only a one-handed weapon goes into the off hand.", SystemMessageKind.Prompt);
            return false;
        }
        ItemStack? main = WornGear is { } worn ? MainWeapon(worn) : null;
        if (main == null || !MayPair(main.Name, name))
        {
            SystemMessage(main == null ? "Take a one-handed weapon in the main hand first." : $"The {Context.Data.NameOf(main.Name)} leaves no hand for a second weapon.", SystemMessageKind.Prompt);
            return false;
        }
        if (SkilledForPair(main.Name, name)) return true;
        TellPairSkills(main.Name, name);
        return false;
    }

    /// <summary>A new weapon or tool goes into the weapon hand: a weapon that cannot stay beside it returns to the bag. False (with
    /// the reason) when the bag has no room.</summary>
    private bool ClearOffHandFor(string main)
    {
        if (!Bags[ViewId.Equipped].TryGetValue(ViewId.OffHandSlot, out ItemStack? off) || (MayPair(main, off.Name) && SkilledForPair(main, off.Name))) return true;
        int view = ViewId.BagEquip, free = FreeSlotIn(view);
        if (free == 0) free = FreeSlotIn(view = ViewId.BagItems);
        if (free == 0)
        {
            SystemMessage($"The {Context.Data.NameOf(main)} leaves no hand for the {Context.Data.NameOf(off.Name)}, and your bag is full.", SystemMessageKind.Prompt);
            return false;
        }
        MoveWorn(ViewId.OffHandSlot, view, free, "(off hand cleared)");
        SystemMessage($"The {Context.Data.NameOf(main)} leaves no hand for the {Context.Data.NameOf(off.Name)}: it is back in your bag.");
        return true;
    }

    /// <summary>The weapon hand is empty: the weapon of the off hand changes over.</summary>
    private void OffHandTakesOver()
    {
        Dictionary<int, ItemStack> worn = Bags[ViewId.Equipped];
        if (worn.ContainsKey(ViewId.OffHandSlot) && MainWeapon(worn) == null && !worn.ContainsKey(1)) MoveWorn(ViewId.OffHandSlot, ViewId.Equipped, 1, "(off hand to the weapon hand)");
    }

    /// <summary>The weapons of both hands change places ("SwapHands").</summary>
    public bool SwapHands()
    {
        if (WornGear is not { } worn || OffHandWeapon is not { } off || !worn.TryGetValue(1, out ItemStack? main))
        {
            SystemMessage("You need a weapon in each hand to swap them.", SystemMessageKind.Prompt);
            return false;
        }
        Send(ViewPackets.RemoveItem(ViewId.Equipped, 1), "(swap hands)");
        Send(ViewPackets.RemoveItem(ViewId.Equipped, ViewId.OffHandSlot), "(swap hands)");
        (worn[1], worn[ViewId.OffHandSlot]) = (off, main);
        foreach (int cell in new[] { 1, ViewId.OffHandSlot })
        {
            Send(ViewPackets.AddItem(ViewId.Equipped, cell, ItemProperties(worn[cell], cell)), "(swap hands)");
            RefreshDurability(ViewId.Equipped, cell);
        }
        RestartOffHandReload(); // no free shot by swapping
        RefreshAppearance();
        RefreshStats();
        RefreshActionSet();
        Save();
        Log.Info(Tag, $"{Name} swaps hands: {off.Name} main, {main.Name} off");
        return true;
    }

    private void MoveWorn(int from, int view, int slot, string note)
    {
        Dictionary<int, ItemStack> target = GearSlots(view);
        if (!Bags[ViewId.Equipped].Remove(from, out ItemStack? item)) return;
        Send(ViewPackets.RemoveItem(ViewId.Equipped, from), note);
        target[slot] = item;
        Send(ViewPackets.AddItem(view, slot, ItemProperties(item, slot)), note);
        RefreshDurability(view, slot);
    }

    /// <summary>
    /// Loading a character: a save that went back to 0.2.0 and returned may hold the pistol in another worn cell. Weapons beside the weapon hand's go to the off hand when they fit, else into the bag (or the warehouse,
    /// AnnounceOverflow); an off-hand weapon without its partner likewise.
    /// </summary>
    private void RehomeOffHand()
    {
        if (!Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return;
        OffHandTakesOverQuietly(worn);
        ItemStack? main = worn.GetValueOrDefault(1);
        foreach ((int slot, ItemStack item) in worn.OrderBy(pair => pair.Key).ToList())
        {
            if (slot == 1 || (main == null && slot != ViewId.OffHandSlot)) continue;
            if (slot != ViewId.OffHandSlot && ItemCatalog.Number(item.Name, "Kind") is not (>= 5 and <= 8)) continue;
            bool pairs = main != null && MayPair(main.Name, item.Name) && SkilledForPair(main.Name, item.Name);
            if (slot == ViewId.OffHandSlot && pairs) continue;
            if (pairs && !worn.ContainsKey(ViewId.OffHandSlot))
            {
                worn.Remove(slot);
                worn[ViewId.OffHandSlot] = item;
                continue;
            }
            worn.Remove(slot);
            Dictionary<int, ItemStack> bag = Bags[ViewId.BagEquip];
            int free = FreeSlot(bag, BagCapacity);
            if (free == 0) { bag = Items; free = FreeSlot(bag, BagCapacity); }
            if (free != 0) bag[free] = item;
            else WarehouseStore(item, anySlot: true);
            _takenOff.Add((item.Name, free != 0));
        }
    }

    private static void OffHandTakesOverQuietly(Dictionary<int, ItemStack> worn)
    {
        if (MainWeapon(worn) == null && !worn.ContainsKey(1) && worn.TryGetValue(ViewId.OffHandSlot, out ItemStack? off) && OneHanded(off.Name))
        {
            worn.Remove(ViewId.OffHandSlot);
            worn[1] = off;
        }
    }

    // ---------------------------------------------------------------- the blow

    private long _offHandLoadedAt;

    private int _offHandBlows;

    /// <summary>Set while the off hand strikes: attack, hit, training, wear and weapon passives are its weapon's then.</summary>
    private bool _offHandBlow;

    /// <summary>The skill of the weapon that strikes now.</summary>
    private string BlowSkill => _offHandBlow ? OffHandSkill : FightingSkill();

    /// <summary>The skill of the weapon in the off hand.</summary>
    private string OffHandSkill => OffHandWeapon is { } off ? WeaponSkill(off.Name) : Shooting;

    private bool HoldsOffHandBlade => OffHandWeapon is { } off && OneHandedBlade(off.Name);

    /// <summary>Two weapons of different schools share the fighting experience, whichever hand struck. A broken second weapon learns nothing.</summary>
    private bool SharesExperience => OffHandWeapon is { } off && !Broken(off) && OffHandSkill != FightingSkill();

    /// <summary>Half for each weapon's skill (SkillRules.PairSecondExperiencePercent), each with its own level gap; one far below the other
    /// is held to what an ordinary monster of its own level pays (PairPart).</summary>
    private void PairExperience(long amount, double worth, Func<string, int> gap)
    {
        SkillRules rules = Rule.Skills;
        string main = FightingSkill(), off = OffHandSkill;
        int mainLevel = SkillLevel(main), offLevel = SkillLevel(off);
        long second = amount * Math.Clamp(rules.PairSecondExperiencePercent, 0, 100) / 100;
        double Own(int level) => BountyDirectory.Of(Context).WildAt(level).KillExp;
        long mains = rules.PairPart(amount - second, mainLevel, offLevel, Own(mainLevel), worth) * gap(main) / 100;
        long offs = rules.PairPart(second, offLevel, mainLevel, Own(offLevel), worth) * gap(off) / 100;
        GainSkillExperience(main, mains);
        GainSkillExperience(off, offs);
    }

    /// <summary>The level gap of a pair, said once in each place: each skill has its own.</summary>
    private void TellPairGap(MonsterDefinition monster)
    {
        string main = FightingSkill(), off = OffHandSkill;
        int first = Rule.Skills.LevelGapPercent(SkillLevel(main), monster.Level), second = Rule.Skills.LevelGapPercent(SkillLevel(off), monster.Level);
        if (first == 100 && second == 100 || !_levelGapTold.Add(monster.Scene)) return;
        SystemMessage($"The {monster.Name} is far below you. Of their halves of its experience {Context.Data.NameOf(main)} gets {first} % and {Context.Data.NameOf(off)} {second} %. Silver, spoils and quests stay the same.");
    }

    /// <summary>Milliseconds until the off-hand pistol is loaded (0: loaded, or none is held).</summary>
    public int OffHandReloadLeft => OffHandWeapon == null || HoldsOffHandBlade ? 0 : (int)Math.Max(0, _offHandLoadedAt - GameClock.TickCount64);

    private bool OffHandLoaded => OffHandWeapon is { } off && !OneHandedBlade(off.Name) && !Broken(off) && GameClock.TickCount64 >= _offHandLoadedAt;

    /// <summary>The pistol is loaded at once (a duel or arena round begins).</summary>
    public void LoadOffHand()
    {
        _offHandLoadedAt = 0;
        SendOffHandReady();
    }

    private void RestartOffHandReload()
    {
        _offHandLoadedAt = GameClock.TickCount64 + Rule.Combat.OffHandReloadSeconds * 1000L;
        _mainBlows = 0;
        SendOffHandReady();
    }

    /// <summary>OffHandReady, to the own player only: milliseconds until the pistol is loaded.</summary>
    private void SendOffHandReady()
    {
        if (InWorld) SetKnownProperty("OffHandReady", OffHandReloadLeft);
    }

    /// <summary>Right before the action packet of an off-hand blow: the reload it starts (a stance fires nothing), then the counter
    /// that tells every client that the next action is the left arm's.</summary>
    private void AnnounceOffHandBlow(bool shot)
    {
        if (shot && !HoldsOffHandBlade) RestartOffHandReload();
        else SendOffHandReady();
        if (InWorld && PropertyTable.Has("OffHandBlow")) SetProperty("OffHandBlow", ++_offHandBlows, visibleToOthers: true);
    }

    /// <summary>OffHandActionSet, for everybody: the stance whose blows the left arm strikes (2 falchion, 4 sword, 5 pistol, 8 axe), 0 without a
    /// second weapon.</summary>
    public int CurrentOffHandActionSet()
        => OffHandWeapon is not { } off ? 0 : WeaponSkill(off.Name) switch { "SKILL_FALCHION" => 2, "SKILL_SWORD" => 4, "SKILL_AXE" => HandAxeStance, _ => 5 };

    /// <summary>ActionSet of an axe held in one hand: 0.70's own set 8, its ActGroup.ini and cursor table know it, no 0.70 weapon used it.</summary>
    public const int HandAxeStance = 8;

    private T WithOffHand<T>(Func<T> blow)
    {
        _offHandBlow = true;
        try { return blow(); }
        finally { _offHandBlow = false; }
    }

    /// <summary>A stat of one hand's weapon with its crafted bonus, nothing when it is broken.</summary>
    private int HandStat(ItemStack? weapon, string property)
        => weapon == null || Broken(weapon) ? 0 : ItemCatalog.Number(weapon.Name, property) + (weapon.Bonus?.GetValueOrDefault(property) ?? 0);

    private ItemStack? MainHand => WornGear is { } worn ? MainWeapon(worn) : null;

    /// <summary>Attack of the off hand's own blow: its skill, the other gear and its weapon, without the main weapon.</summary>
    public int OffHandAttack()
    {
        CombatRuleSet combat = Rule.Combat;
        int attack = combat.BaseAttack + combat.SkillAttack(SkillLevel(OffHandSkill)) + WornSum("AddAT") - HandStat(MainHand, "AddAT") + HandStat(OffHandWeapon, "AddAT");
        return Math.Max(1, (attack + OffHandEffect("AT")) * (100 + OffHandEffect("ATPercent")) / 100);
    }

    /// <summary>Hit of the off hand's own blow: its skill (a gun with its penalty), the other gear and its weapon.</summary>
    public int OffHandHit()
    {
        CombatRuleSet combat = Rule.Combat;
        int hit = combat.BaseHitRatio + SkillLevel(OffHandSkill) + combat.HitBonus.GetValueOrDefault(OffHandSkill) + WornSum("AddHitRatio") - HandStat(MainHand, "AddHitRatio") + HandStat(OffHandWeapon, "AddHitRatio");
        return Math.Max(0, (hit + OffHandEffect("Hit")) * (100 + OffHandEffect("HitPercent")) / 100);
    }

    private int OffHandEffect(string stat) => _offHandBlow ? BuffEffect(stat) : WithOffHand(() => BuffEffect(stat));

    private int BlowHit => _offHandBlow ? OffHandHit() : Properties.Int("HitRatio");

    /// <summary>How far a special skill reaches with the weapon that uses it.</summary>
    private float StuntReach => _offHandBlow && !HoldsOffHandBlade ? OffHandShotReach : _offHandBlow && FightingSkill() == Shooting ? Rule.Combat.MeleeReach + 1.5f : SkillReach;

    /// <summary>The share of its damage an ordinary blow of the main hand deals beside a second weapon.</summary>
    private int PairPercent(int percent, bool player = false)
        => _offHandBlow || OffHandWeapon == null ? percent : percent * (player ? Rule.Combat.PairDamagePlayerPercent : Rule.Combat.PairDamagePercent) / 100;

    /// <summary>A weapon whose blows deal HeavyWeaponPercent: every axe, great swords and long blades.</summary>
    public static bool Heavy(string name) => ItemCatalog.Number(name, "Kind") switch { 7 => true, 5 or 6 => TwoHanded(name), _ => false };

    /// <summary>The weapon that strikes brings its own weight: a heavy one's blows deal more, the other hand's stay as they are.</summary>
    private int OwnPercent(int percent)
        => (_offHandBlow ? OffHandWeapon : MainHand) is { } weapon && Heavy(weapon.Name) && !Broken(weapon) ? percent * Rule.Combat.HeavyWeaponPercent / 100 : percent;

    /// <summary>What the main weapon's weight makes of its blows, for the fight simulators.</summary>
    public int OwnBlowPercent => OwnPercent(100);

    /// <summary>The same for a special skill's blow, from either hand.</summary>
    private int StuntPercent(int percent, bool player)
        => OffHandWeapon == null ? OwnPercent(percent) : OwnPercent(percent) * (player ? Rule.Combat.PairStuntPlayerPercent : Rule.Combat.PairStuntPercent) / 100;

    // ---------------------------------------------------------------- the off-hand blade

    private int _mainBlows;

    /// <summary>What a stance gives: one the off hand brought (its skill is not the main hand's) only OffHandStancePercent, for its gain
    /// works on every blow of the main hand; its cost stays whole.</summary>
    private int StanceGain(string skill, int gain)
        => OffHandWeapon != null && FightingSkill() != skill ? gain * Rule.Combat.OffHandStancePercent / 100 : gain;

    /// <summary>One more ordinary blow of the main hand began: after every OffHandBladeEvery-th the off-hand blade has the next one.</summary>
    private void CountMainBlow()
    {
        if (HoldsOffHandBlade) _mainBlows++;
        else _mainBlows = 0;
    }

    private bool OffHandBladeDue => OffHandWeapon is { } off && OneHandedBlade(off.Name) && _mainBlows >= Rule.Combat.OffHandBladeEvery && !Broken(off);

    /// <summary>The time the off-hand blow takes until the main hand strikes again; whatever quickens or slows the blade in the main hand does it too.</summary>
    private void OffHandBladeTakesTime(bool monster)
    {
        _mainBlows = 0;
        int time = Rule.Combat.OffHandBladeMilliseconds;
        if (monster) time = time * 100 / Math.Max(25, 100 + BuffEffect("AttackSpeedPercent"));
        _nextAttackAt = GameClock.TickCount64 + StanceDelay(time);
    }

    /// <summary>The share of an ordinary blow the off-hand blade deals.</summary>
    private int OffHandCutPercent(bool player) => player ? Rule.Combat.OffHandBladePlayerPercent : Rule.Combat.OffHandBladePercent;

    private bool TryOffHandCut(MonsterDefinition monster, MonsterState state, float distance)
    {
        if (!OffHandBladeDue || distance > Rule.Combat.MeleeReach || GameClock.TickCount64 < _nextAttackAt || Stunned) return false;
        CombatRuleSet rules = Rule.Combat;
        OffHandBladeTakesTime(monster: true);
        return WithOffHand(() =>
        {
            PlayAction(Context.Data.Actions.Attack, "(off-hand blow)", attack: true, faceAt: (state.X, state.Z));
            Context.World.Provoke(monster, this);
            if (!CombatRules.Hits(rules, BlowHit, MonsterDodge(monster, state)))
            {
                ShowMiss(monster.Id);
                ComboMissed();
                return true;
            }
            WearWeapon();
            string skill = OffHandSkill;
            int defence = MonsterDefence(monster, state), dealt = BlowDamage(defence, OffHandCutPercent(player: false));
            // the weapon's own passive works for its blow: the sword's critical stab, the falchion's second cut
            bool critical = skill == "SKILL_SWORD" && !StateActive("IsUSSword3") && CombatRules.Chance(PassiveChance(rules.PassiveChancePercentPerLevel * UniqueSkillLevel("US_SWORD2")));
            if (critical) dealt = dealt * rules.CriticalDamagePercent / 100;
            dealt = WithDamageBonus(dealt + ComboHit());
            if (!Wound(monster, state, dealt, 0xff8000)) return true;
            PetJoinsOwner(monster);
            if (skill == "SKILL_FALCHION" && !state.Dead && CombatRules.Chance(PassiveChance(rules.PassiveChancePercentPerLevel * UniqueSkillLevel("US_FALCHION2"))))
                Wound(monster, state, BlowDamage(defence, SecondHitPercent(skill) * OffHandCutPercent(player: false) / 100), 0xff8000);
            return true;
        });
    }

    private bool TryOffHandCut(ClientSession target, float distance)
    {
        if (!OffHandBladeDue || distance > Pvp.MeleeReach || GameClock.TickCount64 < _nextAttackAt || Stunned) return false;
        CombatRuleSet rules = Rule.Combat;
        OffHandBladeTakesTime(monster: false);
        return WithOffHand(() =>
        {
            PlayAction(Context.Data.Actions.Attack, "(off-hand blow)", attack: true, faceAt: target.Mover!.Now());
            if (!CombatRules.Hits(rules, BlowHit, target.Properties.Int("DodgeRatio")))
            {
                Send(ChatPackets.FloatingText(target.ObjectId, "Miss", 0xffffff), "(pvp miss)");
                target.Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, "Miss", 0xffffff), "(pvp miss)");
                return true;
            }
            WearWeapon();
            int dealt = BlowDamage(target.Properties.Int("DF"), OffHandCutPercent(player: true));
            LandPlayerBlow(target, WithDamageBonus(dealt));
            return true;
        });
    }

    /// <summary>Kiss of the Holy Gun: the gun's blows cannot miss; a blade beside it still can.</summary>
    private bool HolyGunBlow => StateActive("IsUSShot4") && BlowSkill == Shooting;

    /// <summary>The automatic shot at a monster in reach when the pistol is loaded and the attack clock allows a blow.</summary>
    private bool TryOffHandShot(MonsterDefinition monster, MonsterState state, float distance)
    {
        if (!MayShootNow(distance)) return false;
        CombatRuleSet rules = Rule.Combat;
        _nextAttackAt = GameClock.TickCount64 + StanceDelay(rules.AttackMilliseconds.GetValueOrDefault(FightingSkill(), 1400) * 100 / Math.Max(25, 100 + BuffEffect("AttackSpeedPercent")));
        return WithOffHand(() =>
        {
            PlayAction(Context.Data.Actions.Attack, "(off-hand shot)", attack: true, faceAt: (state.X, state.Z));
            Context.World.Provoke(monster, this);
            if (!HolyGunBlow && !CombatRules.Hits(rules, BlowHit, MonsterDodge(monster, state)))
            {
                ShowMiss(monster.Id);
                ComboMissed();
                return true;
            }
            WearWeapon();
            int defence = MonsterDefence(monster, state);
            int dealt = BlowDamage(defence, rules.OffHandShotPercent) + ComboHit();
            dealt = WithDamageBonus(dealt);
            if (!Wound(monster, state, dealt, 0xff8000)) return true;
            PetJoinsOwner(monster);
            if (!state.Dead && !HolyGunStopsRapidFire && CombatRules.Chance(PassiveChance(rules.PassiveChancePercentPerLevel * UniqueSkillLevel("US_SHOT2"))))
                Wound(monster, state, BlowDamage(defence, SecondHitPercent(Shooting)), 0xff8000);
            return true;
        });
    }

    /// <summary>The automatic shot at a player this one may attack.</summary>
    private bool TryOffHandShot(ClientSession target, float distance)
    {
        if (!MayShootNow(distance)) return false;
        CombatRuleSet rules = Rule.Combat;
        _nextAttackAt = GameClock.TickCount64 + StanceDelay(rules.AttackMilliseconds.GetValueOrDefault(FightingSkill(), 1400));
        return WithOffHand(() =>
        {
            PlayAction(Context.Data.Actions.Attack, "(off-hand shot)", attack: true, faceAt: target.Mover!.Now());
            if (!CombatRules.Hits(rules, BlowHit, target.Properties.Int("DodgeRatio")))
            {
                Send(ChatPackets.FloatingText(target.ObjectId, "Miss", 0xffffff), "(pvp miss)");
                target.Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, "Miss", 0xffffff), "(pvp miss)");
                return true;
            }
            WearWeapon();
            int dealt = BlowDamage(target.Properties.Int("DF"), rules.OffHandShotPlayerPercent);
            dealt = WithDamageBonus(dealt);
            LandPlayerBlow(target, dealt);
            return true;
        });
    }

    /// <summary>How far the pistol of the off hand fires: beside another pistol as far as that one.</summary>
    private float OffHandShotReach => FightingSkill() == Shooting ? Math.Max(Rule.Combat.OffHandReach, AttackReach) : Rule.Combat.OffHandReach;

    private bool MayShootNow(float distance)
        => distance <= OffHandShotReach && GameClock.TickCount64 >= _nextAttackAt && !Stunned && OffHandLoaded;

    /// <summary>A special skill's shot from the off hand takes the place of a swing, as the automatic one does.</summary>
    private void OffHandStuntCostsSwing()
        => _nextAttackAt = Math.Max(_nextAttackAt, GameClock.TickCount64) + StanceDelay(Rule.Combat.AttackMilliseconds.GetValueOrDefault(FightingSkill(), 1400));
}
