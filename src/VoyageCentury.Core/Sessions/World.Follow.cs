using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Monsters of the dungeons follow a player through the whole floor (FollowRules). Round corners they take the way he ran: each of them
/// goes for the newest point of his trail it can see, so that a crowd costs a few looks along straight lines and hardly a way search.
/// Round him they stand beside one another, in rows, and those who gave up walk home.
/// </summary>
public sealed partial class World
{
    /// <summary>A point of a player's trail every second; a minute of it is more than a monster follows without reaching him.</summary>
    private const int TrailPoints = 60;
    /// <summary>Rows of a crowd round one player, the last one within the reach of the area skills (6 m).</summary>
    private const float RowStep = 0.9f;
    private const float LastRow = 5.4f;
    /// <summary>How much lost way a follower may make up later (Leg), in seconds at its own speed.</summary>
    private const float OwedSeconds = 4f;

    private sealed class Trail
    {
        public int Scene, Copy;
        /// <summary>Numbered in the order he ran them, over all trails: a number never comes twice.</summary>
        public readonly List<(float X, float Z, long No)> Points = [];
    }

    private readonly Dictionary<ClientSession, Trail> _trails = [];
    private long _trailPoint;
    private HashSet<(int Scene, int Copy)> _peopled = [];
    private bool _searchedHome;

    private FollowRules Following => _context.Data.Rules.Combat.Follow;

    /// <summary>Before the monsters decide: the trails go on, and a floor everybody has left stands as it was, so that no crowd waits at its door.</summary>
    private void TickTrails()
    {
        _searchedHome = false;
        FollowRules rules = Following;
        HashSet<(int, int)> peopled = [];
        foreach (ClientSession session in _trails.Keys.Where(s => !s.InWorld || s.AtSea || s.Mover == null || !rules.Scenes.Contains(s.Scene)).ToList()) _trails.Remove(session);
        foreach (ClientSession session in _sessions)
        {
            if (!session.InWorld || session.AtSea || session.Mover == null || !rules.Scenes.Contains(session.Scene)) continue;
            peopled.Add((session.Scene, session.Copy));
            if (!_trails.TryGetValue(session, out Trail? trail)) _trails[session] = trail = new Trail { Scene = session.Scene, Copy = session.Copy };
            (float x, float z) = session.Mover.Now();
            if (trail.Points.Count > 0)
            {
                (float lx, float lz, _) = trail.Points[^1];
                float moved = (x - lx) * (x - lx) + (z - lz) * (z - lz);
                if (trail.Scene == session.Scene && trail.Copy == session.Copy && moved < 0.25f) continue;
                // another floor, or farther than he can run in two seconds (a teleport): no way leads along here
                if (trail.Scene != session.Scene || trail.Copy != session.Copy || moved > 30f * 30f) trail.Points.Clear();
            }
            (trail.Scene, trail.Copy) = (session.Scene, session.Copy);
            if (trail.Points.Count >= TrailPoints) trail.Points.RemoveAt(0);
            trail.Points.Add((x, z, ++_trailPoint));
        }
        foreach ((int scene, int copy) in _peopled)
            if (!peopled.Contains((scene, copy))) SendAllHome(scene, copy);
        _peopled = peopled;
    }

    private void SendAllHome(int scene, int copy)
    {
        foreach (MonsterDefinition definition in _context.Data.Monsters.InScene(scene))
        {
            if (!Following.Follows(definition) || !_monsters.TryGetValue((definition.Id, copy), out MonsterState? state) || state.Dead) continue;
            state.Target = null;
            state.TargetsPet = false;
            state.Way = null;
            if (!state.Pursuing) continue;
            state.Pursuing = false;
            state.WalkingUntil = 0;
            (state.X, state.Z) = Home(definition, state);
        }
    }

    /// <summary>Whether a follower gives up now. Reaching him, or a blow from him (Provoke), starts its time anew.</summary>
    private bool GivesUp(MonsterDefinition definition, MonsterState state, ClientSession held, long now)
    {
        if (Apart(state, held) <= Following.Near || CanStrike(definition, state, held)) state.ReachedAt = now;
        return now - state.ReachedAt > Following.MillisecondsOf(definition);
    }

