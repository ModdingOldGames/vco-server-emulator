using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    private static GeneratedHeader Header(params string[] sources) => new() { Sources = sources.ToList() };

    private void WriteAll()
    {
        Directory.CreateDirectory(_output);
        string Out(string name) => Path.Combine(_output, name);

        Json.Write(Out("scenes.json"), new
        {
            Header = Header("resource/ini/scenes/<id>.ini (flags, premodel list, walk_patch GM)", "resource/ini/window/map/<id>.ini (name, frame, marks)",
                "resource/UI/lang/china/mapped/namelist.idres (English names)", "resource/ini/window/switchscene.ini [selectpic]"),
            Scenes = _scenes.Values.OrderBy(s => s.Id),
        });
        KeepGatesOnOpenGround();
        ArriveInTheOpen();
        AlignInstancePortals();
        Json.Write(Out("scenelinks.json"), new
        {
            Header = Header("map marks (exits, buildings, world-map ports)", "scene kinds", "Curated.cs exit tables", "see Evidence per link"),
            UseRange = 6f,
            Links = _links.OrderBy(l => l.Id),
        });
        Json.Write(Out("npcs.json"), new
        {
            Header = Header("map marks naming services", "hand-made data/game/npcs.json (models, option texts, Athens shops)", "data/game/fan/gamefaqs-vken85.json (shop lists)",
                "data/game/fan/fandom-trade-goods.json (trader goods when the FAQ has none)"),
            Npcs = _npcs.OrderBy(n => n.Id),
        });
        Json.Write(Out("monsters.json"), new
        {
            Header = Header("resource/ini/objects/33*.ini (creature models, names)", "scene INI premodel lists (spawn hints)", "data/game/fan/gamefaqs-vken85.json (enemies by port)",
                "Curated.cs (names, models, instance populations, level bands)"),
            Creatures = _creatures.Values,
            Spawns = _monsters.OrderBy(m => m.Id),
        });
        Json.Write(Out("guards.json"), new
        {
            Header = Header("data/game/research-070/bbo/bbo_atlas_guards_070.csv (BBO live guard posts, Generator.BboSpawns070)"),
            Surveyed = _bboGuardScenes,
            Posts = _bboGuardPosts,
        });
        // Buffs first: an article a journal step registered as a quest article but that carries a buff becomes the buff's consumable.
        WriteBuffs(Out("buffs.json"));
        Json.Write(Out("items.json"), new
        {
            Header = Header("resource/ini/window/buyview.ini (trade goods, bale icons)", "data/game/fan/gamefaqs-vken85.json (prices)", "data/game/fan/fandom-trade-goods.json (levels)"),
            Goods = _goods,
            ItemProps = _itemProps,
            ItemPropsResearch = _researchProps,
            Sources = _goodsSources,
        });
        Json.Write(Out("strings.json"), new
        {
            Header = Header("resource/UI/lang/china/mapped/namelist.idres", "server-only quest articles (Generator.Journal070Objectives.cs ServerArticles)"),
            Strings = Renamed(Merged(new SortedDictionary<string, string>(_client.Names, StringComparer.Ordinal), _extraStrings)),
        });
        // the names of the server-only articles (OVR, OVS, OVQ keys) for the OpenVCO client, which only knows the install's
        // namelist: tools/sync-unity.sh copies the file to StreamingAssets/OpenVCO, UiText.Get reads it. The corrected names
        // (NameFixes) too, or the client shows the install's name beside the server's texts
        Json.Write(Out("server-articles.json"), new SortedDictionary<string, string>(
            _extraStrings.Where(p => _client.Name(p.Key) == null).Concat(NameFixes).ToDictionary(p => p.Key, p => p.Value), StringComparer.Ordinal));
        WriteCatalogs(Out);
        WriteGameplay(Out);
        WriteResearch070(Out);

        var counts = new SortedDictionary<string, int>
        {
            ["Scenes"] = _scenes.Count,
            ["ScenesByKind.city"] = _scenes.Values.Count(s => s.Kind == "city"),
            ["ScenesByKind.dock"] = _scenes.Values.Count(s => s.Kind == "dock"),
            ["ScenesByKind.offshore"] = _scenes.Values.Count(s => s.Kind == "offshore"),
            ["ScenesByKind.suburb"] = _scenes.Values.Count(s => s.Kind == "suburb"),
            ["ScenesByKind.island"] = _scenes.Values.Count(s => s.Kind == "island"),
            ["ScenesByKind.interior"] = _scenes.Values.Count(s => s.Kind == "interior"),
            ["ScenesByKind.instance"] = _scenes.Values.Count(s => s.Kind == "instance"),
            ["ScenesByKind.ocean"] = _scenes.Values.Count(s => s.Kind == "ocean"),
            ["Marks"] = _scenes.Values.Sum(s => s.Marks.Count),
            ["Links"] = _links.Count,
            ["Links.fallback"] = _links.Count(l => l.Evidence.StartsWith("fallback")),
            ["Links.reverse"] = _links.Count(l => l.Evidence.StartsWith("reverse")),
            ["Npcs"] = _npcs.Count,
            ["Npcs.shops"] = _npcs.Count(n => n.Shop != null),
            ["Creatures"] = _creatures.Count,
            ["MonsterSpawns"] = _monsters.Count,
            ["MonsterScenes"] = _monsters.Select(m => m.Scene).Distinct().Count(),
            ["TradeGoods.new"] = _goods.Count,
            ["ItemProps.new"] = _itemProps.Count,
            ["Strings"] = _client.Names.Count,
            ["Recipes"] = _recipes.Count,
            ["LootTables"] = _lootTables.Count,
            ["GatheringNodes"] = _nodes.Count,
            ["MarketPorts"] = _ports.Count,
            ["Shipyards"] = _yards.Count,
            ["Quests"] = _quests.Count,
        };
        Json.Write(Out("summary.json"), new { Header = Header("this run"), Counts = counts, Notes = _notes });
        foreach ((string key, int value) in counts) Console.WriteLine($"{key,-28} {value}");
        Console.WriteLine($"{_notes.Count} note(s) in summary.json");
    }

    private void WriteCatalogs(Func<string, string> Out)
    {
        // Quests: journal entries (Tasks.ini) and task titles (task.ini).
        var journal = new List<object>();
        IniFile tasks = _client.Ini("ini/window/Tasks.ini");
        foreach (IniSection section in tasks.Sections.Skip(1))
        {
            if (!int.TryParse(section.Name, out int id)) continue;
            journal.Add(new { Id = id, Category = Clean(section.Get("Category")), Caption = Clean(section.Get("Caption")), Demand = Clean(section.Get("Context")), Summary = Clean(section.Get("Summary")) });
        }
        var titles = new SortedDictionary<int, string>();
        string placeholder = "$" + "{";
        foreach (IniEntry entry in _client.Ini("ini/window/task.ini").Global.Entries)
            if (int.TryParse(entry.Key, out int id) && entry.Value is { Length: > 0 and < 90 } value && !value.Contains(placeholder)) titles[id] = TextFixes.Title(id) ?? Clean(value);
        Json.Write(Out("catalog-quests.json"), new { Header = Header("resource/ini/window/Tasks.ini", "resource/ini/window/task.ini (short titles only)"), Journal = journal, Titles = titles });

        // Recipes: makingitem.ini requirement lines per craftable item.
        var recipes = new List<object>();
        foreach (IniSection section in _client.Ini("ini/window/makingitem.ini").Sections)
        {
            if (!section.Name.StartsWith("IDName", StringComparison.OrdinalIgnoreCase)) continue;
            int count = section.GetInt("attribR_count", 0);
            var requirements = Enumerable.Range(1, count).Select(i => Clean(section.Get("attribR" + i))).Where(s => s.Length > 0).ToList();
            recipes.Add(new { Item = section.Name, Name = _client.Name(section.Name), Requirements = requirements });
        }
        Json.Write(Out("catalog-recipes.json"), new { Header = Header("resource/ini/window/makingitem.ini"), Recipes = recipes });

        // Skills: the skill window's list (keys) with English names where the string table has them.
        var skills = new List<object>();
        foreach (IniSection section in _client.Ini("ini/window/skill.ini").Sections)
            foreach (IniEntry entry in section.Entries)
                if (int.TryParse(entry.Key, out int slot) && entry.Value is { Length: > 0 } key)
                    skills.Add(new { Group = section.Name, Slot = slot, Key = key.Trim(), Name = _client.Name(key) });
        Json.Write(Out("catalog-skills.json"), new { Header = Header("resource/ini/window/skill.ini"), Skills = skills });

        // Ships: hull models with size and speeds.
        var ships = new List<object>();
        foreach (IniSection section in _client.Ini("ini/shipinfo.ini").Sections.Skip(1))
        {
            if (!int.TryParse(section.Name, out int model)) continue;
            string? nameKey = _client.Exists($"ini/objects/{model}.ini") ? _client.Ini($"ini/objects/{model}.ini").Global.Get("MODELNAME")?.Trim() : null;
            ships.Add(new { Model = model, Name = _client.Name(nameKey), NameKey = nameKey, Size = section.GetFloat("ShipSize"), SpeedMax = section.GetFloat("speedmax"), FishNet = section.GetInt("FishNet") });
        }
        Json.Write(Out("catalog-ships.json"), new { Header = Header("resource/ini/shipinfo.ini", "resource/ini/objects/<model>.ini MODELNAME"), Ships = ships });

        // Items: trade goods (bales).
        var bales = _bales.Values.OrderBy(b => b.Key).Select(b => new { b.Key, Name = _client.Name(b.Key), BaleIcon = b.Icon, Photo = b.Icon - 10000, InServer = HandHasGoods(b.Key) }).ToList();
        Json.Write(Out("catalog-items.json"), new { Header = Header("resource/ini/window/buyview.ini"), TradeGoods = bales });
        WriteTooltips(Out("catalog-tooltips.json"));
    }

    private static SortedDictionary<string, string> Merged(SortedDictionary<string, string> names, IDictionary<string, string> extra)
    {
        foreach ((string key, string name) in extra) names.TryAdd(key, name);
        return names;
    }

    /// <summary>
    /// Namelist entries that give two different things one name; the replacement is the 0.70 client's own text for that key.
    /// US_ALCHEMY4 (Alchemy's active stunt) and US_TOXIC (Medicine's passive) are both "Poisoning" in namelist.idres; the
    /// Suspend.ini hover title of US_ALCHEMY4 reads "Poison" [client]. The instant healing potions IDName00013050-13052 (治疗药水,
    /// suspend_goods.ini "Recover 100 points of HP ... for once") share their English names with the lasting ones 3637/3639/3641
    /// (治愈药水): they are told apart by "(instant)" [server]. IDName00000255 (鼠尾草, the herb sage) is "Affine Cudweed" in
    /// English, while the recipes ask for "Sage": the English name of a wise man, IDName00006670. The herb carries both names [server].
    /// Three command-weapon drawings lost the word "Drawing" in the English namelist and so had the name of a sword; mapped.ini
    /// calls them drawings like the other 37 (NamelessDrawings) [client].
    /// US_FOUNDRY3 (Foundry, the weapons) and US_SEWING3 (Sewing, the clothes) are both "Rapid Repair" in the hover texts and share
    /// one picture; the namelist has "Rapid Repair" and "Rapid Repairing": they are named after what they mend [server].
    /// </summary>
    private static readonly Dictionary<string, string> NameFixes = new(StringComparer.Ordinal)
    {
        ["US_ALCHEMY4"] = "Poison",
        ["US_FOUNDRY3"] = "Rapid Repair: Weapons",
        ["US_SEWING3"] = "Rapid Repair: Clothes",
        ["IDName00000255"] = "Sage (Affine Cudweed)",
        ["IDName00013050"] = "Low-level Healing Potion (instant)",
        ["IDName00013051"] = "Secondary Healing Potion (instant)",
        ["IDName00013052"] = "High-level Healing Potion (instant)",
        ["IDName_XDJ001017"] = "Vice Admiral Command Sword Drawing",
        ["IDName_XDJ001019"] = "Command Officer Falchion Drawing",
        ["IDName_XDJ001027"] = "Vice Admiral Command Falchion Drawing",
        // the smiths' additional weapons (data/game/weapon-vendors.json): the namelist calls them "(Old)"
        ["ZZB005044"] = "Pig Iron Long Blade",
        ["ZZB005045"] = "Bronze Long Blade",
        ["ZZB005048"] = "Gold Long Blade",
        ["ZZB005049"] = "Purple Gold Long Blade",
        ["ZZB005128"] = "Pig Iron Giant Sword",
        ["ZZB005129"] = "Bronze Giant Sword",
        ["ZZB005132"] = "Gold Giant Sword",
        ["ZZB005133"] = "Purple Gold Giant Sword",
        ["ZZB005212"] = "Hunter's Gun",
        ["ZZB005213"] = "Dragon Long Spear",
        ["ZZB005216"] = "Trace Long Spear",
        ["ZZB005217"] = "Dark Gold Rifle",
        ["ZZB005254"] = "Pig Iron Axe",
        ["ZZB005296"] = "Pig Iron Broad Axe",
        ["ZZB005297"] = "Bronze Broad Axe",
        ["ZZB005300"] = "Gold Broad Axe",
        ["ZZB005301"] = "Purple Broad Axe",
    };

    private static SortedDictionary<string, string> Renamed(SortedDictionary<string, string> names)
    {
        foreach ((string key, string name) in NameFixes)
            if (names.ContainsKey(key)) names[key] = name;
        return names;
    }

    private static string Clean(string? text) => Regex.Replace(ClientData.Text(text), @"\\1c\d+#", "").Trim();
}
