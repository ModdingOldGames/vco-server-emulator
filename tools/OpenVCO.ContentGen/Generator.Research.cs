using System.Numerics;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 2007 research import (data/game/research, see ResearchTables): land monster levels, stats, aggression, silver
/// ranges and drops; the 2007 open-world dungeon populations floor by floor; dungeon entrances. Research rows replace the
/// server's low-confidence formulas; what the research does not give (HP, spawn counts, models of humanoids the client
/// does not name) stays a server rule marked [low]. See docs/content-sources.md "2007 research import".
/// </summary>
public sealed partial class Generator
{
    private ResearchTables? _research;
    private readonly Dictionary<string, ResearchRow> _researchByName = new(StringComparer.Ordinal);
    private readonly Dictionary<ResearchRow, (string Name, int Model, string Evidence)> _researchCreature = new();

    private void LoadResearch()
    {
        if (_research != null) return;
        _research = new ResearchTables(Path.Combine(_gameFolder, "research"));
        if (!_research.Present)
        {
            _notes.Add("research tables missing (data/game/research): monsters keep the band formulas");
            return;
        }
        foreach (ResearchRow row in _research.LandMonsters)
        {
            string research = row.Text("name_en");
            (string name, int model, string evidence) = ResearchCreatures.TryGetValue(research, out var c)
                ? (c.Name, c.Model, c.Evidence)
                : (CleanResearchName(research), 0, "no model");
            _researchCreature[row] = (name, model, evidence);
            _researchByName.TryAdd(Norm(name), row);
            _researchByName.TryAdd(Norm(research), row);
            _researchByName.TryAdd(Singular(Norm(name)), row);
        }
        foreach ((string alias, string research) in ResearchAliases)
            if (_research.LandMonsters.FirstOrDefault(r => r.Text("name_en") == research) is { } row) _researchByName.TryAdd(Norm(alias), row);
    }

    private static string CleanResearchName(string name)
    {
        name = Regex.Replace(name, @"\s*\((Athens|Alexander)\)$", "");
        Match prefix = Regex.Match(name, @"^\((.+?)\)\s*(.+)$");
        if (prefix.Success) name = prefix.Groups[2].Value + " " + prefix.Groups[1].Value;
        return name.Trim();
    }

    private ResearchRow? ResearchFor(string name)
        => _researchByName.GetValueOrDefault(Norm(name)) ?? _researchByName.GetValueOrDefault(Singular(Norm(name)));

