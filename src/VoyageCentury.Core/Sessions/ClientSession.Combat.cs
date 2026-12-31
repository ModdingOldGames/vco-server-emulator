using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private static readonly string[] StatProperties = ["MaxHP", "MaxSP", "AT", "DF", "HitRatio", "DodgeRatio", "Level",
        // the 0.70 character sheet ([Role] RoleAttrib0-15 of interface_main.ini), appended to properties.json
        "WorkLevel", "WorkExp", "WorkExpMax", "DoubleDamage", "DoubleDamage0_", "AddDamageScope", "AddDamageSco0_", "GearReduction", "Ward", "SkillHap", "Physique", "Response", "Backbone"];

    private static readonly string[] StatStates = ["IsUSSword3", "IsUSFalchion3", "IsUSAxe3"];

    private long _nextAttackAt;

    private GameRules Rule => Context.Data.Rules;

    /// <summary>
    /// The ground height under (x, z) for the attacker position of a "3DA" wound: the client points the hit effect at that
    /// point (0.70 GameProj wound handler: yaw and pitch from the victim's body to it), so it must be the height the
    /// client stands the attacker at. Height only holds the scene's arrival height, which can be metres off once the
    /// player has walked (Athens Port beach: 5 m against 0.4 m). Read from the scene's collision (SceneCollision, the same
    /// GM collision the client walks on), the highest surface from 20 m above the hint down; the hint while the scene's
    /// collision is still loading or has none.
    /// </summary>
    private float GroundAt(float x, float z, float hint)
    {
        var collision = OpenVCO.Formats.Scenes.SceneCollisionCache.GetIfReady(Context.Settings.ResourcePath, Scene);
        if (collision == null || collision.IsEmpty) return hint;
        return collision.HeightAt(x, z, hint + 20f, hint - 50f) ?? hint;
    }

    public int TotalSkillLevel => SkillKeys().Sum(SkillLevel);

    public void SetHp(int hp)
    {
        Hp = Math.Clamp(hp, 0, MaxHp);
        if (Hp == 0) StopSmoking();
        SetProperty("HP", Hp, visibleToOthers: true);
        // a living player never shows 0 %: 1 HP of 130 read as 0 and arena bots took him for knocked out and left him be
        SetProperty("RatioHP", Hp > 0 ? Math.Max(1, 100 * Hp / Math.Max(1, MaxHp)) : 0, visibleToOthers: true);
    }

    /// <summary>
    /// Natural recovery, run every RegenerationSeconds: the larger of HpRegenerationPercentPerSecond of max HP and a flat 1 HP every
    /// HpRegenerationMilliseconds (SP alike), twice BBO's rate (docs/research/bbo-deep/land.md), RestRegenerationPercent of
    /// that while sitting; Restore (US_HAND3, +25 % a level), recovery buffs and worn gear speed it up. Fractions carry over to the next
    /// tick (CharacterRules.HpPerTick; the permille share when neither rule is set).
    /// </summary>
    public void Regenerate()
    {
        if (!InWorld || Hp <= 0) return;
        CharacterRules rules = Rule.Character;
        // no passive recovery in a fight: paused for CombatRegenPauseSeconds after the last blow dealt or taken
        if (!Resting && InCombat) return;
        int restPercent = Resting ? Math.Max(100, rules.RestRegenerationPercent) : 100;
        if (Hp < MaxHp)
        {
            double speed = (100 + 25 * UniqueSkillLevel("US_HAND3")) / 100.0 * (100 + BuffEffect("HpRegenPercent") + GearEffect(GearEffects.HpRecovery)) / 100.0;
            int gain = Carry(ref _hpRegenCarry, rules.HpPerTick(MaxHp) * restPercent / 100.0 * speed);
            if (gain > 0) SetHp(Hp + gain);
        }
        else _hpRegenCarry = 0;
        if (Sp < MaxSp)
        {
            double speed = (100 + BuffEffect("SpRegenPercent") + GearEffect(GearEffects.SpRecovery)) / 100.0;
            int gain = Carry(ref _spRegenCarry, rules.SpPerTick(MaxSp) * restPercent / 100.0 * speed);
            if (gain > 0) SetSp(Sp + gain);
        }
        else _spRegenCarry = 0;
    }

    private double _hpRegenCarry, _spRegenCarry;
    private long _combatUntil;

    /// <summary>True for CombatRegenPauseSeconds after this character last dealt or took damage (standing recovery waits).</summary>
    public bool InCombat => GameClock.TickCount64 < _combatUntil;

    /// <summary>A blow dealt or taken: standing recovery pauses (CharacterRules.CombatRegenPauseSeconds).</summary>
    public void MarkInCombat()
    {
        _combatUntil = GameClock.TickCount64 + Math.Max(0, Rule.Character.CombatRegenPauseSeconds) * 1000L;
        StopSmoking();
        BreakOffCraft("fight");
        SwiftStrideFightBegins();
    }

    /// <summary>Adds a fractional amount to a carry and takes out the whole points.</summary>
    private static int Carry(ref double carry, double amount)
    {
        carry += Math.Max(0, amount);
        int whole = (int)Math.Floor(carry + 1e-9);
        carry -= whole;
        return whole;
    }

    // ------------------------------------------------------------------ rest (On Land "Rest" icon)


    /// <summary>The player sits (window/fun.ini fun12, command AskSit): HP and SP recover faster until he moves.</summary>
    public bool Resting { get; private set; }

    /// <summary>
    /// AskSit toggles sitting. The tooltip: "the recovery of HP and SP are accelerated ... cannot be used in sea". The sit-down
    /// animation is ActGroup.ini code 401 (sitdown), the seated loop code 105 (sitting), standing up plays code 001 [RE: ini].
    /// </summary>
    public void AskSit()
    {
        if (AtSea)
        {
            SystemMessage("This function cannot be used at sea.");
            return;
        }
        if (Resting)
        {
            StopResting();
            return;
        }
        if (Hp <= 0 || StallOpen) return;
        StopAutoAttack();
        StopAutoGather();
        Resting = true;
        int sit = Context.Data.Actions.IndexOf("401");
        PlayAction(sit >= 0 ? sit : Math.Max(0, Context.Data.Actions.IndexOf("105")), "(sits down)");
        // A 0x11 action is played once and the client returns to idle (audit 3: the player stood up again after ~1 s);
        // the seated loop is held through the action field of 0x2a PlaceObject.
        _ = Task.Run(async () =>
        {
            await GameClock.Delay(SitDownMilliseconds);
            lock (Context.World.Sync) HoldSitting();
        });
    }

    private const int SitDownMilliseconds = 1000;

    private void HoldSitting()
    {
        if (!Resting || !InWorld || Mover == null) return;
        int sitting = Context.Data.Actions.IndexOf("105");
        if (sitting < 0) return;
        (float x, float z) = Mover.Now();
        int facing = Mover.HeadingNow();
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, x, Height, z, action: sitting, orient: facing), "(sitting)");
        ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, action: sitting, orient: facing), $"({Name} sitting)");
    }

    /// <summary>Stands up (a move, an attack or a second AskSit).</summary>
    public void StopResting()
    {
        if (!Resting) return;
        Resting = false;
        LeaveSeat();
        if (!InWorld || Mover == null) return;
        // the seated hold (0x2a action 105) ends: the place again with the plain stance, then ActGroup 402 "standup"
        // (standup0, standup1 ... by ActionSet), the counterpart of the 401 sitdown above
        (float x, float z) = Mover.Now();
        int facing = Mover.HeadingNow();
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, x, Height, z, action: 0, orient: facing), "(standing)");
        ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, action: 0, orient: facing), $"({Name} standing)");
        PlayAction(Context.Data.Actions.IndexOf("402") is >= 0 and int standUp ? standUp : Math.Max(0, Context.Data.Actions.IndexOf("001")), "(stands up)");
    }

    public void SetReputation(long reputation)
    {
        Character.Reputation = (int)Math.Clamp(reputation, 0, int.MaxValue);
        SetProperty("Credit", Character.Reputation, visibleToOthers: true);
    }

    public void GainReputation(int amount)
    {
        if (amount <= 0) return;
        SetReputation((long)Character.Reputation + amount);
        SystemMessage($"Your reputation rises by {amount}.");
    }

    public void LoseReputation(int percent)
    {
        int lost = (int)((long)Character.Reputation * Math.Clamp(percent, 0, 100) / 100);
        if (lost <= 0) return;
        SetReputation(Character.Reputation - lost);
        SystemMessage($"Your reputation falls by {lost}.");
    }

    /// <summary>What the worn gear gives of a stat, with crafted bonuses, without broken pieces; the attack and hit of a second weapon belong to
    /// its own blows (ClientSession.DualWield.cs).</summary>
    private int WornSum(string property)
    {
        if (Character.Bags == null || !Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return 0;
        return StatGear(worn)
            .Where(item => DurabilityMax(item.Name) <= 0 || Durability(item) > 0)
            .Sum(item => ItemCatalog.Number(item.Name, property) + (item.Bonus?.GetValueOrDefault(property) ?? 0))
            - (property is "AddAT" or "AddHitRatio" ? HandStat(OffHandWeapon, property) : 0); // each weapon's attack and hit count in its own blows
    }

    /// <summary>What the worn gear gives of one of the six percent effects (Data/GearEffects.cs), under its ceiling. A broken
    /// piece gives none.</summary>
    public int GearEffect(string effect) => Rule.Combat.GearEffect(effect, WornSum(effect));

    /// <summary>Damage Bonus of ordinary blows, percent: buffs and worn gear. Special skills and extra blows get neither.</summary>
    private int DamageBonus => BuffEffect("DamagePercent") + GearEffect(GearEffects.Damage);

    /// <summary>An ordinary blow with the Damage Bonus.</summary>
    private int WithDamageBonus(int dealt) => DamageBonus is not 0 and var bonus ? Math.Max(1, dealt * (100 + bonus) / 100) : dealt;

    private void ComputeStats()
    {
        // the sheet is the main hand's, also when a level gained by an off-hand blow asks for it
        bool offHand = _offHandBlow;
        _offHandBlow = false;
        try { ComputeSheet(); }
        finally { _offHandBlow = offHand; }
    }

    private void ComputeSheet()
    {
        CharacterRules body = Rule.Character;
        CombatRuleSet combat = Rule.Combat;
        string fight = FightingSkill();
        int skill = SkillLevel(fight);
        int bare = SkillLevel(BareHands);
        MaxHp = body.BaseHp + body.HpPerBareHandedLevel * bare + WornSum("AddMaxHP");
        MaxSp = body.BaseSp + body.SpPerMedicineLevel * SkillLevel(Medicine) + body.SpPerSpiritStuntLevel * StuntLevels(MaxSpStunts)
            + WornSum("AddMaxSP");
        // A chosen profession adds +10 HP / +5 SP per profession level (research secB, vc.woniu.com/5d [high]).
        if (Context.Data.Research070.Profession(Character.WorkRoute) is { } profession)
        {
            int level = ProfessionPoints070Level;
            MaxHp += profession.HpPerLevel * level;
            MaxSp += profession.SpPerLevel * level;
        }

        // BBO live: the weapon skill adds no attack at levels 1-11 (CombatRuleSet.SkillAttack).
        int attack = combat.BaseAttack + combat.SkillAttack(skill) + WornSum("AddAT");
        int plain = attack;
        if (StateActive("IsUSSword3")) attack = CombatRules.Raised(attack, StanceGain("SKILL_SWORD", combat.LaunchStabGain(UniqueSkillLevel("US_SWORD3"), WorkStuntLevel("WORK_USKILL_XLCS") > 0)));

        // Armor Knowledge: the gun stance's defence coefficient becomes at least 0.5 / 0.75 / 1.0 (StanceDefenceCoefficient).
        int stancePenalty = (int)Math.Round(StanceDefenceCoefficient(fight) * 100) - 100;
        bool pair = OffHandWeapon != null;
        if (pair) stancePenalty = (stancePenalty + (int)Math.Round(StanceDefenceCoefficient(OffHandSkill) * 100) - 100) / 2; // the mean of both hands
        int percent = 100 + stancePenalty + combat.DefencePromotionPercentPerLevel * UniqueSkillLevel("US_HAND2");
        int flat = 0;
        if (StateActive("IsUSAxe3"))
        {
            percent -= StanceGain("SKILL_AXE", Math.Min(0, stancePenalty));
            flat = StanceGain("SKILL_AXE", combat.DefensiveStanceDefencePerLevel * Math.Max(0, UniqueSkillLevel("US_AXE3") - 1));
        }
        int hit = combat.BaseHitRatio + skill + combat.HitBonus.GetValueOrDefault(fight) + WornSum("AddHitRatio");
        if (StateActive("IsUSFalchion3"))
        {
            // Enhanced Fury Slash halves the defence Fury Slash costs.
            percent -= combat.DebuffPercentPerLevel * UniqueSkillLevel("US_FALCHION3") / (WorkStuntLevel("WORK_USKILL_KK") > 0 ? 2 : 1);
            hit += StanceGain("SKILL_FALCHION", combat.BuffPercentPerLevel * UniqueSkillLevel("US_FALCHION3"));
        }
        int defence = WornSum("AddDF") + (fight == BareHands ? bare / 2 : 0);

        // Buffs (docs/buffs.md): flat points, then percentages.
        MaxHp = Math.Max(1, (MaxHp + BuffEffect("MaxHP")) * (100 + BuffPercent("MaxHP", MaxHp)) / 100);
        MaxSp = Math.Max(1, (MaxSp + BuffEffect("MaxSP")) * (100 + BuffEffect("MaxSPPercent")) / 100);
        attack = (attack + BuffEffect("AT")) * (100 + BuffEffect("ATPercent")) / 100;
        _plainAttack = Math.Max(1, (plain + BuffEffect("AT")) * (100 + BuffEffect("ATPercent")) / 100);
        hit = (hit + BuffEffect("Hit")) * (100 + BuffPercent("Hit", hit)) / 100;
        // Dodge grows with the fighting skill in hand, not with Bare-handed Fighting (BBO live: 5 from the dress + the
        // sword / axe / falchion / gun level at every level change, whatever her Bare-handed level; docs/research/bbo-deep/land.md)
        int nimble = skill + WornSum("AddDodgeRatio");
        int dodge = (nimble + BuffEffect("Dodge")) * (100 + BuffPercent("Dodge", nimble)) / 100;
        if (pair) defence = defence * combat.PairArmourPercent / 100;
        int guarded = defence * Math.Max(0, percent) / 100 + flat;
        int defended = (guarded + BuffEffect("DF")) * (100 + BuffPercent("DF", guarded)) / 100;

        Properties["MaxHP"] = MaxHp;
        Properties["MaxSP"] = MaxSp;
        Properties["AT"] = Math.Max(1, attack);
        Properties["DF"] = Math.Max(0, defended);
        Properties["HitRatio"] = Math.Max(0, hit);
        Properties["DodgeRatio"] = Math.Max(0, dodge);
        Properties["Level"] = TotalSkillLevel;

        // 0.70 sheet rows [server: the client shows them, nothing defines them]: Level = total skill level; Shocking Strike =
        // the sword's passive critical chance + critical buffs; Damage Bonus = damage buffs; Parry = the axe's passive block
        // chance; Damage Reduction = the share a block takes off; Technique = weapon skill + its hit bonus; Physique =
        // Bare-handed Fighting, Reaction = dodge, Willpower = Medicine.
        int passive = combat.PassiveChancePercentPerLevel;
        int ward = fight == "SKILL_AXE" ? passive * UniqueSkillLevel("US_AXE2") : 0;
        // WorkLevel = the vocation level (0.70 HUD portrait number, sheet row "Level", the level over the head), WorkExp /
        // WorkExpMax = the HUD bar track_mainskillload [client RE: wn_3dwnd 0x1015b187]; docs/research-vocation-070.md
        (int workLevel, long workExp, long workNext) = VocationRule.Progress(VocationExperience);
        Properties["WorkLevel"] = workLevel;
        Properties["WorkExp"] = (int)Math.Min(int.MaxValue, workExp);
        Properties["WorkExpMax"] = (int)Math.Min(int.MaxValue, workNext);
        Properties["DoubleDamage"] = Math.Max(0, (fight == "SKILL_SWORD" ? passive * UniqueSkillLevel("US_SWORD2") : 0) + BuffEffect("CritPercent") + GearEffect(GearEffects.Critical));
        Properties["DoubleDamage0_"] = 0;
        Properties["AddDamageScope"] = Math.Max(0, DamageBonus);
        int reduction = GearEffect(GearEffects.Reduction);
        Properties["AddDamageSco0_"] = ward > 0 ? 100 - BlockTakenPercent() : reduction;
        // beside an axe's Block the row shows the Block; its tooltip names the gear's share
        Properties["GearReduction"] = reduction;
        // these five are unsigned on the wire: a gun's hit bonus is -17, so below Shooting 17 Technique read 4294967283
        // (Soldier96 2026-12-26, UI-11). Display only: HitRatio above already keeps its own floor.
        Properties["Ward"] = Math.Max(0, ward + BuffEffect("Parry") + GearEffect(GearEffects.Parry));
        Properties["SkillHap"] = Math.Max(0, skill + combat.HitBonus.GetValueOrDefault(fight) + BuffEffect("Technique"));
        Properties["Physique"] = Math.Max(0, bare + BuffEffect("Physique"));
        Properties["Response"] = Math.Max(0, Math.Max(0, dodge) + BuffEffect("Reaction"));
        Properties["Backbone"] = Math.Max(0, SkillLevel(Medicine) + BuffEffect("Willpower"));
    }

    /// <summary>Attack without Launch Stab's gain.</summary>
    private int _plainAttack = 1;

    /// <summary>The attack of a special skill's blow: Launch Stab raises ordinary blows only. With its gain on Sword Dance's five
    /// blows the pair gave +83 % damage over a minute against a boss and beat an equal player in one go (measured 2026-12-26).</summary>
    public int StrikeAttack => _offHandBlow ? OffHandAttack() : StateActive("IsUSSword3") ? Math.Min(_plainAttack, Properties.Int("AT")) : Properties.Int("AT");

    /// <summary>The damage of an ordinary blow against a defence (Launch Stab: CombatRules.RaisedDamage).</summary>
    private int BlowDamage(int defence, int percent = 100, bool player = false) => CombatRules.RaisedDamage(Rule.Combat, _offHandBlow ? StrikeAttack : Properties.Int("AT"), StrikeAttack, defence, OwnPercent(PairPercent(percent, player)));

    private int MonsterDefence(MonsterDefinition monster, MonsterState state)
        => CombatRules.Reduced(monster.Defence, state.WeakenedBy("DF"));

    private int MonsterDodge(MonsterDefinition monster, MonsterState state)
        => CombatRules.Reduced(CombatRules.MonsterDodge(Rule.Combat, monster), state.WeakenedBy("Dodge"));

    private int MonsterHit(MonsterDefinition monster, MonsterState state)
        => CombatRules.Reduced(CombatRules.MonsterHit(Rule.Combat, monster), state.WeakenedBy("Hit"));

    public void Attack(MonsterDefinition monster)
    {
        MonsterState state = Context.World.Monster(monster, Copy);
        if (state.Dead || Mover == null || Hp <= 0) return;
        // the own deck sailors are not to be struck (BoardingDirectory)
        if (Boarding.Friendly(this, monster) || !MaySee(monster)) return;
        long now = GameClock.TickCount64;
        if (now < _nextAttackAt || Stunned) return;
        CombatRuleSet rules = Rule.Combat;
        // the loaded pistol of the off hand takes the place of this swing (ClientSession.DualWield.cs)
        (float px, float pz) = Mover.Now();
        float distance = AttackReach > rules.MeleeReach ? MathF.Sqrt((state.X - px) * (state.X - px) + (state.Z - pz) * (state.Z - pz)) : 0;
        if (TryOffHandShot(monster, state, distance) || TryOffHandCut(monster, state, distance)) return;
        CountMainBlow();
        string fight = FightingSkill();
        _nextAttackAt = now + StanceDelay(rules.AttackMilliseconds.GetValueOrDefault(fight) * 100 / Math.Max(25, 100 + BuffEffect("AttackSpeedPercent")));
        bool hits = HolyGunBlow || CombatRules.Hits(rules, Properties.Int("HitRatio"), MonsterDodge(monster, state));
        // Critical Stab (US_SWORD2, the sword's passive): its blow is the stunt clip skill4_2 (ActGroup.ini 310), whose
        // .ani event zskill4_2 shows sub_yyshine04 (spec48 effect\yyshine04.drm) on s_body [approx: clip choice read from
        // the data, the 0.70 roll site not decoded]. Was the plain swing, so the effect never showed.
        bool criticalStab = hits && fight == "SKILL_SWORD" && !StateActive("IsUSSword3")
            && CombatRules.Chance(PassiveChance(rules.PassiveChancePercentPerLevel * UniqueSkillLevel("US_SWORD2")));
        PlayAction(criticalStab ? StuntAction("US_SWORD2") : Context.Data.Actions.Attack, criticalStab ? "(critical stab)" : "(attack swing)", attack: true);
        Context.World.Provoke(monster, this);

        if (!hits)
        {
            ShowMiss(monster.Id);
            ComboMissed();
            return;
        }
        UseItemSkills(struck: false);
        WearWeapon();
        // Combo Hit: the damage built up by the blows before (ClientSession.LandStunts.cs).
        int dealt = BlowDamage(MonsterDefence(monster, state)) + ComboHit();
        dealt = WithDamageBonus(dealt);
        uint colour = 0xffff00;
        if (criticalStab || RollCritical())
        {
            // Enhanced Critical Stab: the sword passive's critical hits deal N % more.
            int critical = criticalStab ? RoutePercent("WORK_USKILL_YHCS", rules.CriticalDamagePercent) : rules.CriticalDamagePercent;
            dealt = Math.Max(1, dealt * critical / 100);
            colour = 0xff8000;
        }
        dealt += ProcsOnMonster(monster, state, dealt);
        if (!Wound(monster, state, dealt, colour)) return;
        PetJoinsOwner(monster);

        string second = fight switch
        {
            "SKILL_FALCHION" => "US_FALCHION2",
            "SKILL_SHOT" => "US_SHOT2",
            _ => "",
        };
        if (second.Length == 0 || (fight == "SKILL_SHOT" && HolyGunStopsRapidFire)) return;
        if (!CombatRules.Chance(PassiveChance(rules.PassiveChancePercentPerLevel * UniqueSkillLevel(second)))) return;
        Wound(monster, state, BlowDamage(MonsterDefence(monster, state), SecondHitPercent(fight)), 0xff8000);
    }

    /// <summary>To the others in sight who may know of the monster (a private bounty target is not mentioned to strangers).</summary>
    private void ToWitnesses(MonsterDefinition monster, byte[] body, string note)
    {
        foreach (ClientSession other in Others().Where(other => other.MaySee(monster))) other.Send(body, note);
    }

    public void TakeMonsterHit(MonsterDefinition monster, MonsterState state)
    {
        if (Mover == null || Hp <= 0 || AtSea || Scene != monster.Scene) return;
        if (GameClock.TickCount64 < state.StunnedUntil) return;
        bool shot = !Context.World.CanStrike(monster, state, this);
        if (shot && !Context.World.CanShoot(monster, state, this)) return;
        if (state.TargetsPet && PetTakesMonsterHit(monster, state)) return;
        CombatRuleSet rules = Rule.Combat;
        MarkAttacked();
        byte[] swing = ScenePackets.PlayAction(monster.Id, Context.Data.Actions.Attack, attack: true);
        Send(swing, "(monster swings)");
        if (monster.Bounty?.Holder == this) Bounties.Engage(monster);
        ToWitnesses(monster, swing, "(monster swings)");
        Retort(monster);
        if (!CombatRules.Hits(rules, MonsterHit(monster, state), Properties.Int("DodgeRatio")))
        {
            Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, "Miss", 0xffffff), "(miss)");
            return;
        }
        int taken = CombatRules.Damage(rules, monster.Attack, Math.Max(0, Properties.Int("DF") - BossDefenceLoss));
        if (shot) taken = Math.Max(1, taken * monster.ShotPercent / 100);
        // Execute (research: Patty kills a target below 4,000 HP with one blow).
        if (Context.Data.Research070.Boss(monster.Boss) is { ExecuteBelowHp: > 0 } executor && Hp < executor.ExecuteBelowHp) taken = Math.Max(taken, Hp);
        taken = DefendBlow(taken, out bool parried);
        taken = ReduceTaken(taken);
        if (taken <= 0)
        {
            Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, "Absorb", 0xffffff), "(shield)");
            return;
        }
        WakeOnDamage();
        WearArmour();
        string hit = parried ? "ward" : "wound";
        Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"-{taken}", 0xff0000, hit, state.X, GroundAt(state.X, state.Z, monster.Y), state.Z), "(damage number)");
        ToOthers(ChatPackets.Effect(ObjectId, hit, state.X, GroundAt(state.X, state.Z, monster.Y), state.Z), "(wound)");
        if (taken > 0) MarkInCombat();
        if (Hp - taken > 0)
        {
            SetHp(Hp - taken);
            MonsterDebuff(monster);
            // Soul of Sabre: the counter blow earns no experience, nor does a kill it makes (17173 2007-03-31 [high]).
            if (StateActive("IsUSFalchion4") && !state.Dead)
                Wound(monster, state, BlowDamage(MonsterDefence(monster, state), rules.CounterDamagePercent), 0xff8000, experience: false);
            return;
        }

        if (monster.Guard)
        {
            ArrestedByGuard(monster, state);
            return;
        }
        state.Target = null;
        // beaten on the boarding deck: the ship is lost, not the captain's life (no land death on top of the sea loss)
        if (Boarding.CaptainFalls(this, monster.Name)) return;
        KnockedOutBy(monster);
    }

    /// <summary>
    /// The defender's share of a blow that landed: the axe passive's Block (US_AXE2, BlockTakenPercent) or else a parry, the
    /// 0.70 sheet's Parry row (Ward): "the chance to take only half of the damage" (Suspend.ini Other_000010481) [client].
    /// The chance is the parry rating from Swordplay and parry buffs in percent, capped at ParryCapPercent [estimate]. A
    /// parried blow plays the client's SpecialEffect [ward] instead of [wound] (0.70 SpecialEffect.ini).
    /// </summary>
    public int DefendBlow(int taken, out bool parried)
    {
        CombatRuleSet rules = Rule.Combat;
        parried = false;
        if (taken <= 0) return taken;
        if (FightingSkill() == "SKILL_AXE" && CombatRules.Chance(PassiveChance(rules.PassiveChancePercentPerLevel * UniqueSkillLevel("US_AXE2"))))
        {
            parried = true;
            return Math.Max(1, taken * BlockTakenPercent() / 100);
        }
        if (!CombatRules.Chance(ParryChance)) return taken;
        parried = true;
        return Math.Max(1, taken * Math.Clamp(rules.ParryDamagePercent, 0, 100) / 100);
    }

    /// <summary>The chance (percent) that a blow is parried for half damage: the parry rating of buffs, Swordplay and worn gear, capped.</summary>
    public int ParryChance => Math.Clamp(BuffEffect("Parry") + GearEffect(GearEffects.Parry), 0, Math.Clamp(Rule.Combat.ParryCapPercent, 0, 100));

    private void ShowMiss(int objectId)
    {
        Send(ChatPackets.FloatingText(objectId, "Miss", 0xffffff), "(miss)");
    }

    /// <summary>
    /// Combat experience of one hit (data/game/research/RESEARCH_GAPS3.md Q3): floor(min(damage, HP left) / max HP x kill EXP),
    /// which matches the floating Exp+N of the 2010-2011 videos to the integer (crab 4 dmg -> 39, 3 -> 29; red fox 24 -> 176;
    /// goat 22 -> 264). A full solo kill so pays about twice the kill EXP. Monsters without a KillExp keep the old rule
    /// damage x (level + 1) x CombatExperiencePerDamage.
    /// </summary>
    /// <summary>The experience a blow pays at once: its HitExperience, or nothing for the killing blow, whose experience is the
    /// kill's (CreditKill) [BBO live, docs/research/bbo-deep/land.md].</summary>
    public static long BlowExperience(MonsterDefinition monster, int damage, int hpLeft, int perDamage)
        => damage >= hpLeft ? 0 : HitExperience(monster, damage, hpLeft, perDamage);

    public static long HitExperience(MonsterDefinition monster, int damage, int hpLeft, int perDamage)
    {
        long dealt = Math.Min(Math.Max(0, damage), Math.Max(0, hpLeft));
        return monster.KillExp > 0 ? dealt * monster.KillExp / Math.Max(1, monster.Hp) : dealt * (monster.Level + 1) * perDamage;
    }

    /// <summary>Fighting experience into the weapon skill; Bare-handed Fighting gains BareHandedSharePercent of it at the same
    /// time (tristansguide ~1.6x [high]). A pet adds nothing here: under the IGG pet rules the pet earns its own EXP and the
    /// owner gets the experience of the monsters it kills (docs/pets.md). Weapons of two schools share it (PairExperience).</summary>
    /// <param name="amount">Before the level gap.</param>
    /// <param name="worth">What the whole enemy pays for its kill, for the safeguard of a pair.</param>
    /// <param name="gapLevel">The monster's level, 0 where the level gap does not count.</param>
    /// <param name="share">Percent of the amount that is his (a teammate's).</param>
    private void GainFightExperience(long amount, double worth, int gapLevel = 0, int share = 100)
    {
        if (amount <= 0) return;
        SkillRules rules = Rule.Skills;
        int Gap(string skill) => gapLevel == 0 ? 100 : rules.LevelGapPercent(SkillLevel(skill), gapLevel);
        bool pair = SharesExperience;
        // the bare hands learn once, as beside the main weapon alone
        string fight = pair ? FightingSkill() : BlowSkill;
        long whole = amount * share * Gap(fight) / 10000;
        // fighting experience does not count toward the vocation again: kills pay it directly (CreditKill)
        _fightExperience = true;
        try
        {
            if (pair) PairExperience(amount * share / 100, worth, Gap);
            else GainSkillExperience(fight, whole);
            if (fight != BareHands) GainSkillExperience(BareHands, whole * rules.BareHandedSharePercent / 100);
        }
        finally
        {
            _fightExperience = false;
        }
    }

    /// <summary>Set while fighting experience is paid (ShareSkillExperience skips it).</summary>
    private bool _fightExperience;

    /// <summary>Places where this visit's captain was told that the monsters are far below him.</summary>
    private readonly HashSet<int> _levelGapTold = [];

    /// <summary>
    /// The share of the monster's experience for the level of the weapon in use (SkillRules.LevelGapPercent, Reborn's own rule).
    /// Whole for a bounty's target, whose sheet was written for this captain, and on a boarding deck, where the sailors fight
    /// with his own strength. Said once in each place, with the figures.
    /// </summary>
    private int LevelGapPercent(MonsterDefinition monster)
    {
        int gapLevel = GapLevel(monster);
        if (gapLevel == 0) return 100;
        int level = SkillLevel(BlowSkill), percent = Rule.Skills.LevelGapPercent(level, gapLevel);
        if (SharesExperience) TellPairGap(monster);
        else if (percent < 100 && _levelGapTold.Add(monster.Scene))
            SystemMessage($"The {monster.Name} is {level - Math.Max(1, monster.Level)} levels below your weapon skill and gives only {percent} % of its experience. Silver, spoils and quests stay the same.");
        return percent;
    }

    /// <summary>The level the level gap counts from, 0 where it does not count.</summary>
    private int GapLevel(MonsterDefinition monster)
        => monster.Guard || monster.Bounty != null || Boarding.ActorOf(monster) != null ? 0 : Math.Max(1, monster.Level);

    /// <summary>What a monster pays for its kill; one without a KillExp pays by the damage (HitExperience).</summary>
    private double KillWorth(MonsterDefinition monster)
        => monster.KillExp > 0 ? monster.KillExp : (double)monster.Hp * (monster.Level + 1) * Rule.Skills.CombatExperiencePerDamage;

    /// <summary>Vocation experience of a kill (VocationRules.KillShare: 40 % of KillExp [BBO live]), with a chat line and one floating sum for a run of kills.</summary>
    public void GainKillVocation(MonsterDefinition monster, int share = 100, int of = 100)
        => GainVocationExperience(VocationRule.KillShare(monster, Character.PaidWeapon(FightingSkill()), Character.PaidRoute) * share / of, kill: true);

    /// <summary>The kill of a monster credited to this player: silver, kill EXP (teammates in the scene get PartyExperiencePercent
    /// of it each, 17173 2005-07-23 [high]), spoils, quest and event kills.</summary>
    private void CreditKill(MonsterDefinition monster, bool experience, ClientSession recipient, List<ClientSession> party)
    {
        int gold = monster.GoldMax > monster.Gold ? Random.Shared.Next(monster.Gold, monster.GoldMax + 1) : monster.Gold;
        if (gold > 0)
        {
            recipient.SetMoney(recipient.Money + gold);
            recipient.SystemMessage($"You defeated the {monster.Name} and found {gold:N0} silver coins.");
        }
        else
        {
            SystemMessage($"You defeated the {monster.Name}.");
        }
        if (experience && monster.KillExp > 0)
        {
            int own = LevelGapPercent(monster);
            GainFightExperience(monster.KillExp, monster.KillExp, GapLevel(monster));
            GainKillVocation(monster, own);
            if (party.Count > 1)
                foreach (ClientSession mate in party.Where(m => m != this))
                {
                    // each by the level of his own weapon
                    int share = Rule.Skills.PartyExperiencePercent * mate.LevelGapPercent(monster);
                    mate.GainFightExperience(monster.KillExp, monster.KillExp, mate.GapLevel(monster), Rule.Skills.PartyExperiencePercent);
                    // teammates get the same share of the kill's vocation experience as of its kill EXP [server]
                    mate.GainKillVocation(monster, share, 10000);
                }
        }
        if (monster.Bounty == null)
            foreach (var mate in party) mate.DiscoverCreature(monster);
        // treasure map pieces come with the spoils (RollLoot, ClientSession.Treasure TreasurePieceLoot)
        Save();
        Log.Info(Tag, $"{Name} killed {monster.Name}");
    }

    private long _claimWarnedAt;

    private void WarnClaimed(MonsterDefinition monster, MonsterState state)
    {
        long now = GameClock.TickCount64;
        if (now - _claimWarnedAt < 5000) return;
        _claimWarnedAt = now;
        SystemMessage($"The {monster.Name} is claimed by {state.Owner?.Name} (yellow name): no experience or spoils for you while it is.");
    }

    private bool Wound(MonsterDefinition monster, MonsterState state, int dealt, uint colour, bool experience = true)
    {
        if (state.Dead) return false;
        if (Boarding.Friendly(this, monster) || !MaySee(monster)) return false;
        if (monster.Bounty?.Holder == this) Bounties.Engage(monster);
        // Yellow name (17173 2007-03-14 [high]): the first attacker's claim holds until 20 s after his last hit; a hit on a
        // claimed monster earns nothing, and the kill, its experience and its spoils go to the claim holder.
        bool claimed = Context.World.ClaimedByOther(state, this);
        if (claimed) WarnClaimed(monster, state);
        else Context.World.Claim(state, this);
        if (monster.Guard)
        {
            experience = false;
            OffendGuards(monster);
        }
        if (monster.OnlyCopy != 0) experience = false; // an expedition pays by the stop, not by the blow
        // The killing blow pays the kill's EXP only (CreditKill), not a share of the HP it took as well (BBO live: the
        // lethal hit's counter rose by exactly 2 x the 0.70 KillExp, the BBO kill value; docs/research/bbo-deep/land.md).
        if (experience && !claimed)
        {
            LevelGapPercent(monster); // says it once
            GainFightExperience(BlowExperience(monster, dealt, state.Hp, Rule.Skills.CombatExperiencePerDamage), KillWorth(monster), GapLevel(monster));
        }
        state.Hp -= dealt;
        if (dealt > 0) MarkInCombat();
        List<ClientSession> everyone = [this, .. Others().Where(other => other.MaySee(monster))];
        (float x, float z) = Mover!.Now();
        // the number goes to the attacker only; bystanders see the wound (the 0.70 client draws every number it is sent)
        Send(ChatPackets.FloatingText(monster.Id, $"-{dealt}", colour, "wound", x, GroundAt(x, z, Height), z), "(damage number)");
        ToWitnesses(monster, ChatPackets.Effect(monster.Id, "wound", x, GroundAt(x, z, Height), z), "(wound)");

        if (state.Hp > 0)
        {
            byte[] update = ScenePackets.ObjectProperties(monster.Id, new PropertyBag
            {
                ["HP"] = state.Hp,
                ["RatioHP"] = 100 * state.Hp / Math.Max(1, monster.Hp),
            });
            foreach (ClientSession session in everyone) session.Send(update, "(monster hp)");
            return true;
        }

        state.Dead = true;
        state.Target = null;
        // a deck fight's sailor or captain: no silver, spoils or respawn; his fall counts in the boarding (BoardingDirectory)
        if (Boarding.ActorOf(monster) != null)
        {
            Context.World.ScheduleRespawn(monster, Copy);
            Boarding.ActorDown(monster, Copy, experience ? this : null);
            return true;
        }
        if (monster.OnlyCopy != 0)
        {
            Context.World.ScheduleRespawn(monster, Copy); // the corpse fades; nothing returns inside a copy
            Overland.Down(monster);
            return true;
        }
        ClientSession credited = claimed && state.Owner is { } owner ? owner : this;
        if (credited != this) SystemMessage($"The {monster.Name} falls, but {credited.Name} claimed it first.");
        var party = credited.PartyRecipients();
        var recipient = credited.RewardRecipient(party);
        credited.CreditKill(monster, (experience || claimed) && !monster.Guard, recipient, party);
        // The corpse stays a while (World.ScheduleRespawn: research gaps3_respawn corpse fade), then the spot returns.
        Context.World.ScheduleRespawn(monster, Copy);
        if (monster.Boss.Length > 0) Context.World.BossDied(monster, Copy, this);
        // the killer himself walks to a corpse out of reach first; a teammate's share shows at once (ClientSession.Spoils)
        recipient.LootCorpse(monster, Copy, walk: recipient == this);
        if (recipient != credited) recipient.Save();
        if (monster.Bounty is { } bounty)
        {
            foreach (ClientSession mate in party) mate.DeedKill(monster, party.Count);
            Bounties.TargetDown(bounty);
            return false;
        }
        foreach (var mate in party)
        {
            mate.DeedKill(monster, party.Count);
            mate.OnMonsterKilled(monster.Id);
            mate.OnEventMonsterKilled(monster);
        }
        return false;
    }
}
