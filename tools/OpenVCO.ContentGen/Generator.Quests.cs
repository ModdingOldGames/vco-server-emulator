using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

public sealed class QuestItemOut
{
    public string Name { get; set; } = "";
    public int Amount { get; set; } = 1;
    /// <summary>One of the choice set of a <see cref="QuestOut.RewardChoice"/> quest; the other rewards are always given.
    /// Written only when the choice set is not the whole list.</summary>
    public bool? Choice { get; set; }
}

/// <summary>Mirrors the server's QuestDefinition (src/VoyageCentury.Core/Data/Quests.cs).</summary>
public sealed class QuestOut
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "Talk";
    public string Category { get; set; } = "";
    public int Giver { get; set; }
    public int Target { get; set; }
    public string? TargetName { get; set; }
    public string? Item { get; set; }
    public int? Scene { get; set; }
    public int? DiscoveryId { get; set; }
    /// <summary>Dig quests: the treasure spot of treasures.json (QuestDefinition.Spot).</summary>
    public int? Spot { get; set; }
    public List<int>? Findings { get; set; }
    public List<int>? Ports { get; set; }
    public int? MoveRequired { get; set; }
    public int? RaiderTier { get; set; }
    public string? AllianceGroup { get; set; }
    public string? RewardTitle { get; set; }
    public int Count { get; set; } = 1;
    public int Gold { get; set; }
    public int Experience { get; set; }
    public string? Skill { get; set; }
    public int Reputation { get; set; }
    /// <summary>Slots added to every bag tab for good (QuestDefinition.BagSlots).</summary>
    public int? BagSlots { get; set; }
    public int Amity { get; set; }
    public List<QuestItemOut>? RewardItems { get; set; }
    /// <summary>True when the player gets one of <see cref="RewardItems"/>, not all of them (0.70 NewTask "Choose one of the
    /// following weapons", "1 pig iron weapon for the corresponding profession").</summary>
    public bool? RewardChoice { get; set; }
    /// <summary>QuestDefinition.RewardBuff: an effect of one hour (buffs.json).</summary>
    public string? RewardBuff { get; set; }
    /// <summary>QuestDefinition.ItemsOnce: a repeatable task's articles the first time only.</summary>
    public bool? ItemsOnce { get; set; }
    /// <summary>QuestDefinition.Tip: half a sentence of advice on the task page.</summary>
    public string? Tip { get; set; }
    public List<QuestItemOut>? GiveItems { get; set; }
    public List<int>? Prerequisites { get; set; }
    public List<int>? PrerequisiteAny { get; set; }
    public SortedDictionary<string, int>? MinSkills { get; set; }
    /// <summary>QuestDefinition.MinAnySkill: at least one of these skills at its level.</summary>
    public SortedDictionary<string, int>? MinAnySkill { get; set; }
    /// <summary>QuestDefinition.MinWeapon: any one weapon skill at this level.</summary>
    public int? MinWeapon { get; set; }
    /// <summary>QuestDefinition.WaitDays: game days before the step can be handed in.</summary>
    public int? WaitDays { get; set; }
    public int? Next { get; set; }
    public int? TravelTo { get; set; }
    /// <summary>QuestDefinition.StepOf: the task whose earlier step this is (that task keeps its id for the last step).</summary>
    public int? StepOf { get; set; }
    /// <summary>QuestDefinition.ReturnNpc: who takes the report of a Kill quest when it is not the giver.</summary>
    public int? ReturnNpc { get; set; }
    public string Offer { get; set; } = "";
    public string Done { get; set; } = "";
    public string? OfferKey { get; set; }
    /// <summary>Numbers of the offer that changed with the amounts (quest-amounts-reborn.json): was, is.</summary>
    public Dictionary<string, string>? Numbers { get; set; }
    public string? DoneKey { get; set; }
    /// <summary>0.70 quest-log line of a story step ("task:5160150") and its cleaned text (QuestDefinition.JournalKey).</summary>
    public string? JournalKey { get; set; }
    public string? Journal { get; set; }
    /// <summary>The story's ending summary on its last step ("task:5169000").</summary>
    public string? EndingKey { get; set; }
    public string? Ending { get; set; }
    public List<QuestItemOut>? Requires { get; set; }
    public string? Event { get; set; }
    public bool? Repeatable { get; set; }
    public List<QuestItemOut>? Targets { get; set; }
    public int? Fee { get; set; }
    /// <summary>QuestDefinition.ExactSilver: the silver the captain must carry at hand-in, judged and not taken.</summary>
    public int? ExactSilver { get; set; }
    /// <summary>QuestDefinition.Gain: an Earn quest counts what was gained since it was taken.</summary>
    public bool? Gain { get; set; }
    /// <summary>Sailors aboard at hand-in (QuestDefinition.Sailors).</summary>
    public int? Sailors { get; set; }
    public int? CooldownHours { get; set; }
    public int? MinLevel { get; set; }
    public int? MaxLevel { get; set; }
    public SortedDictionary<string, int>? SkillRewards { get; set; }
    public List<QuestDropOut>? Drops { get; set; }
    public string Source { get; set; } = "";
}

