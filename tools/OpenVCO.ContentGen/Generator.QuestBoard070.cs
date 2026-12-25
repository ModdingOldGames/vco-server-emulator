using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 0.70 quest board audit (2026-12-09): the journal entries whose giver the client data does not name used to land on the
/// Athens Profession Mentor with a flat reward (10,000 silver, 400,000 experience) and no level gate, so a new character saw
/// some 230 tasks there, ~60 of them "talk to me" steps that paid out at once, and ~40 that asked for articles or monsters the
/// world does not have. This pass, run after loot, kill EXP and the quest drops are known:
/// <list type="bullet">
/// <item>takes off the board the steps that cannot be done (an article with no source, a monster no scene has, a "report"
/// with nothing to report) - they stay in the book for the journal text;</item>
/// <item>gives the unnamed-giver steps to the Athens NPC of their trade (fights: Ares Warrior Alliance, trade goods and
/// silver: Merchant Guild, levels and travel: Adventurer Alliance, crafted and gathered articles: the Profession Mentor);</item>
/// <item>gates them by the level of what they ask for (the monsters' level, the recipe's skill level, the gathering level of
/// the material) and pays them by that level (25 kills' EXP of a monster of that level, 400 silver a level);</item>
/// <item>writes an offer text where the journal has only a summary line ("Demand: Stone of Wind.", "Pure iron, 20.").</item>
/// </list>
/// All of it is [server]: the original's givers, gates and rewards for these entries are unknown.
/// </summary>
public sealed partial class Generator
{
    private void AuditQuestBoard070()
    {
        if (_journalTexts.Count == 0) return;
        int athens = CityScene(1024);
        var npcs = AllNpcs();
        int NpcIn(string name) => npcs.Where(n => n.Scene == athens && n.Name == name).Select(n => n.Id).FirstOrDefault();
        int mentor = NpcIn(NameOf("NPC02474"));
        int ares = NpcIn("Ares Warrior Alliance Master"), merchant = NpcIn("Merchant Guild Master"), adventurer = NpcIn("Adventurer Alliance Master");

        // Where an article comes from (the same sources as AddQuestDrops070) and how hard it is to get.
        var handedOut = _quests.SelectMany(q => (q.RewardItems ?? new List<QuestItemOut>()).Concat(q.GiveItems ?? new List<QuestItemOut>())).Select(i => i.Name).ToHashSet();
        var dropped = _quests.SelectMany(q => q.Drops ?? new List<QuestDropOut>()).Select(d => d.Item).ToHashSet();
        var looted = _lootTables.Values.SelectMany(t => t).Select(d => d.Item).ToHashSet();
        var sold = AllNpcs().SelectMany(n => n.Goods ?? new List<string>()).Concat(_npcs.Where(n => n.Shop != null).SelectMany(n => n.Shop!.Values.SelectMany(v => v))).ToHashSet();
        var crafted = _recipes.GroupBy(r => r.Name).ToDictionary(g => g.Key, g => g.Min(r => r.SkillLevel));
        var gathered = _nodes.SelectMany(n => n.Yields).GroupBy(y => y.Item).ToDictionary(g => g.Key, g => 1 + (g.Min(y => y.Level) - 1) * 10);
        bool Obtainable(string key) => key.Length > 0 && (handedOut.Contains(key) || dropped.Contains(key) || looted.Contains(key) || sold.Contains(key) || crafted.ContainsKey(key) || gathered.ContainsKey(key));
        int ArticleLevel(string key)
        {
            if (crafted.TryGetValue(key, out int c)) return c;
            if (gathered.TryGetValue(key, out int g)) return g;
            if (sold.Contains(key) || handedOut.Contains(key)) return 1;
            // Loot only: the level of whoever drops it (boss gear of the instances sits at their entry level).
            var levels = _lootTables.Where(t => t.Value.Any(d => d.Item == key)).Select(t => TableLevel(t.Key)).Where(l => l > 0).ToList();
            return levels.Count > 0 ? levels.Min() : 1;
        }

        // Who can be fought: land monsters (generated and hand-made) and the sea's ships.
        var creatures = _monsters.Select(m => (m.Name, m.Level)).ToList();
        foreach (var hand in _handMonsters.EnumerateArray())
            creatures.Add((hand.GetProperty("Name").GetString() ?? "", hand.TryGetProperty("Level", out var lv) && lv.TryGetInt32(out int l) ? l : 1));
        var seaNames = new List<string>();
        foreach (string file in new[] { "seanpcs.json", "seacombat.json" })
        {
            string path = Path.Combine(_gameFolder, file);
            if (File.Exists(path))
                foreach (Match m in Regex.Matches(File.ReadAllText(path), "\"Name\"\\s*:\\s*\"([^\"]+)\"")) seaNames.Add(m.Groups[1].Value);
        }
        var pirateShips = PirateShipNames(Path.Combine(_gameFolder, "seacombat.json")).Distinct().ToList();
        int? FoeLevel(string name)
        {
            var levels = creatures.Where(c => VoyageCentury.Core.Data.QuestNames.Matches(name, c.Name)).Select(c => c.Level).ToList();
            if (levels.Count > 0) return levels.Min();
            if (seaNames.Any(s => VoyageCentury.Core.Data.QuestNames.Matches(name, s))) return 0;
            // a pirate class afloat ("Falcon Armed Ship" = any "... Falcon Armed Ship"): the level of its rank
            var ships = pirateShips.Where(p => VoyageCentury.Core.Data.QuestNames.Matches(name, p.Name)).Select(p => p.Level).ToList();
            return ships.Count > 0 ? ships.Min() : null;
        }
        bool Ship(string name) => FoeLevel(name) == 0 || !creatures.Any(c => VoyageCentury.Core.Data.QuestNames.Matches(name, c.Name)) && pirateShips.Any(p => VoyageCentury.Core.Data.QuestNames.Matches(name, p.Name));
        var instances = new List<(string Word, int Level)>();
        string instancesPath = Path.Combine(_gameFolder, "instances.json");
        if (File.Exists(instancesPath))
            foreach (Match m in Regex.Matches(File.ReadAllText(instancesPath), "\"Name\"\\s*:\\s*\"(\\w+)[^\"]*\"[^{}]*?\"MinLevel\"\\s*:\\s*(\\d+)"))
                instances.Add((m.Groups[1].Value.ToLowerInvariant(), int.Parse(m.Groups[2].Value)));
        int TableLevel(string table)
        {
            var byModel = _monsters.Where(m => _lootByModel.TryGetValue(m.Model, out string? t) && t == table).Select(m => m.Level).ToList();
            if (byModel.Count > 0) return byModel.Min();
            if (table.StartsWith("research:", StringComparison.Ordinal)) return FoeLevel(table["research:".Length..]) ?? 0;
            string head = table.Split('-')[0].ToLowerInvariant();
            foreach ((string word, int level) in instances)
                if (word.StartsWith(head, StringComparison.Ordinal) || head.StartsWith(word, StringComparison.Ordinal)) return level;
            return FoeLevel(table) ?? 0;
        }
        Func<int, int> KillExpAt = KillExpModel();

        // Researched givers (data/game/fan/quest-givers-070.json: the 1.9-1.15 sets and the World Expedition): the NPC of the
        // client's namelist in the city the guides name, placed there when the scene has no such NPC yet.
        var researched = new Dictionary<int, (string Key, string Name, int Scene, string Confidence, string Source)>();
        string giversPath = Path.Combine(_fanFolder, "quest-givers-070.json");
        if (File.Exists(giversPath))
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(giversPath));
            foreach (var row in doc.RootElement.GetProperty("Givers").EnumerateArray())
                researched[row.GetProperty("QuestId").GetInt32()] = (row.GetProperty("NpcKey").GetString() ?? "", row.GetProperty("Name").GetString() ?? "",
                    row.GetProperty("Scene").GetInt32(), row.GetProperty("Confidence").GetString() ?? "", row.GetProperty("Source").GetString() ?? "");
        }
        int placed = 0;
        // The second pass (data/game/fan/quest-givers-verne-070.json): the tasks left on the Mentor - who really gives them,
        // their turn-in NPC, level window and season; "Stay" ones are the Mentor's own (level-gated), "Unused" leave the board.
        var verne = new Dictionary<int, System.Text.Json.JsonElement>();
        string vernePath = Path.Combine(_fanFolder, "quest-givers-verne-070.json");
        System.Text.Json.JsonDocument? verneDoc = File.Exists(vernePath) ? System.Text.Json.JsonDocument.Parse(File.ReadAllText(vernePath)) : null;
        if (verneDoc != null)
            foreach (var row in verneDoc.RootElement.GetProperty("Givers").EnumerateArray()) verne[row.GetProperty("QuestId").GetInt32()] = row;
        int verneMoved = 0, verneKept = 0;

        var chained = _quests.Where(q => q.Next is > 0).Select(q => q.Next!.Value).ToHashSet();
        int removed = 0, moved = 0, gated = 0, written = 0, seasonal = 0;
        var why = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (QuestOut quest in _quests.Where(q => _journalTexts.ContainsKey(q.Id) && q.Giver != 0).OrderBy(q => q.Id))
        {
            // the generator's fallback: the Mentor with an unnamed giver (a giver set by later curation, e.g. Sandy of the daily lizards, stays)
            bool unnamed = quest.Giver == mentor && quest.Source.Contains("giver [server]", StringComparison.Ordinal);
            bool inChain = (quest.Prerequisites?.Count ?? 0) > 0 || chained.Contains(quest.Id) || quest.Next is > 0;
            var articles = quest.Kind == "Bring" ? (quest.Requires ?? new List<QuestItemOut> { new() { Name = quest.Item ?? "", Amount = quest.Count } }) : new List<QuestItemOut>();
            var foes = quest.Kind == "Kill" ? (quest.Targets ?? new List<QuestItemOut> { new() { Name = quest.TargetName ?? "", Amount = quest.Count } }) : new List<QuestItemOut>();

            // 0. Researched givers win over every guess.
            bool known = false;
            if (quest.Giver == mentor && verne.TryGetValue(quest.Id, out var v))
            {
                string Str(string k) => v.GetProperty(k).GetString() ?? "";
                int Int(string k) => v.GetProperty(k).GetInt32();
                string cite = $"quest-givers-verne-070 ({Str("Confidence")}: {Str("Source")})";
                if (v.GetProperty("Unused").GetBoolean())
                {
                    quest.Giver = 0;
                    quest.Source += $"; not offered: an unused placeholder of the client data [{cite}]";
                    removed++;
                    continue;
                }
                if (Int("MinLevel") > 0 && quest.MinLevel == null) quest.MinLevel = Int("MinLevel");
                if (Int("MaxLevel") > 0 && quest.MaxLevel == null) quest.MaxLevel = Int("MaxLevel");
                if (Str("Event").Length > 0 && quest.Event == null) quest.Event = Str("Event");
                int oldGiver = quest.Giver;
                if (!v.GetProperty("Stay").GetBoolean() && Int("Scene") > 0)
                {
                    string gName = _client.Name(Str("NpcKey")) is { Length: > 0 } cn ? cn : Str("Name");
                    int g = Npc070(Int("Scene"), Str("NpcKey"), gName, "quest", $"0.70 namelist {Str("NpcKey")} '{gName}' [high: name]; giver of quest {quest.Id} [{cite}]");
                    if (g != 0)
                    {
                        if (quest.Target == oldGiver) quest.Target = g;
                        quest.Giver = g;
                        quest.Source = quest.Source.Replace("giver [server]", $"giver {gName} in {Int("Scene")}") + $"; giver [{cite}]";
                        verneMoved++;
                    }
                }
                else verneKept++;
                string turnKey = Str("TurnInKey");
                if (turnKey.Length > 0 && turnKey != Str("NpcKey") && Int("TurnInScene") > 0 && quest.Kind is "Talk" or "Bring" or "Deliver")
                {
                    string tName = _client.Name(turnKey) is { Length: > 0 } tn ? tn : turnKey;
                    int t = Npc070(Int("TurnInScene"), turnKey, tName, "quest", $"0.70 namelist {turnKey} '{tName}' [high: name]; turn-in of quest {quest.Id} [{cite}]", quests: false);
                    if (t != 0) quest.Target = t;
                }
                known = true;
                unnamed = false;
            }
            (string Key, string Name, int Scene, string Confidence, string Source) r = default;
            if (!known && unnamed && researched.TryGetValue(quest.Id, out r) && r.Scene > 0)
            {
                string name = _client.Name(r.Key) is { Length: > 0 } client ? client : r.Name;
                int npc = Npc070(r.Scene, r.Key, name, "quest", $"0.70 namelist {r.Key} '{name}' [high: name]; giver of quest {quest.Id} in {r.Scene} ({r.Confidence}: {r.Source})");
                if (npc != 0)
                {
                    if (quest.Target == quest.Giver || quest.Target == 0 && quest.Kind is "Talk" or "Bring") quest.Target = npc;
                    quest.Giver = npc;
                    quest.Source = quest.Source.Replace("giver [server]", $"giver {name} in {r.Scene} (quest-givers-070, {r.Confidence})");
                    known = true;
                    placed++;
                }
            }

            // A researched "report" step of a chain that moves on to another NPC (Big Merchant, The Imperial's New Clothes):
            // the step is to find that NPC, so it is a journey rather than a free reward.
            if (known && quest.Kind == "Talk" && quest.Target == quest.Giver && researched.TryGetValue(quest.Id + 1, out var after)
                && after.Scene > 0 && (after.Key != r.Key || after.Scene != r.Scene) && Quest(quest.Id + 1) is { } follow && follow.Category == quest.Category)
            {
                string nextName = _client.Name(after.Key) is { Length: > 0 } cn ? cn : after.Name;
                int next = Npc070(after.Scene, after.Key, nextName, "quest", $"0.70 namelist {after.Key} '{nextName}' [high: name]; next NPC of quest {quest.Id} ({after.Confidence}: {after.Source})");
                if (next != 0)
                {
                    quest.Target = next;
                    quest.Source += $"; step: find {nextName} in {_scenes[after.Scene].Name}, the giver of the next step [research, board audit]";
                }
            }

            // 1. Steps nobody can finish leave the board (chain steps stay: they are reached through their chain).
            string? blocked = null;
            if (articles.FirstOrDefault(a => !Obtainable(a.Name)) is { } missing) blocked = $"no source for {NameOf(missing.Name)}";
            else if (foes.FirstOrDefault(f => FoeLevel(f.Name) == null) is { } absent) blocked = $"no {absent.Name} anywhere";
            else if (unnamed && quest.Kind == "Talk" && quest.Target == quest.Giver) blocked = "nothing to do but report back (free reward)";
            else if (unnamed && (quest.RewardItems?.Count ?? 0) == 0 && Regex.IsMatch(_journalTexts[quest.Id].Story + " " + _journalTexts[quest.Id].Plain, @"\bto exchange\b|\bexchange (?:it |them )?for\b", RegexOptions.IgnoreCase))
                blocked = "an exchange whose prize is not in the item catalogue";
            if (blocked != null && !inChain)
            {
                quest.Giver = 0;
                quest.Source += $"; not offered: {blocked} [server, board audit]";
                string reason = blocked.StartsWith("no source", StringComparison.Ordinal) ? "article without source"
                    : blocked.StartsWith("no ", StringComparison.Ordinal) ? "monster missing"
                    : blocked.StartsWith("an exchange", StringComparison.Ordinal) ? "prize missing" : "report-only";
                why[reason] = why.GetValueOrDefault(reason) + 1;
                removed++;
                continue;
            }

            // 2. Level of what the step asks for.
            int level = quest.Kind switch
            {
                "Kill" => Math.Max(1, foes.Select(f => FoeLevel(f.Name) ?? 0).DefaultIfEmpty(0).Min() - 2),
                "Bring" => articles.Select(a => ArticleLevel(a.Name)).DefaultIfEmpty(1).Max(),
                _ => 1,
            };
            if (foes.Count > 0 && foes.All(f => Ship(f.Name))) level = Math.Max(level, 20);   // ships: a fighting ship first

            if (unnamed && !inChain)
            {
                // 3. The NPC of the step's trade, in Athens.
                bool trade = articles.Count > 0 && articles.All(a => sold.Contains(a.Name) && !crafted.ContainsKey(a.Name) && !gathered.ContainsKey(a.Name));
                int giver = quest.Kind switch
                {
                    "Kill" => ares,
                    "Earn" => merchant,
                    "Bring" when trade => merchant,
                    "Level" or "Skill" or "Visit" => adventurer,
                    _ => mentor,
                };
                if (!known && giver != 0 && giver != quest.Giver)
                {
                    if (quest.Target == quest.Giver) quest.Target = giver;
                    quest.Giver = giver;
                    moved++;
                }
                // 4. Gate by that level (not chain steps: they follow their chain).
                if (quest.MinLevel == null && quest.MaxLevel == null && level > 1) { quest.MinLevel = level; gated++; }
                quest.Source += (known ? "" : $"; giver {NpcName(giver)} by the step's trade") + $"; level gate {quest.MinLevel?.ToString() ?? "none"} from what it asks for [server, board audit]";
            }
            if (unnamed)
            {
                // Pay by that level (the flat 10,000 / 400,000 was a placeholder).
                // only the placeholder pay (500 silver and 20,000 EXP a hinted level), not a parsed one ("... for 1,000,000 silver coins")
                if (quest.Source.Contains("rewards [low]", StringComparison.Ordinal) && (quest.RewardItems?.Count ?? 0) == 0 && quest.Kind != "Level"
                    && quest.Gold > 0 && quest.Experience == quest.Gold * 40)
                {
                    int at = quest.MinLevel ?? level;
                    quest.Gold = 1000 + 400 * at;
                    quest.Experience = 25 * KillExpAt(at);
                    quest.Skill = quest.Kind == "Skill" ? quest.Skill : "PROFESSION";
                    quest.Source = quest.Source.Replace("rewards [low]", $"rewards by level {at}: 25 kills' EXP, 1,000 + 400 silver a level [server, board audit]");
                }
            }

            // 5. Festival tasks (New Year, Valentine's, Costume Day...) only in their season, whoever gives them.
            if (quest.Event == null && FestivalWindow(quest.Name + " " + _journalTexts[quest.Id].Category + " " + _journalTexts[quest.Id].Story) is { } season)
            {
                quest.Event = season;
                quest.Source += $"; festival task, offered {season} [server, board audit]";
                seasonal++;
            }

            // 6. An offer text where the journal has a summary line only.
            string offer = Regex.Replace(quest.Offer ?? "", @"^\s*Description\s*:\s*", "", RegexOptions.IgnoreCase).Trim();
            if (WeakOffer(offer))
            {
                offer = WriteOffer(quest, articles, foes, crafted, gathered, sold);
                quest.Source += "; offer text written for the server (the journal has a summary line only) [server]";
                written++;
            }
            quest.Offer = offer;
        }
        _notes.Add($"0.70 quest board audit: {removed} steps off the board ({string.Join(", ", why.Select(w => $"{w.Key} {w.Value}"))}), {moved} given to the NPC of their trade, {gated} level-gated, {seasonal} festival tasks seasonal, {written} offer texts written, {placed} researched givers, Mentor pass: {verneMoved} moved, {verneKept} kept (level-gated)");

        string NpcName(int id) => npcs.Where(n => n.Id == id).Select(n => n.Name).FirstOrDefault() ?? id.ToString();
    }

    /// <summary>Season of a festival task by the words of its title and story [server].</summary>
    private static string? FestivalWindow(string text) => text switch
    {
        _ when Regex.IsMatch(text, @"\bNew Year|Trigod", RegexOptions.IgnoreCase) => "12-25..01-15",
        _ when Regex.IsMatch(text, @"Spring Festival|Lantern Festival|Chinese New Year", RegexOptions.IgnoreCase) => "01-20..02-20",
        _ when Regex.IsMatch(text, @"Valentine", RegexOptions.IgnoreCase) => "02-07..02-21",
        _ when Regex.IsMatch(text, @"Women'?s Day", RegexOptions.IgnoreCase) => "03-06..03-12",
        _ when Regex.IsMatch(text, @"Easter", RegexOptions.IgnoreCase) => "03-25..04-25",
        _ when Regex.IsMatch(text, @"Children'?s Day", RegexOptions.IgnoreCase) => "05-28..06-07",
        _ when Regex.IsMatch(text, @"Dragon Boat|Zongzi", RegexOptions.IgnoreCase) => "06-01..06-20",
        _ when Regex.IsMatch(text, @"Halloween|Costume Day|pumpkin", RegexOptions.IgnoreCase) => "10-20..11-05",
        _ when Regex.IsMatch(text, @"Thanksgiving", RegexOptions.IgnoreCase) => "11-20..11-30",
        _ when Regex.IsMatch(text, @"Christmas|Santa", RegexOptions.IgnoreCase) => "12-15..01-15",
        _ => null,
    };

    private static bool WeakOffer(string offer)
        => offer.Length < 70 || Regex.IsMatch(offer, @"^(Demand|Task \d+|Requirement)", RegexOptions.IgnoreCase)
           || Regex.IsMatch(offer, @"^[^.!?]{1,40},\s*\d+\.?$");

    private static readonly string[] Openers =
    {
        "Captain, a word if you have a moment.",
        "Ah, you look like someone who gets things done.",
        "Listen, I could use a capable hand.",
        "Good timing, captain. I was hoping someone like you would come by.",
        "You there! Yes, you. Have you got a little time to spare?",
    };

    private string WriteOffer(QuestOut quest, List<QuestItemOut> articles, List<QuestItemOut> foes,
        Dictionary<string, int> crafted, Dictionary<string, int> gathered, HashSet<string> sold)
    {
        string opener = Openers[quest.Id % Openers.Length];
        string List(IEnumerable<string> parts)
        {
            var p = parts.ToList();
            return p.Count <= 1 ? string.Concat(p) : string.Join(", ", p.Take(p.Count - 1)) + " and " + p[^1];
        }
        switch (quest.Kind)
        {
            case "Bring":
            {
                string wanted = List(articles.Select(a => $"{Math.Max(1, a.Amount)} {NameOf(a.Name)}"));
                string hint = articles.All(a => crafted.ContainsKey(a.Name)) ? "If you know the craft you can make them yourself; press Ctrl+A to open the making window."
                    : articles.All(a => gathered.ContainsKey(a.Name)) ? "They can be gathered in the wild by anyone who has learnt the right skill from a Skill Tutor."
                    : articles.All(a => sold.Contains(a.Name)) ? "The merchants in port sell them, if you know where to look."
                    : "Some can be bought or made; the rest you will have to take from the creatures that carry them.";
                return $"{opener} I am in need of {wanted} for \"{quest.Name}\". {hint} Bring them to me and you will not go unrewarded.";
            }
            case "Kill":
            {
                string targets = List(foes.Select(f => $"{Math.Max(1, f.Amount)} {f.Name}"));
                return $"{opener} {List(foes.Select(f => f.Name))} have been a plague on honest travellers. Defeat {targets} and come back to me for your reward.";
            }
            case "Earn":
                return $"{opener} Nothing in this world is free. Come back with {quest.Fee ?? quest.Count:N0} silver coins and we can do business.";
            case "Level":
                return $"{opener} You are not ready yet. Come back when your {(quest.Skill == "TOTAL" ? "total skill level" : "profession level")} has reached {quest.Count}, and I will have something worthy of you.";
            case "Skill":
                return $"{opener} Practise until your skill reaches level {quest.Count}, then return to me.";
            case "Visit":
                return $"{opener} I need someone to travel to {quest.TargetName} and see the place with their own eyes. Return to me once you have been there.";
            default:
                return $"{opener} {quest.Name}: {(quest.Offer.Length > 0 ? quest.Offer.TrimEnd('.') + "." : "")} Report back to me when it is done.";
        }
    }

    /// <summary>The pirate ship names the sea really puts afloat (SeaContent.Pirate: "{prefix} {rank} {kind} Ship"): the
    /// battlefield rings and their smugglers (WorldSpawns), the region encounters (Regions x Encounters.EncounterKinds) and the
    /// night smugglers of the pirate bases (Traffic smuggler Bases). The names are composed at run time, so the plain
    /// "Name" fields of seacombat.json hold none of them [server].</summary>
    private static IEnumerable<(string Name, int Level)> PirateShipNames(string path)
    {
        if (!File.Exists(path)) yield break;
        using System.Text.Json.JsonDocument doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        System.Text.Json.JsonElement root = doc.RootElement;
        if (!root.TryGetProperty("Ranks", out System.Text.Json.JsonElement ranksJson)) yield break;
        var ranks = ranksJson.EnumerateArray().Select(r => (Name: r.GetProperty("Name").GetString() ?? "", Level: r.TryGetProperty("Level", out var lv) && lv.TryGetInt32(out int l) ? l : 1)).ToList();
        string Rank(int rank) => rank >= 1 && rank <= ranks.Count ? ranks[rank - 1].Name : "";
        int Level(int rank) => rank >= 1 && rank <= ranks.Count ? ranks[rank - 1].Level : 1;
        static string Str(System.Text.Json.JsonElement e, string name) => e.TryGetProperty(name, out System.Text.Json.JsonElement v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
        static int Int(System.Text.Json.JsonElement e, string name) => e.TryGetProperty(name, out System.Text.Json.JsonElement v) && v.TryGetInt32(out int i) ? i : 0;
        if (root.TryGetProperty("WorldSpawns", out System.Text.Json.JsonElement spawns))
            foreach (System.Text.Json.JsonElement s in spawns.EnumerateArray())
                if (Str(s, "Prefix") is { Length: > 0 } prefix && s.TryGetProperty("Ranks", out System.Text.Json.JsonElement rs))
                    foreach (System.Text.Json.JsonElement r in rs.EnumerateArray())
                        if (Rank(r.GetInt32()) is { Length: > 0 } name) yield return ($"{prefix} {name} {Str(s, "Kind")} Ship", Level(r.GetInt32()));
        // the kinds that attack and those sighted for an open task (SeaWorld.QuestShipFor)
        var kinds = new List<string>();
        if (root.TryGetProperty("Encounters", out System.Text.Json.JsonElement enc))
            foreach (string list in new[] { "EncounterKinds", "QuestShipKinds" })
                if (enc.TryGetProperty(list, out System.Text.Json.JsonElement ek)) kinds.AddRange(ek.EnumerateArray().Select(k => k.GetString() ?? "").Where(k => !kinds.Contains(k)));
        if (root.TryGetProperty("Regions", out System.Text.Json.JsonElement regions))
            foreach (System.Text.Json.JsonElement region in regions.EnumerateArray())
                for (int rank = Int(region, "MinRank"); rank <= Int(region, "MaxRank"); rank++)
                    foreach (string kind in kinds)
                        if (Rank(rank) is { Length: > 0 } name) yield return ($"{Str(region, "ShipPrefix")} {name} {kind} Ship", Level(rank));
        if (root.TryGetProperty("Traffic", out System.Text.Json.JsonElement traffic) && traffic.TryGetProperty("Classes", out System.Text.Json.JsonElement classes))
            foreach (System.Text.Json.JsonElement c in classes.EnumerateArray())
                if (Str(c, "Role") == "Smuggler" && c.TryGetProperty("Bases", out System.Text.Json.JsonElement bases))
                    foreach (System.Text.Json.JsonElement b in bases.EnumerateArray())
                        for (int rank = Int(b, "MinRank"); rank <= Int(b, "MaxRank"); rank++)
                            if (Rank(rank) is { Length: > 0 } name) yield return ($"{Str(b, "Prefix")} {name} Smuggling Ship", Level(rank));
    }
}
