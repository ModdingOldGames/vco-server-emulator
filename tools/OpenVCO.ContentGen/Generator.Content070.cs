using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// 0.70-only world content (docs/instances-colonies-arenas.md, docs/content-sources.md "0.70 content"):
/// Hurricane Island (dock swamp + six instance floors) and the Mayan instance populations, the named NPCs of those places,
/// arena manager, colonial and construction ministers, and the 0.70 quest journal (Tasks.ini + NewTask.idres) turned into
/// runnable quests. Runs only for a 0.70 install (ebooktask.ini / NewTask.idres present).
/// </summary>
public sealed partial class Generator
{
    private const int First070NpcId = 28000;
    private int _next070Npc = First070NpcId;

    private bool Is070 => _client.Exists("ini/window/ebooktask.ini") && _client.Exists("UI/lang/china/mapped/NewTask.idres");

    // ---------------------------------------------------------------- populations

    /// <summary>One kind of monster on a floor: namelist key, model, level, count, rank (0 normal, 1 elite, 2 floor boss).</summary>
    private sealed record Spawn070(string Key, int Model, int Level, int Count, int Rank = 0, string? Loot = null);

    /// <summary>
    /// Who lives where. Names: 0.70 namelist IDNAME_FightNpc04xxx / FightNpc04xxx [high: the client names them]; the floor
    /// of each name block follows the CJ601020-025 order and the fan floor bosses (Rwan's amulet from the mine's
    /// Taskmaster Rowan, Lens's eye from the lizard cave's Lizard man Lens, Cliff Valley Guardian hearts on 3F, Dante on
    /// 4F) [medium]; the swamp crocodiles and the Tyrannosaurus are the ebook's "Hurricane Island" monsters [high]. Maya:
    /// ebooktask [EB040706] monster list and the fan floor bosses (Evil Mage 1F, Clan Leader 2F, Mayan King 3F) [high];
    /// the Pontifex in Grave City [medium]. Models: the 0.70 creature models whose icon shows the species (lizards, lions, vultures, raptors, horned dinosaurs, gorillas,
    /// hounds; Maya snakes, spiders, puma, mammoth = the elephant) [medium], the rest by size and id family [low]. Levels
    /// within the instance band (Hurricane 91-120 research sec1, Maya 120), counts and stats [server].
    /// </summary>
    private static readonly (int Scene, string Where, Spawn070[] Spawns)[] Populations070 =
    {
        (1601002, "Hurricane Island swamp", new Spawn070[]
        {
            new("IDNAME_FightNpc04001", 3324074, 86, 5), new("IDNAME_FightNpc04003", 3324074, 87, 5), new("IDNAME_FightNpc04004", 3324075, 89, 4),
            new("IDNAME_FightNpc04002", 3324075, 90, 1, 1), new("IDNAME_FightNpc04005", 3324099, 92, 1, 2, "hurricane-swamp"),
        }),
        (1601020, "Hurricane 1F mine cave", new Spawn070[]
        {
            new("IDNAME_FightNpc04006", 3324083, 91, 5), new("IDNAME_FightNpc04007", 3324084, 92, 4), new("IDNAME_FightNpc04008", 3324085, 92, 4),
            new("IDNAME_FightNpc04009", 3324086, 91, 5), new("IDNAME_FightNpc04012", 3324106, 91, 5),
            new("IDNAME_FightNpc04016", 3324016, 92, 5), new("IDNAME_FightNpc04015", 3324018, 93, 4), new("IDNAME_FightNpc04020", 3324015, 93, 4),
            new("IDNAME_FightNpc04019", 3324019, 94, 1, 1), new("IDNAME_FightNpc04021", 3324020, 95, 1, 2, "hurricane-1f"),
        }),
        (1601021, "Hurricane 2F lizard cave", new Spawn070[]
        {
            new("IDNAME_FightNpc04031", 3205155, 95, 5), new("IDNAME_FightNpc04032", 3205157, 96, 5), new("IDNAME_FightNpc04033", 3205158, 96, 4),
            new("IDNAME_FightNpc04034", 3324090, 97, 4), new("IDNAME_FightNpc04035", 3322401, 98, 4), new("IDNAME_FightNpc04036", 3205156, 99, 1, 1),
            new("IDNAME_FightNpc04039", 3324091, 100, 1, 2, "hurricane-2f"),
        }),
        (1601022, "Hurricane 3F Cliff valley", new Spawn070[]
        {
            new("IDNAME_FightNpc04051", 3324080, 100, 4), new("IDNAME_FightNpc04052", 3324081, 100, 4), new("IDNAME_FightNpc04058", 3324088, 101, 4),
            new("IDNAME_FightNpc04060", 3324094, 101, 4), new("IDNAME_FightNpc04062", 3324097, 102, 3), new("IDNAME_FightNpc04059", 3324089, 102, 2),
            new("IDNAME_FightNpc04073", 3324045, 102, 4), new("IDNAME_FightNpc04074", 3324046, 102, 3), new("IDNAME_FightNpc04075", 3324024, 103, 3),
            new("IDNAME_FightNpc04054", 3324067, 103, 6, 0, "hurricane-guardian"),
            new("IDNAME_FightNpc04053", 3324082, 104, 1, 1), new("IDNAME_FightNpc04071", 3205122, 104, 1, 1), new("IDNAME_FightNpc04072", 3324100, 105, 1, 1),
            new("IDNAME_FightNpc04070", 3324095, 105, 1, 1), new("IDNAME_FightNpc04076", 3324047, 105, 1, 2, "hurricane-3f"),
        }),
        (1601023, "Hurricane 4F Ancient grave", new Spawn070[]
        {
            new("IDNAME_FightNpc04077", 3324109, 105, 5), new("IDNAME_FightNpc04078", 3324144, 106, 4), new("IDNAME_FightNpc04079", 3324110, 106, 5),
            new("IDNAME_FightNpc04080", 3324116, 107, 4), new("IDNAME_FightNpc04083", 3324102, 107, 4), new("IDNAME_FightNpc04085", 3324109, 108, 1, 1),
            new("IDNAME_FightNpc04082", 3324029, 108, 1, 1), new("IDNAME_FightNpc04081", 3324110, 109, 1, 1),
            new("IDNAME_FightNpc04084", 3324048, 110, 1, 2, "hurricane-4f"),
        }),
        (1601024, "Hurricane 5F Giant Ship", new Spawn070[]
        {
            new("IDNAME_FightNpc04086", 3324102, 110, 6), new("IDNAME_FightNpc04089", 3324013, 112, 4), new("IDNAME_FightNpc04088", 3324027, 114, 1, 1),
            new("IDNAME_FightNpc04087", 3324117, 115, 1, 2, "hurricane-5f"),
        }),
        (1601025, "Hurricane 6F Secret Cave", new Spawn070[]
        {
            new("IDNAME_FightNpc04207", 3324012, 115, 4), new("IDNAME_FightNpc04208", 3324018, 115, 4), new("IDNAME_FightNpc04209", 3324016, 116, 4),
            new("IDNAME_FightNpc04210", 3324019, 116, 4), new("IDNAME_FightNpc04211", 3324015, 117, 4),
            new("IDNAME_FightNpc04202", 3324012, 118, 1, 1), new("IDNAME_FightNpc04203", 3324046, 118, 1, 1), new("IDNAME_FightNpc04204", 3324018, 118, 1, 1),
            new("IDNAME_FightNpc04205", 3324016, 118, 1, 1), new("IDNAME_FightNpc04206", 3324019, 118, 1, 1),
            new("IDNAME_FightNpc04201", 3324020, 120, 1, 2, "hurricane-6f"),
        }),
        (1602101, "Maya 1F Rain Forest Relic", new Spawn070[]
        {
            new("FightNpc04276", 3324228, 120, 4), new("FightNpc04277", 3324230, 120, 4), new("FightNpc04278", 3324229, 120, 4), new("FightNpc04279", 3324231, 121, 3),
            new("FightNpc04280", 3324232, 120, 4), new("FightNpc04281", 3324233, 121, 4), new("FightNpc04275", 3324233, 122, 1, 1),
            new("FightNpc04325", 3324289, 122, 1, 1, "maya-trainer"), new("FightNpc04274", 3324290, 123, 1, 2, "maya-1f"),
        }),
        (1602102, "Maya 2F Deep Forest", new Spawn070[]
        {
            new("FightNpc04270", 3324217, 121, 4), new("FightNpc04314", 3324218, 121, 4), new("FightNpc04329", 3324233, 121, 3), new("FightNpc04327", 3324080, 122, 3),
            new("FightNpc04328", 3324081, 122, 3), new("FightNpc04330", 3321501, 122, 2), new("FightNpc04331", 3324232, 121, 3), new("FightNpc04332", 3324232, 121, 3),
            new("FightNpc04288", 3324236, 123, 1, 1), new("FightNpc04333", 3324219, 124, 1, 2, "maya-2f"),
        }),
        (1602103, "Maya 3F Lost World", new Spawn070[]
        {
            new("FightNpc04271", 3324220, 122, 4), new("FightNpc04272", 3324221, 122, 4), new("FightNpc04316", 3324222, 122, 3), new("FightNpc04315", 3324223, 123, 3),
            new("FightNpc04317", 3324224, 123, 3), new("FightNpc04319", 3324225, 123, 3), new("FightNpc04320", 3324226, 124, 1, 1), new("FightNpc04318", 3324233, 124, 1, 1),
            new("FightNpc04273", 3324227, 125, 1, 2, "maya-3f"),
        }),
        (1602104, "Maya 4F Grave City", new Spawn070[]
        {
            new("FightNpc04321", 3324245, 123, 4), new("FightNpc04323", 3324246, 123, 4), new("FightNpc04324", 3324289, 124, 3), new("FightNpc04322", 3324290, 124, 3),
            new("FightNpc04335", 3324218, 124, 3), new("FightNpc04269", 3324236, 125, 1, 1), new("FightNpc04334", 3324237, 126, 1, 2, "maya-4f"),
        }),
    };

