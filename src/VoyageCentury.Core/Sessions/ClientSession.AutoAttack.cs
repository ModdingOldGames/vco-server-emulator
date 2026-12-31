using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Land auto-attack. The beta client sends one 0x08 Interact when a hostile object is clicked and leaves the rest to the
/// server (audit 2, section 31.9: one click gave one swing at any distance). As in the original game the player then walks
/// up to the target and keeps swinging at the weapon's pace until the target dies, leaves, or the player does something else
/// (moves, talks, changes scene).
/// </summary>
public sealed partial class ClientSession
{
    private MonsterDefinition? _autoAttack;
    private float _approachX = float.NaN;
    private float _approachZ = float.NaN;

    private ClientSession? _autoAttackPlayer;

    /// <summary>How far this attack follows its target: Rule.Combat.ChaseLimit, or the distance at the click when that was
    /// further (up to three times the limit), so a click on a target in sight walks up to it instead of saying "too far".</summary>
    private float _chaseReach;

    private string _lastPrompt = "";
    private long _lastPromptAt;

    /// <summary>
    /// A refusal said once: the same text again within PromptRepeatMs is not repeated (Soldier96 2026-12-18 MSG-01 "The
    /// target is too far away" and TOOL-01 "Equip your ..." filled the chat with 3-5 copies from repeated clicks) [server].
    /// </summary>
    private void PromptOnce(string text, SystemMessageKind kind = SystemMessageKind.System)
    {
        long now = GameClock.TickCount64;
        // server bots read the refusals to change plans: they hear every one
        if (!IsBot && text == _lastPrompt && now - _lastPromptAt < PromptRepeatMs) return;
        _lastPrompt = text;
        _lastPromptAt = now;
        SystemMessage(text, kind);
    }

    public const int PromptRepeatMs = 8000;

