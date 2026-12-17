using System.Text.Json;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

public sealed class FanShip
{
    public string Name { get; set; } = "";
    public string Class { get; set; } = "";
    public int Level { get; set; }
    public List<string> Locations { get; set; } = new();
    public int? RebuildSilver { get; set; }
    public string? Page { get; set; }
}

public sealed class FanFandomShips
{
    public FanSource Source { get; set; } = new();
    public List<FanShip> Ships { get; set; } = new();
}

public sealed class ResearchShip
{
    [System.Text.Json.Serialization.JsonPropertyName("ship_class")] public string Class { get; set; } = "";
    [System.Text.Json.Serialization.JsonPropertyName("tier")] public double Tier { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("name_en")] public string Name { get; set; } = "";
    [System.Text.Json.Serialization.JsonPropertyName("rebuild_silver")] public long RebuildSilver { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("rebuild_ports_2007")] public string Ports { get; set; } = "";
    [System.Text.Json.Serialization.JsonPropertyName("source_url")] public string Source { get; set; } = "";
    [System.Text.Json.Serialization.JsonPropertyName("source_date_or_version")] public string Version { get; set; } = "";
    [System.Text.Json.Serialization.JsonPropertyName("confidence")] public string Confidence { get; set; } = "";
}

public sealed class ShipOut
{
    public int Model { get; set; }
    public string Name { get; set; } = "";
    public string Label { get; set; } = "";
    public int Photo { get; set; }
    public int Kind { get; set; }
    public int Tier { get; set; }
    public int Price { get; set; }
    public int MastFront { get; set; }
    public int MastMiddle { get; set; }
    public int MastBack { get; set; }
    public List<string> Ports { get; set; } = new();
    public string Source { get; set; } = "";
    // Own stats of ships outside the hand-made class table (0.70 tiers 11-12; null = the class table's)
    public int? Cannons { get; set; }
    public int? Hull { get; set; }
    public int? Sail { get; set; }
    public int? Sailors { get; set; }
    public int? Load { get; set; }
    public int? Triangular { get; set; }
    public int? Square { get; set; }
    public int? Oar { get; set; }
    public int? Turning { get; set; }
    public int? Voyage { get; set; }
    public int? SecondSkill { get; set; }
    /// <summary>Profession (0.70 skill route 1-5) a profession flagship needs; null = anybody.</summary>
    public int? Profession { get; set; }
}

/// <summary>A rebuild step the generator adds (0.70 tiers 11-12): silver, material levels, extra items, ports.</summary>
public sealed class RebuildOut
{
    public int Tier { get; set; }
    public int Silver { get; set; }
    public int Count { get; set; }
    public List<int> Timber { get; set; } = new();
    public List<int> Metal { get; set; } = new();
    public Dictionary<string, int> Items { get; set; } = new();
    public int AttributeLevel { get; set; }
    public int SecondaryAttributeLevel { get; set; }
    public List<string> Cities { get; set; } = new();
    public string Source { get; set; } = "";
}

/// <summary>
/// Per-port ship catalogues: the three ship classes of levels 1-10 (namelist IDName00004715-4745, names and levels as the
/// wiki's class table), sold at the shipyards of the wiki's rebuild ports. The 2007 GameFAQs FAQ saw only the starter ship in
/// every shipyard (ships were rebuilt, not bought), so selling the others is a server choice, marked as such.
/// </summary>
public sealed partial class Generator
{
    private const int StarterShip = 2011001;
    private readonly List<ShipOut> _shipTypes = new();

    private static readonly string[] ShipClasses = { "Battle", "Merchant", "Adventure" };

    /// <summary>Price of a bought ship [server]: twice the wiki's rebuild silver of its level, at least 3000.</summary>
    private static int ShipPrice(int rebuildSilver) => Math.Max(3000, 2 * rebuildSilver);