    /// <summary>Stats of a 0.70 instance monster [server]: anchored on the research's level-53 Minotaur (Atk 157, Def 44) and
    /// level-100 Guardian Beast boss (Atk 555, Def 777). HP: the land HP fit at these stats x the 0.70 factors fitted on the
    /// documented Hurricane / Mayan lines (LandHpFit.Family070: normal, elite, floor boss) for the 0.70 populations; the open-world
    /// land fit (LandHpFit.Land) for the other callers (quest targets) [estimate].</summary>
    private static (int Hp, int Attack, int Defence, int Hit, int Dodge, int Gold, int GoldMax) Stats070(int level, int rank, bool population070 = true)
    {
        int attack = 3 * level, defence = level * 85 / 100;
        if (rank == 1) { attack = attack * 13 / 10; defence = defence * 13 / 10; }
        if (rank == 2) { attack = attack * 17 / 10; defence = defence * 3; }
        int hp = population070 ? LandHpFit.Family070(attack, defence, rank) : LandHpFit.Land(level, attack, defence, rank);
        int gold = 40 * level * (rank switch { 1 => 3, 2 => 10, _ => 1 });
        // Dodge follows the research's level-80..100 land rows (dodge = level .. level + 16; Golum Knight / Guardian Beast 98):
        // level x 1.1 [estimate]. It was 20 + 2 level (260 at level 120), which held every level-120 player (hit 275-295) at the
        // 33 % hit floor (docs/instances-colonies-arenas.md "Balance check after the HP refit"). Hit stays 100 + 3 level [server].
        return (hp, attack, defence, 100 + 3 * level, level * 11 / 10, gold, gold * 5 / 4);
    }