    /// <summary>
    /// Research monster -> display name and creature model. Models with a client name (namelist or the curated GBK
    /// translations) are [medium]; the humanoid and dungeon families the client leaves unnamed (33240xx) are grouped by their
    /// shared animation and height in resource/ini/objects and assigned in the research's order [low: a guess]. Where the client
    /// has a model whose icon, ANIMATION name (mummy, skeleton, minuo, rockguai, fishman, conglin, troglodyte, syren, ghost,
    /// manzu, wushi, spirit, yong ...) or client name shows the species, the 32* model is used instead.
    /// </summary>
    private static readonly Dictionary<string, (string Name, int Model, string Evidence)> ResearchCreatures = new(StringComparer.Ordinal)
    {
        ["Turtle"] = ("Turtle", 3323001, "client model name [medium]"), ["Crab"] = ("Crab", 3322802, "client model name [medium]"),
        ["Hedgehog"] = ("Hedgehog", 3324001, "client model name [medium]"), ["Hares"] = ("Hare", 3321201, "client model name [medium]"),
        ["Pheasant"] = ("Pheasant", 3323901, "client model name [medium]"), ["Red Fox"] = ("Red Fox", 3320205, "client model name [medium]"),
        ["Goat"] = ("Goat", 3300030, "client model name [medium]"), ["Bellwether"] = ("Bellwether", 3320801, "client model name [medium]"),
        ["Reindeer"] = ("Reindeer", 3300026, "client model name [medium]"), ["Mad Blacksmith"] = ("Mad Blacksmith", 3300043, "curated model [medium]"),
        ["Depressed Poet (Athens)"] = ("Depressed Poet", 3300044, "curated model [medium]"), ["Greedy Merchant"] = ("Greedy Merchant", 3300045, "curated model [medium]"),
        ["Evil Alchemist (Alexander)"] = ("Evil Alchemist", 3300048, "curated model [medium]"),
        ["Jackal"] = ("Jackal", 3300034, "client model name [medium]"), ["Coyote"] = ("Coyote", 3300058, "curated model (client 'Wolf Cub') [low]"),
        ["Wild Wolf"] = ("Wild Wolf", 3300028, "client model name [medium]"), ["Wolf Lord"] = ("Wolf Lord", 3300033, "client model name [high]"),
        ["Wild Boar"] = ("Wild Boar", 3300027, "client model name [high]"), ["Killer Bee"] = ("Killer Bee", 3323501, "client bee model [medium]"),
        ["Poison Stinger"] = ("Poison Stinger", 3323501, "client bee model [low]"), ["Queen Bee"] = ("Queen Bee", 3323501, "client bee model [low]"),
        ["Bull Frog"] = ("Bull Frog", 3323705, "client toad family [low]"), ["Toad"] = ("Toad", 3323701, "client model name [medium]"),
        ["Poisonous Frog"] = ("Poisonous Frog", 3323703, "client model name [medium]"), ["Gobbling Frog"] = ("Gobbling Frog", 3323706, "client toad family [low]"),
        ["Mutant Frog"] = ("Mutant Frog", 3323702, "client toad family [low]"),
        ["Tomb Raider (Swordsman)"] = ("Tomb Raider Swordsman", 3300047, "curated model [medium]"), ["Tomb Raider (Axeman)"] = ("Tomb Raider Axeman", 3300047, "curated model [medium]"),
        ["Tomb Raider (Musketeer)"] = ("Tomb Raider Musketeer", 3300047, "curated model [medium]"), ["Tomb Raider Leader"] = ("Tomb Raider Leader", 3300047, "curated model [medium]"),
        ["Bewitched Mummy"] = ("Bewitched Mummy", 3205143, "0.70 mummy model 3205143 (ANIMATION mummy, wrapped body) [medium]"), ["Giant Arm Mummy"] = ("Giant Arm Mummy", 3205145, "0.70 mummy model 3205145 (ANIMATION mummy1, the big one: HEIGHT 2.4) [medium]"),
        ["Dry Mummy"] = ("Dry Mummy", 3205144, "0.70 mummy model 3205144 (ANIMATION mummy) [medium]"), ["Stinky Mummy"] = ("Stinky Mummy", 3204001, "0.70 mummy model 3204001 (ANIMATION mummy2) [medium]"),
        ["Anubis"] = ("Anubis", 3204002, "0.70 jackal-headed model 3204002 (ANIMATION ANBS) [high]"),
        ["Grizzly Bear"] = ("Grizzly Bear", 3321301, "client model name [medium]"), ["Brown Bear"] = ("Brown Bear", 3321301, "bear model [low]"),
        ["Black Bear"] = ("Black Bear", 3321301, "bear model [low]"), ["Frenzied Bear"] = ("Frenzied Bear", 3321301, "bear model [low]"),
        ["Cannibal Warrior"] = ("Cannibal Warrior", 3324026, "unnamed family 3324026 [low]"), ["Cannibal Champion"] = ("Cannibal Champion", 3324030, "unnamed family 3324026 [low]"),
        ["Cannibal Javeliner"] = ("Cannibal Javeliner", 3324037, "unnamed family 3324026 [low]"), ["Cannibal Hero"] = ("Cannibal Hero", 3324039, "unnamed family 3324026, tallest [low]"),
        ["Ghost Bat"] = ("Ghost Bat", 3323601, "bat model [medium]"), ["Black Bat"] = ("Black Bat", 3323601, "bat model [medium]"),
        ["Fox Bat"] = ("Fox Bat", 3323601, "bat model [medium]"), ["Vampire Bat"] = ("Vampire Bat", 3323601, "bat model [medium]"),
        ["Lizard"] = ("Lizard", 3322401, "lizard model [medium]"), ["Cave Lizard"] = ("Cave Lizard", 3322401, "lizard model [medium]"),
        ["Poisonous Lizard"] = ("Poisonous Lizard", 3322401, "lizard model [medium]"), ["Giant Lizard"] = ("Giant Lizard", 3322401, "client model name [high]"),
        ["Dragon Lizard"] = ("Dragon Lizard", 3322401, "lizard model [medium]"),
        // Crete pirates (NPC-01): 3324016-3324019 wear East Asian robes (their textures; BBO's Golden pirates) and 3324020 is a
        // bare-chested native, so the Crete crews take the unused 0.70 set of red-shirted European fighters 3205066-3205070 with
        // weapon slots, and the King the red-coated captain 3205180 [estimate: no 0.70 table names the Crete pirates' models]
        ["Pirate Swordsman"] = ("Pirate Swordsman", 3205066, "red-shirted 0.70 fighter, curated [low]"), ["Pirate Sarberer"] = ("Pirate Saberer", 3205069, "red-shirted 0.70 fighter, curated [low]"),
        ["Pirate Sharp Shooter"] = ("Pirate Sharp Shooter", 3205070, "red-shirted 0.70 fighter, curated [low]"), ["Pirate King"] = ("Pirate King", 3205180, "red-coated 0.70 pirate captain, curated [low]"),
        ["Poisonous Scorpion"] = ("Poisonous Scorpion", 3323801, "client scorpion model [medium]"),
        ["Single Arm Skeleton"] = ("Single Arm Skeleton", 3204004, "0.70 skeleton model 3204004 (ANIMATION skeleton) [medium]"), ["Dry Skeleton"] = ("Dry Skeleton", 3205160, "0.70 skeleton model 3205160 (ANIMATION skeleton1) [medium]"),
        ["Skeleton Swordsman"] = ("Skeleton Swordsman", 3205161, "0.70 skeleton model 3205161 (ANIMATION skeleton2) [medium]"),
        ["Dead skin Spider"] = ("Dead Skin Spider", 3205162, "0.70 spider 3205162, client name 僵皮 (Hard-skin) [high]"), ["Giant Tarantula"] = ("Giant Tarantula", 3322004, "client spider family [low]"),
        ["Poisonous Tarantula"] = ("Poisonous Tarantula", 3322001, "client spider family [low]"), ["Black Spider"] = ("Black Spider", 3322005, "client model name [medium]"),
        ["Skeletal Swordsman"] = ("Skeletal Swordsman", 3204005, "0.70 helmeted skeleton 3204005 (ANIMATION skeleton3) [medium]"), ["Skeletal Axeman"] = ("Skeletal Axeman", 3204005, "0.70 helmeted skeleton 3204005 (ANIMATION skeleton3) [low: shared]"),
        ["Skeletal Archer"] = ("Skeletal Archer", 3205137, "0.70 skeleton archer 3205137 (ANIMATION bonearcher) [high]"), ["Skeletal Knight"] = ("Skeletal Knight", 3205164, "0.70 gold-helmed skeleton 3205164 (ANIMATION skeleton4) [medium]"),
        ["Minotaur"] = ("Minotaur", 3204007, "0.70 minotaur model 3204007 (ANIMATION minuo, 米诺) [high]"),
        ["Yellow Stone Golem"] = ("Yellow Stone Golem", 3205073, "0.70 rock monster 3205073 (ANIMATION rockguai1, yellow-brown rock) [medium]"), ["Green Stone Golem"] = ("Green Stone Golem", 3205074, "0.70 rock monster 3205074 (ANIMATION rockguai3, moss-green rock) [medium]"),
        ["Giant"] = ("Giant", 3205075, "0.70 rock giant 3205075 (ANIMATION rockguai2, HEIGHT 6.5), the stone-throwing giant of the rock monster band [low]"), ["Giant Lord"] = ("Giant Lord", 3205165, "0.70 rock giant 3205165 (ANIMATION rockguai1, HEIGHT 6.5) [low]"),
        ["Herculean Sea Serpent"] = ("Herculean Sea Serpent", 3205056, "0.70 sea demon (fishman) model 3205056 (ANIMATION fishman2): 巨力海妖 [medium]"), ["Armoured Sea Serpent"] = ("Armoured Sea Serpent", 3205061, "0.70 sea demon (fishman) model 3205061 (ANIMATION fishman1): 鳞甲海妖 [medium]"),
        ["Swift Sea Serpent"] = ("Swift Sea Serpent", 3205062, "0.70 sea demon (fishman) model 3205062 (ANIMATION fishman4): 疾电海妖 [medium]"), ["Great Sea Serpent"] = ("Great Sea Serpent", 3205060, "0.70 sea demon (fishman) model 3205060 (ANIMATION fishman3, HEIGHT 2.5) [medium]"),
        ["King Sea Serpent"] = ("King Sea Serpent", 3205166, "0.70 sea demon (fishman) model 3205166 (ANIMATION fishman, HEIGHT 2.5) [medium]"),
        ["(Swordsman) Viking"] = ("Viking Swordsman", 3205048, "0.70 bearded helmeted northerner 3205048 (ANIMATION manzu7) [low]"), ["(Gunner) Viking"] = ("Viking Gunner", 3205049, "0.70 bearded northerner 3205049 (ANIMATION manzu8) [low]"),
        ["(Axeman) Viking"] = ("Viking Axeman", 3205050, "0.70 bearded northerner 3205050 (ANIMATION manzu9) [low]"), ["Viking Lord"] = ("Viking Lord", 3205051, "0.70 bearded northerner 3205051 (ANIMATION manzu10) [low]"),
        ["Spanish Slave-monger"] = ("Spanish Slave-monger", 3205052, "0.70 European man 3205052 [low]"), ["Portuguese Slave-monger"] = ("Portuguese Slave-monger", 3205053, "0.70 European man 3205053 [low]"),
        ["Jailer"] = ("Jailer", 3205065, "0.70 man 3205065 [low]"), ["Wardenry"] = ("Wardenry", 3205054, "0.70 iron-masked man 3205054 [low]"),
        ["Rhinoceros"] = ("Rhinoceros", 3205095, "0.70 rhinoceros model 3205095 (ANIMATION rhinoceros) [high]"), ["Zebra"] = ("Zebra", 3205096, "0.70 zebra model 3205096 (zebra icon, ANIMATION horse) [high]"),
        ["Gorilla"] = ("Gorilla", 3205098, "0.70 gorilla model 3205098 (ANIMATION chimp, client name 黑猩猩 = the research's 黑猩猩) [high]"), ["King Kong"] = ("King Kong", 3324100, "0.70 giant gorilla 3324100 (gorilla icon, HEIGHT 11): 金刚猩猩 [medium]"),
        ["Goblin Spearman"] = ("Goblin Spearman", 3205149, "0.70 painted savage with spear 3205149 (ANIMATION spearman1): 持矛野人 [medium]"), ["Jungle Goblin"] = ("Jungle Goblin", 3205118, "0.70 goblin model 3205118 (ANIMATION conglin = 丛林): 丛林野人 [high]"),
        ["Dart Goblin"] = ("Dart Goblin", 3205058, "0.70 goblin model 3205058 (ANIMATION conglin1) [medium]"), ["Poison Dart Goblin"] = ("Poison Dart Goblin", 3205097, "0.70 goblin model 3205097 (ANIMATION conglin2) [medium]"),
        ["Spotted Tiger"] = ("Spotted Tiger", 3300035, "client tiger model [medium]"), ["White Tiger"] = ("White Tiger", 3300035, "client tiger model [medium]"),
        ["Striped Tiger"] = ("Striped Tiger", 3300035, "client tiger model [medium]"), ["White-eyed Tiger"] = ("White-eyed Tiger", 3300035, "client tiger model [medium]"),
        ["Caveman Warrior"] = ("Caveman Warrior", 3205063, "0.70 cave dweller 3205063 (ANIMATION troglodyte2) [medium]"), ["Caveman Champion"] = ("Caveman Champion", 3205064, "0.70 cave dweller look-alike 3205064 (ANIMATION manzu2, same face as troglodyte2) [low]"),
        ["Caveman Hero"] = ("Caveman Hero", 3205072, "0.70 cave dweller look-alike 3205072 (ANIMATION manzu2) [low]"), ["Caveman Sorcerer"] = ("Caveman Sorcerer", 3205168, "0.70 masked cave dweller 3205168 (ANIMATION troglodyte3) [medium]"),
        ["Caveman Chieftain"] = ("Caveman Chieftain", 3205071, "0.70 gold-masked cave dweller 3205071 (ANIMATION troglodyte1) [medium]"),
        ["Siren"] = ("Siren", 3205084, "0.70 siren model 3205084 (ANIMATION syren) [high]"), ["Siren Queen"] = ("Siren Queen", 3205085, "0.70 siren model 3205085 (ANIMATION syren1) [high]"),
        ["Phantom"] = ("Phantom", 3205101, "0.70 ghost model 3205101 (ANIMATION ghost, client name 幽灵 = the research's 幽灵) [high]"), ["Phantom Lord"] = ("Phantom Lord", 3205121, "0.70 ghost model 3205121 (ANIMATION ghost1, client name 幽灵, HEIGHT 2.4) [high]"),
        // The animated Buddhas are the client's multi-armed statue family (ini/objects ANIMATION siva..siva4: 3205057, 3205112-3205114,
        // 3205169; the statue of the finding_animal.ini portraits 152089-152093), told apart by the material of their skin
        // texture. 3324067-3324072 (ANIMATION 3324067 / 3324070) are the ostrich and kangaroo models.
        ["Animated Wood Buddha"] = ("Animated Wood Buddha", 3205169, "0.70 statue model 3205169 (siva3), wood-grain skin [medium]"),
        ["Animated Stone Buddha"] = ("Animated Stone Buddha", 3205112, "0.70 statue model 3205112 (siva1), grey stone skin [medium]"),
        ["Animated Bronze Buddha"] = ("Animated Bronze Buddha", 3205113, "0.70 statue model 3205113 (siva2), copper skin [medium]"),
        ["Animated Buddha Guard"] = ("Animated Buddha Guard", 3205057, "0.70 statue model 3205057 (siva), the variant left: dull gold with jewels [low]"),
        ["Animated Golden Buddha"] = ("Animated Golden Buddha", 3205114, "0.70 statue model 3205114 (siva4), bright gold skin, the tallest (HEIGHT 5) for the big boss [medium]"),
        ["(Helmet one) Barbarian"] = ("Helmeted Barbarian", 3205076, "0.70 barbarian (蛮族 = manzu) 3205076 (ANIMATION manzu13, iron helmet) [medium]"), ["Barbarian"] = ("Barbarian", 3205077, "0.70 barbarian 3205077 (ANIMATION manzu14) [medium]"),
        ["(Black face one) Barbarian"] = ("Black-faced Barbarian", 3205078, "0.70 barbarian 3205078 (ANIMATION manzu15, black mask) [medium]"), ["Barbarian Champion"] = ("Barbarian Champion", 3205123, "0.70 barbarian 3205123 (ANIMATION manzu21, HEIGHT 2.7) [low]"),
        ["Mountain Samurai"] = ("Mountain Samurai", 3205090, "0.70 samurai 3205090 (ANIMATION wushi = 武士) [medium]"), ["Forest Samurai"] = ("Forest Samurai", 3205090, "0.70 samurai 3205090 (ANIMATION wushi) [medium]"),
        ["Wind Samurai"] = ("Wind Samurai", 3205090, "0.70 samurai 3205090 (ANIMATION wushi) [medium]"), ["Demon Samurai"] = ("Demon Samurai", 3205091, "0.70 samurai 3205091 (ANIMATION wushi1, horned helmet) [medium]"),
        ["Shogun"] = ("Shogun", 3205179, "0.70 armoured samurai lord 3205179 (samurai armour on the player skeleton) [low]"),
        ["Fox Spirit"] = ("Fox Spirit", 3205055, "0.70 fox spirit 3205055 (ANIMATION spirit) [medium]"), ["Fox Devil"] = ("Fox Devil", 3205110, "0.70 fox spirit 3205110 (ANIMATION spirit1) [medium]"),
        ["Black Fox Spirit"] = ("Black Fox Spirit", 3205119, "0.70 fox spirit 3205119 (ANIMATION spirit2) [medium]"), ["Original Fox Devil"] = ("Original Fox Devil", 3205111, "0.70 fox 3205111 (ANIMATION fox1, client name 黄色狐狸): 原形 = true (fox) form [medium]"),
        ["Mausoleum Phoenix Guard"] = ("Mausoleum Phoenix Guard", 3324010, "curated 'Tomb Guardian' model [low]"), ["Mausoleum Tiger Guard"] = ("Mausoleum Tiger Guard", 3324010, "curated 'Tomb Guardian' model [low]"),
        ["Mausoleum Dragon Guard"] = ("Mausoleum Dragon Guard", 3324010, "curated 'Tomb Guardian' model [low]"), ["Mausoleum Guard Captain"] = ("Mausoleum Guard Captain", 3324011, "curated 'Tomb General' model [low]"),
        ["Swordsman Golum"] = ("Swordsman Golum", 3205081, "0.70 terracotta figure 3205081 (ANIMATION yong = 俑): 剑士机关俑 [medium]"), ["Polearm Golum"] = ("Polearm Golum", 3205080, "0.70 terracotta figure 3205080 (ANIMATION yong1) [medium]"),
        ["Scimitar Golum"] = ("Scimitar Golum", 3205079, "0.70 terracotta figure 3205079 (ANIMATION yong2) [medium]"), ["Golum Knight"] = ("Golum Knight", 3205115, "0.70 terracotta general 3205115 (ANIMATION yong3, HEIGHT 3): 机关将 [medium]"),
        ["Guardian Firewolf"] = ("Guardian Firewolf", 3300039, "unnamed quadruped [low]"), ["Elf Tiger"] = ("Guardian Elf Tiger", 3300040, "unnamed quadruped [low]"),
        ["Guardian Beast"] = ("Guardian Beast", 3205094, "0.70 kylin 3205094 (ANIMATION kylin): 守护兽 [low]"),
    };

