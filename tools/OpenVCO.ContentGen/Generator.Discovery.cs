using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

public sealed class DiscoveryOut
{
    public int Id { get; set; }
    public string Category { get; set; } = "";
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int Grade { get; set; }
    public string Item { get; set; } = "";
    public int Scene { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public string Source { get; set; } = "";
}

/// <summary>
/// Discoveries: the client's catalogue (ini/window/finding_animal/conch/nature/plant/relic.ini: id, name key, grade) and the
/// "X Discovery Logbook" items of the namelist. The client has no positions (the real server placed the glittering spots),
/// so each discovery gets a deterministic spot at sea near a port whose region band fits its grade: conches in the port's
/// offshore waters, the others on the high seas around the port's world-map mark [low]. Rules from the GameFAQs FAQ
/// (VKen85): spots glitter at sea, sailors explore them, a telescope of level L shows grades up to L+1.
/// </summary>
public sealed partial class Generator
{
    private static readonly (string Category, int Base)[] FindingFiles =
        { ("animal", 1_000_000), ("conch", 2_000_000), ("nature", 3_000_000), ("plant", 4_000_000), ("relic", 5_000_000) };

    private readonly List<DiscoveryOut> _discoveries = new();

    private void BuildDiscoveries()
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string name) in _client.Names.OrderBy(p => p.Key, StringComparer.Ordinal))
            byName.TryAdd(Regex.Replace(name, @"\s+", " ").Trim(), key);
        var ports = _ports.Where(p => p.Map > 0 && _scenes.ContainsKey(p.Map)).OrderBy(p => p.Place, StringComparer.Ordinal).ToList();
        if (ports.Count == 0) { _notes.Add("discoveries: no world-map ports"); return; }
        foreach ((string category, int baseId) in FindingFiles)
        {
            string path = $"ini/window/finding_{category}.ini";
            if (!_client.Exists(path)) continue;
            foreach (IniSection section in _client.Ini(path).Sections)
            {
                if (!int.TryParse(section.Name, out int number)) continue;
                string? key = section.Get("name")?.Trim();
                string? name = key == null ? null : _client.Name(key);
                if (key == null || name == null || name.Any(c => c > 0x7e)) continue;
                int grade = Math.Clamp(section.GetInt("grade", 1), 1, 11);
                string clean = Regex.Replace(name, @"\s+", " ").Trim();
                string? logbook = byName.GetValueOrDefault(clean + " Discovery Logbook") ?? byName.GetValueOrDefault(clean + "Discovery Logbook");
                string item = logbook ?? key;
                EnsureItem(item, 190101, 20 * grade * grade, "Logbook", 15, grade,
                    logbook != null ? $"namelist '{clean} Discovery Logbook' [high]; generic photo [low]" : $"discovery '{clean}' (finding_{category}.ini) kept as its own record [low]; generic photo [low]");
                int band = grade <= 2 ? 0 : grade <= 4 ? 2 : grade <= 7 ? 4 : 6;
                var rng = new Random(baseId + number);
                var fits = ports.Where(p => Curated.Tier(p.Place) == band).ToList();
                if (fits.Count == 0) fits = ports;
                PortOut port = fits[rng.Next(fits.Count)];
                int scene = port.Map;
                float x, z;
                SceneInfo? offshore = category == "conch" ? OffshoreOf(port.Place) : null;
                double angle = rng.NextDouble() * Math.PI * 2;
                if (offshore != null)
                {
                    scene = offshore.Id;
                    float d = 40f + (float)rng.NextDouble() * 80f;
                    x = offshore.SpawnX + d * (float)Math.Sin(angle);
                    z = offshore.SpawnZ + d * (float)Math.Cos(angle);
                }
                else
                {
                    float d = 60f + (float)rng.NextDouble() * 160f;
                    x = port.X + d * (float)Math.Sin(angle);
                    z = port.Z + d * (float)Math.Cos(angle);
                }
                _discoveries.Add(new DiscoveryOut
                {
                    Id = baseId + number, Category = category, Key = key, Name = clean, Grade = grade, Item = item,
                    Scene = scene, X = R2(x), Z = R2(z),
                    Source = $"finding_{category}.ini [{number}] (name, grade) [high]; spot near {port.Place} (region band {band} for grade {grade}) [low]",
                });
            }
        }
        _notes.Add($"discoveries: {_discoveries.Count} spots, {_discoveries.Count(d => d.Item != d.Key)} with a logbook item");
    }
}