    private void Build070Monsters()
    {
        int nextId = _monsters.Count == 0 ? FirstMonsterId : _monsters.Max(m => m.Id) + 1;
        int placed = 0;
        foreach ((int sceneId, string where, Spawn070[] spawns) in Populations070)
        {
            if (!_scenes.TryGetValue(sceneId, out SceneInfo? scene) || scene.Surface == null)
            {
                _notes.Add($"0.70 population {where} ({sceneId}) skipped: no scene or walk patch");
                continue;
            }
            // Floors are cleared, so the population replaces whatever the generic rules put there.
            _monsters.RemoveAll(m => m.Scene == sceneId);
            var spots = PlaceMonsters(scene, spawns.Select((s, i) => (s.Level, s.Rank == 2, s.Count, 7000 + i)).ToList());
            for (int i = 0; i < spawns.Length; i++)
            {
                Spawn070 spawn = spawns[i];
                string name = _client.Name(spawn.Key) ?? spawn.Key;
                var (hp, attack, defence, hit, dodge, gold, goldMax) = Stats070(spawn.Level, spawn.Rank);
                foreach (Vector3 at in spots[i])
                {
                    _monsters.Add(new MonsterOut
                    {
                        Id = nextId++, Scene = sceneId, Model = spawn.Model, Name = name, Level = spawn.Level,
                        Hp = hp, Tier = spawn.Rank, Attack = attack, Defence = defence, Hit = hit, Dodge = dodge, Aggressive = true, Flees = false,
                        Gold = gold, GoldMax = goldMax, Loot = spawn.Loot,
                        X = R2(at.X), Y = R2(at.Y + 0.05f), Z = R2(at.Z),
                        Source = $"0.70 {where}: namelist {spawn.Key} '{name}' [high: client name]; placed by the floor/name-block reading [medium]; model {spawn.Model} by size [low]; level {spawn.Level}, {(spawn.Rank == 2 ? "floor boss" : spawn.Rank == 1 ? "elite" : "count " + spawn.Count)}, stats [server]; {LandHpFit.Family070Note(spawn.Rank)}",
                    });
                    placed++;
                }
            }
        }
        _notes.Add($"0.70 instance populations: {placed} monsters");
        ApplyMayanRescue070();
    }

