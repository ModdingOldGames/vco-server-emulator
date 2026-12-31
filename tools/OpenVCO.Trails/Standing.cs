using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Formats;
using OpenVCO.Formats.Navigation;

/// <summary>Whether the Waymasters stand on open ground that one can walk to, and the nearest place where they would
/// ("stand &lt;server folder&gt; [city ...]"). The rules are those of the tests of the towns' people.</summary>
static class Standing
{
    public static int Run(ResourceLocator game, string root, List<string> cities)
    {
        string data = Path.Combine(root, "data", "game");
        WorldAtlas atlas = WorldAtlas.Load(data);
        var people = new List<(int Scene, string Name, float X, float Z)>();
        using (JsonDocument npcs = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "generated", "npcs.json"))))
            foreach (JsonElement n in All(npcs.RootElement))
                people.Add((n.GetProperty("Scene").GetInt32(), n.GetProperty("Name").GetString() ?? "", n.GetProperty("X").GetSingle(), n.GetProperty("Z").GetSingle()));
        // benches, crates and beggars of the towns (seats.json, devout.json), by scene: a Waymaster keeps off them too
        var taken = new List<(int Scene, float X, float Z)>();
        foreach (string f in new[] { "seats.json", "devout.json" }.Select(n => Path.Combine(data, n)).Where(File.Exists))
        {
            using JsonDocument d = JsonDocument.Parse(File.ReadAllText(f));
            Take(d.RootElement, 0);
        }
        void Take(JsonElement e, int scene)
        {
            if (e.ValueKind == JsonValueKind.Array) foreach (JsonElement x in e.EnumerateArray()) Take(x, scene);
            if (e.ValueKind != JsonValueKind.Object) return;
            if (scene > 0 && e.TryGetProperty("X", out JsonElement x1) && e.TryGetProperty("Z", out JsonElement z1)) taken.Add((scene, x1.GetSingle(), z1.GetSingle()));
            foreach (JsonProperty p in e.EnumerateObject()) Take(p.Value, int.TryParse(p.Name, out int own) && own > 1000000 ? own : scene);
        }
        int bad = 0;
        foreach (string f in Directory.GetFiles(Path.Combine(data, "overland"), "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            string city = Path.GetFileNameWithoutExtension(f);
            if (cities.Count > 0 && !cities.Contains(city)) continue;
            using JsonDocument d = JsonDocument.Parse(File.ReadAllText(f));
            if (d.RootElement.ValueKind != JsonValueKind.Object || !d.RootElement.TryGetProperty("Waymaster", out JsonElement w) || !w.TryGetProperty("Scene", out JsonElement s)) continue;
            int scene = s.GetInt32(), facing = w.TryGetProperty("Facing", out JsonElement fa) ? fa.GetInt32() : 0;
            float x = w.GetProperty("X").GetSingle(), y = w.GetProperty("Y").GetSingle(), z = w.GetProperty("Z").GetSingle();
            StandingGround? ground = StandingGround.Get(game.ResourceRoot, scene);
            if (ground == null) { Console.WriteLine($"{city}: {scene} has no walk grid"); continue; }
            List<(float X, float Z)> starts = [.. atlas.Links.Where(l => l.TargetScene == scene).Select(l => (l.TargetX, l.TargetZ))];
            if (atlas.Scenes.TryGetValue(scene, out AtlasScene? at)) starts.Add((at.SpawnX, at.SpawnZ));
            var open = starts.Select(p => ground.Grid.NearestWalkable(p.X, p.Z, 40)).Where(p => p != null).Select(p => p!.Value).Distinct().ToList();
            float Left(float px, float pz)
            {
                float best = float.MaxValue;
                foreach (var start in open)
                {
                    var path = ground.Grid.FindPath(start.X, start.Z, px, pz);
                    if (path == null) continue;
                    var end = path.Count > 0 ? path[^1] : start;
                    best = MathF.Min(best, MathF.Sqrt((end.X - px) * (end.X - px) + (end.Z - pz) * (end.Z - pz)));
                }
                return best;
            }
            float floor = ground.FloorAt(x, z) ?? float.NaN, ahead = ground.ClearAhead(x, z, Math.Max(0, facing), y), left = Left(x, z);
            StandingGround.Fault fault = ground.Check(x, z, y);
            bool Free(float px, float pz) => taken.All(p => p.Scene != scene || (p.X - px) * (p.X - px) + (p.Z - pz) * (p.Z - pz) > 7);
            bool good = Free(x, z) && fault == StandingGround.Fault.None && MathF.Abs(floor - y) <= 0.3f && ahead >= 3 && left < 0.5f;
            Console.WriteLine($"{city} {scene}: {x:0.##} {y:0.##} {z:0.##} facing {facing}: {(good ? "good" : $"fault {fault}, ground {floor:0.00}, clear ahead {ahead:0.0}, walk ends {left:0.0} m away{(Free(x, z) ? "" : ", a bench or beggar beside")}")}");
            if (good) continue;
            bad++;
            var near = ground.Nearest(x, z, (px, pz) => !float.IsNaN(ground.FloorAt(px, pz) ?? float.NaN) && MathF.Abs(ground.FloorAt(px, pz)!.Value - (float.IsNaN(floor) || MathF.Abs(floor - y) > 5 ? ground.FloorAt(px, pz)!.Value : y)) < 3
                && Free(px, pz) && people.All(p => p.Scene != scene || (p.X - px) * (p.X - px) + (p.Z - pz) * (p.Z - pz) > 9) && ground.ClearAhead(px, pz, ground.OpenFacing(px, pz)) >= 4 && Left(px, pz) < 0.4f, 40);
            if (near is { } to) Console.WriteLine($"   better: X {to.X:0.##} Y {ground.FloorAt(to.X, to.Z):0.00} Z {to.Z:0.##} facing {ground.OpenFacing(to.X, to.Z)}; as now facing {facing}: {ground.ClearAhead(to.X, to.Z, facing):0.0} m clear");
        }
        return bad == 0 ? 0 : 1;
    }

    static IEnumerable<JsonElement> All(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Array) { foreach (JsonElement x in e.EnumerateArray()) foreach (JsonElement n in All(x)) yield return n; }
        else if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("Scene", out JsonElement s) && s.ValueKind == JsonValueKind.Number && e.TryGetProperty("X", out _) && e.TryGetProperty("Name", out _)) yield return e;
        else if (e.ValueKind == JsonValueKind.Object) foreach (JsonProperty p in e.EnumerateObject()) foreach (JsonElement n in All(p.Value)) yield return n;
    }
}