    /// <summary>One leg after the player: straight at him when it sees him, else along his trail, else by a searched way.</summary>
    private void StepAfter(MonsterDefinition definition, MonsterState state, ClientSession player, int copy, long now)
    {
        CombatRuleSet rules = _context.Data.Rules.Combat;
        NavGrid? grid = GroundOf(definition.Scene, copy)?.Grid;
        (float x, float z) = TargetPosition(state, player);
        Trail? trail = _trails.TryGetValue(player, out Trail? his) && his.Scene == definition.Scene && his.Copy == copy && his.Points.Count > 0 ? his : null;
        if (Open(grid, state, x, z))
        {
            state.Way = null;
            if (trail != null) state.TrailAt = trail.Points[^1].No;
            if (PlaceRound(definition, state, (x, z), copy, grid) is { } place) Leg(definition, state, place.X, place.Z, rules.MonsterChaseSpeed, copy, "(monster pursues)", column: Far(state, place) > 6f);
            return;
        }
        // never back to a point it has passed: the next one may lie hidden behind a corner he cut, and it would run to and fro between the two
        if (trail != null)
            for (int i = trail.Points.Count - 1; i >= 0 && trail.Points[i].No >= state.TrailAt; i--)
            {
                (float X, float Z) point = (trail.Points[i].X, trail.Points[i].Z);
                if (Far(state, point) < 0.5f) { state.TrailAt = trail.Points[i].No + 1; break; }
                if (!Open(grid, state, point.X, point.Z)) continue;
                state.Way = null;
                state.TrailAt = trail.Points[i].No;
                Leg(definition, state, point.X, point.Z, rules.MonsterChaseSpeed, copy, "(monster pursues)", column: true);
                return;
            }
        if (NextOfWay(grid, state) is not { } next)
        {
            // round the corner to the next point of his trail: a few steps, a short search
            int after = trail == null || state.TrailAt == 0 ? -1 : trail.Points.FindIndex(p => p.No >= state.TrailAt);
            if (after >= 0) state.Way = grid?.FindPath(state.X, state.Z, trail!.Points[after].X, trail.Points[after].Z, maxExpanded: 512);
            if (NextOfWay(grid, state) is { } round)
            {
                Leg(definition, state, round.X, round.Z, rules.MonsterChaseSpeed, copy, "(monster pursues)", column: true);
                return;
            }
            if (now < state.NextWayAt) return;
            state.NextWayAt = now + 3000;
            state.Way = grid?.FindPath(state.X, state.Z, x, z, maxExpanded: 4096);
            if (NextOfWay(grid, state) is not { } first) return;
            next = first;
        }
        Leg(definition, state, next.X, next.Z, rules.MonsterChaseSpeed, copy, "(monster pursues)", column: true);
    }

    /// <summary>One leg of the walk home. A way has to be searched only round corners, for one monster a second; the others wait their turn.</summary>
    private void StepHome(MonsterDefinition definition, MonsterState state, int copy, long now)
    {
        NavGrid? grid = GroundOf(definition.Scene, copy)?.Grid;
        (float x, float z) = Home(definition, state);
        float speed = Following.HomeSpeed;
        if (Far(state, (x, z)) < 0.05f)
        {
            state.Pursuing = false;
            state.Way = null;
            return;
        }
        if (Open(grid, state, x, z))
        {
            state.Way = null;
            Leg(definition, state, x, z, speed, copy, "(monster returns)", column: false);
            return;
        }
        if (NextOfWay(grid, state) is not { } next)
        {
            if (now < state.NextWayAt || _searchedHome) return;
            _searchedHome = true;
            state.NextWayAt = now + 10000;
            state.Way = grid?.FindPath(state.X, state.Z, x, z);
            if (NextOfWay(grid, state) is not { } first) return;
            next = first;
        }
        Leg(definition, state, next.X, next.Z, speed, copy, "(monster returns)", column: false);
    }

    private static float Far(MonsterState state, (float X, float Z) to) => MathF.Sqrt((to.X - state.X) * (to.X - state.X) + (to.Z - state.Z) * (to.Z - state.Z));

