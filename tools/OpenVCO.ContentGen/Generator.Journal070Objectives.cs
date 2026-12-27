using System.Numerics;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;

namespace OpenVCO.ContentGen;

/// <summary>
/// Journal round 5 (Dec 2026): level gates as objectives, curated objectives of steps whose text the parser cannot read
/// (each with its source), monsters the journal names but nobody spawned, and drops of quest articles nobody sells.
/// </summary>
public sealed partial class Generator
{
    /// <summary>Journal texts by quest id (category, caption, requirement, story): the talk-only dump and the overrides read them.</summary>
    private readonly Dictionary<int, (string Category, string Caption, string Plain, string Story)> _journalTexts = new();

    /// <summary>Names of server-only articles (no client key names them) written to strings.json beside the namelist.</summary>
    private readonly SortedDictionary<string, string> _extraStrings = new(StringComparer.Ordinal);

    /// <summary>Kill steps whose monsters stand in a curated scene (not the go-to link's or the giver's).</summary>
    private readonly Dictionary<int, int> _questSpawnScenes = new();

    /// <summary>Level steps: PROFESSION (the highest skill) or TOTAL (all skill levels added).</summary>
    private readonly Dictionary<int, string> _levelScopes = new();

    // ---------------------------------------------------------------- level gates

    /// <summary>
    /// A requirement that is a level the character must reach: "Reached Level 40", "Your class level reached level 55",
    /// "Your profession level has reached level 20", "Required Profession Level 28+" (the profession level: the highest skill,
    /// as MinLevel reads it) or "Character skill poins shall reach 300", "the number of your character's abilities should
    /// reach 1100" (the total of all skill levels) [medium: the client's words; reading of "level" as MinLevel's].
    /// </summary>
    private static (int Level, string Scope)? GateLevel(string plain)
    {
        Match total = Regex.Match(plain, @"skill poin\w*\s+shall reach (\d+)|number of your character's abilities should reach (\d+)", RegexOptions.IgnoreCase);
        if (total.Success) return (Number(total.Groups[1].Success ? total.Groups[1].Value : total.Groups[2].Value), "TOTAL");
        Match level = Regex.Match(plain, @"^(?:Reached Level (\d+)|Your (?:profession|professon|class) level (?:has reached|has to reach|reached)(?: level)? (\d+)|Required Profession Level (\d+))", RegexOptions.IgnoreCase);
        if (!level.Success) return null;
        int value = Number(level.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value);
        return value is > 1 and <= 120 ? (value, "PROFESSION") : null;
    }

    // ---------------------------------------------------------------- names

    /// <summary>Normalised names of every monster and creature the content places or models (for QuestNames matching).</summary>
    private IEnumerable<string> KillableNames() => MonsterNames().Concat(NamelistCreatures().Keys);

    private Dictionary<string, string>? _namelistCreatures;

    /// <summary>
    /// Fighting creatures the 0.70 namelist names that may have no model or spawn yet: the dungeon and event monsters
    /// IDName00005100-5130 ("Lord of Pharaoh"), 6831-6836 ("Small Wildman", "Reykjavik Monster", "Imperial's Grave Robber"),
    /// the guardians 13248-13249 and the 0.70 FightNpc keys. Normalised name -&gt; key.
    /// </summary>
    private Dictionary<string, string> NamelistCreatures()
        => _namelistCreatures ??= _client.Names
            .Where(kv => Regex.IsMatch(kv.Key, @"^(?:IDName0000(?:51[0-3]\d|683[1-6])|IDName0001324[89]|IDNAME_FightNpc\d+|FightNpc\d+)$", RegexOptions.IgnoreCase)
                         && Regex.IsMatch(kv.Value, "^[A-Z]") && !Regex.IsMatch(kv.Value, @"\b(?:Officer|Skeleton|Ship)\b"))
            .GroupBy(kv => Norm(kv.Value)).ToDictionary(g => g.Key, g => g.OrderBy(kv => kv.Key, StringComparer.Ordinal).First().Key);

    private HashSet<string>? _seaClassNames;

    /// <summary>Sea NPC classes of the namelist ("jackal armed ship", "steel tooth raiding ship"), normalised.</summary>
    private HashSet<string> SeaClassNames()
        => _seaClassNames ??= _client.Names.Values.Select(Norm)
            .Where(n => Regex.IsMatch(n, @"^[a-z]+(?: [a-z]+)? (?:armed|raiding|smuggling|pirate) ship$")).ToHashSet();

