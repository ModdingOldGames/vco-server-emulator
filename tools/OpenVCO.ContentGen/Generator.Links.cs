using System.Numerics;
using System.Text.Json;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    private readonly Dictionary<string, (SceneInfo Ocean, Mark Mark)> _oceanMarks = new(StringComparer.OrdinalIgnoreCase);
    private int _nextLinkId = FirstLinkId;
    private readonly HashSet<int> _noEntrance = [];

    private void ClassifyMarks()
    {
        Curate070Scenes();
        foreach (SceneInfo scene in _scenes.Values.OrderBy(s => s.Id))
        {
            foreach (Mark mark in scene.Marks)
            {
                Vector3 ground = scene.Ground(mark.X, mark.Z, scene.SpawnY);
                mark.Y = MathF.Round(ground.Y, 2);
                string text = Norm(mark.Text);
                if (Curated.ExitIndex.TryGetValue((scene.Id, mark.Index), out int indexed))
                {
                    mark.Kind = "exit";
                    mark.Target = indexed;
                    continue;
                }
                if (text.Length == 0) continue;
                if (scene.Kind == "ocean")
                {
                    string? place = FindPlace(mark.Text);
                    mark.Kind = "port";
                    mark.Role = place;
                    if (place != null && !_oceanMarks.ContainsKey(place)) _oceanMarks[place] = (scene, mark);
                    if (place == null) _notes.Add($"world map mark '{mark.Text}' in {scene.Id} names no scene group");
                    continue;
                }
                if (Curated.RoleOfMark.TryGetValue(text, out string? role))
                {
                    mark.Kind = "npc";
                    mark.Role = role;
                    continue;
                }
                if (Curated.Buildings.Contains(text))
                {
                    mark.Kind = "building";
                    mark.Role = text;
                    int suffix = text == "tavern" ? 4 : 6;
                    SceneInfo? inside = InPlace(scene.Place).FirstOrDefault(s => s.Kind == "interior" && s.Suffix == suffix);
                    if (inside != null && inside.Id != scene.Id) mark.Target = inside.Id;
                    continue;
                }
                if (Curated.Areas.Contains(text))
                {
                    mark.Kind = "area";
                    mark.Role = text;
                    continue;
                }
                if (IsNpcIconMark(scene, mark))
                {
                    mark.Kind = "person";                                   // 0.70 named-NPC map mark (not a role, not an exit)
                    continue;
                }
                mark.Kind = "exit";
                mark.Target = ResolveExit(scene, mark);
                if (mark.Target == null && text != "sail off") _notes.Add($"exit '{mark.Text}' in {scene} has no target");
            }
        }
    }

    private int? ResolveExit(SceneInfo scene, Mark mark)
    {
        string text = Norm(mark.Text);
        if (Curated.ExitText.TryGetValue((scene.Id, text), out int curated)) return curated;
        if (text == "go ashore") return DockOf(scene.Place)?.Id;
        if (text == "sail off") return OffshoreOf(scene.Place)?.Id;
        string rest = text;
        foreach (string prefix in new[] { "go to the ", "go to ", "to the ", "to ", "enter ", "go out of the " })
            if (rest.StartsWith(prefix))
            {
                rest = rest[prefix.Length..];
                break;
            }
        if (rest == "city") return (OfKind(scene.Place, "city") ?? MainOf(scene.Place))?.Id;
        string[] words = rest.Split(' ');
        string? kindWord = words.Length > 0 && KindWords.ContainsKey(words[^1]) ? words[^1] : null;
        string placeText = kindWord == null ? rest : string.Join(' ', words[..^1]);
        string? place = placeText.Length == 0 ? scene.Place : FindPlace(placeText);
        if (place == null)
        {
            SceneInfo? named = _scenes.Values.FirstOrDefault(s => Norm(s.Name) == rest);
            return named?.Id;
        }
        SceneInfo? target = kindWord == null ? MainOf(place) : OfKind(place, KindWords[kindWord]);
        if (target?.Id == scene.Id && kindWord != null) target = null;
        return target?.Id;
    }

    private static readonly Dictionary<string, string[]> KindWords = new()
    {
        ["city"] = new[] { "city", "island", "dock" },
        ["village"] = new[] { "city", "island" },
        ["port"] = new[] { "dock", "city", "island" },
        ["dock"] = new[] { "dock", "city", "island" },
        ["beach"] = new[] { "dock", "island" },
        ["suburb"] = new[] { "suburb", "island" },
        ["suburbs"] = new[] { "suburb", "island" },
        ["inland"] = new[] { "suburb", "island" },
        ["offshore"] = new[] { "offshore" },
        ["tavern"] = new[] { "interior" },
    };

    // ---------------------------------------------------------------- link construction

    private LinkOut? AddLink(SceneInfo from, Vector3 at, float radius, bool sail, SceneInfo to, Vector3 arrive, string name, string evidence)
    {
        if (from.Id == to.Id) return null;
        if (_links.Any(l => l.Scene == from.Id && l.TargetScene == to.Id && l.Sail == sail && Vector2.Distance(new(l.X, l.Z), new(at.X, at.Z)) < 2f))
            return null;
        var link = new LinkOut
        {
            Id = _nextLinkId++,
            Scene = from.Id,
            Name = name.Length > 0 ? name : "To " + to.Name,
            X = R2(at.X), Y = R2(at.Y), Z = R2(at.Z),
            Radius = radius,
            Sail = sail,
            TargetScene = to.Id,
            TargetX = R2(arrive.X), TargetY = R2(arrive.Y), TargetZ = R2(arrive.Z),
            Evidence = evidence,
        };
        _links.Add(link);
        return link;
    }

    private static float R2(float value) => MathF.Round(value, 2);

    /// <summary>
    /// A point near 'desired' (same distance from 'anchor', rotated) that keeps clear of the scene's other exits and of
    /// NPC marks, so that walk-in radii never overlap.
    /// </summary>
    private Vector3 FreeSpot(SceneInfo scene, Vector3 desired, Vector3 anchor, float clearance)
    {
        bool sea = scene.Kind is "ocean" or "offshore";
        bool Free(Vector3 p) => _links.Where(l => l.Scene == scene.Id).All(l => Vector2.Distance(new(l.X, l.Z), new(p.X, p.Z)) >= clearance + l.Radius)
            && scene.Marks.Where(m => m.Kind == "npc").All(m => Vector2.Distance(new(m.X, m.Z), new(p.X, p.Z)) >= 4f);
        if (Free(desired)) return desired;
        Vector2 offset = new(desired.X - anchor.X, desired.Z - anchor.Z);
        float radius = MathF.Max(offset.Length(), 3f);
        float start = MathF.Atan2(offset.Y, offset.X);
        for (int ring = 0; ring < 6; ring++, radius += sea ? 15f : 3f)
            for (int step = 1; step <= 16; step++)
            {
                float angle = start + step * MathF.PI / 8f;
                float x = anchor.X + radius * MathF.Cos(angle), z = anchor.Z + radius * MathF.Sin(angle);
                Vector3 candidate = sea ? new Vector3(x, 0f, z) : scene.Ground(x, z, anchor.Y);
                if (Free(candidate)) return candidate;
            }
        return desired;
    }

    private Vector3 Toward(SceneInfo scene, Vector3 from, float distance)
    {
        Vector2 center = scene.Surface != null ? new Vector2(scene.SpawnX, scene.SpawnZ) : scene.MapCenter;
        Vector2 delta = center - new Vector2(from.X, from.Z);
        Vector2 step = delta.Length() < 0.5f ? new Vector2(distance, 0f) : Vector2.Normalize(delta) * MathF.Min(distance, delta.Length());
        float x = from.X + step.X, z = from.Z + step.Y;
        return scene.Sea && scene.Surface == null ? new Vector3(x, 0f, z) : scene.Ground(x, z, from.Y);
    }

    /// <summary>Where a traveller from 'source' appears in 'target': next to the mark that leads back, else the scene centre.</summary>
    private Vector3 ArrivalIn(SceneInfo target, SceneInfo source)
    {
        Mark? back = target.Marks.FirstOrDefault(m => m.Target == source.Id && m.Kind is "exit" or "building");
        if (back != null) return Toward(target, back.Position, 4.5f);
        if (target.Kind == "offshore") return SeaExit(target).Inward;
        return target.Spawn;
    }

    /// <summary>
    /// Offshore anchor points. The ship berth is the "go ashore" mark (else the origin, where the server already puts
    /// ships); open sea lies away from the land model's bounds centre. Exit = 150 units further out.
    /// </summary>
    private (Vector3 Exit, Vector3 Inward) SeaExit(SceneInfo offshore)
    {
        Mark? ashore = offshore.Marks.FirstOrDefault(m => Norm(m.Text) == "go ashore");
        Vector2 anchor = ashore != null ? new Vector2(ashore.X, ashore.Z) : Vector2.Zero;
        Vector2 land = new(offshore.LandCenterX ?? anchor.X, offshore.LandCenterZ ?? anchor.Y - 1f);
        Vector2 direction = anchor - land;
        direction = direction.Length() < 1f ? new Vector2(0f, 1f) : Vector2.Normalize(direction);
        Vector2 berth = ashore != null ? anchor + direction * 30f : anchor;
        Vector2 exit = berth + direction * 150f;
        return (new Vector3(exit.X, 0f, exit.Y), new Vector3(berth.X, 0f, berth.Y));
    }

    private void BuildLinks()
    {
        // 1. Exit and building marks with a resolved destination.
        foreach (SceneInfo scene in _scenes.Values.OrderBy(s => s.Id))
            foreach (Mark mark in scene.Marks.Where(m => m.Target != null && m.Kind is "exit" or "building"))
            {
                SceneInfo to = _scenes[mark.Target!.Value];
                bool atSea = scene.Kind is "offshore" or "ocean";
                Vector3 arrive = to.Kind == "offshore" && scene.Kind != "offshore" ? SeaArrival(to) : ArrivalIn(to, scene);
                AddLink(scene, mark.Position, atSea ? 8f : 3f, false, to, arrive, mark.Text,
                    mark.Kind == "building" ? $"map mark '{mark.Text}' (building) -> {to.Kind} {to.Id}" : $"map mark '{mark.Text}'");
            }

        // 2. Churches entered through the priest/missionary when the city map marks no church building.
        foreach (SceneInfo city in _scenes.Values.Where(s => s.Kind == "city").OrderBy(s => s.Id))
        {
            SceneInfo? church = InPlace(city.Place).FirstOrDefault(s => s.Kind == "interior" && s.Suffix == 6);
            if (church == null || city.Marks.Any(m => m.Target == church.Id)) continue;
            Mark? priest = city.Marks.FirstOrDefault(m => m.Role is "Missionary" or "Priest");
            Vector3 at = priest != null ? city.Ground(priest.X + 5f, priest.Z, priest.Y) : Toward(city, city.Spawn, 6f);
            at = FreeSpot(city, at, priest?.Position ?? city.Spawn, 4f);
            AddLink(city, at, 3f, false, church, ArrivalIn(church, city), "To the church", priest != null ? $"next to map mark '{priest.Text}'" : "fallback: city centre");
        }

        // 3. Docks <-> offshore: the docker's "Set sail" (Sail link; sailing back comes ashore at the docker).
        foreach (string place in _scenes.Values.Select(s => s.Place).Distinct().OrderBy(p => p))
        {
            SceneInfo? offshore = OffshoreOf(place);
            SceneInfo? dock = DockOf(place);
            if (offshore == null || dock == null || dock.Kind == "offshore") continue;
            Mark? docker = dock.Marks.FirstOrDefault(m => m.Role == "Docker") ?? dock.Marks.FirstOrDefault(m => Norm(m.Text) == "sail off");
            Vector3 at = docker?.Position ?? dock.Spawn;
            AddLink(dock, at, 0f, true, offshore, SeaArrival(offshore), "Set sail", docker != null ? $"map mark '{docker.Text}' (docker sails off)" : "inferred: dock centre");

            // Every offshore scene gets a way ashore that can be sailed into (or clicked), not only the "sail" command: the
            // client marks "go ashore" on a few offshore maps only. Placed between the berth (where ships arrive) and the
            // land, clear of the arrival point so that arriving ships do not land at once.
            if (offshore.Marks.Any(m => m.Kind == "exit" && m.Target == dock.Id)) continue;
            Vector3 berth = SeaArrival(offshore);
            Vector2 land = new(offshore.LandCenterX ?? berth.X, offshore.LandCenterZ ?? berth.Z - 1f);
            Vector2 inland = land - new Vector2(berth.X, berth.Z);
            inland = inland.Length() < 1f ? new Vector2(0f, -1f) : Vector2.Normalize(inland);
            Vector3 ashoreAt = new(berth.X + inland.X * AshoreOffset, 0f, berth.Z + inland.Y * AshoreOffset);
            Vector3 landing = docker != null ? Toward(dock, docker.Position, 4f) : dock.Spawn;
            AddLink(offshore, ashoreAt, AshoreRadius, false, dock, landing, "Go ashore",
                "inferred: between the berth and the land (the client marks no 'go ashore' here)");
        }

        // 4. High seas: world-map port marks <-> offshore (or the dock when there is no offshore).
        var westChart = ReadWorldChart(1000001);
        var eastChart = ReadWorldChart(1000003);
        foreach ((string place, (SceneInfo ocean, Mark mark)) in _oceanMarks.OrderBy(p => p.Key))
        {
            SceneInfo? entry = OffshoreOf(place) ?? DockOf(place) ?? MainOf(place);
            if (entry == null) continue;
            mark.Target = entry.Id;
            var chart = ocean.Id == 1000001 ? westChart : eastChart;
            Vector3? chartPoint = WorldChartPort(chart, place);
            Vector3 portAt = chartPoint ?? new(mark.X, 0f, mark.Z);
            string evidence = chartPoint != null ? $"0.70 world coordinates (map2/{ocean.Id}.ini), '{mark.Text}'"
                : $"world map mark '{mark.Text}'";
            Vector3 offPort = SeaToward(ocean, portAt, 18f);
            bool offshore = entry.Kind == "offshore";
            LinkOut? port;
            if (offshore)
            {
                (Vector3 exit, Vector3 inward) = SeaExit(entry);
                port = AddLink(ocean, portAt, 6f, false, entry, inward, "To " + place, evidence);
                AddLink(entry, exit, 20f, false, ocean, offPort, "To the high seas", "inferred: outer edge of the offshore map");
            }
            else
            {
                Mark? sail = entry.Marks.FirstOrDefault(m => Norm(m.Text) == "sail off") ?? entry.Marks.FirstOrDefault(m => m.Role == "Docker");
                Vector3 landing = sail != null ? Toward(entry, sail.Position, 4f) : entry.Spawn;
                port = AddLink(ocean, portAt, 6f, false, entry, landing, "To " + place, evidence);
                Vector3 departAt = sail != null && Norm(sail.Text) == "sail off" ? sail.Position : entry.Ground((sail?.X ?? entry.SpawnX) + 4f, sail?.Z ?? entry.SpawnZ, entry.SpawnY);
                AddLink(entry, departAt, 3f, false, ocean, offPort, sail != null && Norm(sail.Text) == "sail off" ? sail.Text : "Set sail",
                    sail != null && Norm(sail.Text) == "sail off" ? $"map mark '{sail.Text}'" : "inferred: beside the docker (no offshore scene)");
            }
            if (Is070 && port != null) Place070PortIndicators(port, place, offshore);
        }
        foreach ((string place, int oceanId, string near, float dx, float dz) in Curated.OceanNeighbours)
        {
            if (!_scenes.TryGetValue(oceanId, out SceneInfo? ocean) || !_oceanMarks.TryGetValue(near, out var anchor)) continue;
            SceneInfo? entry = OffshoreOf(place) ?? DockOf(place);
            if (entry == null) continue;
            Vector3? chartPoint = WorldChartPort(eastChart, place);
            Vector3 at = chartPoint ?? new(anchor.Mark.X + dx, 0f, anchor.Mark.Z + dz);
            string evidence = chartPoint != null ? $"0.70 world coordinates (map2/{oceanId}.ini), '{place}'"
                : $"inferred: no world-map mark; placed near {near}";
            Mark? docker = entry.Marks.FirstOrDefault(m => m.Role == "Docker");
            Vector3 landing = docker != null ? Toward(entry, docker.Position, 4f) : entry.Spawn;
            LinkOut? port = AddLink(ocean, at, 10f, false, entry, landing, "To " + place, evidence);
            if (Is070 && port != null) Place070PortIndicators(port, place, entry.Kind == "offshore");
            Vector3 departAt = entry.Ground((docker?.X ?? entry.SpawnX) + 4f, docker?.Z ?? entry.SpawnZ, entry.SpawnY);
            AddLink(entry, departAt, 3f, false, ocean, SeaToward(ocean, at, 18f), "Set sail", "inferred: beside the docker (no offshore scene)");
        }
        foreach (var passage in Curated.OceanPassages)
        {
            if (!_scenes.TryGetValue(passage.From, out SceneInfo? from) || !_scenes.TryGetValue(passage.To, out SceneInfo? to)) continue;
            if (from.Id == 1000001 && to.Id == 1000003 && AddChartPassage("Cape of Good Hope", passage.Name)) continue;
            Vector2 a = OceanAnchor(from, passage.Near) + new Vector2(passage.Dx, passage.Dz);
            Vector2 b = OceanAnchor(to, passage.ToNear) + new Vector2(passage.Tdx, passage.Tdz);
            AddLink(from, new Vector3(a.X, 0f, a.Y), 15f, false, to, new Vector3(b.X, 0f, b.Y), passage.Name, "inferred: no boundary data in the client");
            AddLink(to, new Vector3(b.X + 30f, 0f, b.Y), 15f, false, from, new Vector3(a.X + 30f, 0f, a.Y), "Back: " + passage.Name, "inferred: no boundary data in the client");
        }

        // 5. Entrances that the client marks nowhere (instances).
        foreach ((int fromId, int toId, string name) in Curated.HiddenEntrances)
        {
            if (!_scenes.TryGetValue(fromId, out SceneInfo? from) || !_scenes.TryGetValue(toId, out SceneInfo? to)) continue;
            if (_links.Any(l => l.Scene == fromId && l.TargetScene == toId)) continue;
            Vector3 at = FreeSpot(from, from.Ground(from.SpawnX + 6f, from.SpawnZ, from.SpawnY), from.Spawn, 4f);
            AddLink(from, at, 3f, false, to, ArrivalIn(to, from), name, "curated: instance entrance without a map mark");
        }

        // 6. Hand-made links win: drop generated links for a (scene, target) pair the hand-made file already has.
        var handPairs = new HashSet<(int, int)>();
        var handSpots = new List<(int Scene, Vector2 At)>();
        foreach (JsonElement link in _handLinks.EnumerateArray())
        {
            handPairs.Add((link.GetProperty("Scene").GetInt32(), link.GetProperty("TargetScene").GetInt32()));
            handSpots.Add((link.GetProperty("Scene").GetInt32(), new Vector2(link.GetProperty("X").GetSingle(), link.GetProperty("Z").GetSingle())));
        }
        bool HandMade(LinkOut l) => handPairs.Contains((l.Scene, l.TargetScene))
            || handSpots.Any(h => h.Scene == l.Scene && Vector2.Distance(h.At, new Vector2(l.X, l.Z)) <= SameLinkSpot);
        _links.RemoveAll(HandMade);

        // 7. Every link both ways, then every scene reachable.
        SynthesizeReverses(handPairs);
        var slots = new Dictionary<int, int>();
        foreach (SceneInfo orphan in _scenes.Values.Where(s => !HasInbound(s.Id, handPairs)).OrderBy(s => s.Id).ToList())
        {
            SceneInfo? parent = ParentOf(orphan);
            if (parent == null)
            {
                _notes.Add($"scene {orphan} has no entrance and no parent");
                continue;
            }
            if (NoWalkIn(orphan.Id))
            {
                // Prologue instances, the test copy and the prison are entered by the server (the prologue, the guards, a GM),
                // never by walking: no entrance in the parent (they used to sit as 19 invisible teleports on the Athens quay),
                // only a way out when the scene has none.
                if (!_links.Any(l => l.Scene == orphan.Id) && !handPairs.Any(p => p.Item1 == orphan.Id))
                {
                    Vector3 exitAt = FreeSpot(orphan, orphan.Ground(orphan.SpawnX, orphan.SpawnZ - 8f, orphan.SpawnY), orphan.Spawn, 4f);
                    AddLink(orphan, exitAt, 3f, false, parent, parent.Spawn, "To " + parent.Name,
                        "fallback: way out of a scene the server enters by script (no entrance is generated)");
                }
                continue;
            }
            if (!Curated.OurEntrances.Contains(orphan.Id)) _noEntrance.Add(orphan.Id); // made for the numbers, taken out again (DropInventedDoors)
            int slot = slots.GetValueOrDefault(parent.Id);
            slots[parent.Id] = slot + 1;
            float angle = slot * MathF.PI / 6f;
            float ring = 8f + 4f * (slot / 12);
            Vector3 at = parent.Kind is "ocean" or "offshore"
                ? new Vector3(parent.SpawnX + 5f * ring * MathF.Cos(angle), 0f, parent.SpawnZ + 5f * ring * MathF.Sin(angle))
                : parent.Ground(parent.SpawnX + ring * MathF.Cos(angle), parent.SpawnZ + ring * MathF.Sin(angle), parent.SpawnY);
            bool atSea = parent.Kind is "ocean" or "offshore";
            at = FreeSpot(parent, at, parent.Spawn, atSea ? 12f : 4f);
            // On land an invented entrance is a door object to click (radius 0: it never fires on a walk past), since these
            // spots ring the scene spawn, which is a main path.
            LinkOut? door = AddLink(parent, at, atSea ? 10f : 0f, false, orphan, orphan.Spawn, "To " + orphan.Name,
                "fallback: the client data holds no entrance to this scene" + (atSea ? "" : " (door object, click to enter)"));
            if (door != null && !atSea) door.Model = FallbackDoorModel;
        }
        SynthesizeReverses(handPairs);
        // Keep the existing link IDs stable when adding the second chart boundary.
        AddChartPassage("Magellan Strait", "Through the Magellan Strait");
        _links.RemoveAll(HandMade);

        bool AddChartPassage(string boundary, string name)
        {
            if (!westChart.TryGetValue($"Afro-Asian Outer Coast({boundary})", out Vector3 west)
                || !eastChart.TryGetValue($"Atlantic Area({boundary})", out Vector3 east)
                || !_scenes.TryGetValue(1000001, out SceneInfo? westOcean)
                || !_scenes.TryGetValue(1000003, out SceneInfo? eastOcean)) return false;
            const string evidence = "0.70 inter-chart passage (map2/1000001.ini and map2/1000003.ini)";
            AddLink(westOcean, west, 15f, false, eastOcean, SeaToward(eastOcean, east, 18f), name, evidence);
            AddLink(eastOcean, east, 15f, false, westOcean, SeaToward(westOcean, west, 18f), "Back: " + name, evidence);
            return true;
        }
    }

    /// <summary>A generated link this close to a hand-made one in the same scene is the same exit; the hand-made one wins.</summary>
    public const float SameLinkSpot = 4f;

    // Visual estimates from the local 0.70 scene meshes. Rings sit off the rendered piers or beaches.
    // Beacon heights follow the roofs directly under each effect, excluding distant hills and monuments.
    private static void Place070PortIndicators(LinkOut port, string place, bool hasOffshore)
    {
        (float[]? Ring, float[]? Beacon) placement = place switch
        {
            "Accra" => ([201.00f, 312.84f], [202.87f, 1.50f, 309.49f]),
            "Aden" => ([-561.60f, 190.21f], [-560.53f, 1.28f, 187.20f]),
            "Alexander" => ([-355.52f, -151.20f], [-355.79f, 2.03f, -145.89f]),
            "Algiers" => ([100.46f, -251.74f], [100.91f, 1.72f, -247.61f]),
            "Amsterdam" => ([79.14f, -552.65f], [81.73f, 2.08f, -549.85f]),
            "Athens" => ([-229.01f, -264.43f], [-228.17f, 1.40f, -268.49f]),
            "Barcelona" => ([126.26f, -310.58f], [128.67f, 1.33f, -313.95f]),
            "Basra" => ([-620.07f, -105.11f], [-618.79f, 1.30f, -108.04f]),
            "Beirut" => ([-426.94f, -180.06f], [-428.72f, 1.49f, -175.38f]),
            "Bombay" => ([-1007.16f, 101.13f], [-1009.55f, 1.66f, 98.08f]),
            "Bordeaux" => ([201.74f, -409.90f], [197.87f, 1.34f, -411.20f]),
            "Cape Town" => ([-198.40f, 992.31f], [-200.11f, 1.31f, 988.65f]),
            "Corsica" => ([16.72f, -340.94f], null),
            "Crete" => ([-253.75f, -218.52f], null),
            "Cruz" => ([-4048.82f, 134.28f], [-4050.32f, 1.39f, 130.75f]),
            "Cyprus" => ([-398.53f, -220.51f], null),
            "Dakar" => ([454.20f, 175.12f], [451.26f, 1.30f, 175.47f]),
            "Edo" => ([-2075.92f, -243.67f], [-2075.53f, 1.30f, -246.69f]),
            "Faial" => ([551.01f, -225.01f], null),
            "Genoa" => ([4.64f, -378.22f], [3.16f, 1.52f, -381.81f]),
            "Hamburg" => ([-4.53f, -564.83f], [-9.80f, 2.13f, -562.40f]),
            "Hurricane" => ([1075.26f, -481.92f], null),
            "Istanbul" => ([-320.20f, -325.24f], [-317.17f, 1.73f, -328.90f]),
            "Jejudo" => ([-1854.42f, -180.86f], null),
            "Las Palmas" => ([419.89f, -74.03f], [416.89f, 1.30f, -70.79f]),
            "Lemnos" => ([-263.87f, -301.47f], null),
            "Lisbon" => ([330.46f, -264.71f], [326.28f, 1.43f, -265.83f]),
            "London" => ([154.14f, -549.48f], [158.61f, 1.95f, -549.29f]),
            "Luanda" => ([-50.34f, 588.46f], [-53.91f, 1.30f, 590.13f]),
            "Madagascar" => ([-618.31f, 633.60f], null),
            "Madeira" => ([466.21f, -155.76f], [466.74f, 1.30f, -151.23f]),
            "Magellan Supply Station" => ([-4413.35f, 1365.48f], [-4416.72f, 1.30f, 1363.65f]),
            "Malacca" => ([-1465.19f, 355.75f], [-1468.05f, 1.48f, 353.48f]),
            "Mallorca" => ([124.24f, -288.13f], null),
            "Mogadishu" => ([-653.33f, 258.88f], [-650.04f, 1.30f, 257.00f]),
            "Mozambique" => ([-494.37f, 635.66f], [-490.77f, 1.43f, 634.85f]),
            "Muscat" => ([-772.20f, 0.63f], [-772.63f, 1.27f, 3.80f]),
            "Nagasaki" => ([-1904.16f, -183.71f], [-1906.25f, 1.08f, -185.87f]),
            "Oslo" => ([-14.19f, -712.43f], [-14.34f, 1.46f, -716.43f]),
            "Quanzhou" => ([-1748.04f, -30.21f], [-1744.70f, 1.30f, -32.45f]),
            "Reykjavik" => ([482.96f, -831.57f], [479.24f, 1.25f, -830.00f]),
            "Salinas" => ([-4279.69f, 402.78f], [-4282.52f, 1.39f, 405.38f]),
            "San Diego" => ([-4448.00f, 828.65f], [-4450.89f, 1.30f, 828.61f]),
            "San Francisco" => ([-3613.63f, -192.52f], [-3617.41f, 1.74f, -194.21f]),
            "Santa Maria" => ([545.58f, -250.54f], null),
            "Sardinia" => ([5.29f, -309.00f], null),
            "Semarang" => ([-1664.70f, 509.52f], [-1668.10f, 1.30f, 512.69f]),
            "Seoul" => ([-1846.53f, -257.16f], [-1848.06f, 1.33f, -260.59f]),
            "Seville" => ([297.49f, -235.81f], [294.41f, 2.44f, -237.76f]),
            "Seward" => ([-3094.60f, -744.98f], [-3097.76f, 1.40f, -747.54f]),
            "Sicily" => ([-83.17f, -254.44f], null),
            "Sri Lanka" => ([-1128.59f, 283.50f], [-1132.23f, 1.67f, 282.15f]),
            "Stockholm" => ([-135.65f, -715.29f], [-132.93f, 1.30f, -716.97f]),
            "Suez" => ([-362.51f, -98.78f], [-360.31f, 1.32f, -101.88f]),
            "Taiwan" => ([-1751.50f, 22.40f], null),
            "Thassos" => ([-249.72f, -307.40f], null),
            "Tortue" => ([1355.80f, 67.36f], null),
            "Tourane" => ([-1565.43f, 122.26f], [-1563.79f, 1.31f, 125.60f]),
            "Tripoli" => ([-14.02f, -187.13f], [-14.24f, 1.78f, -183.09f]),
            "Venice" => ([-43.93f, -391.43f], [-38.78f, 2.03f, -391.72f]),
            "Zhigu" => ([-1724.74f, -272.68f], [-1721.46f, 1.30f, -275.12f]),
            _ => (null, null),
        };
        port.WorldMapRingPosition = placement.Ring;
        if (hasOffshore) port.WorldMapBeaconPosition = placement.Beacon;
    }

    // map2 stores world X/Z for the live chart. The older map ini stores icon positions, which can be displaced.
    private Dictionary<string, Vector3> ReadWorldChart(int ocean)
    {
        Dictionary<string, Vector3> result = new(StringComparer.OrdinalIgnoreCase);
        string file = $"ini/window/map2/{ocean}.ini";
        if (!Is070 || !_client.Exists(file)) return result;
        foreach (IniSection section in _client.Ini(file).Sections)
        {
            string? name = _client.Name(section.Get("name"));
            if (name != null && section.GetFloat("wx") is float x && section.GetFloat("wz") is float z)
                result.TryAdd(name, new Vector3(x, 0f, z));
        }
        return result;
    }

    private Vector3? WorldChartPort(Dictionary<string, Vector3> chart, string place)
    {
        foreach ((string name, Vector3 position) in chart)
        {
            string label = name.StartsWith("To ", StringComparison.OrdinalIgnoreCase) ? name[3..] : name;
            if (label == "Limons Island Offshore") label = "Lemnos";
            if (FindPlace(PlaceFromName(label)) == place) return position;
        }
        return null;
    }

    private Vector3 SeaArrival(SceneInfo offshore) => SeaExit(offshore).Inward;

    private static Vector3 SeaToward(SceneInfo scene, Vector3 from, float distance)
    {
        Vector2 delta = scene.MapCenter - new Vector2(from.X, from.Z);
        Vector2 step = delta.Length() < 1f ? new Vector2(distance, 0f) : Vector2.Normalize(delta) * MathF.Min(distance, delta.Length());
        return new Vector3(from.X + step.X, 0f, from.Z + step.Y);
    }

    private Vector2 OceanAnchor(SceneInfo ocean, string near)
    {
        if (near.Length > 0 && _oceanMarks.TryGetValue(near, out var anchor) && anchor.Ocean.Id == ocean.Id) return new Vector2(anchor.Mark.X, anchor.Mark.Z);
        Mark? mark = near.Length > 0 ? ocean.Marks.FirstOrDefault(m => Norm(m.Text) == Norm(near)) : null;
        return mark != null ? new Vector2(mark.X, mark.Z) : ocean.MapCenter;
    }

    private bool HasInbound(int scene, HashSet<(int, int)> handPairs)
        => scene == 1024002 || _links.Any(l => l.TargetScene == scene || l.Sail && l.Scene == scene) || handPairs.Any(p => p.Item2 == scene);

    private bool HasLink(int from, int to, HashSet<(int, int)> handPairs)
        => handPairs.Contains((from, to)) || _links.Any(l => l.Scene == from && l.TargetScene == to)
           || _links.Any(l => l.Sail && l.Scene == to && l.TargetScene == from);

    /// <summary>Scenes nobody walks into: the prologue instances (1900xxx, entered by the prologue script), the test copy of
    /// Algiers and the prison (the guards take murderers there; its "Prison Iron Door" only leads out).</summary>
    public static bool NoWalkIn(int scene) => scene >= 1900000 || scene == 1999001 || Curated.EnteredByServer.Contains(scene) || EnteredByServer070(scene);

    /// <summary>Offshore "Go ashore" without a map mark: distance from the berth toward the land, and its radius.</summary>
    private const float AshoreOffset = 30f;
    private const float AshoreRadius = 15f;

    /// <summary>Door model of invented land entrances (the model of the hand-made Athens church door).</summary>
    private const int FallbackDoorModel = 4000190;

    private void SynthesizeReverses(HashSet<(int, int)> handPairs)
    {
        foreach (LinkOut link in _links.ToList())
        {
            if (link.Sail || HasLink(link.TargetScene, link.Scene, handPairs)) continue;
            if (NoWalkIn(link.Scene)) continue;
            SceneInfo from = _scenes[link.TargetScene], to = _scenes[link.Scene];
            Vector3 arrival = new(link.TargetX, link.TargetY, link.TargetZ);
            bool sea = from.Kind is "ocean" or "offshore";
            Vector2 center = sea ? from.MapCenter : new Vector2(from.SpawnX, from.SpawnZ);
            Vector2 away = new Vector2(arrival.X, arrival.Z) - center;
            away = away.Length() < 0.5f ? new Vector2(1f, 0f) : Vector2.Normalize(away);
            float distance = sea ? 25f : 5f;
            Vector3 at = sea ? new Vector3(arrival.X + away.X * distance, 0f, arrival.Z + away.Y * distance)
                             : from.Ground(arrival.X + away.X * distance, arrival.Z + away.Y * distance, arrival.Y);
            at = FreeSpot(from, at, arrival, sea ? 12f : 4f);
            Vector3 back = to.Kind is "ocean" or "offshore" ? SeaToward(to, new Vector3(link.X, 0f, link.Z), link.Radius + 12f) : Toward(to, new Vector3(link.X, link.Y, link.Z), link.Radius + 1.5f);
            AddLink(from, at, sea ? 10f : 3f, false, to, back, "To " + to.Name, $"reverse of link {link.Id} (the client marks no exit back)");
        }
    }

    private SceneInfo? ParentOf(SceneInfo orphan)
    {
        if (orphan.Group == 1000) return _scenes.GetValueOrDefault(1000001);
        if (orphan.Id >= 1900000 || orphan.Id == 1999001 || EnteredByServer070(orphan.Id)) return _scenes.GetValueOrDefault(1024002);
        bool inside = orphan.Kind == "interior";
        return InPlace(orphan.Place).Where(s => s.Id != orphan.Id)
            .OrderBy(s => s.Kind switch { "suburb" => inside ? 1 : 0, "city" => inside ? 0 : 1, "dock" => 2, "island" => 3, _ => 4 }).FirstOrDefault();
    }
}
