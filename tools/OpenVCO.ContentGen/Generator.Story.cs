using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// Story quests (task.ini 401-415 and 503-546) and event tasks (Tasks.ini "Task of May 1st").
///
/// Story: task.ini holds, for story n, the title (n), chapter titles (n00cc), journal steps (n0ss00, in order) and a summary
/// (n9000). Each step text highlights names (\1c&lt;colour&gt;#Name\1c1#): places and the people to meet. Every step becomes a
/// Talk quest with the last highlighted person as target, standing in the last highlighted place (else the previous step's
/// place, else the first place of the summary). People are created as NPCs in that place's city (positions near the scene
/// spawn [low]); highlighted service roles ("the Shipyard Boss") use the existing NPC of that role. The first step is offered
/// by the person of the story's home place (summary). Objectives other than meeting people (fights, items) are not modelled:
/// the step completes on talking [deviation]. Rewards [low].
///
/// Events: the May 1st tasks name their articles and the NPC they go to ("take them to the diligent miner in the downtown of
/// Hamburg"); the event NPCs are the namelist's hdnpc51xx keys. Each becomes a Bring quest with all resolvable articles,
/// offered May 1-7 (rules.json Pvp.EventsEnabled/EventsAlwaysOn). The twelve "Stone of X" tasks, the team task (Symbol of
/// Friendship) and the Christmas elk task are skipped: their items/monsters do not exist in the 1.21 data.
/// </summary>
public sealed partial class Generator
{
    private const int FirstStoryNpcId = 29100;
    private static readonly Regex Highlight = new(@"\\1c\d{3,}#(.+?)\\1c1#");
    private static readonly int[] StoryPersonModels = { 3201002, 3201013, 3201014, 3201017, 3201043, 3201046, 3201071, 3201022 };
    private int _nextStoryNpc = FirstStoryNpcId;

    private Dictionary<int, string> RawTaskTexts()
    {
        var raw = new Dictionary<int, string>();
        foreach (IniEntry entry in _client.Ini("ini/window/task.ini").Global.Entries)
            if (int.TryParse(entry.Key.Trim(), out int id)) raw[id] = ClientData.Text(entry.Value);
        return raw;
    }