    /// <summary>Server-only articles (the journal names them, no client key does): normalised name -&gt; (key, name, source).</summary>
    private static readonly Dictionary<string, (string Key, string Name, string Source)> ServerArticles = new()
    {
        ["golden trophy"] = ("OVQ070001", "Golden Trophy", "Tasks.ini [-141] 'Collect 100 golden trophies' [high: name]; no client key names it: server key, generic photo 190101 [server]"),
    };

    /// <summary>A server-only article by normalised name (registered on first use), or null.</summary>
    private string? JournalArticle(string norm)
    {
        if (!ServerArticles.TryGetValue(norm, out var article) && !(norm.EndsWith("ies") && ServerArticles.TryGetValue(norm[..^3] + "y", out article))) return null;
        EnsureItem(article.Key, 190101, 1000, "Task", 13, 1, article.Source);
        _extraStrings[article.Key] = article.Name;
        return article.Key;
    }

    // ---------------------------------------------------------------- curated objectives

    /// <summary>Also: articles a Kill step asks to bring along ("key*count; ..."); Sailors: sailors aboard at hand-in.</summary>
    private sealed record Curated070(int Id, string Kind, string Spec, string Source, int Scene = 0, string? Reward = null, int Gold = 0, int Model = 0,
        string? Also = null, int Sailors = 0);

    /// <summary>Stand-in bodies for curated monsters no model or namesake fits [low].</summary>
    private readonly Dictionary<string, (int Model, string Why)> _curatedBodies = new();

