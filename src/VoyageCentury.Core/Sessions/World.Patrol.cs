using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Guard patrols (owner decision 2026-12-21, docs/research/town-guards.md "Patrols"): a patrolling town guard walks its loop
/// (PatrolRoute, laid out at load by CityGuards) leg by leg at PvpRules.PatrolSpeed, pauses at each stop and looks to either
/// side, and keeps out of other patrols' way. The second man of a pair keeps PatrolPairGap behind the first along the loop
/// and stands and looks with him. A legs lasts whole seconds (the monster tick is once a second), so the walk does not
/// stutter between legs. A patrol that sets on a marked captain leaves its loop: the leash (PvpRules.GuardLeash) and the
/// walk back are measured from the point of the loop where it left it (World.Home), and from there it walks on.
/// Like every monster, a patrol only moves while a player is in its scene.
/// </summary>
public sealed partial class World
{
    /// <summary>Where a monster belongs: its spawn point, or for a patrol the point of its loop where it left it.</summary>
    private static (float X, float Z) Home(MonsterDefinition definition, MonsterState state)
        => definition.Patrol is { } route && state.OnRoute ? route.Position(state.PatrolS) : (definition.X, definition.Z);

    /// <summary>The second man of a pair who has fallen behind walks this much faster than the pace to close up.</summary>
    public const float PatrolCatchUpPace = 1.15f;

    /// <summary>A leg rounded to whole seconds is at most this much faster than its pace.</summary>
    public const float PatrolPaceSlack = 1.08f;

    /// <summary>A patrol keeps this far from another patrol's guard on its next leg (m).</summary>
    public const float PatrolBodyGap = 1.2f;

