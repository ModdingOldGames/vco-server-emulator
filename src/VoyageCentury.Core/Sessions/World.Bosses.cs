using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Instance floor bosses of the 0.70 research (research070.json Bosses; docs/instances-colonies-arenas.md "Floor bosses"):
/// add waves (Lens: 10 lizards every 30 s below 2/3 HP; Patty: 3 warriors of 240,000 HP every 3 minutes), area damage
/// (Maya: 20,000 HP a second for 5 s), sleep and silence (Mayan Clan Leader 40 s / 15 s), execute (Patty: a blow on a target
/// below 4,000 HP kills), a second phase (Dante rises as his 650,000 HP skeleton and takes 1,000 defence from the party).
/// The adds are dormant monsters of the floor (MonsterDefinition.SummonedBy) woken here; nothing is created at run time.
/// Intervals the research does not give (area attack every 60 s, the defence loss for 30 s) are [server].
/// </summary>
public sealed partial class World
{
    private void TickBosses()
    {
        Research070Rules research = _context.Data.Research070;
        if (research.Bosses.Count == 0) return;
        long now = GameClock.TickCount64;
        foreach (((int id, int copy), MonsterState state) in _monsters.ToList())
        {
            if (state.Dead || state.Target == null || !_context.Data.Monsters.TryGetValue(id, out MonsterDefinition? boss)) continue;
            if (research.Boss(boss.Boss) is not { } rule) continue;
            List<ClientSession> players = InScene(boss.Scene, copy).Where(s => s.Hp > 0 && !s.AtSea).ToList();
            if (players.Count == 0) continue;
            if (rule.SummonCount > 0 && !rule.SummonOnDeath && rule.SummonEverySeconds > 0
                && (rule.SummonBelowPercent >= 100 || 100L * state.Hp < (long)boss.Hp * rule.SummonBelowPercent))
            {
                if (state.NextWaveAt == 0) state.NextWaveAt = rule.SummonBelowPercent >= 100 ? now + rule.SummonEverySeconds * 1000L : now;
                if (now >= state.NextWaveAt)
                {
                    state.NextWaveAt = now + rule.SummonEverySeconds * 1000L;
                    int woken = Summon(boss, rule, copy, state.Target);
                    if (woken > 0)
                        foreach (ClientSession player in players) player.SystemMessage($"{boss.Name} calls for help: {woken} more join the fight!", SystemMessageKind.System);
                }
            }
            if (rule.AoePerSecond > 0 && rule.AoeEverySeconds > 0) TickStorm(boss, rule, state, players, now);
            if (rule.SleepSeconds > 0 && rule.AoeEverySeconds > 0) TickSleep(boss, rule, state, players, now);
        }
    }

    /// <summary>
    /// The area attack (research: 20,000 HP a second for 5 s, every AoeEverySeconds [server]): the boss first gathers power
    /// for AoeWarningSeconds (announced, with the radius); a stun landing on it meanwhile breaks the cast. Then the storm
    /// breaks round the spot where it began: every second it hits the players within AoeRadius (shields, damage reduction
    /// and Morale apply) and silences those it catches. Correct play is to step out of the circle or to stun the boss.
    /// </summary>
    private static void TickStorm(MonsterDefinition boss, BossRule rule, MonsterState state, List<ClientSession> players, long now)
    {
        if (state.NextAoeAt == 0) state.NextAoeAt = now + rule.AoeEverySeconds * 500L;
        if (state.AoeCastAt == 0 && now >= state.NextAoeAt && now >= state.AoeUntil)
        {
            state.AoeCastAt = now + Math.Max(0, rule.AoeWarningSeconds) * 1000L;
            state.AoeX = state.X;
            state.AoeZ = state.Z;
            foreach (ClientSession player in players)
                player.SystemMessage($"{boss.Name} gathers power: get {rule.AoeRadius:0} metres away from it or stun it!", SystemMessageKind.System);
        }
        if (state.AoeCastAt != 0 && now < state.AoeCastAt && rule.AoeInterruptible && now < state.StunnedUntil)
        {
            state.AoeCastAt = 0;
            state.NextAoeAt = now + rule.AoeEverySeconds * 1000L;
            foreach (ClientSession player in players) player.SystemMessage($"{boss.Name} is stunned: its storm breaks up.", SystemMessageKind.System);
            return;
        }
        if (state.AoeCastAt != 0 && now >= state.AoeCastAt)
        {
            state.AoeCastAt = 0;
            state.NextAoeAt = now + rule.AoeEverySeconds * 1000L;
            // The sleep follows the storm's end: 40 s asleep end before the next warning (60 s cycle) [server timing].
            state.NextSleepAt = now + Math.Max(1, rule.AoeSeconds) * 1000L;
            state.AoeUntil = now + Math.Max(1, rule.AoeSeconds) * 1000L;
            foreach (ClientSession player in players)
            {
                player.SystemMessage($"{boss.Name} unleashes a storm of power!", SystemMessageKind.System);
                if (rule.SilenceSeconds > 0 && InStorm(player, rule, state)) player.BossSilence(boss, rule.SilenceSeconds);
            }
        }
        if (now < state.AoeUntil)
            foreach (ClientSession player in players.Where(p => InStorm(p, rule, state))) player.TakeBossDamage(boss, rule.AoePerSecond);
    }