    private void BuildStory()
    {
        Dictionary<int, string> raw = RawTaskTexts();
        HashSet<int> hand = HandQuestIds();
        var npcs = AllNpcs();
        int built = 0, skipped = 0;
        foreach (int story in Enumerable.Range(401, 15).Concat(Enumerable.Range(503, 44)))
        {
            if (!raw.ContainsKey(story) || hand.Contains(story)) continue;
            List<int> steps = raw.Keys.Where(k => k / 10000 == story && k % 10000 >= 100 && k % 10000 < 9000).OrderBy(k => k).ToList();
            string summary = raw.GetValueOrDefault(story * 10000 + 9000, "");
            string? home = PlaceIn(summary) ?? steps.Select(s => PlaceIn(raw[s])).FirstOrDefault(p => p != null);
            if (steps.Count == 0 || home == null) { skipped++; continue; }
            var chain = new List<(int Key, int Npc, string Person, string Place)>();
            foreach (int step in steps)
            {
                var marks = Highlight.Matches(raw[step]).Select(m => Clean(m.Groups[1].Value)).Where(t => t.Length > 0).ToList();
                // A step without a highlighted place happens at home (the summary's place) [low].
                string place = home;
                foreach (string mark in marks) if (FindPlace(mark) is { } p) place = p;
                string? person = marks.Select(t => Regex.Replace(t, @"\s+", " ").Trim()).LastOrDefault(t => FindPlace(t) == null && LooksLikePerson(t));
                if (person == null) continue;
                int npc = chain.FirstOrDefault(c => c.Person == person).Npc;
                if (npc != 0) place = chain.First(c => c.Person == person).Place;
                else npc = StoryNpc(person, place, npcs);
                if (npc == 0) continue;
                if (chain.Count > 0 && chain[^1].Npc == npc) continue;
                chain.Add((step, npc, person, place));
            }
            if (chain.Count == 0) { skipped++; continue; }
            int giver = chain.FirstOrDefault(c => c.Place == home && c != chain[0]).Npc;
            if (giver == 0) giver = HomeNpc(home, npcs);
            if (giver == 0 || giver == chain[0].Npc && chain.Count == 1) { skipped++; continue; }
            int tier = Curated.Tier(home);
            string title = Title(story);
            for (int i = 0; i < chain.Count; i++)
            {
                int id = i == 0 ? story : chain[i].Key;
                bool last = i == chain.Count - 1;
                var quest = new QuestOut
                {
                    Id = id, Name = chain.Count > 1 ? $"{title} ({i + 1}/{chain.Count})" : title, Kind = "Talk", Category = "Story",
                    Giver = i == 0 ? giver : chain[i - 1].Npc, Target = chain[i].Npc,
                    OfferKey = $"task:{chain[i].Key}", Offer = $"Go to {chain[i].Place} and find {chain[i].Person}.",
                    Done = last ? "So the story ends. You have done well." : "Good, you found me.",
                    Next = last ? null : chain[i + 1].Key,
                    Gold = last ? (2000 + 1500 * tier) * Math.Max(1, chain.Count / 2) : 200 + 100 * tier,
                    Experience = last ? 3000 * (1 + tier) : 500 * (1 + tier),
                    Skill = "SKILL_NAVIGATE",
                    Reputation = last ? 50 * (1 + tier) : 0,
                    Source = $"task.ini {story} '{title}' step {chain[i].Key} (journal text, highlighted names) [high: order, people, places]; talk-only objective [deviation]; rewards [low]",
                };
                _quests.Add(quest);
            }
            built++;
        }
        _notes.Add($"story quests: {built} built, {skipped} skipped (no steps, place or people)");
        if (MainOf("Athens") is { } athens && !_npcs.Any(n => n.Name == "Pascal"))
        {
            var at = FreeSpot(athens, 5385);
            _npcs.Add(new NpcOut
            {
                Id = _nextStoryNpc++, Scene = athens.Id, Model = 3201014, Name = "Pascal", X = R2(at.X), Y = R2(at.Y), Z = R2(at.Z),
                Greeting = "Bring me your discovery logbooks and I will make your discoveries official.", Role = "identifier",
                Options = new List<OptionOut> { new() { Action = "Bye", Text = "Goodbye" } },
                Source = "namelist IDName00005385 'Pascal'; GameFAQs FAQ (VKen85): Pascal authenticates discoveries in Athens [medium]; position: east of the city spawn, the FAQ says 'east corner' [low]",
            });
        }
        BuildEvents(npcs);
    }

