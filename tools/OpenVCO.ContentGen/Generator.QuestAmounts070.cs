using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>Smaller amounts for the tasks that took many hours (data/game/research-070/quest-amounts-reborn.json). Runs after every
/// other quest pass.</summary>
public sealed partial class Generator
{
    private sealed class QuestAmounts
    {
        public int Id { get; set; }
        public Dictionary<string, int> Items { get; set; } = new();
        /// <summary>Rewards: one of the articles, not all.</summary>
        public bool Choice { get; set; }
        /// <summary>Rewards: an effect of one hour (buffs.json).</summary>
        public string? Buff { get; set; }
        public Dictionary<string, string>? Numbers { get; set; }
        public string Offer { get; set; } = "";
        public string Done { get; set; } = "";
    }

    private void ApplyQuestAmounts070()
    {
        const string file = "quest-amounts-reborn.json";
        if (!File.Exists(Path.Combine(_gameFolder, "research-070", file))) return;
        foreach (QuestAmounts a in ReadJson(Path.Combine("research-070", file)).GetProperty("Amounts").Deserialize<List<QuestAmounts>>()!)
        {
            if (_quests.FirstOrDefault(q => q.Id == a.Id) is not { } q) { _notes.Add($"quest amounts: no quest {a.Id}"); continue; }
            var was = new List<string>();
            foreach ((string item, int amount) in a.Items)
            {
                int asked = q.Requires?.FirstOrDefault(r => r.Name == item)?.Amount ?? q.Count;
                // the line that stands in for the client's words ("Bring me 10 Light Kryss, 10 Broad Kryss"): one number after the other
                if (q.OfferKey != null) q.Offer = new System.Text.RegularExpressions.Regex($@"\b{asked} ").Replace(q.Offer, $"{amount} ", 1);
                if (q.Requires?.FirstOrDefault(r => r.Name == item) is { } line) { was.Add($"{line.Amount} {item}"); line.Amount = amount; }
                else if (q.Item == item && q.Requires is not { Count: > 0 }) { was.Add($"{q.Count} {item}"); q.Count = amount; }
                else _notes.Add($"quest amounts: {a.Id} does not ask for {item}");
            }
            q.Numbers = a.Numbers;
            if (a.Offer.Length > 0) (q.Offer, q.OfferKey) = (a.Offer, null);
            if (a.Done.Length > 0) (q.Done, q.DoneKey) = (a.Done, null);
            q.Source += $"; Reborn amounts (was {string.Join(", ", was)}): took over three hours ({file})";
        }
        if (!ReadJson(Path.Combine("research-070", file)).TryGetProperty("Rewards", out JsonElement rewards)) return;
        foreach (QuestAmounts a in rewards.Deserialize<List<QuestAmounts>>()!)
        {
            if (_quests.FirstOrDefault(q => q.Id == a.Id) is not { } q) { _notes.Add($"quest rewards: no quest {a.Id}"); continue; }
            if (a.Items.Count > 0) q.RewardItems ??= new List<QuestItemOut>();
            foreach ((string item, int amount) in a.Items)
                if (q.RewardItems!.All(r => r.Name != item)) q.RewardItems!.Add(new QuestItemOut { Name = item, Amount = amount });
            if (a.Choice) q.RewardChoice = true;
            if (a.Buff != null) q.RewardBuff = a.Buff;
            q.Source += $"; Reborn reward: {(a.Buff != null ? "the effect behind the mystic gift, one hour" : "the promised article")} ({file})";
        }
    }
}
