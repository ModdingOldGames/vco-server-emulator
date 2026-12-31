using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// How far ships sail between two ports: the scene links Auto Navigate takes, with the way round the land on the high seas
/// (data/game/sea-distances.json, map units). Measured from the sea charts once, as a path search across an ocean is too slow
/// for a click: SeaDistancesTests writes the file (UPDATE_SEA_DISTANCES=1) and checks it.
/// </summary>
public sealed class SeaDistances
{
    /// <summary>Units on the high seas, where ships are slower, and in the harbours' own waters.</summary>
    public readonly record struct Way(float Ocean, float Near);

    private static readonly object Gate = new();
    private static readonly Dictionary<string, SeaDistances> Loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Way> _ways = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _ways.Count;

    public static string PathOf(EmulatorSettings settings) => settings.Resolve(Path.Combine("data", "game", "sea-distances.json"));

    public static SeaDistances For(EmulatorSettings settings)
    {
        string path = PathOf(settings);
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out SeaDistances? known)) return known;
            var data = new SeaDistances();
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, float[]>>(File.ReadAllText(path)) is { } rows)
                foreach ((string key, float[] way) in rows) if (way.Length == 2) data._ways[key] = new(way[0], way[1]);
            return Loaded[path] = data;
        }
    }

    /// <summary>From one port to another. The way back has its own row: ships leave a harbour at another spot than they enter it.</summary>
    public static string Key(string from, string to) => from + "|" + to;

    /// <summary>The way from one port to another by place name, or null when none is known.</summary>
    public Way? Between(string from, string to) => _ways.TryGetValue(Key(from, to), out Way way) ? way : null;

    /// <summary>A port's place name by its shipyard, else by its market: Jejudo and Ulleung have a yard and no market.</summary>
    public static string PlaceOf(GameplayData data, int scene) => data.ShipyardOf(scene)?.Place ?? data.PortOf(scene)?.Place ?? "";

    /// <summary>Every port with a berth on the charts: place name and dock scene.</summary>
    public static List<(string Place, int Dock)> Ports(EmulatorSettings settings, WorldAtlas atlas)
        => PortDirectory.Build(atlas).Select(port => (Place: PlaceOf(GameplayData.For(settings), port.DockScene), port.DockScene))
            .Where(port => port.Place.Length > 0).GroupBy(port => port.Place).Select(g => (g.Key, g.First().DockScene)).OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToList();

    /// <summary>Measures one way on the charts; null when there is none.</summary>
    public static Way? Measure(EmulatorSettings settings, WorldAtlas atlas, int fromDock, int toDock)
    {
        if (atlas.Route(fromDock, toDock) is not { } route) return null;
        float ocean = 0, near = 0, x = 0, z = 0;
        bool placed = false;
        foreach (RouteStep step in route)
        {
            if (step.Link is not { } link) break;
            float leg = 0;
            if (placed)
            {
                leg = MathF.Sqrt((link.X - x) * (link.X - x) + (link.Z - z) * (link.Z - z));
                if (atlas.KindOf(step.Scene) == SceneKind.Ocean && SceneNavigation.ForMovement(settings.ResourcePath, step.Scene, atSea: true) is { } grid)
                {
                    // some harbour marks lie in a pocket of water cut off from the sea (Hamburg's): from the open water beside it, as ships sail
                    (x, z) = ClientSession.OnMainWater(grid, x, z);
                    (float toX, float toZ) = ClientSession.OnMainWater(grid, link.X, link.Z);
                    if (grid.FindPath(x, z, toX, toZ, 6_000_000, 24) is not { Count: > 0 } path) return null; // no way found: better no minutes than a line across the land
                    leg = 0;
                    foreach ((float px, float pz) in path) { leg += MathF.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)); (x, z) = (px, pz); }
                }
            }
            if (atlas.KindOf(step.Scene) == SceneKind.Ocean) ocean += leg; else near += leg;
            placed = true;
            (x, z) = (link.TargetX, link.TargetZ);
            if (MathF.Abs(x) > 0.01f || MathF.Abs(z) > 0.01f) continue;
            // no arrival point in the data: ships come in by the way back, else at the scene's spawn
            if (atlas.LinksFrom(link.TargetScene).FirstOrDefault(back => back.TargetScene == step.Scene) is { } way) (x, z) = (way.X, way.Z);
            else if (atlas.Scenes.TryGetValue(link.TargetScene, out AtlasScene? scene)) (x, z) = (scene.SpawnX, scene.SpawnZ);
        }
        return new Way(MathF.Round(ocean, 1), MathF.Round(near, 1));
    }
}
