using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// Reborn rewrites of 0.70 quests whose objective the server does not have (data/game/research-070/quest-rewrites-reborn.json).
/// Reborn has no escort quests (owner decision 2026-12-21): Aden's "Escort Merchant Ships" (64402) sinks the raiders on the
/// Aden-Quanzhou lane instead, and the "Escort ..." parcel runs of the Ares Warrior Alliance are named for the delivery they
/// already were. Each entry sets the name, the objective when it changes, and the offer, journal and done lines, all
/// in our own words: the file is published, so no sentence of the original game may stand in it. Original keeps the 0.70 title
/// (cited in the quest's Source) and what the objective was. Runs after every other quest pass; rewards stay as the research
/// set them.
/// </summary>
public sealed partial class Generator
{
    private sealed class QuestRewriteTable
    {
        public List<QuestRewrite> Quests { get; set; } = new();
    }

    private sealed class QuestRewrite
    {
        public int Id { get; set; }
        public string Why { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Kind { get; set; }
        public List<string>? Targets { get; set; }
        public string? Offer { get; set; }
        public string? Journal { get; set; }
        public string? Done { get; set; }
        /// <summary>The closing page of a finished chain; ours takes the place of the client's own lines.</summary>
        public string? Ending { get; set; }
        /// <summary>0 makes a 0.70 daily quest one-time (owner 2026-12-23: the restored hunts are not a daily loop).</summary>
        public int? CooldownHours { get; set; }
        public string? Category { get; set; }
        public Dictionary<string, string>? Original { get; set; }
    }

    private void ApplyQuestRewrites070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "quest-rewrites-reborn.json");
        if (!File.Exists(path)) return;
        var table = JsonSerializer.Deserialize<QuestRewriteTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        int applied = 0;
        foreach (QuestRewrite r in table.Quests)
        {
            if (_quests.FirstOrDefault(q => q.Id == r.Id) is not { } q) { _notes.Add($"quest rewrites: no quest {r.Id}"); continue; }
            string was = $"'{q.Name}'";
            string objective = "";
            if (r.Kind == "Kill" && r.Targets is { Count: > 0 } targets)
            {
                List<(string Name, int Amount)> kills = ParseStoryAmounts(targets);
                foreach ((string name, _) in kills.Where(k => !KnownKillTarget(k.Name)))
                    _notes.Add($"quest rewrites: {r.Id} kill target '{name}' not in the generator's lists (checked by QuestCompletability)");
                objective = $"; objective (was {q.Kind} {q.TargetName} x{q.Count}): kill {string.Join(", ", kills.Select(k => $"{k.Amount} {k.Name}"))}";
                q.Kind = "Kill";
                q.Target = 0;
                q.TargetName = kills[0].Name;
                q.Targets = kills.Count > 1 ? kills.Select(k => new QuestItemOut { Name = k.Name, Amount = k.Amount }).ToList() : null;
                q.Count = kills.Sum(k => k.Amount);
                q.Item = null; q.Requires = null; q.GiveItems = null; q.Drops = null;
            }
            else if (r.Kind == "Board" && r.Targets is { Count: 1 } ship)
            {
                objective = $"; objective (was {q.Kind} {q.TargetName} x{q.Count}): board {ship[0]}";
                (q.Kind, q.Target, q.TargetName, q.Targets, q.Count) = ("Board", 0, ship[0], null, 1);
            }
            if (r.Name.Length > 0)
            {
                q.Name = r.Name;
                foreach (QuestOut step in _quests.Where(s => s.StepOf == q.Id)) step.Name = r.Name;
            }
            if (r.Offer is { Length: > 0 } offer) { q.Offer = offer; q.OfferKey = null; }
            if (r.Journal is { Length: > 0 } journal) { q.Journal = journal; q.JournalKey = null; }
            if (r.Done is { Length: > 0 } done) { q.Done = done; q.DoneKey = null; }
            if (r.Ending is { Length: > 0 } ending) { q.Ending = ending; q.EndingKey = null; }
            if (r.CooldownHours is { } hours) q.CooldownHours = hours > 0 ? hours : null;
            if (r.Category is { Length: > 0 } category) q.Category = category;
            string original = r.Original?.GetValueOrDefault("Title070") is { Length: > 0 } title ? $" (0.70 '{title}')" : "";
            string lines = string.Join(", ", new[] { ("offer", r.Offer), ("journal", r.Journal), ("done", r.Done), ("ending", r.Ending) }.Where(l => l.Item2 is { Length: > 0 }).Select(l => l.Item1));
            q.Source += $"; Reborn rewrite: {(q.Name != was.Trim('\'') ? $"renamed from {was}{original}, " : "")}{r.Why}{objective}"
                        + (lines.Length > 0 ? $"; {lines} [written]" : "") + " (quest-rewrites-reborn.json)";
            applied++;
        }
        _notes.Add($"quest rewrites (Reborn, no escort quests): {applied} of {table.Quests.Count} applied");
    }
}
