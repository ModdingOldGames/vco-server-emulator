using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;
using VoyageCentury.Core.Data;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 0.70 quest journal (Tasks.ini, 597 entries) as runnable quests. NewTask.idres ("task navigation", 347 entries)
/// gives the requirement text with go-to links (scene + NPC or monster key), the turn-in NPC and the rewards
/// (profession/navigation experience, silver, items) [high]; the other entries are read from their Tasks.ini summary
/// [medium/low]. Givers: the turn-in NPC, chains (storylines, newbie and profession lines) follow each other and start the
/// next step automatically (fandom "Quests": "once the task is completed and submitted successfully, the next task is
/// automatically received"), quests without a known NPC go to the Profession Mentor of Athens [server]. Curated parts:
/// Hurricane Island (-86, -87, -118, -119, -150), the colony line (145-150), the ebook daily quests and their rewards.
/// </summary>
public sealed partial class Generator
{
    private sealed class NewTaskEntry
    {
        public int Id;
        public int Category;
        public string Name = "", T = "", N = "", B = "";
    }

    private sealed record GoLink(int Scene, string Key, string Label);

    private static readonly Regex GoToLink = new(@"\\LAskGoToObj\s+(\S+)\s+([^#\s]+)#(.*?)\\E\\#");
    private static readonly Regex ShowItemLink = new(@"\\LShowItem\s+([^#\s]+?)(?:\.ini)?#(.*?)\\E\\#\s*(\d+)?");
    private static readonly Regex Colour = new(@"\\1c\d+#?");

