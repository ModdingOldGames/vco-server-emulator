using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>A discovery spot: one entry of the client's finding_*.ini catalogue (animal, conch, nature, plant, relic) placed
/// at sea by tools/OpenVCO.ContentGen (data/game/generated/discoveries.json).</summary>
public sealed class DiscoveryDefinition
{
    public int Id { get; set; }
    public string Category { get; set; } = "";
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int Grade { get; set; } = 1;
    /// <summary>Item handed over on discovery: the "... Discovery Logbook" of the namelist, else the discovery's own key.</summary>
    public string Item { get; set; } = "";
    public int Scene { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public string Source { get; set; } = "";

    /// <summary>The finding_*.ini section of this discovery (the id is category base x 1,000,000 + section).</summary>
    public int Section => Id % 1_000_000;

    /// <summary>The client catalogue file without extension: finding_animal / conch / nature / plant / relic (the first word
    /// of the 0.70 "Found" script line).</summary>
    public string Catalogue => "finding_" + Category;
}

public sealed class DiscoveryBook
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, DiscoveryBook> Loaded = [];

    private DiscoveryBook(List<DiscoveryDefinition> spots)
    {
        Spots = spots;
        ById = spots.ToDictionary(spot => spot.Id);
        ByScene = spots.ToLookup(spot => spot.Scene);
        Items = spots.Where(spot => spot.Item.Length > 0).GroupBy(spot => spot.Item).ToDictionary(group => group.Key, group => group.Max(spot => spot.Grade));
        Creatures = spots.Where(spot => spot.Category == "animal").GroupBy(spot => spot.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderBy(spot => spot.Id).First(), StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<DiscoveryDefinition> Spots { get; }

    public IReadOnlyDictionary<int, DiscoveryDefinition> ById { get; }

    public ILookup<int, DiscoveryDefinition> ByScene { get; }

    /// <summary>Discovery items (logbooks, shells...) and the grade they are worth at an identifier.</summary>
    public IReadOnlyDictionary<string, int> Items { get; }

    /// <summary>The finding_animal entries by creature name (land monsters such as the Bellwether share the catalogue name).</summary>
    public IReadOnlyDictionary<string, DiscoveryDefinition> Creatures { get; }

    // The rules of exploring and authenticating (ClientSession.Discovery), shared with the population bots.

    /// <summary>The sailors' chance (percent) to bring back a discovery of this grade: 40 + 3 a sailor + 2 a Navigation level - 5
    /// a grade above the first, 10-95 [server rule].</summary>
    public static int ExploreChancePercent(int sailors, int navigation, int grade)
        => Math.Max(10, Math.Min(95, 40 + sailors * 3 + 2 * navigation - 5 * (grade - 1)));

    /// <summary>Navigation experience for a discovery: 200 x grade^2 [server rule].</summary>
    public static long DiscoveryExperience(int grade) => 200L * grade * grade;

    /// <summary>An identifier pays a discovery record: about 1,000 silver for a low grade, over 10,000 for a high one
    /// (vc.woniu.com 2008, research-070 woniu/rules_found.csv row 22, medium) - 1,000 per grade [fitted]; reputation 5 x grade^2 [server].</summary>
    public static (int Silver, int Reputation) AuthenticationWorth(int grade) => (1000 * grade, 5 * grade * grade);

    private sealed class GeneratedFile
    {
        public List<DiscoveryDefinition> Discoveries { get; set; } = [];
    }

    public static DiscoveryBook For(EmulatorSettings settings)
    {
        string path = Path.Combine(GeneratedContent.Folder(settings), "discoveries.json");
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out DiscoveryBook? book)) return book;
            List<DiscoveryDefinition> spots = [];
            if (File.Exists(path))
            {
                try
                {
                    spots = JsonSerializer.Deserialize<GeneratedFile>(File.ReadAllText(path), EmulatorSettings.Json)?.Discoveries ?? [];
                }
                catch (Exception exception) when (exception is JsonException or IOException)
                {
                    Log.Warn("Discoveries", $"Could not read {path}: {exception.Message}");
                }
            }
            Log.Info("Discoveries", $"{spots.Count} discovery spot(s)");
            return Loaded[path] = new DiscoveryBook(spots.DistinctBy(spot => spot.Id).ToList());
        }
    }
}
