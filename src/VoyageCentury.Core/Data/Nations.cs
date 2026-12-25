using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Amity per nation (docs/titles-reputation.md): 0.70 keeps one value per country (the Society tab's "Amity with other
/// countries"). Titles are checked against the amity with the court's nation, trade discounts against the port's nation,
/// and every source credits a named nation: quest rewards (quest-amity.json, else the giver's port), sea traffic, prison.
/// </summary>
public static class Nations
{
    /// <summary>Version of the per-nation amity in a record: 1 = starting amity given and the old single amity moved.</summary>
    public const int Version = 1;

    /// <summary>The nation of a scene: its market port's nation (seacombat.json Traffic.Nations), else Nobility.GroupNations.</summary>
    public static string OfScene(GameplayData gameplay, SeaTrafficRules traffic, NobilityRules rules, int scene)
    {
        int group = scene / 1000;
        MarketPort? port = gameplay.Ports.FirstOrDefault(p => p.Groups.Contains(group));
        if (port != null && traffic.Nations.TryGetValue(port.Place, out string? nation)) return nation;
        return rules.GroupNations.TryGetValue(group, out string? other) ? other : "";
    }

    public static int Of(CharacterRecord record, string nation)
        => nation.Length > 0 && record.NationAmity.TryGetValue(nation, out int value) ? value : 0;

    public static void Add(CharacterRecord record, string nation, int delta)
    {
        if (nation.Length == 0 || delta == 0) return;
        record.NationAmity[nation] = Of(record, nation) + delta;
    }

    /// <summary>
    /// Once per record: the starting amity (Nobility.StartingAmity) on top of what the record already has, and the old single
    /// amity's part that no nation holds yet (quest amity before this change also went to the giver's nation) to the home
    /// nation. The old value stays in <see cref="CharacterRecord.Amity"/>. True when the record changed.
    /// </summary>
    public static bool EnsureStart(CharacterRecord record, NobilityRules rules)
    {
        if (record.AmityVersion >= Version) return false;
        int held = record.NationAmity.Values.Where(value => value > 0).Sum();
        int leftover = Math.Max(0, record.Amity - held);
        foreach ((string nation, int start) in rules.StartingAmity) Add(record, nation, start);
        Add(record, rules.HomeNation, leftover);
        record.AmityVersion = Version;
        return true;
    }

    /// <summary>
    /// The noble titles of the ranks a record has already risen to: a rank none of whose titles is in the list (records from
    /// before the titles were kept) gets the home nation's title, free of charge. A title the record holds from any court
    /// counts, so nobody gets a second one for the same rank. True when the record changed.
    /// </summary>
    public static bool EnsureTitles(CharacterRecord record, NobilityRules rules)
    {
        bool changed = false;
        for (int rank = 1; rank <= Math.Min(record.Rank, rules.MaxRank); rank++)
        {
            if (rules.TitlesOfRank(rank).Any(record.Titles.Contains)) continue;
            record.Titles.Add(rules.Title(rank, rules.Ladder(rules.HomeNation)));
            changed = true;
        }
        return changed;
    }
}

/// <summary>
/// data/game/quest-amity.json: the nations a quest's reward raises or lowers amity with (IGG 2009 quest guide, matched by
/// id and name). A quest not listed credits its own Amity to the nation of its giver's port.
/// </summary>
public sealed class QuestAmityTable
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, QuestAmityTable> Loaded = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<int, QuestAmityEntry> Quests { get; set; } = [];

    public static QuestAmityTable For(EmulatorSettings settings)
    {
        string path = settings.Resolve("data\\game\\quest-amity.json");
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out QuestAmityTable? table)) return table;
            table = File.Exists(path) ? JsonSerializer.Deserialize<QuestAmityTable>(File.ReadAllText(path), EmulatorSettings.Json) ?? new() : new();
            return Loaded[path] = table;
        }
    }

    /// <summary>The amity a quest's reward gives, nation by nation (giverNation: the nation of the giver's port).</summary>
    public IReadOnlyList<(string Nation, int Amount)> Credits(QuestDefinition quest, string giverNation)
    {
        if (Quests.TryGetValue(quest.Id, out QuestAmityEntry? entry) && entry.Nations.Count > 0)
            return entry.Nations.Where(pair => pair.Value != 0).Select(pair => (pair.Key, pair.Value)).ToList();
        return quest.Amity > 0 && giverNation.Length > 0 ? [(giverNation, quest.Amity)] : [];
    }
}

public sealed class QuestAmityEntry
{
    public string Quest { get; set; } = "";
    public Dictionary<string, int> Nations { get; set; } = [];
    public string Source { get; set; } = "";
}