    /// <summary>Names the FAQ, the client or the curated tables use for research monsters.</summary>
    private static readonly (string Alias, string Research)[] ResearchAliases =
    {
        ("crabs", "Crab"), ("small crab", "Crab"), ("hare", "Hares"), ("ballwether", "Bellwether"), ("honey bee", "Killer Bee"),
        ("tomb raider", "Tomb Raider (Swordsman)"), ("tomb raiders", "Tomb Raider (Swordsman)"), ("viking", "(Swordsman) Viking"),
        ("pirate", "Pirate Sharp Shooter"), ("pirate saberer", "Pirate Sarberer"), ("goblin dart thrower", "Dart Goblin"),
        ("goblin poison dart thrower", "Poison Dart Goblin"), ("original fox spirit", "Original Fox Devil"), ("scorpion", "Poisonous Scorpion"),
        ("bat", "Black Bat"), ("black widow", "Poisonous Tarantula"), ("ghost tiger", "White Tiger"), ("depressed poet", "Depressed Poet (Athens)"),
        ("evil alchemist", "Evil Alchemist (Alexander)"), ("magic lamp giant", "Giant"), ("lord of pharaoh", "Anubis"), ("lord of mummy", "Giant Arm Mummy"),
        ("tomb guardian", "Mausoleum Tiger Guard"), ("tomb general", "Mausoleum Guard Captain"),
    };