    private float ChaseReachFrom(float tx, float tz)
    {
        float limit = Rule.Combat.ChaseLimit;
        if (Mover == null) return limit;
        (float x, float z) = Mover.Now();
        float distance = MathF.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z));
        return Math.Max(limit, Math.Min(distance + 5f, 3f * limit));
    }

    /// <summary>The monster (or player, by object id) the player is set on attacking (0 when idle).</summary>
    public int AutoAttackTarget => _autoAttack?.Id ?? _autoAttackPlayer?.ObjectId ?? 0;

    /// <summary>The player this one keeps attacking (arena, duel, guild war, siege, PK), null when none.</summary>
    public ClientSession? AutoAttackPlayer => _autoAttackPlayer;

    /// <summary>Where the one this player fights stands: the player he keeps attacking, else the monster he keeps attacking
    /// or has as combat target, in his scene (null when none, or at sea).</summary>
    private (float X, float Z)? CombatTargetAt()
    {
        if (Mover == null || AtSea) return null;
        if (_autoAttackPlayer is { InWorld: true, Mover: not null } player && player.Scene == Scene) return player.Mover.Now();
        MonsterDefinition? monster = _autoAttack ?? (CombatTarget != 0 && Context.Data.Monsters.TryGetValue(CombatTarget, out MonsterDefinition? target) ? target : null);
        if (monster == null || monster.Scene != Scene) return null;
        MonsterState state = Context.World.Monster(monster, Copy);
        return state.Dead ? null : (state.X, state.Z);
    }

    public void StartAutoAttack(MonsterDefinition monster)
    {
        if (AtSea || Hp <= 0 || Mover == null) return;
        if (Boarding.Friendly(this, monster) || !MaySee(monster)) return;
        // a click on the corpse whose spoils wait walks over to it; a new fight shows any spoils kept back at once
        if (Context.World.Monster(monster, Copy).Dead) { if (WalkToCorpse(monster)) return; }
        else ReleaseHeldSpoils();
        BreakOffCraft("fight");
        DrawWeapons();
        SwiftStrideFightBegins();
        bool changed = _autoAttack != monster;
        _autoAttackPlayer = null;
        _autoAttack = monster;
        _approachX = _approachZ = float.NaN;
        CombatTarget = monster.Id;
        MonsterState at = Context.World.Monster(monster, Copy);
        _chaseReach = ChaseReachFrom(at.X, at.Z);
        // 3DCO on the own player names the combat target: the beta's DLandRole shows it in the target panel and sends
        // 3DCS back when that object leaves the scene [RE].
        if (changed) SendSelection(monster.Id, HostileFunctions(true), "(combat target)");
        TickAutoAttack();
    }

    /// <summary>
    /// Land PvP as the monster auto-attack: one click on a player the rules let this player attack (arena opponent, duel
    /// partner, guild war / siege enemy, PK) walks up to him and keeps swinging until he is down, leaves, the rules stop
    /// allowing it, or the player does something else [server; the 2007 client sends one Interact per click as for
    /// monsters, audit 2 section 31.9].
    /// </summary>
    public void StartPlayerAutoAttack(ClientSession target)
    {
        if (AtSea || Hp <= 0 || Mover == null || target == this) return;
        ReleaseHeldSpoils();
        BreakOffCraft("fight");
        DrawWeapons();
        SwiftStrideFightBegins();
        bool changed = _autoAttackPlayer != target;
        _autoAttack = null;
        _autoAttackPlayer = target;
        _approachX = _approachZ = float.NaN;
        CombatTarget = target.ObjectId;
        if (target.Mover != null) { (float tx, float tz) = target.Mover.Now(); _chaseReach = ChaseReachFrom(tx, tz); }
        if (changed) SendSelection(target.ObjectId, SelectionFunctionsFor(target), "(combat target player)");
        TickAutoAttack();
    }

    public void StopAutoAttack()
    {
        if (_autoAttack == null && _autoAttackPlayer == null) return;
        _autoAttack = null;
        _autoAttackPlayer = null;
        _approachX = _approachZ = float.NaN;
        // 3DCT hides the player's ground/target marker (DIndicator) [RE].
        if (InWorld) Send(ChatPackets.Script(ProtocolConstants.SelfObjectId, CombatClearVerb), "(combat over)");
        ForgetSelection();
    }

    public const string CombatTargetVerb = "3DCO";
    public const string CombatClearVerb = "3DCT";

    /// <summary>Reach of the current weapon: melee weapons need the target next to the player, guns reach further.</summary>
    public float AttackReach => Rule.Combat.AttackReach.TryGetValue(FightingSkill(), out float reach) ? reach + GunReachBonus : Rule.Combat.MeleeReach;

    /// <summary>
    /// Where the walk up to a monster stops: a melee fighter 70 % into his reach, a gunner 1.5 m inside it. The gunner used to
    /// stop at 70 % too (8.4 of the 12 m), so every shot came from close by and the gun looked short-ranged (tester rc8
    /// "Guns should have a bit more range"). The reach itself (Combat.AttackReach, 12 m) stays: 0.70 gives no base number,
    /// only Longer Shot Range's "+1 to +5 meters" (Suspend.ini WORK_USKILL_SCZY4) [server].
    /// </summary>
    private float ApproachStop(float reach) => FightingSkill() == "SKILL_SHOT" ? Math.Max(0.3f, reach - 1.5f) : Math.Max(0.3f, reach * 0.7f);

    /// <summary>Longer Shot Range (route passive): +N units for ranged weapons.</summary>
    private float GunReachBonus => FightingSkill() == "SKILL_SHOT" ? (float)RouteValue("WORK_USKILL_SCZY") : 0f;

    /// <summary>Called by the world's combat clock (every 250 ms) and once when the attack starts.</summary>
    public void TickAutoAttack()
    {
        if (_autoAttackPlayer != null)
        {
            TickPlayerAutoAttack(_autoAttackPlayer);
            return;
        }
        MonsterDefinition? monster = _autoAttack;
        if (monster == null) return;
        MonsterState state = Context.World.Monster(monster, Copy);
        if (!InWorld || AtSea || Mover == null || Hp <= 0 || state.Dead || monster.Scene != Scene)
        {
            StopAutoAttack();
            return;
        }
        (float x, float z) = Mover.Now();
        float dx = state.X - x;
        float dz = state.Z - z;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        float reach = AttackReach;
        if (distance > reach)
        {
            // told to stay: it lets the target go rather than leave its place
            if (HoldsPlace)
            {
                if (!TryOffHandShot(monster, state, distance) && !ReachesFromHere(distance)) StopAutoAttack();
                return;
            }
            if (distance > Math.Max(Rule.Combat.ChaseLimit, _chaseReach))
            {
                PromptOnce("The target is too far away.");
                StopAutoAttack();
                return;
            }
            // a loaded pistol in the off hand fires on the way in; the walk goes on with the next tick
            if (TryOffHandShot(monster, state, distance))
            {
                _approachX = _approachZ = float.NaN;
                return;
            }
            // Walk up to the target (stop a little inside reach); re-aim only when the target moved.
            if (!float.IsNaN(_approachX) && Math.Abs(_approachX - state.X) < 0.5f && Math.Abs(_approachZ - state.Z) < 0.5f) return;
            _approachX = state.X;
            _approachZ = state.Z;
            float stop = ApproachStop(reach);
            float scale = (distance - stop) / distance;
            MoveTo(x + dx * scale, z + dz * scale);
            Log.Debug(Tag, $"{Name} closes in on {monster.Name} ({distance:F1} > {reach:F1})");
            return;
        }
        _approachX = _approachZ = float.NaN;
        TickAutoSkills();
        Attack(monster);
    }

    private void TickPlayerAutoAttack(ClientSession target)
    {
        if (!InWorld || AtSea || Mover == null || Hp <= 0 || target.Mover == null)
        {
            StopAutoAttack();
            return;
        }
        // the fight ended (knock-out, duel over, target left): stop quietly; a refused click already told the reason
        if (!MayAttackPlayer(target, out _))
        {
            StopAutoAttack();
            return;
        }
        (float x, float z) = Mover.Now();
        (float tx, float tz) = target.Mover.Now();
        float dx = tx - x;
        float dz = tz - z;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        string fight = FightingSkill();
        float reach = fight == "SKILL_SHOT" ? Pvp.ShootingReach + GunReachBonus : Pvp.MeleeReach;
        if (distance > reach)
        {
            if (distance > Math.Max(Rule.Combat.ChaseLimit, _chaseReach))
            {
                PromptOnce("The target is too far away.");
                StopAutoAttack();
                return;
            }
            if (TryOffHandShot(target, distance))
            {
                _approachX = _approachZ = float.NaN;
                return;
            }
            if (!float.IsNaN(_approachX) && Math.Abs(_approachX - tx) < 0.5f && Math.Abs(_approachZ - tz) < 0.5f) return;
            _approachX = tx;
            _approachZ = tz;
            // a gun fires from near its reach (a player moves on: a wider margin than at a monster)
            float stop = fight == "SKILL_SHOT" ? Math.Max(0.3f, reach - 3f) : Math.Max(0.3f, reach * 0.6f);
            float scale = (distance - stop) / distance;
            MoveTo(x + dx * scale, z + dz * scale);
            return;
        }
        _approachX = _approachZ = float.NaN;
        StrikePlayer(target);
    }
}