    /// <summary>
    /// Steps whose requirement the parser cannot read but whose objective the client text names (caption, story or a
    /// translation variant). Spec: "key*count; ..." for Bring (keys), "Name*count; ..." for Kill. Scene: where a Kill step's
    /// monsters stand when nobody places them.
    /// </summary>
    private static readonly Curated070[] JournalOverrides070 =
    {
        new(12, "Bring", "IDName00004591*60", "'Impure mine, 60' = 60 Impure Mineral (IDName00004591) [medium]"),
        new(17, "Bring", "propDJ3001*1", "'Demand: Stone of Wind': the caption's May 1st stone 'Wild Stone' propDJ3001 [high: caption]"),
        new(18, "Bring", "propDJ3002*1", "caption 'Silver Stone' = propDJ3002 [high]"),
        new(19, "Bring", "propDJ3003*1", "caption 'Fire Stone' = propDJ3003 [high]"),
        new(20, "Bring", "propDJ3004*1", "caption 'Power Stone' = propDJ3004 [high]"),
        new(21, "Bring", "propDJ3005*1", "caption 'Bronze Stone' = propDJ3005 [high]"),
        new(22, "Bring", "propDJ3006*1", "caption 'Nature Stone' = propDJ3006 [high]"),
        new(23, "Bring", "propDJ3007*1", "caption 'Forest Stone' = propDJ3007 [high]"),
        new(24, "Bring", "propDJ3008*1", "caption 'Sea Stone' = propDJ3008 [high]"),
        new(25, "Bring", "propDJ3009*1", "caption 'Steel Stone' = propDJ3009 [high]"),
        new(26, "Bring", "propDJ3010*1", "caption 'Silk Stone' = propDJ3010 [high]"),
        new(27, "Bring", "propDJ3011*1", "caption 'Black Stone' = propDJ3011 [high]"),
        new(28, "Bring", "propDJ3012*1", "caption 'Sunlight Stone' = propDJ3012 [high]"),
        new(42, "Bring", "IDName_Tw0132*20", "'barter 20 baskets of algae' = Helical algae (IDName_Tw0132, a trade good sold in baskets) [medium]"),
        new(80, "Bring", "propDJ3116*50; propDJ3117*50", "'trade for 50 Golden bills and 50 Silver bills' (propDJ3116/3117) [high]"),
        new(81, "Bring", "IDName00013032*1; IDName00013036*1; IDName00013040*1", "'Ragingflame / Windstorm / Divine-power Neptune Figurehead' = the namelist's '... Poseidon Image' [medium: translation variant]"),
        new(92, "Bring", "@Level 1 Cloth*10; @Level 2 Cloth*10; @Level 3 Cloth*10; @Level 4 Cloth*10; @Level 5 Cloth*10; @Level 6 Cloth*10; @Level 7 Cloth*10; @Level 8 Cloth*10; @Level 9 Cloth*10; @Level 10 Cloth*10", "'Submit 10 each of Level 1 Cloth through Level 10 Cloth' [high]"),
        new(141, "Bring", "OVQ070001*100", "'Collect 100 golden trophies' [high: text]; server-only article"),
        new(248, "Bring", "IDName00003479*24", "'Submit 24 Stramonium'; the story says 'Bring me 24 Datura back from Muscat' = Datura IDName00003479 [high]"),
        new(615, "Kill", "Bellwether*5", "story: 'A group of Bellwethers have appeared in the Suburb of Athens. Please go to kill 5 of them' [high]"),
        new(628, "Bring", "IDName00003846*10", "story: 'collect Level 1 Wood to compound 10 Level 1 Timber' (IDName00003846) [high]"),
        new(629, "Bring", "IDName00003823*10", "story: 'collect Iron Ore to compound 10 Pig Iron' (IDName00003823) [high]"),
        new(630, "Kill", "Anubis*1", "story: 'Head for the Pyramid to kill 1 Anubis' [high]"),
        new(774, "Bring", "IDName00003464*20", "'Submit 20 boxes of classy silk' = the trade good Silk (IDName00003464) [low]"),
        new(787, "Kill", "Small Wildman*10", "story: 'Enter Rain Forest Relic to defeat the Small Wildmen!' (namelist IDName00006832 'Small Wildman') [high: name]; count [server]", 1602101, Model: 3324089),
        new(794, "Kill", "Reykjavik Monster*10", "story: 'in Reykjavik there are many huge monsters ... We must kill them' (namelist IDName00006835 'Reykjavik Monster') [high: name]; count [server]", 1004999, Model: 3321301),
        new(795, "Kill", "Imperial's Grave Robber*10", "story: the Robbers 'hided in the suburb of Beijing City' = namelist IDName00006836 'Imperial's Grave Robber' [medium]; count [server]", 1058999),
        new(823, "Bring", "@Level 1 Cloth*10; @Level 2 Cloth*10; @Level 3 Cloth*10", "story: 'You can exchange 10 Level 1 Cloth, 10 Level 2 Cloth and 10 Level 3 Cloth for 30 Level 4 Cloth' [high]", Reward: "@Level 4 Cloth*30"),
        new(741, "Learn", "ANY*1", "NewTask-1-741-N 'Learn a skill from the Skill Tutor, then report to the Profession Mentor' = a lesson at a Skill Tutor after accepting [high]; was a plain talk (rc10 onboarding check)"),
        new(748, "Skill", "SKILL_HAND*1", "NewTask-1-748-N 'Go to find the Skill Tutor and learn Bare-handed Fighting' [high]; Bare-handed Fighting is a starting skill here (rules.json InitialSkills), so it is met at once [server]"),
        new(759, "Bring", "IDName00003584*1", "NewTask-1-759-N 'buy 1 Grappling Hook' from the Shipyard Boss in the Athens Port (IDName00003584) [high]; was a plain talk"),
        new(764, "Bring", "IDName00004391*1", "NewTask-1-764-N 'Find the Alchemist and buy 1 Ordinary letter paper' (IDName00004391) [high]; was a plain talk"),
        // The Profession Mentor chain asks for everything its 0.70 text names (rc10 "chain completable"); the parser kept one part.
        new(761, "Kill", "Coyote*10; Jackal*10; Wild wolf*10", "NewTask-1-761-N 'kill 10 Coyotes, 10? Jackals and 10 Wild wolves' (the '10?' a garbled 10; the Tasks.ini offer: 'slay 10 wolves of each kind') [high]; was 1 Jackal"),
        new(742, "Kill", "Turtle*1", "NewTask-1-742-N 'kill 1 Turtle, and then kill Crabs to collect 5 Crab Pincers' (IDName00004658, the crabs' 17173 drop 100% x1-2) [high]; was the turtle only", Also: "IDName00004658*5"),
        new(745, "Kill", "Goat*1; Bellwether*1", "NewTask-1-745-N 'kill the Goat, Bellwether and collect 5 Fine Wool and 10 Wool' (IDName00000250, IDName00000248: goat and bellwether drops) [high]; was the kills only", Also: "IDName00000250*5; IDName00000248*10"),
        new(747, "Bring", "IDName00003397*1; IDName_CJ002141*1; IDName00003703*1", "NewTask-1-747-N 'Inferior Pickaxe, Level 1 Mould from the Blacksmith, 1 Inferior Sewing Kit from the Tailor' (IDName00003703) [high]; was without the sewing kit"),
        new(751, "Bring", "IDName00004590*1000", "NewTask-1-751-N 'buy 1000 Provisions and recruit 50 sailors' [high]; the sailors: aboard at hand-in, at most what the ship holds [server]; was the provisions only", Sailors: 50),
        new(753, "Bring", "IDName00003413*5; IDName00003423*5", "NewTask-1-753-N 'buy 5 boxes of Wheat and 5 boxes of mutton' at the Alexandria Trader (IDName00003413, IDName00003423) [high]; was the mutton only"),
        new(755, "Deposit", "SILVER*1", "NewTask-1-755-N 'Find the Bank Clerk to deposit at least 1 Silver Coin' = 1 silver kept in the bank (QuestKind.Deposit) [high]; was 'pay 1 silver' carried"),
        new(756, "Bring", "IDName00000333*400; IDName00004052*1", "NewTask-1-756-N 'buy 400 Cannon Balls, 1 Ship Armour and 70 cannons' from the Athens Port Shipyard Boss [high]; Level 1 Ship Armour (IDName00004052) on the shipyard shelf again; the balls and the armour count aboard (magazine, fitted) and stay there; the 70 cannons are left out: no ship a novice sails has 70 gun ports, and NewTask-1-756-B lists 400 Cannon Balls and 70 Cannons among the rewards [medium]; was without the cannon balls"),
        new(758, "Skill", "US_HOOK*1", "'Ask the Skill Tutor to improve grappling of Sea Battle to at least level 1' = the stunt Grappling (US_HOOK) learned [high]"),
        new(830, "Bring", "IDName00003492*5", "story: 'national features of paintings. I need 5 ... go to Algiers Exchange to buy them' = 5 Oil Painting (IDName00003492, a trade good) [medium]"),
        new(831, "Bring", "cbtsp1*6", "story: 'bring me 6 Metal Board Treasure Map Pieces, I will give you 500 thousand silver coins' (cbtsp1) [high]", Gold: 500_000),
        new(832, "Bring", "cbtsp3*6", "story: '6 Old Scroll Treasure Map Pieces' (cbtsp3) for 500 thousand silver [high]", Gold: 500_000),
        new(833, "Bring", "cbtsp2*6", "story: '6 Slate Treasure Map Pieces' (cbtsp2) for 500 thousand silver [high]", Gold: 500_000),
        new(834, "Bring", "cbtsp4*6", "story: '6 Parchment Treasure Map Pieces' (cbtsp4) for 500 thousand silver [high]", Gold: 500_000),
        new(844, "Bring", "cbtsp5*10", "story: 'Collect 10 Open-sea Treasure Map fragments' = 'Treasure Map Pieces in Open Sea' (cbtsp5) [medium]"),
        new(845, "Bring", "OceanTreasureMap1*1", "story: 'Compound 1 Level 1 Open-sea Treasure Map' = 'Level 1 Treasure Map in Open Sea' (OceanTreasureMap1) [medium]"),
        new(853, "Kill", "Guarding Elftiger*3", "story: 'a monster Guarding Elftiger sometimes on Ulleung. Would you go to kill 3 of them?' (namelist IDName00013249) [high]", 1060999),
        new(878, "Kill", "Lord of Pharaoh*1", "story: 'locate Lord of Pharaoh to kill him' (namelist IDName00005119) [high: name]; placed on the Pyramid's top level (the text finds him by a land treasure map) [low]", 1032022),
        new(880, "Kill", "Guardian Beast*1", "story: 'Go to Imperial Mausoleum and kill Guard Beast' = the mausoleum's Guardian Beast [high]"),
    };

