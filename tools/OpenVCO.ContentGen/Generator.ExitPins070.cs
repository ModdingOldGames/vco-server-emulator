using System.Numerics;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// Exits and arrivals at their 0.70 world pins (WORLD-04, players' report 2026-12-24). The town map (ini/window/map) marks only
/// part of a scene's exits; the world chart (ini/window/map2/&lt;scene&gt;.ini: name key, wx, wz) pins the others exactly. An
/// exit the town map does not mark used to be put at the middle of the scene, with the arrival beside it: the Pyramid of
/// Alexandria stood 1,680 m from the pyramid, and Beirut Suburb had four gates in one heap. This pass runs after every NPC and
/// monster is placed (they keep their places), before the markers are set on the ground:
/// <list type="number">
/// <item>a gate the town map and the world chart name differently leads where the chart says, when only that scene has an exit
/// back (Alexandria Suburb leads to the port, not to the city);</item>
/// <item>an exit without a town-map mark stands at its pin;</item>
/// <item>a town-map mark is a whole number read off a small picture: where it lies metres from its pin, the pin counts;</item>
/// <item>two exits of one room to the same place that overlap are one door;</item>
/// <item>who comes in through a gate stands beside the gate that leads back; who comes from the sea stands beside the Docker,
/// whose spot is also where the sail link starts [our rule: the client files hold no arrival points];</item>
/// <item>of several gates between two scenes each has its own gate back (Beijing by the pins' names, Algiers and Istanbul by
/// <see cref="Curated.GatePairs"/>).</item>
/// </list>
/// What still has neither mark nor pin must be named in <see cref="Curated.ExitsWithoutPlace"/>: a new one stops the generator.
/// </summary>
public sealed partial class Generator
{
    /// <summary>A pin this close to a town-map mark is the same gate.</summary>
    private const float SamePin = 5f;

    /// <summary>Further than this from the way back, an arrival is not "beside the gate".</summary>
    private const float ArrivalReach = 10f;

    /// <summary>Exits to the same scene closer than this overlap (two circles of 3 m).</summary>
    private const float SameDoor = 6f;

    /// <summary>A town-map mark closer to its pin than this stays (the marks are whole numbers).</summary>
    private const float MarkSlack = 3f;

    /// <summary>A pin further than this from a mark is another gate, unless the scene has only this one way there.</summary>
    private const float MarkReach = 15f;

    /// <summary>Metres from the Docker a traveller comes ashore.</summary>
    private const float DockerSide = 3.5f;

