using System.Globalization;
using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// Reborn pacing trims (data/game/research-070/reborn-pacing.json, docs/design/quest-gaps.md section 8, owner 2026-12-23): a
/// one-time quest pays at most a few levels of vocation EXP at its gate (the early Fleet Quests' EXP is cut, the merchant
/// city chains get the level gate that rule asks), and quest gear above the stat curve is brought to 1.10x it (DF trims
/// scale HP and SP with it). Runs after every other pass, so a rebuild keeps it.
/// </summary>
public sealed partial class Generator
{
    private sealed class PacingTable
    {
        public PacingRule QuestRule { get; set; } = new();
        public List<PacingExperience> QuestExperience { get; set; } = new();
        public PacingGates? MerchantGates { get; set; }
        public List<PacingGear> Gear { get; set; } = new();
        public List<PacingDrop> RetiredDrops { get; set; } = new();
    }

    private sealed class PacingDrop
    {
        public string Item { get; set; } = "";
        public string Why { get; set; } = "";
    }

    private sealed class PacingRule
    {
        public int LevelsPerQuest { get; set; } = 2;
        public int SharePercent { get; set; } = 74;
        public int FavouredSharePercent { get; set; } = 124;
        public List<string> FavouredSkills { get; set; } = new();
    }

    private sealed class PacingExperience
    {
        public List<int> Ids { get; set; } = new();
        public int Gate { get; set; }
        public string Why { get; set; } = "";
    }

    private sealed class PacingGates
    {
        public string Category { get; set; } = "Merchant";
        public string Why { get; set; } = "";
    }

    private sealed class PacingGear
    {
        public List<string> Keys { get; set; } = new();
        public Dictionary<string, int> Set { get; set; } = new();
        public bool Scale { get; set; }
        public string Why { get; set; } = "";
    }

    private const string PacingSource = "Reborn pacing (owner 2026-12-23): reborn-pacing.json";

    private void ApplyRebornPacing()
    {
        string path = Path.Combine(_gameFolder, "research-070", "reborn-pacing.json");
        if (!File.Exists(path)) return;
        var table = JsonSerializer.Deserialize<PacingTable>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        long[] toNext = VocationToNext();
        long Cap(int gate) => table.QuestRule.LevelsPerQuest * toNext[Math.Clamp(gate, 1, toNext.Length) - 1];
        long VocationWorth(QuestOut q)
        {
            long worth = 0;
            void Add(string? skill, long amount)
            {
                if (amount <= 0) return;
                if (skill is null or "" or "PROFESSION") worth += amount;
                else if (skill.StartsWith("SKILL_", StringComparison.Ordinal))
                    worth += amount * (table.QuestRule.FavouredSkills.Contains(skill) ? table.QuestRule.FavouredSharePercent : table.QuestRule.SharePercent) / 100;
            }
            Add(q.Skill, q.Experience);
            foreach (var r in q.SkillRewards ?? new()) Add(r.Key, r.Value);
            return worth;
        }
        int trimmed = 0, gated = 0, gear = 0;
        foreach (PacingExperience e in table.QuestExperience)
            foreach (int id in e.Ids)
            {
                if (_quests.FirstOrDefault(q => q.Id == id) is not { } q) { _notes.Add($"reborn pacing: no quest {id}"); continue; }
                long cap = Cap(Math.Max(e.Gate, q.MinLevel ?? 0));
                long worth = VocationWorth(q);
                if (worth <= cap) continue;
                // round down to thousands: the reward reads as a plain figure
                double factor = (double)cap / worth;
                long was = q.Experience;
                q.Experience = (int)(q.Experience * factor / 1000) * 1000;
                if (q.SkillRewards != null)
                    foreach (string k in q.SkillRewards.Keys.ToList()) q.SkillRewards[k] = (int)(q.SkillRewards[k] * factor / 1000) * 1000;
                q.Source += $"; {PacingSource}: EXP {was:N0} -> {q.Experience:N0} ({e.Why})";
                trimmed++;
            }
        if (table.MerchantGates is { } gates)
            foreach (QuestOut q in _quests.Where(q => q.Category == gates.Category && (q.MinLevel ?? 0) == 0 && q.Event is null or ""))
            {
                long worth = VocationWorth(q);
                if (worth <= 0) continue;
                int level = 1;
                while (level < toNext.Length && Cap(level) < worth) level++;
                if (level <= 1) continue;
                q.MinLevel = level;
                q.Source += $"; {PacingSource}: level gate {level} for {worth:N0} vocation-worth EXP ({gates.Why})";
                gated++;
            }
        foreach (PacingGear g in table.Gear)
            foreach (string key in g.Keys)
            {
                bool research = _researchProps.TryGetValue(key, out SortedDictionary<string, object>? rp);
                bool plain = _itemProps.TryGetValue(key, out Dictionary<string, object>? ip);
                if (!research && !plain) { _notes.Add($"reborn pacing: no item props for {key}"); continue; }
                int? Read(string prop) => research && rp!.TryGetValue(prop, out object? v) ? AsInt(v) : plain && ip!.TryGetValue(prop, out object? w) ? AsInt(w) : null;
                void Write(string prop, int value)
                {
                    if (research && rp!.ContainsKey(prop)) rp[prop] = value;
                    if (plain) ip![prop] = value;
                    else if (research) rp![prop] = value;
                }
                var changes = new List<string>();
                double factor = 1;
                foreach ((string prop, int value) in g.Set)
                {
                    int? old = Read(prop);
                    if (old is { } o && o > 0 && prop == "AddDF") factor = (double)value / o;
                    Write(prop, value);
                    changes.Add($"{prop} {old?.ToString(CultureInfo.InvariantCulture) ?? "-"} -> {value}");
                }
                if (g.Scale && factor < 1)
                    foreach (string prop in new[] { "AddMaxHP", "AddMaxSP" })
                        if (Read(prop) is { } old && old > 0)
                        {
                            int value = (int)Math.Round(old * factor);
                            Write(prop, value);
                            changes.Add($"{prop} {old} -> {value}");
                        }
                if (_goodsSources.TryGetValue(key, out string? source)) _goodsSources[key] = source + $"; {PacingSource}: {string.Join(", ", changes)} ({g.Why})";
                gear++;
            }
        int dropped = 0;
        foreach (PacingDrop d in table.RetiredDrops)
            foreach (QuestOut q in _quests.Where(q => q.Drops?.Any(x => x.Item == d.Item) == true))
            {
                q.Drops = q.Drops!.Where(x => x.Item != d.Item).ToList();
                if (q.Drops.Count == 0) q.Drops = null;
                q.Source += $"; {PacingSource}: {d.Item} drops no more ({d.Why})";
                dropped++;
            }
        _notes.Add($"reborn pacing: {dropped} quest drop(s) of retired tokens removed");
        _notes.Add($"reborn pacing: {trimmed} quest reward(s) trimmed, {gated} merchant step(s) gated, {gear} article(s) brought to the curve");
    }

    private static int? AsInt(object? value) => value switch
    {
        null => null,
        JsonElement e when e.ValueKind == JsonValueKind.Number => (int)e.GetDouble(),
        JsonElement => null,
        IConvertible c => Convert.ToInt32(c, CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>The vocation curve of data/game/rules.json (Vocation.ExperienceToNext, index 0 = level 1).</summary>
    private long[] VocationToNext()
    {
        using JsonDocument rules = JsonDocument.Parse(File.ReadAllText(Path.Combine(_gameFolder, "rules.json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return rules.RootElement.GetProperty("Vocation").GetProperty("ExperienceToNext").EnumerateArray().Select(e => e.GetInt64()).ToArray();
    }
}
