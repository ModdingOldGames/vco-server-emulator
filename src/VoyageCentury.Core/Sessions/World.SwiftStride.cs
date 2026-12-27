using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// What Swift Stride (ClientSession.SwiftStride.cs) needs from the world: whether anyone fights a player, and the aggro look
/// along the stretch a player ran since the monsters' last look. Monsters look once a second (TickMonsters); at 8 m/s a runner
/// covers 8 m between two looks and could pass a monster 6-10 m away unseen. The look therefore takes the point of that
/// stretch nearest to the monster, for every runner: at 4 m/s it changes 0.7 % of passes (only those that graze the 10 m
/// edge), at 8 m/s it stops the 2.7 % that slipped through.
/// </summary>
public sealed partial class World
{
    private readonly Dictionary<ClientSession, (int Scene, int Copy, float X, float Z)> _lookedAt = [];

    /// <summary>A living monster has the player (or his pet) as its target, or another player's auto-attack is on him.</summary>
    public bool SetUpon(ClientSession session)
        => _monsters.Values.Any(state => !state.Dead && state.Target == session)
           || _sessions.Any(other => other != session && other.InWorld && other.AutoAttackPlayer == session);

    /// <summary>The point of the stretch the player ran since the last look nearest to the monster, and its distance.</summary>
    private (float X, float Z, float Distance) Passed(MonsterState state, ClientSession session)
    {
        if (session.Mover == null) return (0f, 0f, float.MaxValue);
        (float x, float z) = session.Mover.Now();
        if (_lookedAt.TryGetValue(session, out var from) && from.Scene == session.Scene && from.Copy == session.Copy)
        {
            float dx = x - from.X, dz = z - from.Z, length = dx * dx + dz * dz;
            // farther than a run of two seconds: a teleport or a scene change, not a stretch run
            if (length > 1e-4f && length < 30f * 30f)
            {
                float t = Math.Clamp(((state.X - from.X) * dx + (state.Z - from.Z) * dz) / length, 0f, 1f);
                (x, z) = (from.X + dx * t, from.Z + dz * t);
            }
        }
        return (x, z, MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z)));
    }

    /// <summary>The aggro test of an aggressive monster: within the radius somewhere on the stretch run, and reachable there.</summary>
    private bool NoticesPassing(MonsterDefinition definition, MonsterState state, ClientSession player, float radius)
    {
        (float x, float z, float distance) = Passed(state, player);
        if (distance > radius) return false;
        if (GroundOf(definition.Scene, player.Copy) is not { } ground) return true;
        return Reaches(ground, state.X, state.Z, x, z);
    }

    /// <summary>After the monsters looked: where every player on land stands now, the start of the next stretch.</summary>
    private void RememberLooks()
    {
        _lookedAt.Clear();
        foreach (ClientSession session in _sessions)
            if (session.InWorld && !session.AtSea && session.Mover != null)
            {
                (float x, float z) = session.Mover.Now();
                _lookedAt[session] = (session.Scene, session.Copy, x, z);
            }
    }
}
