using System.Text.Json;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.ContentGen;

/// <summary>
/// Fuller dungeons and suburbs (owner's decision 2026-12-26, after a player's report that the maze "used to be completely
/// full"): further groups of a scene's own ordinary monsters on its empty ground, and a longer respawn for all of its ordinary
/// monsters so that nobody earns faster. The numbers stand in data/game/monster-density.json (docs/content-sources.md "Spawn
/// counts"), the places come from <see cref="MonsterGroups"/>. Elites, bosses, treasure guardians, summoned adds and hand-made
/// monsters are not touched. Runs after everything else has its place, so nothing else moves.
/// </summary>
public sealed partial class Generator
{
    private const string DensityFile = "monster-density.json";

    private sealed class DensityScene : MonsterGroups.Plan
    {
        public int Scene { get; set; }
        /// <summary>The respawn of the scene's ordinary monsters is this many times as long.</summary>
        public float Respawn { get; set; } = 1f;
        /// <summary>Places with nothing on the map yet that must stay clear (planned camps).</summary>
        public List<float[]> KeepClear { get; set; } = new();
    }

    private void FillEmptyGround070()
    {
        if (!File.Exists(Path.Combine(_gameFolder, DensityFile))) return;
        var plans = ReadJson(DensityFile).GetProperty("Scenes").Deserialize<List<DensityScene>>()!;
        List<(int Scene, float X, float Z)> finds = _nodes.Select(n => (n.Scene, n.X, n.Z)).Concat(_discoveries.Select(d => (d.Scene, d.X, d.Z))).ToList();
        string treasures = Path.Combine(_output, "treasures.json");
        if (File.Exists(treasures))
            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(treasures)))
                foreach (JsonElement spot in document.RootElement.GetProperty("Spots").EnumerateArray())
                    finds.Add((spot.GetProperty("Scene").GetInt32(), spot.GetProperty("X").GetSingle(), spot.GetProperty("Z").GetSingle()));
        JsonElement seats = ReadJson("seats.json").GetProperty("Scenes");
        int nextId = _monsters.Max(m => m.Id) + 1, added = 0;
        foreach (DensityScene plan in plans)
        {
            if (GroundOf(plan.Scene) is not { } ground) { _notes.Add($"monster density: {plan.Scene} has no walk grid"); continue; }
            // the hand-made ones (all of Athens Suburb's) stand there too; their longer respawn is written in monsters.json itself
            List<MonsterOut> here = _monsters.Where(m => m.Scene == plan.Scene && m.SummonedBy == null)
                .Concat(_handMonsters.EnumerateArray().Where(m => m.GetProperty("Scene").GetInt32() == plan.Scene).Select(m => m.Deserialize<MonsterOut>()!)).ToList();
            HashSet<int> generated = _monsters.Select(m => m.Id).ToHashSet();
            bool Ordinary(MonsterOut m) => !Untouchable(m) && plan.Kinds.ContainsKey(m.Name);
            bool Slowed(MonsterOut m) => Ordinary(m) || _questMonsters.Contains(m.Id);
            Dictionary<string, MonsterOut> template = here.Where(Ordinary).GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.MinBy(m => m.Id)!);
            foreach (string kind in plan.Kinds.Keys.Where(k => !template.ContainsKey(k)).ToList())
            {
                _notes.Add($"monster density: no {kind} in {plan.Scene} to copy");
                plan.Kinds.Remove(kind);
            }
            foreach (MonsterOut monster in here.Where(m => generated.Contains(m.Id) && Slowed(m)))
            {
                if (plan.Respawn == 1f || monster.RespawnSeconds is not int seconds) continue;
                monster.RespawnSeconds = (int)MathF.Round(seconds * plan.Respawn);
                if (monster.RespawnMaxSeconds is int most) monster.RespawnMaxSeconds = (int)MathF.Round(most * plan.Respawn);
                AddSource(monster, $"; respawn x{plan.Respawn:0.##} ({seconds} to {monster.RespawnSeconds} s): more of them stand here [owner 2026-12-26]");
            }
            var gates = new List<(float X, float Z)>();
            foreach (var link in AllLinks())
            {
                if (link.Scene == plan.Scene) gates.Add((link.X, link.Z));
                if (link.TargetScene == plan.Scene) gates.Add((link.TargetX, link.TargetZ));
            }
            List<(float X, float Z)> people = _npcs.Where(n => n.Scene == plan.Scene).Select(n => (n.X, n.Z)).Concat(HandNpcs().Where(n => n.Scene == plan.Scene).Select(n => (n.X, n.Z))).ToList();
            List<(float X, float Z)> clear = finds.Where(f => f.Scene == plan.Scene).Select(f => (f.X, f.Z)).Concat(plan.KeepClear.Select(p => (p[0], p[1]))).ToList();
            if (seats.TryGetProperty(plan.Scene.ToString(), out JsonElement resting))
                foreach (JsonElement prop in resting.GetProperty("Props").EnumerateArray()) clear.Add((prop.GetProperty("X").GetSingle(), prop.GetProperty("Z").GetSingle()));
            List<MonsterGroups.Standing> standing = here.Select(m => new MonsterGroups.Standing(Ordinary(m) ? m.Name : "", m.X, m.Z)).ToList();
            List<MonsterGroups.Spot> spots = MonsterGroups.Fill(ground, plan, standing, gates, people, clear, kind => ClearanceOf(template[kind].Model));
            foreach (MonsterGroups.Spot spot in spots)
            {
                MonsterOut copy = CloneMonster(template[spot.Kind]);
                copy.Id = nextId++;
                (copy.X, copy.Y, copy.Z) = (R2(spot.X), R2(spot.Y), R2(spot.Z));
                copy.Source = $"copy of {template[spot.Kind].Id} for a further group on empty ground: our number and place [owner 2026-12-26, data/game/{DensityFile}]; its values: {copy.Source}";
                copy.Further = true;
                _monsters.Add(copy);
                added++;
            }
            int wanted = plan.Kinds.Sum(k => Math.Max(k.Value, standing.Count(s => s.Kind == k.Key))), now = standing.Count(s => s.Kind.Length > 0) + spots.Count;
            _notes.Add($"monster density: {plan.Scene} {_scenes[plan.Scene].Name}: {standing.Count(s => s.Kind.Length > 0)} -> {now} ordinary monsters, respawn x{plan.Respawn:0.##}{(now < wanted ? $" (planned {wanted}: no room)" : "")}");
        }
        Console.WriteLine($"Monster density: {added} further monsters in {plans.Count} scenes");
    }
}