    private void BuildShipCatalogue()
    {
        string path = Path.Combine(_fanFolder, "fandom-ships.json");
        if (!File.Exists(path))
        {
            _notes.Add("fan table fandom-ships.json missing: shipyards sell the hand-made ships only");
            return;
        }
        FanFandomShips fan = Json.Read<FanFandomShips>(path);
        // The 2007 research tables (data/game/research, RESEARCH_REPORT_2007.md section 4.2: VKen85 + Tristan's guide +
        // 17173) win over the wiki where they have the class and level: rebuild ports and silver of the 2007 game.
        var research = new Dictionary<(string, int), ResearchShip>();
        string researchPath = Path.Combine(Path.GetDirectoryName(_fanFolder)!, "research", "sec4_ships_and_rebuilding.json");
        if (File.Exists(researchPath))
            foreach (ResearchShip row in JsonSerializer.Deserialize<List<ResearchShip>>(File.ReadAllText(researchPath)) ?? new List<ResearchShip>())
                if (row.Tier == Math.Floor(row.Tier)) research.TryAdd((row.Class, (int)row.Tier), row);

        // Namelist keys of the ship names (1.21 client): IDName00004715 .. IDName00004747.
        var keyByName = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int id = 4695; id <= 4749; id++)
        {
            string key = $"IDName{id:D8}";
            if (_client.Name(key) is { } text) keyByName.TryAdd(Norm(text), key);
        }

        // Hand-made ships (data/game/ships.json) keep their models.
        var handModel = new Dictionary<string, int>(StringComparer.Ordinal);
        JsonElement hand = ReadJson("ships.json");
        if (hand.TryGetProperty("Ships", out JsonElement handShips))
            foreach (JsonElement ship in handShips.EnumerateArray())
                handModel[ship.GetProperty("Name").GetString() ?? ""] = ship.GetProperty("Model").GetInt32();

        // Hull pool: shipinfo.ini models not used by a hand-made ship, ordinary speeds first, then by size [low].
        var hulls = new List<(int Model, float Size, float Speed)>();
        foreach (IniSection section in _client.Ini("ini/shipinfo.ini").Sections.Skip(1))
            if (int.TryParse(section.Name, out int model) && model != StarterShip && !handModel.ContainsValue(model))
                if (model is < ResearchHullFirst or > ResearchHullLast) // the 0.70 tier 11-12 hulls are placed by AddResearchShips070
                    hulls.Add((model, section.GetFloat("ShipSize") ?? 0f, section.GetFloat("speedmax") ?? 0f));

        var wanted = new List<(FanShip Fan, string Key, int Kind)>();
        foreach (FanShip ship in fan.Ships.OrderBy(s => s.Level).ThenBy(s => Array.IndexOf(ShipClasses, s.Class)))
        {
            int kind = Array.IndexOf(ShipClasses, ship.Class);
            string norm = Norm(ship.Name);
            if (Curated.ShipNameAliases.TryGetValue(norm, out string? alias)) norm = alias;
            if (kind < 0 || !keyByName.TryGetValue(norm, out string? key))
            {
                _notes.Add($"fandom ship '{ship.Name}' has no 1.21 namelist name: not sold");
                continue;
            }
            wanted.Add((ship, key, kind));
        }
        int need = wanted.Count(w => !handModel.ContainsKey(w.Key));
        var pool = hulls.OrderBy(h => h.Speed > 21f ? 1 : 0).ThenBy(h => h.Size).ThenBy(h => h.Model).Take(need)
            .OrderBy(h => h.Size).ThenBy(h => h.Model).Select(h => h.Model).ToQueue();

