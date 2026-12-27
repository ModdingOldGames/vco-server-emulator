using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The people the companies' stories send a captain against, all our own: data/game/story-monsters.json, a kind and the spots where
/// it stands (docs/design/company-quests-facts.md, docs/values/world.csv). They are put in after every repair of placed content:
/// their spots are measured, and some lie in a town's bay. They start no fight, so one of them can be fought at a time.
/// </summary>
public static class StoryMonsters
{
    public const int First = 990_400;

    private sealed class Group
    {
        public int Scene { get; set; }
        public MonsterDefinition Kind { get; set; } = new();
        /// <summary>X, height, Z.</summary>
        public List<float[]> Spots { get; set; } = [];
    }

    public static int Install(EmulatorSettings settings, SceneFiles scenes, Dictionary<int, MonsterDefinition> monsters)
    {
        string path = Path.Combine(settings.Resolve(Path.Combine("data", "game")), "story-monsters.json");
        List<Group> groups;
        try
        {
            groups = File.Exists(path) ? JsonSerializer.Deserialize<List<Group>>(File.ReadAllText(path), EmulatorSettings.Json) ?? [] : [];
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            Log.Warn("Content", $"Could not read {path}: {exception.Message}");
            return 0;
        }
        int id = First, added = 0;
        foreach (Group group in groups)
            foreach (float[] spot in group.Spots)
            {
                int own = id++;
                if (!scenes.Exists(group.Scene)) continue;
                MonsterDefinition one = JsonSerializer.Deserialize<MonsterDefinition>(JsonSerializer.Serialize(group.Kind))!;
                (one.Id, one.Scene, one.X, one.Y, one.Z) = (own, group.Scene, spot[0], spot[1], spot[2]);
                if (monsters.TryAdd(own, one)) added++;
                else Log.Warn("Content", $"{group.Kind.Name}: number {own} is taken");
            }
        return added;
    }
}
