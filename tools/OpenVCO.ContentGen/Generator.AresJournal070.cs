using System.Text.Json;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 27 Ares Warrior Alliance expeditions (60101-65602) that the title rule of Generator.Quests made Visit steps ("Go to the
/// Oslo Instance 0 and find out what is happening there"): an internal scene name and no real objective. Each has its own 0.70
/// journal step, task.ini &lt;id&gt;01 (two have three steps, 64502 and 65101), naming what to kill, sink or bring and where.
/// The table data/game/research-070/ares-journal-070.json gives each step its objective, read off the journal line and checked
/// against our spawns and loot (the 17173 table in the quest's Source names the same kinds), and a short offer and done line
/// written from the journal. Rewards stay as the research passes set them, on the expedition's last step.
/// Audit: docs/research/quest-journal-audit.md "Ares expeditions".
/// </summary>
public sealed partial class Generator
{
    private sealed class AresTable070
    {
        public int Id { get; set; }
        /// <summary>
        /// The 25 errands of 2026-12-25 (they were a guessed parcel to another master, or a wrong target): the last step keeps
        /// the task's id, pay and follow-ups, and the steps before it are new ids (StepOf). So a save that has the task open or
        /// done stays right. The expeditions before them number the other way round: the first step has the id.
        /// </summary>
        public bool KeepId { get; set; }
        /// <summary>Pay that replaces a wrong one, with its source.</summary>
        public AresReward070? Reward { get; set; }
        public List<StoryStep070> Steps { get; set; } = new();
        public List<string>? Notes { get; set; }
    }

    private sealed class AresReward070
    {
        public int? Gold { get; set; }
        public int? Experience { get; set; }
        public string? Skill { get; set; }
        public int? Reputation { get; set; }
        public int? Amity { get; set; }
        /// <summary>Articles added to the pay ("key*amount").</summary>
        public List<string>? Items { get; set; }
        /// <summary>The articles paid before belong to another task: only Items and OneOf are paid.</summary>
        public bool Clear { get; set; }
        /// <summary>One of these, as the captain chooses (the source gives a random one).</summary>
        public List<string>? OneOf { get; set; }
        public string Source { get; set; } = "";
    }

    private void ApplyAresReward070(QuestOut quest, AresReward070 pay)
    {
        string was = $"{quest.Gold} silver, {quest.Experience} {quest.Skill}, reputation {quest.Reputation}, amity {quest.Amity}";
        quest.Gold = pay.Gold ?? quest.Gold;
        quest.Experience = pay.Experience ?? quest.Experience;
        quest.Skill = pay.Skill ?? quest.Skill;
        quest.Reputation = pay.Reputation ?? quest.Reputation;
        quest.Amity = pay.Amity ?? quest.Amity;
        if (pay.Clear) (quest.RewardItems, quest.RewardChoice) = (null, null);
        if (pay.Items is { Count: > 0 } items)
            foreach ((string name, int amount) in ParseStoryAmounts(items))
            {
                if (!KnownItem(name) && _client.Name(name) == null) throw new FormatException($"Ares pay of {quest.Id}: {name} is no article");
                (quest.RewardItems ??= []).RemoveAll(i => i.Name == name);
                quest.RewardItems.Add(new QuestItemOut { Name = name, Amount = amount });
            }
        if (pay.OneOf is { Count: > 0 } choice)
        {
            foreach ((string name, int amount) in ParseStoryAmounts(choice))
            {
                if (!KnownItem(name) && _client.Name(name) == null) throw new FormatException($"Ares pay of {quest.Id}: {name} is no article");
                (quest.RewardItems ??= []).Add(new QuestItemOut { Name = name, Amount = amount, Choice = pay.Items is { Count: > 0 } ? true : null });
            }
            quest.RewardChoice = true;
        }
        quest.Source += $"; pay {pay.Source} (was {was}) (ares-journal-070.json)";
    }

    /// <summary>First step of a split expedition -&gt; its last step, where the rewards are paid (the drawing pass reads it).</summary>
    private readonly Dictionary<int, int> _rewardStep070 = new();

    private static readonly Regex ExpeditionVisit = new(@"objective: visit \d+ [^;|]*\(expedition title\) \[low\]");

    private static readonly Regex GuessedParcel = new(@"objective: deliver a parcel to [^;|]* \[low\]");

    private void ApplyAresJournal070()
    {
        string path = Path.Combine(_gameFolder, "research-070", "ares-journal-070.json");
        if (!File.Exists(path) || !_client.Exists("ini/window/task.ini")) return;
        var tables = JsonSerializer.Deserialize<List<AresTable070>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        Dictionary<int, string> raw = RawTaskTexts();
        List<HandNpc> hand = HandNpcs();
        var log = new List<string>();
        int done = 0, steps = 0, created0 = _storyNpcsCreated070;
        // the expeditions first, so the persons placed for them keep their ids
        foreach (AresTable070 table in tables.OrderBy(t => t.KeepId))
        {
            QuestOut? quest = _quests.FirstOrDefault(q => q.Id == table.Id && (q.Category == "Ares" || table.Steps.Count == 0));
            if (quest == null) { log.Add($"{table.Id}: no Ares quest"); continue; }
            if (table.Reward is { } pay) ApplyAresReward070(quest, pay);
            if (table.Steps.Count == 0) continue;
            int master = quest.Giver;
            int previous = master;
            var built = new List<QuestOut>();
            for (int i = 0; i < table.Steps.Count; i++)
            {
                StoryStep070 s = table.Steps[i];
                bool own = table.KeepId ? i == table.Steps.Count - 1 : i == 0;
                QuestOut q = own ? quest : new QuestOut
                {
                    Id = s.Id ?? s.Key, StepOf = table.KeepId ? table.Id : null, Name = quest.Name, Category = quest.Category, Skill = quest.Skill, MinLevel = quest.MinLevel,
                    MaxLevel = quest.MaxLevel, MinSkills = quest.MinSkills, AllianceGroup = quest.AllianceGroup,
                };
                int npc = s.Npc is "" or "master" ? master : PlaceStoryPerson070(table.Id, s.Npc, s.Scene, $"Ares {table.Id} step {s.Key}", hand, log);
                if (npc == 0) { log.Add($"{s.Key}: no NPC '{s.Npc}'"); break; }
                q.Scene = null; q.GiveItems = null; q.Drops = null; q.TravelTo = null; q.Requires = null; q.Targets = null; q.Item = null;
                q.Kind = s.Kind;
                q.Count = Math.Max(1, s.Count);
                string objective;
                switch (s.Kind)
                {
                    case "Kill":
                        List<(string Name, int Amount)> kills = s.Targets is { Count: > 0 } kinds ? ParseStoryAmounts(kinds) : [(s.Target ?? "", q.Count)];
                        // a battlefield ship of a region's rank band ("Cape of Good Hope Scorpion Raiding Ship") is spawned by the server, not listed here
                        foreach ((string name, _) in kills.Where(k => !KnownKillTarget(k.Name))) log.Add($"{s.Key}: kill target '{name}' not in the generator's lists (checked by QuestCompletability)");
                        if (npc != previous) log.Add($"{s.Key}: Kill asked by {s.Npc}, but the previous step ends elsewhere");
                        q.Giver = npc;
                        q.Target = 0;
                        q.TargetName = kills[0].Name;
                        if (kills.Count > 1) q.Targets = kills.Select(k => new QuestItemOut { Name = k.Name, Amount = k.Amount }).ToList();
                        q.Count = kills.Sum(k => k.Amount);
                        objective = "kill " + string.Join(", ", kills.Select(k => $"{k.Amount} {k.Name}"));
                        if (s.Requires is { Count: > 0 } along)
                        {
                            q.Requires = ParseStoryAmounts(along).Select(w => new QuestItemOut { Name = w.Name, Amount = w.Amount }).ToList();
                            objective += ", bring " + string.Join(", ", q.Requires.Select(r => $"{r.Amount} {NameOf(r.Name)}"));
                        }
                        if (s.Gives is { Length: > 0 } handed)
                            q.GiveItems = ParseStoryAmounts([handed]).Select(w => new QuestItemOut { Name = w.Name, Amount = w.Amount }).ToList();
                        if (s.ReturnNpc is { Length: > 0 } to)
                        {
                            q.ReturnNpc = to == "master" ? master : PlaceStoryPerson070(table.Id, to, s.ReturnScene, $"Ares {table.Id} step {s.Key}", hand, log);
                            if (q.ReturnNpc == 0) throw new FormatException($"Ares {s.Key}: no NPC '{to}' in {s.ReturnScene}");
                            objective += $", report to {(to == "master" ? "the alliance master" : to)}";
                        }
                        break;
                    case "Bring":
                        q.Giver = previous;
                        q.Target = npc;
                        if (s.Requires is { Count: > 0 } wanted)
                        {
                            q.Requires = ParseStoryAmounts(wanted).Select(w => new QuestItemOut { Name = w.Name, Amount = w.Amount }).ToList();
                            q.Item = q.Requires[0].Name;
                            q.Count = q.Requires.Count;
                            objective = "bring " + string.Join(", ", q.Requires.Select(r => $"{r.Amount} {NameOf(r.Name)}"));
                        }
                        else
                        {
                            q.Item = s.Item;
                            objective = $"bring {q.Count} {NameOf(s.Item ?? "")}";
                        }
                        q.TargetName = q.Item;
                        if (s.DropScenes is { Count: > 0 } scenes)
                            q.Drops = new List<QuestDropOut> { new() { Item = s.DropItem ?? q.Item!, Scenes = scenes, ChancePercent = s.DropChance } };
                        break;
                    case "Deliver":
                        q.Giver = previous;
                        q.Target = npc;
                        q.Item = s.Item;
                        q.TargetName = s.Item;
                        q.GiveItems = new List<QuestItemOut> { new() { Name = s.Item!, Amount = q.Count } };
                        objective = $"deliver {NameOf(s.Item ?? "")} to {s.Npc}";
                        break;
                    default:
                        q.Kind = "Talk";
                        q.Giver = previous;
                        q.Target = npc;
                        q.TargetName = null;
                        objective = $"talk to {(npc == master ? "the alliance master" : s.Npc)}";
                        break;
                }
                foreach (string item in new[] { q.Item }.Concat(q.Requires?.Select(r => r.Name) ?? []).Concat(q.GiveItems?.Select(g => g.Name) ?? []).OfType<string>())
                    if (!KnownItem(item))
                        EnsureItem(item, 190101, 1000, "Task", 13, 1, $"0.70 namelist {item} '{NameOf(item)}' (Ares expedition article, task.ini {s.Key}) [high: name]; photo, price [low]");
                q.Offer = s.Offer.Trim();
                q.Done = s.Done.Trim();
                q.OfferKey = null;
                if (s.OwnText || table.KeepId && table.Steps.Take(i).Any(b => b.Key == s.Key))
                    // the log shows the offer: the line tells an earlier step of this errand, or asks for something not built
                    (q.JournalKey, q.Journal) = (null, null);
                else
                {
                    q.JournalKey = $"task:{s.Key}";
                    q.Journal = raw.TryGetValue(s.Key, out string? line) ? JournalMarkup.Plain(line) : "";
                    if (q.Journal.Length == 0) log.Add($"{s.Key}: no journal line");
                }
                string why = $"objective from the 0.70 journal task.ini {s.Key} (ares-journal-070.json) [client]: {objective}"
                             + (s.Note is { Length: > 0 } note ? $" ({note})" : "") + "; dialogue [written: from journal]";
                if (own)
                    q.Source = GuessedParcel.IsMatch(q.Source) ? GuessedParcel.Replace(q.Source, why, 1) : ExpeditionVisit.IsMatch(q.Source) ? ExpeditionVisit.Replace(q.Source, why) : q.Source + "; " + why;
                else
                    q.Source = $"task.ini {table.Id} '{quest.Name}' step {s.Key} (Ares expedition, step {i + 1} of {table.Steps.Count}) [client]; " + why;
                built.Add(q);
                previous = q.Kind == "Kill" ? q.ReturnNpc ?? q.Giver : q.Target;
                steps++;
            }
            if (built.Count == 0) continue;
            if (table.KeepId)
            {
                if (built.Count != table.Steps.Count) throw new FormatException($"Ares {table.Id}: {built.Count} of {table.Steps.Count} steps built: " + string.Join("; ", log));
                // the errand begins where the task did; the task itself follows its last step before
                if (built.Count > 1)
                {
                    (built[0].Prerequisites, built[0].PrerequisiteAny) = (quest.Prerequisites, quest.PrerequisiteAny);
                    quest.Prerequisites = new List<int> { built[^2].Id };
                    quest.PrerequisiteAny = null;
                }
                for (int i = 0; i + 1 < built.Count; i++)
                {
                    built[i].Next = built[i + 1].Id;
                    if (i > 0) built[i].Prerequisites = new List<int> { built[i - 1].Id };
                    built[i].Source += $"; paid with the last step, {quest.Id}";
                }
                _quests.InsertRange(_quests.IndexOf(quest), built.Take(built.Count - 1));
            }
            else if (built.Count > 1)
            {
                // the rewards and the follow-up belong to the end of the expedition
                QuestOut first = built[0], last = built[^1];
                (last.Gold, last.Experience, last.Reputation, last.Amity, last.RewardItems, last.SkillRewards, last.RewardTitle, last.Next)
                    = (first.Gold, first.Experience, first.Reputation, first.Amity, first.RewardItems, first.SkillRewards, first.RewardTitle, first.Next);
                (first.Gold, first.Experience, first.Reputation, first.Amity, first.RewardItems, first.SkillRewards, first.RewardTitle) = (0, 0, 0, 0, null, null, null);
                first.Source += $"; rewards: paid on the last step {last.Id}";
                last.Source += $"; rewards of {first.Id} (sourced, see {first.Id})";
                for (int i = 0; i + 1 < built.Count; i++) built[i].Next = built[i + 1].Id;
                _rewardStep070[first.Id] = last.Id;
                // a quest that waited for the expedition waits for its last step
                foreach (QuestOut other in _quests)
                {
                    if (other.Prerequisites?.Contains(first.Id) == true) other.Prerequisites = other.Prerequisites.Select(p => p == first.Id ? last.Id : p).ToList();
                    if (other.PrerequisiteAny?.Contains(first.Id) == true) other.PrerequisiteAny = other.PrerequisiteAny.Select(p => p == first.Id ? last.Id : p).ToList();
                }
                _quests.InsertRange(_quests.IndexOf(first) + 1, built.Skip(1));
            }
            done++;
        }
        _notes.Add($"Ares expeditions from the 0.70 journal: {done} quests, {steps} steps, {_storyNpcsCreated070 - created0} NPCs added at their 0.70 pins"
                   + (log.Count > 0 ? ": " + string.Join("; ", log) : ""));
    }
}