    /// <summary>
    /// Mayan 3F prisoner rescue (research secC #9 [high]: "killing each Executioner before he executes his Prisoner spawns up
    /// to 4 chests + 2 bonus bosses + Maya King"): the four executioners carry the marker Boss "maya-3f-executioner" (the
    /// server's rescue clock orders them clockwise), the Mayan Judge and the Sun Guard Leader become the two bonus bosses and
    /// the Mayan King waits dormant (SummonedBy "maya-3f-rescue") until the rescue is over. Which elites are the bonus bosses is [server].
    /// </summary>
    private void ApplyMayanRescue070()
    {
        const int floor = 1602103;
        foreach (MonsterOut monster in _monsters.Where(m => m.Scene == floor))
        {
            if (monster.Name == (_client.Name("FightNpc04273") ?? "Mayan King") || monster.Name == (_client.Name("FightNpc04318") ?? "Mayan Judge")
                     || monster.Name == (_client.Name("FightNpc04320") ?? "Sun Guard Leader"))
            {
                monster.SummonedBy = "maya-3f-rescue";
                if (monster.Name != (_client.Name("FightNpc04273") ?? "Mayan King")) monster.Loot ??= "maya-3f-bonus";
                monster.Source += "; rises when the prisoner rescue ends (research secC #9 [high]: 2 bonus bosses + Maya King; which elites [server])";
            }
        }
    }

    // ---------------------------------------------------------------- NPCs

    private static readonly int[] Npc070Models = { 3201013, 3201014, 3201017, 3201043, 3201046, 3201071, 3201022, 3201002 };

    /// <summary>Scene of a 0.70 scene key "CJsssppp" (CJ024001 = 1024001); 0 for the world map (CJ000001) or unknown.</summary>
    private int SceneOfKey(string key)
    {
        Match m = Regex.Match(key, @"^CJ(\d{6})$", RegexOptions.IgnoreCase);
        if (!m.Success) return 0;
        int scene = 1000000 + int.Parse(m.Groups[1].Value);
        return scene / 1000 == 1000 ? 0 : _scenes.ContainsKey(scene) ? scene : 0;
    }