public sealed partial class Generator
{
    private const int FirstPrologueNpcId = 29001;
    private const string Parcel = "IDName00004671";
    private const string Letter = "IDName00004511";
    private readonly List<QuestOut> _quests = new();
    private FanFandomTasks? _merchantTasks;

    private readonly Dictionary<string, string> _taskTitles = new();

    private readonly Dictionary<string, Dictionary<string, string>> _menus = new(StringComparer.OrdinalIgnoreCase);

    private void ReadQuestSources()
    {
        foreach (IniEntry entry in _client.Ini("ini/window/task.ini").Global.Entries)
            if (int.TryParse(entry.Key, out int task)) _taskTitles[entry.Key.Trim()] = TextFixes.Title(task) ?? Clean(entry.Value);
        foreach (string file in _client.Files("ini/window/npc_menu", "*.ini"))
        {
            var menu = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(file, System.Text.Encoding.Latin1))
            {
                Match m = Regex.Match(line, @"^\s*(-?\d+)\s*=\s*(NpcTxt\d+)");
                if (m.Success) menu.TryAdd(m.Groups[1].Value, m.Groups[2].Value);
            }
            _menus[Path.GetFileNameWithoutExtension(file)] = menu;
        }
        string fan = Path.Combine(_fanFolder, "fandom-merchant-tasks.json");
        if (File.Exists(fan)) _merchantTasks = Json.Read<FanFandomTasks>(fan);
        else _notes.Add("fan table fandom-merchant-tasks.json missing: merchant tasks use the heuristic only");
    }

    /// <summary>NpcTxt keys of an npc_menu file's entries, '|'-joined (the server resolves them at run time).</summary>
    private string? MenuKeys(string menu, params int[] entries)
    {
        if (!_menus.TryGetValue(menu, out var map)) return null;
        var keys = entries.Select(e => map.GetValueOrDefault(e.ToString())).ToList();
        return keys.Any(k => k == null) ? null : string.Join("|", keys);
    }

    private string Title(int id)
    {
        string title = _taskTitles.GetValueOrDefault(id.ToString(), "");
        int hash = title.IndexOf('#');
        if (hash >= 0) title = title[(hash + 1)..];
        else title = Regex.Replace(title, @"^(Oslo|Hamburg|Reykjavik|London|Amsterdam|Bordeaux|Lisbon|Seville|Barcelona|Genoa|Venice|Athens|Istanbul|Beirut|Alexander|Tripoli|Algiers|Luanda|Mozambique|Sri Lanka|Suez)\s+", "");
        return Regex.Replace(title.Replace("--", "-"), @"\s+", " ").Trim().TrimEnd('?').Trim();
    }

    private HashSet<int> HandQuestIds()
    {
        string path = Path.Combine(_gameFolder, "quests.json");
        if (!File.Exists(path)) return new HashSet<int>();
        return ReadJson("quests.json").EnumerateArray().Select(q => q.GetProperty("Id").GetInt32()).ToHashSet();
    }

    private void BuildQuests()
    {
        ReadQuestSources();
        HashSet<int> hand = HandQuestIds();
        EnsureItem(Parcel, 190101, 1, "Task", 13, 1, "task parcel (namelist 'Special Article') carried by delivery tasks; generic photo [low]");
        EnsureItem(Letter, 190101, 1, "Task", 13, 1, "prologue letter (namelist 'Letter from the Mystic Captain.'); generic photo [low]");
        BuildPrologueAndNovice();
        var npcs = AllNpcs();
        int Npc(string place, string name) => npcs.Where(n => n.Name == name && PlaceOfScene(n.Scene) == place).OrderBy(n => n.Id).Select(n => n.Id).FirstOrDefault();

        var ids = _taskTitles.Keys.Select(k => int.Parse(k)).Where(id => id >= 60100 && id < 99999 && id % 100 is > 0 and < 20).OrderBy(id => id).ToList();
        var made = new Dictionary<(int Category, int City), int>();
        int skipped = 0;
        foreach (int id in ids)
        {
            int category = id / 10000, city = id / 100 % 100;
            string place = _scenes.Values.Where(s => s.Group == 1000 + city).Select(s => s.Place).FirstOrDefault() ?? "";
            string role = category switch { 6 => "Ares Warrior Alliance Master", 7 => "Merchant Guild Master", 8 => "Master of Alliance", _ => "Adventurer Alliance Master" };
            int giver = place.Length > 0 ? Npc(place, role) : 0;
            if (giver == 0) { skipped++; continue; }
            int previous = made.GetValueOrDefault((category, city));
            made[(category, city)] = id;
            if (hand.Contains(id)) continue;
            int index = id % 100, tier = Curated.Tier(place);
            string title = Title(id);
            QuestOut? quest = category switch
            {
                6 => AresTask(id, title, place, giver, index, tier, npcs),
                7 => MerchantTask(id, title, place, giver, index, tier),
                8 => LabourTask(id, title, place, giver, index, tier),
                _ => AdventurerTask(id, title, place, giver, index, tier, npcs),
            };
            if (quest == null) { skipped++; continue; }
            quest.Id = id;
            quest.Name = title;
            quest.Category = category switch { 6 => "Ares", 7 => "Merchant", 8 => "Labour", _ => "Adventurer" };
            quest.Giver = giver;
            if (previous != 0) quest.Prerequisites = new List<int> { previous };
            quest.Source = $"task.ini {id} '{_taskTitles[id.ToString()]}' (id, title, city) [high]; giver: {place} {role} [high: role mark]; " + quest.Source;
            _quests.Add(quest);
        }
        _notes.Add($"quests: {_quests.Count} generated, {skipped} city task(s) skipped (no giver NPC or no objective)");
        ApplyResearchQuests();
    }

    // ---------------------------------------------------------------- prologue and the Athens novice line

    private void BuildPrologueAndNovice()
    {
        var npcs = AllNpcs();
        var docker = npcs.FirstOrDefault(n => n.Id == 120);
        var yardBoss = npcs.FirstOrDefault(n => n.Id == 121);
        int trader = npcs.FirstOrDefault(n => n.Scene == 1024001 && n.Name == "Trader").Id;
        if (docker.Id == 0 || yardBoss.Id == 0 || trader == 0 || !_scenes.TryGetValue(1900002, out SceneInfo? deck)) return;
        List<string>? yardShop = _handNpcs.EnumerateArray().Where(n => n.GetProperty("Id").GetInt32() == 121)
            .Select(n => n.GetProperty("Shop").EnumerateObject().First().Value.EnumerateArray().Select(e => e.GetString() ?? "").ToList()).FirstOrDefault();

        NpcOut Actor(int id, int scene, string nameKey, int model, float x, float z, params (string Action, string Text)[] options)
        {
            SceneInfo info = _scenes[scene];
            var ground = info.Ground(x, z);
            var npc = new NpcOut
            {
                Id = id, Scene = scene, Model = model, Name = _client.Name(nameKey) ?? nameKey, X = x, Y = ground.Y, Z = z,
                Greeting = "Good day.", Role = "prologue", Source = $"task_npc.ini names {nameKey} [high]; model reused from the hand-made Docker/Shipyard Boss [low]; position near the scene spawn [low]",
                Options = options.Select(o => new OptionOut { Action = o.Action, Text = o.Text }).ToList(),
            };
            _npcs.Add(npc);
            return npc;
        }
        float sx = deck.SpawnX, sz = deck.SpawnZ;
        NpcOut captain = Actor(FirstPrologueNpcId, 1900002, "IDName00005207", docker.Model, sx + 3f, sz + 3f, ("Quests", "Tasks"), ("Bye", "Goodbye"));
        NpcOut crew = Actor(FirstPrologueNpcId + 1, 1900002, "IDName00005208", docker.Model, sx - 3f, sz + 3f, ("Quests", "Tasks"), ("Bye", "Goodbye"));
        NpcOut boss = Actor(FirstPrologueNpcId + 2, 1900002, "IDName00005209", yardBoss.Model, sx + 6f, sz - 2f, ("Trade", "Trade"), ("Quests", "Tasks"), ("Bye", "Goodbye"));
        if (yardShop != null) boss.Shop = new SortedDictionary<int, List<string>> { [18] = yardShop };
        NpcOut langer = Actor(FirstPrologueNpcId + 3, 1024002, "IDName00005382", docker.Model, docker.X + 8f, docker.Z + 4f, ("Quests", "Tasks"), ("Bye", "Goodbye"));
        langer.Source = "task_npc.ini [24001] names Langer; gnnpc004/npc00001 menus: Langer waits at the Athens dock [high]; position next to the Docker [low]";

        string ammo = yardShop?.FirstOrDefault(k => NameOf(k).Contains("Cannonball", StringComparison.OrdinalIgnoreCase)) ?? "IDName00000333";
        const string prologue = "newplayertask.ini steps, task.ini 1101-1109/24100/24101, task_npc.ini actors [high: order and actors]; objectives where the text names them [medium]";
        QuestOut Step(int id, string name, string kind, int giver, int target, string offerKey, int next, string fallback)
            => new QuestOut { Id = id, Name = name, Kind = kind, Category = "Prologue", Giver = giver, Target = target, OfferKey = offerKey, Next = next == 0 ? null : next, Offer = fallback, Done = "Well done.", Source = prologue };
        _quests.Add(Step(24100, Title(24100).TrimEnd('.'), "Talk", 0, captain.Id, "tutorial:0|task:24100", 1101, "Welcome aboard. Talk to the Mystic Captain."));
        _quests.Add(Step(1101, "Take a Small Ship", "Talk", captain.Id, crew.Id, "tutorial:1|task:1101", 1104, "Take a small ship from the crew."));
        _quests.Add(Step(1104, "Buy Provisions", "Talk", crew.Id, crew.Id, "tutorial:2|tutorial:3|task:1104", 1105, "Go on talking with the crew and buy provisions."));
        _quests.Add(Step(1105, "Back to the Captain", "Talk", crew.Id, captain.Id, "task:1105", 1107, "The ship is ready: go back to the captain."));
        _quests.Add(Step(1107, "Arm the Ship", "Talk", captain.Id, boss.Id, "tutorial:5|task:1107", 1108, "Talk to the shipyard boss about weapons."));
        // Cannonballs are ship ammunition (not a bag item the journal can count): the step completes on the next talk.
        QuestOut cannon = Step(1108, "Buy Cannonballs", "Talk", boss.Id, boss.Id, "tutorial:6|task:1108", 1109, "Buy 100 cannonballs from the shipyard boss, then talk to him again.");
        cannon.Source += $"; the text asks for 100 cannonballs ({ammo}): ammunition is not counted [deviation]";
        _quests.Add(cannon);
        _quests.Add(Step(1109, "Weapons Ready", "Talk", boss.Id, captain.Id, "tutorial:7|task:1109", 24101, "The weapons are ready: report to the captain."));
        QuestOut letter = Step(24101, "Letter for Langer", "Deliver", captain.Id, langer.Id, "tutorial:8|task:24101", 1000, "Carry the captain's letter to Langer at the Athens dock. The crew sets sail.");
        letter.GiveItems = new List<QuestItemOut> { new() { Name = Letter } };
        letter.TravelTo = 1024002;
        letter.Done = "So the Mystic Captain sent you. Good.";
        letter.DoneKey = MenuKeys("npc02421", 11);
        letter.Experience = 1000;
        letter.Skill = "SKILL_NAVIGATE";
        // The Messenger Task ends with 3000 silver coins when the letter reaches the dock NPC (IGG community guide "Lesson 7:
        // Novice Task", via web search 2026-12-04) [medium]; it pays for a new captain's first lessons.
        letter.Gold = 3000;
        letter.Source += "; reward 3000 silver per the IGG novice-task guide [medium]";
        _quests.Add(letter);

        // Langer's novice line in Athens (npc02421 menu texts, in their order).
        const string novice = "npc_menu/npc02421.ini (Langer's lines, order) [high]; no client task id for steps after 1000: ids 1001-1006 are server-only, the journal shows no title [gap]";
        QuestOut Line(int id, string name, string kind, int giver, int target, int[] offer, int[] done, int next, string fallback)
            => new QuestOut { Id = id, Name = name, Kind = kind, Category = "Novice", Giver = giver, Target = target, OfferKey = MenuKeys("npc02421", offer), DoneKey = done.Length > 0 ? MenuKeys("npc02421", done) : null, Next = next == 0 ? null : next, Offer = fallback, Done = "Well done.", Source = novice };
        QuestOut first = Line(1000, Title(1000), "Talk", langer.Id, trader, new[] { 12, 13, 14, 15 }, Array.Empty<int>(), 1001, "Go into the city and see the Trader, then come back to me.");
        first.PrerequisiteAny = new List<int> { 24101, 44 };
        first.Source = "task.ini 1000 'Novice Task: Athens' [high]; " + novice;
        _quests.Add(first);
        _quests.Add(Line(1001, "Meet the Shipyard Boss", "Talk", trader, yardBoss.Id, new[] { 17, 18 }, Array.Empty<int>(), 1002, "Now find the Shipyard Boss on the dock and repair your ship."));
        QuestOut repaired = Line(1002, "Report to Langer", "Talk", yardBoss.Id, langer.Id, new[] { 20 }, new[] { 22, 23, 24 }, 1003, "Go back to Langer.");
        repaired.Gold = 500;
        _quests.Add(repaired);
        QuestOut earn = Line(1003, "Earn 10,000 Silver Coins", "Earn", langer.Id, 0, new[] { 25, 26 }, new[] { 35, 36 }, 1004, "Earn 10,000 silver coins: you cannot survive at sea without money.");
        earn.Count = 10000;
        earn.Experience = 2000;
        earn.Skill = "SKILL_SPEECHCRAFT";
        _quests.Add(earn);
        QuestOut voyage = Line(1004, "Voyage Level 11", "Skill", langer.Id, 0, new[] { 37, 38 }, new[] { 47 }, 1005, "Raise your Voyage skill to level 11.");
        voyage.Skill = "SKILL_NAVIGATE";
        voyage.Count = 11;
        _quests.Add(voyage);
        QuestOut pirates = Line(1005, "Sink 10 Pirate Ships", "Kill", langer.Id, 0, new[] { 40, 41, 42 }, new[] { 49, 50, 51 }, 1006, "Sink 10 pirate ships.");
        // the menu's own words: "Try to sink 10 Peg Leg Ships now" (any kind of them: TargetNames.ShipClasses); was our "Light Pirate Ship"
        pirates.TargetName = "Peg Leg Ship";
        pirates.Tip = "Look for their smugglers and raiders on the high seas; cargo in your hold draws them. Leave the Armed Ships of the Crete Battlefield alone until the shipyard has rebuilt your ship.";
        pirates.Count = 10;
        pirates.Reputation = 200;
        pirates.Experience = 5000;
        pirates.Skill = "SKILL_SEABATTLE";
        pirates.Source += "; target and number from the menu ('10 Peg Leg Ships') [high]; any Peg Leg kind counts and the tip are ours [server]";
        _quests.Add(pirates);
        QuestOut rank = Line(1006, "Apply for a Social Status", "Rank", langer.Id, 0, new[] { 53 }, new[] { 55, 56 }, 0, "Apply for a Social Status at the Official, then come back.");
        rank.Count = 1;
        rank.Gold = 1000;
        _quests.Add(rank);
    }

    // ---------------------------------------------------------------- city tasks

    private (int Map, float X, float Z)? PortPosition(string place)
        => _ports.FirstOrDefault(p => p.Place == place) is { Map: > 0 } port ? (port.Map, port.X, port.Z) : null;

    /// <summary>Other places with the given NPC role, nearest first on the world map.</summary>
    private List<(string Place, int Npc)> NearestWith(string place, string role, List<(int Id, int Scene, string Name, float X, float Y, float Z, List<string>? Goods, int Model)> npcs)
    {
        var here = PortPosition(place);
        return npcs.Where(n => n.Name == role && PlaceOfScene(n.Scene) is { Length: > 0 } p && p != place && p != "Prologue")
            .GroupBy(n => PlaceOfScene(n.Scene)).Select(g => (Place: g.Key, Npc: g.OrderBy(n => n.Id).First().Id))
            .OrderBy(p => PortPosition(p.Place) is { } there && here is { } h && there.Map == h.Map
                ? MathF.Sqrt((there.X - h.X) * (there.X - h.X) + (there.Z - h.Z) * (there.Z - h.Z)) : 100000f)
            .ThenBy(p => p.Place, StringComparer.Ordinal).ToList();
    }

    private List<(string Name, int Model, int Level, int Count)> LocalMonsters(string place)
    {
        var list = new List<(string, int, int, int)>();
        foreach (JsonElement m in _handMonsters.EnumerateArray())
            if (PlaceOfScene(m.GetProperty("Scene").GetInt32()) == place)
                list.Add((m.GetProperty("Name").GetString() ?? "", m.GetProperty("Model").GetInt32(), m.GetProperty("Level").GetInt32(), 1));
        foreach (MonsterOut m in _monsters.Where(m => PlaceOfScene(m.Scene) == place))
            list.Add((m.Name, m.Model, m.Level, 1));
        return list.GroupBy(m => m.Item1).Select(g => (g.Key, g.First().Item2, g.Max(x => x.Item3), g.Count())).OrderBy(m => m.Item3).ThenBy(m => m.Key, StringComparer.Ordinal).ToList();
    }

    private static readonly Dictionary<string, string> EnemyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hyena"] = "wild wolf", ["hyenas"] = "wild wolf", ["wolves"] = "wolf", ["poet"] = "depressed poet", ["goat"] = "bellwether", ["spider"] = "spider",
    };

    private static string Singular(string word) => word.EndsWith("ies") ? word[..^3] + "y" : word.EndsWith("ves") ? word[..^3] + "f" : word.EndsWith("s") && !word.EndsWith("ss") ? word[..^1] : word;

    private static HashSet<string> Words(string text) => Norm(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Singular).ToHashSet();

    private static readonly Regex SeaWords = new(@"pirate|smuggl|raiding|armed ship|sea battle|serpent|golden eye|navy|falcon|steel tooth|merchant ships|sink", RegexOptions.IgnoreCase);
    private static readonly Regex DeliverWords = new(@"letter|escort|present|goods|cargo|going to|medicine|consignment|information|handmaiden|scholar|help (the )?(tailor|merchants|alliance|old woman)|fetch|clocks|drawing|translation|wish", RegexOptions.IgnoreCase);
    private static readonly Regex HuntWords = new(@"\b(kill|hunt|eliminate|slaughter|strength|warrior|frenzied|show)\b", RegexOptions.IgnoreCase);

    private QuestOut AresTask(int id, string title, string place, int giver, int index, int tier, List<(int Id, int Scene, string Name, float X, float Y, float Z, List<string>? Goods, int Model)> npcs)
    {
        int scale = 1 + tier;
        var quest = new QuestOut { Gold = (100 + 50 * index) * scale, Experience = (400 + 100 * index) * scale, Skill = "SKILL_HAND", Reputation = 10 + 10 * index * scale, Amity = 1, Target = giver };
        var monsters = LocalMonsters(place);
        HashSet<string> words = Words(title);
        string norm = Norm(title);
        foreach ((string alias, string to) in EnemyAliases) if (words.Contains(Singular(alias))) norm += " " + to;

        // 1. A drop of a local monster named in the title: bring it.
        foreach (var monster in monsters)
            if (_lootByModel.TryGetValue(monster.Model, out string? table))
                foreach (LootOut drop in _lootTables[table])
                {
                    string last = Singular(Norm(NameOf(drop.Item)).Split(' ').Last());
                    if (!words.Contains(last)) continue;
                    quest.Kind = "Bring";
                    quest.Item = drop.Item;
                    quest.TargetName = drop.Item;
                    quest.Count = 5;
                    quest.Offer = $"Bring me {quest.Count} {NameOf(drop.Item)} from the {monster.Name}s near {place}.";
                    quest.Done = "Just what we needed.";
                    quest.Source = $"objective: bring {NameOf(drop.Item)} dropped by {monster.Name} (title names the drop) [medium]; counts and rewards [low]";
                    return quest;
                }
        // 2. A local monster named in the title, or a hunting title: kill.
        var named = monsters.Where(m => Norm(m.Name).Length > 0 && (norm.Contains(Norm(m.Name)) || Words(m.Name).Any(w => w.Length > 3 && words.Contains(w)))).ToList();
        if (named.Count > 0 || (HuntWords.IsMatch(title) && !SeaWords.IsMatch(title) && monsters.Count > 0))
        {
            var target = named.Count > 0 ? named.Last() : monsters.Last();
            bool boss = monsters.Count >= 4 && target == monsters.Last() && target.Count == 1;
            quest.Kind = "Kill";
            quest.TargetName = target.Name;
            quest.Count = boss ? 1 : 6;
            quest.Offer = $"The {target.Name}s around {place} are a danger to travellers. Defeat {quest.Count} of them.";
            quest.Done = "The roads are safer now. Well fought.";
            quest.Source = $"objective: kill {target.Name} ({(named.Count > 0 ? "named in the title" : "strongest local enemy")}) [medium]; counts and rewards [low]";
            return quest;
        }
        // 3. Sea battle titles: sink pirate ships.
        if (SeaWords.IsMatch(title))
        {
            quest.Kind = "Kill";
            quest.TargetName = tier <= 0 ? "Light Pirate Ship" : "Pirate Ship";
            quest.Count = 3 + index / 3;
            quest.Skill = "SKILL_SEABATTLE";
            quest.Offer = $"Pirates harass the sea lanes off {place}. Sink {quest.Count} of their ships.";
            quest.Done = "The sea lanes are safer now.";
            quest.Source = $"objective: sink '{quest.TargetName}' (sea title; the server's sea NPCs) [low]; counts and rewards [low]";
            return quest;
        }
        // 4. Errands: carry a parcel to the alliance master of the nearest other port (or the one the title names).
        if (DeliverWords.IsMatch(title))
            return Delivery(quest, title, place, "Ares Warrior Alliance Master", npcs, index);
        // 5. Legends and expeditions: visit an instance or cave of the place, else its suburb.
        return Expedition(quest, place, index);
    }

    private QuestOut Delivery(QuestOut quest, string title, string place, string role, List<(int Id, int Scene, string Name, float X, float Y, float Z, List<string>? Goods, int Model)> npcs, int index)
    {
        var options = NearestWith(place, role, npcs);
        var named = options.FirstOrDefault(o => Norm(title).Contains(Norm(o.Place)));
        var to = named.Npc != 0 ? named : options.Count > 0 ? options[(index - 1) % Math.Min(3, options.Count)] : default;
        if (to.Npc == 0) return Expedition(quest, place, index);
        quest.Kind = "Deliver";
        quest.Target = to.Npc;
        quest.GiveItems = new List<QuestItemOut> { new() { Name = Parcel } };
        quest.Offer = $"Take this parcel to the {role} of {to.Place}.";
        quest.Done = $"The parcel from {place}? Thank you, captain.";
        quest.Source = $"objective: deliver a parcel to {to.Place} ({(named.Npc != 0 ? "named in the title" : "a near port")}) [low]; rewards [low]";
        return quest;
    }

    private QuestOut Expedition(QuestOut quest, string place, int index)
    {
        var candidates = _scenes.Values.Where(s => s.Place == place && s.Kind is "instance" or "suburb" or "island" && s.Id < 1900000).OrderBy(s => s.Kind == "suburb" ? 1 : 0).ThenBy(s => s.Id).ToList();
        if (candidates.Count == 0) candidates = _scenes.Values.Where(s => s.Place == place && s.Kind is "dock" or "offshore").OrderBy(s => s.Id).ToList();
        if (candidates.Count == 0) return quest;
        SceneInfo scene = candidates[(index - 1) % candidates.Count];
        quest.Kind = "Visit";
        quest.Scene = scene.Id;
        quest.TargetName = scene.Name;
        quest.Offer = $"Go to the {scene.Name} and find out what is happening there, then report back.";
        quest.Done = "So that is what goes on there. Good work.";
        quest.Source = $"objective: visit {scene.Id} {scene.Name} (expedition title) [low]; rewards [low]";
        return quest;
    }

    private QuestOut? MerchantTask(int id, string title, string place, int giver, int index, int tier)
    {
        var quest = new QuestOut { Target = giver, Skill = "SKILL_SPEECHCRAFT", Amity = 1 };
        FanTask? fan = _merchantTasks?.Tasks.FirstOrDefault(t => (FindPlace(t.City) ?? FindPlace(Curated.PlaceAliases.GetValueOrDefault(Norm(t.City), t.City))) == place && t.Index == index);
        if (fan != null && fan.Goods.Select(g => FindBale(g.Name)).FirstOrDefault(b => b != null) is { } bale)
        {
            FanTaskGood good = fan.Goods.First(g => FindBale(g.Name)?.Key == bale.Key);
            quest.Kind = "Bring";
            quest.Item = bale.Key;
            quest.TargetName = bale.Key;
            quest.Count = Math.Max(1, good.Quantity);
            // The wiki's rewards are from later versions (up to millions of silver): capped to twice the goods' value.
            int value = quest.Count * Math.Max(20, PriceOfItem(bale.Key));
            quest.Gold = Math.Min(fan.Silver ?? int.MaxValue, Math.Max(200, value * 2));
            quest.Experience = Math.Min(fan.Eloquence ?? int.MaxValue, 1000 * (1 + tier) * index);
            quest.Reputation = fan.Reputation ?? 10 * (1 + tier);
            quest.Amity = fan.Amity is int a and > 0 ? Math.Min(a, 10) : 1;
            if (fan.PurchasingLevel > 1) quest.MinSkills = new SortedDictionary<string, int> { ["US_TRADE"] = fan.PurchasingLevel };
            quest.Offer = $"The guild needs {quest.Count} {NameOf(bale.Key)}" + (good.City is { Length: > 0 } c && Norm(c) != Norm(place) ? $" (try {c})." : ".");
            quest.Done = "Fine goods. The guild thanks you.";
            string others = fan.Goods.Count > 1 ? $"; the wiki lists {fan.Goods.Count} goods, the server asks for the first known one [deviation]" : "";
            quest.Source = $"fandom Merchant Tasks {fan.City} #{fan.Index} '{fan.Name}' (goods, quantity, purchasing level) [medium: same order as task.ini]; rewards from the wiki capped to 2x the goods' value [low]{others}";
            return quest;
        }
        // Heuristic: a trade good named in the title, else a good of the nearest other producing port.
        string? key = _bales.Where(b => Words(title).Contains(Singular(b.Key.Split(' ').Last()))).Select(b => b.Value.Key).FirstOrDefault();
        string from = place;
        if (key == null)
        {
            var here = PortPosition(place);
            var other = _ports.Where(p => p.Place != place && p.Produces.Count > 0)
                .OrderBy(p => here is { } h && p.Map == h.Map ? MathF.Sqrt((p.X - h.X) * (p.X - h.X) + (p.Z - h.Z) * (p.Z - h.Z)) : 100000f).ThenBy(p => p.Place, StringComparer.Ordinal)
                .Skip((index - 1) % 3).FirstOrDefault();
            if (other == null) return null;
            // a guess by position: goods put on sale since 2026-12-24 must not move the goods of the other tasks
            var added = GoodsOnSale070().Select(r => r["item"]).Append(KeyOf("Lichee") ?? "").ToHashSet();
            // nor do the goods four traders regained on 2026-12-25 (Curated.GoodsAliases); elsewhere those goods count as before
            var regained = (_faq?.Ports ?? new List<FanPort>()).Where(p => (FindPlace(p.Name) ?? FindPlace(Curated.PlaceAliases.GetValueOrDefault(Norm(p.Name), p.Name))) == other.Place)
                .SelectMany(p => p.Goods).Where(g => Curated.GoodsAliases.ContainsKey(g.Name)).Select(g => FindBale(g.Name)?.Key).ToHashSet();
            var goods = other.Produces.Keys.Where(k => !added.Contains(k) && !regained.Contains(k)).ToList();
            if (goods.Count == 0) return null;
            key = goods[(index - 1) % goods.Count];
            from = other.Place;
        }
        quest.Kind = "Bring";
        quest.Item = key;
        quest.TargetName = key;
        quest.Count = 10 + 5 * index;
        quest.Gold = Math.Max(200, quest.Count * Math.Max(20, PriceOfItem(key)) * 3 / 2);
        quest.Experience = 1000 * (1 + tier) + 200 * index;
        quest.Reputation = 10 * (1 + tier) * index;
        quest.Offer = $"The guild needs {quest.Count} {NameOf(key)}" + (from != place ? $" from {from}." : ".");
        quest.Done = "Fine goods. The guild thanks you.";
        quest.Source = $"objective: bring {NameOf(key)} ({(from == place ? "named in the title" : $"produced in {from}, a near port")}) [low]; counts and rewards [low]";
        return quest;
    }

    private static readonly (string Pattern, string Skill)[] LabourSkills =
    {
        ("mining|ore", "SKILL_MINING"), ("lumber|timber", "SKILL_LUMBER"), ("planting|coffee|thyme|notoginseng|chamomile", "SKILL_PLANTING"),
        ("ship-?building|figurehead|ship equipment|sailing preparation", "SKILL_SHIPBUILDING"), ("forging|weapon|axe|sword|broadax", "SKILL_FOUNDRY"),
        ("sewing|hat|dress|uniform", "SKILL_SEWING"), ("alchemy|potion|poison|antidote|incitantia|medicine", "SKILL_ALCHEMY"),
    };

    private QuestOut? LabourTask(int id, string title, string place, int giver, int index, int tier)
    {
        string skill = LabourSkills.FirstOrDefault(s => Regex.IsMatch(title, s.Pattern, RegexOptions.IgnoreCase)).Skill
            ?? LabourSkills[(index - 1) % LabourSkills.Length].Skill;
        int level = Math.Max(1, tier / 2 + 1);
        // The item: named in the title when the client knows it, else the skill's level-appropriate product.
        string? key = null;
        Match named = Regex.Match(title, @"^(?:Purchase |Make )?(.+?)$");
        if (KeyOf(named.Groups[1].Value) is { } k && KnownItem(k) && !Regex.IsMatch(title, @"^Task of", RegexOptions.IgnoreCase)) key = k;
        int count;
        if (key == null)
        {
            RecipeOut? recipe = _recipes.Where(r => r.Category == skill).OrderBy(r => Math.Abs(r.SkillLevel - (1 + (level - 1) * 10))).ThenBy(r => r.Name, StringComparer.Ordinal).FirstOrDefault();
            if (recipe == null) return null;
            key = recipe.Name;
            count = skill is "SKILL_MINING" or "SKILL_LUMBER" ? 20 : skill == "SKILL_ALCHEMY" ? 5 : 1;
        }
        else
        {
            count = (_itemProps.TryGetValue(key, out var props) && props.TryGetValue("ItemType", out object? t) && t.ToString() == "10") || _handProps.TryGetProperty(key, out JsonElement hp) && hp.TryGetProperty("ItemType", out JsonElement it) && it.ToString() == "10" ? 1 : 10;
        }
        if (skill == "SKILL_PLANTING" && _crops.Count > 0 && key == null) key = _crops[0].Key;
        int scale = 1 + tier;
        return new QuestOut
        {
            Kind = "Bring",
            Target = giver,
            Item = key,
            TargetName = key,
            Count = count,
            Gold = (150 + 50 * index) * scale,
            Experience = 800 * scale,
            Skill = skill,
            Reputation = 20 * scale,
            Amity = 1,
            MinSkills = new SortedDictionary<string, int> { [skill] = 1 },
            Offer = $"The workshops need {count} {NameOf(key)}. Make or gather them and bring them to me.",
            Done = "Good, honest work.",
            Source = $"objective: bring {count} {NameOf(key)} ({skill}, {(Regex.IsMatch(title, "^Task of", RegexOptions.IgnoreCase) ? "the skill's entry recipe" : "named in the title")}) [low]; rewards [low]",
        };
    }

    private QuestOut AdventurerTask(int id, string title, string place, int giver, int index, int tier, List<(int Id, int Scene, string Name, float X, float Y, float Z, List<string>? Goods, int Model)> npcs)
    {
        int scale = 1 + tier;
        var quest = new QuestOut { Target = giver, Gold = (120 + 40 * index) * scale, Experience = (600 + 150 * index) * scale, Skill = "SKILL_NAVIGATE", Reputation = 15 * index, Amity = 1 };
        if (Regex.IsMatch(title, "information|sending", RegexOptions.IgnoreCase))
            return Delivery(quest, title, place, "Adventurer Alliance Master", npcs, index);
        if (Regex.IsMatch(title, "shell|sea", RegexOptions.IgnoreCase) && _scenes.Values.FirstOrDefault(s => s.Place == place && s.Kind == "offshore") is { } offshore)
        {
            quest.Kind = "Visit";
            quest.Scene = offshore.Id;
            quest.TargetName = offshore.Name;
            quest.Offer = $"Sail out to the {offshore.Name} and search the waters.";
            quest.Done = "A fine find.";
            quest.Source = $"objective: visit the offshore scene {offshore.Id} (sea title) [low]; rewards [low]";
            return quest;
        }
        // Discoveries: the place's own suburb or islands first, then nearer ports' suburbs.
        var around = new List<SceneInfo>();
        around.AddRange(_scenes.Values.Where(s => s.Place == place && s.Kind is "suburb" or "island" or "instance" && s.Id < 1900000).OrderBy(s => s.Id));
        foreach (var other in NearestWith(place, "Adventurer Alliance Master", npcs).Take(3))
            around.AddRange(_scenes.Values.Where(s => s.Place == other.Place && s.Kind is "suburb" or "island").OrderBy(s => s.Id));
        if (around.Count == 0) return Expedition(quest, place, index);
        SceneInfo scene = around[(index - 1) % around.Count];
        quest.Kind = "Visit";
        quest.Scene = scene.Id;
        quest.TargetName = scene.Name;
        quest.Offer = $"Explorers report something remarkable near the {scene.Name}. Go and see for yourself.";
        quest.Done = "Remarkable. The alliance will record your discovery.";
        quest.Source = $"objective: visit {scene.Id} {scene.Name} (discovery title; the 2007 discovery system is not modelled) [low]; rewards [low]";
        return quest;
    }

    private void WriteQuests(Func<string, string> Out)
    {
        Json.Write(Out("quests.json"), new
        {
            Header = Header("resource/ini/window/task.ini (ids, titles)", "resource/ini/window/npc_menu/*.ini + NpcMenuStr.ini (dialogue keys, resolved at run time)",
                "resource/ini/window/newplayertask.ini, task_npc.ini (prologue)", "data/game/fan/fandom-merchant-tasks.json", "Generator.Quests.cs heuristics (see Source per quest)"),
            Quests = _quests.OrderBy(q => q.Id),
        });
        Json.Write(Out("discoveries.json"), new
        {
            Header = Header("resource/ini/window/finding_animal/conch/nature/plant/relic.ini (id, name key, grade)", "namelist.idres ('... Discovery Logbook' items)",
                "Generator.Discovery.cs (spot placement near ports by grade band) [low]"),
            Discoveries = _discoveries.OrderBy(d => d.Id),
        });
    }
}
