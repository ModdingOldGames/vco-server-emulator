using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Two weapons (owner 2026-12-26, docs/design/dual-wielding.md): a one-handed sword or falchion in the weapon hand and a pistol
/// in the off hand (ViewId.OffHandSlot). The main hand is the fighter: his skill, swing time, reach, hit, dodge and stance. The
/// off-hand weapon gives no stats; its attack counts only in its own blow:
/// <list type="bullet">
/// <item>The automatic shot: the loaded pistol fires within OffHandReach in place of one swing, OffHandShotPercent of a pistol
/// blow (OffHandShotPlayerPercent against players) with Shooting and the pistol's own attack, and reloads for OffHandReloadSeconds. It may miss and is never critical.</item>
/// <item>Shooting's special skills work with it, within OffHandReach; a shot of theirs takes the place of a swing too and
/// restarts the reload.</item>
/// <item>The price while both are worn: main blows deal PairDamagePercent (ordinary ones on players PairDamagePlayerPercent), armour counts PairArmourPercent and the falchion's
/// extra armour is gone.</item>
/// <item>Each blow trains and wears the weapon that dealt it; passives for one weapon count for that weapon's blows.</item>
/// </list>
/// 0.70 knows no second weapon; every number is Reborn's own (rules.json Combat, docs/values/rules.csv).
/// </summary>
public sealed partial class ClientSession
{
    private const string Shooting = "SKILL_SHOT";

    /// <summary>A weapon that needs both hands (item property TwoHanded: axes, long guns, giant swords, long blades).</summary>
    public static bool TwoHanded(string name) => ItemCatalog.Number(name, "TwoHanded") == 1;

    /// <summary>A weapon held in one hand.</summary>
    public static bool OneHanded(string name) => ItemCatalog.Number(name, "Kind") is >= 5 and <= 8 && !TwoHanded(name);

    /// <summary>These two may be worn together: a one-handed sword or falchion with a pistol in the off hand.</summary>
    public static bool MayPair(string main, string off)
        => ItemCatalog.Number(main, "Kind") is 5 or 6 && OneHanded(main) && ItemCatalog.Number(off, "Kind") == 8 && OneHanded(off);

    /// <summary>The worn articles that give stats: all but the off hand's.</summary>
    public static IEnumerable<ItemStack> StatGear(IReadOnlyDictionary<int, ItemStack> worn)
        => worn.Where(pair => pair.Key != ViewId.OffHandSlot).Select(pair => pair.Value);

    /// <summary>The weapon (or tool) in the weapon hand: cell 1, else the first weapon worn outside the off hand.</summary>
    public static ItemStack? MainWeapon(IReadOnlyDictionary<int, ItemStack> worn)
        => worn.Where(pair => pair.Key != ViewId.OffHandSlot).OrderBy(pair => pair.Key).Select(pair => pair.Value)
            .FirstOrDefault(item => GatheringTool(item.Name) || ItemCatalog.Number(item.Name, "Kind") is >= 5 and <= 8);

    /// <summary>The off-hand weapon beside this main hand, null when there is none or the two are no pair.</summary>
    public static ItemStack? OffHandOf(IReadOnlyDictionary<int, ItemStack>? worn)
        => worn != null && worn.TryGetValue(ViewId.OffHandSlot, out ItemStack? off) && MainWeapon(worn) is { } main && MayPair(main.Name, off.Name) ? off : null;

    private Dictionary<int, ItemStack>? WornGear => Character.Bags?.GetValueOrDefault(ViewId.Equipped);

    /// <summary>The pistol in the off hand, if any (broken or not).</summary>
    public ItemStack? OffHandWeapon => OffHandOf(WornGear);

    private bool Broken(ItemStack item) => DurabilityMax(item.Name) > 0 && Durability(item) <= 0;

