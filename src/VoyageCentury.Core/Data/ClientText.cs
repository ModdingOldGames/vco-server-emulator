using System.Text;
using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Dialogue and journal text read at run time from the user's client install (nothing is copied into the repository):
/// resource/ini/window/NpcMenuStr.ini ([NpcTxtNNNNNNNN] fmt=...), task.ini (id=text) and newplayertask.ini ([n] text=...).
/// The English files use byte 0x03 for spaces. Keys: "NpcTxt00000015", "task:1104", "tutorial:3"; '|' joins several.
/// </summary>
public sealed class ClientText
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, ClientText> Loaded = [];

    private readonly Dictionary<string, string> _npc = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, string> _task = [];
    private readonly Dictionary<int, string> _tutorial = [];
    private readonly Dictionary<int, string> _guideStories = [];
    private readonly Dictionary<int, int> _guideGroupOfTask = [];
    private readonly Dictionary<int, string> _guideGroupName = [];
    private readonly Dictionary<int, List<int>> _guideTasks = [];

    public static ClientText For(string resourcePath)
    {
        lock (Gate)
        {
            if (Loaded.TryGetValue(resourcePath, out ClientText? text)) return text;
            return Loaded[resourcePath] = new ClientText(resourcePath);
        }
    }

    private ClientText(string resourcePath)
    {
        string folder = Path.Combine(resourcePath, "ini", "window");
        foreach ((string section, string key, string value) in Read(Path.Combine(folder, "NpcMenuStr.ini")))
            if (key.Equals("fmt", StringComparison.OrdinalIgnoreCase)) _npc[section] = value;
        foreach ((string section, string key, string value) in Read(Path.Combine(folder, "task.ini")))
            if (section.Length == 0 && int.TryParse(key, out int id)) _task[id] = TextFixes.Title(id) ?? value;
        foreach ((string section, string key, string value) in Read(Path.Combine(folder, "newplayertask.ini")))
            if (key.Equals("text", StringComparison.OrdinalIgnoreCase) && int.TryParse(section, out int step)) _tutorial[step] = value;
        // 0.70 Quest Guide (DlgTaskNavigation) [RE]: [NewTask-<group>] name=..., [NewTask-<group>-<task>] name=... (+ -T/-N/-B texts).
        string guide = Path.Combine(resourcePath, "UI", "lang", "china", "mapped", "NewTask.idres");
        foreach ((string section, string key, string value) in Read(guide, keepEmptyValues: true))
        {
            string[] parts = section.Split('-');
            if (parts.Length < 2 || parts[0] != "NewTask" || !int.TryParse(parts[1], out int group) || group <= 0) continue;
            if (parts.Length == 2)
            {
                if (key.Equals("name", StringComparison.OrdinalIgnoreCase)) _guideGroupName.TryAdd(group, value);
                continue;
            }
            if (parts.Length == 4 && parts[3] == "T" && key.Equals("name", StringComparison.OrdinalIgnoreCase)
                && value.Length > 0 && int.TryParse(parts[2], out int storyId))
                _guideStories[storyId] = value;
            if (parts.Length != 3 || !int.TryParse(parts[2], out int task) || !_guideGroupOfTask.TryAdd(task, group)) continue;
            if (!_guideTasks.TryGetValue(group, out List<int>? tasks)) _guideTasks[group] = tasks = [];
            tasks.Add(task);
        }
        if (_npc.Count + _task.Count > 0) Log.Info("Content", $"client text: {_npc.Count} NPC lines, {_task.Count} task lines, {_tutorial.Count} tutorial steps");
    }

    // Older catalogues lost the link delimiters in some translated quest offers.
    // Read the original caption for those entries instead of guessing where a name ends.
    public string Offer(QuestDefinition quest)
        => quest.Offer.Contains("AskGo", StringComparison.OrdinalIgnoreCase)
            ? _guideStories.GetValueOrDefault(quest.Id, quest.Name) : quest.Offer;

    public bool Has(string key) => Lookup(key) != null;

    public string? TaskTitle(int id) => _task.GetValueOrDefault(id);

    /// <summary>The Quest Guide group (NewTask.idres [NewTask-g-id]) of a task; 0 = the guide does not know it.</summary>
    public int GuideGroup(int task) => _guideGroupOfTask.GetValueOrDefault(task);

    /// <summary>The group's title ([NewTask-g] name, 0x03 read as spaces); "" when unknown or not plain text.</summary>
    public string GuideGroupName(int group) => _guideGroupName.GetValueOrDefault(group, "");

    /// <summary>The group's tasks in file order (the order the guide's text lists them).</summary>
    public IReadOnlyList<int> GuideTasks(int group) => _guideTasks.TryGetValue(group, out List<int>? tasks) ? tasks : [];

    public int GuideTaskCount => _guideGroupOfTask.Count;

    /// <summary>The text of one or more keys ('|'-joined), with ${0:temp_s} replaced by the player's name; null when any key is unknown.</summary>
    /// <param name="lookup">Another table for the keys (a session's language, docs/i18n.md); null = the English install.</param>
    public string? Resolve(string keys, string playerName = "", string cityName = "", Func<string, string?>? lookup = null)
    {
        if (string.IsNullOrWhiteSpace(keys)) return null;
        var parts = new List<string>();
        foreach (string key in keys.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string? text = lookup != null ? lookup(key) : Lookup(key);
            if (text == null) return null;
            parts.Add(text);
        }
        string joined = JournalMarkup.Plain(string.Join(" ", parts));
        joined = Regex.Replace(joined, @"\$\{\d+:(\w+)\}", match => match.Groups[1].Value switch
        {
            "temp_s" or "temp_s1" => playerName,
            "CityName" => cityName,
            _ => "",
        });
        return joined.Trim();
    }

    /// <summary>Every text read from the install by its key (NpcTxt..., task:N, tutorial:N): the English of the
    /// translation tables' client texts (Localization/Localizer).</summary>
    public IEnumerable<KeyValuePair<string, string>> Entries
        => _npc.Concat(_task.Select(t => KeyValuePair.Create("task:" + t.Key, t.Value)))
            .Concat(_tutorial.Select(t => KeyValuePair.Create("tutorial:" + t.Key, t.Value)))
            .Concat(_guideStories.Select(t => KeyValuePair.Create("story:" + t.Key, t.Value)));

    private string? Lookup(string key)
    {
        if (key.StartsWith("task:", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(key[5..], out int id) ? _task.GetValueOrDefault(id) : null;
        if (key.StartsWith("tutorial:", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(key[9..], out int step) ? _tutorial.GetValueOrDefault(step) : null;
        return _npc.GetValueOrDefault(key);
    }

    private static IEnumerable<(string Section, string Key, string Value)> Read(string path, bool keepEmptyValues = false)
    {
        if (!File.Exists(path)) yield break;
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            yield break;
        }
        for (int i = 0; i < bytes.Length; i++)
            if (bytes[i] == 3) bytes[i] = (byte)' ';
        string section = "";
        foreach (string raw in Encoding.Latin1.GetString(bytes).Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == ';' || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line[0] == '[' && line.EndsWith(']'))
            {
                section = line[1..^1].Trim();
                if (keepEmptyValues) yield return (section, "", "");
                continue;
            }
            int equals = line.IndexOf('=');
            if (equals <= 0) continue;
            string value = line[(equals + 1)..].Trim();
            // a GBK multiplication sign cut to its first byte ("Diamonds\xD7365", the list of 74303): no Chinese text
            for (int cut = value.IndexOf('\u00D7'); cut >= 0; cut = value.IndexOf('\u00D7', cut + 1))
                if (cut + 1 < value.Length && char.IsAsciiDigit(value[cut + 1])) value = value[..cut] + " x " + value[(cut + 1)..];
            if (value.Any(c => c > 0x7e))
            {
                if (keepEmptyValues) yield return (section, line[..equals].Trim(), "");
                continue;
            }
            yield return (section, line[..equals].Trim(), TextFixes.Apply(value));
        }
    }
}
