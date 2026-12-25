using System.Collections.Concurrent;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The server's view of where land monsters may stand and move (<see cref="SpawnGround"/>: the scene's walk grid with room for
/// the creature, no scene geometry through the body, feet on the walk surface, reachable from the scene's entry points), built
/// once per scene. The entry points are the arrivals of the links into the scene, the walk-in exits in it and the scene's
/// spawn point. Used by the load-time placement check (ContentFixes), the monster tick (aggro, strikes, fleeing and lures
/// keep to the walk grid) and the spawn tests.
/// </summary>
public static class MonsterGround
{
    private static readonly ConcurrentDictionary<(string, int), Lazy<SpawnGround?>> Cache = new();

    /// <summary>The spawn ground of a land scene (null without a walk patch, or without client data).</summary>
    public static SpawnGround? Of(EmulatorSettings settings, int scene)
    {
        string root = settings.ResourcePath ?? "";
        if (root.Length == 0 || scene <= 0) return null;
        Lazy<SpawnGround?> Made() => new(() =>
        {
            try { return SpawnGround.Build(root, scene, Entries(settings, scene)); }
            catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException or UnauthorizedAccessException) { return null; }
        });
        SpawnGround? ground = Cache.GetOrAdd((root.ToLowerInvariant(), scene), _ => Made()).Value;
        // a camp was put on the map since (Camps)
        if (ground != null && OpenVCO.Formats.Scenes.Camps.On(scene).Count > 0 && SceneNavigation.ForLand(root, scene) is { } grid && grid != ground.Grid)
            ground = (Cache[(root.ToLowerInvariant(), scene)] = Made()).Value;
        return ground;
    }

    /// <summary>Where players come into a scene: link arrivals, walk-in exits and the scene's spawn point.</summary>
    public static List<(float X, float Z)> Entries(EmulatorSettings settings, int scene)
    {
        var entries = new List<(float X, float Z)>();
        foreach (SceneLink link in SceneLinks.Load(settings).Links)
        {
            if (link.TargetScene == scene) entries.Add((link.TargetX, link.TargetZ));
            if (link.Scene == scene && !link.Sail) entries.Add((link.X, link.Z));
        }
        try
        {
            System.Numerics.Vector3 spawn = new SceneFiles(settings.ResourcePath).SpawnPoint(scene);
            entries.Add((spawn.X, spawn.Z));
        }
        catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException) { }
        return entries;
    }

    /// <summary>Room (m) a monster's model needs (<see cref="SpawnGround.Clearance"/> of its height).</summary>
    public static float Clearance(IReadOnlyDictionary<int, float> heights, int model)
        => SpawnGround.Clearance(heights.TryGetValue(model, out float h) ? h : 0f);

    /// <summary>The monsters as audit spawns.</summary>
    public static List<SpawnAudit.Spawn> Spawns(IEnumerable<MonsterDefinition> monsters, IReadOnlyDictionary<int, float> heights)
        => monsters.OrderBy(m => m.Id).Select(m => new SpawnAudit.Spawn
        {
            // a city guard holds its own post (CityGuards): no pack to be cut off from; a post placed by hand (the Athens palace
            // guards beside the king) needs only the room CityGuards gave it at load
            Id = m.Id, Name = m.Guard ? $"{m.Name} #{m.Id}" : m.Name, X = m.X, Y = m.Y, Z = m.Z, SummonedBy = m.SummonedBy,
            Clearance = m.HandPlaced ? CityGuards.HandPostClearance : Clearance(heights, m.Model),
        }).ToList();
}
