using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Idle wandering of land monsters (WORLD-03, 2026-12-18: "i do see the animals in suburbs but they seem stationary, they dont
/// walk around"). A monster nobody fights now and then walks a short leg to a spot near its spawn point, at walking pace with the
/// walk action (the client plays its walking clip), and stands again. Server-driven: every player in the scene sees the same
/// leg, and a player who comes later gets the monster where it stands. The leg stays on the scene's walk grid in a straight
/// line of sight (never through a rock, a wall or a cliff edge) and within <see cref="CombatRuleSet.MonsterWanderRadius"/> of the
/// spawn, so a pack keeps its clearing. Only scenes with a player in them are ticked (the monster tick), so idle scenes cost
/// nothing. Bosses, summoned adds and the rules' stationary kinds (scarecrows) hold their spot.
/// Leg length, pace and pauses are not documented for 0.70 [estimate]. In the suburbs they follow recorded BBO positions
/// (<see cref="Roam"/>, docs/monster-movement.md).
/// </summary>
public sealed partial class World
{
    private readonly Random _wander = new(4711);

    /// <summary>Whether this monster ever wanders (its kind and role; a fight or a flight stops it in <see cref="Wander"/>).</summary>
    private bool Wanders(MonsterDefinition definition)
    {
        CombatRuleSet rules = _context.Data.Rules.Combat;
        if (rules.MonsterWanderRadius <= 0 || definition.Boss.Length > 0 || definition.SummonedBy.Length > 0) return false;
        // a guard with its own beat (BBO-observed patrol, CityGuards) walks it; else the gate guards hold their posts and the
        // soldiers of the road patrol walk about theirs (CityGuards)
        if (definition.Guard) return definition.WanderRadius > 0f || (definition.Name != "Guard" && definition.WanderRadius == 0f);
        foreach (string still in rules.StationaryMonsters)
            if (definition.Name.Contains(still, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    /// <summary>One idle step decision for a monster without a target (the monster tick, once a second).</summary>
    private void Wander(MonsterDefinition definition, MonsterState state, int copy, long now)
    {
        CombatRuleSet rules = _context.Data.Rules.Combat;
        if (state.Fled || state.Pursuing || now < state.StunnedUntil || now < state.HeldUntil) return;
        if (state.NextWanderAt == 0)
        {
            // the first pause: monsters of one pack do not all set off together
            state.NextWanderAt = now + NextPause(rules);
            return;
        }
        if (now < state.NextWanderAt) return;
        if (CombatRuleSet.SuburbWalker(definition))
        {
            Roam(definition, state, copy, now, rules);
            return;
        }
        state.NextWanderAt = now + NextPause(rules);
        if (_wander.Next(100) >= rules.MonsterWanderChancePercent) return;
        var grid = GroundOf(definition.Scene)?.Grid;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            double angle = _wander.NextDouble() * Math.PI * 2;
            float radius = (definition.WanderRadius > 0f ? definition.WanderRadius : rules.MonsterWanderRadius) * (0.3f + 0.7f * (float)_wander.NextDouble());
            float x = definition.X + radius * (float)Math.Cos(angle), z = definition.Z + radius * (float)Math.Sin(angle);
            float dx = x - state.X, dz = z - state.Z;
            float distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance < 1f) continue;
            if (!OpenLeg(grid, state, x, z)) continue;
            WalkLeg(definition, state, copy, now, x, z, distance, Math.Max(0.1f, rules.MonsterWalkSpeed));
            state.NextWanderAt = Math.Max(state.NextWanderAt, state.WalkingUntil + 1000);
            return;
        }
    }

    /// <summary>The next leg of a suburb monster: from where it stands in any direction, mostly a few metres, never beyond its
    /// roaming radius; then it walks on at once or rests.</summary>
    private void Roam(MonsterDefinition definition, MonsterState state, int copy, long now, CombatRuleSet rules)
    {
        float speed = rules.SuburbSpeedOf(definition), roam = rules.RoamOf(definition);
        float longest = Math.Max(1f, speed * rules.SuburbLegMaxSeconds);
        var grid = GroundOf(definition.Scene)?.Grid;
        // one that stands outside its radius (a chase that ended there) first walks back towards its spot
        float homeX = definition.X - state.X, homeZ = definition.Z - state.Z, away = MathF.Sqrt(homeX * homeX + homeZ * homeZ);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            double angle = _wander.NextDouble() * Math.PI * 2;
            float length = Math.Min(longest, 1f - rules.SuburbLegMean * (float)Math.Log(1d - _wander.NextDouble()));
            float dx = (float)Math.Cos(angle) * length, dz = (float)Math.Sin(angle) * length;
            if (away > roam && attempt == 0)
            {
                length = Math.Min(longest, away);
                (dx, dz) = (homeX / away * length, homeZ / away * length);
            }
            float x = state.X + dx, z = state.Z + dz;
            // inside: never beyond the radius; outside with the straight way blocked: any leg that brings it nearer
            float farthest = away > roam ? away : roam;
            if (attempt > 0 || away <= roam)
                if ((x - definition.X) * (x - definition.X) + (z - definition.Z) * (z - definition.Z) > farthest * farthest) continue;
            if (!OpenLeg(grid, state, x, z)) continue;
            WalkLeg(definition, state, copy, now, x, z, length, speed);
            state.NextWanderAt = state.WalkingUntil + (_wander.Next(100) < rules.SuburbRestPercent
                ? Between(rules.SuburbRestMinSeconds, rules.SuburbRestMaxSeconds)
                : Between(0, rules.SuburbShortPauseMaxSeconds));
            return;
        }
        // hemmed in: look again after a rest instead of every second
        state.NextWanderAt = now + Between(rules.SuburbRestMinSeconds, rules.SuburbRestMaxSeconds);
    }

    /// <summary>The leg stays on open ground: both ends walkable and nothing in between (walls, rocks, water, a cliff edge).</summary>
    private static bool OpenLeg(OpenVCO.Formats.Navigation.NavGrid? grid, MonsterState state, float x, float z)
        => grid == null || (grid.IsWalkable(x, z) && (!grid.IsWalkable(state.X, state.Z) || grid.LineOfSight(state.X, state.Z, x, z)));

    private void WalkLeg(MonsterDefinition definition, MonsterState state, int copy, long now, float x, float z, float distance, float speed)
    {
        int heading = HeadingTo(state.X, state.Z, x, z) ?? Math.Max(0, state.Heading);
        byte[] move = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, x, z, speed, ProtocolConstants.WalkAction, heading);
        foreach (ClientSession session in InScene(definition.Scene, copy)) session.Send(move, "(monster wanders)");
        state.Heading = heading;
        state.StartLeg(x, z, now, now + (long)Math.Ceiling(1000 * distance / speed));
    }

    private long Between(int lowSeconds, int highSeconds)
    {
        int low = Math.Max(0, lowSeconds), high = Math.Max(low, highSeconds);
        return 1000L * low + _wander.Next(1000 * (high - low) + 1);
    }

    private long NextPause(CombatRuleSet rules)
    {
        int low = Math.Max(1, rules.MonsterWanderPauseMinSeconds), high = Math.Max(low, rules.MonsterWanderPauseMaxSeconds);
        return 1000L * (low + _wander.Next(high - low + 1));
    }
}