    /// <summary>The skills of both weapons reach the level a pair asks for.</summary>
    private bool SkilledForPair(string main)
        => SkillLevel(ItemCatalog.Number(main, "Kind") == 5 ? "SKILL_SWORD" : "SKILL_FALCHION") >= Rule.Combat.OffHandSkillLevel
            && SkillLevel(Shooting) >= Rule.Combat.OffHandSkillLevel;

    private bool _offHandTold;

    /// <summary>A pistol put on now goes to the off hand: the weapon hand holds a one-handed sword or falchion and both skills are
    /// high enough. One who lacks only the skills is told once; the pistol then takes the weapon hand.</summary>
    private bool GoesToOffHand(string name)
    {
        if (WornGear is not { } worn || MainWeapon(worn) is not { } main || !MayPair(main.Name, name)) return false;
        if (SkilledForPair(main.Name)) return true;
        if (!_offHandTold)
        {
            string blade = ItemCatalog.Number(main.Name, "Kind") == 5 ? "SKILL_SWORD" : "SKILL_FALCHION";
            SystemMessage($"To hold a pistol in the off hand you need {Context.Data.NameOf(blade)} and {Context.Data.NameOf(Shooting)} at Level {Rule.Combat.OffHandSkillLevel}.");
            _offHandTold = true;
        }
        return false;
    }

