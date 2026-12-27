using System.Text.Json;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;

namespace OpenVCO.ContentGen;

/// <summary>
/// Story chains rebuilt from the 0.70 quest journal (Dec 2026). task.ini has one quest-log line per step of the stories
/// 503-546 ("&lt;story&gt;&lt;step&gt;=text") and an ending summary (&lt;story&gt;9000). BuildStory read only the last highlighted
/// person of each line: steps became talks, lines without a person were dropped and every person stood in the story's
/// first city. The curated table data/game/research-070/story-journal-070.json gives every journal step its person, real
/// scene (0.70 map2 world pins), the objective the line names (bring, deliver, kill, visit, pay) and two short NPC lines
/// written from the journal sentence (0.70 has no NPC dialogue for these steps). This pass replaces each chain's steps by
/// the table's, keeps the chain's rewards (the sourced pay of a step stays on its journal key, a guessed pay is spread over
/// the steps it now stands for) and drops the story NPCs no quest uses any more. Audit: docs/research/quest-journal-audit.md.
/// </summary>
public sealed partial class Generator
{
    private sealed class StoryTable070
    {
        public int Story { get; set; }
        public StoryPerson070? Giver { get; set; }
        public List<StoryStep070> Steps { get; set; } = new();
        public int? Ending { get; set; }
        public List<string>? Notes { get; set; }
    }

    private sealed class StoryPerson070
    {
        public string Npc { get; set; } = "";
        public int Scene { get; set; }
    }

    private sealed class StoryStep070
    {
        public int Key { get; set; }
        public string Kind { get; set; } = "Talk";
        public string Npc { get; set; } = "";
        public int Scene { get; set; }
        public string? Item { get; set; }
        public int Count { get; set; } = 1;
        public string? Target { get; set; }
        public int? VisitScene { get; set; }
        public int Fee { get; set; }
        public string? Gives { get; set; }
        public string? Drop { get; set; }
        public string Offer { get; set; } = "";
        public string Done { get; set; } = "";
        public string? Note { get; set; }
        /// <summary>Who offers the step when it is not the previous step's person (two rival branches told in turn).</summary>
        public string? OfferBy { get; set; }
        /// <summary>Quest id when not the journal key (two steps under one journal line).</summary>
        public int? Id { get; set; }
        /// <summary>Several articles ("key*amount"): a Bring of all of them, or articles a Kill step brings along (story 413's lamp).</summary>
        public List<string>? Requires { get; set; }
        /// <summary>Several kinds to kill ("name*amount").</summary>
        public List<string>? Targets { get; set; }
        /// <summary>A quest drop for a Bring step by scene (DropItem, else Item): an article no loot table has.</summary>
        public string? DropItem { get; set; }
        public List<int>? DropScenes { get; set; }
        public int DropChance { get; set; } = 25;
        /// <summary>Kill steps of the Ares errands: who takes the report, and where he is ("master" or empty: the giver).</summary>
        public string? ReturnNpc { get; set; }
        public int ReturnScene { get; set; }
        /// <summary>Ares errands: the 0.70 line asks for something not built (an escort, any master); the log shows the offer.</summary>
        public bool OwnText { get; set; }
        /// <summary>Game days the 0.70 line makes one wait before the step can be handed in (QuestDefinition.WaitDays).</summary>
        public int WaitDays { get; set; }
    }

    /// <summary>Marks a rebuilt story step in Source (the reward gate reads it, GateShortenedSourcedQuests070).</summary>
    internal const string StoryJournalMark = "story journal step";

    private static int StoryWeight(string kind) => kind switch { "Kill" => 3, "Bring" or "Visit" => 2, _ => 1 };

