using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>A page of the achievements: its key, English name and the prop picture beside its rows.</summary>
public sealed class AchievementCategory
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Picture of the player's own client (TEXTURES/prop/&lt;n&gt;).</summary>
    public int Photo { get; set; }
    /// <summary>What to do is a question mark until it is done.</summary>
    public bool Hidden { get; set; }
}

public sealed class AchievementStep
{
    public long Goal { get; set; }
    /// <summary>About the vocation level at which one gets there; the pay hangs on it (AchievementRules).</summary>
    public int Level { get; set; }
    public bool Big { get; set; }
}

/// <summary>One line of the list with its steps.</summary>
public sealed class AchievementDefinition
{
    /// <summary>"sea.sunk": the category's key and the line's own. Saved with the captain, so it never changes.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>What to do; {0} is the goal.</summary>
    public string Text { get; set; } = "";
    /// <summary>The same for a goal of one, where the sentence is another one.</summary>
    public string One { get; set; } = "";
    /// <summary>The number that is counted (AchievementMeasures).</summary>
    public string Measure { get; set; } = "";
    /// <summary>What the number is ("grade", "rank", "level", "maneuverability") when it is the best so far and no count: the page then
    /// says "Best rank 2 of 3" and not "2 / 3". Empty for a count.</summary>
    public string Best { get; set; } = "";
    /// <summary>The list version that brought it: a captain credited for an older one is credited for this line once.</summary>
    public int Since { get; set; } = 1;
    public List<AchievementStep> Steps { get; set; } = [];

    [JsonIgnore] public string Category => Id[..Math.Max(0, Id.IndexOf('.'))];

    /// <summary>The key of a step in the save ("sea.sunk.3" for the third).</summary>
    public string StepId(int step) => Id + "." + (step + 1).ToString(CultureInfo.InvariantCulture);

    private static readonly string[] Numerals = ["I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X"];

    /// <summary>The name of a step in English: "Port of Call II", or the name alone for a line of one step.</summary>
    public string NameOf(int step) => Titled(Name, step);

    /// <summary>The same with the name in a captain's own language.</summary>
    public string Titled(string name, int step) => Steps.Count > 1 ? $"{name} {Numerals[Math.Min(step, Numerals.Length - 1)]}" : name;

    public string TextOf(AchievementStep step)
        => step.Goal == 1 && One.Length > 0 ? One : string.Format(CultureInfo.InvariantCulture, Text, step.Goal.ToString("N0", CultureInfo.InvariantCulture));
}

/// <summary>The list of achievements (data/game/achievements.json, docs/design/achievements.md).</summary>
public sealed class AchievementBook
{
    /// <summary>Raised with every new line of the list (its Since), so saves are credited for it once.</summary>
    public const int CurrentVersion = 1;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, AchievementBook> Loaded = [];

    public List<AchievementCategory> Categories { get; set; } = [];
    public List<AchievementDefinition> Achievements { get; set; } = [];

    [JsonIgnore] public int StepCount => Achievements.Sum(line => line.Steps.Count);

    public AchievementDefinition? Find(string id) => Achievements.FirstOrDefault(line => line.Id == id);

    public AchievementCategory? CategoryOf(AchievementDefinition line) => Categories.FirstOrDefault(category => category.Key == line.Category);

    public static AchievementBook For(EmulatorSettings settings)
    {
        string path = Path.GetFullPath(Path.Combine(settings.Root, "data", "game", "achievements.json"));
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out AchievementBook? book)) return book;
            try
            {
                if (File.Exists(path)) book = JsonSerializer.Deserialize<AchievementBook>(File.ReadAllText(path), EmulatorSettings.Json);
            }
            catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException)
            {
                Log.Warn("Achievements", $"Could not read {path}: {exception.Message}");
            }
            return Loaded[path] = book ?? new AchievementBook();
        }
    }

    /// <summary>The steps a captain has reached and not got yet, in the list's order.</summary>
    public IEnumerable<(AchievementDefinition Line, int Step)> Reached(CharacterRecord record, AchievementMeasures measures, Func<AchievementDefinition, bool>? of = null)
    {
        foreach (AchievementDefinition line in Achievements)
        {
            if (of != null && !of(line)) continue;
            int open = Enumerable.Range(0, line.Steps.Count).FirstOrDefault(step => !record.Achieved.ContainsKey(line.StepId(step)), -1);
            if (open < 0) continue;
            long have = measures.Of(record, line.Measure);
            for (int step = open; step < line.Steps.Count; step++)
                if (have >= line.Steps[step].Goal && !record.Achieved.ContainsKey(line.StepId(step))) yield return (line, step);
        }
    }

    /// <summary>
    /// Credits a record once for what it proves: the lines newer than its version. From a save without the system the counters
    /// start with what it proves at least (Seed). Returns the steps, their silver and their experience before any ceiling.
    /// </summary>
    public (int Steps, long Silver, long Experience) CreditOld(CharacterRecord record, AchievementMeasures measures, GameRules rules)
    {
        int from = record.AchievementsVersion;
        if (from >= CurrentVersion) return default;
        if (from == 0) measures.Seed(record);
        int steps = 0;
        long silver = 0, experience = 0;
        foreach ((AchievementDefinition line, int step) in Reached(record, measures, line => line.Since > from).ToList())
        {
            AchievementStep done = line.Steps[step];
            record.Achieved[line.StepId(step)] = new AchievedStep { Old = true };
            steps++;
            silver += rules.Achievements.SilverOf(done.Level, done.Big);
            experience += rules.Achievements.Experience(rules.Vocation, done.Level, done.Big);
        }
        record.AchievementsVersion = CurrentVersion;
        return (steps, silver, experience);
    }
}
