using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Turn-in lines per quest (data/game/research-070/quest-lines-070.json). About 1,250 quests ended on a generic Done line
/// ("Well done, captain.", "Good, honest work.", "Fine goods. The guild thanks you." ...); 0.70 has no NPC turn-in text for
/// them. Where the quest has its own 0.70 text (Tasks.ini Context/Summary or the task.ini journal line) the table gives a short
/// line written from it, and for the quest board's template offers ('I am in need of ... for "&lt;title&gt;"') an offer too.
/// Quests whose generic line fits are left alone: repeatable kill or collect tasks, bare objectives with no story
/// (Adventurer "Authenticate X."), quests with no 0.70 text. A line is used only while the quest's Done is still generic.
/// </summary>
public sealed partial class Generator
{
    private sealed class QuestLines070
    {
        public Dictionary<string, QuestLine070> Lines { get; set; } = new();
    }

    private sealed class QuestLine070
    {
        public string Done { get; set; } = "";
        public string? Offer { get; set; }
    }

    private static readonly HashSet<string> GenericDoneLines = new(StringComparer.Ordinal)
    {
        "Well done, captain.", "The Adventurer Alliance has verified your work.", "Good, honest work.", "Fine goods. The guild thanks you.",
        "So that is what goes on there. Good work.", "The sea lanes are safer now.", "The roads are safer now. Well fought.", "Well done.",
        "Just what we needed.",
    };

    internal static bool GenericDone(string? done)
        => done != null && (GenericDoneLines.Contains(done) || Regex.IsMatch(done, @"^The parcel from .+\? Thank you, captain\.$"));

    private static bool TemplateOffer(string? offer) => offer != null && offer.Contains("you will not go unrewarded", StringComparison.Ordinal);

    private void ApplyQuestLines070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "quest-lines-070.json");
        if (!File.Exists(path)) return;
        var table = JsonSerializer.Deserialize<QuestLines070>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        int before = _quests.Count(q => GenericDone(q.Done)), applied = 0, offers = 0, stale = 0;
        foreach ((string key, QuestLine070 line) in table.Lines)
        {
            if (!int.TryParse(key, out int id) || _quests.FirstOrDefault(q => q.Id == id) is not { } quest || !GenericDone(quest.Done) || line.Done.Length == 0) { stale++; continue; }
            quest.Done = line.Done.Trim();
            string what = "done line";
            if (line.Offer is { Length: > 0 } offer && TemplateOffer(quest.Offer)) { quest.Offer = offer.Trim(); offers++; what = "offer and done lines"; }
            quest.Source += $"; {what}: dialogue [written: from journal/description] (quest-lines-070.json)";
            applied++;
        }
        _notes.Add($"quest turn-in lines: {before} generic, {applied} written from the quest's own 0.70 text ({offers} template offers too), "
                   + $"{before - applied} kept (repeatable kill/collect, bare objective, or no 0.70 text); {stale} table lines unused");
    }
}