    /// <summary>A new weapon or tool goes into the weapon hand: a pistol that cannot stay beside it returns to the bag. False (with
    /// the reason) when the bag has no room.</summary>
    private bool ClearOffHandFor(string main)
    {
        if (!Bags[ViewId.Equipped].TryGetValue(ViewId.OffHandSlot, out ItemStack? off) || (MayPair(main, off.Name) && SkilledForPair(main))) return true;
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

    /// <summary>The weapon hand is empty: the pistol of the off hand changes over.</summary>
    private void OffHandTakesOver()
    {
        Dictionary<int, ItemStack> worn = Bags[ViewId.Equipped];
        if (worn.ContainsKey(ViewId.OffHandSlot) && MainWeapon(worn) == null && !worn.ContainsKey(1)) MoveWorn(ViewId.OffHandSlot, ViewId.Equipped, 1, "(off hand to the weapon hand)");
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
    /// Loading a character: a save that went back to 0.2.0 and returned may hold the pistol in another worn cell, where it would
    /// give stats. Weapons beside the weapon hand's go to the off hand when they fit, else into the bag (or the warehouse,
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
            bool pairs = main != null && MayPair(main.Name, item.Name) && SkilledForPair(main.Name);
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
        if (MainWeapon(worn) == null && !worn.ContainsKey(1) && worn.TryGetValue(ViewId.OffHandSlot, out ItemStack? off) && ItemCatalog.Number(off.Name, "Kind") == 8)
        {
            worn.Remove(ViewId.OffHandSlot);
            worn[1] = off;
        }
    }

    // ---------------------------------------------------------------- the blow

    private long _offHandLoadedAt;

    private int _offHandBlows;

    /// <summary>Set while the off hand strikes: attack, hit, training, wear and weapon passives are the pistol's then.</summary>
    private bool _offHandBlow;

    /// <summary>The skill of the weapon that strikes now.</summary>
    private string BlowSkill => _offHandBlow ? Shooting : FightingSkill();

    /// <summary>Milliseconds until the off-hand pistol is loaded (0: loaded, or none is held).</summary>
    public int OffHandReloadLeft => OffHandWeapon == null ? 0 : (int)Math.Max(0, _offHandLoadedAt - GameClock.TickCount64);

    private bool OffHandLoaded => OffHandWeapon is { } off && !Broken(off) && GameClock.TickCount64 >= _offHandLoadedAt;

    /// <summary>The pistol is loaded at once (a duel or arena round begins).</summary>
    public void LoadOffHand()
    {
        _offHandLoadedAt = 0;
        SendOffHandReady();
    }

    private void RestartOffHandReload()
    {
        _offHandLoadedAt = GameClock.TickCount64 + Rule.Combat.OffHandReloadSeconds * 1000L;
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
        if (shot) RestartOffHandReload();
        else SendOffHandReady();
        if (InWorld && PropertyTable.Has("OffHandBlow")) SetProperty("OffHandBlow", ++_offHandBlows, visibleToOthers: true);
    }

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

    /// <summary>Attack of the pistol's own blow: Shooting, the other gear and the pistol (at most OffHandAttackCapPercent of the
    /// blade's attack), without the main weapon.</summary>
    public int OffHandAttack()
    {
        CombatRuleSet combat = Rule.Combat;
        int pistol = HandStat(OffHandWeapon, "AddAT");
        if (combat.OffHandAttackCapPercent > 0 && MainHand is { } main)
            pistol = Math.Min(pistol, (ItemCatalog.Number(main.Name, "AddAT") + (main.Bonus?.GetValueOrDefault("AddAT") ?? 0)) * combat.OffHandAttackCapPercent / 100);
        int attack = combat.BaseAttack + combat.SkillAttack(SkillLevel(Shooting)) + WornSum("AddAT") - HandStat(MainHand, "AddAT") + pistol;
        return Math.Max(1, (attack + OffHandEffect("AT")) * (100 + OffHandEffect("ATPercent")) / 100);
    }

    /// <summary>Hit of the pistol's own blow: Shooting with the gun's penalty and the other gear.</summary>
    public int OffHandHit()
    {
        CombatRuleSet combat = Rule.Combat;
        int hit = combat.BaseHitRatio + SkillLevel(Shooting) + combat.HitBonus.GetValueOrDefault(Shooting) + WornSum("AddHitRatio") - HandStat(MainHand, "AddHitRatio");
        return Math.Max(0, (hit + OffHandEffect("Hit")) * (100 + OffHandEffect("HitPercent")) / 100);
    }

    private int OffHandEffect(string stat) => _offHandBlow ? BuffEffect(stat) : WithOffHand(() => BuffEffect(stat));

    private int BlowHit => _offHandBlow ? OffHandHit() : Properties.Int("HitRatio");

    /// <summary>How far a special skill reaches with the weapon that uses it.</summary>
    private float StuntReach => _offHandBlow ? Rule.Combat.OffHandReach : SkillReach;

    /// <summary>The share of its damage a blow deals: beside a pistol the main hand's are weaker.
    /// Ordinary blows on a player have their own share.</summary>
    private int PairPercent(int percent, bool player = false)
        => _offHandBlow || OffHandWeapon == null ? percent : percent * (player ? Rule.Combat.PairDamagePlayerPercent : Rule.Combat.PairDamagePercent) / 100;

    /// <summary>The same for a special skill's blow; the pistol's count OffHandStuntPercent (OffHandStuntPlayerPercent).</summary>
    private int StuntPercent(int percent, bool player)
        => _offHandBlow ? percent * (player ? Rule.Combat.OffHandStuntPlayerPercent : Rule.Combat.OffHandStuntPercent) / 100 : PairPercent(percent);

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
            dealt = Math.Max(1, dealt * (100 + BuffEffect("DamagePercent")) / 100);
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
            dealt = Math.Max(1, dealt * (100 + BuffEffect("DamagePercent")) / 100);
            LandPlayerBlow(target, dealt);
            return true;
        });
    }

    private bool MayShootNow(float distance)
        => distance <= Rule.Combat.OffHandReach && GameClock.TickCount64 >= _nextAttackAt && !Stunned && OffHandLoaded;

    /// <summary>A special skill's shot from the off hand takes the place of a swing, as the automatic one does.</summary>
    private void OffHandStuntCostsSwing()
        => _nextAttackAt = Math.Max(_nextAttackAt, GameClock.TickCount64) + StanceDelay(Rule.Combat.AttackMilliseconds.GetValueOrDefault(FightingSkill(), 1400));
}