    private static bool InStorm(ClientSession player, BossRule rule, MonsterState state)
    {
        if (player.Mover == null) return false;
        (float x, float z) = player.Mover.Now();
        float dx = x - state.AoeX, dz = z - state.AoeZ;
        return dx * dx + dz * dz <= rule.AoeRadius * rule.AoeRadius;
    }

    /// <summary>
    /// The sleep (Mayan Clan Leader 40 s): when a storm ends the boss puts its target to sleep and turns on the nearest other
    /// player [server: timing and retarget], so the sleeper wakes before the next storm's warning (60 s cycle); damage wakes
    /// him earlier, Immune buffs (first-aid kits, Holy Defense) and Willpower resist it. The party's answer is a second tank.
    /// </summary>
    private void TickSleep(MonsterDefinition boss, BossRule rule, MonsterState state, List<ClientSession> players, long now)
    {
        if (state.NextSleepAt == 0 || now < state.NextSleepAt || state.Target == null) return;
        state.NextSleepAt = now + rule.AoeEverySeconds * 1000L;
        ClientSession sleeper = state.Target;
        if (!sleeper.BossSleep(boss, rule.SleepSeconds)) return;
        (float sx, float sz) = sleeper.Mover?.Now() ?? (state.X, state.Z);
        ClientSession? next = players.Where(p => p != sleeper && p.Hp > 0 && !p.Asleep)
            .OrderBy(p => { (float x, float z) = p.Mover!.Now(); return (x - sx) * (x - sx) + (z - sz) * (z - sz); }).FirstOrDefault();
        if (next != null) state.Target = next;
    }

    /// <summary>Lets one that was away come, at its place (the enemies of our own rooms).</summary>
    public void Wake(MonsterDefinition monster, int copy)
    {
        MonsterState state = Monster(monster, copy);
        if (!state.Dead) return;
        (state.Hp, state.Dead, state.Fled, state.X, state.Z, state.Target) = (monster.Hp, false, false, monster.X, monster.Z, null);
        state.Weakened.Clear();
        ClearCorpse(monster, copy);
        foreach (ClientSession session in InScene(monster.Scene, copy)) session.SendMonster(monster, "(comes)");
    }

    /// <summary>Wakes the dead adds of a boss rule in one copy (at their places beside the boss); returns how many rose.</summary>
    public int Summon(MonsterDefinition boss, BossRule rule, int copy, ClientSession? target)
    {
        int woken = 0;
        long now = GameClock.TickCount64;
        foreach (MonsterDefinition add in _context.Data.Monsters.Values.Where(m => m.SummonedBy == rule.Key && m.Scene == boss.Scene).OrderBy(m => m.Id).ToList())
        {
            if (woken >= Math.Max(1, rule.SummonCount)) break;
            MonsterState state = Monster(add, copy);
            if (!state.Dead) continue;
            state.Hp = add.Hp;
            state.Dead = false;
            state.Fled = false;
            state.X = add.X;
            state.Z = add.Z;
            state.Weakened.Clear();
            state.Target = target != null && target.InWorld && target.Scene == boss.Scene && target.Copy == copy ? target : null;
            state.NextAttackAt = now + _context.Data.Rules.Combat.MonsterAttackMilliseconds / 2;
            ClearCorpse(add, copy);
            foreach (ClientSession session in InScene(boss.Scene, copy)) session.SendMonster(add, "(boss summons)");
            woken++;
        }
        if (woken > 0) Log.Info("Boss", $"{boss.Name} (copy {copy}) summons {woken}");
        return woken;
    }

    /// <summary>A boss fell: its second phase rises (Dante's skeleton) and the party loses defence for a while.</summary>
    public void BossDied(MonsterDefinition boss, int copy, ClientSession killer)
    {
        if (_context.Data.Research070.Boss(boss.Boss) is not { SummonOnDeath: true } rule) return;
        if (Summon(boss, rule, copy, killer) == 0) return;
        foreach (ClientSession player in InScene(boss.Scene, copy).ToList())
        {
            player.SystemMessage($"{boss.Name} rises again from the grave!", SystemMessageKind.System);
            if (rule.DefenceLoss > 0) player.BossWeakenDefence(boss, rule.DefenceLoss, Math.Max(1, rule.DefenceLossSeconds));
        }
    }
}