    /// <summary>
    /// Where the research monsters live (sec1_land_monsters scene_or_region, sec1_dungeons_and_instances floors). Dungeons
    /// are open-world scenes in 2007 (no instancing before the 2008 Doom Treasure expansion). Scenes the client lacks are
    /// folded into the nearest one: Borobudur -> Semarang Suburb, the Tomb of the Living Dead -> Beijing Suburb, the
    /// mausoleum's boss floor -> its second floor (the client has two floor scenes), Edo Suburb -> Shogun's Residence.
    /// </summary>
    private static readonly (int[] Scenes, string[] Monsters)[] ResearchSpawns =
    {
        // Istanbul Port (1026002) is left out: no monsters at all there (owner 2026-12-22, Generator.MonsterFreeScenes)
        (new[] { 1030002, 1032002 }, new[] { "Crab", "Turtle" }),
        (new[] { 1030999, 1026999, 1032999 }, new[] { "Hares", "Pheasant", "Red Fox", "Hedgehog", "Goat", "Bellwether", "Reindeer" }),
        (new[] { 1032999 }, new[] { "Evil Alchemist (Alexander)", "Tomb Raider Leader" }),
        (new[] { 1026999 }, new[] { "Mad Blacksmith" }),
        (new[] { 1030999 }, new[] { "Greedy Merchant" }),
        (new[] { 1022999, 1033999, 1018999, 1034999, 1016999, 1012999, 1506001, 1507001, 1502001 }, new[] { "Jackal", "Coyote", "Wild Wolf", "Wolf Lord" }),
        (new[] { 1508001, 1036999, 1004999 }, new[] { "Wild Boar", "Killer Bee", "Poison Stinger", "Queen Bee" }),
        (new[] { 1508008 }, new[] { "Bull Frog", "Toad", "Poisonous Frog", "Gobbling Frog", "Mutant Frog" }),
        (new[] { 1501001, 1011999 }, new[] { "Bull Frog", "Toad", "Poisonous Frog" }),
        (new[] { 1032999, 1011999, 1048999 }, new[] { "Tomb Raider (Swordsman)", "Tomb Raider (Axeman)", "Tomb Raider (Musketeer)" }),
        (new[] { 1032021 }, new[] { "Bewitched Mummy", "Giant Arm Mummy", "Dry Mummy", "Stinky Mummy" }),
        (new[] { 1032022 }, new[] { "Bewitched Mummy", "Giant Arm Mummy", "Dry Mummy", "Anubis" }),
        (new[] { 1508011, 1011999 }, new[] { "Grizzly Bear", "Brown Bear", "Black Bear" }),
        (new[] { 1508011 }, new[] { "Frenzied Bear", "Cannibal Warrior", "Cannibal Champion", "Cannibal Javeliner", "Cannibal Hero" }),
        (new[] { 1508018 }, new[] { "Ghost Bat", "Black Bat", "Fox Bat", "Vampire Bat", "Lizard", "Cave Lizard", "Poisonous Lizard", "Giant Lizard", "Dragon Lizard" }),
        (new[] { 1509001, 1051999 }, new[] { "Lizard", "Cave Lizard", "Poisonous Lizard", "Poisonous Scorpion", "Single Arm Skeleton", "Dry Skeleton" }),
        (new[] { 1509001 }, new[] { "Dead skin Spider", "Giant Tarantula", "Poisonous Tarantula" }),
        (new[] { 1505999, 1004999 }, new[] { "Pirate Swordsman", "Pirate Sarberer", "Pirate Sharp Shooter", "Pirate King" }),
        (new[] { 1505005 }, new[] { "Poisonous Scorpion", "Single Arm Skeleton", "Dry Skeleton", "Skeleton Swordsman" }),
        (new[] { 1505006 }, new[] { "Dead skin Spider", "Giant Tarantula", "Poisonous Tarantula", "Black Spider" }),
        (new[] { 1505007 }, new[] { "Skeletal Swordsman", "Skeletal Axeman", "Skeletal Archer", "Skeletal Knight", "Minotaur" }),
        (new[] { 1004999 }, new[] { "Skeletal Swordsman", "Skeletal Axeman", "Skeletal Archer" }),
        (new[] { 1509011 }, new[] { "Yellow Stone Golem", "Green Stone Golem", "Giant", "Giant Lord", "Herculean Sea Serpent", "Armoured Sea Serpent", "Swift Sea Serpent", "Great Sea Serpent", "King Sea Serpent" }),
        (new[] { 1007999, 1003999, 1001999, 1035999, 1004999 }, new[] { "(Swordsman) Viking", "(Gunner) Viking", "(Axeman) Viking", "Viking Lord" }),
        (new[] { 1038020 }, new[] { "Spanish Slave-monger", "Portuguese Slave-monger", "Jailer", "Wardenry" }),
        (new[] { 1040999 }, new[] { "Rhinoceros", "Zebra", "Gorilla", "King Kong" }),
        (new[] { 1047999 }, new[] { "Goblin Spearman", "Jungle Goblin", "Dart Goblin", "Poison Dart Goblin" }),
        (new[] { 1503001 }, new[] { "Spotted Tiger", "White Tiger", "Striped Tiger", "White-eyed Tiger" }),
        (new[] { 1503018 }, new[] { "Caveman Warrior", "Caveman Champion", "Caveman Hero", "Caveman Sorcerer", "Caveman Chieftain" }),
        (new[] { 1048020 }, new[] { "Siren", "Siren Queen", "Phantom", "Phantom Lord" }),
        (new[] { 1051999 }, new[] { "Animated Wood Buddha", "Animated Stone Buddha", "Animated Bronze Buddha", "Animated Buddha Guard", "Animated Golden Buddha" }),
        (new[] { 1510001 }, new[] { "(Helmet one) Barbarian", "Barbarian", "(Black face one) Barbarian", "Barbarian Champion" }),
        (new[] { 1056020 }, new[] { "Mountain Samurai", "Forest Samurai", "Wind Samurai", "Demon Samurai", "Shogun" }),
        (new[] { 1058999 }, new[] { "Fox Spirit", "Fox Devil", "Black Fox Spirit", "Original Fox Devil" }),
        (new[] { 1058020 }, new[] { "Mausoleum Phoenix Guard", "Mausoleum Tiger Guard", "Mausoleum Dragon Guard", "Mausoleum Guard Captain" }),
        (new[] { 1058021 }, new[] { "Swordsman Golum", "Polearm Golum", "Scimitar Golum", "Golum Knight", "Guardian Firewolf", "Elf Tiger", "Guardian Beast" }),
    };

