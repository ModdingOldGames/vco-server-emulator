using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>Treasure guardians: dormant monsters of a dig spot (SummonedBy "treasure:&lt;spot&gt;") woken by the first dig of a
/// map in one copy; like boss adds they never return once killed (docs/systems-070.md "Treasure hunting").</summary>
public sealed partial class World
{
    public int WakeTreasureGuardians(TreasureSpot spot, int copy, ClientSession digger)
    {
        int woken = 0;
        long now = GameClock.TickCount64;
        string key = spot.GuardianKey;
        foreach (MonsterDefinition guard in _context.Data.Monsters.Values.Where(m => m.SummonedBy == key && m.Scene == spot.Scene).OrderBy(m => m.Id).ToList())
        {
            MonsterState state = Monster(guard, copy);
            if (!state.Dead) continue;
            state.Hp = guard.Hp;
            state.Dead = false;
            state.Fled = false;
            state.X = guard.X;
            state.Z = guard.Z;
            state.Weakened.Clear();
            state.Target = digger.InWorld && digger.Scene == spot.Scene && digger.Copy == copy ? digger : null;
            state.NextAttackAt = now + _context.Data.Rules.Combat.MonsterAttackMilliseconds;
            ClearCorpse(guard, copy);
            foreach (ClientSession session in InScene(spot.Scene, copy)) session.SendMonster(guard, "(treasure guardian)");
            woken++;
        }
        if (woken > 0) Log.Info("Treasure", $"{digger.Name} wakes {woken} guardian(s) of treasure spot {spot.Id} (copy {copy})");
        return woken;
    }

    /// <summary>The Magical Flute: every living monster of the player's scene and copy within the radius walks up to him and
    /// fights him (ClientSession.Treasure TryUseTreasureItem). Returns how many came.</summary>
    public int LureMonsters(ClientSession lurer, float radius)
    {
        if (lurer.Mover == null) return 0;
        (float x, float z) = lurer.Mover.Now();
        long now = GameClock.TickCount64;
        int lured = 0;
        foreach (MonsterDefinition definition in _context.Data.Monsters.Values.Where(m => m.Scene == lurer.Scene && lurer.MaySee(m)).ToList())
        {
            MonsterState state = Monster(definition, lurer.Copy);
            if (state.Dead) continue;
            float dx = state.X - x, dz = state.Z - z;
            float distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance > radius) continue;
            // only what can walk up to him comes: not through a wall or across a cliff (MonsterGround)
            if (!Reaches(definition, state, lurer)) continue;
            // stop a step short of him, on the side it came from, on open ground
            float stopX = x + dx / distance * 1.2f, stopZ = z + dz / distance * 1.2f;
            if (GroundOf(definition.Scene, lurer.Copy)?.Grid is { } grid && grid.IsWalkable(state.X, state.Z)) (stopX, stopZ) = grid.ClipToOpen(state.X, state.Z, stopX, stopZ);
            if (distance > 1.5f) Walk(definition, state, stopX, stopZ, fled: false, lurer.Copy);
            state.Fled = false;
            if (state.Target == null) state.NextAttackAt = now + _context.Data.Rules.Combat.MonsterAttackMilliseconds;
            state.Target = lurer;
            lured++;
        }
        if (lured > 0) Log.Info("Treasure", $"{lurer.Name} plays the Magical Flute: {lured} monster(s) come");
        return lured;
    }

    public int TreasureGuardiansAlive(TreasureSpot spot, int copy)
    {
        string key = spot.GuardianKey;
        return _context.Data.Monsters.Values.Count(m => m.SummonedBy == key && m.Scene == spot.Scene && !Monster(m, copy).Dead);
    }
}