    /// <summary>An NPC of the given name in a scene (hand-made, generated or created here), else a new one: at the scene map's
    /// mark for the key when the map has one (0.70 person marks), else on free ground near the spawn.</summary>
    private int Npc070(int sceneId, string? key, string name, string role, string source, string greeting = "", int[]? extra = null, string[]? extraText = null, bool quests = true)
    {
        // the instance quest givers stand beside their instance's portal (Generator.InstancePortals070, INST-01)
        var giverSpot = role == "daily" ? InstanceGiverSpot(name) : null;
        if (giverSpot is { } spot) sceneId = spot.Scene;
        if (!_scenes.TryGetValue(sceneId, out SceneInfo? scene)) return 0;
        string wanted = Norm(name);
        // the charts' "Tavern Boss" is the scene's Tavern Keeper (one NPC behind the counter, not two)
        var existing = AllNpcs().Where(n => n.Scene == sceneId && (Norm(n.Name) == wanted || wanted == "tavern boss" && Norm(n.Name) == "tavern keeper"))
            .OrderBy(n => n.Id).Select(n => n.Id).FirstOrDefault();
        if (existing != 0)
        {
            NpcOut? made = _npcs.FirstOrDefault(n => n.Id == existing);
            if (made != null && quests && made.Options.All(o => o.Action != "Quests")) made.Options.Insert(0, new OptionOut { Action = "Quests", Text = "Tasks" });
            if (made != null && extra != null)
                for (int i = 0; i < extra.Length; i++)
                    if ((made.Extra ??= new()).All(e => e.Option != extra[i])) made.Extra.Add(new ExtraOptionOut { Option = extra[i], Text = extraText![i] });
            return existing;
        }
        int id = _next070Npc++;
        Mark? mark = key == null ? null : scene.Marks.FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));
        Vector3 at = giverSpot is { } beside ? beside.At : mark != null ? scene.Ground(mark.X, mark.Z, mark.Y) : FreeSpot(scene, id);
        var npc = new NpcOut
        {
            Id = id, Scene = sceneId, Model = Npc070Models[id % Npc070Models.Length], Name = name, X = R2(at.X), Y = R2(at.Y), Z = R2(at.Z),
            Greeting = greeting.Length > 0 ? greeting : $"Greetings, captain. I am {name}.", Role = role,
            Source = source + (giverSpot is { } pinned ? "; position: " + pinned.Source : mark != null ? $"; position: map mark {key} [high]" : "; position near the scene spawn [low]") + "; model [low]",
        };
        if (quests) npc.Options.Add(new OptionOut { Action = "Quests", Text = "Tasks" });
        npc.Options.Add(new OptionOut { Action = "Bye", Text = "Goodbye" });
        if (extra != null)
            for (int i = 0; i < extra.Length; i++) (npc.Extra ??= new()).Add(new ExtraOptionOut { Option = extra[i], Text = extraText![i] });
        _npcs.Add(npc);
        return id;
    }

    // Option numbers of ClientSession.Content070 (server).
    private const int OptInstanceInfo = 600, OptArenaLand = 601, OptArenaSea = 602, OptArenaLeave = 603, OptArenaRanking = 604, OptInstanceReset = 605;
    private const int OptColonyVisit = 610, OptColonyStatus = 611, OptColonyLevel = 612, OptColonyStyle = 620;

    /// <summary>Colonial Ministers of the 0.70 namelist (NPC0ccnn: cc = the city's scene group) and Tortue's (NPC52112):
    /// IGG lists the minister in Oslo, Hamburg, London, Amsterdam, Bordeaux, Lisbon, Seville, Venice, Athens, Tripoli,
    /// Stockholm, Seoul, Edo, Beijing and Tortue [high].</summary>
    private static readonly string[] ColonialMinisterKeys =
        { "NPC00141", "NPC00340", "NPC00740", "NPC00828", "NPC01038", "NPC01145", "NPC01245", "NPC02233", "NPC02456", "NPC02638", "NPC03333", "NPC03535", "NPC05434", "NPC05630", "NPC05838", "NPC52112" };

    private int CityScene(int group)
    {
        foreach (int suffix in new[] { 1, 11, 2 })
            if (_scenes.TryGetValue(group * 1000 + suffix, out SceneInfo? s) && s.Kind is "city" or "dock") return s.Id;
        return 0;
    }

    private void AddPracticeFields070()
    {
        // Apply map2 positions after allocating guessed spots so unrelated NPCs keep theirs.
        void Place(NpcOut npc, Vector3 point, string key)
        {
            Vector3 at = _scenes[npc.Scene].Ground(point.X, point.Z);
            npc.X = R2(at.X);
            npc.Y = R2(at.Y);
            npc.Z = R2(at.Z);
            npc.Source = npc.Source.Split("; position")[0] + $"; position: map2/{npc.Scene}.ini {key} [high]; model [low]";
        }
        const string arena = "IDName00004989";
        foreach (var manager in _npcs.Where(n => n.Role == "arena"))
            if (ReadWorldChart(manager.Scene).TryGetValue(NameOf(arena), out Vector3 office))
                Place(manager, office, arena);

        const string key = "IDName00005001";
        if (!_scenes.ContainsKey(1602400)) return;
        string name = NameOf(key);
        foreach (var scene in _scenes.Values.Where(s => s.Kind == "dock").OrderBy(s => s.Id))
        {
            if (!ReadWorldChart(scene.Id).TryGetValue(name, out Vector3 door)) continue;
            int id = Npc070(scene.Id, key, name, "practice", "0.70 Practice Field Administrator [high]; uses the existing sea arena queue [server]",
                "Practise sea combat against another captain here without gaining notoriety. For land matches, visit the Arena Manager in Seville.",
                new[] { OptArenaSea, OptArenaLeave }, new[] { "Sea battle practice (PvP)", "Leave the arena queue" }, quests: false);
            if (_npcs.FirstOrDefault(n => n.Id == id) is { } admin) Place(admin, door, key);
        }
    }

    private void Build070Npcs()
    {
        const string hurricane = "0.70 namelist {0} '{1}' [high]; Hurricane Island texts (Tasks.ini [-86] Captain Migna, [-87] his sailor sells the swamp map, [-150] Hell Messenger's Trinket Map) and fandom 'Hurricane Island Instance' (Tom, the floor-3 quest NPC) [high]";
        Npc070(1601002, "npc51001", NameOf("npc51001"), "hurricane", string.Format(hurricane, "npc51001", NameOf("npc51001")),
            "My ship was wrecked by the storm. My sailors and I are trapped on this island.", new[] { OptInstanceInfo, OptInstanceReset }, new[] { "About the island", "Reset our party's instance" });
        Npc070(1601002, "npc51002", NameOf("npc51002"), "hurricane", string.Format(hurricane, "npc51002", NameOf("npc51002")),
            "Without a map nobody comes back from the marsh.");
        Npc070(1601002, "hdnpc020", NameOf("hdnpc020"), "hurricane", string.Format(hurricane, "hdnpc020", NameOf("hdnpc020")),
            "The dead keep their treasures deep inside this island.");
        Npc070(1601002, null, "Lance", "hurricane", "NewTask.idres [59-879] 'visit Lance' on Hurricane Island [high: name]", "You found me... after twenty years.");
        Npc070(1601022, "npc60104", NameOf("npc60104"), "hurricane", string.Format(hurricane, "npc60104", NameOf("npc60104")) + "; on floor 3 (Cliff valley) [medium]",
            "A Cliff Valley Guardian killed my brother.");
        // Maya: the fandom's random quest NPCs inside the instance; names [server].
        Npc070(1602101, null, "Mayan Priest", "maya", "fandom 'Mayan Instance' (quest NPCs inside: Evil Mage 1F, Evil Beast Trainer 1F) [high]; name [server]", "The Pontifex has been bewitched by the Magic Stone.");
        Npc070(1602102, null, "Mayan Villager", "maya", "fandom 'Mayan Instance' (quest NPC on 2F: the Clan Leader) [high]; name [server]", "Our clan leader prays to the Magic Stone.");
        Npc070(1602103, null, "Mayan Soldier", "maya", "fandom 'Mayan Instance' (quest NPC on 3F: the Mayan King) [high]; name [server]", "Our king builds his tomb while the enemy presses on.");
        // Keep the existing manager name and id for events and bots. The 0.70 chart calls him Arena Administrator.
        int sevilleCity = CityScene(1012);
        if (sevilleCity != 0 && _scenes.ContainsKey(1602401))
            Npc070(sevilleCity, "IDName00004989", "Arena Manager", "arena", "0.70 arena scenes 1602400/1602401 and Seville Arena Administrator [high]; name [server]",
                "Fight without fear: nobody dies in the arena.", new[] { OptArenaLand, OptArenaSea, OptArenaLeave, OptArenaRanking },
                new[] { "Land arena match", "Sea arena match", "Leave the arena queue", "Arena heroes" }, quests: false);
        foreach (string key in ColonialMinisterKeys)
        {
            string name = NameOf(key);
            if (name == key) continue;
            int group = key.StartsWith("NPC52", StringComparison.Ordinal) ? 0 : 1000 + int.Parse(key.Substring(4, 2));
            int scene = group != 0 ? CityScene(group) : MainOf("Tortue")?.Id ?? 0;
            if (scene == 0) { _notes.Add($"colonial minister {key}: no city scene"); continue; }
            Npc070(scene, key, name, "colony", $"0.70 namelist {key} '{name}' (city by the key's group digits) [medium]; IGG City-Building System: the minister gives quests 145-150 [high]",
                "The crown pays well for new colonies.", new[] { OptColonyVisit, OptColonyStatus, OptColonyStyle + 1, OptColonyStyle + 2, OptColonyStyle + 3, OptColonyStyle + 4 },
                new[] { "Go to our colony", "Our colony's development", "Found a Village colony", "Found an Industrial Town", "Found a Military Port", "Found a Pirate City" });
        }
        Build070NewWorld();
        foreach (SceneInfo colony in _scenes.Values.Where(s => s.Group is >= 1701 and <= 1704).OrderBy(s => s.Id))
            Npc070(colony.Id, null, "Construction Minister", "colony", "IGG 'Leveling Rules': guild members pay the levelling fund and materials to the Construction Minister [high]; one per colony scene [server]",
                "Every port starts as a ruined isle.", new[] { OptColonyStatus, OptColonyLevel }, new[] { "Development and requirements", "Level up the port" }, quests: false);
    }

    /// <summary>
    /// The executioners and prisoners of the Mayan 3F rescue (research secC #9 [high]; namelist IDName00006744 'Executioner',
    /// qiutu 'Prisoner'): four executioners on the walk patch north, east, south and west of the floor's centre (the rescue
    /// goes clockwise round them; 4 = the research's 4 chests [server]), a prisoner beside each. Created last so the ids of the
    /// other generated monsters and NPCs stay as they were.
    /// </summary>
    private void Add070RescuePrisoners()
    {
        const int floor = 1602103;
        if (!_scenes.TryGetValue(floor, out SceneInfo? scene) || scene.Surface == null) return;
        Vector3 centre = scene.Surface.Center();
        int nextId = _monsters.Max(m => m.Id) + 1;
        var (_, attack, defence, hit, dodge, gold, goldMax) = Stats070(124, 1);
        // Elite stats, normal-rank HP factor: the executioner is a timed target (90 s per prisoner, the first clock running
        // from the floor's arrival ~150 m away), like a wave add rather than a floor elite [estimate]; docs "Balance check".
        int hp = LandHpFit.Family070(attack, defence, 0);
        string executioner = _client.Name("IDName00006744") ?? "Executioner";
        foreach ((float dx, float dz) in new[] { (0f, 1f), (1f, 0f), (0f, -1f), (-1f, 0f) })
        {
            Vector3? at = null;
            for (float radius = 24f; radius >= 6f && at == null; radius -= 3f) at = scene.Surface.Snap(centre.X + dx * radius, centre.Z + dz * radius, 6f);
            Vector3 spot = at ?? centre;
            _monsters.Add(new MonsterOut
            {
                Id = nextId++, Scene = floor, Model = 3324223, Name = executioner, Level = 124, Hp = hp, Tier = 1, Attack = attack, Defence = defence, Hit = hit, Dodge = dodge,
                Aggressive = true, Flees = false, Gold = gold, GoldMax = goldMax, Boss = "maya-3f-executioner",
                X = R2(spot.X), Y = R2(spot.Y + 0.05f), Z = R2(spot.Z),
                Source = "Mayan 3F prisoner rescue executioner (research secC #9 [high]); name: namelist IDName00006744 [high]; at the floor centre's N/E/S/W on the walk patch, count 4 = the 4 chests, model [server]; " + LandHpFit.Family070Note(0) + " at elite stats (timed target)",
            });
        }
        foreach (MonsterOut guard in _monsters.Where(m => m.Scene == 1602103 && m.Boss == "maya-3f-executioner").OrderBy(m => m.Id))
        {
            int id = _next070Npc++;
            _npcs.Add(new NpcOut
            {
                Id = id, Scene = 1602103, Model = 3201002, Name = _client.Name("qiutu") ?? "Prisoner", X = R2(guard.X + 1.5f), Y = guard.Y, Z = R2(guard.Z),
                Greeting = "Save me before the axe falls!", Role = "maya-prisoner",
                Options = new List<OptionOut> { new() { Action = "Bye", Text = "Goodbye" } },
                Source = $"Mayan 3F prisoner rescue (research secC #9 [high]); name: namelist qiutu [high]; beside executioner {guard.Id} [server]; model [low]",
            });
        }
    }

    // ---------------------------------------------------------------- New World ports

    private static readonly string[] NewWorldPlaces = { "Seward", "Cruz", "Salinas", "Magellan Supply Station", "San Francisco", "San Diego" };

    /// <summary>
    /// The six 0.70 New World ports (group 1603; ebooktask [EB040601-606]: four supply stations and two cities): a Trader with
    /// the goods the fandom trade-goods list gives each of them [medium: wiki, later versions]; the stores whose stock was a
    /// copy of Athens' get the stock of the same store in a port of the same band with a fan list (Edo, Zhigu, Tortue) [low].
    /// </summary>
    private void Build070NewWorld()
    {
        int traders = 0, restocked = 0;
        foreach (string place in NewWorldPlaces)
        {
            SceneInfo? port = InPlace(place).FirstOrDefault(s => s.Group == 1603);
            if (port == null) continue;
            var goods = (_fandom?.Goods ?? new List<FanGood>()).Where(g => g.Cities.Any(c => Norm(c) == Norm(place)))
                .Select(g => (g.Name, Key: FindBale(g.Name)?.Key ?? KeyOf(g.Name))).ToList();
            List<string> keys = goods.Where(g => g.Key != null).Select(g => g.Key!).Distinct().ToList();
            _notes.Add($"0.70 New World {place}: {goods.Count} fan goods, {keys.Count} known");
            if (keys.Count > 0 && _npcs.All(n => !(n.Scene == port.Id && n.Name == "Trader")))
            {
                int id = _next070Npc++;
                Vector3 at = FreeSpot(port, id);
                _npcs.Add(new NpcOut
                {
                    Id = id, Scene = port.Id, Model = 3201022, Name = "Trader", X = R2(at.X), Y = R2(at.Y), Z = R2(at.Z),
                    Greeting = $"These are the goods {place} sells. Buy them low here and sell them high elsewhere.", Role = "Trader",
                    Options = new List<OptionOut> { new() { Action = "Trade", Text = "Buy trade goods" }, new() { Action = "Bye", Text = "Goodbye" } },
                    Shop = new SortedDictionary<int, List<string>> { [21] = keys },
                    ShopSources = new Dictionary<string, string> { ["Stock"] = $"fandom 'List of trade goods' cities column: {keys.Count} of {goods.Count} goods matched [medium]" },
                    Source = $"0.70 New World port {place} (ebooktask [EB0406xx]) [high]; the map has no Trader mark: position near the spawn [low]; model of the Oslo Trader [low]",
                });
                traders++;
            }
            foreach (NpcOut npc in _npcs.Where(n => n.Scene / 1000 == 1603 && PlaceOfScene(n.Scene) == place && n.ShopSources != null
                         && n.ShopSources.TryGetValue("Stock", out string? stock) && stock.StartsWith("fallback", StringComparison.Ordinal)).ToList())
            {
                NpcOut? model = new[] { "Edo", "Zhigu", "Tortue", "Beijing" }
                    .Select(p => _npcs.FirstOrDefault(n => n.Name == npc.Name && PlaceOfScene(n.Scene) == p && n.Shop != null
                        && n.ShopSources != null && n.ShopSources.TryGetValue("Stock", out string? s) && !s.StartsWith("fallback", StringComparison.Ordinal)))
                    .FirstOrDefault(n => n != null);
                if (model?.Shop == null) continue;
                npc.Shop = new SortedDictionary<int, List<string>>(model.Shop.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()));
                npc.ShopSources!["Stock"] = $"stock of the {model.Name} of {PlaceOfScene(model.Scene)} (same band, fan list) [low]";
                restocked++;
            }
        }
        _notes.Add($"0.70 New World: {traders} trader(s), {restocked} store(s) restocked");
    }

    // ---------------------------------------------------------------- loot

    /// <summary>Boss and quest drops: fandom 'Hurricane Island Instance' drop list (Rwan's Amulet, Lens' Eye, Inhumanity Ring,
    /// Pure Steel, Steel Plate, Blood/Windstorm/Huge Power/Blaze Stones, Dante's Treasure Chest from the 4F boss, Holy
    /// Judgment / Sea Spirit / Sea Witch Ore from the 5F boss) and 'Mayan Instance' (Rare Gold, Puma Whistle from the Evil
    /// Beast Trainer quest) [high: what drops where]; item keys from the 0.70 namelist [high]; chances and amounts [server].</summary>
    private void Build070Loot()
    {
        var tables = new (string Table, (string Key, int Amount, int Chance)[] Drops)[]
        {
            ("hurricane-swamp", new[] { ("DJ007069", 1, 50), ("DJ006609", 1, 30) }),
            ("hurricane-1f", new[] { ("EspRes000208", 1, 35), ("DJ007069", 1, 100), ("DJ006601", 2, 60) }),
            ("hurricane-2f", new[] { ("EspRes000209", 1, 35), ("DJ007069", 1, 100), ("DJ006603", 2, 60) }),
            ("hurricane-guardian", new[] { ("propDJ3133", 1, 100) }),
            ("hurricane-3f", new[] { ("EspRes000210", 1, 35), ("DJ007069", 2, 100), ("DJ006614", 1, 40) }),
            ("hurricane-4f", new[] { ("IDName_DJ002237", 1, 100), ("DJ007069", 2, 100), ("DJ006615", 1, 40) }),
            ("hurricane-5f", new[] { ("DJ006656", 1, 40), ("DJ006654", 1, 40), ("DJ006653", 1, 40), ("DJ007069", 3, 100) }),
            ("hurricane-6f", new[] { ("DJ007069", 5, 100), ("DJ006613", 1, 50), ("Prop00021", 1, 60) }),
            ("maya-trainer", new[] { ("call0700", 1, 100) }),
            ("maya-1f", new[] { ("DJ007069", 2, 100) }),
            ("maya-2f", new[] { ("DJ007069", 2, 100) }),
            ("maya-3f", new[] { ("DJ007069", 3, 100) }),
            // Mayan 3F rescue chests and bonus bosses (research secC #9: colony rare stones, Lv 120 drawings; items [server]).
            ("maya-3f-chest", new[] { ("DJ007069", 2, 100), ("DJ006613", 1, 40) }),
            ("maya-3f-bonus", new[] { ("DJ007069", 3, 100), ("DJ006613", 1, 60) }),
            ("maya-4f", new[] { ("DJ007069", 3, 100) }),
        };
        foreach ((string table, var drops) in tables)
        {
            var list = new List<LootOut>();
            foreach ((string key, int amount, int chance) in drops)
            {
                if (_client.Name(key) == null) continue;
                EnsureItem(key, 190101, 50000, "Task", 13, 1, $"0.70 namelist {key} '{_client.Name(key)}' (instance drop) [high: name]; photo, price [low]");
                list.Add(new LootOut { Item = key, Amount = amount, ChancePercent = chance });
            }
            if (list.Count > 0) _lootTables[table] = list;
        }
        foreach (MonsterOut monster in _monsters.Where(m => m.Loot != null && !_lootTables.ContainsKey(m.Loot!))) monster.Loot = null;

        // The sailor bar's boat race counts this article as the player's "Current Quantity" of support points [RE: dlgSailorBar
        // compares bag items' Name with "DJ007052"]; registered so the server can hand it out and take it as a stake.
        if (_client.Name("DJ007052") != null)
            EnsureItem("DJ007052", 190101, 1000, "Task", 13, 1, "0.70 namelist DJ007052 'Treasures from the Heaven' (boat race support points, RE dlgSailorBar) [high: key]; photo [low], price = 1000 silver a point [server]");
    }
}