    /// <summary>Scenes whose population the research defines (other plans there are dropped unless they are research monsters).</summary>
    private HashSet<int> ResearchScenes() => ResearchSpawns.SelectMany(s => s.Scenes).ToHashSet();

    /// <summary>Silver ranges the land table leaves empty: Sina 2005 ranges by level (normal, boss), and the per-boss
    /// exceptions Sina lists (Mutant Frog, Minotaur, King Sea Serpent, Shogun).</summary>
    private static readonly SortedDictionary<int, (int Min, int Max, int BossMin, int BossMax)> SinaSilverByLevel = new()
    {
        [0] = (20, 22, 20, 22), [1] = (40, 47, 40, 47), [10] = (60, 70, 120, 140), [15] = (122, 143, 244, 286), [20] = (127, 148, 254, 296),
        [23] = (205, 239, 410, 478), [44] = (502, 586, 1004, 1172), [47] = (529, 617, 1058, 1235), [50] = (506, 590, 1012, 1180),
        [53] = (724, 844, 1447, 1688), [56] = (757, 883, 1513, 1766), [59] = (791, 923, 1582, 1846), [89] = (2443, 2850, 4885, 5699),
        [92] = (3702, 4318, 7403, 8637), [95] = (3808, 4444, 7618, 8887), [98] = (3916, 4568, 7832, 9137), [100] = (7832, 9137, 15664, 18274),
    };

    private static readonly Dictionary<string, (int Min, int Max)> SinaSilverByName = new(StringComparer.Ordinal)
    {
        ["Gobbling Frog"] = (410, 478), ["Mutant Frog"] = (820, 960), ["Minotaur"] = (2170, 2533), ["King Sea Serpent"] = (2373, 2769), ["Shogun"] = (7328, 8549),
        // RESEARCH_REPORT_2007.md section 1.3 sample rows (Sina 2005 pages 1152224125/1201224126/1339224136) [high].
        ["Anubis"] = (964, 1124), ["Tomb Raider Leader"] = (446, 520), ["Viking Lord"] = (2048, 2390), ["Wolf Lord"] = (244, 286),
    };

    /// <summary>Silver drop range of a research monster: the land table, else Sina 2005 by name/level, else interpolated by level [low].</summary>
    private (int Min, int Max, string Source) ResearchSilver(ResearchRow row)
    {
        bool boss = row.Flag("is_boss");
        int level = row.Int("level") ?? 0;
        string research = row.Text("name_en");
        if (SinaSilverByName.TryGetValue(research, out var named)) return (named.Min, named.Max, "Sina 2005 boss silver [high]");
        if (row.Range("silver_drop_range") is { } own && own.Max < 100000) return (own.Min, own.Max, "silver range " + row.Confidence switch { "high" => "[high]", _ => "[medium]" });
        if (SinaSilverByLevel.TryGetValue(level, out var exact)) return boss ? (exact.BossMin, exact.BossMax, "Sina 2005 silver of the level [high]") : (exact.Min, exact.Max, "Sina 2005 silver of the level [high]");
        var below = SinaSilverByLevel.Where(p => p.Key < level).Last();
        var above = SinaSilverByLevel.First(p => p.Key > level);
        float t = (level - below.Key) / (float)(above.Key - below.Key);
        int Lerp(int a, int b) => (int)MathF.Round(a + (b - a) * t);
        return boss
            ? (Lerp(below.Value.BossMin, above.Value.BossMin), Lerp(below.Value.BossMax, above.Value.BossMax), $"silver interpolated between Sina levels {below.Key} and {above.Key} [low]")
            : (Lerp(below.Value.Min, above.Value.Min), Lerp(below.Value.Max, above.Value.Max), $"silver interpolated between Sina levels {below.Key} and {above.Key} [low]");
    }

    /// <summary>HP is not published for 2005-2009 open-world land monsters: the land HP fit of the documented 2007 captain lines
    /// (LandHpFit, docs/content-sources.md "Land monster HP fit"), bosses x the fitted boss factor [estimate].</summary>
    private static int ResearchHp(int level, int attack, int defence, bool boss) => LandHpFit.Land(level, attack, defence, boss ? 2 : 0);

    /// <summary>Stats of a research row (level, attack, defence, accuracy, dodge, aggression, silver).</summary>
    private void ApplyResearch(MonsterOut monster, ResearchRow row, bool boss)
    {
        monster.Level = row.Int("level") ?? monster.Level;
        monster.Attack = row.Int("attack") ?? monster.Attack;
        monster.Defence = row.Int("defense") ?? monster.Defence;
        monster.Hit = row.Int("accuracy") ?? monster.Hit;
        monster.Dodge = row.Int("dodge") ?? monster.Dodge;
        monster.Hp = ResearchHp(monster.Level, monster.Attack, monster.Defence, boss);
        monster.Tier = boss ? 2 : 0;
        string aggression = row.Text("aggression").ToLowerInvariant();
        monster.Aggressive = aggression.StartsWith("aggressive") || (aggression.Contains("bosses aggressive") && boss);
        monster.Flees = aggression.Contains("flees");
        (int min, int max, string silver) = ResearchSilver(row);
        monster.Gold = min;
        monster.GoldMax = max > min ? max : null;
        monster.Source = $"{row.Cite()}: level, attack, defence, accuracy, dodge, aggression '{row.Text("aggression")}'; {silver}; {LandHpFit.LandNote(boss ? 2 : 0)}; " + monster.Source;
    }

    /// <summary>Monsters the research does not list: level and stats of the research monsters of the nearest level, so every
    /// spawn is on the same 0-100 scale [low].</summary>
    private void ApplyResearchScale(MonsterOut monster, bool boss, int level)
    {
        if (_research is not { Present: true }) return;
        var rows = _research.LandMonsters.Where(r => r.Flag("is_boss") == boss && r.Int("attack") is > 0).ToList();
        if (rows.Count == 0) return;
        int nearest = rows.Select(r => r.Int("level") ?? 0).OrderBy(l => Math.Abs(l - level)).ThenBy(l => l).First();
        var same = rows.Where(r => r.Int("level") == nearest).ToList();
        int Avg(string column) => (int)Math.Round(same.Average(r => r.Int(column) ?? 0));
        monster.Level = level;
        monster.Attack = Avg("attack");
        monster.Defence = Avg("defense");
        monster.Hit = Avg("accuracy");
        monster.Dodge = Avg("dodge");
        monster.Hp = ResearchHp(level, monster.Attack, monster.Defence, boss);
        monster.Tier = boss ? 2 : 0;
        (int min, int max, string silver) = ResearchSilver(same[0]);
        monster.Gold = min;
        monster.GoldMax = max > min ? max : null;
        monster.Source = $"not in the research tables: level {level} of its region and the average stats of the research monsters of level {nearest} [low]; {silver}; {LandHpFit.LandNote(boss ? 2 : 0)}; " + monster.Source;
    }