    private (Dictionary<int, NewTaskEntry> Tasks, Dictionary<int, string> Categories) ReadNewTasks()
    {
        var tasks = new Dictionary<int, NewTaskEntry>();
        var categories = new Dictionary<int, string>();
        const string file = "UI/lang/china/mapped/NewTask.idres";
        if (!_client.Exists(file)) return (tasks, categories);
        string? section = null;
        foreach (string raw in Encoding.Latin1.GetString(ClientData.Clean(File.ReadAllBytes(_client.Path(file)))).Split('\n'))
        {
            string line = raw.TrimEnd('\r', '\t', ' ');
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1].Trim(); continue; }
            if (section == null || !line.StartsWith("name=", StringComparison.OrdinalIgnoreCase)) continue;
            string value = line[5..].Trim();
            Match m = Regex.Match(section, @"^NewTask-(\d+)(?:-(\d+))?(?:-([TNB]))?$");
            if (!m.Success) continue;
            int category = int.Parse(m.Groups[1].Value);
            if (!m.Groups[2].Success)
            {
                if (!m.Groups[3].Success) categories[category] = value;
                continue;
            }
            int id = int.Parse(m.Groups[2].Value);
            if (!tasks.TryGetValue(id, out NewTaskEntry? entry)) tasks[id] = entry = new NewTaskEntry { Id = id, Category = category };
            switch (m.Groups[3].Value)
            {
                case "T": entry.T = value; break;
                case "N": entry.N = value; break;
                case "B": entry.B = value; break;
                default: entry.Name = value; break;
            }
        }
        return (tasks, categories);
    }

    private List<GoLink> GoLinks(string text)
        => GoToLink.Matches(text).Select(m => new GoLink(SceneOfKey(m.Groups[1].Value), m.Groups[2].Value, Colour.Replace(m.Groups[3].Value, "").Trim())).ToList();

    private static string Plain(string text) => VoyageCentury.Core.Data.JournalMarkup.Plain(text);

    // ---------------------------------------------------------------- name resolution

    private HashSet<string>? _monsterNames;

    private HashSet<string> MonsterNames()
    {
        if (_monsterNames != null) return _monsterNames;
        _monsterNames = new HashSet<string>(_monsters.Select(m => Norm(m.Name)));
        foreach (var m in _handMonsters.EnumerateArray()) _monsterNames.Add(Norm(m.GetProperty("Name").GetString()));
        foreach (CreatureOut c in _creatures.Values) if (c.NameSource != "none") _monsterNames.Add(Norm(c.Name));
        return _monsterNames;
    }

    /// <summary>A target name as the server will meet it: a known monster name (plural folded), else the phrase.</summary>
    private string TargetName(string phrase)
    {
        string p = Regex.Replace(phrase.Trim(), @"^(?:the|a|an|some|all of the|all)\s+", "", RegexOptions.IgnoreCase).Trim(' ', '.', ',', '?');
        p = Regex.Replace(p, @"\s*\(.*$", "").Trim();
        var names = MonsterNames();
        foreach (string candidate in new[] { p, Regex.Replace(p, "ies$", "y"), Regex.Replace(p, "(ches|shes|xes|sses)$", m => m.Value[..^2]), Regex.Replace(p, "s$", ""), Regex.Replace(p, "es$", "") })
        {
            string n = Norm(candidate);
            if (names.Contains(n))
            {
                string? exact = _monsters.FirstOrDefault(m => Norm(m.Name) == n)?.Name ?? _creatures.Values.FirstOrDefault(c => Norm(c.Name) == n)?.Name;
                return exact ?? candidate;
            }
        }
        // Ships: "Falcon Armed Ships" -> "Falcon Armed Ship"; others keep their singular.
        return Regex.Replace(p, @"(Ship|ship)s\b", "$1").Replace("Wolves", "Wolf").Replace("wolves", "wolf");
    }

    private bool IsMonsterName(string name)
    {
        string n = Norm(name);
        var names = MonsterNames();
        return names.Contains(n) || names.Contains(Regex.Replace(n, "s$", "")) || names.Contains(Regex.Replace(n, "es$", ""));
    }

    /// <summary>The NPC a go-to link names (null for places and monsters).</summary>
    private int? LinkNpc(GoLink link, string role)
    {
        if (link.Scene == 0) return null;
        string name = _client.Name(link.Key) ?? link.Label;
        if (name.Length == 0 || IsMonsterName(name) || IsMonsterName(link.Label)) return null;
        if (_scenes.Values.Any(s => Norm(s.Name) == Norm(name))) return null;
        if (Regex.IsMatch(name, @"\b(Suburbs?|Outskirts|Port|Island|Inland|Battlefield|Offshore|Dungeon|Cave|Caves|Maze|Labyrinth|Pyramid|City|Beach|Mausoleum|Residence|Ruins?)\b", RegexOptions.IgnoreCase)
            && !Regex.IsMatch(name, @"\b(Boss|Master|Keeper|Clerk|Manager|Official|Trader|Docker|Tutor|Principal|Envoy|Mentor)\b", RegexOptions.IgnoreCase)) return null;
        int id = Npc070(link.Scene, link.Key, name, role, $"NewTask.idres go-to link {link.Key} in {link.Scene} [high]");
        return id == 0 ? null : id;
    }

    // ---------------------------------------------------------------- the converter

    private static readonly HashSet<string> ChainCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "Main Quests", "Novice Task", "Newbie Guide Quest", "Round-the-island Quests", "Task of Tortue City: Part I", "Christmas Quests",
        "2008 Valentine's Day Quest", "Mid-Autumn Mooncake Quest", "Mooncake", "Fishing Day", "Costume Day",
    };

    private static readonly HashSet<int> ChainNewTaskCategories = new() { 1, 59, 65, 66, 70, 80, 100, 951 };

    private static string? EventWindow(string category) => category switch
    {
        _ when category.Contains("Christmas", StringComparison.OrdinalIgnoreCase) => "12-15..01-15",
        _ when category.Contains("Valentine", StringComparison.OrdinalIgnoreCase) => "02-07..02-21",
        _ when category.Contains("Mooncake", StringComparison.OrdinalIgnoreCase) || category.Contains("Mid-Autumn", StringComparison.OrdinalIgnoreCase) => "09-01..10-15",
        _ when category.Contains("Fishing", StringComparison.OrdinalIgnoreCase) => "07-01..07-14",
        _ when category.Contains("April Fool", StringComparison.OrdinalIgnoreCase) => "04-01..04-03",
        _ when category.Contains("May 1st", StringComparison.OrdinalIgnoreCase) => "05-01..05-07",
        _ => null,
    };

    /// <summary>Event NPCs the 0.70 namelist has for a category (placed in Athens) [high: name; place server].</summary>
    private static readonly (string Word, string Key)[] CategoryGivers =
    {
        ("Mid-Autumn", "hdnpc041"), ("Mooncake", "hdnpc041"), ("Fishing", "hdnpc012"), ("Draw the reward", "hdnpc016"), ("Separate Quests", "hdnpc6011"),
        ("Christmas", "hdnpc015"),
    };

    private int DefaultGiver(string category)
    {
        int athens = CityScene(1024);
        foreach ((string word, string key) in CategoryGivers)
            if (category.Contains(word, StringComparison.OrdinalIgnoreCase) && _client.Name(key) is { } name)
                return Npc070(athens, key, name, "event", $"0.70 namelist {key} '{name}' (event NPC of '{category}') [high: name]; placed in Athens [server]");
        if (category.Contains("Guild", StringComparison.OrdinalIgnoreCase))
        {
            int guild = AllNpcs().Where(n => n.Scene == athens && n.Name == "Guild Manager").Select(n => n.Id).FirstOrDefault();
            if (guild != 0) return Npc070(athens, null, "Guild Manager", "guild", "role mark [high]");
        }
        if (category.Contains("Tortue", StringComparison.OrdinalIgnoreCase) && MainOf("Tortue") is { } tortue && _client.Name("npc52124") is { } haman)
            return Npc070(tortue.Id, "npc52124", haman, "tortue", "0.70 namelist npc52124 (Tortue pirate leader) [high: name]; giver of the Tortue tasks [medium]");
        // The 0.70 quest hub: NewTask's "report to the Profession Mentor" (NPC02474 in Athens) [high]; default giver [server].
        return Npc070(athens, "NPC02474", _client.Name("NPC02474") ?? "Profession Mentor", "mentor", "NewTask.idres turn-in NPC NPC02474 of the profession line [high]");
    }

    private static int Number(string text) => int.TryParse(text.Replace(",", ""), out int n) ? n : 0;

    private static int Amount(string text)
    {
        Match m = Regex.Match(text, @"([\d,.]+)\s*(million)?", RegexOptions.IgnoreCase);
        if (!m.Success) return 0;
        double value = double.TryParse(m.Groups[1].Value.Replace(",", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v : 0;
        if (m.Groups[2].Success) value *= 1_000_000;
        return (int)Math.Min(int.MaxValue, value);
    }

    /// <summary>Rewards of a NewTask "-B" line (or an ebook reward line): experience by skill, silver, items.</summary>
    private void ApplyRewards(QuestOut quest, string text)
    {
        string plain = Colour.Replace(text, "");
        foreach ((string pattern, string skill) in new[]
                 {
                     ("Professi?on", "PROFESSION"), ("Navigation", "SKILL_NAVIGATE"), ("Eloquence", "SKILL_SPEECHCRAFT"), ("Sea ?Battle|Sea fight", "SKILL_SEABATTLE"),
                 })
        {
            // "Skill Exp N" first: with one regex for both orders the leftmost match won, so "Money 2000 Eloquence Exp 20000"
            // (750) read 2000 Eloquence EXP and "Profession Exp 500000 Eloquence Exp 100000" (828) 500,000 (BBO-Wiki crossref,
            // docs/research/bbo-wiki-crossref-quests.md). "Professon" is the 0.70 text's own typo (824).
            Match m = Regex.Match(plain, @"(?:" + pattern + @")\s*E[Xx][Pp]\.?\s*:?\s*([\d,.]+\s*(?:million)?)", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(plain, @"([\d,.]+\s*(?:million)?)\s*(?:" + pattern + @")\s*E[Xx][Pp]", RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            int amount = Amount(m.Groups[1].Value);
            if (amount <= 0) continue;
            if (quest.Experience == 0) { quest.Experience = amount; quest.Skill = skill; }
            else (quest.SkillRewards ??= new SortedDictionary<string, int>())[skill] = amount;
        }
        // "Money N" / "Silver Coin: N" first, then "N Silver Coins" ("Professon Exp 400000 Silver Coin 100000" is 100,000 silver).
        Match money = Regex.Match(plain, @"(?:Money|Silver(?: Coins?)?)\s*:?\s*([\d,]+)", RegexOptions.IgnoreCase);
        if (!money.Success) money = Regex.Match(plain, @"([\d,]+\s*(?:million\s*)?)Silver Coins?", RegexOptions.IgnoreCase);
        if (money.Success) quest.Gold = Math.Max(quest.Gold, Amount(money.Groups[1].Value));
        foreach (Match item in ShowItemLink.Matches(text))
        {
            string key = item.Groups[1].Value.Trim();
            if (_client.Name(key) == null) continue;
            int count = item.Groups[3].Success ? Math.Max(1, Number(item.Groups[3].Value)) : 1;
            EnsureItem(key, 190101, 1000, "Task", 13, 1, $"0.70 quest reward {key} '{_client.Name(key)}' (NewTask.idres) [high: name]; photo, price [low]");
            (quest.RewardItems ??= new List<QuestItemOut>()).Add(new QuestItemOut { Name = key, Amount = count });
        }
        MarkRewardChoice(quest, text, plain);
    }

    /// <summary>The 0.70 reward texts that offer one article of a list. NewTask.idres writes 0x03 for a space, so the text is
    /// matched with the blanks taken out: "Choose one of the following weapons", "1 pig iron weapon for the corresponding
    /// profession", "one of them", "One of the above weapons", "Any one of the rings listed above".</summary>
    private static readonly Regex ChooseOne = new(@"Chooseone|correspondingprofession|oneofthe(?:m|above|weapons|items)|anyoneof", RegexOptions.IgnoreCase);

    /// <summary>Names of wearable rewards (weapons, outfits, hats, jewellery): the articles a choice is made among.</summary>
    private static readonly Regex GearName = new(@"\b(?:Male|Female|Sword|Cutlass|Coutel|Cutely|Falchion|Blade|Knife|Axe|Gun|Rifle|Spear|Pendant|Necklace|Nacklace|Badge|Amulet|Ring|Hat|Helmet|Headdress|Uniform|Armou?r|Loricae|Gown|Robe|Garment|Manteau|Breastplate)\b", RegexOptions.IgnoreCase);

    /// <summary>
    /// "Choose one" rewards [high: text]: the quest gets RewardChoice and, when the list also has fixed articles (630's
    /// Exploration Card, 877's Rare Gold), the gear options get Choice. A list of three or more gear articles without a count
    /// is a choice too even without the words (842 "Gold Knife, Gold Sword, Gold Axe, Fine Gold Gun"; the profession outfit
    /// lists 810-878, one per profession and sex) [medium]. Which option the player gets is the server's rule
    /// (ClientSession.Quests.cs RewardChoiceFor).
    /// </summary>
    private void MarkRewardChoice(QuestOut quest, string text, string plain)
    {
        if (quest.RewardItems is not { Count: > 1 } rewards) return;
        var gear = new HashSet<string>(StringComparer.Ordinal);
        int uncounted = 0;
        foreach (Match item in ShowItemLink.Matches(text))
        {
            string key = item.Groups[1].Value.Trim();
            if (_client.Name(key) is not { } name || !GearName.IsMatch(name)) continue;
            gear.Add(key);
            if (!item.Groups[3].Success) uncounted++;
        }
        if (gear.Count < 2 || !(ChooseOne.IsMatch(Regex.Replace(plain, @"\s+", "")) || uncounted >= 3)) return;
        quest.RewardChoice = true;
        if (rewards.All(r => gear.Contains(r.Name))) return;
        foreach (QuestItemOut reward in rewards.Where(r => gear.Contains(r.Name))) reward.Choice = true;
    }

    /// <summary>Items a requirement text asks for: ShowItem links first, then named articles ("10 boxes of olives").</summary>
    private List<QuestItemOut> WantedItems(string raw, string plain)
    {
        var result = new List<QuestItemOut>();
        foreach (Match link in ShowItemLink.Matches(raw))
        {
            string key = link.Groups[1].Value.Trim();
            if (_client.Name(key) == null || result.Any(r => r.Name == key)) continue;
            Match count = Regex.Match(plain, @"(\d[\d,]*)\s*(?:x\s*)?(?:pieces?|boxes|box|bottles?|baskets?|cases?|chests?|shares?|rolls?|helpings?|units?)?\s*(?:of\s+)?" + Regex.Escape(link.Groups[2].Value.Trim()), RegexOptions.IgnoreCase);
            result.Add(new QuestItemOut { Name = key, Amount = count.Success ? Math.Max(1, Number(count.Groups[1].Value)) : 1 });
        }
        if (result.Count > 0) return result;
        foreach (Match body in Regex.Matches(ObjectiveText(plain), @"\b(?<verb>collect|hand in|submit|submitted|bring|buy|gather|get|give|gave|offer|send|sent|convey|purchase|exchange|exchage|redeem|find|hand up|hand over|hnad up|demand:?|trade for|barter(?:ed)?|gained|(?<=^|Requirement:\s*)take|deliver|to sell|at the cost of|(?<=\bmake\b[^.;]*)with)\b(?<list>.+?)(?:\.(?!\d)|;|$| and (?:then )?(?:talk|report|return|take|convey|bring them|give them|gave them|gave it|hand them)| to (?:the |Appraisal )|\(| from | for (?!each)(?=['A-Z]|[\d,]+ ))", RegexOptions.IgnoreCase))
        {
        string list = SpelledCounts(body.Groups["list"].Value.Replace("'", "")).TrimStart(' ', ':');
        // "100 each of A, B and C" (the count first).
        Match eachOf = Regex.Match(list, @"^\s*(\d[\d,]*)\s+each\s+of\s+", RegexOptions.IgnoreCase);
        int shared = eachOf.Success ? Number(eachOf.Groups[1].Value) : 0;
        if (eachOf.Success) list = list[eachOf.Length..];
        Match each = Regex.Match(list, @",?\s*(\d+)\s*(?:for |of )?each\b.*$|respectively", RegexOptions.IgnoreCase);
        if (each.Success && each.Groups[1].Success) shared = Number(each.Groups[1].Value);
        if (each.Success) list = list[..each.Index];
        list = Regex.Replace(list, @"^\s*(?:me|us|him|her)\s+", "", RegexOptions.IgnoreCase);
        // Silver sums are fees, not articles; "Green Silver" (an ore) and "Silver bills" are articles.
        string[] parts = Regex.Split(list, @",\s*(?:and\s+)?|\s+and\s+").Where(p => p.Trim().Length > 0 && !Regex.IsMatch(p, @"\bsilver coins?\b|^\s*[\d,.]+\s*(?:million\s*)?(?:silver)?\s*$", RegexOptions.IgnoreCase)).ToArray();
        foreach (string part in parts)
        {
            Match counted = Regex.Match(part.Trim(), @"^(?:(?<n>\d[\d,]*)|an?\b|one\b)?\s*(?:x\b\s*)?(?:(?:copies|copy|pieces?|boxes|box|bottles?|baskets?|cases?|chests?|shares?|rolls?|helpings?|units?|bags?|cups?|sets?|lots?|passels?|pounds?)\b)?\s*(?:of\s+)?(?<name>.+?)\s*$", RegexOptions.IgnoreCase);
            if (!counted.Success) continue;
            string name = counted.Groups["name"].Value.Trim(' ', '.');
            if (name.Length < 3 || Regex.IsMatch(name, @"^(?:silver|silver coins?)$", RegexOptions.IgnoreCase)) continue;
            string? key = KeyOf(name) ?? KeyOf(Regex.Replace(name, @"^(?:the|some)\s+", "", RegexOptions.IgnoreCase)) ?? KeyOf(Regex.Replace(name, @"\s+(?:from|in|at|for)\s+.*$", ""));
            if (key == null || !KnownItem(key)) key = NamelistItem(name) ?? NamelistItem(Regex.Replace(name, @"\s+(?:from|in|at|for)\s+.*$", ""));
            if (key == null || result.Any(r => r.Name == key)) continue;
            int amount = counted.Groups["n"].Success ? Number(counted.Groups["n"].Value) : shared > 0 ? shared : 1;
            result.Add(new QuestItemOut { Name = key, Amount = Math.Max(1, amount) });
        }
        // A long list of which only a few articles are known would turn into a wrong requirement: then no objective.
        // (only for the generic verb "take", whose lists are long inventories: "Take 10 bottles of ..., ..., ...")
        // (Dec 2026: any verb: "Hand up Purified Female White Dragon Armour, Aztec Gold Coin, Armour in Maximilian Style" knew one.)
        if (Regex.IsMatch(body.Groups["verb"].Value, @"^(?:take|hand up|hand over|hnad up)$", RegexOptions.IgnoreCase) && parts.Length >= 3 && result.Count * 2 < parts.Length) result.Clear();
        if (result.Count > 0) return result;
        }
        return result;
    }

    private Dictionary<string, string>? _namelistItems;

    /// <summary>An article the namelist names but the item catalogue lacks (quest articles, 0.70 props): registered with a
    /// generic photo [low].</summary>
    private string? NamelistItem(string name)
    {
        // IDName00000-2xxx mixes articles (herbs, nails, medals) with creatures: those only when no monster has the name.
        // NPC titles the namelist keeps among the articles ("Skill Tutor", "Trader", "Alchemist": IDName000049xx) are no articles.
        var npcTitles = AllNpcs().Select(n => Norm(n.Name)).ToHashSet();
        _namelistItems ??= _client.Names.Where(kv => !npcTitles.Contains(Norm(kv.Value)) && Regex.IsMatch(kv.Key, @"^(prop|Prop|DJ|IDName_DJ|EspRes|propDJ|PropDJ|CJ|IDName_CJ|IDName0000[3-4])")
                || Regex.IsMatch(kv.Key, @"^IDName0000[0-2]\d{3}$") && !IsMonsterName(kv.Value) && !_scenes.Values.Any(s => Norm(s.Name) == Norm(kv.Value)))
            .GroupBy(kv => Norm(kv.Value)).ToDictionary(g => g.Key, g => g.OrderBy(kv => kv.Key, StringComparer.Ordinal).First().Key);
        string n = Norm(Regex.Replace(name.Trim(), @"^(?:the|a|an|some)\s+", "", RegexOptions.IgnoreCase));
        string? key = _namelistItems.GetValueOrDefault(n) ?? (n.EndsWith("ies") ? _namelistItems.GetValueOrDefault(n[..^3] + "y") : null)
            ?? (n.EndsWith("s") ? _namelistItems.GetValueOrDefault(n[..^1]) : null) ?? JournalArticle(n);
        if (key == null) return null;
        EnsureItem(key, 190101, 1000, "Task", 13, 1, $"0.70 namelist {key} '{_client.Name(key)}' (quest article) [high: name]; photo, price [low]");
        return key;
    }

    /// <summary>An article key for a name: the item catalogue first, else a namelist article.</summary>
    private string? ArticleKey(string name)
    {
        string? key = KeyOf(name);
        return key != null && KnownItem(key) ? key : NamelistItem(name);
    }

    /// <summary>
    /// Objectives the verb parsers miss: report lists ("Pure iron, 20."), a bare silver sum ("3,000,000 Silver Coins."),
    /// skill targets ("increase ... Eloquence to at least level 2"), bare article lists ("A Medal of Lion Heart for Nina",
    /// "1 Blazingflame Crystal, 1 High Wind Spell and 1 Turtle Shell") and, for a gate requirement or a step without an NPC to
    /// talk to, the story's instruction sentence ("Go to Sicily Caves to kill 10 Bullfrogs."). Kill targets must be known
    /// monsters, creatures or ship classes; articles must resolve. Fills kills/items; returns the source note, a skill
    /// objective and a fee.
    /// </summary>
    private (string From, string? Skill, int Level, int Fee) MoreObjectives(string plain, string story, NewTaskEntry? nt, int? reportTo, int links, List<QuestItemOut> kills, List<QuestItemOut> items)
    {
        Match listed = Regex.Match(plain, @"^(?<name>[A-Za-z][A-Za-z' ]+),\s*(?<n>\d[\d,]*)\.");
        if (listed.Success)
        {
            string name = listed.Groups["name"].Value.Trim();
            int n = Math.Max(1, Number(listed.Groups["n"].Value));
            if (KnownKillTarget(TargetName(name))) { kills.Add(new QuestItemOut { Name = TargetName(name), Amount = n }); return (" (report list)", null, 0, 0); }
            if (ArticleKey(name) is { } key) { items.Add(new QuestItemOut { Name = key, Amount = n }); return (" (report list)", null, 0, 0); }
        }
        Match coins = Regex.Match(plain, @"^([\d,]+)\s*silver coins?\b", RegexOptions.IgnoreCase);
        if (coins.Success && Amount(coins.Groups[1].Value) > 0) return (" (bare silver sum)", null, 0, Amount(coins.Groups[1].Value));
        foreach ((string pattern, string skill) in SkillWords)
        {
            Match raise = Regex.Match(plain, @"\b(?:increase|improve|raise)\b[^.]*?\b(?:" + pattern + @")\s+to\s+(?:at least\s+)?level\s+(\d+)", RegexOptions.IgnoreCase);
            // Level 1 is what a new character already has: no objective.
            if (raise.Success && Number(raise.Groups[1].Value) >= 2) return (" (skill level)", skill, Number(raise.Groups[1].Value), 0);
        }
        // A bare article list: every part must be an article (an optional silver part becomes the fee).
        if (!Regex.IsMatch(plain, @"[.;!?].+\S") && plain.Length < 160)
        {
            string body = Regex.Replace(plain.TrimEnd('.'), @"\s+for\s+[A-Z][a-z]+$", "");
            int silver = 0;
            var found = new List<QuestItemOut>();
            bool all = true;
            foreach (string part in Regex.Split(body, @",\s*(?:and\s+)?|\s+and\s+"))
            {
                Match money = Regex.Match(part, @"^\s*([\d,]+)\s*silver coins?\s*$", RegexOptions.IgnoreCase);
                if (money.Success) { silver = Amount(money.Groups[1].Value); continue; }
                Match counted = Regex.Match(part.Trim(), @"^(?:(?<n>\d[\d,]*)|an?\b|the\b|one\b)?\s*(?<name>.+?)\s*$", RegexOptions.IgnoreCase);
                if (ArticleKey(counted.Groups["name"].Value) is not { } key) { all = false; break; }
                found.Add(new QuestItemOut { Name = key, Amount = counted.Groups["n"].Success ? Math.Max(1, Number(counted.Groups["n"].Value)) : 1 });
            }
            if (all && found.Count > 0) { items.AddRange(found); return (" (article list)", null, 0, silver); }
        }
        // NewTask stories, and the journal's own context text behind a gate requirement ("Required Profession Level 28+").
        bool storyStep = nt?.T is { Length: > 0 } ? IsGateText(plain) || reportTo == null && links == 0 : story.Length > 0 && story != plain && IsGateText(plain);
        if (!storyStep) return ("", null, 0, 0);
        foreach (string sentence in InstructionSentences(story))
        {
            // "Find Trader in Beirut and buy ...": the NPC to find is not the article.
            string text = ObjectiveText(Regex.Replace(sentence, @"^Find [^.]*? and (?=buy|purchase|collect|kill|destroy|defeat)", "", RegexOptions.IgnoreCase));
            List<QuestItemOut> k = KillTargets(text);
            if (k.Count == 0) k = ReportKillTargets(text);
            if (k.Count > 0)
            {
                if (!k.All(t => KnownKillTarget(t.Name))) continue;
                kills.AddRange(k);
                return (" from the story's instruction sentence", null, 0, 0);
            }
            List<QuestItemOut> wanted = WantedItems(text, text);
            if (wanted.Count > 0)
            {
                items.AddRange(wanted);
                return (" from the story's instruction sentence", null, 0, 0);
            }
        }
        return ("", null, 0, 0);
    }

    /// <summary>A summary made ready for the objective parsers: client typos ("Voucheres", "timebers"), "Go to buy:" lists,
    /// and shop places inside a list ("2 Bananas from Athens, 2 Apples from Barcelona") dropped.</summary>
    private static string ObjectiveText(string plain)
    {
        string text = Regex.Replace(plain, @"\bVoucheres\b", "Vouchers");
        text = Regex.Replace(text, @"\btimebers\b", "timbers");
        text = Regex.Replace(text, @"\bdestory\b", "destroy");
        text = Regex.Replace(text, @"\bAxemanr\b", "Axeman");
        text = Regex.Replace(text, @"\bArmoured Sea Serpent", "Armored Sea Serpent");
        // "Go to Hamburg Exchange to purchase ...": the market is a place, not the verb "exchange".
        text = Regex.Replace(text, @"\b([A-Z][A-Za-z]+)\s?Exchange(?:'s [Bb]oss)?", "$1 market");
        text = Regex.Replace(text, @"\s+there(?=[.,;]|$)", "");
        // Shopping rounds: "buy 10 Snake Gall, Accra market to buy 10 Scorpion Venom, ..." / "buy 8 Beef the Boss in Oslo market Buy 8 Amber".
        text = Regex.Replace(text, @"(?:,\s*(?:[A-Z][A-Za-z]+\s)*?[A-Z][A-Za-z]+|(?<!\bto)\s+the Boss in [A-Z][A-Za-z]+) market\s*(?:to\s+)?[Bb]uy\s+", ", ");
        text = Regex.Replace(text, @"^Go to buy:\s*", "Buy ", RegexOptions.IgnoreCase);
        return Regex.Replace(text, @" from [A-Z][a-z]+(?=,| and |\.?$)", "");
    }

    /// <summary>A kill target the server can meet: a monster or creature the content knows, or a sea NPC ship class.</summary>
    private bool KnownKillTarget(string name)
        => IsMonsterName(name) || KillableNames().Any(known => QuestNames.SameCreature(name, known))
           || Regex.IsMatch(name, @"(?:\bShip|Flagship)$", RegexOptions.IgnoreCase)
           && (!name.Contains(" of ", StringComparison.OrdinalIgnoreCase)
               ? _client.Names.Values.Any(v => Norm(v).EndsWith(Norm(name), StringComparison.Ordinal))
                 // "North Sea Jackal Armed Ship": a battlefield's prefix before a namelist ship class (sea NPCs are named so)
                 || SeaClassNames().Any(c => Norm(name).EndsWith(" " + c, StringComparison.Ordinal))
               : _client.Names.Values.Any(v => Norm(v) == Norm(name)));

    /// <summary>Skill names of "increase ... Eloquence to at least level 2" requirements.</summary>
    private static readonly (string Pattern, string Key)[] SkillWords =
    {
        ("Eloquence", "SKILL_SPEECHCRAFT"), ("Navigation", "SKILL_NAVIGATE"), ("Sea ?Battle", "SKILL_SEABATTLE"), ("Profession", "PROFESSION"),
    };

    /// <summary>
    /// A requirement line that only gates the step (level, a finished step, "once a day") while the story's last instruction
    /// sentence holds the objective: "Your profession level has reached level 20" + "... Go to Sicily Caves to kill 10 Bullfrogs.".
    /// </summary>
    private static bool IsGateText(string plain)
        => Regex.IsMatch(plain, @"^(?:Your (?:profession|professon|class) level|Reached Level|Required Profession Level|You have completed|Complete the|Finished |Can only be done)|\bComplete\.?$", RegexOptions.IgnoreCase);

    /// <summary>The story's instruction sentences, last first ("Go to ... to kill ...", "Head for ...", "Kill ...").</summary>
    private static IEnumerable<string> InstructionSentences(string story)
        => MergeCountFragments(Regex.Split(CountPhrases(story), @"(?<=[a-z0-9.!?)][.!?])\s*(?=[A-Z])|,\s*(?=You (?:should|must|will|need)\b)").Select(s => s.Trim()))
            .Where(s => Regex.IsMatch(s, @"^(?:Go|Head|Find|Enter|Kill|Destroy|Defeat|Collect|Bring|Buy|Purchase|Convey|Hurry|You should|You will|Now you|We need you|Would you go)\b", RegexOptions.IgnoreCase))
            .Reverse();

    /// <summary>"... defeat the Pirate Sharp Shooter 15. The Pirate Swordsman 15. The Pirate Saberer 15 for each.": the
    /// "&lt;name&gt; &lt;count&gt;." fragments after a sentence join it as list parts.</summary>
    private static List<string> MergeCountFragments(IEnumerable<string> sentences)
    {
        var merged = new List<string>();
        foreach (string s in sentences)
        {
            Match fragment = Regex.Match(s, @"^(?:The\s+)?(?<part>[A-Z][A-Za-z' -]+?\s+\d+)(?:\s+for each)?\.$");
            if (fragment.Success && merged.Count > 0 && Regex.IsMatch(merged[^1], @"\s\d+\.$"))
                merged[^1] = merged[^1][..^1] + ", " + fragment.Groups["part"].Value + ".";
            else merged.Add(s);
        }
        return merged;
    }

    /// <summary>
    /// Count phrasings of the story texts made into "&lt;name&gt; &lt;count&gt;" list parts: "Poisonous Tarantula. 25." (837),
    /// "defeat some Ghost Bats, 10 of them. and Black Bats 10 of them Fox Bat 10 of them." (807), "Herculean Sea Serpents 8 of
    /// them, Armoured Sea Serpents 8 of them" (811).
    /// </summary>
    private static string CountPhrases(string story)
    {
        string text = Regex.Replace(story, @"(?<=[A-Za-z])\.\s+(\d+)\.", " $1.");
        text = Regex.Replace(text, @",?\s+(\d+) of them\b\.?,?\s*(?:and\s+)?", " $1, ");
        text = Regex.Replace(text, @",\s*$", ".");
        text = Regex.Replace(text, @",\s*\.", ".");
        // "... Fox Bat 10, Then go back ...": a new sentence after the last count.
        return Regex.Replace(text, @", (?=[A-Z][a-z]+ [a-z])", ". ").Trim();
    }

    /// <summary>"Kill Lizard 15, Cave Lizard 15" / "defeat the Pirate Swordsman 15": the count after the name.</summary>
    private static (string Name, int Count)? TrailingCount(string part)
    {
        Match m = Regex.Match(part.Trim(), @"^(?<name>[A-Za-z][A-Za-z' -]+?)\s+(?<n>\d+)(?:\s+of (?:them|each))?$");
        return m.Success ? (m.Groups["name"].Value, Number(m.Groups["n"].Value)) : null;
    }

    private static readonly string[] SmallNumbers = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };

    /// <summary>"two 'Trade Vouchers'" -> "2 Trade Vouchers" (counts written as words).</summary>
    private static string SpelledCounts(string text)
        => Regex.Replace(text, @"\b(" + string.Join("|", SmallNumbers.Skip(2)) + @")\b", m => Array.IndexOf(SmallNumbers, m.Value.ToLowerInvariant()).ToString(), RegexOptions.IgnoreCase);

    /// <summary>
    /// Kill verbs of the journal's report-style summaries ("Exterminate 60 Falcon Armed Ships", "Killed 25 chief mates",
    /// "Capturing elks"): taken only when the target is a monster or creature the content knows, or a ship class.
    /// </summary>
    private List<QuestItemOut> ReportKillTargets(string plain)
    {
        var result = new List<QuestItemOut>();
        Match verb = Regex.Match(SpelledCounts(plain), @"(?:^|[.;!]\s+)(?:exterminate|exterminated|killed|sank|attacked and sank|capture|capturing|captured|hunting|hunted)\b\s+(?<list>.+?)(?:\.|;|\(|$| in the | in (?=[A-Z])| around | from | of (?:Ruby|Gold|Sapphire|Silver)| respectively)", RegexOptions.IgnoreCase);
        if (!verb.Success) return result;
        var creatures = _creatures.Values.Where(c => c.NameSource != "none").Select(c => Norm(c.Name)).ToHashSet();
        foreach (string part in Regex.Split(verb.Groups["list"].Value, @",\s*(?:and\s+)?|\s+and\s+"))
        {
            Match counted = Regex.Match(part.Trim(), @"^(?:(?<n>\d+)|an?\b|one\b)?\s*(?<name>.+?)\s*$", RegexOptions.IgnoreCase);
            if (!counted.Success) continue;
            string name = TargetName(counted.Groups["name"].Value);
            string n = Norm(name);
            bool known = KnownKillTarget(name) || creatures.Contains(n) || creatures.Contains(Regex.Replace(n, "s$", ""));
            if (!known || result.Any(r => Norm(r.Name) == n)) continue;
            result.Add(new QuestItemOut { Name = name, Amount = counted.Groups["n"].Success ? Math.Max(1, Number(counted.Groups["n"].Value)) : 1 });
        }
        return result;
    }

    private List<QuestItemOut> KillTargets(string plain)
    {
        var result = new List<QuestItemOut>();
        Match verb = Regex.Match(plain, @"(?<!\bof )\b(?:kill|slay|defeat|destroy|sink|hunt|eliminate|beat)\b\s+(?:all\s+(?:of\s+)?)?(?<list>.+?)(?:\.|;|\(|$|,? and (?:then |at last )?(?:talk|report|return|get|collect|bring|go back|hand)| to (?:get|collect|obtain)| through | at the | at (?=[A-Z\d])| in the | in (?=[A-Z])| near | on the | around | from | after | for (?!each))", RegexOptions.IgnoreCase);
        if (!verb.Success) return result;
        string list = verb.Groups["list"].Value;
        list = Regex.Replace(list, @"(?:,\s*|\s+)(?:and\s+)?(?:then|return|go back|at last|finally|hand over|hand in|bring|collect|get the|enter)\b.*$", "", RegexOptions.IgnoreCase);
        Match each = Regex.Match(list, @",?\s*(\d+)\s*(?:for |of )?each\b.*$", RegexOptions.IgnoreCase);
        int shared = each.Success ? Number(each.Groups[1].Value) : 0;
        if (each.Success) list = list[..each.Index];
        foreach (string part in Regex.Split(list, @",\s*(?:and\s+)?|\s+and\s+|\s+or\s+|\?"))
        {
            (string Name, int Count)? trailing = TrailingCount(part);
            Match counted = Regex.Match(trailing?.Name ?? part.Trim(), @"^(?:(?<n>\d+)|an?\b|one\b)?\s*(?:x\b\s*)?(?<name>.+?)\s*$", RegexOptions.IgnoreCase);
            if (!counted.Success) continue;
            string name = TargetName(counted.Groups["name"].Value);
            if (name.Length < 3 || Regex.IsMatch(name, @"^(him|her|them|it|monsters?|pirates?)$", RegexOptions.IgnoreCase) && !IsMonsterName(name)) continue;
            int amount = trailing?.Count ?? (counted.Groups["n"].Success ? Number(counted.Groups["n"].Value) : shared > 0 ? shared : 1);
            if (result.Any(r => Norm(r.Name) == Norm(name))) continue;
            result.Add(new QuestItemOut { Name = name, Amount = Math.Max(1, amount) });
        }
        return result;
    }

    /// <summary>Turns every Tasks.ini journal entry the server cannot run yet into a quest.</summary>
    private void BuildJournal070()
    {
        if (!Is070 || !_client.Exists("ini/window/Tasks.ini")) return;
        (Dictionary<int, NewTaskEntry> newTasks, Dictionary<int, string> newCategories) = ReadNewTasks();
        var existing = _quests.Select(q => q.Id).Concat(HandQuestIds()).ToHashSet();
        var previousNpc = new Dictionary<string, int>();
        var previousQuest = new Dictionary<string, QuestOut>();
        int built = 0, linked = 0, parsed = 0;
        var kinds = new SortedDictionary<string, int>();
        foreach (IniSection section in _client.Ini("ini/window/Tasks.ini").Sections)
        {
            if (!int.TryParse(section.Name, out int negative) || negative >= 0) continue;
            int id = -negative;
            if (existing.Contains(id)) continue;
            string category = Clean(section.Get("Category") ?? "").Trim();
            string caption = Clean(section.Get("Caption") ?? "").Trim().TrimEnd('.');
            // Raw text (colour codes kept): Plain() puts a space where a code was, so words do not run together.
            string context = Plain(ClientData.Text(section.Get("Context")));
            string summary = ClientData.Text(section.Get("Summary"));
            newTasks.TryGetValue(id, out NewTaskEntry? nt);
            string raw = nt?.N is { Length: > 0 } n ? n : summary.Length > 12 ? summary : context;
            string plain = Plain(raw);
            // the 0.70 developer stubs (Athens [-12], [-44]) have Context "Task <id>": the summary is the only real text
            bool stub = Regex.IsMatch(context, @"^Task \d+\.?$");
            string story = nt?.T is { Length: > 0 } t ? Plain(t) : context.Length > 0 && !stub ? context : summary;
            string group = nt != null ? "nt" + nt.Category : "j" + category;
            bool chain = (nt != null && ChainNewTaskCategories.Contains(nt.Category)) || ChainCategories.Contains(category);
            List<GoLink> links = GoLinks(raw);
            int? reportTo = null;
            foreach (GoLink link in links)
                if (LinkNpc(link, nt != null ? "task" : "journal") is int npc) reportTo = npc;
            var quest = new QuestOut { Id = id, Name = caption.Length > 0 ? caption : nt?.Name ?? $"Task {id}", Category = category, Offer = story, Done = "Well done, captain." };
            string objective;
            List<QuestItemOut> kills = KillTargets(plain);
            if (kills.Count == 0) kills = ReportKillTargets(plain);
            List<QuestItemOut> items = kills.Count == 0 ? WantedItems(raw, plain) : new List<QuestItemOut>();
            // "Get one pound of sugar. You are not allowed to take it if you already have sugar": the NPC hands it out.
            if (Regex.IsMatch(plain, @"not allowed to take it", RegexOptions.IgnoreCase)) items.Clear();
            Match silver = Regex.Match(plain, @"(?:pay|give|gave|submit|redeem|hand in|hand up|with|along with|deposit|turn in)\D{0,30}?([\d,.]+\s*(?:million)?)\s*silver", RegexOptions.IgnoreCase);
            int fee = silver.Success ? Amount(silver.Groups[1].Value) : 0;
            string parsedFrom = "";
            string? skillKey = null;
            int skillLevel = 0;
            if (kills.Count == 0 && items.Count == 0 && fee == 0)
                (parsedFrom, skillKey, skillLevel, fee) = MoreObjectives(plain, story, nt, reportTo, links.Count, kills, items);
            if (parsedFrom.Contains("story", StringComparison.Ordinal)) _storyObjectives.Add(id);
            Match level = Regex.Match(plain + " " + caption, @"(?:reached?|reach|to) level (\d+)|\(Level (\d+)|Level (\d+)\)|level (\d+) or (?:above|higher)|level has to reach (\d+)|Required Profession Level (\d+)", RegexOptions.IgnoreCase);
            if (kills.Count > 0)
            {
                quest.Kind = "Kill";
                if (kills.Count == 1) { quest.TargetName = kills[0].Name; quest.Count = kills[0].Amount; }
                else { quest.Targets = kills; quest.TargetName = kills[0].Name; quest.Count = kills.Sum(k => k.Amount); }
                objective = "kill " + string.Join(", ", kills.Select(k => $"{k.Amount} {k.Name}"));
            }
            else if (items.Count > 0)
            {
                quest.Kind = "Bring";
                if (items.Count == 1) { quest.Item = items[0].Name; quest.TargetName = items[0].Name; quest.Count = items[0].Amount; }
                else { quest.Requires = items; quest.Item = items[0].Name; quest.TargetName = items[0].Name; quest.Count = items.Count; }
                // "... with 40 shrimp shells and 10,000,000 silver coins": the silver part of an article list.
                if (fee == 0 && Regex.Match(plain, @"\band\s+([\d,]+\s*(?:million)?)\s*silver coins?\b", RegexOptions.IgnoreCase) is { Success: true } coinPart) fee = Amount(coinPart.Groups[1].Value);
                if (fee > 0) quest.Fee = fee;
                Match exchange = Regex.Match(plain.Replace("'", ""), @"\b(?:exchange|exchage|barter|bartered)\b.+?\bfor (?:a |an |the )?(?:(?<n>\d[\d,]*)\s+)?(?<reward>[A-Z][^.,;]+)", RegexOptions.IgnoreCase);
                string reward = exchange.Groups["reward"].Value.Trim();
                int rewardCount = exchange.Groups["n"].Success ? Math.Max(1, Number(exchange.Groups["n"].Value)) : 1;
                // "Exchange 100 Anchovies for 1,000,000 silver coins": the silver is the reward.
                if (exchange.Success && Regex.IsMatch(reward, @"^silver coins?$", RegexOptions.IgnoreCase)) quest.Gold = Math.Max(quest.Gold, rewardCount);
                else if (exchange.Success && (NamelistItem(reward) ?? KeyOf(reward)) is { } prize && prize != quest.Item)
                    (quest.RewardItems ??= new List<QuestItemOut>()).Add(new QuestItemOut { Name = prize, Amount = rewardCount });
                objective = "bring " + string.Join(", ", items.Select(i => $"{i.Amount} {NameOf(i.Name)}")) + (fee > 0 ? $" and {fee} silver" : "");
            }
            else if (fee > 0)
            {
                quest.Kind = "Earn";
                quest.Count = fee;
                quest.Fee = fee;
                objective = $"pay {fee} silver";
            }
            else if (skillKey != null)
            {
                quest.Kind = "Skill";
                quest.Count = skillLevel;
                objective = $"raise {skillKey} to level {skillLevel}";
            }
            else if (Regex.IsMatch(plain, @"^(?:go|head|sail|travel)\s+(?:back\s+)?to\b|^landed on", RegexOptions.IgnoreCase) && reportTo == null
                     && links.FirstOrDefault(l => l.Scene != 0) is { } place)
            {
                quest.Kind = "Visit";
                quest.Scene = place.Scene;
                quest.TargetName = _scenes[place.Scene].Name;
                objective = $"visit {place.Scene}";
            }
            else if (reportTo == null && links.Count == 0
                     && Regex.Match(plain, @"^(?:go|head|sail|travel)\s+(?:back\s+)?to\s+(?<place>[A-Z][A-Za-z' ]+?)(?:\s+(?:to|and|for)\b|[.,;]|$)|^landed on\s+(?<place>[A-Z][A-Za-z' ]+?)(?:[.,;]|$)") is { Success: true } go
                     && VisitScene(go.Groups["place"].Value.Trim()) is int visit)
            {
                quest.Kind = "Visit";
                quest.Scene = visit;
                quest.TargetName = _scenes[visit].Name;
                objective = $"visit {visit} ('{go.Groups["place"].Value.Trim()}' by name)";
            }
            else if (GateLevel(plain) is { } gate)
            {
                // "Reached Level 40", "Your class level reached level 55", "Character skill poins shall reach 300": the step is
                // done once the level is reached (also when it already is on acceptance).
                quest.Kind = "Level";
                quest.Count = gate.Level;
                _levelScopes[id] = gate.Scope;
                objective = gate.Scope == "TOTAL" ? $"reach a total skill level of {gate.Level}" : $"reach level {gate.Level}";
            }
            else
            {
                quest.Kind = "Talk";
                objective = reportTo != null ? "talk" : "report";
            }
            if (level.Success)
            {
                int l = Number(level.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value);
                if (l is > 1 and <= 120) quest.MinLevel = l;
            }
            Match below = Regex.Match(plain + " " + story, @"more than level (\d+),? you can't accept", RegexOptions.IgnoreCase);
            if (below.Success) { quest.MaxLevel = Number(below.Groups[1].Value); quest.MinLevel = null; }
            // "Reached Level 63 and under Level 70".
            Match under = Regex.Match(plain, @"\bunder Level (\d+)", RegexOptions.IgnoreCase);
            if (under.Success && Number(under.Groups[1].Value) > 1) quest.MaxLevel = Number(under.Groups[1].Value) - 1;
            // A level objective of the total skill level is no acceptance gate.
            if (quest.Kind == "Level" && _levelScopes.GetValueOrDefault(id) == "TOTAL") quest.MinLevel = null;
            // Givers and turn-in.
            int giver;
            if (quest.Kind is "Kill" or "Visit" or "Earn" or "Skill" or "Level")
                giver = reportTo ?? previousNpc.GetValueOrDefault(group, 0);
            else
            {
                giver = chain ? previousNpc.GetValueOrDefault(group, 0) : reportTo ?? 0;
                if (giver == 0) giver = reportTo ?? 0;
                quest.Target = reportTo ?? giver;
            }
            if (giver == 0) giver = DefaultGiver(category);
            if (quest.Kind is "Talk" or "Bring" && quest.Target == 0) quest.Target = giver;
            quest.Giver = giver;
            previousNpc[group] = quest.Kind is "Talk" or "Bring" ? quest.Target : giver;
            if (chain && previousQuest.TryGetValue(group, out QuestOut? before))
            {
                quest.Prerequisites = new List<int> { before.Id };
                before.Next = id;
            }
            previousQuest[group] = quest;
            // Repetition, events, rewards.
            if (Regex.IsMatch(plain + " " + story + " " + caption, @"once every 8 hours|every 8 hours", RegexOptions.IgnoreCase)) quest.CooldownHours = 8;
            else if (!chain && (category.Contains("Daily", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(caption + " " + story, @"\bdaily\b|repeatable", RegexOptions.IgnoreCase)))
                quest.CooldownHours = 24;
            quest.Event = EventWindow(category);
            if (nt?.B is { Length: > 0 } rewards) ApplyRewards(quest, rewards);
            if (quest.Experience == 0 && quest.Gold == 0 && quest.RewardItems == null)
            {
                int hint = quest.MinLevel ?? 20;
                quest.Gold = 500 * hint;
                quest.Experience = 20000 * hint;
                quest.Skill = "PROFESSION";
            }
            if (skillKey != null)
            {
                // QuestDefinition.Skill is the objective of a Skill step; its experience reward moves to SkillRewards.
                if (quest.Experience > 0 && quest.Skill != skillKey) (quest.SkillRewards ??= new SortedDictionary<string, int>())[quest.Skill ?? "PROFESSION"] = quest.Experience;
                quest.Experience = 0;
                quest.Skill = skillKey;
            }
            quest.Source = (nt != null
                    ? $"Tasks.ini [-{id}] '{caption}' ({category}) [high: id, title, text]; NewTask.idres [{nt.Category}-{id}] requirement, turn-in NPC and rewards [high]; objective '{objective}' parsed{parsedFrom} [medium]"
                    : $"Tasks.ini [-{id}] '{caption}' ({category}) [high: id, title, text]; objective '{objective}' parsed from the summary{parsedFrom} [medium]; giver {(reportTo != null ? "named in the text" : "[server]")}; rewards [low]")
                + (chain ? "; chain: next step received automatically (fandom 'Quests') [high]" : "")
                + (quest.CooldownHours is int h ? $"; repeatable every {h} h ({(h == 8 ? "text" : "daily category")}) [medium]" : "")
                + (quest.Event != null ? $"; event window {quest.Event} [server]" : "");
            _journalTexts[id] = (category, caption, plain, story);
            _quests.Add(quest);
            existing.Add(id);
            built++;
            if (nt != null) linked++;
            if (objective != "report") parsed++;
            kinds[quest.Kind] = kinds.GetValueOrDefault(quest.Kind) + 1;
        }
        int curated = ApplyJournalOverrides070();
        // Level steps: QuestDefinition.Skill names the level (PROFESSION or TOTAL); the experience reward moves to SkillRewards.
        foreach (QuestOut quest in _quests.Where(q => q.Kind == "Level" && _levelScopes.ContainsKey(q.Id)))
        {
            if (quest.Experience > 0) (quest.SkillRewards ??= new SortedDictionary<string, int>())[quest.Skill ?? "PROFESSION"] = quest.Experience;
            quest.Experience = 0;
            quest.Skill = _levelScopes[quest.Id];
        }
        Curate070Quests();
        SpawnQuestMonsters070(newTasks);
        _newTasks070 = newTasks;
        _journalNote = $"0.70 journal: {built} quests built ({linked} with NewTask navigation, {parsed} with a parsed objective; parser {string.Join(", ", kinds.Select(k => $"{k.Key} {k.Value}"))}; {curated} curated objectives; NewTask categories {newCategories.Count}";
    }

    private QuestOut? Quest(int id) => _quests.FirstOrDefault(q => q.Id == id);

    /// <summary>Steps whose objective came from the story's instruction sentence (their monsters are placed after the others').</summary>
    private readonly HashSet<int> _storyObjectives = new();

    /// <summary>A place named in a summary ("Go to Lisbon", "Go back to Genoa Port", "Landed on Santa Maria Island Beach"): the scene of that name, else the city's port scene.</summary>
    private int? VisitScene(string place)
    {
        string n = Norm(place);
        int exact = _scenes.Values.Where(s => Norm(s.Name) == n).OrderBy(s => s.Id).Select(s => s.Id).FirstOrDefault();
        if (exact != 0) return exact;
        int port = _scenes.Values.Where(s => s.Kind is "dock" or "city" && Norm(s.Name).StartsWith(n, StringComparison.Ordinal)).OrderBy(s => s.Kind == "city" ? 0 : 1).ThenBy(s => s.Id).Select(s => s.Id).FirstOrDefault();
        return port != 0 ? port : null;
    }

    /// <summary>Quests whose facts come from fan pages and the ebook rather than the journal text alone.</summary>
    private void Curate070Quests()
    {
        int migna = AllNpcs().Where(n => n.Scene == 1601002 && n.Name == NameOf("npc51001")).Select(n => n.Id).FirstOrDefault();
        int tom = AllNpcs().Where(n => n.Scene == 1601002 && n.Name == NameOf("npc51002")).Select(n => n.Id).FirstOrDefault();
        int messenger = AllNpcs().Where(n => n.Scene == 1601002 && n.Name == NameOf("hdnpc020")).Select(n => n.Id).FirstOrDefault();
        int keeper = AllNpcs().Where(n => n.Scene == 1601022 && n.Name == NameOf("npc60104")).Select(n => n.Id).FirstOrDefault();
        string Name(string key) => _client.Name(key) ?? key;
        const string item = "Task";
        if (Quest(86) is { } rowan && migna != 0)
        {
            rowan.Kind = "Kill"; rowan.Giver = migna; rowan.Target = 0; rowan.TargetName = Name("IDNAME_FightNpc04021"); rowan.Count = 1; rowan.Targets = null;
            rowan.Gold = 0; rowan.Experience = 0; rowan.Skill = null;
            EnsureItem("DJ003508", 190101, 100000, item, 13, 1, "0.70 namelist DJ003508 (Lv2 Kiss of Holy Gun manual) [high: name]; photo, price [low]");
            rowan.RewardItems = new List<QuestItemOut> { new() { Name = "DJ003508" } };
            rowan.Source = "Tasks.ini [-86] (Captain Migna: 'Taskmaster Rowan injured us. If you can avenge us, I will reward you') [high]; fandom 'Hurricane Island Instance': the one-off quest to kill the first-floor boss pays a level 2 Kiss of the Holy Gun manual [high]";
        }
        if (Quest(87) is { } map && tom != 0)
        {
            map.Kind = "Earn"; map.Giver = tom; map.Target = 0; map.Count = 12_500_000; map.Fee = 12_500_000; map.Repeatable = true;
            map.Gold = 0; map.Experience = 0; map.Skill = null; map.Requires = null; map.Item = null;
            EnsureItem("Prop00017", 190101, 12_500_000, item, 13, 1, "0.70 namelist Prop00017 'Swamp map' [high]; price from Tasks.ini [-87] [high]; photo [low]");
            map.RewardItems = new List<QuestItemOut> { new() { Name = "Prop00017" } };
            map.Source = "Tasks.ini [-87] 'Marish of Hurricane Island': Captain Migna's sailor sells the swamp map for 12,500,000 silver coins [high] (fandom: Tom, 7.5 million in later versions); repeatable purchase [server]";
        }
        if (Quest(118) is { } key && keeper != 0)
        {
            key.Kind = "Bring"; key.Giver = keeper; key.Target = keeper; key.Item = "propDJ3133"; key.TargetName = "propDJ3133"; key.Count = 4; key.Requires = null; key.Repeatable = true;
            EnsureItem("propDJ3133", 190101, 1, item, 13, 1, "0.70 namelist propDJ3133 'Guardian's Heart' [high]; dropped by Cliff Valley Guardians [server]");
            EnsureItem("Prop00018", 190101, 1, item, 13, 1, "0.70 namelist Prop00018 'Key to grave' [high]");
            key.RewardItems = new List<QuestItemOut> { new() { Name = "Prop00018" } };
            key.Gold = 0; key.Experience = 0; key.Skill = null;
            key.Source = "Tasks.ini [-118] 'Key to grave' (collect 4 hearts of Cliff Valley Guardians) [high]; fandom: the floor-3 NPC exchanges the 4 boss items for a permanent key to the fourth floor ('daily') [high]; Guardian's Heart = propDJ3133 [medium]";
        }
        if (Quest(119) is { } dante && keeper != 0)
        {
            dante.Kind = "Kill"; dante.Giver = keeper; dante.Target = 0; dante.TargetName = Name("IDNAME_FightNpc04084"); dante.Count = 1; dante.Targets = null;
            EnsureItem("DJ006639", 190101, 1000000, item, 13, 1, "0.70 namelist DJ006639 'Flawless diamond' [high]");
            dante.RewardItems = new List<QuestItemOut> { new() { Name = "DJ006639", Amount = 2 } };
            dante.Gold = 0; dante.Experience = 0; dante.Skill = null;
            dante.Source = "Tasks.ini [-119] 'Kill head of grave robbers Dante' [high]; fandom: the floor-3 NPC's one-off quest to kill the floor-4 boss pays 2 flawless diamonds [high]";
        }
        // Trinket Map for the colony line (Tasks.ini [-150]: 'get Trinket Map from Hell Messenger at the Hurricane Island').
        if (messenger != 0)
        {
            EnsureItem("propDJ3151", 190101, 1, item, 13, 1, "0.70 namelist propDJ3151 'Trinket Map' [high]");
            _quests.Add(new QuestOut
            {
                Id = 90150, Name = "The Hell Messenger's Trinket Map", Kind = "Kill", Category = "Colony", Giver = messenger, TargetName = Name("IDNAME_FightNpc04201"), Count = 1,
                RewardItems = new List<QuestItemOut> { new() { Name = "propDJ3151" } }, Repeatable = true,
                Offer = "The map you seek is guarded by the pirates' king in the secret cave. Bring me proof that Harold VII has fallen, and the Trinket Map is yours.",
                Done = "Take the map. Do not ask where it leads.",
                Source = "Tasks.ini [-150]: the Trinket Map comes from the Hell Messenger on Hurricane Island [high]; how he gives it (kill the 6F boss Harold VII) [server]; id 90150 server-only [server]",
            });
        }
        // The colony line (IGG City-Building System: minister quests 145-147, emperor 148-150, Cornerstone + Discovery Captain).
        int minister = AllNpcs().Where(n => n.Scene == CityScene(1024) && n.Name == NameOf("NPC02456")).Select(n => n.Id).FirstOrDefault();
        foreach (int id in new[] { 145, 146, 147, 148, 149, 150 })
            if (Quest(id) is { } colony)
            {
                colony.Category = "Colony";
                if (minister != 0) { colony.Giver = minister; if (colony.Target != 0) colony.Target = minister; }
                string? article = id switch { 145 => "propDJ3147", 146 => "propDJ3148", 147 => "propDJ3149", 150 => "propDJ3151", _ => null };
                if (article != null)
                {
                    EnsureItem(article, 190101, 1, item, 13, 1, $"0.70 namelist {article} '{Name(article)}' (colony quest article) [high]");
                    colony.Kind = "Bring"; colony.Item = article; colony.TargetName = article; colony.Count = 1; colony.Requires = null; colony.Target = minister;
                }
                if (id is 148 or 150) colony.Fee = 25_000_000;
                if (id == 148) { colony.Kind = "Earn"; colony.Count = 25_000_000; }
                if (id == 149) { colony.Kind = "Talk"; colony.Target = minister; }
                colony.Gold = 0; colony.Experience = 0; colony.Skill = null;
                colony.MinSkills = new SortedDictionary<string, int> { ["SKILL_NAVIGATE"] = 20 };
                colony.Prerequisites = id switch { 148 => null, 149 => new List<int> { 148 }, 150 => new List<int> { 149 }, _ => null };
                colony.PrerequisiteAny = id == 148 ? new List<int> { 145, 146, 147 } : null;
                colony.Next = null;
                colony.Source += "; IGG 'To Build the Port' (givers: the minister, then the emperor of the same nation; 20+ navigation; 148 after any of 145-147) [high]";
                if (id == 150)
                {
                    colony.Repeatable = true;
                    EnsureItem("propDJ3150", 190101, 1, item, 13, 1, "0.70 namelist propDJ3150 'Corerstone' (cornerstone) [high]");
                    colony.RewardItems = new List<QuestItemOut> { new() { Name = "propDJ3150" } };
                }
                foreach (string want in new[] { "propDJ3147", "propDJ3148", "propDJ3149" })
                    EnsureItem(want, 190101, 1, item, 13, 1, $"0.70 namelist {want} '{Name(want)}' (colony quest article) [high]");
            }
        // The ebook daily instance quests (ebooktask [EB030902]): giver, level window, rewards; targets are the server's
        // populations of those dungeons (Mallorca caves, Crete maze, Madagascar cave, Taj Mahal, Imperial Mausoleum).
        foreach ((int id, string keyName, string giverName, int scene, string target, int min, int exp, int gold) in new[]
                 {
                     (618, "oldcopy0030", "Sandy", 1508011, "Giant Lizard", 25, 8_000_000, 1), (619, "oldcopy0017", "Samaris", 1505999, "Black Widow", 25, 8_000_000, 1),
                     (620, "oldcopy0019", "Paul", 1503001, "Caveman Chieftain", 50, 12_000_000, 2), (621, "NPC04855", "Larry", 1048999, "Phantom", 50, 12_000_000, 2),
                     (622, "", "Juice", 1058999, "Guardian Beast", 50, 30_000_000, 3),
                 })
        {
            if (Quest(id) is not { } daily) continue;
            string who = keyName.Length > 0 && _client.Name(keyName) is { } known ? known : giverName;
            int giverId = _scenes.ContainsKey(scene) ? Npc070(scene, keyName.Length > 0 ? keyName : null, who, "daily", $"ebooktask.ini [EB030902] 'Starts at ...'s {giverName}' [high]; NewTask.idres go-to link [high]") : 0;
            if (giverId != 0) daily.Giver = giverId;
            daily.Kind = "Kill"; daily.TargetName = target; daily.Count = 1; daily.Targets = null; daily.Target = 0;
            daily.MinLevel = min; daily.MaxLevel = 120; daily.CooldownHours = 24;
            daily.Experience = exp; daily.Skill = "PROFESSION"; daily.Gold = 0;
            EnsureItem("DJ007069", 190101, 100000, item, 13, 1, "0.70 namelist DJ007069 'Rare Gold' [high]");
            daily.RewardItems = new List<QuestItemOut> { new() { Name = "DJ007069", Amount = gold } };
            daily.Source += $"; ebooktask.ini [EB030902] (giver, level window, experience and Rare Gold) [high]; target '{target}' = the server's monster of that dungeon [medium]";
        }
        // Mayan instance quests (fandom: three daily quests from NPCs inside, an extra one for the Evil Beast Trainer).
        foreach ((int id, int scene, string npc, string target) in new[]
                 { (623, 1602101, "Mayan Priest", "FightNpc04274"), (624, 1602102, "Mayan Villager", "FightNpc04333"), (625, 1602103, "Mayan Soldier", "FightNpc04273"), (613, 1602101, "Mayan Priest", "FightNpc04325") })
        {
            if (Quest(id) is not { } maya) continue;
            int giverId = AllNpcs().Where(n => n.Scene == scene && n.Name == npc).Select(n => n.Id).FirstOrDefault();
            if (giverId == 0) continue;
            maya.Kind = "Kill"; maya.Giver = giverId; maya.Target = 0; maya.TargetName = Name(target); maya.Count = 1; maya.Targets = null;
            maya.CooldownHours = 24; maya.MinLevel = 120; maya.Experience = 45_000_000; maya.Skill = "PROFESSION"; maya.Gold = 0;
            if (id == 613) { EnsureItem("call0700", 190101, 1, item, 13, 1, "0.70 namelist call0700 'Puma Whistle' [high]"); maya.RewardItems = new List<QuestItemOut> { new() { Name = "call0700" } }; }
            maya.Source += "; fandom 'Mayan Instance' (quest NPCs inside the instance, targets per floor, Puma Whistle for the Evil Beast Trainer) [high]; experience [server]";
        }
        if (Quest(879) is { } lance && AllNpcs().FirstOrDefault(n => n.Scene == 1601002 && n.Name == "Lance") is { Id: > 0 } found)
        {
            lance.Kind = "Talk"; lance.Target = found.Id; lance.MinLevel = 110;
            lance.Source += "; Lance on Hurricane Island (NewTask [59-879] text) [high]";
        }
    }

    /// <summary>
    /// Kill targets nobody spawns yet but the 0.70 namelist knows as a creature (the Crete labyrinth's Black Widow, the
    /// Taj Mahal's Syren): a small pack (or one boss) in the scene the quest's go-to link names, else the giver's place
    /// [low: where and how many]; level from the quest (or the scene's monsters) [server].
    /// </summary>
    private void SpawnQuestMonsters070(Dictionary<int, NewTaskEntry> newTasks)
    {
        _monsterNames = null;
        var creatures = _creatures.Values.Where(c => c.NameSource != "none").GroupBy(c => Norm(c.Name)).ToDictionary(g => g.Key, g => g.First());
        int nextId = _monsters.Max(m => m.Id) + 1, spawned = 0;
        var spawnedNames = new HashSet<string>(_monsters.Select(m => Norm(m.Name)));
        foreach (var hand in _handMonsters.EnumerateArray()) spawnedNames.Add(Norm(hand.GetProperty("Name").GetString()));
        var done = new HashSet<string>();
        // Pass 1: targets a creature model names (the earlier rounds' spawns keep their ids); pass 2: curated places and
        // namelist fighters with a stand-in body (journal round 5).
        for (int pass = 1; pass <= 2; pass++)
        foreach (QuestOut quest in _quests.Where(q => q.Kind == "Kill").OrderBy(q => _storyObjectives.Contains(q.Id) ? 1 : 0).ThenBy(q => q.Id).ToList())
        {
            List<string> names = (quest.Targets?.Select(t => t.Name) ?? new[] { quest.TargetName ?? "" }).ToList();
            _questSpawnScenes.TryGetValue(quest.Id, out int forcedScene);
            foreach (string name in names)
            {
                if (name.Length == 0 || done.Contains(Norm(name)) || Regex.IsMatch(name, @"(?:\bShip|Flagship)$", RegexOptions.IgnoreCase)) continue;
                // Pass 2 also takes the server's spellings and aliases (Bewitch Mummies = Bewitched Mummy) as placed.
                bool known = spawnedNames.Contains(Norm(name)) || spawnedNames.Contains(Norm(Regex.Replace(name, "s$", "")))
                             || pass == 2 && spawnedNames.Any(s => QuestNames.SameCreature(name, s));
                // A curated scene wants the monster there even when it stands elsewhere (Guarding Elftigers on Ulleung).
                if (known && (forcedScene == 0 || _monsters.Any(m => m.Scene == forcedScene && QuestNames.Matches(name, m.Name)))) continue;
                creatures.TryGetValue(Norm(name), out CreatureOut? creature);
                if (creature == null) creatures.TryGetValue(Norm(Regex.Replace(name, "s$", "")), out creature);
                string? namelistKey = NamelistCreatures().GetValueOrDefault(Norm(name)) ?? NamelistCreatures().GetValueOrDefault(Norm(Regex.Replace(name, "(?<=m)en$", "an")));
                // Only names the client knows as a creature (model name or namelist fighter) get a body.
                if (creature == null && namelistKey == null && forcedScene == 0) continue;
                if ((creature != null && forcedScene == 0) != (pass == 1)) continue;
                // Go-to links of the requirement, then of the story (a gate requirement leaves the place to the story).
                string raw = newTasks.TryGetValue(quest.Id, out NewTaskEntry? nt) ? nt.N + " " + nt.T : "";
                int sceneId = forcedScene != 0 ? forcedScene : GoLinks(raw).Select(l => l.Scene).FirstOrDefault(s => s != 0 && _scenes[s].Kind is "suburb" or "island" or "instance");
                if (sceneId == 0)
                {
                    int giverScene = AllNpcs().Where(n => n.Id == quest.Giver).Select(n => n.Scene).FirstOrDefault();
                    string place = PlaceOfScene(giverScene);
                    sceneId = _scenes.Values.Where(s => s.Place == place && s.Kind is "suburb" or "island").OrderBy(s => s.Id).Select(s => s.Id).FirstOrDefault();
                }
                if (sceneId == 0 || _scenes[sceneId].Surface == null) continue;
                (int Model, string Why)? body = creature != null ? (creature.Model, $"creature model {creature.Model} ({creature.NameSource}) [medium]") : NearestModel(name, sceneId);
                if (body == null) continue;
                string canonical = creature?.Name ?? (namelistKey != null ? _client.Name(namelistKey)! : name);
                done.Add(Norm(name));
                int count = quest.Targets?.FirstOrDefault(t => t.Name == name)?.Amount ?? quest.Count;
                bool boss = count <= 1;
                int level = quest.MinLevel ?? (_monsters.Where(m => m.Scene == sceneId).Select(m => m.Level).DefaultIfEmpty(20).Max() + 2);
                var spots = PlaceMonsters(_scenes[sceneId], new List<(int, bool, int, int)> { (level, boss, boss ? 1 : 4, 9000 + quest.Id) });
                var (hp, attack, defence, hit, dodge, gold, goldMax) = Stats070(level, boss ? 2 : 0, population070: false);
                foreach (Vector3 at in spots[0])
                {
                    _monsters.Add(new MonsterOut
                    {
                        Id = nextId++, Scene = sceneId, Model = body.Value.Model, Name = canonical, Level = level, Hp = hp, Tier = boss ? 2 : 0, Attack = attack, Defence = defence,
                        Hit = hit, Dodge = dodge, Aggressive = true, Gold = gold, GoldMax = goldMax, X = R2(at.X), Y = R2(at.Y + 0.05f), Z = R2(at.Z),
                        Source = $"0.70 quest target of Tasks.ini [-{quest.Id}] '{quest.Name}' [high: name{(namelistKey != null ? " " + namelistKey : "")}]; {body.Value.Why}; scene {sceneId} {(forcedScene != 0 ? "named by the quest text (curated)" : "from the quest's go-to link or giver's place")} [low]; level, stats, count [server]; {LandHpFit.LandNote(boss ? 2 : 0)}",
                    });
                    spawned++;
                }
                spawnedNames.Add(Norm(canonical));
                // The journal's spelling ("Small Wildmen") counts the placed monster ("Small Wildman").
                if (!QuestNames.Matches(name, canonical))
                {
                    if (quest.TargetName == name) quest.TargetName = canonical;
                    foreach (QuestItemOut target in quest.Targets ?? new List<QuestItemOut>()) if (target.Name == name) target.Name = canonical;
                }
            }
        }
        _monsterNames = null;
        _notes.Add($"0.70 quest targets spawned: {spawned} monster(s) of {done.Count} kind(s)");
        // Kill targets nobody spawns (land monsters; ship classes are sea encounters and counted apart).
        foreach (MonsterOut m in _monsters) spawnedNames.Add(Norm(m.Name));
        bool Spawned(string name) => spawnedNames.Contains(Norm(name)) || spawnedNames.Contains(Norm(Regex.Replace(name, "s$", "")))
            || spawnedNames.Any(s => s.EndsWith(Norm(name), StringComparison.Ordinal) || Norm(name).EndsWith(s, StringComparison.Ordinal) && s.Length > 3);
        var missing = _quests.Where(q => q.Kind == "Kill" && q.Id < 2000)
            .SelectMany(q => q.Targets?.Select(t => t.Name) ?? new[] { q.TargetName ?? "" })
            .Where(n => n.Length > 0 && !Regex.IsMatch(n, @"\bship$", RegexOptions.IgnoreCase) && !Spawned(n)).Distinct().OrderBy(n => n).ToList();
        _notes.Add($"0.70 kill targets with no monster of exactly that name (the server also matches spellings and aliases, Data/QuestNames.cs; ships are sea classes): {missing.Count}" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
    }
}