    /// <summary>
    /// The NPC id of a story person in a scene: a hand-made or generated NPC of that name there, else a new story NPC on the
    /// person's 0.70 world pin (map2/&lt;scene&gt;.ini), beside it when a hand-made NPC stands on it, or near the scene's spawn.
    /// Shared by the story chains and the Ares expeditions (Generator.AresJournal070.cs).
    /// </summary>
    private int PlaceStoryPerson070(int story, string name, int scene, string why, List<HandNpc> hand, List<string> log)
    {
        string n = Norm(name);
        bool Same(string other) => Norm(other) == n || Norm(other).StartsWith(n + " ", StringComparison.Ordinal) && other.Contains(',');
        if (hand.FirstOrDefault(h => h.Scene == scene && Same(h.Name)) is { } h0) return h0.Id;
        if (_npcs.Where(x => x.Scene == scene && Same(x.Name)).OrderBy(x => x.Role == "story" ? 1 : 0).ThenBy(x => x.Id).FirstOrDefault() is { } g0) return g0.Id;
        if (!_scenes.TryGetValue(scene, out SceneInfo? info)) { log.Add($"{story}: no scene {scene} for {name}"); return 0; }
        while (RetiredStoryNpcs.Contains(_nextStoryNpc) || _npcs.Any(x => x.Id == _nextStoryNpc) || hand.Any(x => x.Id == _nextStoryNpc)) _nextStoryNpc++;
        int id = _nextStoryNpc++;
        System.Numerics.Vector3 at;
        string where;
        if (PersonPin(scene, name, out System.Numerics.Vector3 pin, out string label))
        {
            // the server drops a generated NPC within 6 units of a hand-made one: step off the pin if one stands there
            System.Numerics.Vector3 spot = pin;
            bool Crowded(System.Numerics.Vector3 p) => hand.Any(h => h.Scene == scene && MathF.Abs(h.X - p.X) < 7f && MathF.Abs(h.Z - p.Z) < 7f)
                || _npcs.Any(x => x.Scene == scene && MathF.Abs(x.X - p.X) < 3f && MathF.Abs(x.Z - p.Z) < 3f);
            for (int ring = 1; ring <= 4 && Crowded(spot); ring++)
                foreach (int turn in Enumerable.Range(0, 8))
                {
                    float angle = turn * MathF.PI / 4f;
                    var next = new System.Numerics.Vector3(pin.X + 8f * ring * MathF.Cos(angle), 0f, pin.Z + 8f * ring * MathF.Sin(angle));
                    if (!Crowded(next)) { spot = next; break; }
                }
            at = info.Ground(spot.X, spot.Z, 0f);
            where = spot == pin ? $"position: the 0.70 world pin map2/{scene}.ini {label} [high]"
                : $"position: beside the 0.70 world pin map2/{scene}.ini {label} ({spot.X - pin.X:0}, {spot.Z - pin.Z:0} off: a hand-made NPC stands on it) [medium]";
        }
        else
        {
            at = FreeSpot(info, id);
            where = $"no world pin: position near the {info.Name} spawn [low]";
        }
        _npcs.Add(new NpcOut
        {
            Id = id, Scene = scene, Model = KnownPersonModels.TryGetValue((scene, name), out int seen) || CourtPersonModels.TryGetValue((scene, name), out seen) ? seen : StoryPersonModels[StableHash(name) % StoryPersonModels.Length], Name = name,
            X = R2(at.X), Y = R2(at.Y), Z = R2(at.Z), Greeting = "Ah, a captain. I have been waiting for someone like you.", Role = "story",
            Options = new List<OptionOut> { new() { Action = "Quests", Text = "Tasks" }, new() { Action = "Bye", Text = "Goodbye" } },
            Source = $"task.ini story {story} names '{name}' ({why}) [high]; {where}; model {(KnownPersonModels.ContainsKey((scene, name)) ? "from the BBO atlas (research-070/bbo/bbo_atlas_npcs_070.csv, same name key and place) [high]" : "[low]")}",
        });
        _storyNpcsCreated070++;
        return id;
    }

    /// <summary>A ruler who also grants titles keeps the model he has there (rules.json Nobility.Courts points at the story NPC).</summary>
    private static readonly Dictionary<(int Scene, string Name), int> CourtPersonModels = new() { [(1058001, "Imperial")] = 3201022 };

    /// <summary>
    /// Persons the 0.70 texts and the 0.70 map write differently: our name (task.ini, 2007 guides) to the map2 pin's name.
    /// The pin lookup goes by name, so without this row such a person has "no world pin". Najibu / Najipu (story 517: both in
    /// the Alexandria suburb), Ohitte / Osite (tasks 9506nn; the 2008 almanac 1.09 lists "Alexander suburb, Osite" as the
    /// giver of that quest's recipe), Albert / Albertus (story 516, Athens). The key goes into Source, so the BBO facing and model of the same key are taken too.
    /// </summary>
    private static readonly Dictionary<(int Scene, string Name), (string Pin, string Key)> PinSpellings = new()
    {
        [(1032999, "Najibu")] = ("Najipu", "IDName00005430"),
        [(1032999, "Ohitte")] = ("Osite", "IDName00005441"),
        [(1024001, "Albert")] = ("Albertus", "IDName00005393"),
    };