    /// <summary>One step decision of a patrolling guard nobody fights (the monster tick, once a second).</summary>
    private void Patrol(MonsterDefinition definition, MonsterState state, int copy, long now)
    {
        PatrolRoute route = definition.Patrol!;
        PvpRules rules = _context.Data.Rules.Pvp;
        if (state.Fled || now < state.StunnedUntil || now < state.HeldUntil) return;
        if (!state.OnRoute)
        {
            state.OnRoute = true;
            state.PatrolS = definition.PatrolStart;
            (state.X, state.Z) = route.Position(state.PatrolS);
        }
        if (now < state.PatrolTalkUntil) return;
        if (now < state.PatrolPauseUntil)
        {
            LookAround(definition, state, copy, now);
            return;
        }
        float speed = Math.Max(0.3f, rules.PatrolSpeed), reach = speed * Math.Max(1, rules.PatrolLegSeconds), pace = 1f;
        float s = route.Wrap(state.PatrolS), want;
        if (definition.PatrolLeader != 0 && _monsters.TryGetValue((definition.PatrolLeader, copy), out MonsterState? leader)
            && !leader.Dead && leader.OnRoute && leader.Target == null && !leader.Pursuing)
        {
            // the second man: to his place behind the first, never past it; there he stands and looks where the first looks
            float slot = route.Wrap(leader.PatrolS - rules.PatrolPairGap), ahead = route.Ahead(s, slot);
            if (ahead < 0.3f || ahead > route.Length / 2f)
            {
                if (leader.Heading >= 0 && now >= leader.WalkingUntil) Turn(definition, state, copy, leader.Heading);
                return;
            }
            if (ahead > rules.PatrolPairGap + 1.5f) pace = PatrolCatchUpPace;
            want = Math.Min(ahead, reach * pace);
        }
        else
        {
            // a stop not yet held: stand, then look to either side
            if (route.StopAt(s) >= 0 && !state.PatrolHeld)
            {
                state.PatrolHeld = true;
                int low = Math.Max(1, rules.PatrolPauseMinSeconds), high = Math.Max(low, rules.PatrolPauseMaxSeconds);
                long pause = 1000L * (route.Waits.TryGetValue(route.StopAt(s), out int wait) ? wait : low + _wander.Next(high - low + 1));
                state.PatrolPauseUntil = now + pause - 250;
                state.PatrolLooks = 0;
                state.PatrolLookAt = now + 600;
                state.PatrolLookBackAt = now + pause / 2;
                return;
            }
            want = reach;
        }
        // one straight leg: to the next corner at most
        (_, float cornerAt) = route.NextCorner(s);
        float step = Math.Min(want, cornerAt - s);
        if (step < 0.05f) return;
        float target = route.Wrap(s + step);
        (float tx, float tz) = route.Position(target);
        // out of another patrol's way: wait for it (the lower id goes first; after a few seconds either goes on)
        if (InPatrolsWay(definition, state, copy, tx, tz, out int other) && state.PatrolWaits < (other < definition.Id ? 6 : 2))
        {
            state.PatrolWaits++;
            return;
        }
        state.PatrolWaits = 0;
        float distance = MathF.Sqrt((tx - state.X) * (tx - state.X) + (tz - state.Z) * (tz - state.Z));
        // whole seconds so the next leg follows on the next tick, never more than PatrolPaceSlack faster than the pace (owner
        // rc10: "up to a quarter faster" let short legs and the second man of a pair stride at up to 2 m/s, a march next to
        // the townsfolk's 1.0-1.45 m/s stroll)
        int seconds = Math.Max(1, (int)MathF.Ceiling(distance / (speed * pace * PatrolPaceSlack)));
        float legSpeed = Math.Max(0.1f, distance / seconds);
        int heading = HeadingTo(state.X, state.Z, tx, tz) ?? Math.Max(0, state.Heading);
        byte[] move = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, tx, tz, legSpeed, ProtocolConstants.WalkAction, heading);
        foreach (ClientSession session in InScene(definition.Scene, copy)) session.Send(move, "(guard patrols)");
        state.PatrolLegFromX = state.X;
        state.PatrolLegFromZ = state.Z;
        state.PatrolLegStart = now;
        state.Heading = heading;
        state.X = tx;
        state.Z = tz;
        state.PatrolS = target;
        state.PatrolHeld = false;
        state.WalkingUntil = now + seconds * 1000L - 250;
    }

    /// <summary>At a stop: a look to one side soon after stopping, then to the other half-way through the pause.</summary>
    private void LookAround(MonsterDefinition definition, MonsterState state, int copy, long now)
    {
        int heading = Math.Max(0, state.Heading);
        if (state.PatrolLooks == 0 && now >= state.PatrolLookAt)
        {
            state.PatrolSide = _wander.Next(2) == 0 ? 1 : -1;
            state.PatrolLooks = 1;
            Turn(definition, state, copy, heading + state.PatrolSide * (500 + _wander.Next(400)));
        }
        else if (state.PatrolLooks == 1 && now >= state.PatrolLookBackAt)
        {
            state.PatrolLooks = 2;
            Turn(definition, state, copy, heading - state.PatrolSide * (1000 + _wander.Next(600)));
        }
    }

    /// <summary>A patrol stands this long for a captain who talks to it (ms).</summary>
    public const long PatrolTalkMilliseconds = 20_000;

    /// <summary>
    /// A captain talks to a patrolling guard: the guard stops where it stands now, part-way along its leg, faces him and
    /// stays there for PatrolTalkMilliseconds (its pair stops behind it), so it does not walk out of the dialogue's reach
    /// (2.5 m, NpcDialogPanel) while he reads its line. Then it walks on along its loop from there.
    /// </summary>
    public void HoldPatrolForTalk(MonsterDefinition definition, int copy, float x, float z)
    {
        if (definition.Patrol == null || !_monsters.TryGetValue((definition.Id, copy), out MonsterState? state)
            || state.Dead || !state.OnRoute || state.Target != null || state.Pursuing) return;
        long now = GameClock.TickCount64;
        StopMidLeg(definition, state, copy, now, HeadingTo(state.X, state.Z, x, z));
        // the second man was talked to: the first waits for him too, so the pair does not fall apart
        if (definition.PatrolLeader != 0 && _context.Data.Monsters.TryGetValue(definition.PatrolLeader, out MonsterDefinition? first)
            && _monsters.TryGetValue((first.Id, copy), out MonsterState? leader)
            && !leader.Dead && leader.OnRoute && leader.Target == null && !leader.Pursuing)
            StopMidLeg(first, leader, copy, now, null);
    }

    /// <summary>A patrol guard stops where it stands now, part-way along its leg, for PatrolTalkMilliseconds, facing there.</summary>
    private void StopMidLeg(MonsterDefinition definition, MonsterState state, int copy, long now, int? face)
    {
        if (now < state.WalkingUntil && state.WalkingUntil + 250 > state.PatrolLegStart)
        {
            float t = Math.Clamp((now - state.PatrolLegStart) / (float)(state.WalkingUntil + 250 - state.PatrolLegStart), 0f, 1f);
            state.X = state.PatrolLegFromX + (state.X - state.PatrolLegFromX) * t;
            state.Z = state.PatrolLegFromZ + (state.Z - state.PatrolLegFromZ) * t;
            state.WalkingUntil = now;
        }
        state.PatrolTalkUntil = now + PatrolTalkMilliseconds;
        int heading = face ?? Math.Max(0, state.Heading);
        state.Heading = heading;
        byte[] stand = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, orient: heading);
        foreach (ClientSession session in InScene(definition.Scene, copy)) session.Send(stand, "(patrol stops to talk)");
    }

    private void Turn(MonsterDefinition definition, MonsterState state, int copy, int heading)
    {
        heading = ((heading % 3600) + 3600) % 3600;
        if (state.Heading >= 0)
        {
            int off = Math.Abs(heading - state.Heading) % 3600;
            if (Math.Min(off, 3600 - off) < FaceToleranceTenths) return;
        }
        state.Heading = heading;
        byte[] turn = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, orient: heading);
        foreach (ClientSession session in InScene(definition.Scene, copy)) session.Send(turn, "(guard looks round)");
    }

    /// <summary>Whether a guard of another patrol (not the own pair) stands within PatrolBodyGap of the leg.</summary>
    private bool InPatrolsWay(MonsterDefinition definition, MonsterState state, int copy, float tx, float tz, out int other)
    {
        other = 0;
        foreach (MonsterDefinition guard in CityGuards.In(_context.Data, definition.Scene))
        {
            if (guard.Patrol == null || guard.Id == definition.Id || guard.Patrol == definition.Patrol) continue;
            if (!_monsters.TryGetValue((guard.Id, copy), out MonsterState? them) || them.Dead) continue;
            if (SegmentDistance(state.X, state.Z, tx, tz, them.X, them.Z) >= PatrolBodyGap) continue;
            other = guard.Id;
            return true;
        }
        return false;
    }

    private static float SegmentDistance(float ax, float az, float bx, float bz, float px, float pz)
    {
        float dx = bx - ax, dz = bz - az, length = dx * dx + dz * dz;
        float t = length < 1e-6f ? 0f : Math.Clamp(((px - ax) * dx + (pz - az) * dz) / length, 0f, 1f);
        float qx = ax + dx * t - px, qz = az + dz * t - pz;
        return MathF.Sqrt(qx * qx + qz * qz);
    }
}