    /// <summary>A straight way there; a spot the grid does not know counts as open (StepTowards).</summary>
    private static bool Open(NavGrid? grid, MonsterState state, float x, float z)
        => grid == null || !grid.IsWalkable(state.X, state.Z) || !grid.IsWalkable(x, z) || grid.LineOfSight(state.X, state.Z, x, z);

    /// <summary>The next corner of the way it has, null at its end or when it no longer leads on from here.</summary>
    private static (float X, float Z)? NextOfWay(NavGrid? grid, MonsterState state)
    {
        while (state.Way is { Count: > 0 } way)
        {
            if (Far(state, way[0]) < 0.3f) { way.RemoveAt(0); continue; }
            if (Open(grid, state, way[0].X, way[0].Z)) return way[0];
            break;
        }
        state.Way = null;
        return null;
    }

    /// <summary>
    /// A leg of at most a second. In a column nobody ends his leg in another: he halts a pace behind. A leg ends at the corner, and the rest
    /// of that second is lost: a follower makes up those metres on the next legs (up to a quarter quicker), so that over a chase it keeps
    /// its own speed and never does better than that. In a crowd it waits behind others several times running, 12 to 22 m in half a minute
    /// (Crete Maze, 2026-12-30): it may owe itself up to four seconds' way.
    /// </summary>
    private void Leg(MonsterDefinition definition, MonsterState state, float x, float z, float speed, int copy, string note, bool column)
    {
        float distance = Far(state, (x, z));
        speed = Math.Max(0.1f, speed);
        float full = speed * 0.95f, step = Math.Min(distance, full + (column ? Math.Min(state.Owed, full * 0.25f) : 0f));
        if (step <= 0.01f) return;
        float dx = (x - state.X) / distance, dz = (z - state.Z) / distance;
        if (column)
        {
            List<(float X, float Z)> others = Others(definition, copy, state.X, state.Z, step + OwnAnimals.FoeSpace, state);
            for (float shorter = step; others.Count > 0 && shorter > 0.8f; shorter -= OwnAnimals.FoeSpace)
                if (Clear(others, state.X + dx * shorter, state.Z + dz * shorter, OwnAnimals.FoeSpace * OwnAnimals.TightSpace)) { step = shorter; break; }
        }
        state.Owed = column ? Math.Clamp(state.Owed + full - step, 0f, full * OwedSeconds) : 0f;
        speed = Math.Max(speed, step / 0.95f);
        float tx = state.X + dx * step, tz = state.Z + dz * step;
        int heading = HeadingTo(state.X, state.Z, tx, tz) ?? Math.Max(0, state.Heading);
        byte[] move = ScenePackets.PlaceObject(definition.Id, state.X, definition.Y, state.Z, tx, tz, speed,
            speed >= _context.Data.Rules.Combat.MonsterChaseSpeed ? ProtocolConstants.RunAction : ProtocolConstants.WalkAction, heading);
        foreach (ClientSession session in Witnesses(definition, copy)) session.Send(move, note);
        state.Heading = heading;
        state.Pursuing = true;
        long now = GameClock.TickCount64;
        state.StartLeg(tx, tz, now, now + (long)Math.Ceiling(1000 * step / speed));
    }

    /// <summary>
    /// Where the other living monsters of the floor stand or are on their way to, within so many metres. For one that runs in a column:
    /// without those who are after the same player, still far from him and about to set off in this very tick. They leave their place, and
    /// to halt behind it costs a follower half a second's way each time.
    /// </summary>
    private List<(float X, float Z)> Others(MonsterDefinition definition, int copy, float x, float z, float within, MonsterState? runner = null)
    {
        List<(float X, float Z)> others = [];
        long now = GameClock.TickCount64;
        foreach (MonsterDefinition other in _context.Data.Monsters.InScene(definition.Scene))
        {
            if (other.Id == definition.Id || !_monsters.TryGetValue((other.Id, copy), out MonsterState? foe) || foe.Dead || Far(foe, (x, z)) > within) continue;
            if (runner?.Target is { } target && foe.Target == target && foe.Pursuing && now >= Math.Max(foe.WalkingUntil, Math.Max(foe.StunnedUntil, foe.HeldUntil))
                && Following.Follows(other) && Apart(foe, target) > LastRow + 1f) continue;
            others.Add((foe.X, foe.Z));
        }
        return others;
    }