    /// <summary>Pins whose text names no scene.</summary>
    private static readonly Dictionary<string, int> ExitPinTargets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["IDName00006208"] = 1032021, // Enter Pyramid
        ["IDName00006209"] = 1032999, // Come Out of Pyramid
        ["IDName00006211"] = 1032021, // To Pyramid Passage
        ["IDName00006234"] = 1038002, // Return to Dakar
    };

    /// <summary>Beijing's South, West and East Gate: one name, pinned in the city and in the suburb.</summary>
    private static readonly HashSet<string> BeijingGates = new(StringComparer.OrdinalIgnoreCase) { "IDName00006264", "IDName00006265", "IDName00006266" };

    private readonly Dictionary<int, SpawnGround?> _exitGround = new();

    private void PlaceExitsAtWorldPins070()
    {
        if (!Is070) return;
        var pins = _scenes.Values.Where(s => IsLandScene(s.Id) && !NoWalkIn(s.Id)).ToDictionary(s => s.Id, ReadExitPins);
        FollowThePinnedGates(pins);
        MoveExitsToPins(pins);
        MoveMarksToPins(pins);
        AddPinnedGates(pins);
        MergeDoubleDoors(pins);
        ArriveBesideTheGate(pins);
        ArriveBesideTheDocker();
        DropInventedDoors();
        CheckExitsHaveAPlace();
    }

    private static bool FromTownMap(LinkOut link) => link.Evidence.StartsWith("map mark", StringComparison.Ordinal);

    private static bool Invented(LinkOut link) => link.Evidence.StartsWith("reverse of", StringComparison.Ordinal)
        || link.Evidence.StartsWith("curated", StringComparison.Ordinal) || link.Evidence.StartsWith("fallback", StringComparison.Ordinal)
        || link.Evidence.StartsWith("inferred", StringComparison.Ordinal);

    private static Vector2 At(LinkOut link) => new(link.X, link.Z);

    private List<(string Key, string Name, int Target, Vector2 At)> ReadExitPins(SceneInfo scene)
    {
        var pins = new List<(string, string, int, Vector2)>();
        string file = $"ini/window/map2/{scene.Id}.ini";
        if (!_client.Exists(file)) return pins;
        foreach (IniSection section in _client.Ini(file).Sections)
        {
            string key = (section.Get("name") ?? "").Trim();
            if (_client.Name(key) is not { } name || section.GetFloat("wx") is not float x || section.GetFloat("wz") is not float z) continue;
            string text = Norm(name);
            int? target = null;
            if (ExitPinTargets.TryGetValue(key, out int known)) target = known;
            else if (text is "sail off" or "to offshore")
                target = OffshoreOf(scene.Place)?.Id ?? _links.FirstOrDefault(l => l.Scene == scene.Id && l.TargetScene / 1000 == 1000)?.TargetScene;
            else if (BeijingGates.Contains(key)) target = scene.Id == 1058001 ? 1058999 : 1058001;
            else if (text.StartsWith("to ") || text.StartsWith("go to ")) target = ResolveExit(scene, new Mark { Key = key, Text = name });
            // a pin with the bare name of the place ("Cape Town Suburb", "Edo Dock"), where we know a way there
            else if (ResolveExit(scene, new Mark { Key = key, Text = "To " + name }) is int bare && _links.Any(l => l.Scene == scene.Id && l.TargetScene == bare && !l.Sail)) target = bare;
            if (target is int to && to != scene.Id && _scenes.ContainsKey(to)) pins.Add((key, name, to, new Vector2(x, z)));
        }
        return pins;
    }

    private void FollowThePinnedGates(Dictionary<int, List<(string Key, string Name, int Target, Vector2 At)>> pins)
    {
        foreach (LinkOut gate in _links.Where(l => FromTownMap(l) && !l.Sail && pins.ContainsKey(l.Scene)).ToList())
        {
            if (pins[gate.Scene].Where(p => Vector2.Distance(p.At, At(gate)) <= SamePin).Select(p => ((string Key, string Name, int Target, Vector2 At)?)p)
                    .OrderBy(p => Vector2.Distance(p!.Value.At, At(gate))).FirstOrDefault() is not { } pin || pin.Target == gate.TargetScene) continue;
            bool backFromPin = _links.Any(l => l.Scene == pin.Target && l.TargetScene == gate.Scene && FromTownMap(l));
            bool backFromMark = _links.Any(l => l.Scene == gate.TargetScene && l.TargetScene == gate.Scene && FromTownMap(l));
            if (!backFromPin || backFromMark)
            {
                _notes.Add($"gate {gate.Id} '{gate.Name}' ({gate.Scene} -> {gate.TargetScene}): the world chart says '{pin.Name}' ({pin.Target}); kept");
                continue;
            }
            int old = gate.TargetScene;
            // the ways we had made up because the two did not fit together
            _links.RemoveAll(l => l != gate && Invented(l) && (l.Scene == old && l.TargetScene == gate.Scene || l.Scene == gate.Scene && l.TargetScene == pin.Target));
            gate.Evidence = $"map mark '{gate.Name}' at the 0.70 world pin map2/{gate.Scene}.ini {pin.Key} '{pin.Name}', which names the target [high]: {pin.Target} has the exit back, {old} has none";
            gate.Name = pin.Name;
            gate.TargetScene = pin.Target;
            LinkOut back = _links.First(l => l.Scene == pin.Target && l.TargetScene == gate.Scene && FromTownMap(l));
            StandBeside(gate, _scenes[pin.Target], At(back), back.Radius);
            _notes.Add($"gate {gate.Id} of {gate.Scene} leads to {pin.Target} ('{pin.Name}'), not to {old}");
        }
    }

    private void MoveExitsToPins(Dictionary<int, List<(string Key, string Name, int Target, Vector2 At)>> pins)
    {
        int moved = 0;
        foreach (LinkOut link in _links.Where(l => Invented(l) && !l.Sail && string.IsNullOrEmpty(l.Instance) && pins.ContainsKey(l.Scene)))
        {
            // the pin nobody stands at yet
            var free = pins[link.Scene].Where(p => p.Target == link.TargetScene || p.Target / 1000 == 1000 && link.TargetScene / 1000 == 1000)
                .Where(p => !_links.Any(l => l != link && l.Scene == link.Scene && l.TargetScene == link.TargetScene && Vector2.Distance(At(l), p.At) <= SamePin * 2)).ToList();
            if (free.Count == 0) continue;
            var pin = free[0];
            SceneInfo scene = _scenes[link.Scene];
            Vector3 at = scene.Ground(pin.At.X, pin.At.Y, scene.SpawnY);
            string was = FormattableString.Invariant($"{link.X:0.##}, {link.Z:0.##}");
            (link.X, link.Y, link.Z) = (R2(at.X), R2(at.Y), R2(at.Z));
            link.Evidence = $"0.70 world pin map2/{link.Scene}.ini {pin.Key} '{pin.Name}' [high] (was at {was}: {link.Evidence})";
            moved++;
        }
        _notes.Add($"exits without a town-map mark: {moved} moved to their 0.70 world pin");
    }

    /// <summary>A town-map mark more than <see cref="MarkSlack"/> from the pin of the same exit gives way to it, where a person
    /// can stand there. Building marks stay: they are the door, the pin is the sign over it.</summary>
    private void MoveMarksToPins(Dictionary<int, List<(string Key, string Name, int Target, Vector2 At)>> pins)
    {
        int moved = 0;
        foreach (LinkOut link in _links.Where(l => FromTownMap(l) && !l.Sail && string.IsNullOrEmpty(l.Instance) && pins.ContainsKey(l.Scene)
                     && IsLandScene(l.TargetScene) && !l.Evidence.Contains("(building)", StringComparison.Ordinal)).ToList())
        {
            var gates = _links.Where(l => l.Scene == link.Scene && l.TargetScene == link.TargetScene && !l.Sail).ToList();
            var mine = pins[link.Scene].Where(p => p.Target == link.TargetScene
                && gates.All(g => g == link || Vector2.Distance(At(g), p.At) > Vector2.Distance(At(link), p.At))).ToList();
            if (mine.Count == 0) continue;
            Vector2 near = Curated.WideGates.TryGetValue((link.Scene, link.TargetScene), out Vector2 spot) ? spot : At(link);
            var pin = mine.OrderBy(p => Vector2.Distance(p.At, near)).First();
            float off = Vector2.Distance(pin.At, At(link));
            if (off <= MarkSlack || off > MarkReach && gates.Count > 1) continue;
            SceneInfo scene = _scenes[link.Scene];
            if (GroundOf(scene) is { } ground && ground.Nearest(pin.At.X, pin.At.Y, 0.5f, null, MarkerReach) is null)
            {
                _notes.Add(FormattableString.Invariant($"mark {link.Id} '{link.Name}' of {link.Scene} lies {off:0.#} m from its 0.70 pin ({pin.At.X}, {pin.At.Y}); no open ground there, kept"));
                continue;
            }
            Vector3 at = scene.Ground(pin.At.X, pin.At.Y, scene.SpawnY);
            string was = FormattableString.Invariant($"{link.X:0.##}, {link.Z:0.##}");
            (link.X, link.Y, link.Z) = (R2(at.X), R2(at.Y), R2(at.Z));
            link.Evidence += $"; at its 0.70 world pin map2/{link.Scene}.ini {pin.Key} '{pin.Name}' [high] (the mark: {was})";
            _notes.Add(FormattableString.Invariant($"mark {link.Id} '{link.Name}' of {link.Scene} moved {off:0.#} m to its 0.70 pin"));
            moved++;
        }
        _notes.Add($"town-map marks: {moved} moved to their 0.70 world pin");
    }

    /// <summary>Gates the world chart pins, the town map leaves out and people walk in through from the other side.</summary>
    private void AddPinnedGates(Dictionary<int, List<(string Key, string Name, int Target, Vector2 At)>> pins)
    {
        foreach ((int from, int to) in Curated.PinnedGates)
            foreach (var pin in pins[from].Where(p => p.Target == to
                         && !_links.Any(l => l.Scene == from && l.TargetScene == to && !l.Sail && Vector2.Distance(At(l), p.At) <= SamePin * 2)))
            {
                SceneInfo scene = _scenes[from], target = _scenes[to];
                AddLink(scene, scene.Ground(pin.At.X, pin.At.Y, scene.SpawnY), 3f, false, target, ArrivalIn(target, scene), pin.Name,
                    $"0.70 world pin map2/{from}.ini {pin.Key} '{pin.Name}' [high] (no town-map mark)");
            }
    }

    /// <summary>The gate back that belongs to this gate, where two scenes are joined by several.</summary>
    private LinkOut? PairedGate(LinkOut gate, List<LinkOut> back, Dictionary<int, List<(string Key, string Name, int Target, Vector2 At)>> pins)
    {
        if (back.Count < 2) return null;
        LinkOut nearest(Vector2 at) => back.OrderBy(l => Vector2.Distance(At(l), at)).First();
        foreach ((int a, Vector2 atA, int b, Vector2 atB) in Curated.GatePairs)
        {
            if (gate.Scene == a && gate.TargetScene == b && Vector2.Distance(At(gate), atA) <= SameDoor) return nearest(atB);
            if (gate.Scene == b && gate.TargetScene == a && Vector2.Distance(At(gate), atB) <= SameDoor) return nearest(atA);
        }
        if (!pins.TryGetValue(gate.Scene, out var here) || !pins.TryGetValue(gate.TargetScene, out var there)) return null;
        var sign = here.Where(p => p.Target == gate.TargetScene).OrderBy(p => Vector2.Distance(p.At, At(gate))).FirstOrDefault();
        var twin = there.Where(p => p.Target == gate.Scene && p.Key == sign.Key).ToList();
        return twin.Count == 1 ? nearest(twin[0].At) : null;
    }

    private void MergeDoubleDoors(Dictionary<int, List<(string Key, string Name, int Target, Vector2 At)>> pins)
    {
        foreach (var group in _links.Where(l => !l.Sail && l.Radius > 0f && string.IsNullOrEmpty(l.Instance) && pins.ContainsKey(l.Scene))
                     .GroupBy(l => (l.Scene, l.TargetScene)).Where(g => g.Count() > 1).ToList())
        {
            float off(LinkOut l) => pins[l.Scene].Where(p => p.Target == l.TargetScene).Select(p => Vector2.Distance(p.At, At(l))).DefaultIfEmpty(float.MaxValue).Min();
            var kept = new List<LinkOut>();
            foreach (LinkOut link in group.OrderBy(off).ThenBy(l => l.Id))
                if (kept.FirstOrDefault(k => Vector2.Distance(At(k), At(link)) < SameDoor) is { } same)
                {
                    _links.Remove(link);
                    _notes.Add($"exit {link.Id} '{link.Name}' of {link.Scene} is the same door as {same.Id}: dropped");
                }
                else kept.Add(link);
        }
    }

    private void ArriveBesideTheGate(Dictionary<int, List<(string Key, string Name, int Target, Vector2 At)>> pins)
    {
        foreach (LinkOut link in _links.Where(l => !l.Sail && string.IsNullOrEmpty(l.Instance) && IsLandScene(l.Scene) && IsLandScene(l.TargetScene) && !NoWalkIn(l.Scene)))
        {
            var ways = _links.Where(l => l.Scene == link.TargetScene && l.TargetScene == link.Scene && !l.Sail && string.IsNullOrEmpty(l.Instance))
                .OrderBy(l => Vector2.Distance(At(l), new Vector2(link.TargetX, link.TargetZ))).ToList();
            LinkOut? pair = PairedGate(link, ways, pins), back = pair ?? ways.FirstOrDefault();
            if (back == null) continue;
            float gap = Vector2.Distance(At(back), new Vector2(link.TargetX, link.TargetZ));
            // nobody comes in where no one can stand (Algiers Port, west gate), nor inside the circle of a gate that has moved to its pin
            bool stuck = GroundOf(_scenes[link.TargetScene]) is { } ground
                && (ground.Grid.NearestWalkable(link.TargetX, link.TargetZ, 2) is not { } open || Vector2.Distance(new(open.X, open.Z), new(link.TargetX, link.TargetZ)) > 2f);
            if (stuck) _notes.Add(FormattableString.Invariant($"arrival of {link.Id} in {link.TargetScene} at ({link.TargetX}, {link.TargetZ}) was off the walkable ground"));
            if (!stuck && gap <= ArrivalReach && (gap > back.Radius + 0.5f || !back.Evidence.Contains("at its 0.70 world pin", StringComparison.Ordinal))) continue;
            StandBeside(link, _scenes[link.TargetScene], At(back), back.Radius);
            link.Evidence += pair != null ? $"; arrival beside its own gate back {back.Id}" : $"; arrival beside the way back {back.Id} [our rule]";
        }
    }

    private void ArriveBesideTheDocker()
    {
        foreach (SceneInfo port in _scenes.Values.Where(s => IsLandScene(s.Id)).OrderBy(s => s.Id))
        {
            if (_npcs.FirstOrDefault(n => n.Scene == port.Id && n.Name == "Docker") is not { } docker)
            {
                // an island without a Docker: ashore beside its "Sail Off", where the files place one
                foreach (LinkOut landing in _links.Where(l => !l.Sail && l.TargetScene == port.Id && _scenes[l.Scene].Kind is "ocean" or "offshore"))
                    if (_links.FirstOrDefault(l => l.Scene == port.Id && l.TargetScene == landing.Scene && !Invented(l)) is { } off
                        && Vector2.Distance(At(off), new Vector2(landing.TargetX, landing.TargetZ)) > ArrivalReach)
                    {
                        StandBeside(landing, port, At(off), off.Radius);
                        landing.Evidence += $"; arrival beside the way back {off.Id} [our rule]";
                    }
                continue;
            }
            Vector2 at = new(docker.X, docker.Z);
            foreach (LinkOut sail in _links.Where(l => l.Sail && l.Scene == port.Id && Vector2.Distance(At(l), at) > 2f))
            {
                (sail.X, sail.Y, sail.Z) = (docker.X, docker.Y, docker.Z);
                sail.Evidence += "; at the Docker, where he stands now";
            }
            foreach (LinkOut ashore in _links.Where(l => !l.Sail && l.TargetScene == port.Id && _scenes[l.Scene].Kind is "ocean" or "offshore"))
            {
                float distance = Vector2.Distance(new Vector2(ashore.TargetX, ashore.TargetZ), at);
                if (distance is >= 1f and <= ArrivalReach && OnGround(port, ashore.TargetX, ashore.TargetZ)) continue;
                StandBeside(ashore, port, at, DockerSide - 1.5f);
                ashore.Evidence += "; arrival beside the Docker [our rule]";
            }
        }
    }

    /// <summary>Open ground within 2 m (true where the map gives no ground to check against). Reykjavik's landing stood beside the quay.</summary>
    private bool OnGround(SceneInfo scene, float x, float z)
        => GroundOf(scene) is not { } ground || ground.Grid.NearestWalkable(x, z, 2) is { } open && Vector2.Distance(new(open.X, open.Z), new(x, z)) <= 2f;

    private SpawnGround? GroundOf(SceneInfo scene)
    {
        if (_exitGround.TryGetValue(scene.Id, out SpawnGround? ground)) return ground;
        try { ground = SpawnGround.Build(_client.Resources.ResourceRoot, scene.Id, _links.Where(l => l.Scene == scene.Id && FromTownMap(l)).Select(l => (l.X, l.Z)).ToList(), camps: false); }
        catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException) { }
        return _exitGround[scene.Id] = ground;
    }

    /// <summary>Puts the arrival of a link on open ground beside a gate or a person: in sight of it, outside every exit circle
    /// of the scene and clear of the NPCs.</summary>
    private void StandBeside(LinkOut link, SceneInfo scene, Vector2 gate, float radius)
    {
        SpawnGround? ground = GroundOf(scene);
        Vector2 toward = new Vector2(scene.SpawnX, scene.SpawnZ) - gate;
        toward = toward.Length() < 0.5f ? Vector2.UnitX : Vector2.Normalize(toward);
        bool Clear(Vector2 p) => _links.Where(l => l.Scene == scene.Id && !l.Sail && l.Radius > 0f).All(l => Vector2.Distance(At(l), p) >= l.Radius + 1f)
            && _npcs.Where(n => n.Scene == scene.Id).All(n => Vector2.Distance(new(n.X, n.Z), p) >= 1.5f);
        if (ground != null)
        {
            // the gate itself may lie in a doorway: look from the open ground nearest to it
            (float X, float Z) from = ground.Grid.NearestWalkable(gate.X, gate.Y, 12) ?? (gate.X, gate.Y);
            for (float step = radius + 1.5f; step <= radius + 7f; step += 0.5f)
                foreach (int turn in new[] { 0, 30, -30, 60, -60, 90, -90, 120, -120, 150, -150, 180 })
                {
                    Vector2 p = gate + Vector2.Transform(toward, Matrix3x2.CreateRotation(turn * MathF.PI / 180f)) * step;
                    if (!Clear(p) || ground.FloorAt(p.X, p.Y) is not { } floor || ground.Check(p.X, p.Y, floor, 0.5f) != SpawnGround.Fault.None
                        || !ground.Grid.LineOfSight(from.X, from.Z, p.X, p.Y)) continue;
                    (link.TargetX, link.TargetY, link.TargetZ) = (R2(p.X), R2(floor), R2(p.Y));
                    return;
                }
            _notes.Add($"arrival of {link.Id} '{link.Name}' in {scene.Id}: no open ground beside ({gate.X}, {gate.Y})");
        }
        Vector3 at = Toward(scene, scene.Ground(gate.X, gate.Y, scene.SpawnY), radius + 1.5f);
        (link.TargetX, link.TargetY, link.TargetZ) = (R2(at.X), R2(at.Y), R2(at.Z));
    }

    /// <summary>
    /// No door is invented any more [player report 2027-01-01]: a map the client marks no entrance to is reported in the notes, unless
    /// Curated.OurEntrances names it. Four of them have no model in any client, 1.21 and BBO included (Barcelona 1016008 and 1016013,
    /// Genoa 1018009, the Pyramid's 1032020): their doors ended on bare sea. Two were never meant to be entered: the harbour of the
    /// login (1001000) and a copy of a coast in the Beijing group (1058022). Taken out only here, so every other link keeps its number.
    /// </summary>
    private void DropInventedDoors()
    {
        bool Shut(int scene) => _noEntrance.Contains(scene) || _scenes.TryGetValue(scene, out SceneInfo? s) && s.Kind == "instance" && !s.WalkPatch;
        foreach (LinkOut link in _links.Where(l => Shut(l.Scene) || Shut(l.TargetScene)).ToList())
        {
            _links.Remove(link);
            if (Shut(link.TargetScene)) _notes.Add($"no entrance: {link.TargetScene} {_scenes[link.TargetScene].Name}, no door made in {link.Scene}");
        }
    }

    private void CheckExitsHaveAPlace()
    {
        var guessed = _links.Where(l => IsLandScene(l.Scene) && !NoWalkIn(l.Scene) && !l.Sail && string.IsNullOrEmpty(l.Instance) && Invented(l))
            .Select(l => (l.Scene, l.TargetScene, l.Name)).ToList();
        // ways ashore that still end at the middle of the map
        guessed.AddRange(_links.Where(l => !l.Sail && IsLandScene(l.TargetScene) && _scenes[l.Scene].Kind is "ocean" or "offshore"
            && l.TargetX == R2(_scenes[l.TargetScene].SpawnX) && l.TargetZ == R2(_scenes[l.TargetScene].SpawnZ)).Select(l => (l.Scene, l.TargetScene, l.Name)));
        foreach ((int scene, int target, string name) in guessed) _notes.Add($"exit without a 0.70 place: {scene} -> {target} '{name}'");
        var unknown = guessed.Where(g => !Curated.ExitsWithoutPlace.Contains((g.Scene, g.TargetScene))).Select(g => $"        ({g.Scene}, {g.TargetScene}), // {g.Name}").ToList();
        if (unknown.Count > 0)
            throw new FormatException("exits with neither a 0.70 mark nor a pin; place them, or name them in Curated.ExitsWithoutPlace:\n" + string.Join('\n', unknown));
    }
}
