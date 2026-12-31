using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Treasure hunting from the player guide "TREASURES GUIDE" (IGG English forum, EmptySun, 2008-02-17; the treasure tables
/// credited to "thalia"), data/game/research-070/treasure-guide-2008/treasures_guide_2008-02-17_art.csv (the guide's art tables as facts; guide line
/// numbers kept). 2008 English source:
/// right era, confidence [medium]. Every value written here cites "treasure guide 2008-02-17 [medium]" with the line number;
/// what the guide does not give is marked [estimate].
/// - Pieces: the four 0.70 piece articles cbtsp1-4 (Metal Board, Slate, Old scroll, Parchment); the treasure maps TreasureMap1-4
///   (namelist "Treasure Map") are registered as articles.
/// - The Barcelona Treasure Hunter (map mark IDName00000637) puts pieces of one type together: 6 = level 1, 12+ may give
///   level 2, 24+ level 3, 50+ level 4, at most 60; the guide's costs 6: 54k, 12: 216k, 24: 864k, 50: 3,750k, 60: 5,400k are
///   exactly 1,500 x pieces^2, which gives the other counts [derived].
/// - Map authenticators (200,000 a map): Adatol (Seville), Philhouse (Oslo, the guide's -27.7, 98.8 is the 0.70 map mark),
///   Cathelin (Cape Town), Butcher Li (Beijing tavern) and the guide's "Palma (Athens tavern)", read as Pamafes of the 0.70
///   Athens tavern [low]. The 0.70 Seville, Cape Town and Athens taverns are no scenes of this server, so those three stand
///   beside the city's tavern keeper.
/// - Treasures: the art tables per treasure level (Rep and Money: the reputation and silver an identifier pays for the
///   authenticated treasure, as for every discovery of the client's finding catalogues; the art treasures are the
///   finding_conch entries 101-187) and the weapon/equipment lists. Places become dig spots in those scenes; level 2+ spots
///   outside towns are guarded (guide: "high lvl treasures are guarded ... those buried in cities are not"), the guardians
///   are dormant monsters (SummonedBy "treasure:&lt;spot&gt;") woken by the first dig [estimate: which and how many].
/// - The treasure conch spots at sea of Generator.Discovery become the "flashing places on the high sea" that give pieces
///   (guide: "not findings"); the treasures themselves are only dug up.
/// Output: treasures.json (rules, treasures, dig spots, piece spots, NPC ids); items, NPCs, guardians and discoveries in place.
/// </summary>
public sealed partial class Generator
{
    private const string TreasureGuideTag = "treasure guide 2008-02-17 [medium]";
    private const string TreasureGuideFile = "treasures_guide_2008-02-17_art.csv";
    /// <summary>Raw NPC options (ClientSession.Treasure): 660 the Treasure Hunter's menu, 661 authenticate a treasure map.</summary>
    private const int OptTreasureHunter = 660, OptTreasureAuthenticate = 661;

    private static readonly string[] TreasurePieceItems = { "cbtsp1", "cbtsp2", "cbtsp3", "cbtsp4" };
    private static readonly string[] TreasureMapItems = { "TreasureMap1", "TreasureMap2", "TreasureMap3", "TreasureMap4" };

    /// <summary>Guide names whose normalised form differs from the 0.70 name (finding_conch.ini / namelist).</summary>
    private static readonly Dictionary<string, (string Key, string Note)> TreasureGuideAliases = new(StringComparer.Ordinal)
    {
        ["incense burner of xuande emperor"] = ("IDName00000874", "0.70 'Incense Burners of Xuande Imperial'"),
        ["pottery figures of warriors horses in mausoleum of first emperor of qin"] = ("IDName00000876", "0.70 'Pottery figures of warriors and horses in Mausoleum of First Imperial of Qin'"),
        ["dancers shiva siva"] = ("IDName00000871", "0.70 'Siva'"),
        ["drawing of travellers arnid streams and mountains"] = ("IDName00000863", "0.70 'Drawing of Travelers Amid Streams and Mountains'"),
        ["the tales of genji"] = ("IDName00000857", "0.70 'The Tale of Genji'"),
        ["dream pool essays meng xi bi tan"] = ("IDName00000858", "0.70 'Dream Pool Essays'"),
        ["iron maiden"] = ("IDName00000879", "0.70 'Iron Virgin' (listed twice by the guide)"),
        ["journey into the west"] = ("IDName00000890", "0.70 'Journey to the West'"),
        ["nature s design"] = ("IDName00000877", "0.70 'Nature's design'"),
        ["romance of three kingdoms"] = ("IDName00000891", "0.70 'Romance of the three kingdoms'"),
        ["korea great treasury scriptures"] = ("IDName00000895", "0.70 'Korean Great Treasury Scriptures'"),
        ["statue of bodhisattva avolokiteshvara"] = ("IDName00000896", "0.70 'Statue of Bodhisattva Avalokiteshvara'"),
        ["hippocratess notebook"] = ("IDName00000901", "0.70 'Hippocratic medical book'"),
        ["hannibal war diary"] = ("IDName00000899", "0.70 'Tome of Hannibal'"),
        ["sun tsu s art of war"] = ("IDName00000897", "0.70 'Sun Tsu's Art of War'"),
        ["hello kitty"] = ("cbt_5784", "0.70 'Lucky Cat' [low: identity]"),
        ["the globe"] = ("cbt_5785", "0.70 'Globe'"),
        ["bigfoot"] = ("cbt_5790", "0.70 'Huge Footprint' [low: identity]"),
        ["silver shield"] = ("cbt_5792", "0.70 'Mithril shield' [low: identity]"),
        ["pirates diary"] = ("cbt_5803", "0.70 'Pirate's logbook'"),
        ["sun rock"] = ("cbt_5808", "0.70 'SunStone'"),
        ["amour in maximilian style"] = ("cbt_5796", "0.70 'Armor in Maximilian Style'"),
        ["voyage century"] = ("cbt_5809", "0.70 'The Voyage Century'"),
        ["jiaoweiqin"] = ("IDName00000859", "pinyin of the Chared End Chinese Zither (same Rep) [low]"),
        ["ouxue pu"] = ("IDName00000861", "same Rep and Money as Classical Scenario of Weiqi [low]"),
        ["xuanyi tie"] = ("IDName00000862", "same Money as Writing Model by ZhangXu [low]"),
    };

    /// <summary>The weapon and equipment treasures of the guide (lines 186-228): 0.70 article, guide level, stats as the guide
    /// gives them (null = not given), place words and guardian name words.</summary>
    private sealed record TreasureGear(string GuideName, string? Key, int Level, int Line, string Text, string Place = "", string Guards = "",
        string? Skill = null, int? Need = null, int? Attack = null, int? Hit = null, int? Hp = null, int? Defence = null, int? Dodge = null, string Note = "");

    private static readonly TreasureGear[] TreasureGears =
    {
        new("Golden compass", "IDName00004404", 1, 190, "91 maneuverability to equip - explore success +50%", "Madagascar cave", "Tiger,Caveman"),
        new("Pilot Suits Male", "IDName00000695", 1, 191, "48 seabattle", "Las Palmas", Skill: "SKILL_SEABATTLE", Need: 48),
        new("Pilot Suits Female", "IDName00000696", 1, 191, "48 seabattle", "Las Palmas", Skill: "SKILL_SEABATTLE", Need: 48),
        new("Guardian suit Male", "IDName00000707", 1, 192, "58 sea battle", "Istanbul docks", Skill: "SKILL_SEABATTLE", Need: 58),
        new("Guardian suit Female", "IDName00000708", 1, 192, "58 sea battle", "Istanbul docks", Skill: "SKILL_SEABATTLE", Need: 58),
        new("Challenger suit Male", "IDName00000703", 2, 197, "53 sea battle - def 66, dodge 25", Skill: "SKILL_SEABATTLE", Need: 53, Defence: 66, Dodge: 25),
        new("Challenger suit Female", "IDName00000704", 2, 197, "53 sea battle - def 66, dodge 25", Skill: "SKILL_SEABATTLE", Need: 53, Defence: 66, Dodge: 25),
        new("Patrollers suit Male", "IDName00000715", 2, 198, "63 sea battle - def 89, dodge 30", Skill: "SKILL_SEABATTLE", Need: 63, Defence: 89, Dodge: 30),
        new("Patrollers suit Female", "IDName00000716", 2, 198, "63 sea battle - def 89, dodge 30", Skill: "SKILL_SEABATTLE", Need: 63, Defence: 89, Dodge: 30),
        new("Sword of Damocles", "IDName00000373", 2, 199, "75 Sword - atk 150, acc 40, hp 50", "Goree Dungeon", Skill: "SKILL_SWORD", Need: 75, Attack: 150, Hit: 40, Hp: 50),
        new("Femal Chain helmet", null, 2, 200, "54 sea battle - def 20, hp 200", "Sicily cave", Note: "0.70 has no Female Chain Helmet article (IDName_XZB001102 is a later key)"),
        new("Astrology Crystal Ball", "IDName00004397", 2, 201, "ring -- SP +1000", "Double axe labyrinth", "Spider,Witch", Note: "SP +1000 not modelled"),
        new("Aladdin's Lamp", "IDName00004400", 2, 202, "Summons Genie; 3 uses", Note: "the genie is not modelled"),
        new("Pharao's Mace", "IDName00000467", 2, 203, "75 Axe - atk 192, acc 40, hp 50, guarded by pharaoh", "Alexander Pyramid top", "Pharaoh", Skill: "SKILL_AXE", Need: 75, Attack: 192, Hit: 40, Hp: 50,
            Note: "place: the guide names no place, only the pharaoh: the Pyramid top of the Lord of Pharaoh [low]"),
        new("Halfmoon Scimitar", "IDName00000420", 2, 204, "75 Falchion - atk 175, acc 40, HP 50", "Alexander Pyramid", "Mummy", Skill: "SKILL_FALCHION", Need: 75, Attack: 175, Hit: 40, Hp: 50, Note: "the guide's Grave Keeper is no 0.70 Pyramid monster: its mummies guard instead"),
        new("Original Type of Musket", null, 2, 205, "Gun", Note: "IDName_XZB000061 is a later key; not an 0.70 article"),
        new("Indian Glass Sword", "IDName00000381", 3, 210, "81 sword", Skill: "SKILL_SWORD", Need: 81),
        new("Raiden", null, 3, 211, "81 Axe", Note: "no 0.70 article of this name"),
        new("Pure gold mask", "EspRes000015", 3, 212, "HP+1000 permanently on armour", "Congo jungle", Note: "no monster spawn (guide); the armour bonus is not modelled"),
        new("Magical flute", "IDName00004403", 3, 213, "lure mobs up to 35 meters away to you; cooling time 5 seconds", "Hamburg suburb", Note: "the lure is modelled on use (ClientSession.Treasure: monsters within 35 m come, 5 s cooling)"),
        new("Murasama the Demon Sword", "IDName00000428", 3, 214, "81 Falchion", Skill: "SKILL_FALCHION", Need: 81),
        new("Hammer of Thunder", "IDName00000475", 3, 215, "???"),
        new("King's mask", null, 4, 221, "def +30 dodge +10", Note: "no 0.70 article of this name; the 0.70 Mask of Prince Lanting (IDName00004394, a level 4 treasure in the IGG jewellery guide) may be it [low: identity]"),
        new("Crystal shoes", "IDName00004406", 4, 222, "movement speed +50%", Note: "the speed bonus is not modelled"),
        new("Potion of devils", null, 4, 223, "+100 HP", Note: "not mapped: the 0.70 Devil's Flask (IDName00004405, 52pk 2005 魔怪之瓶 '+100 HP per use') is likely it [low: identity]; the flask's use is modelled (ClientSession.Treasure)"),
        new("Excalibur", null, 4, 224, "85 sword", "London", Note: "0.70 has 'Excalibur Falchion' (IDName00000378), a falchion, not registered: the guide says sword"),
        new("Spear of Longinus", "IDName00000479", 4, 225, "95 axe", Skill: "SKILL_AXE", Need: 95),
        new("Axe of Minotaur", null, 4, 226, "99 axe - att 314, acc 60, HP 500", Note: "not mapped: 0.70 has 'Axe of Minotor' (IDName00000477, Axe 95, woniu 319/60/500) besides the later 'Refine Axe of Minotaur' (IDName00013229); mapping it would add a guarded level 4 spot"),
        new("Gigantic Sword", "IDName00000388", 4, 227, "91 sword", Skill: "SKILL_SWORD", Need: 91),
        new("Armor of Mulan", "IDName00000756", 4, 228, "98 sea battle female(only?) - def 210, dodge 60, hp 500", Skill: "SKILL_SEABATTLE", Need: 98, Defence: 210, Dodge: 60, Hp: 500,
            Note: "0.70 'Mulan Chain Robe' [low: identity]"),
    };

    private sealed class TreasureOut
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string GuideName { get; set; } = "";
        public int Level { get; set; }
        public string Kind { get; set; } = "art";
        public int Reputation { get; set; }
        public int Silver { get; set; }
        public int Discovery { get; set; }
        public List<int> Spots { get; set; } = new();
        public string Source { get; set; } = "";
    }

    private sealed class TreasureSpotOut
    {
        public int Id { get; set; }
        public string Treasure { get; set; } = "";
        public int Scene { get; set; }
        public float X { get; set; }
        public float Z { get; set; }
        public bool Guarded { get; set; }
        public List<int> Guardians { get; set; } = new();
        public string Source { get; set; } = "";
    }

    private sealed class PieceSpotOut
    {
        public int Id { get; set; }
        public int Scene { get; set; }
        public float X { get; set; }
        public float Z { get; set; }
        public string Source { get; set; } = "";
    }

    private sealed record GuideArtRow(int Line, string Name, int? Level, int Rep, int Money, string Place);

    private static string GuideCite(int line) => $"{TreasureGuideTag} line {line}";

    private static int GuideNumber(string text) => int.Parse(Regex.Replace(text, "[^0-9]", ""), CultureInfo.InvariantCulture);

    /// <summary>The art tables of the guide as a fact table (treasures_guide_2008-02-17_art.csv: guide_line, level, name,
    /// reputation, money, place; level empty = the guide's "Unknown" table).</summary>
    private static List<GuideArtRow> ReadGuideArt(string path)
    {
        var rows = new List<GuideArtRow>();
        List<List<string>> table = ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF'));
        if (table.Count == 0) return rows;
        List<string> head = table[0];
        int Col(string name) => head.IndexOf(name);
        int cLine = Col("guide_line"), cLevel = Col("level"), cName = Col("name"), cRep = Col("reputation"), cMoney = Col("money"), cPlace = Col("place");
        foreach (List<string> r in table.Skip(1))
        {
            if (r.Count <= cMoney || r[cName].Length == 0) continue;
            int? level = int.TryParse(r[cLevel], NumberStyles.Integer, CultureInfo.InvariantCulture, out int lv) ? lv : null;
            rows.Add(new GuideArtRow(int.Parse(r[cLine], CultureInfo.InvariantCulture), r[cName], level,
                int.Parse(r[cRep], CultureInfo.InvariantCulture), int.Parse(r[cMoney], CultureInfo.InvariantCulture), cPlace >= 0 && cPlace < r.Count ? r[cPlace] : ""));
        }
        return rows;
    }

    private void ApplyTreasureGuide2008()
    {
        string path = Path.Combine(_gameFolder, "research-070", "treasure-guide-2008", TreasureGuideFile);
        if (!File.Exists(path))
        {
            _notes.Add("treasure guide 2008: " + path + " missing; no treasure hunting data");
            return;
        }
        var notes = new List<string>();
        var conflicts = new List<string>();

        // ---- 1. art treasures: the finding_conch treasure entries (sections 101+)
        List<DiscoveryOut> conchTreasures = _discoveries.Where(d => d.Category == "conch" && d.Id >= 2_000_101).OrderBy(d => d.Id).ToList();
        var byNorm = conchTreasures.GroupBy(d => Norm(d.Name)).ToDictionary(g => g.Key, g => g.First());
        var treasures = new Dictionary<string, TreasureOut>(StringComparer.Ordinal);
        foreach (GuideArtRow row in ReadGuideArt(path))
        {
            string n = Norm(row.Name);
            string? key = TreasureGuideAliases.TryGetValue(n, out var alias) ? alias.Key : byNorm.GetValueOrDefault(n)?.Key;
            if (key == null)
            {
                notes.Add($"'{row.Name}' (line {row.Line}): no 0.70 treasure of that name");
                continue;
            }
            int rep = row.Rep, money = row.Money;
            string fix = "";
            // most rows pay Money = 20 x Rep; a row far off that is a typo of one of the two numbers
            if (money * 2 < rep * 20 && money * 10 > rep) { fix = $"; Money {money:N0} read as {rep * 20:N0} (20 x Rep, typo) [estimate]"; money = rep * 20; }
            else if (key != "IDName00000883" && money != rep * 20 && Math.Abs(money - rep * 20) <= rep * 20 / 50 && money % 20 == 0) { fix = $"; Rep {rep:N0} read as {money / 20:N0} (Money / 20, typo) [estimate]"; rep = money / 20; }
            bool consistent = money == rep * 20 || row.Level == 4;
            if (treasures.TryGetValue(key, out TreasureOut? had))
            {
                bool hadConsistent = had.Silver == had.Reputation * 20 || had.Level == 4;
                if (hadConsistent || !consistent)
                {
                    conflicts.Add($"{NameOf(key)}: '{row.Name}' (line {row.Line}) {row.Rep:N0} / {row.Money:N0} not used, '{had.GuideName}' {had.Reputation:N0} / {had.Silver:N0} kept");
                    if (had.Level == 0 && row.Level is int lv) had.Level = lv;
                    continue;
                }
                conflicts.Add($"{NameOf(key)}: '{had.GuideName}' {had.Reputation:N0} / {had.Silver:N0} replaced by '{row.Name}' (line {row.Line}) {rep:N0} / {money:N0}");
            }
            DiscoveryOut? d = conchTreasures.FirstOrDefault(x => x.Key == key);
            int level = row.Level ?? had?.Level ?? 0;
            treasures[key] = new TreasureOut
            {
                Key = key, Name = NameOf(key), GuideName = row.Name, Level = level, Reputation = rep, Silver = money, Discovery = d?.Id ?? 0,
                Source = $"{GuideCite(row.Line)}: '{row.Name}' Rep {row.Rep:N0}, Money {row.Money:N0}"
                    + (row.Level is int l ? $", level {l}" : "") + (row.Place.Length > 0 ? $", place '{row.Place}'" : "")
                    + (alias.Key == key && alias.Note != null ? $"; {alias.Note}" : "") + fix,
            };
            _treasurePlaces[key] = row.Place;
        }
        foreach (TreasureOut t in treasures.Values.Where(t => t.Level == 0))
        {
            // the "Unknown" table: Sphinx (= the Expedition of Alexander's values), Silk Shawl and Silver Brooch (Tasks.ini groups
            // the Silver Brooch with the Jadeite Treasure Chest, Gem Ring and Gem Hairpin of level 3)
            t.Level = 3;
            t.Source += "; level 3 by its values (the guide's 'Unknown' table) [estimate]";
        }
        // catalogue treasures the guide does not list: the level-2 median, or the uniform level-4 value for the grade-10 entries
        var l2 = treasures.Values.Where(t => t.Level == 2).Select(t => t.Reputation).OrderBy(v => v).ToList();
        foreach (DiscoveryOut d in conchTreasures.Where(d => !treasures.ContainsKey(d.Key)))
        {
            bool four = d.Grade >= 10;
            int rep = four ? 10_240 : l2.Count > 0 ? l2[l2.Count / 2] : 6_560;
            treasures[d.Key] = new TreasureOut
            {
                Key = d.Key, Name = d.Name, GuideName = "", Level = four ? 4 : 2, Reputation = rep, Silver = four ? 5_000_000 : rep * 20, Discovery = d.Id,
                Source = four ? $"not in the guide: finding_conch grade {d.Grade} like the guide's level-4 treasures; their uniform Rep 10,240 / Money 5,000,000 [estimate]"
                              : "not in the guide: level 2 and the median level-2 Rep, Money = 20 x Rep [estimate]",
            };
        }

        if (treasures.TryGetValue("IDName00000908", out var teapot))
        {
            teapot.Silver = 209200;
            teapot.Reputation = 10460;
            teapot.Source = "52PK, exploration/treasure-appraisals.csv #2000153 [regional]";
        }

        // ---- 2. weapon and equipment treasures: stats where ours were estimated, registration of the missing articles
        foreach (TreasureGear gear in TreasureGears)
        {
            if (gear.Key == null)
            {
                notes.Add($"'{gear.GuideName}' (line {gear.Line}, level {gear.Level}): {gear.Note}");
                continue;
            }
            if (!ApplyTreasureGear(gear, notes, conflicts)) continue;
            treasures[gear.Key] = new TreasureOut
            {
                Key = gear.Key, Name = NameOf(gear.Key), GuideName = gear.GuideName, Level = gear.Level, Kind = "equipment",
                Source = $"{GuideCite(gear.Line)}: '{gear.GuideName}: {gear.Text}', level {gear.Level}" + (gear.Note.Length > 0 ? $"; {gear.Note}" : ""),
            };
            _treasurePlaces[gear.Key] = gear.Place;
            _treasureGuards[gear.Key] = gear.Guards;
        }

        // ---- 3. pieces and maps
        int[] materialOf = { 0, 1, 2, 3 };
        for (int i = 0; i < TreasureMapItems.Length; i++)
        {
            string key = TreasureMapItems[i];
            EnsureItem(key, 142035, 1000, "Task", 13, i + 1, $"0.70 namelist {key} 'Treasure Map' [high: name]; level {i + 1} map put together from pieces ({GuideCite(28)}); photo 142035 of the open-sea treasure map, price [estimate]");
            if (_itemProps.TryGetValue(key, out Dictionary<string, object>? props)) props["Level"] = i + 1;
        }
        foreach (string piece in TreasurePieceItems)
            if (_goodsSources.ContainsKey(piece) && !_goodsSources[piece].Contains(TreasureGuideTag, StringComparison.Ordinal))
                _goodsSources[piece] += $" | treasure map piece, one of the four types put together by the Barcelona Treasure Hunter ({GuideCite(21)})";

        // ---- 4. NPCs: the Treasure Hunter and the map authenticators
        var authenticators = new List<int>();
        int hunter = TreasureNpc(1016001, "IDName00000637", null, "treasure-hunter",
            "Bring me pieces of one kind of treasure map, at least six of them, and I will put them together. The more pieces, the better the map, and the dearer my work.",
            OptTreasureHunter, "Put together treasure map pieces", $"{GuideCite(23)}: 'Go to Barcelona treasure hunter NPC, he will put together these map pieces'");
        foreach ((int scene, string key, (float X, float Z)? at, int line, string extra) in new (int, string, (float, float)?, int, string)[]
        {
            (1012004, "IDName00005333", (22.9f, -24.9f), 72, "position: 0.70 Seville tavern map2 mark (22.9, -24.9) [high]; the tavern is a stand-in scene on the Genoa Tavern room (SceneStandIns) [our addition]"),
            (1001001, "IDName00005224", (-26.82f, 98.90f), 73, "position: 0.70 Oslo map mark (-26.82, 98.90), the guide's (-27.7, 98.8) [high]"),
            (1041004, "IDName00005493", (-40.3f, -0.7f), 74, "position: 0.70 Cape Town tavern map2 mark (-40.3, -0.7) [high]; the tavern is a stand-in scene on the Crete Tavern room (SceneStandIns) [our addition]"),
            (1058004, "IDName00005581", (28.5f, 0.0f), 75, "position: 0.70 Beijing tavern map2 mark (28.5, 0.0) [high]"),
            (1024004, "IDName00005389", (24.12f, -2.65f), 71, "the guide's 'Palma (Athens tavern)' read as Pamafes of the 0.70 Athens tavern map2 [low]; position: map2/1024004.ini (24.12, -2.65) [high]; BBO live survey 2026-12-15 found Pamafes in the Athens Tavern with 'Authenticate treasure map'"),
        })
        {
            int id = TreasureNpc(scene, key, at, "treasure-map-authenticator",
                "Treasure maps are my trade. For 200,000 silver I will tell you exactly where yours leads.",
                OptTreasureAuthenticate, "Authenticate a treasure map (200,000)", $"{GuideCite(line)} (authenticates treasure maps, 200k each: line 80); {extra}");
            if (id != 0) authenticators.Add(id);
        }

        // ---- 5. dig spots and their guardians
        var spots = new List<TreasureSpotOut>();
        int nextSpot = 1;
        int nextMonster = _monsters.Max(m => m.Id) + 1;
        int guardians = 0;
        foreach (TreasureOut t in treasures.Values.OrderBy(t => t.Level).ThenBy(t => t.Key, StringComparer.Ordinal))
        {
            string place = _treasurePlaces.GetValueOrDefault(t.Key) ?? "";
            List<(SceneInfo Scene, float? X, float? Z, string How)> where = ResolveTreasurePlaces(place);
            if (where.Count == 0)
            {
                // no place given (or none this server has): one spot in a suburb or island picked by the treasure's name
                // the 0.70 spawn list decides the pool, not the BBO density copies: a scene they fill must not reshuffle every pick
                List<SceneInfo> pool = _scenes.Values.Where(s => s.Kind is "suburb" or "island" && _monsters.Any(m => m.Scene == s.Id && m.SummonedBy == null && !_bboSpawnCopies.Contains(m.Id))).OrderBy(s => s.Id).ToList();
                SceneInfo pick = pool[StableHash(t.Key) % pool.Count];
                where.Add((pick, null, null, (place.Length > 0 ? $"place '{place}' not a scene here; " : "no place in the guide; ") + "a suburb or island picked by name [estimate]"));
            }
            foreach ((SceneInfo scene, float? gx, float? gz, string how) in where)
            {
                Vector2 at = TreasureSpotAt(scene, t.Key, gx, gz);
                // The dig point must be open ground a player can walk to (a monster spawn picked by name could stand in a rock
                // or a wall; some guide places sit inside a building): the nearest such spot [server, 0.70 walk patch].
                string moved = "";
                if (MonsterSpot(scene.Id, at.X, at.Y, 1f) is { } open && (MathF.Abs(open.X - at.X) > 0.01f || MathF.Abs(open.Z - at.Y) > 0.01f))
                {
                    moved = $"; the point ({at.X:0.##}, {at.Y:0.##}) was off open walkable ground: moved {Vector2.Distance(at, new Vector2(open.X, open.Z)):0.0} m [server, 0.70 walk patch]";
                    at = new Vector2(open.X, open.Z);
                }
                bool town = scene.Kind is "city" or "dock" or "interior";
                string guards = _treasureGuards.GetValueOrDefault(t.Key) ?? "";
                bool noMonsters = place.Contains("Congo", StringComparison.OrdinalIgnoreCase) && t.Key == "EspRes000015";
                var spot = new TreasureSpotOut
                {
                    Id = nextSpot++, Treasure = t.Key, Scene = scene.Id, X = R2(at.X), Z = R2(at.Y),
                    Source = $"{t.Name}: {how}; scene {scene.Id} {scene.Name}" + (gx != null ? "" : "; point: a monster spawn of the scene, else near its spawn point [estimate]") + moved,
                };
                if (!town && !noMonsters && t.Level >= 2 || guards.Length > 0)
                {
                    List<MonsterOut> made = TreasureGuardians(scene, spot, t, guards, ref nextMonster);
                    spot.Guarded = made.Count > 0;
                    spot.Guardians = made.Select(m => m.Id).ToList();
                    guardians += made.Count;
                    if (made.Count > 0) spot.Source += $"; guarded by {string.Join(", ", made.GroupBy(m => m.Name).Select(g => g.Count() + " " + g.Key))} ({GuideCite(67)}; which and how many [estimate])";
                }
                else if (noMonsters) spot.Source += $"; not guarded ({GuideCite(212)}: 'no monster spawn')";
                else if (town) spot.Source += $"; in a town: not guarded ({GuideCite(67)})";
                spots.Add(spot);
                t.Spots.Add(spot.Id);
            }
        }

        // ---- 6. the flashing places on the high sea: the old treasure spots of the conch catalogue give pieces
        var pieceSpots = new List<PieceSpotOut>();
        foreach (DiscoveryOut d in conchTreasures.Where(d => d.Scene != 0))
        {
            pieceSpots.Add(new PieceSpotOut { Id = pieceSpots.Count + 1, Scene = d.Scene, X = d.X, Z = d.Z,
                Source = $"flashing place on the high sea that gives treasure map pieces ({GuideCite(11)}: 'not findings, but there are not many'); position: the former sea spot of {d.Name} [low]" });
            d.Scene = 0;
            d.X = 0;
            d.Z = 0;
            d.Source += $"; a treasure: dug up with a treasure map, no sea spot ({TreasureGuideTag})";
        }

        Directory.CreateDirectory(_output);
        Json.Write(Path.Combine(_output, "treasures.json"), new
        {
            Header = Header("data/game/research-070/treasure-guide-2008/" + TreasureGuideFile + " (IGG English forum, EmptySun 2008-02-17, data by thalia) [medium]",
                "resource/ini/window/finding_conch.ini [101-187] (the treasures), namelist (pieces, maps, NPC names), map/map2 marks (NPC positions)"),
            Rules = new
            {
                PieceItems = TreasurePieceItems,
                PieceNames = TreasurePieceItems.Select(NameOf).ToList(),
                MapItems = TreasureMapItems,
                MapMaterials = materialOf,
                MinPieces = 6,
                MaxPieces = 60,
                LevelThresholds = new[] { 6, 12, 24, 50 },
                CostPerPieceSquared = 1500,
                UpgradeChanceBase = 26,
                UpgradeChancePerPiece = 23,
                UpgradeChanceMax = 95,
                AuthenticateCost = 200_000,
                ExploreSp = 20,
                DigRadius = 3f,
                HintRadius = 25f,
                TreasureLevelPercents = new[] { 50, 30, 15, 5 },
                WantedTreasurePercent = 100, // [OpenVCO] owner 2026-12-29 (ClientSession.QuestFinds)
                // BBO live, checkpoint 20261229T0550Z (bbo-live/bbo_land_map_pieces_1229.csv): 20 finds in 2,795 parcels below level 60
                // (0.7 %; ours stays 1 %), 17 in 385 from level 60 on (4.4 %, 2.8-7.0), always 4 pieces of one kind
                LandPieceDropPercent = 1.0,
                LandPieceHighLevel = 60,
                LandPieceHighPercent = 4.4,
                LandPieceAmount = 4,
                // owner 2026-12-30: the Pyramid's mummies gave 8 finds in 357 parcels (2.2 %); the three strong ones of the Cretan
                // Labyrinth are of level 60 and up in BBO, so they have the chance of that band
                LandPieceKinds = new[]
                {
                    new { Names = new[] { "Bewitched Mummy", "Giant Arm Mummy", "Dry Mummy", "Stinky Mummy" }, Percent = 2.0 },
                    new { Names = new[] { "Black Spider", "Skeletal Knight", "Minotaur" }, Percent = 4.4 },
                },
                // every land monster: the VCO Almanac 1.09 (2008) Gegner.data lists Map Pieces for the level 1 Crab, Turtle, Hares,
                // Red Fox and Hedgehog (ours level 0-1); the earlier floor 5 was an [estimate] (crossref_drops.csv)
                LandPieceMinLevel = 0,
                SeaPieceDropPercent = 3.0,
                Drifters = new[]
                {
                    new
                    {
                        Name = "IDName00000324", Model = 4000198, OceanModel = 4000276, Hull = 120, PerScene = 3, PerMap = 16, PieceChancePercent = 40, PiecesMin = 1, PiecesMax = 1,
                        TelescopeChancePercent = 5, TelescopeMaxLevel = 2,
                        RespawnSeconds = 1200, RespawnMaxSeconds = 2400,
                        Source = $"0.70 namelist IDName00000324 'Drifters' [high: name]; a source of pieces ({GuideCite(13)}; RU forum t95 2007-04-04; FR wikibook 2009-02-11); "
                            + "telescopes 'can be recovered from drifters' (0.70 ebooktask.ini EB030210); 5% for a level 1-2 telescope, independent of pieces [estimate]; "
                            + "model: the 0.70 cargo wreck object 4000198 offshore and its world-map twin 4000276 (preloaded by 1000001/1000003) [high: 0.70 files; their use for drifters: estimate]; "
                            + "3 per offshore scene, 16 per world map along the sea lanes, hull, 40 % for one piece, 20-40 min return [estimate]",
                    },
                    new
                    {
                        Name = "IDName00000325", Model = 4000198, OceanModel = 4000276, Hull = 300, PerScene = 1, PerMap = 5, PieceChancePercent = 100, PiecesMin = 1, PiecesMax = 3,
                        TelescopeChancePercent = 10, TelescopeMaxLevel = 9,
                        RespawnSeconds = 2400, RespawnMaxSeconds = 4800,
                        Source = $"0.70 namelist IDName00000325 'Wreckage Drifters' [high: name]; {GuideCite(13)}: 'Drifters, especially Wreckage Drifters have TONS (Recommended)'; "
                            + "0.70 ebooktask.ini EB030210: salvage can recover telescopes; 10% for a level 1-9 telescope, independent of pieces [estimate]; "
                            + "model as Drifters (0.70 objects 4000198 / 4000276); 1 per offshore scene, 5 per world map along the sea lanes, hull, 1-3 pieces, 40-80 min return [estimate]",
                    },
                },
                PieceSpotHours = 24,
                HunterOption = OptTreasureHunter,
                AuthenticateOption = OptTreasureAuthenticate,
                Source = $"{GuideCite(28)}-32 (6 pieces level 1, 12+ may give level 2 (low chance, 15 recommended), 24+ level 3, 50+ level 4, 60 at most; "
                    + "costs 54k/216k/864k/3,750k/5,400k = 1,500 x pieces^2 [derived]); 200k to authenticate a level 2+ map (line 80); Explore 20 SP (line 66); hints 'something is strange in the <direction>' (close), 'Right location, try again' (right place, too far from the cross), 'Seems to be nothing here' (wrong place) (lines 51-54); "
                    + "the upgrade chance (26 % at the threshold, +23 % a piece scaled by 12 / threshold, at most 95 %: 15 pieces give a level 2 map 95 % of the time as the "
                    + "RU forum (2007-04-04) and FR wikibook (2009-02-11) say), the dig and hint radii, the treasure level a map gives "
                    + "(its own level 50 %, one lower 30 %, two lower 15 %, three lower 5 %; guide line 68: a level-3 map may give level 1 or 2), "
                    + "the piece drop chances (every land monster 1 %, into the spoils window (level floor 0: VCO Almanac 1.09 (2008) Gegner.data lists Map Pieces down to the level 1 Crab [medium]); sunk or boarded NPC ships 3 %; the drifters' yields; "
                    + "guide lines 7-15 give no rates, RU forum 2007-08 'very rare' on land) and the sea places' "
                    + "24 h rest are [estimate]; the material order Metal Board, Slate, Old scroll, Parchment = draw.ini TreasureMap_0..3 [low]",
            },
            Npcs = new { Hunter = hunter, Authenticators = authenticators },
            Treasures = treasures.Values.OrderBy(t => t.Level).ThenBy(t => t.Key, StringComparer.Ordinal),
            Spots = spots,
            PieceSpots = pieceSpots,
            Notes = notes,
            Conflicts = conflicts,
        });
        _notes.Add($"treasure guide 2008: {treasures.Count} treasures ({treasures.Values.Count(t => t.Kind == "art")} art, {treasures.Values.Count(t => t.Kind == "equipment")} equipment), "
            + $"{spots.Count} dig spots ({spots.Count(s => s.Guarded)} guarded, {guardians} guardians), {pieceSpots.Count} sea piece places, {authenticators.Count} map authenticators, "
            + $"{conflicts.Count} conflicts, {notes.Count} notes (treasures.json)");
    }

    private readonly Dictionary<string, string> _treasurePlaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _treasureGuards = new(StringComparer.Ordinal);

    /// <summary>Applies a weapon/equipment row: registers a missing article, the guide's stats replace estimates; a sourced
    /// value that differs is kept and listed as a conflict. False when the article cannot be used.</summary>
    private bool ApplyTreasureGear(TreasureGear gear, List<string> notes, List<string> conflicts)
    {
        string key = gear.Key!;
        string cite = GuideCite(gear.Line);
        if (!_itemProps.ContainsKey(key) && !HandHasProps(key))
        {
            if (gear.Skill != null && gear.Attack != null)
            {
                // a weapon: model, slot and durability of a registered weapon of the same skill and level
                Dictionary<string, object>? like = _itemProps.Values.Where(p => p.GetValueOrDefault("NeedSkill") as string == gear.Skill && p.ContainsKey("WearModel"))
                    .OrderBy(p => Math.Abs(Convert.ToInt32(p.GetValueOrDefault("NeedSkillLevel") ?? 0, CultureInfo.InvariantCulture) - gear.Need!.Value)).FirstOrDefault();
                if (like == null) { notes.Add($"'{gear.GuideName}': no {gear.Skill} weapon to copy the model from"); return false; }
                EnsureItem(key, PhotoOfItem(key) is > 0 and int photo ? photo : 191405, 900_000, like["GoodsType"] as string ?? "", 10, TierOfSkill(gear.Need!.Value),
                    $"0.70 namelist {key} '{NameOf(key)}' [high: name]; treasure weapon ({cite}); model, slot, weight, durability of a registered {gear.Skill} weapon near level {gear.Need} [estimate]; photo, price [estimate]",
                    Convert.ToInt32(like["Kind"], CultureInfo.InvariantCulture));
                foreach (string copy in new[] { "Weight", "WearProp", "WearModel", "WearModelF", "DFG", "DFGMax" })
                    if (like.TryGetValue(copy, out object? v)) _itemProps[key][copy] = v;
            }
            else
            {
                EnsureItem(key, PhotoOfItem(key) is > 0 and int photo ? photo : 140803, 1000, "Task", 13, gear.Level,
                    $"0.70 namelist {key} '{NameOf(key)}' [high: name]; treasure ({cite}: '{gear.Text}'); its effect is not modelled; photo, price [estimate]");
            }
        }
        if (!_itemProps.TryGetValue(key, out Dictionary<string, object>? props)) { notes.Add($"'{gear.GuideName}': {key} is hand-made data, left as it is"); return true; }
        string source = _goodsSources.GetValueOrDefault(key) ?? "";
        var applied = new List<string>();
        void Set(string prop, int? value, string label)
        {
            if (value is not int v) return;
            int? old = props.TryGetValue(prop, out object? o) ? Convert.ToInt32(o is System.Text.Json.JsonElement je ? je.GetInt32() : o, CultureInfo.InvariantCulture) : null;
            if (old == v) { applied.Add($"{label} {v} confirmed"); return; }
            // our value is sourced when its part of the source names it without an estimate tag
            bool sourced = old != null && Regex.IsMatch(source, $@"{label}[^;|]*\b{old}\b[^;|]*\[(?:high|medium)\]", RegexOptions.IgnoreCase)
                && !Regex.IsMatch(source, $@"{label}[^;|]*\b{old}\b[^;|]*\[estimate\]", RegexOptions.IgnoreCase);
            if (sourced) { conflicts.Add($"{NameOf(key)} {label}: ours {old} (sourced) kept, guide {v} ({cite})"); return; }
            props[prop] = v;
            applied.Add(old == null ? $"{label} {v}" : $"{label} {v} (was {old} [estimate])");
        }
        Set("NeedSkillLevel", gear.Need, "skill");
        if (gear.Skill != null && gear.Need != null && props.ContainsKey("NeedSkill")) props["NeedSkill"] = gear.Skill;
        Set("AddAT", gear.Attack, "Attack");
        Set("AddHitRatio", gear.Hit, "Hit");
        Set("AddMaxHP", gear.Hp, "HP");
        Set("AddDF", gear.Defence, "Defence");
        Set("AddDodgeRatio", gear.Dodge, "Dodge");
        if (gear.Need is int need && props.ContainsKey("Level")) props["Level"] = TierOfSkill(need);
        _goodsSources[key] = source + (source.Length > 0 ? " | " : "") + $"treasure (level {gear.Level} treasure map, {cite}: '{gear.GuideName}: {gear.Text}')"
            + (applied.Count > 0 ? ": " + string.Join(", ", applied) : "") + (gear.Note.Length > 0 ? $"; {gear.Note}" : "");
        return true;
    }

    /// <summary>An NPC of the treasure trade at a 0.70 map mark of its scene, an explicit point, else beside the tavern keeper.</summary>
    private int TreasureNpc(int sceneId, string key, (float X, float Z)? at, string role, string greeting, int option, string optionText, string source)
    {
        if (!_scenes.TryGetValue(sceneId, out SceneInfo? scene)) { _notes.Add($"treasure guide 2008: scene {sceneId} missing for {key}"); return 0; }
        string name = _client.Name(key) ?? key;
        NpcOut? existing = _npcs.FirstOrDefault(n => n.Scene == sceneId && n.Name == name);
        if (existing != null)
        {
            if ((existing.Extra ??= new()).All(e => e.Option != option)) existing.Extra.Add(new ExtraOptionOut { Option = option, Text = optionText });
            return existing.Id;
        }
        Mark? mark = scene.Marks.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));
        Vector3 spot;
        string where;
        if (mark != null) { spot = scene.Ground(mark.X, mark.Z, mark.Y); where = $"position: map mark {key} [high]"; }
        else if (at is { } p) { spot = scene.Ground(p.X, p.Z, scene.SpawnY); where = ""; }
        else
        {
            var keeper = AllNpcs().Where(n => n.Scene == sceneId && n.Name == "Tavern Keeper").OrderBy(n => n.Id).FirstOrDefault();
            spot = keeper.Id != 0 ? scene.Ground(keeper.X + 5f, keeper.Z + 5f, keeper.Y) : FreeSpot(scene, StableHash(key));
            where = keeper.Id != 0 ? $"position: 7 m beside the tavern keeper {keeper.Id} [estimate]" : "position near the scene spawn [low]";
        }
        int id = _next070Npc++;
        _npcs.Add(new NpcOut
        {
            Id = id, Scene = sceneId, Model = Npc070Models[id % Npc070Models.Length], Name = name, X = R2(spot.X), Y = R2(spot.Y), Z = R2(spot.Z),
            Greeting = greeting, Role = role,
            Options = new List<OptionOut> { new() { Action = "Bye", Text = "Goodbye" } },
            Extra = new List<ExtraOptionOut> { new() { Option = option, Text = optionText } },
            Source = $"{source}; name: namelist {key} [high]" + (where.Length > 0 ? "; " + where : "") + "; model [low]",
        });
        return id;
    }

    private static readonly Dictionary<string, string> TreasurePlaceAliases = new(StringComparer.Ordinal)
    {
        ["libson"] = "lisbon", ["athen"] = "athens", ["alexandria"] = "alexander", ["zhingu"] = "zhigu", ["capetown"] = "cape town",
    };

    /// <summary>The guide's place cell ("Seville suburb, Quanzhou", "Lisbon, Oslo, Hamburg suburb", "Seoul (169.0 157.9)")
    /// as scenes of this server: "suburb(s)" the suburb, "dock(s)/port/beach" the port, "city/town" the city, a bare name the
    /// suburb, else the city, else the port; caves, dungeons and the pyramid their instance.</summary>
    private List<(SceneInfo Scene, float? X, float? Z, string How)> ResolveTreasurePlaces(string place)
    {
        var found = new List<(SceneInfo, float?, float?, string)>();
        if (place.Trim().Length == 0) return found;
        foreach (string raw in Regex.Split(place, @",|\bor\b|/|&|•"))
        {
            string part = raw.Trim();
            if (part.Length == 0) continue;
            float? x = null, z = null;
            if (Regex.Match(part, @"\((-?\d+(?:\.\d+)?)[ ,]+(-?\d+(?:\.\d+)?)\)") is { Success: true } xy)
            {
                x = float.Parse(xy.Groups[1].Value, CultureInfo.InvariantCulture);
                z = float.Parse(xy.Groups[2].Value, CultureInfo.InvariantCulture);
                part = part[..xy.Index].Trim();
            }
            string n = Norm(part);
            int? special = n switch
            {
                _ when n.Contains("church") => 1024006,
                _ when n.Contains("pyramid top") => 1032022,
                _ when n.Contains("pyramid") => 1032021,
                _ when n.Contains("goree") => 1038020,
                _ when n.Contains("sicily") && n.Contains("cave") => 1508008,
                _ when n.Contains("madagascar") && n.Contains("cave") => 1503018,
                _ when n.Contains("labyrinth") => 1505006,
                _ when n.Contains("congo") => 1040999,
                _ when n.Contains("ulleung") => 1060001,
                _ when n.Contains("thassos") => 1502001,
                _ when n.Contains("madagascar") => 1503001,
                _ => null,
            };
            SceneInfo? scene = special is int s && _scenes.TryGetValue(s, out SceneInfo? sp) ? sp : null;
            if (scene == null)
            {
                string kind = Regex.IsMatch(n, @"\bsuburbs?\b") ? "suburb" : Regex.IsMatch(n, @"\b(docks?|port|beach)\b") ? "dock" : Regex.IsMatch(n, @"\b(city|town)\b") ? "city" : "";
                string city = Regex.Replace(n, @"\b(suburbs?|docks?|port|beach|city|town|and)\b", "").Trim();
                city = TreasurePlaceAliases.GetValueOrDefault(city, city);
                List<SceneInfo> group = _scenes.Values.Where(sc => Norm(sc.Place) == city && sc.Kind is "suburb" or "city" or "dock" or "island").OrderBy(sc => sc.Id).ToList();
                scene = (kind.Length > 0 ? group.FirstOrDefault(sc => sc.Kind == kind) : null)
                    ?? group.FirstOrDefault(sc => sc.Kind == "suburb") ?? group.FirstOrDefault(sc => sc.Kind == "city") ?? group.FirstOrDefault(sc => sc.Kind == "dock")
                    ?? group.FirstOrDefault();
            }
            if (scene == null) continue;
            if (found.Any(f => f.Item1.Id == scene.Id)) continue;
            found.Add((scene, x, z, $"guide place '{part}'" + (x != null ? $" at ({x}, {z}) [medium]" : "")));
        }
        return found;
    }

    /// <summary>
    /// Dig points of guide places in a scene with no monster to take one from: the Guardian Suits of "Istanbul docks" keep
    /// the points they had on the canal walk east of the pier (from the crab spawns there, 7b5d8bb) now that Istanbul Port
    /// has no monsters (MonsterFreeScenes), rather than a free point by the arrival.
    /// </summary>
    private static readonly Dictionary<(int Scene, string Treasure), Vector2> FixedDigPoints = new()
    {
        [(1026002, "IDName00000707")] = new Vector2(-19.45f, -2.23f),
        [(1026002, "IDName00000708")] = new Vector2(-19.83f, -0.62f),
    };

    /// <summary>The dig point: the guide's coordinates, else a land monster spawn of the scene (walkable ground) picked by the
    /// treasure's name, else a free point near the scene spawn.</summary>
    private Vector2 TreasureSpotAt(SceneInfo scene, string treasure, float? x, float? z)
    {
        if (x is float gx && z is float gz) return new Vector2(gx, gz);
        if (FixedDigPoints.TryGetValue((scene.Id, treasure), out Vector2 fixedPoint)) return fixedPoint;
        // a spawn of the 0.70 list (where BBO re-placed it), not one of the BBO density copies, so their number does not move the spot
        List<MonsterOut> spawns = _monsters.Where(m => m.Scene == scene.Id && m.SummonedBy == null && !_bboSpawnCopies.Contains(m.Id)).OrderBy(m => m.Id).ToList();
        if (spawns.Count == 0) spawns = _monsters.Where(m => m.Scene == scene.Id && m.SummonedBy == null).OrderBy(m => m.Id).ToList();
        if (spawns.Count > 0)
        {
            MonsterOut m = spawns[StableHash(treasure + scene.Id) % spawns.Count];
            return new Vector2(m.X, m.Z);
        }
        Vector3 free = FreeSpot(scene, StableHash(treasure + scene.Id));
        return new Vector2(free.X, free.Z);
    }

    /// <summary>Dormant guardians of a dig spot: three of the scene's strongest monster (or of the guide's named guardians), the
    /// last one an elite for level 3 and 4 treasures [estimate]. Woken by the first dig, they never return.</summary>
    private List<MonsterOut> TreasureGuardians(SceneInfo scene, TreasureSpotOut spot, TreasureOut treasure, string guards, ref int nextId)
    {
        var made = new List<MonsterOut>();
        List<MonsterOut> local = _monsters.Where(m => m.Scene == scene.Id && m.SummonedBy == null && m.Boss == null).ToList();
        if (local.Count == 0) return made;
        var templates = new List<MonsterOut>();
        foreach (string word in guards.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (local.Where(m => m.Name.Contains(word, StringComparison.OrdinalIgnoreCase)).OrderByDescending(m => m.Level).ThenBy(m => m.Id).FirstOrDefault() is { } named)
                templates.Add(named);
        if (templates.Count == 0) templates.Add(local.OrderByDescending(m => m.Level).ThenBy(m => m.Tier).ThenBy(m => m.Id).First());
        const int count = 3;
        for (int i = 0; i < count; i++)
        {
            MonsterOut t = templates[Math.Min(i * templates.Count / count, templates.Count - 1)];
            bool elite = treasure.Level >= 3 && i == count - 1;
            float angle = i * MathF.PI * 2 / count;
            Vector3 at = scene.Ground(spot.X + 4f * MathF.Cos(angle), spot.Z + 4f * MathF.Sin(angle), t.Y);
            // On open ground the digger can reach, on his side of any wall, apart from the other guardians [server].
            float clearance = ClearanceOf(t.Model);
            bool Apart(float x, float z) => made.All(o => Sq(o.X - x) + Sq(o.Z - z) >= Sq(clearance + MonsterSpacing))
                && GroundOf(scene.Id)?.WalkDistance(spot.X, spot.Z, x, z, 30f) is float d && d <= 12f;
            if (MonsterSpot(scene.Id, at.X, at.Z, clearance, Apart, 20f) is { } open) at = new Vector3(open.X, open.Y, open.Z);
            var g = new MonsterOut
            {
                Id = nextId++, Scene = scene.Id, Model = t.Model, Name = t.Name, Level = t.Level, Hp = t.Hp, Tier = t.Tier, Attack = t.Attack, Defence = t.Defence,
                Hit = t.Hit, Dodge = t.Dodge, Aggressive = true, Flees = false, Gold = t.Gold, GoldMax = t.GoldMax, KillExp = t.KillExp, PoisonLevel = t.PoisonLevel,
                SummonedBy = "treasure:" + spot.Id, X = R2(at.X), Y = R2(at.Y + 0.05f), Z = R2(at.Z),
                Source = $"guardian of treasure spot {spot.Id} ({treasure.Name}; {GuideCite(67)}: 'when u start digging the treasure, they will pop up'); a copy of {t.Name} {t.Id}"
                    + (guards.Length > 0 ? $" (guide: guarded by {guards.Replace(",", ", ")})" : " (the scene's strongest) [estimate]"),
            };
            if (elite)
            {
                var (hp, attack, defence, hit, dodge, gold, goldMax) = Stats070(t.Level, 1, population070: false);
                g.Hp = Math.Max(g.Hp, hp); g.Attack = Math.Max(g.Attack, attack); g.Defence = Math.Max(g.Defence, defence); g.Hit = Math.Max(g.Hit, hit); g.Dodge = Math.Max(g.Dodge, dodge);
                g.Gold = Math.Max(g.Gold, gold); g.GoldMax = Math.Max(g.GoldMax ?? 0, goldMax); g.Tier = 1;
                g.Source += "; the leader: elite stats of its level [estimate]";
            }
            _monsters.Add(g);
            made.Add(g);
        }
        return made;
    }
}
