using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// Newbie quest weapons (2026-12-19 tester report "Verne's newbie weapon is too powerful, the classic experience should rely on
/// the default weapons from the Blacksmith"). The 0.70 client names the weapons (NewTask-1-740-B Newbie Cutlass / Coutel / Gun,
/// NewTask-1-747-B Pig Iron Cutlass / Coutel / Model Gun) but holds no stats for them; the item research gave them the 2007 IGG
/// Officer ladder times a 2012 woniu ratio (Newbie Cutlass attack 7, hit +5, HP +45 against the Athens Blacksmith's 1,300-silver
/// Cutlass at attack 4; Newbie Gun 14 against 7; Pig Iron Cutlass 15, hit +10, HP +100 against the 12,500-silver Knight Cutlass
/// at 7). A weapon a tutorial quest hands out now is no better than the best Blacksmith article of the same skill and skill
/// level: attack, hit and HP each capped to that article's [estimate: blacksmith level, AGENTS.md slow start].
/// The quests: the prologue, Novice and Newbie Guide tasks and every quest of the first twenty profession levels.
/// </summary>
public sealed partial class Generator
{
    private static readonly string[] NoviceWeaponStats = { "AddAT", "AddHitRatio", "AddMaxHP" };

    private void FitNoviceWeaponsToBlacksmith070()
    {
        object? Raw(string key, string prop)
        {
            if (_researchProps.TryGetValue(key, out var research) && research.TryGetValue(prop, out object? r)) return r;
            if (_handProps.ValueKind == JsonValueKind.Object && _handProps.TryGetProperty(key, out JsonElement hand))
                return hand.TryGetProperty(prop, out JsonElement h) ? h : null;
            return _itemProps.TryGetValue(key, out var made) && made.TryGetValue(prop, out object? g) ? g : null;
        }
        int Num(string key, string prop) => Raw(key, prop) switch
        {
            int i => i,
            long l => (int)l,
            JsonElement { ValueKind: JsonValueKind.Number } e => e.GetInt32(),
            _ => 0,
        };
        string Text(string key, string prop) => Raw(key, prop) switch
        {
            string s => s,
            JsonElement { ValueKind: JsonValueKind.String } e => e.GetString() ?? "",
            _ => "",
        };
        bool Weapon(string key) => Text(key, "WearProp") == "RightHand" && Num(key, "AddAT") > 0 && Text(key, "NeedSkill").StartsWith("SKILL_", StringComparison.Ordinal);

        // what the Blacksmiths sell (every view of their shop)
        var stock = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement npc in _handNpcs.EnumerateArray())
            if (npc.TryGetProperty("Name", out JsonElement name) && name.GetString() == "Blacksmith" && npc.TryGetProperty("Shop", out JsonElement shop) && shop.ValueKind == JsonValueKind.Object)
                foreach (JsonProperty view in shop.EnumerateObject())
                    foreach (JsonElement good in view.Value.EnumerateArray()) stock.Add(good.GetString() ?? "");
        foreach (NpcOut npc in _npcs.Where(n => (n.Name == "Blacksmith" || n.Role == "Blacksmith") && n.Shop != null))
            foreach (List<string> goods in npc.Shop!.Values) stock.UnionWith(goods);
        var smith = stock.Where(Weapon).ToList();

        var rewards = _quests.Where(q => q.MaxLevel is > 0 and <= 20 || (q.MinLevel ?? 1) <= 20 && q.Category.Contains("Novice", StringComparison.OrdinalIgnoreCase)
                || q.Category.Contains("Newbie", StringComparison.OrdinalIgnoreCase) || q.Category == "Prologue")
            .SelectMany(q => (q.RewardItems ?? new List<QuestItemOut>()).Select(i => (Quest: q.Id, i.Name)))
            .Where(r => Weapon(r.Name)).GroupBy(r => r.Name).ToList();
        var changed = new List<string>();
        foreach (var reward in rewards)
        {
            string key = reward.Key, skill = Text(key, "NeedSkill");
            int need = Num(key, "NeedSkillLevel");
            var peers = smith.Where(s => Text(s, "NeedSkill") == skill && Num(s, "NeedSkillLevel") <= need).ToList();
            if (peers.Count == 0) continue;
            int tier = peers.Max(s => Num(s, "NeedSkillLevel"));
            string best = peers.Where(s => Num(s, "NeedSkillLevel") == tier).OrderByDescending(s => Num(s, "AddAT")).ThenBy(s => s, StringComparer.Ordinal).First();
            var parts = new List<string>();
            foreach (string stat in NoviceWeaponStats)
            {
                int mine = Num(key, stat), cap = Num(best, stat);
                if (mine <= cap) continue;
                SortedDictionary<string, object>? research = _researchProps.GetValueOrDefault(key);
                if (cap > 0)
                {
                    if (_itemProps.TryGetValue(key, out var made)) made[stat] = cap;
                    if (research?.ContainsKey(stat) == true) research[stat] = cap;
                }
                else
                {
                    if (_itemProps.TryGetValue(key, out var made)) made.Remove(stat);
                    research?.Remove(stat);
                }
                parts.Add($"{stat} {mine}->{cap}");
            }
            if (parts.Count == 0) continue;
            string quests = string.Join("/", reward.Select(r => r.Quest).Distinct());
            string note = $"{string.Join(", ", parts)}: a tutorial quest reward ({quests}) is no better than the Blacksmith's {best} '{NameOf(best)}' "
                + $"({skill} {tier}) [estimate: blacksmith level; the 0.70 client has no stats for it; was the IGG 2007 Officer ladder x the 2012 woniu ratio]";
            _goodsSources[key] = (_goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " : "") + note;
            changed.Add($"{key} {string.Join(", ", parts)} (= {best})");
        }
        _notes.Add($"newbie quest weapons fitted to the Blacksmith: {(changed.Count == 0 ? "none" : string.Join("; ", changed))}");
    }
}
