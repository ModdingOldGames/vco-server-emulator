using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>One colony style: the client's scene group (1701-1704) and its four development scenes.</summary>
public sealed class ColonyStyle
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Main development index of the style (Industry, Commerce, Collection, Military).</summary>
    public string Index { get; set; } = "";
    /// <summary>Scenes by development stage (x001 ruined isle, x002, x003, x004).</summary>
    public List<int> Scenes { get; set; } = [];
    public string Description { get; set; } = "";
}

public sealed class ColonySite
{
    public int Id { get; set; }
    public string Area { get; set; } = "";
    public string Name { get; set; } = "";
}

public sealed class ColonyLevel
{
    public int Level { get; set; }
    /// <summary>Guild funds (silver) paid into the colony fund before levelling up.</summary>
    public long Fund { get; set; }
    /// <summary>Cooling time after the previous level, minutes.</summary>
    public int CoolingMinutes { get; set; }
    /// <summary>Required main index / other indices before this level.</summary>
    public int MainIndex { get; set; }
    public int OtherIndex { get; set; }
    /// <summary>Materials delivered to the colony store: item key -&gt; amount.</summary>
    public Dictionary<string, int> Materials { get; set; } = [];
}

/// <summary>
/// Guild-built colonies (0.70 "City-Building System", IGG Apr 2008: quests 145-150, styles, 33 sites, levels 1-10 with
/// guild funds, materials, cooling times and development indices) — data/game/colonies.json with sources per number.
/// </summary>
public sealed class ColonyRules
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, ColonyRules> Loaded = [];

    public int GuildLevel { get; set; } = 5;
    /// <summary>Item that founds a colony (the Cornerstone of quest 150); empty = none.</summary>
    public string Cornerstone { get; set; } = "";
    /// <summary>Quest that grants the right (150 "The dawn of colony - colony time", title Discovery Captain); 0 = none.</summary>
    public int Quest { get; set; }
    /// <summary>Silver per development index point bought with "Colony develop" [server].</summary>
    public int SilverPerIndexPoint { get; set; } = 1000;
    /// <summary>Colony level reached in stage n (index in the list): level &gt;= value selects scene n.</summary>
    public List<int> StageLevels { get; set; } = [0, 1, 4, 7];
    public List<ColonyStyle> Styles { get; set; } = [];
    public List<ColonySite> Sites { get; set; } = [];
    public List<ColonyLevel> Levels { get; set; } = [];
    public string Source { get; set; } = "";

    public ColonyLevel? LevelRule(int level) => Levels.FirstOrDefault(rule => rule.Level == level);

    public int StageOf(int level)
    {
        int stage = 0;
        for (int i = 0; i < StageLevels.Count; i++)
            if (level >= StageLevels[i]) stage = i;
        return stage;
    }

    public static ColonyRules Load(EmulatorSettings settings, SceneFiles scenes)
    {
        string path = settings.Resolve("data\\game\\colonies.json");
        lock (Gate)
        {
            if (Loaded.TryGetValue(path + "|" + settings.ResourcePath, out ColonyRules? rules)) return rules;
            rules = new ColonyRules();
            try
            {
                if (File.Exists(path)) rules = JsonSerializer.Deserialize<ColonyRules>(File.ReadAllText(path), EmulatorSettings.Json) ?? new ColonyRules();
            }
            catch (Exception exception) when (exception is IOException or JsonException)
            {
                Log.Warn("Colonies", $"Could not read {path}: {exception.Message}");
            }
            rules.Styles = rules.Styles.Where(style => style.Scenes.Count > 0 && style.Scenes.All(scenes.Exists)).ToList();
            return Loaded[path + "|" + settings.ResourcePath] = rules;
        }
    }
}
