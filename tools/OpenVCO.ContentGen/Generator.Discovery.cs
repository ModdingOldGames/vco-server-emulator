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
    public string? PreviousItem { get; set; }
    public string? Route { get; set; }
    public int? Silver { get; set; }
    public int? Reputation { get; set; }
    public string? PriceSource { get; set; }
    public bool? PilotTier { get; set; }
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

    // 2009 authenticator directory. Some 0.70 towns have no separate tavern scene.
    private void AddDiscoveryIdentifiers()
    {
        if (_research == null) return;
        foreach (ResearchRow row in _research.Authenticators)
        {
            string place = row.Text("city") switch
            {
                "Alexandre" => "Alexander",
                "Beijing (Zhigu's Suburb)" => "Beijing",
                "Tortuga" => "Tortue",
                var city => city.Replace(" Port", ""),
            };
            var local = _scenes.Values.Where(s => s.Place.Equals(place, StringComparison.OrdinalIgnoreCase)).ToList();
            bool tavern = row.Text("scene_location") == "Tavern";
            string kind = row.Text("scene_location") is "Dock" or "Port" ? "dock" : "city";
            var scene = local.FirstOrDefault(s => s.Kind == kind) ?? local.FirstOrDefault(s => s.Kind == "dock");
            if (scene == null) throw new InvalidDataException($"No city or port for {place}");
            string name = row.Text("npc_name");
            var keeper = local.SelectMany(s => _npcs.Where(n => n.Scene == s.Id && n.Name == "Tavern Keeper")).FirstOrDefault();
            if (tavern && keeper != null) scene = _scenes[keeper.Scene];
            string[] xy = row.Text("coordinates").Split(',');
            float x = float.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture);
            float z = float.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture);
            bool besideKeeper = tavern && scene.Kind != "interior";
            if (besideKeeper)
            {
                x = (keeper?.X ?? scene.SpawnX) + 3f;
                z = keeper?.Z ?? scene.SpawnZ;
            }

            NpcOut? npc = _npcs.FirstOrDefault(n => n.Scene == scene.Id && n.Name == name);
            if (npc == null)
            {
                int id = _next070Npc++;
                var spot = scene.Ground(x, z, scene.SpawnY);
                npc = new NpcOut
                {
                    Id = id, Scene = scene.Id, Name = name, Model = Npc070Models[id % Npc070Models.Length],
                    X = R2(spot.X), Y = R2(spot.Y), Z = R2(spot.Z), Role = "Identifier",
                    Greeting = "I can authenticate the discoveries recorded in your logbooks for silver and reputation.",
                    Options = [new OptionOut { Action = "Bye", Text = "Goodbye" }],
                    Source = row.Cite() + (besideKeeper ? "; tavern in town, position estimated" : "; position from directory [high]") + "; model [estimate]",
                };
                _npcs.Add(npc);
            }
            (npc.Extra ??= []).Add(new ExtraOptionOut { Option = 690, Text = "Findings Authentication" });
        }
    }

    private void FitTelescopeQuests()
    {
        var objectives = new (int Quest, int Finding, string Coast)[]
        {
            (92408, 2000005, "Alexandria"),
            (92602, 5000077, "Athens"),
            (93002, 5000006, "Beirut"),
            (93202, 1000343, "Alexandria"),
        };
        foreach (var (questId, findingId, coast) in objectives)
        {
            QuestOut? quest = _quests.FirstOrDefault(q => q.Id == questId);
            DiscoveryOut? finding = _discoveries.FirstOrDefault(d => d.Id == findingId);
            if (quest == null || finding == null) continue;

            if (findingId == 2000005)
            {
                finding.Scene = 1000001;
                finding.X = -347.5f;
                finding.Z = -156.5f;
                finding.Source = "finding_conch.ini [5] [high: name, grade]; task.ini 9240801 places Keyhole Limpet off Alexandria [high: coast, coordinates estimated]";
            }
            quest.Kind = "Discovery";
            quest.Scene = null;
            quest.DiscoveryId = finding.Id;
            quest.TargetName = finding.Name;
            quest.Offer = $"Find {finding.Name} off {coast} and take its record to an identifier.";
            quest.Done = "The alliance has verified your discovery.";
            int proxy = quest.Source.IndexOf("; objective: visit ", StringComparison.Ordinal);
            if (proxy >= 0)
            {
                int next = quest.Source.IndexOf("; rewards ", proxy, StringComparison.Ordinal);
                quest.Source = next < 0 ? quest.Source[..proxy] : quest.Source.Remove(proxy, next - proxy);
            }
            quest.Source += $"; 0.70 task.ini {questId}01 [high: find and authenticate {finding.Name}]";
        }

        QuestOut? delivery = _quests.FirstOrDefault(q => q.Id == 91802);
        NpcOut? london = _npcs.FirstOrDefault(n => n.Scene == 1007002 && n.Role == "Adventurer Alliance Master");
        if (delivery != null && london != null)
        {
            delivery.Target = london.Id;
            delivery.Offer = "Deliver the exploration log to the Adventurer Alliance Master in London.";
            delivery.Source += "; 0.70 task.ini 9180201 [high: deliver to England's Adventurer Alliance Master]";
        }
    }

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