    /// <summary>
    /// One that strikes from where it stands takes a single short step when it stands in the player (they walked towards each other, or he
    /// into it) or, except on expeditions, in another monster of the crowd: to the nearest free place round him, still within its reach. A large one
    /// takes one as well when it lacks the room of its size and there is a wider place (CreatureSpace). Only while he stands still, and only when it is there before its next blow is due, so
    /// that no blow comes later for it.
    /// </summary>
    private void MakeRoom(MonsterDefinition definition, MonsterState state, ClientSession player, int copy, long now)
    {
        if (state.TargetsPet || player.Mover is not { SecondsLeft: <= 0f } mover || now < state.StunnedUntil || now < state.HeldUntil) return;
        (float x, float z) = mover.Now();
        CombatRuleSet rules = _context.Data.Rules.Combat;
        const float space = OwnAnimals.FoeSpace;
        // plants and the like stay where they grow, also when two of them touch
        bool rooted = rules.StationaryMonsters.Any(kind => definition.Name.Contains(kind, StringComparison.OrdinalIgnoreCase));
        bool jammed = (Following.Follows(definition) || (definition.OnlyCopy == 0 && !rooted)) && !Clear(Others(definition, copy, state.X, state.Z, space), state.X, state.Z, space * OwnAnimals.TightSpace);
        float rx = state.X - x, rz = state.Z - z, away = MathF.Sqrt(rx * rx + rz * rz);
        float reach = (definition.Reach > 0 ? definition.Reach : rules.MeleeReach) * 0.95f, halt = Math.Min(HaltGap(definition, rules), rules.MeleeReach * 0.9f);
        // a large one, or one beside it, without the room of its size
        List<(float X, float Z, float Space)>? large = rooted || (definition.OnlyCopy != 0 && !Following.Follows(definition)) ? null : Large(definition, copy, (x, z), reach + 1f + CreatureSpace.MostSpace);
        float elbow = large == null ? 1f : Elbow(large, state.X, state.Z);
        if (!jammed && elbow >= 0.95f && (away >= rules.MonsterTooNear || rooted)) return;
        if (away < 0.1f)
        {
            // on his very point: back the way it faces from
            float facing = Math.Max(0, state.Heading) / 1800f * MathF.PI;
            (rx, rz, away) = (-MathF.Sin(facing), -MathF.Cos(facing), 1f);
        }
        float time = (state.NextAttackAt - now) / 1000f * rules.MonsterChaseSpeed, farthest = Math.Min(halt + 1f, time);
        NavGrid? grid = GroundOf(definition.Scene, copy)?.Grid;
        if (large != null)
        {
            // round to the free side of him if need be, a second's way at most
            if (LargePlace(state, (x, z), (rx, rz), large, halt, reach, Math.Min(rules.MonsterChaseSpeed * 0.95f, time), away < rules.MonsterTooNear ? 0f : elbow, rules.MonsterTooNear, grid, CreatureSpace.Shares) is { } wide)
            {
                Leg(definition, state, wide.X, wide.Z, rules.MonsterChaseSpeed, copy, "(monster makes room)", column: false);
                return;
            }
            if (!jammed && away >= rules.MonsterTooNear) return;
        }
        List<(float X, float Z)> others = Others(definition, copy, x, z, reach + 1f);
        bool known = grid != null && grid.IsWalkable(x, z);
        // with elbow room first, closer together when that is not to be had
        // in small steps, up to the very end of its reach: the rows of the crowd (RowStep) leave only the innermost one within it, and that is full
        // when ten stand round him by a wall
        foreach (float share in (ReadOnlySpan<float>)[0.98f, OwnAnimals.TightSpace])
        for (float row = halt; row <= reach; row = row < reach ? Math.Min(row + 0.3f, reach) : reach + 1f)
        {
            int places = Math.Max(1, (int)(2 * MathF.PI * row / (space / 2)));
            for (int i = 0; i <= places; i++)
            {
                float turn = (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * (2 * MathF.PI / places), cos = MathF.Cos(turn), sin = MathF.Sin(turn);
                (float X, float Z) place = (x + (rx * cos - rz * sin) * row / away, z + (rx * sin + rz * cos) * row / away);
                if (Far(state, place) > farthest || !Clear(others, place.X, place.Z, space * share)) continue;
                if (known && (!grid!.IsWalkable(place.X, place.Z) || !grid.LineOfSight(x, z, place.X, place.Z) || !Open(grid, state, place.X, place.Z))) continue;
                Leg(definition, state, place.X, place.Z, rules.MonsterChaseSpeed, copy, "(monster makes room)", column: false);
                return;
            }
        }
    }

    /// <summary>The shares of OwnGround: people's room, and before it that of a large creature.</summary>
    private static readonly (float Share, bool BySize)[] PeopleShares = [(1f, false), (OwnAnimals.TightSpace, false)];
    private static readonly (float Share, bool BySize)[] AllShares = [.. CreatureSpace.Shares.ToArray().Select(share => (share, true)), .. PeopleShares];

    /// <summary>
    /// The others near him with the room each needs beside this one by the size of both (CreatureSpace). Null when neither this one nor any of
    /// them is larger than a person: then all stays with the room people keep.
    /// </summary>
    private List<(float X, float Z, float Space)>? Large(MonsterDefinition definition, int copy, (float X, float Z) target, float within)
    {
        List<(float X, float Z, float Space)>? others = null;
        bool large = false;
        foreach (MonsterDefinition other in _context.Data.Monsters.InScene(definition.Scene))
        {
            if (other.Id == definition.Id || other.OnlyCopy != definition.OnlyCopy || !_monsters.TryGetValue((other.Id, copy), out MonsterState? foe) || foe.Dead || Far(foe, target) > within) continue;
            float space = CreatureSpace.Between(definition.Model, other.Model);
            large |= space > (OwnAnimals.Space(definition.Model) + OwnAnimals.Space(other.Model)) / 2 + 0.01f;
            (others ??= []).Add((foe.X, foe.Z, space));
        }
        return large ? others : null;
    }

    /// <summary>What share of the room it needs is free at this place, by the one who leaves it least.</summary>
    private static float Elbow(List<(float X, float Z, float Space)> others, float x, float z)
    {
        float least = float.MaxValue;
        foreach ((float ox, float oz, float space) in others) least = Math.Min(least, ((ox - x) * (ox - x) + (oz - z) * (oz - z)) / (space * space));
        return MathF.Sqrt(least);
    }

    /// <summary>Whether the straight way there leads past him and not through him.</summary>
    private static bool PassesBy(MonsterState state, (float X, float Z) him, float x, float z, float near)
    {
        float dx = x - state.X, dz = z - state.Z, hx = him.X - state.X, hz = him.Z - state.Z, length = dx * dx + dz * dz;
        float along = length < 0.0001f ? 0f : Math.Clamp((hx * dx + hz * dz) / length, 0f, 1f);
        float px = hx - dx * along, pz = hz - dz * along;
        return MathF.Sqrt(px * px + pz * pz) >= Math.Min(near, MathF.Sqrt(hx * hx + hz * hz)) - 0.01f;
    }

    /// <summary>
    /// A place within its reach for a large creature, or for one beside a large creature: the whole circle round him with much room, then again
    /// with less, the nearest to where it stands first. Only places with clearly more room than it has now (has), so that a crowd comes to rest.
    /// </summary>
    private static (float X, float Z)? LargePlace(MonsterState state, (float X, float Z) him, (float X, float Z) from, List<(float X, float Z, float Space)> others,
        float halt, float reach, float farthest, float has, float near, NavGrid? grid, ReadOnlySpan<float> shares)
    {
        float away = MathF.Sqrt(from.X * from.X + from.Z * from.Z);
        bool known = grid != null && grid.IsWalkable(him.X, him.Z);
        foreach (float share in shares)
        {
            if (share < has + 0.05f) break;
            for (float row = halt; row <= reach; row += 0.3f)
            {
                int places = (int)(2 * MathF.PI * row / 0.25f);
                for (int i = 0; i <= places; i++)
                {
                    float turn = (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * (2 * MathF.PI / places), cos = MathF.Cos(turn), sin = MathF.Sin(turn);
                    float x = him.X + (from.X * cos - from.Z * sin) * row / away, z = him.Z + (from.X * sin + from.Z * cos) * row / away;
                    if (Far(state, (x, z)) > farthest || Elbow(others, x, z) < share || !PassesBy(state, him, x, z, near)) continue;
                    if (known && (!grid!.IsWalkable(x, z) || !grid.LineOfSight(him.X, him.Z, x, z) || !Open(grid, state, x, z))) continue;
                    return (x, z);
                }
            }
        }
        return null;
    }

    private static bool Clear(List<(float X, float Z)> others, float x, float z, float space)
    {
        foreach ((float ox, float oz) in others)
            if ((ox - x) * (ox - x) + (oz - z) * (oz - z) < space * space) return false;
        return true;
    }

    /// <summary>
    /// Its place in the crowd round the player: the nearest free one of the innermost row that has room. Null when it stands well already:
    /// free, and no row farther in has a place.
    /// </summary>
    private (float X, float Z)? PlaceRound(MonsterDefinition definition, MonsterState state, (float X, float Z) target, int copy, NavGrid? grid)
    {
        float halt = HaltGap(definition, _context.Data.Rules.Combat), space = OwnAnimals.FoeSpace;
        float rx = state.X - target.X, rz = state.Z - target.Z, away = MathF.Sqrt(rx * rx + rz * rz);
        if (away < 0.1f) (rx, rz, away) = (0f, 0.1f, 0.1f);
        List<(float X, float Z)> others = Others(definition, copy, target.X, target.Z, LastRow + 1f);
        // still far off: straight at him, the place is looked for on arrival
        if (away > LastRow + 4f) return (target.X + rx * halt / away, target.Z + rz * halt / away);
        // a large one, or one beside it: a place within its reach that is as wide as they are; when there is none, the rows of the others
        CombatRuleSet rules = _context.Data.Rules.Combat;
        if (Large(definition, copy, target, LastRow + 1f) is { } large)
        {
            float reach = (definition.Reach > 0 ? definition.Reach : rules.MeleeReach) * 0.95f;
            if (LargePlace(state, target, (rx, rz), large, halt, reach, float.MaxValue, 0f, rules.MonsterTooNear, grid, CreatureSpace.Shares) is { } wide) return wide;
            // too many for that: as close as people stand, but where it can strike him, before it waits in a row behind
            List<(float X, float Z, float Space)> close = [.. large.Select(o => (o.X, o.Z, space))];
            if (LargePlace(state, target, (rx, rz), close, halt, reach, float.MaxValue, 0f, rules.MonsterTooNear, grid, [1f, OwnAnimals.TightSpace]) is { } within) return within;
        }
        bool stands = away <= LastRow + 0.1f && Clear(others, state.X, state.Z, space);
        bool known = grid != null && grid.IsWalkable(target.X, target.Z);
        // with elbow room first; closer together only for one that stands in another or has no place at all
        foreach (float share in (ReadOnlySpan<float>)[0.98f, OwnAnimals.TightSpace])
        for (float row = halt; row <= LastRow; row += RowStep)
        {
            if (share < 0.9f && away <= LastRow && Clear(others, state.X, state.Z, space * OwnAnimals.TightSpace)) return null;
            if (stands && away <= row + 0.1f) return null;
            int places = Math.Max(1, (int)(2 * MathF.PI * row / space));
            for (int i = 0; i <= places; i++)
            {
                // by turns to the right and to the left of where it comes from
                float turn = (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * (2 * MathF.PI / places), cos = MathF.Cos(turn), sin = MathF.Sin(turn);
                float x = target.X + (rx * cos - rz * sin) * row / away, z = target.Z + (rx * sin + rz * cos) * row / away;
                if (!Clear(others, x, z, space * share)) continue;
                if (known && (!grid!.IsWalkable(x, z) || !grid.LineOfSight(target.X, target.Z, x, z) || !Open(grid, state, x, z))) continue;
                return (x, z);
            }
        }
        // no room at all (a narrow passage): it waits where it is, or comes as near as a leg takes it
        return away <= LastRow ? null : (target.X + rx * LastRow / away, target.Z + rz * LastRow / away);
    }
}
