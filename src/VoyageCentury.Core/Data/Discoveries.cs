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
    public string? PreviousItem { get; set; }
    public string Route { get; set; } = "";
    public int Silver { get; set; }
    public int Reputation { get; set; }
    public string PriceSource { get; set; } = "";
    public bool PilotTier { get; set; }
    public bool AtSea => Route is "sea" or "shell" or "";
    public bool Accessible(int grade, bool pilot) =>
        PilotTier ? pilot : Grade <= grade;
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
        Cities = spots.Where(d => d.Route == "city").ToDictionary(d => d.Name, StringComparer.OrdinalIgnoreCase);
        ById = spots.ToDictionary(spot => spot.Id);
        LandSites = spots.Where(d => d.Route == "land" && d.Category != "animal").ToLookup(d => d.Scene);
        ByScene = spots.Where(d => d.AtSea).ToLookup(spot => spot.Scene);
        Proofs = spots.SelectMany(d => new[] { (Key: d.Item, Finding: d), (Key: d.PreviousItem, Finding: d) })
            .Where(p => !string.IsNullOrEmpty(p.Key)).OrderBy(p => p.Key == p.Finding.Item ? 0 : 1)
            .ToLookup(p => p.Key!, p => p.Finding);
        Items = spots.Where(spot => spot.Item.Length > 0).GroupBy(spot => spot.Item).ToDictionary(group => group.Key, group => group.Max(spot => spot.Grade));
        var creatures = spots.Where(spot => spot.Category == "animal" && spot.Route is "land" or "").GroupBy(spot => spot.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.OrderBy(spot => spot.Id).First(), StringComparer.OrdinalIgnoreCase);
        foreach (var (spawn, name) in new (string, string)[]
        {
            ("Bull Frog", "Bullfrog"), ("Bewitched Mummy", "Bewitch Mummy"), ("Frenzied Bear", "Frenzied Bears"),
            ("Armoured Sea Serpent", "Armored Sea Serpent"), ("Great Sea Serpent", "Giant sea Serpent"),
            ("Siren", "Syren"), ("Siren Queen", "Syren Queen"), ("Animated Buddha Guard", "Animated Buddhism Guard")
        })
            if (creatures.TryGetValue(name, out var d)) creatures[spawn] = d;
        Creatures = creatures;
    }

    /// <summary>The discoveries an article is the proof of, their name keys joined by '|' ("" for none, and for art, which an
    /// identifier takes again and again). The client's "Already authenticated" line follows it. Set by <see cref="Publish"/>.</summary>
    public static string KeysOf(string item) => _keys.GetValueOrDefault(item, "");

    private static Dictionary<string, string> _keys = [];

    internal static void Publish(EmulatorSettings settings)
    {
        TreasureBook treasures = TreasureBook.For(settings);
        _keys = For(settings).Proofs.Where(proof => treasures.Art(proof.Key) == null)
            .ToDictionary(proof => proof.Key, proof => string.Join('|', proof.Select(d => d.Key).Distinct()));
    }

    public ILookup<string, DiscoveryDefinition> Proofs { get; }
    public IReadOnlyDictionary<string, DiscoveryDefinition> Cities { get; }
    public IReadOnlyList<DiscoveryDefinition> Spots { get; }

    // A previous release used catalogue names as proofs. Resolve aliases against known,
    // pending discoveries only. Never let a shared key authenticate multiple finds at once.
    public DiscoveryDefinition? Pending(string key, ISet<int> found, ISet<int> authenticated) =>
        Proofs[key].FirstOrDefault(d => found.Contains(d.Id) && !authenticated.Contains(d.Id));

    public IReadOnlyDictionary<int, DiscoveryDefinition> ById { get; }

    public ILookup<int, DiscoveryDefinition> LandSites { get; }
    public ILookup<int, DiscoveryDefinition> ByScene { get; }

    /// <summary>Discovery items (logbooks, shells...) and the grade they are worth at an identifier.</summary>
    public IReadOnlyDictionary<string, int> Items { get; }

    /// <summary>The finding_animal entries by creature name (land monsters such as the Bellwether share the catalogue name).</summary>
    public IReadOnlyDictionary<string, DiscoveryDefinition> Creatures { get; }

    // The rules of exploring and authenticating (ClientSession.Discovery), shared with the population bots.

    // 0.70 handbook EB030210 and the 2008 sfvc guide. The catalogue stores whole grades.
    private static readonly int[] ManoeuvrabilityByGrade = [0, 0, 11, 24, 31, 41, 51, 61, 71, 81, 91];

    // SFVC describes a smaller hull at grades six and seven as forfeiting ship XP.
    public static bool CanSurvey(DiscoveryDefinition d, int grade, bool pilot, int telescope, int move) =>
        d.Accessible(grade, pilot) || (d.Grade is 6 or 7 && telescope >= d.Grade - 1 && move >= RequiredManoeuvrability(d.Grade));

    public static int HighestGrade(int telescope, int shipTier, int manoeuvrability)
    {
        int grade = Math.Clamp(telescope + 1, 1, 10);
        while (grade > 1 && (shipTier < RequiredShipTier(grade) || manoeuvrability < RequiredManoeuvrability(grade)))
            grade--;
        return grade;
    }

    // 17173 field notes, 2008 (v6 rules rows 22–26). Counts discoveries, not a second payment.
    public bool CanRefitRaider(ShipDefinition target, IEnumerable<int> found) =>
        target.Tier != 11 || target.Kind != 2 || found.Count(id =>
            ById.TryGetValue(id, out var d) && d.Route == "sea" && d.Grade == 10) >= 100;

    public static int RequiredShipTier(int grade) => Math.Min(grade, 9);

    public static int RequiredManoeuvrability(int grade) => ManoeuvrabilityByGrade[Math.Min(grade, 10)];


    /// <summary>Navigation experience for a discovery: 200 x grade^2 [server rule].</summary>
    public static long DiscoveryExperience(int grade) => 200L * grade * grade;

    // 52PK 2004 describes a separate Move gain. Estimate 25% of the discovery award.
    public static long AppraisalExperience(int grade) => DiscoveryManeuver(grade) / 4;

    /// <summary>Maneuverability EXP a sea discovery gives the ship: 5,000 x grade^2, about 10-20 minutes of sailing at its grade's
    /// ship level, so exploring trains the helm faster than plain sailing (owner 2026-12-23; was the Navigation award, 200 g^2).</summary>
    public static long DiscoveryManeuver(int grade) => 5000L * grade * grade;

    // Only the beta 1.21 catalogue lacks per-finding prices. Keep its old estimate.
    public static (int Silver, int Reputation) AuthenticationWorth(DiscoveryDefinition finding) =>
        finding.Silver > 0 ? (finding.Silver, finding.Reputation) : (1348 * finding.Grade, 89 * finding.Grade);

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