    /// <summary>A person's 0.70 world pin, also when the map spells him differently, and the words for Source.</summary>
    private bool PersonPin(int scene, string name, out System.Numerics.Vector3 pin, out string label)
    {
        bool other = PinSpellings.TryGetValue((scene, name), out var spelled);
        label = other ? $"'{spelled.Pin}' ({spelled.Key}, the map's spelling of {name})" : $"'{name}'";
        return ReadWorldChart(scene).TryGetValue(other ? spelled.Pin : name, out pin);
    }

    /// <summary>
    /// One man under two spellings: Coceres of Amsterdam, IDName00005282 "Coceres(Evaluation Master)", was the authenticator
    /// 28202 "Coseres" (StrategyWiki's spelling) and the story person 29248 at the same pin. The quests' id stays and takes over
    /// the authenticating; the other id leads to him (FormerIds). Runs after the BBO pass, so no id after them moves.
    /// </summary>
    private void MergeDoubledPersons070()
    {
        foreach ((int keep, int drop) in new[] { (29248, 28202) })
        {
            if (_npcs.FirstOrDefault(n => n.Id == keep) is not { } one || _npcs.FirstOrDefault(n => n.Id == drop) is not { } other || one.Scene != other.Scene) continue;
            foreach (ExtraOptionOut option in other.Extra ?? [])
                if ((one.Extra ??= []).All(o => o.Option != option.Option)) one.Extra.Add(option);
            one.Greeting = other.Greeting;
            (one.FormerIds ??= []).Add(drop);
            one.Source += $"; also {drop} '{other.Name}': {other.Source}";
            _npcs.Remove(other);
        }
    }

    /// <summary>Ids of story persons that turned out to be somebody else; never given again, so the ids after them stay.
    /// 29210: "Malouda" of story 517 is Maroondah at the port (29202).</summary>
    private static readonly HashSet<int> RetiredStoryNpcs = new() { 29210 };

    /// <summary>Models of persons BBO shows under the same name key within ten units of the 0.70 pin (bbo_atlas_npcs_070.csv).</summary>
    private static readonly Dictionary<(int Scene, string Name), int> KnownPersonModels = new()
    {
        [(1032001, "Dysseus")] = 3202043,
        [(1011001, "Leo")] = 3201069,
    };

    private int _storyNpcsCreated070;