    /// <summary>Research level a region's other monsters fight at: the research monsters spawned in the same scene, else the
    /// same place, else the band x 15 [low].</summary>
    private int RegionLevel(int sceneId, string place, int band)
    {
        var here = _monsters.Where(m => m.Scene == sceneId && m.Source.StartsWith("research")).Select(m => m.Level).OrderBy(l => l).ToList();
        if (here.Count == 0) here = _monsters.Where(m => PlaceOfScene(m.Scene) == place && m.Source.StartsWith("research")).Select(m => m.Level).OrderBy(l => l).ToList();
        return here.Count > 0 ? here[here.Count / 2] : band * 15;
    }

    // ---------------------------------------------------------------- Chinese names (research tables are in Chinese)

    private Dictionary<string, string>? _chineseToKey;

    /// <summary>Chinese name -> string key from the client's GBK resource/ini/window/MAPPED/mapped.ini (same keys as the
    /// English namelist). The first key wins, preferring keys the server already knows as items.</summary>
    private Dictionary<string, string> ChineseNames()
    {
        if (_chineseToKey != null) return _chineseToKey;
        _chineseToKey = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!_client.Exists("ini/window/MAPPED/mapped.ini")) return _chineseToKey;
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        string text = System.Text.Encoding.GetEncoding(936).GetString(File.ReadAllBytes(_client.Path("ini/window/MAPPED/mapped.ini")));
        string? section = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r').Trim();
            if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1]; continue; }
            if (section == null || !line.StartsWith("name=", StringComparison.OrdinalIgnoreCase)) continue;
            string name = line[5..].Trim();
            if (name.Length == 0) continue;
            if (!_chineseToKey.TryGetValue(name, out string? old) || (!KnownItem(old) && KnownItem(section))) _chineseToKey[name] = section;
        }
        return _chineseToKey;
    }

    private string? KeyOfChinese(string name) => ChineseNames().GetValueOrDefault(name.Trim());

    // ---------------------------------------------------------------- trade goods

    private Dictionary<string, (int Weight, string Source)>? _researchWeights;

    /// <summary>
    /// Bale weights: research sec4_sina_2005_trade_goods (Sina 2005, 47 goods, 20-65 [high]) matched by Chinese name
    /// (mapped.ini) or English name; else the wiki's weight (fandom List of trade goods, later versions [low-medium]); else the
    /// research median of the good's level, levels 8-12 rising to 150 (wiki) [low].
    /// </summary>
    private (int Weight, string Source) ResearchWeight(string key, int level)
    {
        LoadResearch();
        if (_researchWeights == null)
        {
            _researchWeights = new Dictionary<string, (int, string)>(StringComparer.Ordinal);
            foreach (ResearchRow row in _research?.TradeGoods ?? new List<ResearchRow>())
            {
                if (row.Int("unit_weight") is not int weight) continue;
                string? bale = KeyOfChinese(row.Text("good_cn"));
                if (bale == null || !_bales.Values.Any(b => b.Key == bale))
                    bale = row.Text("good_en").Split('/').Select(n => FindBale(n.Trim())?.Key).FirstOrDefault(k => k != null);
                if (bale != null) _researchWeights.TryAdd(bale, (weight, $"weight {weight}: {row.Cite()} '{row.Text("good_en")}'"));
            }
        }
        if (_researchWeights.TryGetValue(key, out var own)) return own;
        FanGood? wiki = _fandom?.Goods.FirstOrDefault(g => FindBale(g.Name)?.Key == key && g.Weight >= 1);
        if (wiki != null) return ((int)Math.Round(wiki.Weight), $"weight {(int)Math.Round(wiki.Weight)}: fandom List of trade goods [low-medium]");
        var same = (_research?.TradeGoods ?? new List<ResearchRow>()).Where(r => r.Int("level") == level && r.Int("unit_weight") is int).Select(r => r.Int("unit_weight")!.Value).OrderBy(w => w).ToList();
        if (same.Count > 0) return (same[same.Count / 2], $"weight {same[same.Count / 2]}: median of the research goods of level {level} [low]");
        int high = level <= 7 ? 40 : Math.Min(150, 65 + (level - 7) * 17);
        return (high, $"weight {high}: level {level} rule (research 20-65 up to level 7, wiki up to 150 for levels 8-12) [low]");
    }

    // ---------------------------------------------------------------- alliance quests

    private static readonly Dictionary<string, string> ChineseCities = new(StringComparer.Ordinal) { ["雅典"] = "Athens", ["贝鲁特"] = "Beirut", ["亚历山大"] = "Alexander", ["亚力山大"] = "Alexander", ["伊斯坦堡"] = "Istanbul", ["热那亚"] = "Genoa", ["的黎波里"] = "Tripoli", ["阿尔及尔"] = "Algiers", ["拉斯帕马斯"] = "Las Palmas", ["塞维利亚"] = "Seville", ["巴塞罗纳"] = "Barcelona", ["巴塞罗那"] = "Barcelona", ["奥斯陆"] = "Oslo", ["阿姆斯特丹"] = "Amsterdam", ["波尔多"] = "Bordeaux", ["汉堡"] = "Hamburg", ["雷克雅未克"] = "Reykjavik", ["雷克亚未克"] = "Reykjavik", ["里斯本"] = "Lisbon", ["伦敦"] = "London", ["斯德哥尔摩"] = "Stockholm", ["威尼斯"] = "Venice", ["阿克拉"] = "Accra", ["巴士拉"] = "Basra", ["达喀尔"] = "Dakar", ["开普顿"] = "Cape Town", ["开普敦"] = "Cape Town", ["马德拉"] = "Madeira", ["马六甲"] = "Malacca", ["马斯喀特"] = "Muscat", ["孟买"] = "Bombay", ["摩加迪休"] = "Mogadishu", ["莫桑比克"] = "Mozambique", ["三保垄"] = "Semarang", ["苏伊士"] = "Suez", ["土伦"] = "Tourane", ["锡兰"] = "Sri Lanka", ["亚丁"] = "Aden", ["长崎"] = "Nagasaki", ["江户"] = "Edo", ["汉城"] = "Seoul", ["泉州"] = "Quanzhou", ["直沽"] = "Zhigu", ["北京"] = "Beijing", ["罗安达"] = "Luanda" };

    private static readonly (string Word, string Skill)[] ChineseSkills =
    {
        ("海战", "SKILL_SEABATTLE"), ("采矿", "SKILL_MINING"), ("伐木", "SKILL_LUMBER"), ("种植", "SKILL_PLANTING"), ("航海", "SKILL_NAVIGATE"),
        ("口才", "SKILL_SPEECHCRAFT"), ("商业", "SKILL_SPEECHCRAFT"), ("徒手", "SKILL_HAND"), ("格斗", "SKILL_HAND"), ("造船", "SKILL_SHIPBUILDING"),
        ("铸造", "SKILL_FOUNDRY"), ("锻造", "SKILL_FOUNDRY"), ("缝纫", "SKILL_SEWING"), ("炼金", "SKILL_ALCHEMY"), ("医", "SKILL_LEECHCRAFT"),
        ("剑术", "SKILL_SWORD"), ("刀术", "SKILL_FALCHION"), ("斧术", "SKILL_AXE"), ("射击", "SKILL_SHOT"), ("钓鱼", "SKILL_HALIEUTICS"),
        ("捕鱼", "SKILL_HALIEUTICS"), ("机动", "SKILL_NAVIGATE"), ("结构", "SKILL_SPEECHCRAFT"),
    };

    /// <summary>
    /// The 657 alliance quests of 17173 (research sec5, 2005-2007 Open Beta, high) replace the title-inferred rewards and,
    /// where the Chinese objective parses, the objective. Research rows are matched to the client's task.ini ids by
    /// alliance, city and order, only in the (alliance, city) groups where both list the same number of tasks [medium].
    /// </summary>
    private void ApplyResearchQuests()
    {
        LoadResearch();
        if (_research is not { Present: true } || _research.AllianceQuests.Count == 0) return;
        var groups = new Dictionary<(int Category, string City), List<ResearchRow>>();
        var current = new Dictionary<int, string>();
        foreach (ResearchRow row in _research.AllianceQuests)
        {
            string label = row.Text("quest_category");
            int category = label.StartsWith("Ares") ? 6 : label.StartsWith("Merchant") ? 7 : label.StartsWith("Artisan") ? 8 : 9;
            string giver = row.Text("giver_cn");
            string? city = ChineseCities.Keys.OrderByDescending(k => k.Length).FirstOrDefault(k => giver.Contains(k, StringComparison.Ordinal));
            if (city != null) current[category] = ChineseCities[city];
            if (!current.TryGetValue(category, out string? place)) continue;
            if (!groups.TryGetValue((category, place), out List<ResearchRow>? list)) groups[(category, place)] = list = new List<ResearchRow>();
            list.Add(row);
        }
        var ids = _taskTitles.Keys.Select(int.Parse).Where(id => id >= 60100 && id < 99999 && id % 100 is > 0 and < 20).OrderBy(id => id).ToList();
        int matched = 0, groupsMatched = 0, objectives = 0;
        foreach (((int category, string place), List<ResearchRow> rows) in groups.OrderBy(g => g.Key.Category).ThenBy(g => g.Key.City, StringComparer.Ordinal))
        {
            int group = _scenes.Values.Where(s => s.Place == place && s.Kind is "city" or "dock").Select(s => s.Group).FirstOrDefault();
            if (group == 0) continue;
            List<int> client = ids.Where(id => id / 10000 == category && id / 100 % 100 == group % 100).ToList();
            if (client.Count != rows.Count)
            {
                _notes.Add($"research alliance quests {category}xx {place}: {rows.Count} research row(s) vs {client.Count} client task(s): not matched");
                continue;
            }
            groupsMatched++;
            for (int i = 0; i < rows.Count; i++)
            {
                QuestOut? quest = _quests.FirstOrDefault(q => q.Id == client[i]);
                if (quest == null) continue;
                matched++;
                if (ApplyResearchQuest(quest, rows[i])) objectives++;
            }
        }
        _notes.Add($"research alliance quests: {matched} quest(s) take 17173 rewards ({objectives} with research objectives) in {groupsMatched} of {groups.Count} (alliance, city) groups");
    }

    private bool ApplyResearchQuest(QuestOut quest, ResearchRow row)
    {
        // Rows of the adventurer pages are partly shifted: the rewards are the column that names silver/experience/reputation.
        string[] columns = { "rewards_cn", "involved_npcs_cn", "objective_cn", "prerequisite_cn" };
        string rewards = columns.Select(row.Text).FirstOrDefault(t => Regex.IsMatch(t, "银币|经验|声望")) ?? "";
        string objective = row.Text("objective_cn");
        var notes = new List<string>();
        int? Amount(string pattern)
        {
            // "银币15000", "金钱+100000", "现金加80000", "声望加100", "友好度+4点", "口才经验=番茄数量*100" (per unit).
            Match m = Regex.Match(rewards, pattern + @"\s*(?:加|\+|＋|：|:)?\s*(=[^，,。\d]*\*)?\s*(\d+)");
            if (m.Success) return int.Parse(m.Groups[2].Value) * (m.Groups[1].Success ? Math.Max(1, quest.Count) : 1);
            Match before = Regex.Match(rewards, @"(\d+)\s*" + pattern);
            return before.Success ? int.Parse(before.Groups[1].Value) : null;
        }
        quest.Gold = Amount("(?:银币|金钱|现金)") ?? 0;
        Match xp = Regex.Match(rewards, @"([^\d\s，,、。；]*?)(?:经验|技能)\s*(?:加|\+|＋|=)?");
        int? experience = Amount("(?:经验|技能)");
        if (experience is int points)
        {
            quest.Experience = points;
            string word = xp.Success ? xp.Groups[1].Value : "";
            if (ChineseSkills.FirstOrDefault(s => word.Contains(s.Word, StringComparison.Ordinal)).Skill is { } skill) quest.Skill = skill;
            if (word.Contains("机动", StringComparison.Ordinal)) notes.Add("maneuverability (ship) experience given as Voyage experience [deviation]");
        }
        else quest.Experience = 0;
        quest.Reputation = Amount("声望") ?? 0;
        quest.Amity = Amity(rewards);
        // Item rewards: the remaining tokens that name a known item ("仕官指挥刀1把", "4个大炮").
        var items = new List<QuestItemOut>();
        foreach (string token in Regex.Split(rewards, @"[\s，,、；;]+"))
        {
            if (token.Length == 0 || Regex.IsMatch(token, "银币|经验|声望|友好")) continue;
            Match amount = Regex.Match(token, @"(\d+)\s*(把|个|件|张|本|份|块|门|瓶|套|只)?");
            string name = Regex.Replace(token, @"\d+\s*(把|个|件|张|本|份|块|门|瓶|套|只)?", "").Trim();
            if (KeyOfChinese(name) is { } key && KnownItem(key))
                items.Add(new QuestItemOut { Name = key, Amount = amount.Success ? Math.Max(1, int.Parse(amount.Groups[1].Value)) : 1 });
            else if (name.Length > 0) notes.Add($"reward '{name}' has no server item");
        }
        quest.RewardItems = items.Count > 0 ? items : null;
        bool objectiveSet = ResearchObjective(quest, objective, notes);
        quest.Source = $"{row.Cite()} '{row.Text("quest_name_cn")}' matched by alliance/city/order [medium]: rewards '{rewards}'"
            + (objectiveSet ? $"; objective '{objective}' [medium]" : $"; objective kept from the title rule, research '{objective}'")
            + (notes.Count > 0 ? "; " + string.Join("; ", notes) : "") + " || " + quest.Source;
        return objectiveSet;
    }

    private static int Amity(string rewards)
    {
        Match m = Regex.Match(rewards, @"友好度?\s*(?:加|\+|＋)?\s*(\d+)");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }

    /// <summary>Kill / sink / bring objectives of the Chinese objective text, when the server knows the monster or item.</summary>
    private bool ResearchObjective(QuestOut quest, string objective, List<string> notes)
    {
        Match kill = Regex.Match(objective, @"(?:击杀|杀死|消灭|打败|猎杀|杀掉|干掉)\s*(\d+)?\s*(?:只|个|名|头)?\s*(?:的)?([^，,。\d]+)");
        if (kill.Success && MonsterOfChinese(kill.Groups[2].Value) is { } monster)
        {
            quest.Kind = "Kill";
            quest.TargetName = monster;
            quest.Item = null;
            quest.GiveItems = null;
            quest.Scene = null;
            quest.Count = kill.Groups[1].Success ? int.Parse(kill.Groups[1].Value) : 1;
            quest.Target = quest.Giver;
            quest.Offer = $"Defeat {quest.Count} {monster}.";
            quest.OfferKey = $"task:{quest.Id}01";
            return true;
        }
        Match bring = Regex.Match(objective, @"(?:采集|伐出|种出|种植出|合成|交出|做出|制作|收集|带回|取得|购买|买入|收购|交|拿到)\s*(?:出)?\s*(\d+)\s*(?:个|块|件|箱|份|根|只|把|瓶|张)?\s*(?:的)?([^，,。\d]+)");
        if (bring.Success)
        {
            string name = Regex.Replace(bring.Groups[2].Value, "^(自己合成的|自己制作的|种植出的|种出的)", "").Trim();
            if (KeyOfChinese(name) is { } key && KnownItem(key))
            {
                quest.Kind = "Bring";
                quest.Item = key;
                quest.TargetName = key;
                quest.GiveItems = null;
                quest.Scene = null;
                quest.Count = int.Parse(bring.Groups[1].Value);
                quest.Target = quest.Giver;
                quest.Offer = $"Bring me {quest.Count} {NameOf(key)}.";
                quest.OfferKey = $"task:{quest.Id}01";
                return true;
            }
            notes.Add($"objective item '{name}' has no server item");
        }
        return false;
    }

    /// <summary>A generated or hand-made monster name for a Chinese monster name (mapped.ini key -> English client name).</summary>
    private string? MonsterOfChinese(string chinese)
    {
        chinese = chinese.Trim();
        if (chinese.Length == 0) return null;
        var names = _monsters.Select(m => m.Name).Concat(_handMonsters.EnumerateArray().Select(m => m.GetProperty("Name").GetString() ?? "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach ((string cn, string key) in ChineseNames().Where(p => chinese.EndsWith(p.Key, StringComparison.Ordinal) || p.Key == chinese).OrderByDescending(p => p.Key.Length))
        {
            string? english = _client.Name(key);
            if (english == null) continue;
            if (names.Contains(english)) return english;
            if (ResearchFor(english) is { } row && _researchCreature.TryGetValue(row, out var creature) && names.Contains(creature.Name)) return creature.Name;
        }
        return null;
    }

    // ---------------------------------------------------------------- loot

    private static readonly Regex EquipmentWords = new(@"\b(high-level|armor|armour|uniform|badge|medal|ring|pendant|jewelry|sword|sabre|saber|axe|gun|cutlass|kukri|katana|musket|harquebus|revolver|flintlock|kryss|falchion|scimitar|poleax|bayonet)\b", RegexOptions.IgnoreCase);

    /// <summary>
    /// Research drops (sec1_land_monsters item_drops_en): one loot table per research monster ("research:&lt;name&gt;"). Body
    /// parts and materials become items when the namelist names them; equipment drops only when the server already knows
    /// the item. Chances are not published [low]: the monster's own part 60%, the Pyramid Key 50%, other parts 30%,
    /// equipment 8% (bosses 20%), badges/medals/rings 3%.
    /// </summary>
    private void BuildResearchLoot(Func<string, int, string?> drop)
    {
        if (_research is not { Present: true }) return;
        // Every research monster gets its table (hand-made spawns such as the Athens Depressed Poet name it in their "Loot").
        foreach ((ResearchRow row, var creature) in _researchCreature.OrderBy(p => p.Key.Index))
        {
            string table = "research:" + creature.Name;
            if (!_lootTables.ContainsKey(table))
            {
                int level = row.Int("level") ?? 0;
                bool boss = row.Flag("is_boss");
                var drops = new List<LootOut>();
                foreach (string raw in row.Text("item_drops_en").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string name = Regex.Replace(raw.Trim(), @"\(Auth\)", "").Trim();
                    if (name.Length == 0 || Regex.IsMatch(name, @"coins?$", RegexOptions.IgnoreCase)) continue;
                    if (Regex.IsMatch(name, "^pyramid key$", RegexOptions.IgnoreCase)) name = "Key of the Pyramid";
                    bool equipment = EquipmentWords.IsMatch(name) && !Regex.IsMatch(name, "(fang|tooth|teeth|claw|horn)$", RegexOptions.IgnoreCase);
                    string? key = equipment ? (KeyOf(name) is { } k && KnownItem(k) ? k : null) : drop(name, level / 10);
                    if (key == null || drops.Any(d => d.Item == key)) continue;
                    int chance = name.Equals("Key of the Pyramid", StringComparison.OrdinalIgnoreCase) ? 50
                        : Regex.IsMatch(name, @"\b(badge|medal|ring|pendant)\b", RegexOptions.IgnoreCase) ? 3
                        : equipment ? (boss ? 20 : 8)
                        : drops.Count == 0 ? 60 : 30;
                    drops.Add(new LootOut { Item = key, ChancePercent = chance });
                }
                if (drops.Count > 0) _lootTables[table] = drops;
            }
        }
        foreach (MonsterOut monster in _monsters)
        {
            ResearchRow? row = ResearchFor(monster.Name);
            if (row == null || !monster.Source.StartsWith("research") || !_researchCreature.TryGetValue(row, out var creature)) continue;
            string table = "research:" + creature.Name;
            if (!_lootTables.ContainsKey(table)) continue;
            monster.Loot = table;
            monster.Source += $"; drops: {row.Text("item_drops_en")} ({row.Table} #{row.Index}; chances [low])";
        }
    }

    // ---------------------------------------------------------------- dungeon entrances

    /// <summary>Research entrance coordinates in the source scene (Tristan's guide / research dungeon table); used when the
    /// point lies on the walk patch, else the curated placement stays.</summary>
    private static readonly Dictionary<(int From, int To), (float X, float Z, string Source)> ResearchEntrancePoints = new()
    {
        [(1048999, 1048020)] = (-314.6f, -172.9f, "research sec1_dungeons_and_instances 'Taj Mahal Underground' entrance Bombay Suburb (-314.6, -172.9) [high]"),
    };

    /// <summary>Requirements and fees of 2007 dungeon entrances (research sec1_dungeons_and_instances).</summary>
    private static readonly Dictionary<(int From, int To), (string? Item, int? Fee, string Source)> ResearchEntranceRules = new()
    {
        [(1032999, 1032021)] = ("IDName00004510", null, "research sec1_dungeons_and_instances 'Alexandria Pyramid': entry needs the Pyramid Key (namelist 'Key of the Pyramid') dropped by the Tomb Raider Leader [high]; the key is not used up [low]"),
        [(1038002, 1038020)] = (null, 100000, "research sec1_dungeons_and_instances 'Goree Island Dungeon': 100,000 silver fee (StrategyWiki) [medium]"),
    };

    private void ApplyResearchEntrances()
    {
        foreach (LinkOut link in _links)
        {
            if (ResearchEntrancePoints.TryGetValue((link.Scene, link.TargetScene), out var point) && _scenes.TryGetValue(link.Scene, out SceneInfo? from)
                && from.Surface?.Snap(point.X, point.Z, 15f) is Vector3 snapped)
            {
                link.X = R2(snapped.X);
                link.Y = R2(snapped.Y);
                link.Z = R2(snapped.Z);
                link.Evidence += "; position: " + point.Source;
            }
            if (ResearchEntranceRules.TryGetValue((link.Scene, link.TargetScene), out var rule))
            {
                link.RequiredItem = rule.Item;
                link.Fee = rule.Fee;
                if (rule.Fee != null) link.FreeFor = new() { 5330200, 9620901 }; // their steps lie inside, and pay 400 silver (owner 2026-12-29)
                link.Message = rule.Item != null ? $"You need the {NameOf(rule.Item)} to enter." : $"The guard asks {rule.Fee:N0} silver coins to let you in.";
                link.Evidence += "; " + rule.Source;
            }
        }
    }
}