        foreach ((FanShip ship, string key, int kind) in wanted)
        {
            // Pages without a location list take the battle ship of the same level (every level has one) [low].
            FanShip? twin = fan.Ships.FirstOrDefault(s => s.Level == ship.Level && s.Class == "Battle" && s.Locations.Count > 0);
            List<string> locations = ship.Locations.Count > 0 ? ship.Locations : twin?.Locations ?? new List<string>();
            int silver = ship.RebuildSilver ?? twin?.RebuildSilver ?? 0;
            string portSource = ship.Locations.Count > 0 ? "fandom rebuild locations [low-medium]" : $"fandom rebuild locations of the level-{ship.Level} battle ship [low]";
            if (research.TryGetValue((ship.Class, ship.Level), out ResearchShip? row))
            {
                locations = ResearchPorts(row.Ports);
                silver = (int)Math.Min(int.MaxValue, row.RebuildSilver);
                portSource = $"2007 rebuild ports '{row.Ports}' and silver {row.RebuildSilver} ({row.Version}; {row.Source}) [{row.Confidence}]"
                    + (ship.Locations.Count > 0 && !ship.Locations.SequenceEqual(locations) ? $"; the wiki lists {ship.Locations.Count} later ports" : "");
            }
            var ports = new List<string>();
            foreach (string location in locations)
            {
                string? place = FindPlace(location);
                if (place == null) _notes.Add($"fandom ship port '{location}' ({ship.Name}) is not a 1.21 place");
                else if (!ports.Contains(place)) ports.Add(place);
            }
            bool known = handModel.TryGetValue(key, out int model);
            if (!known)
            {
                if (pool.Count == 0)
                {
                    _notes.Add($"no hull model left for {ship.Name}");
                    continue;
                }
                model = pool.Dequeue();
            }
            (int front, int middle, int back) = Masts(model);
            _shipTypes.Add(new ShipOut
            {
                Model = model,
                Name = key,
                Label = _client.Name(key) ?? ship.Name,
                Photo = 200100 + model % 1000,
                Kind = kind,
                Tier = ship.Level,
                Price = ShipPrice(silver),
                MastFront = front,
                MastMiddle = middle,
                MastBack = back,
                Ports = ports,
                Source = $"namelist {key} [high]; class and level: fandom Ship table [medium]; ports: {portSource}"
                    + (known ? "; hull model of hand-made ships.json" : $"; hull {model}: shipinfo.ini hull assigned by size order [low]")
                    + $"; price 2 x rebuild silver {silver}, min 3000 [server]",
            });
        }
        if (Is070) AddResearchShips070(hand);
    }

    /// <summary>Port names of a research "rebuild_ports_2007" cell ("Genoa (+Barcelona/Algiers)", "Zhigu, Tortue (VKen/Fandom
    /// say 45M; Tristan 4.5M)"): every word group that names a place; notes in brackets that name no place are dropped.</summary>
    private static List<string> ResearchPorts(string text)
        => System.Text.RegularExpressions.Regex.Split(text, @"[,/()+]")
            .Select(part => part.Trim()).Where(part => part.Length > 0 && !part.Contains(' ') || part is "Cape Town" or "Las Palmas" or "Sri Lanka" or "Tortue City")
            .Distinct().ToList();

    /// <summary>Mast parts in the hull's model folder: fore 22111NN/22112NN, main 22114NN, mizzen 22117NN (missing ones repeat the fore mast).</summary>
    private (int Front, int Middle, int Back) Masts(int model)
    {
        var parts = new HashSet<int>();
        try
        {
            foreach (string file in _client.Files($"MODELS/object/ship/{model}", "*.gm"))
                if (int.TryParse(Path.GetFileNameWithoutExtension(file), out int part)) parts.Add(part);
        }
        catch (DirectoryNotFoundException)
        {
        }
        int nn = model % 100;
        int front = new[] { 2211100 + nn, 2211200 + nn }.FirstOrDefault(parts.Contains);
        if (front == 0) front = 2211100 + nn;
        int middle = parts.Contains(2211400 + nn) ? 2211400 + nn : front;
        int back = parts.Contains(2211700 + nn) ? 2211700 + nn : front;
        return (front, middle, back);
    }

    /// <summary>Ship models a port's shipyard sells: the starter and every ship whose wiki ports include the port; ports that no
    /// wiki list names (Genoa, pirate coves, ...) sell the level-1 ship of each class [low].</summary>
    private List<int> ShipsSoldAt(string place)
    {
        var models = new List<int> { StarterShip };
        models.AddRange(_shipTypes.Where(s => s.Ports.Contains(place)).OrderBy(s => s.Tier).ThenBy(s => s.Kind).Select(s => s.Model));
        if (models.Count == 1) models.AddRange(_shipTypes.Where(s => s.Tier == 1).OrderBy(s => s.Kind).Select(s => s.Model));
        return models.Distinct().ToList();
    }
}

internal static class QueueExtensions
{
    public static Queue<T> ToQueue<T>(this IEnumerable<T> items) => new(items);
}