    /// <summary>Applies &lt;see cref="JournalOverrides070"/&gt;; returns how many steps changed.</summary>
    private int ApplyJournalOverrides070()
    {
        int changed = 0;
        foreach (Curated070 entry in JournalOverrides070)
        {
            if (Quest(entry.Id) is not { } quest || !_journalTexts.ContainsKey(entry.Id)) continue;
            var parts = new List<QuestItemOut>();
            foreach (string part in entry.Spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] pair = part.Split('*');
                string name = pair[0].Trim();
                int count = pair.Length > 1 ? Number(pair[1]) : 1;
                if (entry.Kind == "Skill") parts.Add(new QuestItemOut { Name = name, Amount = Math.Max(1, count) });
                else if (entry.Kind == "Bring")
                {
                    string? key = name.StartsWith('@') ? KeyOf(name[1..]) : name;
                    if (key == null || (_client.Name(key) == null && !_extraStrings.ContainsKey(key) && JournalArticle(Norm(NameOfServerArticle(key))) == null)) { parts.Clear(); break; }
                    if (!KnownItem(key)) EnsureItem(key, 190101, 1000, "Task", 13, 1, $"0.70 namelist {key} '{NameOf(key)}' (quest article) [high: name]; photo, price [low]");
                    parts.Add(new QuestItemOut { Name = key, Amount = Math.Max(1, count) });
                }
                else parts.Add(new QuestItemOut { Name = name, Amount = Math.Max(1, count) });
            }
            if (parts.Count == 0) { _notes.Add($"journal override {entry.Id}: an article did not resolve, left as parsed"); continue; }
            // A talk step's report NPC becomes the turn-in of the objective (Kill and Level steps return to their giver).
            if (quest.Kind is "Talk" or "Level" && entry.Kind is "Kill" or "Skill" or "Learn" or "Deposit" && quest.Target != 0) quest.Giver = quest.Target;
            quest.Kind = entry.Kind;
            quest.Targets = null; quest.Requires = null; quest.Item = null;
            if (entry.Sailors > 0) quest.Sailors = entry.Sailors;
            if (entry.Kind == "Skill")
            {
                // QuestDefinition.Skill is the objective; the experience reward moves to SkillRewards.
                if (quest.Experience > 0) (quest.SkillRewards ??= new SortedDictionary<string, int>())[quest.Skill ?? "PROFESSION"] = quest.Experience;
                quest.Experience = 0;
                quest.Skill = parts[0].Name;
                quest.Count = parts[0].Amount;
                quest.Target = 0;
                quest.TargetName = parts[0].Name;
            }
            else if (entry.Kind == "Deposit")
            {
                // silver kept in the bank (QuestKind.Deposit); nothing is paid
                quest.Target = 0;
                quest.TargetName = null;
                quest.Count = parts[0].Amount;
                quest.Fee = null;
            }
            else if (entry.Kind == "Learn")
            {
                // a lesson at a Skill Tutor (QuestKind.Learn): the skill to learn, or any ("ANY")
                quest.Target = 0;
                quest.TargetName = parts[0].Name == "ANY" ? "" : parts[0].Name;
                quest.Count = parts[0].Amount;
            }
            else if (entry.Kind == "Kill")
            {
                quest.Target = 0;
                quest.TargetName = parts[0].Name;
                quest.Count = parts.Sum(p => p.Amount);
                if (parts.Count > 1) quest.Targets = parts;
                if (entry.Scene != 0 && _scenes.ContainsKey(entry.Scene)) _questSpawnScenes[entry.Id] = entry.Scene;
                if (entry.Model != 0 && _creatures.TryGetValue(entry.Model, out CreatureOut? stand))
                    _curatedBodies[Norm(parts[0].Name)] = (entry.Model, $"model {entry.Model} ({stand.Name}) as a stand-in body [low]");
                if (entry.Also is { } also)
                    quest.Requires = also.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(p => p.Split('*')).Select(p => new QuestItemOut { Name = p[0], Amount = Math.Max(1, Number(p[1])) }).ToList();
            }
            else
            {
                if (quest.Target == 0) quest.Target = quest.Giver;
                quest.Item = parts[0].Name; quest.TargetName = parts[0].Name;
                if (parts.Count == 1) quest.Count = parts[0].Amount;
                else { quest.Requires = parts; quest.Count = parts.Count; }
            }
            if (entry.Reward is { } reward && reward.Split('*') is { Length: 2 } r && (r[0].StartsWith('@') ? KeyOf(r[0][1..]) : r[0]) is { } prize)
                (quest.RewardItems ??= new List<QuestItemOut>()).Add(new QuestItemOut { Name = prize, Amount = Number(r[1]) });
            if (entry.Gold > 0) quest.Gold = Math.Max(quest.Gold, entry.Gold);
            quest.Source = Regex.Replace(quest.Source, @"; objective '[^']*' parsed[^;]*", "") + $"; objective curated ({entry.Kind.ToLowerInvariant()} {(entry.Kind == "Deposit" ? $"{parts[0].Amount} silver" : string.Join(", ", parts.Select(p => $"{p.Amount} {NameOf(p.Name)}")))}{(quest.Kind == "Kill" && quest.Requires is { Count: > 0 } along ? ", bring " + string.Join(", ", along.Select(p => $"{p.Amount} {NameOf(p.Name)}")) : "")}{(entry.Sailors > 0 ? $", {entry.Sailors} sailors aboard" : "")}): {entry.Source}";
            changed++;
        }
        return changed;
    }

    private string NameOfServerArticle(string key) => ServerArticles.Values.FirstOrDefault(a => a.Key == key).Name ?? key;

    // ---------------------------------------------------------------- monsters nobody places

    /// <summary>
    /// The model for a journal monster nobody places: the creature of that name, a known monster QuestNames matches, the known
    /// monster sharing most name words (the last word counting double: "Imperial's Grave Robber" -&gt; a Grave Robber), else the
    /// tallest creature of the scene's monsters [low: a stand-in body].
    /// </summary>
    private (int Model, string Why)? NearestModel(string name, int sceneId)
    {
        string n = Norm(name);
        if (_curatedBodies.TryGetValue(n, out var curated)) return curated;
        CreatureOut? creature = _creatures.Values.Where(c => c.NameSource != "none" && Norm(c.Name) == n).OrderBy(c => c.Model).FirstOrDefault();
        if (creature != null) return (creature.Model, $"creature model {creature.Model} ({creature.NameSource})");
        MonsterOut? same = _monsters.Where(m => QuestNames.Matches(name, m.Name)).OrderBy(m => m.Id).FirstOrDefault();
        if (same != null) return (same.Model, $"model {same.Model} of the {same.Name} (same name)");
        string[] words = Regex.Split(n, " ").Where(w => w.Length > 2 && w is not ("the" or "of" or "imperial" or "small" or "big" or "giant")).ToArray();
        // Shared words, the head noun (last word) counting double, fewer extra words first: "Mayan Grave Robber" before
        // "Grave Robber Leader Dante's skeleton".
        var scored = _monsters.Select(m => (m, words: Norm(m.Name).Split(' ')))
            .Select(x => (x.m, extra: x.words.Length, score: words.Count(w => x.words.Contains(w)) + (words.Length > 0 && x.words[^1] == words[^1] ? 1 : 0)))
            .Where(x => x.score > 0).OrderByDescending(x => x.score).ThenBy(x => x.extra).ThenBy(x => x.m.Id).FirstOrDefault();
        if (scored.m != null) return (scored.m.Model, $"model {scored.m.Model} of the {scored.m.Name} (shares the name words) [low]");
        var tallest = _monsters.Where(m => m.Scene == sceneId).Select(m => (m, h: _creatures.TryGetValue(m.Model, out CreatureOut? c) ? c.Height ?? 0f : 0f))
            .OrderByDescending(x => x.h).ThenBy(x => x.m.Id).FirstOrDefault();
        if (tallest.m != null) return (tallest.m.Model, $"model {tallest.m.Model} of the {tallest.m.Name}, the tallest creature of scene {sceneId} [low]");
        // A humanoid for a named person or band nobody else resembles.
        if (_creatures.ContainsKey(3324018)) return (3324018, "pirate swordsman model 3324018 (humanoid stand-in) [low]");
        return null;
    }

    // ---------------------------------------------------------------- quest-article drops

    private Dictionary<int, NewTaskEntry> _newTasks070 = new();
    private string _journalNote = "";

    /// <summary>After the 0.70 loot tables: quest-article drops, the journal note and the talk-only dump (OPENVCO_JOURNAL_DUMP).</summary>
    private void FinishJournal070()
    {
        if (_journalTexts.Count == 0) return;
        int drops = AddQuestDrops070(_newTasks070);
        var final = _quests.Where(q => _journalTexts.ContainsKey(q.Id)).GroupBy(q => q.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}");
        _notes.Add($"{_journalNote}; final {string.Join(", ", final)}; {drops} quest-article drops)");
        if (Environment.GetEnvironmentVariable("OPENVCO_JOURNAL_DUMP") is { Length: > 0 } dump)
            File.WriteAllLines(dump, _quests.Where(q => q.Kind == "Talk" && _journalTexts.ContainsKey(q.Id))
                .Select(q => (q, t: _journalTexts[q.Id])).Select(p => $"{p.q.Id}\t{p.t.Category}\t{p.t.Caption}\t{p.t.Plain}\t{p.t.Story}"));
    }

    /// <summary>
    /// Quest articles nobody sells, crafts, gathers, loots or hands out (journal articles of type "Task") drop while their
    /// Bring step is open: 25 % per kill from the monsters of the step's place (its go-to link's or the giver's place; any land
    /// monster when that place has none) [server: obtaining rule; the original's sources are mostly unknown].
    /// </summary>
    private int AddQuestDrops070(Dictionary<int, NewTaskEntry> newTasks)
    {
        var handedOut = _quests.SelectMany(q => (q.RewardItems ?? new List<QuestItemOut>()).Concat(q.GiveItems ?? new List<QuestItemOut>())).Select(i => i.Name).ToHashSet();
        var looted = _lootTables.Values.SelectMany(t => t).Select(d => d.Item).ToHashSet();
        // Gathered (fish, crops, ores), crafted or sold articles have their own source.
        looted.UnionWith(_nodes.SelectMany(n => n.Yields).Select(y => y.Item));
        looted.UnionWith(_recipes.Select(r => r.Name));
        looted.UnionWith(AllNpcs().SelectMany(n => n.Goods ?? new List<string>()));
        looted.UnionWith(_npcs.Where(n => n.Shop != null).SelectMany(n => n.Shop!.Values.SelectMany(v => v)));
        bool IsTaskArticle(string key) => _itemProps.TryGetValue(key, out var props) && props.TryGetValue("GoodsType", out object? type) && type as string == "Task"
                                          && !handedOut.Contains(key) && !looted.Contains(key);
        int added = 0;
        foreach (QuestOut quest in _quests.Where(q => q.Kind == "Bring" && _journalTexts.ContainsKey(q.Id)).OrderBy(q => q.Id))
        {
            var wanted = (quest.Requires ?? new List<QuestItemOut> { new() { Name = quest.Item ?? "" } }).Select(i => i.Name).Where(k => k.Length > 0 && IsTaskArticle(k)).Distinct().ToList();
            if (wanted.Count == 0) continue;
            string raw = newTasks.TryGetValue(quest.Id, out NewTaskEntry? nt) ? nt.N + " " + nt.T : "";
            int linked = GoLinks(raw).Select(l => l.Scene).FirstOrDefault(s => s != 0);
            int giverScene = AllNpcs().Where(n => n.Id == quest.Giver).Select(n => n.Scene).FirstOrDefault();
            string place = PlaceOfScene(linked != 0 ? linked : giverScene);
            List<int> scenes = _monsters.Where(m => _scenes.TryGetValue(m.Scene, out SceneInfo? s) && s.Place == place && s.Kind is "suburb" or "island" or "instance" or "dock")
                .Select(m => m.Scene).Distinct().OrderBy(s => s).ToList();
            quest.Drops = wanted.Select(key => new QuestDropOut { Item = key, Scenes = scenes.Count > 0 ? scenes : null, ChancePercent = 25 }).ToList();
            quest.Source += $"; {string.Join(", ", wanted.Select(NameOf))} drop{(wanted.Count == 1 ? "s" : "")} 25 % while the step is open from monsters of {(scenes.Count > 0 ? place : "any land scene")} [server]";
            added += wanted.Count;
        }
        return added;
    }
}

/// <summary>A quest article that drops while its step is open (QuestDefinition.Drops).</summary>
public sealed class QuestDropOut
{
    public string Item { get; set; } = "";
    public List<int>? Scenes { get; set; }
    public int ChancePercent { get; set; }
    /// <summary>Only this monster drops it; null: every one of the scenes.</summary>
    public string? Monster { get; set; }
}