    private string? PlaceIn(string text)
    {
        foreach (Match m in Highlight.Matches(text))
            if (FindPlace(Clean(m.Groups[1].Value)) is { } p) return p;
        string norm = " " + Norm(text) + " ";
        return _scenes.Values.Where(s => s.Kind is "city" or "dock" && s.Place.Length > 2 && s.Group < 1900)
            .Select(s => s.Place).Distinct().OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => (Place: p, At: norm.IndexOf(" " + Norm(p) + " ", StringComparison.Ordinal)))
            .Where(x => x.At >= 0).OrderBy(x => x.At).Select(x => x.Place).FirstOrDefault();
    }

    private Dictionary<string, List<string>>? _keysByName;

    /// <summary>People: names whose namelist key lies in the task-NPC block (IDName00005200-5599: Langer, Suhrabu, Festa...);
    /// other namelist names (relics, items, monsters) are not people; names absent from the namelist go by their shape.</summary>
    private bool LooksLikePerson(string text)
    {
        string t = Regex.Replace(text.Trim().TrimStart('\'', '"'), @"\s+", " ");
        if (_keysByName == null)
        {
            _keysByName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach ((string nameKey, string name) in _client.Names)
            {
                string n = Regex.Replace(name, @"\s+", " ").Trim();
                if (!_keysByName.TryGetValue(n, out List<string>? list)) _keysByName[n] = list = new List<string>();
                list.Add(nameKey);
            }
        }
        if (_keysByName.TryGetValue(t, out List<string>? named))
            return named.Any(k => Regex.Match(k, @"^IDName0000(\d{4})$") is { Success: true } m && int.Parse(m.Groups[1].Value) is >= 5200 and < 5600);
        if (t.Length < 3 || t.Length > 32 || t.Any(char.IsDigit) || !char.IsUpper(t[0])) return false;
        if (t.IndexOfAny(new[] { ',', '(', ')' }) >= 0 || t.Contains("'s ")) return false;
        if (Regex.IsMatch(t, @"\b(Company|Family|Diary|books?|Suburb|ports?|Stonehenge|Kingdom|Empire|Army|Fleet|Guild|Alliance)\b", RegexOptions.IgnoreCase)) return false;
        if (t.Split(' ').Length > 4) return false;
        if (KeyOf(t) is { } key && KnownItem(key)) return false;
        return !Regex.IsMatch(t, @"\b(Island|Sea|Ocean|Cape|Port|City|Castle|Temple|Book|Sword|Map|Letter|Ship|Pirates?)\b");
    }

    private int StoryNpc(string person, string place, List<(int Id, int Scene, string Name, float X, float Y, float Z, List<string>? Goods, int Model)> npcs)
    {
        string role = Regex.Replace(person, @"^(the|a)\s+", "", RegexOptions.IgnoreCase).Trim();
        if (Roles.ContainsKey(role))
        {
            int id = npcs.Where(n => n.Name == Roles[role].Name && PlaceOfScene(n.Scene) == place).OrderBy(n => n.Id).Select(n => n.Id).FirstOrDefault();
            if (id != 0) return id;
        }
        if (_npcs.FirstOrDefault(n => n.Role == "story" && n.Name == person && PlaceOfScene(n.Scene) == place) is { } known) return known.Id;
        if (HandNpcs().FirstOrDefault(n => n.Name == person && PlaceOfScene(n.Scene) == place) is { } hand) return hand.Id;
        SceneInfo? city = MainOf(place);
        if (city == null) return 0;
        int npcId = _nextStoryNpc++;
        var at = FreeSpot(city, npcId);
        _npcs.Add(new NpcOut
        {
            Id = npcId, Scene = city.Id, Model = StoryPersonModels[StableHash(person) % StoryPersonModels.Length],
            Name = person, X = R2(at.X), Y = R2(at.Y), Z = R2(at.Z), Greeting = "Ah, a captain. I have been waiting for someone like you.", Role = "story",
            Options = new List<OptionOut> { new() { Action = "Quests", Text = "Tasks" }, new() { Action = "Bye", Text = "Goodbye" } },
            Source = $"task.ini story step text names '{person}' in {place} [high]; model and position near the {city.Name} spawn [low]",
        });
        return npcId;
    }

    /// <summary>FNV-1a over the UTF-16 code units: string.GetHashCode is randomised per process, which made npcs.json
    /// differ between runs.</summary>
    internal static int StableHash(string text)
    {
        uint hash = 2166136261;
        foreach (char letter in text)
        {
            hash ^= letter;
            hash *= 16777619;
        }
        return (int)(hash & 0x7fffffff);
    }

    /// <summary>A ground point near the scene spawn at least 7 units from every hand-made and generated NPC (the server
    /// drops a generated NPC standing within 6 units of a hand-made one).</summary>
    private System.Numerics.Vector3 FreeSpot(SceneInfo scene, int seed)
    {
        var taken = HandNpcs().Where(n => n.Scene == scene.Id).Select(n => (n.X, n.Z))
            .Concat(_npcs.Where(n => n.Scene == scene.Id).Select(n => (n.X, n.Z))).ToList();
        var rng = new Random(seed);
        for (int attempt = 0; attempt < 60; attempt++)
        {
            double angle = rng.NextDouble() * Math.PI * 2;
            float d = 6f + (float)rng.NextDouble() * (8f + attempt);
            float x = scene.SpawnX + d * (float)Math.Sin(angle), z = scene.SpawnZ + d * (float)Math.Cos(angle);
            if (taken.All(t => (t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z) >= 49f)) return scene.Ground(x, z, scene.SpawnY);
        }
        return scene.Ground(scene.SpawnX + 30f, scene.SpawnZ + 30f, scene.SpawnY);
    }

    private int HomeNpc(string place, List<(int Id, int Scene, string Name, float X, float Y, float Z, List<string>? Goods, int Model)> npcs)
    {
        foreach (string role in new[] { "Tavern Keeper", "Adventurer Alliance Master", "Master of Alliance", "Official" })
        {
            int id = npcs.Where(n => n.Name == role && PlaceOfScene(n.Scene) == place).OrderBy(n => n.Id).Select(n => n.Id).FirstOrDefault();
            if (id != 0) return id;
        }
        return 0;
    }

    // ---------------------------------------------------------------- May 1st event tasks

    private static readonly (string Word, string Key)[] EventNpcs =
    {
        ("magnate", "hdnpc5101"), ("haishang", "hdnpc5101"), ("explorer", "hdnpc5102"), ("miner", "hdnpc5103"), ("farmer", "hdnpc5104"),
        ("peasant", "hdnpc5104"), ("timberjack", "hdnpc5105"), ("fisher", "hdnpc5106"), ("blacksmith", "hdnpc5107"), ("tailor", "hdnpc5108"),
        ("dressmaker", "hdnpc5108"), ("doctor", "hdnpc5109"), ("physician", "hdnpc5109"), ("shipbuilder", "hdnpc5110"), ("ambassador", "hdnpc5111"),
    };

    private void BuildEvents(List<(int Id, int Scene, string Name, float X, float Y, float Z, List<string>? Goods, int Model)> npcs)
    {
        if (!_client.Exists("ini/window/Tasks.ini")) return;
        HashSet<int> hand = HandQuestIds();
        int built = 0;
        var skipped = new List<string>();
        foreach (IniSection section in _client.Ini("ini/window/Tasks.ini").Sections)
        {
            if (!int.TryParse(section.Name, out int negative) || negative >= 0) continue;
            string category = ClientData.Text(section.Get("Category") ?? "");
            if (!category.Contains("May", StringComparison.OrdinalIgnoreCase)) continue;
            int id = -negative;
            string caption = Clean(section.Get("Caption") ?? "").Trim().TrimEnd('.');
            string text = Clean(section.Get("Summary") ?? "");
            if (text.Length < 20) text = Clean(section.Get("Context") ?? "");
            Match to = Regex.Match(text, @"\bto the (?<who>[A-Za-z' -]+?) (?:in|on|of) (?:the )?(?:downtown|dock|palace)?\s*(?:of\s+)?(?<place>[A-Z][A-Za-z ]+?)(?: Port)?\.?$");
            if (hand.Contains(id) || !to.Success) { skipped.Add(caption); continue; }
            string? place = FindPlace(to.Groups["place"].Value.Trim());
            string? npcKey = EventNpcs.FirstOrDefault(e => to.Groups["who"].Value.Contains(e.Word, StringComparison.OrdinalIgnoreCase)).Key;
            List<QuestItemOut> wanted = EventArticles(text);
            if (place == null || npcKey == null || wanted.Count == 0) { skipped.Add(caption); continue; }
            int giver = EventNpc(npcKey, place, to.Groups["who"].Value.Contains("dock") || text.Contains("on the dock"));
            if (giver == 0) { skipped.Add(caption); continue; }
            int value = wanted.Sum(w => Math.Max(1, PriceOfItem(w.Name)) * w.Amount);
            _quests.Add(new QuestOut
            {
                Id = id, Name = caption, Kind = "Bring", Category = "Event", Giver = giver, Target = giver, Count = wanted.Count,
                Item = wanted[0].Name, TargetName = wanted[0].Name, Requires = wanted,
                Offer = text, Done = "Happy May Day! Here is your reward.",
                Gold = Math.Max(1000, value * 2), Experience = 2000, Skill = "SKILL_SPEECHCRAFT", Reputation = 100, Event = "05-01..05-07",
                Source = $"Tasks.ini [-{id}] (Task of May 1st: articles, NPC, city) [high]; event NPC {npcKey} [high]; {wanted.Count} article line(s) resolved [medium]; rewards [low]",
            });
            built++;
        }
        _notes.Add($"event tasks: {built} built; skipped: {string.Join(", ", skipped)}");
    }

    private List<QuestItemOut> EventArticles(string text)
    {
        Match body = Regex.Match(text, @"(?:Requirement:\s*)?(?:Buy|Gain|Collect|Take|Prepare)\s+(?<list>.+?)\s+(?:respectively\s*,?\s*)?(?:and take them |and take |to the )", RegexOptions.IgnoreCase);
        if (!body.Success) return new List<QuestItemOut>();
        string list = body.Groups["list"].Value.Replace(" respectively", "");
        var parts = Regex.Split(list, @",\s*|\s+and\s+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var result = new List<QuestItemOut>();
        int shared = 1;
        string unit = "";
        foreach (string part in parts)
        {
            string phrase = part;
            Match counted = Regex.Match(phrase, @"^(?<n>\d+)\s+(?:(?<unit>chests?|baskets?|basckets?|bottles?|pieces?)\s+)?(?:of\s+)?(?<name>.+)$", RegexOptions.IgnoreCase);
            if (counted.Success)
            {
                shared = int.Parse(counted.Groups["n"].Value);
                phrase = counted.Groups["name"].Value;
                unit = counted.Groups["unit"].Value;
            }
            phrase = Regex.Replace(phrase, @"^(teeth|sting|leg|bandage|palm|tongue|skull|cobweb|seeds?) of (.+)$", "$2 $1", RegexOptions.IgnoreCase);
            Match level = Regex.Match(phrase, @"^(timbers?|clothe?s?|cloth) of Level (\d+)$", RegexOptions.IgnoreCase);
            if (level.Success) phrase = $"Level {level.Groups[2].Value} {(level.Groups[1].Value.StartsWith("timber", StringComparison.OrdinalIgnoreCase) ? "Timber" : "Cloth")}";
            string? key = KeyOf(phrase) ?? KeyOf(Regex.Replace(phrase, "-", ""));
            if (key == null || !KnownItem(key)) continue;
            if (result.Any(r => r.Name == key)) continue;
            result.Add(new QuestItemOut { Name = key, Amount = Math.Max(1, shared) });
        }
        return result.Count * 2 >= parts.Count ? result : new List<QuestItemOut>();
    }

    private int EventNpc(string key, string place, bool dock)
    {
        if (_npcs.FirstOrDefault(n => n.Role == "event" && n.Name == NameOf(key) && PlaceOfScene(n.Scene) == place) is { } known) return known.Id;
        SceneInfo? scene = dock ? DockOf(place) ?? MainOf(place) : MainOf(place);
        if (scene == null) return 0;
        int id = _nextStoryNpc++;
        var at = FreeSpot(scene, id);
        _npcs.Add(new NpcOut
        {
            Id = id, Scene = scene.Id, Model = 3201046, Name = NameOf(key), X = R2(at.X), Y = R2(at.Y), Z = R2(at.Z),
            Greeting = "Happy May Day, captain!", Role = "event",
            Options = new List<OptionOut> { new() { Action = "Quests", Text = "Tasks" }, new() { Action = "Bye", Text = "Goodbye" } },
            Source = $"namelist {key} (May 1st event NPC) and Tasks.ini (city) [high]; model and position near the scene spawn [low]",
        });
        return id;
    }
}