    private void RebuildStoryChains070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "story-journal-070.json");
        if (!File.Exists(path) || !_client.Exists("ini/window/task.ini")) return;
        var tables = JsonSerializer.Deserialize<List<StoryTable070>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        Dictionary<int, string> raw = RawTaskTexts();
        List<HandNpc> hand = HandNpcs();
        var log = new List<string>();
        int chains = 0, before = 0, after = 0, fallbacks = 0, created0 = _storyNpcsCreated070;
        foreach (StoryTable070 table in tables.Where(t => t.Steps.Count > 0).OrderBy(t => t.Story))
        {
            int story = table.Story;
            string title = raw.TryGetValue(story, out string? t0) ? JournalMarkup.Plain(t0) : $"Story {story}";
            List<QuestOut> old = _quests.Where(q => q.Category == "Story" && (q.Id == story || q.Id / 10000 == story)).ToList();
            var oldByKey = new Dictionary<int, QuestOut>();
            foreach (QuestOut q in old)
                if (q.OfferKey is { } key && key.StartsWith("task:", StringComparison.Ordinal) && int.TryParse(key[5..], out int k)) oldByKey[k] = q;
            var missing = oldByKey.Keys.Where(k => table.Steps.All(s => s.Key != k)).ToList();
            if (missing.Count > 0) log.Add($"{story}: old steps {string.Join(",", missing)} not in the table (their pay goes to the last step)");
            List<int> journal = raw.Keys.Where(k => k / 10000 == story && k % 10000 >= 100 && k % 10000 < 9000).OrderBy(k => k).ToList();
            var absent = journal.Where(k => table.Steps.All(s => s.Key != k)).ToList();
            if (absent.Count > 0) log.Add($"{story}: journal steps {string.Join(",", absent)} missing from the table");

            int Person(string name, int scene, string why) => PlaceStoryPerson070(story, name, scene, why, hand, log);

            string Article(string spec, int key)
            {
                if (!spec.StartsWith("NEW:", StringComparison.Ordinal))
                {
                    string story = $"0.70 namelist {spec} '{NameOf(spec)}' (story article, task.ini {key}) [high: name]; photo, price [low]";
                    if (!KnownItem(spec)) EnsureItem(spec, 190101, 1000, "Task", 13, 1, story);
                    else if (!HandHasGoods(spec) && !HandHasProps(spec) && _goodsSources.GetValueOrDefault(spec)?.StartsWith("monster drop", StringComparison.Ordinal) == true)
                    {
                        // a research drop list made it first as a generic monster material (RU forum 2007: Abdallah drops Quality
                        // Brandy): the story still asks for it, so it stays the story's task article; the drop is kept
                        _goods[spec] = new GoodsOut { Photo = 190101, Price = 1000 };
                        _itemProps[spec] = new Dictionary<string, object> { ["Kind"] = 0, ["ItemType"] = 13, ["GoodsType"] = "Task", ["Weight"] = 1, ["Level"] = 1 };
                        _goodsSources[spec] = story + " | " + _goodsSources[spec];
                    }
                    return spec;
                }
                string name = spec[4..].Trim();
                // one article per name (De Silva's Purse is given at one step and carried on at the next)
                string article = _extraStrings.FirstOrDefault(kv => kv.Key.StartsWith("OVS", StringComparison.Ordinal) && kv.Value == name).Key ?? $"OVS{key}";
                EnsureItem(article, 190101, 1000, "Task", 13, 1, $"task.ini {key} names '{name}'; no 0.70 key names it: quest article [estimate]");
                _extraStrings[article] = name;
                return article;
            }

            // a story whose id another quest holds (Tasks.ini's Christmas quests 537, 539-542) starts with its first journal key
            bool idTaken = _quests.Any(q => q.Id == story && !old.Contains(q));
            if (idTaken) log.Add($"{story}: id held by '{_quests.First(q => q.Id == story).Name}': first step {table.Steps[0].Key}");
            int giver = table.Giver is { } g ? Person(g.Npc, g.Scene, "first step's giver") : 0;
            int giverScene = table.Giver?.Scene ?? 0;
            if (giver == 0) { log.Add($"{story}: no giver"); continue; }
            var built = new List<QuestOut>();
            int previous = giver;
            var met = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [table.Giver!.Npc] = giver };
            int n = table.Steps.Count;
            for (int i = 0; i < n; i++)
            {
                StoryStep070 s = table.Steps[i];
                int npc = Person(s.Npc, s.Scene, $"step {s.Key}");
                if (npc == 0) continue;
                if (s.OfferBy is { Length: > 0 } by && met.TryGetValue(by, out int speaker)) previous = speaker;
                met[s.Npc] = npc;
                string kind = s.Kind;
                string objective = kind;
                var q = new QuestOut
                {
                    Id = s.Id ?? (i == 0 && !idTaken ? story : s.Key), Name = $"{title} ({i + 1}/{n})", Kind = kind, Category = "Story",
                    Giver = previous, Target = npc, Count = Math.Max(1, s.Count),
                    Offer = s.Offer.Trim(), Done = s.Done.Trim(), OfferKey = null, DoneKey = null,
                    Skill = "SKILL_NAVIGATE",
                };
                switch (kind)
                {
                    case "Bring" when s.Requires is { Count: > 0 } wanted:
                        // several articles: every one must be carried; Count is the number of articles (ClientSession.Carried)
                        q.Requires = ParseStoryAmounts(wanted).Select(w => new QuestItemOut { Name = Article(w.Name, s.Key), Amount = w.Amount }).ToList();
                        q.Item = q.Requires[0].Name;
                        q.TargetName = q.Item;
                        q.Count = q.Requires.Count;
                        objective = "bring " + string.Join(", ", q.Requires.Select(r => $"{r.Amount} {NameOf(r.Name)}"));
                        break;
                    case "Bring":
                    case "Deliver":
                        if (string.IsNullOrWhiteSpace(s.Item)) goto default;
                        string item = Article(s.Item!, s.Key);
                        q.Item = item;
                        q.TargetName = item;
                        if (kind == "Deliver") q.GiveItems = new List<QuestItemOut> { new() { Name = item, Amount = q.Count } };
                        if (kind == "Bring" && s.Drop is { Length: > 0 } dropper)
                        {
                            List<int> scenes = _monsters.Where(m => Norm(m.Name) == Norm(dropper)).Select(m => m.Scene).Distinct().OrderBy(x => x).ToList();
                            if (scenes.Count == 0) log.Add($"{s.Key}: drop monster '{dropper}' not spawned");
                            q.Drops = new List<QuestDropOut> { new() { Item = item, Scenes = scenes.Count > 0 ? scenes : null, ChancePercent = 25 } };
                        }
                        objective = $"{kind.ToLowerInvariant()} {q.Count} {NameOf(item)}";
                        break;
                    case "Kill":
                        List<(string Name, int Amount)> kills = s.Targets is { Count: > 0 } kinds ? ParseStoryAmounts(kinds) : [(s.Target ?? "", q.Count)];
                        if (kills.Any(k => string.IsNullOrWhiteSpace(k.Name) || !KnownKillTarget(k.Name)))
                        {
                            log.Add($"{s.Key}: kill target '{string.Join(", ", kills.Select(k => k.Name))}' unknown: talk"); fallbacks++; goto default;
                        }
                        q.Giver = npc;
                        q.Target = 0;
                        q.TargetName = kills[0].Name;
                        if (kills.Count > 1)
                        {
                            q.Targets = kills.Select(k => new QuestItemOut { Name = k.Name, Amount = k.Amount }).ToList();
                            q.Count = kills.Sum(k => k.Amount);
                        }
                        objective = "kill " + string.Join(", ", kills.Select(k => $"{k.Amount} {k.Name}"));
                        if (s.Requires is { Count: > 0 } along)
                        {
                            q.Requires = ParseStoryAmounts(along).Select(w => new QuestItemOut { Name = Article(w.Name, s.Key), Amount = w.Amount }).ToList();
                            objective += ", bring " + string.Join(", ", q.Requires.Select(r => $"{r.Amount} {NameOf(r.Name)}"));
                        }
                        break;
                    case "Visit":
                        if (s.VisitScene is not int visit || !_scenes.ContainsKey(visit)) { log.Add($"{s.Key}: visit scene {s.VisitScene} unknown: talk"); fallbacks++; goto default; }
                        q.Giver = npc;
                        q.Target = 0;
                        q.Scene = visit;
                        q.TargetName = _scenes[visit].Name;
                        objective = $"visit {_scenes[visit].Name}";
                        break;
                    default:
                        q.Kind = "Talk";
                        objective = "talk";
                        break;
                }
                // a Kill/Visit step returns to its giver, who asked for it: the previous step ends there
                if (q.Kind is "Kill" or "Visit" && previous != npc)
                {
                    log.Add($"{s.Key}: {q.Kind} asked by {s.Npc}, but the previous step ends elsewhere: talk");
                    q.Kind = "Talk"; q.Giver = previous; q.Target = npc; q.Scene = null; q.TargetName = null; objective = "talk"; fallbacks++;
                }
                if (s.WaitDays > 0) { q.WaitDays = s.WaitDays; objective += $", {s.WaitDays} game day(s) after it was taken"; }
                if (s.Fee > 0) { q.Fee = s.Fee; objective += $", pay {s.Fee} silver"; }
                if (s.Gives is { Length: > 0 } gives) q.RewardItems = new List<QuestItemOut> { new() { Name = Article(gives, s.Key), Amount = 1 } };
                q.JournalKey = $"task:{s.Key}";
                q.Journal = raw.TryGetValue(s.Key, out string? line) ? JournalMarkup.Plain(line) : "";
                if (i == n - 1)
                {
                    List<int> endings = raw.Keys.Where(k => k / 10000 == story && k % 10000 >= 9000).OrderBy(k => k).ToList();
                    if (endings.Count > 0)
                    {
                        q.EndingKey = string.Join("|", endings.Select(k => $"task:{k}"));
                        q.Ending = JournalMarkup.Plain(string.Join(" ", endings.Select(k => raw[k])));
                    }
                }
                string place = _scenes.TryGetValue(s.Scene, out SceneInfo? sc) ? sc.Name : s.Scene.ToString();
                q.Source = $"task.ini {story} '{title}' step {s.Key} ({StoryJournalMark}: journal text word for word) [high: order, people, places]; "
                           + $"objective {objective} from the journal line [medium]{(s.Note is { Length: > 0 } note ? $" ({note})" : "")}; "
                           + $"{s.Npc} in {place} (story-journal-070.json) [high]; dialogue [written: from journal]";
                built.Add(q);
                previous = q.Kind is "Kill" or "Visit" ? q.Giver : q.Target;
            }
            if (built.Count == 0) continue;
            for (int i = 0; i + 1 < built.Count; i++) built[i].Next = built[i + 1].Id;
            built[0].Prerequisites = old.FirstOrDefault(q => q.Id == story)?.Prerequisites;
            SpreadStoryRewards(story, built, table.Steps, oldByKey, log);
            // a wait of its own (5430350) has no 0.70 line: the log shows its offer
            foreach (QuestOut q in built.Where(q => q.WaitDays > 0 && q.Journal is not { Length: > 0 })) (q.JournalKey, q.Journal) = (null, null);
            before += old.Count;
            after += built.Count;
            chains++;
            _storyStepCounts070[story] = (old.Count, built.Count, journal.Count);
            // a story built for the first time (401-415) goes before the first later story, not to the top of the list
            int at0 = old.Count > 0 ? _quests.IndexOf(old[0])
                : _quests.FindIndex(q => q.Category == "Story" && (q.Id > story && q.Id < 1000 || q.Id / 10000 > story) && q.Source.Contains(StoryJournalMark, StringComparison.Ordinal));
            if (at0 < 0) at0 = _quests.Count;
            foreach (QuestOut q in old) _quests.Remove(q);
            _quests.InsertRange(Math.Clamp(at0, 0, _quests.Count), built);
        }
        // story NPCs of the old chains that no quest uses any more (Gonzalezi in Athens and Venice, all of 504 in Genoa)
        var used = new HashSet<int>(_quests.SelectMany(q => new[] { q.Giver, q.Target }));
        int dropped = _npcs.RemoveAll(x => x.Role == "story" && !used.Contains(x.Id));
        _notes.Add($"story chains rebuilt from the 0.70 journal: {chains} chains, {before} -> {after} steps, {_storyNpcsCreated070 - created0} NPCs added at their real scene, "
                   + $"{dropped} unused story NPCs dropped, {fallbacks} objectives kept as talks" + (log.Count > 0 ? ": " + string.Join("; ", log) : ""));
    }

    /// <summary>"name*amount" entries (amount 1 when left out).</summary>
    private static List<(string Name, int Amount)> ParseStoryAmounts(IEnumerable<string> specs)
        => specs.Select(s => s.Split('*')).Select(p => (p[0].Trim(), p.Length > 1 && int.TryParse(p[1], out int n) ? n : 1)).ToList();

    /// <summary>Old and new step counts per rebuilt story (the audit's table).</summary>
    private readonly SortedDictionary<int, (int Before, int After, int Journal)> _storyStepCounts070 = new();

    /// <summary>
    /// Keeps a chain's pay as the last pass balanced it. Each old step stood for the journal steps from the one after the
    /// previous old step up to its own key (the steps after the last old step join the last one): a sourced pay stays on its
    /// key, a guessed pay is shared out over its steps by weight (talk 1, bring and visit 2, kill 3; reputation, amity and
    /// items on the segment's last step). Gates: a step keeps the old step's MinLevel. A story with no old steps gets small
    /// guessed pay [estimate].
    /// </summary>
    private void SpreadStoryRewards(int story, List<QuestOut> built, List<StoryStep070> steps, Dictionary<int, QuestOut> oldByKey, List<string> log)
    {
        int KeyOf(QuestOut q) => int.Parse(q.JournalKey![5..]);
        List<int> oldKeys = oldByKey.Keys.Where(k => built.Any(b => KeyOf(b) == k)).OrderBy(k => k).ToList();
        if (oldKeys.Count == 0)
        {
            for (int i = 0; i < built.Count; i++)
            {
                QuestOut q = built[i];
                bool last = i == built.Count - 1;
                q.Gold = last ? 1000 : 100 * StoryWeight(q.Kind);
                q.Experience = last ? 2000 : 300 * StoryWeight(q.Kind);
                q.Reputation = last ? 20 : 0;
                q.Source += "; rewards [estimate] (no earlier step to keep; small, slow-pace)";
            }
            return;
        }
        // segments: built steps up to and including each old key; the tail joins the last segment
        var segments = new List<(QuestOut Old, List<QuestOut> Steps)>();
        int from = 0;
        foreach (int key in oldKeys)
        {
            int to = built.FindIndex(b => KeyOf(b) == key);
            if (to < from) continue;
            segments.Add((oldByKey[key], built.GetRange(from, to - from + 1)));
            from = to + 1;
        }
        if (from < built.Count) segments[^1].Steps.AddRange(built.GetRange(from, built.Count - from));
        // old steps whose key the table lost: their pay rides on the last segment
        var orphans = oldByKey.Where(kv => !oldKeys.Contains(kv.Key)).Select(kv => kv.Value).ToList();
        foreach ((QuestOut o, List<QuestOut> seg) in segments)
        {
            var sources = new List<QuestOut> { o };
            if (ReferenceEquals(o, segments[^1].Old)) sources.AddRange(orphans);
            bool sourced = SourcedReward.IsMatch(o.Source) && !GuessedReward.IsMatch(o.Source);
            string why = Regex.Match(o.Source, @"rewards[^;]*").Value;
            QuestOut own = seg.FirstOrDefault(b => KeyOf(b) == KeyOfOld(o)) ?? seg[^1];
            QuestOut end = seg[^1];
            foreach (QuestOut b in seg)
            {
                b.MinLevel = o.MinLevel;
                b.MaxLevel = o.MaxLevel;
                b.Skill = o.Skill ?? b.Skill;
            }
            long gold = sources.Sum(x => (long)x.Gold), exp = sources.Sum(x => (long)x.Experience);
            if (sourced || seg.Count == 1)
            {
                // the sourced pay is the step's own (matched by its id): it stays on its journal key
                Pay(own, gold, exp);
                own.SkillRewards = Merge(sources.Select(x => x.SkillRewards));
                own.RewardTitle = o.RewardTitle;
                foreach (QuestOut b in seg.Where(b => b != own)) b.Source += $"; rewards: none of its own (the pay of {KeyOfOld(o)} is sourced and stays there)";
                own.Source += $"; {why} (kept on its journal key)";
            }
            else
            {
                int total = seg.Sum(b => StoryWeight(b.Kind));
                long gLeft = gold, eLeft = exp;
                foreach (QuestOut b in seg)
                {
                    long gs = b == end ? gLeft : gold * StoryWeight(b.Kind) / total, es = b == end ? eLeft : exp * StoryWeight(b.Kind) / total;
                    Pay(b, gs, es);
                    gLeft -= gs; eLeft -= es;
                    b.Source += $"; {why} (share of step {KeyOfOld(o)}'s pay over its {seg.Count} journal steps)";
                }
                end.SkillRewards = Merge(sources.Select(x => x.SkillRewards));
                end.RewardTitle = o.RewardTitle;
            }
            QuestOut tail = sourced ? own : end;
            tail.Reputation += sources.Sum(x => x.Reputation);
            tail.Amity += sources.Sum(x => x.Amity);
            List<QuestItemOut> items = sources.SelectMany(x => x.RewardItems ?? new List<QuestItemOut>()).ToList();
            if (items.Count > 0) (tail.RewardItems ??= new List<QuestItemOut>()).AddRange(items);
        }

        static void Pay(QuestOut q, long gold, long exp)
        {
            q.Gold = (int)Math.Min(int.MaxValue, gold);
            q.Experience = (int)Math.Min(int.MaxValue, exp);
        }
        static SortedDictionary<string, int>? Merge(IEnumerable<SortedDictionary<string, int>?> parts)
        {
            var merged = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var part in parts)
                foreach ((string k, int v) in part ?? new SortedDictionary<string, int>()) merged[k] = merged.GetValueOrDefault(k) + v;
            return merged.Count > 0 ? merged : null;
        }
        static int KeyOfOld(QuestOut o) => int.Parse(o.OfferKey![5..]);
    }
}
