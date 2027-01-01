using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

/// <summary>
/// One role, face or body of the creation tables. On the wire its second word is (Group &lt;&lt; 24) | Sex: Login.dll [RE]
/// offers a face or body only when both its group (high byte) and sex (low byte) equal the selected role's, and lists only the
/// birthplace cities whose high byte equals the role's group. Group = archetype (3101xxx heads / 3401xxx bodies belong to
/// role 3001001, 3102xxx / 3402xxx to 3001002); Sex = 0 male, 1 female (odd face ids are male heads, even ones female).
/// </summary>
public sealed class CreationChoice
{
    public int Id { get; set; }
    public int Sex { get; set; }
    public int Group { get; set; }

    /// <summary>
    /// A body of the 0.70 tables that leaves the character bare-chested: 3401003 / 3402003 are the dock workers' shorts
    /// (TEXTURES/object/actor/body/0/3401003b00: trousers only, the torso, arms and feet on the skin texture hand.bmp). The
    /// creation screen and the ini scenes know them, but a character is never given one: they made the population's men
    /// "run around naked" (rc8, rc10 Bordeaux crowd). See <see cref="CreationData.DressedBodies"/>.
    /// </summary>
    public bool Bare { get; set; }

    public int Key => (Group << 24) | (Sex & 0xff);

    public bool Matches(CreationChoice role) => Sex == role.Sex && Group == role.Group;
}

public sealed class CreationData
{
    public List<CreationChoice> Roles { get; set; } = [];
    public List<CreationChoice> Faces { get; set; } = [];
    public List<CreationChoice> Bodies { get; set; } = [];
    public List<string> Skills { get; set; } = [];
    public List<int> Cities { get; set; } = [];

    /// <summary>Role groups, in order of first use.</summary>
    public List<int> Groups => Roles.Select(role => role.Group).Distinct().ToList();

    /// <summary>
    /// The birthplace table as sent: every city once per role group (the client filters cities by the group byte), with the
    /// description key of window/city.ini (the line after the city's name line, i.e. city id + 1) in the low byte.
    /// </summary>
    public List<(int City, int Key)> WireCities()
        => Groups.SelectMany(group => Cities.Select(city => (city, (group << 24) | ((city + 1) & 0xff)))).ToList();

    /// <summary>Birthplace for the city index the client sends (an index into <see cref="WireCities"/>).</summary>
    public int CityAt(int index)
    {
        List<(int City, int Key)> cities = WireCities();
        if (cities.Count == 0) return 0;
        return index >= 0 && index < cities.Count ? cities[index].City : cities[0].City;
    }

    public CreationChoice FaceFor(CreationChoice role) => Faces.FirstOrDefault(face => face.Matches(role)) ?? Faces[0];

    /// <summary>The starter clothes of a role (Login.ini [RoleN] BodyType): its first body that is not <see cref="CreationChoice.Bare"/>.</summary>
    public CreationChoice BodyFor(CreationChoice role)
        => Bodies.FirstOrDefault(body => body.Matches(role) && !body.Bare) ?? Bodies.FirstOrDefault(body => body.Matches(role)) ?? Bodies[0];

    /// <summary>The bodies a character of this role may be given: its clothed ones (never a <see cref="CreationChoice.Bare"/> one).</summary>
    public List<CreationChoice> DressedBodies(CreationChoice role) => Bodies.Where(body => body.Matches(role) && !body.Bare).ToList();

    /// <summary>True when <paramref name="body"/> is one of the bare-chested creation bodies.</summary>
    public bool IsBare(int body) => Bodies.Any(choice => choice.Id == body && choice.Bare);

    /// <summary>A character on a bare body goes into the starter clothes of its archetype and sex. True when it changed.</summary>
    public bool Dress(CharacterRecord character)
    {
        CreationChoice? bare = Bodies.FirstOrDefault(body => body.Id == character.Body && body.Bare);
        CreationChoice? clothes = bare == null ? null : Bodies.FirstOrDefault(body => !body.Bare && body.Sex == bare.Sex && body.Group == bare.Group);
        if (clothes == null) return false;
        character.Body = clothes.Id;
        return true;
    }
}

public sealed class GoodsDefinition
{
    public int Photo { get; set; }
    public int Price { get; set; }
    public int Heal { get; set; }
    public int Sp { get; set; }
    public bool Instant { get; set; }
    /// <summary>What an NPC shop charges when it differs from Price (0 = Price): gatherables sell at the BBO live NPC price
    /// while Price, the 0.70 base, stays the buy-back base and the market reference (docs/market-prices.md "Gatherables").</summary>
    public int ShopPrice { get; set; }
}

public sealed class ItemData
{
    public Dictionary<string, GoodsDefinition> Goods { get; set; } = [];
    public List<ItemStack> StarterItems { get; set; } = [];
    public List<ItemStack> StarterEquipment { get; set; } = [];
}

public sealed class DialogueOption
{
    public DialogueAction Action { get; set; }
    public string Text { get; set; } = "";
}

public sealed class NpcDefinition
{
    public int Id { get; set; }
    public int Scene { get; set; }
    public int Model { get; set; }
    /// <summary>Stands outside one of our own halls and offers what is inside, only shown to clients that cannot open rooms.</summary>
    public bool Doorkeeper { get; set; }
    /// <summary>Dialogue portrait id (interface/icon/&lt;Photo&gt;.tga); 0 = the model id, which has its own icon for almost every
    /// person. Set by the generator for models that reuse another id's look (NpcPortraits).</summary>
    public int Photo { get; set; }
    /// <summary>The 0.70 name ("Skill Tutor", "Gonzalezi"): the NPC's key, which quests, bots, scripts and the service checks
    /// match on. Players see &lt;see cref="Shown"/&gt; and &lt;see cref="Title"/&gt; instead (data/game/npc-names.csv, docs/npc-names.md).</summary>
    public string Name { get; set; } = "";
    /// <summary>Personal name ("Nico"; NpcNames from data/game/npc-names.csv); "" = the NPC shows its 0.70 name.</summary>
    public string PersonalName { get; set; } = "";
    /// <summary>Title shown under the personal name ("Skill Tutor"); "" = none.</summary>
    public string Title { get; set; } = "";
    /// <summary>The name players see: the personal name, else the 0.70 name.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Shown => OpenVCO.Formats.Misc.NpcNameTable.Shown(PersonalName, Name);
    /// <summary>One line for lists and links: "Nico, Skill Tutor".</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => OpenVCO.Formats.Misc.NpcNameTable.Label(PersonalName, Title, Name);
    /// <summary>In a sentence: "Nico the Skill Tutor".</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Called => OpenVCO.Formats.Misc.NpcNameTable.Called(PersonalName, Title, Name);
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public string Greeting { get; set; } = "Good day.";
    /// <summary>Heading the NPC faces (tenths of a degree, 0 = +Z, clockwise; the protocol's orient); -1 = not set (0). The
    /// 0.70 client stores no NPC facing: the generator turns each NPC toward the open street (StandingGround.OpenFacing).</summary>
    public int Facing { get; set; } = -1;
    public List<DialogueOption> Options { get; set; } = [];
    public Dictionary<int, List<string>>? Shop { get; set; }
    public int StuntCap { get; set; } = 10;
    /// <summary>Options beyond the DialogueAction set (0.70 instance envoys, arena manager, colonial ministers): raw option
    /// numbers handled by ClientSession.HandleContent070Option.</summary>
    public List<NpcOption> Extra { get; set; } = [];
    /// <summary>Ids this person also had before two entries became one; an old link or save still leads to him (GameData.FindNpc).</summary>
    public List<int> FormerIds { get; set; } = [];
    /// <summary>Key of the 2008-2009 event this NPC belongs to ("" = always there; data/game/events.json).</summary>
    public string Event { get; set; } = "";
    /// <summary>Why the server keeps this NPC out of the world ("" = shown): data/game/npc-hidden.csv, or NpcPresence (every
    /// quest it gives or takes cannot be completed in this world). Its data stays loaded; docs/npc-presence.md.</summary>
    public string Hidden { get; set; } = "";
    /// <summary>Event windows "MM-DD..MM-DD" of the quests this NPC is there for (NpcPresence): the NPC stands in the world only
    /// while one of them is open; empty = always.</summary>
    public List<string> QuestWindows { get; set; } = [];
    /// <summary>A bounty board ("combat" or "crafting", BountyBoards); "" = a person. A board opens no dialogue.</summary>
    public string Board { get; set; } = "";
    /// <summary>The room or camp of ours he belongs to, and the states in which a player finds him there (RoomCatalog).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Room { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public OpenVCO.Formats.Scenes.RoomWhen When { get; set; } = OpenVCO.Formats.Scenes.RoomWhen.Always;
    /// <summary>He sits: on the seat at his spot (SeatBoard keeps it for him), or on the ground (somebody met on an overland expedition).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Sits { get; set; }
    /// <summary>What one of our own animals carries, 0 to 4 (OwnAnimals).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int PackLoad { get; set; }
    /// <summary>One of the companies' people who is there only for a captain at that point of the story (ClientSession.RememberedAny).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public List<string> Story { get; set; } = [];
}

public sealed class NpcOption
{
    public int Option { get; set; }
    public string Text { get; set; } = "";
}

public sealed class MonsterDefinition
{
    /// <summary>Its own milliseconds between blows, taken as they are (an expedition enemy: 2000); null = the world's rule
    /// (CombatRules.MonsterAttackMilliseconds, CombatRuleSet.MonsterLivePace).</summary>
    public int? BlowEveryMs { get; set; }

    /// <summary>The bounty this monster stands for: only its holder and his party see it (BountyDirectory); null = everybody's.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Sessions.BountyTarget? Bounty { get; set; }
    /// <summary>The one copy of its scene in which it exists (an enemy of an overland expedition); 0 = in all.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int OnlyCopy { get; set; }
    /// <summary>The quests this one counts for and is a target of (a weaker foe that stands for one quest); empty = all.</summary>
    public List<int> OnlyFor { get; set; } = [];
    public bool CountsFor(int quest) => OnlyFor.Count == 0 || OnlyFor.Contains(quest);
    /// <summary>The ordinary kind whose weapon it carries when its own name says nothing (MonsterArms); "" = by its name.</summary>
    public string Kin { get; set; } = "";
    public int Id { get; set; }
    public int Scene { get; set; }
    public int Model { get; set; }
    public string Name { get; set; } = "";
    public int Level { get; set; }
    public int Hp { get; set; }
    /// <summary>Seconds before a kill in the open world returns (generated by tier and level band [estimate]; docs/content-sources.md
    /// "Land monster HP fit"); 0 = the server's World.RespawnSeconds. Instance copies and summoned adds never return.</summary>
    public int RespawnSeconds { get; set; }
    /// <summary>Upper end of the respawn: drawn between RespawnSeconds and this (gaps3 stopwatch ranges); 0 = fixed.</summary>
    public int RespawnMaxSeconds { get; set; }
    /// <summary>Kills that return before the spot stays empty until its scene has had no players for a while (a new run); 0 = no limit.</summary>
    public int RespawnLimit { get; set; }
    /// <summary>Returns inside instance copies too (the Pirate Lair's mini-bosses), until the monster named RespawnUntil dies there.</summary>
    public bool RespawnInCopies { get; set; }
    public string RespawnUntil { get; set; } = "";
    /// <summary>Seconds the corpse stays on the ground; 0 = the rule Combat.CorpseSeconds.</summary>
    public int CorpseSeconds { get; set; }
    /// <summary>Kill EXP (2005 17173 table or the gaps3 curve): paid on the kill and per hit as damage / max HP x KillExp; 0 = the
    /// old damage x (level + 1) x CombatExperiencePerDamage rule.</summary>
    public int KillExp { get; set; }
    /// <summary>What it pays of the usual vocation experience of a kill (DungeonVocation.Mark).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int VocationPercent { get; set; } = 100;
    /// <summary>AI target priority 血少: the monster turns on the lowest-HP player in reach.</summary>
    public bool TargetLowestHp { get; set; }
    /// <summary>Poison level of the 17173 table (0 = never poisons); -1 = unknown (the name rule of MonsterDebuff).</summary>
    public int PoisonLevel { get; set; } = -1;
    /// <summary>What it does beside its blows is written down where it is fought (expeditions): the name rules of MonsterDebuff leave it alone.</summary>
    public bool OwnEffects { get; set; }
    public int Attack { get; set; } = 3;
    public int Defence { get; set; }
    public int Hit { get; set; }
    public int Dodge { get; set; }
    public bool Aggressive { get; set; }
    /// <summary>One of those added in 2026-12 to fill the wilds (data/game/monster-density.json, the three hunting tasks, Jejudo): stands beside the
    /// hand-made ones of its model instead of giving way to them, and does not count where the usual strength of a level is measured
    /// (bounties, deck pirates), or more monsters in a field would make every bounty stronger or weaker.</summary>
    public bool Further { get; set; }
    public bool Flees { get; set; }
    public int Gold { get; set; }
    /// <summary>Upper end of the silver drop (2007 research ranges): the killer finds Gold..GoldMax; 0 = always Gold.</summary>
    public int GoldMax { get; set; }
    /// <summary>Loot table name in resources.json (empty: by model, else by level tier).</summary>
    public string Loot { get; set; } = "";
    /// <summary>Boss rule key (research070.json Bosses): HP waves, area damage, execute, second phase (World.TickBosses).</summary>
    public string Boss { get; set; } = "";
    /// <summary>Dormant add of the boss of this key: away until summoned (a wave or the second phase), never respawns.</summary>
    public string SummonedBy { get; set; } = "";
    /// <summary>A city guard (CityGuards): sets on notorious captains and enemies of its nation in sight, arrests instead of
    /// killing, gives no experience, silver or spoils, and attacking it turns the name pink.</summary>
    public bool Guard { get; set; }
    /// <summary>A guard of a city or dock (CityGuards town posts, docs/research/town-guards.md): where one stands, the guards take
    /// a marked captain themselves instead of the arrest on entry (ClientSession.CheckGuards).</summary>
    public bool TownGuard { get; set; }
    /// <summary>How far it strikes from (m); 0 = melee (CombatRuleSet.MeleeReach). A guard's long gun shoots from afar.</summary>
    public float Reach { get; set; }
    /// <summary>It fights beside you, but shoots at whom it can not strike: a shot in percent of its blow, up to ShotReach metres; 0 = no gun.</summary>
    public int ShotPercent { get; set; }
    public const float ShotReach = 12;
    /// <summary>Heading it stands with at spawn, tenths of a degree (0 = +Z, clockwise); -1 = none (turns as it moves).</summary>
    public int Facing { get; set; } = -1;
    /// <summary>Its own idle wander radius (m), e.g. a patrolling guard's beat (CityGuards); 0 = CombatRuleSet.MonsterWanderRadius; negative = holds its post.</summary>
    public float WanderRadius { get; set; }
    /// <summary>A patrolling town guard's loop (CityGuards patrols, World.Patrol); null = none. Set at load, not in data files.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public PatrolRoute? Patrol { get; set; }
    /// <summary>Where on its loop a patrolling guard starts and comes back after a death (m along PatrolRoute).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public float PatrolStart { get; set; }
    /// <summary>The guard a patrol's second man follows (0 = walks the loop himself).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int PatrolLeader { get; set; }
    /// <summary>A guard post placed by hand (CityGuards.Post.Hand): stands exactly there, not moved onto roomier ground at load.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HandPlaced { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }

    /// <summary>The enemy of one of our own rooms this is (RoomCatalog); null = none.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public OpenVCO.Formats.Scenes.RoomEnemy? RoomEnemy { get; private set; }

    /// <summary>The same kind of monster at an enemy's place in a room of ours: stands or walks its round, comes back only with a
    /// new copy. One with a condition is away until the condition holds (RoomDirectory).</summary>
    public MonsterDefinition At(int id, int room, OpenVCO.Formats.Scenes.RoomEnemy enemy)
    {
        var monster = (MonsterDefinition)MemberwiseClone();
        (monster.Id, monster.Scene, monster.X, monster.Y, monster.Z, monster.RoomEnemy) = (id, room, enemy.X, enemy.Y, enemy.Z, enemy);
        monster.Facing = (int)(((enemy.Facing % 360) + 360) % 360 * 10);
        monster.RespawnInCopies = false;
        monster.SummonedBy = enemy.When.IsAlways ? "" : "room:" + enemy.Id;
        monster.Boss = "";
        monster.WanderRadius = -1;
        monster.Patrol = enemy.Path.Count > 1 ? PatrolRoute.Through(room, enemy.Path) : null;
        monster.PatrolStart = 0;
        monster.PatrolLeader = 0;
        return monster;
    }
}

public sealed class BotData
{
    public List<string> Names { get; set; } = ["Anna"];
    public List<string> Lines { get; set; } = ["Good day, captain."];
    public List<int> Emotes { get; set; } = [];
}

public sealed class GameData
{
    public CreationData Creation { get; private init; } = new();
    public ItemData Items { get; private init; } = new();
    public Dictionary<int, NpcDefinition> Npcs { get; private init; } = [];
    /// <summary>The NPC with this id, or the one who took the id over (NpcDefinition.FormerIds).</summary>
    public NpcDefinition? FindNpc(int id) => Npcs.TryGetValue(id, out NpcDefinition? npc) ? npc : Npcs.Values.FirstOrDefault(n => n.FormerIds.Contains(id));
    /// <summary>The land monsters; <see cref="MonsterTable.InScene"/> gives those of one scene.</summary>
    public MonsterTable Monsters { get; private init; } = new();

    /// <summary>Load-time placement repairs of monsters (ContentFixes; the spawn report docs/spawns.md lists them).</summary>
    public IReadOnlyList<ContentFixes.PlacementFix> PlacementFixes { get; private init; } = [];
    /// <summary>The town guard posts placed and skipped at load (CityGuards, docs/research/town-guards.md).</summary>
    public CityGuards.TownReport TownGuardReport { get; private init; } = new();
    /// <summary>The guard patrols laid out at load (CityGuards patrols, docs/research/town-guards.md "Patrols").</summary>
    public CityGuards.PatrolReport PatrolReport { get; private init; } = new();
    public BotData Bots { get; private init; } = new();
    public SceneFiles Scenes { get; private init; } = null!;
    public ActionTable Actions { get; private init; } = null!;
    public GameRules Rules { get; private init; } = new();
    /// <summary>The 0.70 research import (generated research070.json; docs/content-sources.md "0.70 research import").</summary>
    public Research070Rules Research070 { get; private init; } = new();
    /// <summary>Buffs and debuffs (generated buffs.json from the client's Buffs.ini; docs/buffs.md).</summary>
    public BuffCatalog Buffs { get; private init; } = new();
    /// <summary>Item-mall and timed articles no player may obtain (hand-made no-cash-shop.json; CashShopPolicy).</summary>
    public CashShopPolicy CashShop { get; private init; } = new();
    /// <summary>The 2008-2009 events (hand-made events.json; EventDirectory runs them).</summary>
    public GameEventCatalog Events { get; private init; } = new();
    /// <summary>The climate of the cities (hand-made city-weather.json; CityWeather makes the weather of it).</summary>
    public CityWeatherRules CityWeather { get; private init; } = new();
    /// <summary>The Rare Gold jewel exchange (data/game/jewel-exchange.json, docs/research/rare-gold.md).</summary>
    public JewelExchangeCatalog JewelExchange { get; private init; } = new();
    /// <summary>English names of client string keys (generated strings.json from namelist.idres).</summary>
    public IReadOnlyDictionary<string, string> Strings { get; private init; } = new Dictionary<string, string>();
    /// <summary>City name key (CityName property) per scene group: rules.json CityNames, then the ocean map's port marks.</summary>
    public IReadOnlyDictionary<int, string> CityKeys { get; private init; } = new Dictionary<int, string>();
    /// <summary>Map name key per scene (generated scenes.json NameKey).</summary>
    public IReadOnlyDictionary<int, string> SceneNameKeys { get; private init; } = new Dictionary<int, string>();
    /// <summary>The rulers who grant titles, by NPC id (rules.json Nobility.Courts; AddNobleCourts).</summary>
    public IReadOnlyDictionary<int, NobleCourt> Courts { get; private init; } = new Dictionary<int, NobleCourt>();

    /// <summary>NPC id of the Athens Apothecary (server-made: the item mall that sold these articles is not served).</summary>
    public const int ApothecaryId = 131;

    /// <summary>Buff articles only an event gives (events.json), never a shelf: Gingerbread of the Christmas Elk Hunt.</summary>
    private static readonly HashSet<string> EventArticles = ["DJ007038"];

    /// <summary>
    /// The Athens Apothecary sells the articles whose effect is a buff (buffs.json Items: strengthening medicines, guardian
    /// spells, battle kits...). In the original game many came from the item mall: those (blessed pellets, guardian spells,
    /// practice scrolls, socket gems; data/game/no-cash-shop.json) are never sold. The NPC, its spot and the silver prices are
    /// [server].
    /// </summary>
    private static void AddApothecary(Dictionary<int, NpcDefinition> npcs, BuffCatalog buffs, ItemData items, CashShopPolicy cashShop)
    {
        if (npcs.ContainsKey(ApothecaryId)) return;
        // no item-mall or timed articles (blessed pellets, guardian spells, practice scrolls, socket gems: no-cash-shop.json)
        List<string> stock = buffs.ByItem.Keys.Where(key => key.StartsWith("DJ", StringComparison.Ordinal) && items.Goods.ContainsKey(key) && !cashShop.IsBlocked(key) && !EventArticles.Contains(key))
            .Order(StringComparer.Ordinal).Take(48).ToList();
        if (stock.Count == 0) return;
        npcs[ApothecaryId] = new NpcDefinition
        {
            Id = ApothecaryId,
            Scene = 1024001,
            // the look of the Athens Alchemist (BBO-Wiki dialogue portrait 3201110; docs/research/bbo-wiki-crossref-npc-models.md)
            Model = 3201110,
            Name = "Apothecary",
            // Behind the second Athens counter with the Tailor, facing the street
            // (0.70 market geometry, placement estimated like the three shops in npcs.json).
            X = 47.5f,
            Y = 23.28f,
            Z = -76.11f,
            Facing = 2950,
            Greeting = "Potions, spells and battle kits: each one keeps its effect on you for a while.",
            Options = [new DialogueOption { Action = DialogueAction.Trade, Text = "Trade" }, new DialogueOption { Action = DialogueAction.Bye, Text = "Bye" }],
            Shop = new Dictionary<int, List<string>> { [17] = stock },
        };
    }

    /// <summary>
    /// NPC options that open the 0.70 client's own windows (docs/systems-070.md "Window feeds"): 625 colony founding windows and 651 captain fleets on the Colonial Ministers (the NPCs
    /// with option 621); 652 the item consignment window (dlgLeaveExchange) on the Bank Clerks. Numbers [server].
    /// </summary>
    private static void AddWindowOptions(Dictionary<int, NpcDefinition> npcs)
    {
        static void Add(NpcDefinition npc, int option, string text)
        {
            if (npc.Extra.All(extra => extra.Option != option)) npc.Extra.Add(new NpcOption { Option = option, Text = text });
        }
        foreach (NpcDefinition npc in npcs.Values)
        {
            if (npc.Name == "Bank Clerk") Add(npc, 652, "Item consignment");
            if (npc.Extra.Any(extra => extra.Option == 621))
            {
                Add(npc, 625, "Found a colony (choose style and name)");
                Add(npc, 651, "Captain fleets");
            }
        }
    }

    /// <summary>
    /// The rulers who grant titles (rules.json Nobility.Courts; docs/titles-reputation.md): in 0.70 the title option (-45081)
    /// is on the menus of the kings, governors, judges and the pirate leader, not on the city officials. A ruler already in
    /// the NPC list gets the option; a missing one is placed at the 0.70 map pin. The option text is the pirate leader's
    /// "Apply for a title" (NPC50503).
    /// </summary>
    private static Dictionary<int, NobleCourt> AddNobleCourts(Dictionary<int, NpcDefinition> npcs, NobilityRules rules)
    {
        var courts = new Dictionary<int, NobleCourt>();
        foreach (NobleCourt court in rules.Courts)
        {
            NpcDefinition? npc = null;
            if (court.Npc > 0 && npcs.TryGetValue(court.Npc, out NpcDefinition? known) && known.Scene == court.Scene) npc = known;
            else if (court.Npc > 0) Log.Warn("Content", $"Court of {court.Nation}: NPC {court.Npc} is not in scene {court.Scene}; {court.Name} is not placed");
            else if (npcs.ContainsKey(court.Id)) Log.Warn("Content", $"Court of {court.Nation}: NPC id {court.Id} is taken; {court.Name} is not placed");
            else
            {
                npc = npcs[court.Id] = new NpcDefinition
                {
                    Id = court.Id,
                    Scene = court.Scene,
                    Model = court.Model,
                    Name = court.Name,
                    X = court.X,
                    Y = court.Y,
                    Z = court.Z,
                    Greeting = $"Captains of good reputation who are friends of {court.Nation} may apply here for a title.",
                    Options = [new DialogueOption { Action = DialogueAction.Bye, Text = "Goodbye" }],
                };
            }
            if (npc == null) continue;
            if (npc.Options.All(option => option.Action != DialogueAction.Nobility))
            {
                int bye = npc.Options.FindIndex(option => option.Action == DialogueAction.Bye);
                npc.Options.Insert(bye < 0 ? npc.Options.Count : bye, new DialogueOption { Action = DialogueAction.Nobility, Text = "Apply for a title" });
            }
            courts[npc.Id] = court;
        }
        return courts;
    }

    public static GameData Load(EmulatorSettings settings)
    {
        string folder = settings.Resolve("data\\game");
        RoomCatalog.Load(settings); // our own rooms and camps exist from here on, before any walk grid is read
        PropertyTable.Define(Read<List<PropertyDefinition>>(folder, "properties.json"));
        ItemData items = Read<ItemData>(folder, "items.json");
        Dictionary<int, NpcDefinition> npcs = Read<List<NpcDefinition>>(folder, "npcs.json").ToDictionary(npc => npc.Id);
        Dictionary<int, MonsterDefinition> monsters = Read<List<MonsterDefinition>>(folder, "monsters.json").ToDictionary(monster => monster.Id);
        int handNpcs = npcs.Count, handMonsters = monsters.Count, handGoods = items.Goods.Count;
        int newNpcs = GeneratedContent.MergeNpcs(settings, npcs);
        int newMonsters = GeneratedContent.MergeMonsters(settings, monsters);
        ContentFixes.HurricaneIsland(monsters.Values, npcs.Values);
        ContentFixes.IslandServices(SceneLinks.Load(settings), npcs.Values);
        ContentFixes.CretePatrols(monsters.Values);
        ContentFixes.JewelerGems(npcs);
        int newGoods = GeneratedContent.MergeGoods(settings, items.Goods);
        // pets (docs/pets.md): the Pet Merchants, the pet goods and the tamable animals, before the placement fixes below
        PetCatalog.For(settings).Install(npcs, monsters, items);
        PackAnimalCatalog.For(settings).Install(npcs);
        Log.Info("Content", $"NPCs {handNpcs} hand-made + {newNpcs} generated, monsters {handMonsters} + {newMonsters}, goods {handGoods} + {newGoods}");
        var sceneFiles = new SceneFiles(settings.ResourcePath);
        // Instance floors whose monsters are weaker than documented (InstanceDefinition.MonsterHpPercent: the BBO swing pace).
        foreach (InstanceDefinition instance in InstanceData.Load(settings, sceneFiles).Instances.Where(i => i.MonsterHpPercent is > 0 and not 100))
            foreach (MonsterDefinition monster in monsters.Values.Where(m => instance.Has(m.Scene) && m.Hp > 0))
                monster.Hp = Math.Max(1, (int)((long)monster.Hp * instance.MonsterHpPercent / 100));
        // Floor bosses set outright (InstanceDefinition.BossHp)
        foreach (InstanceDefinition instance in InstanceData.Load(settings, sceneFiles).Instances.Where(i => i.BossHp.Count > 0))
            foreach (MonsterDefinition monster in monsters.Values.Where(m => instance.Has(m.Scene) && instance.BossHp.ContainsKey(m.Name)))
                monster.Hp = instance.BossHp[monster.Name];
        var fixes = new List<ContentFixes.PlacementFix>();
        int spread = ContentFixes.SpreadStacked(monsters, fixes);
        int filled = ContentFixes.FillEmptyInstances(settings, sceneFiles, monsters, fixes);
        var snapWatch = System.Diagnostics.Stopwatch.StartNew();
        // Out of towns first, then the ground check (MonsterGround), which also sets the moved packs' feet on the ground.
        int townless = ContentFixes.KeepOutOfTowns(settings, monsters, npcs.Values, sceneFiles.IsSea, fixes);
        int snapped = ContentFixes.SnapToOpenGround(settings, monsters, sceneFiles.IsSea, fixes);
        if (spread + filled + snapped + townless > 0)
            Log.Info("Content", $"{spread} stacked monsters spread out, {filled} placed in empty instances, {snapped} moved off blocked ground or set onto it, {townless} moved out of towns ({snapWatch.ElapsedMilliseconds} ms)");
        BuffCatalog buffs = BuffCatalog.Load(settings);
        foreach (OverlandEffect effect in OverlandBook.For(settings).Effects.Effects)
            buffs.ByKey[effect.Key] = new BuffDefinition { Key = effect.Key, Debuff = effect.Debuff, Title = effect.Title, Text = effect.Text, Seconds = OverlandBook.For(settings).Effects.AfterSeconds, SecondsSource = "ours", Effects = effect.Effects };
        CashShopPolicy cashShop = CashShopPolicy.Load(settings);
        AddApothecary(npcs, buffs, items, cashShop);
        (int drawingsSold, int drawingsDropped) = RecipeBook.For(settings).PlaceDrawings(npcs.Values, RecipeBook.ObtainableElsewhere(settings));
        if (drawingsSold + drawingsDropped > 0)
            Log.Info("Content", $"{drawingsSold} drawing(s) on sale beside their articles, {drawingsDropped} sold nowhere (their recipes need no drawing)");
        GameEventCatalog events = GameEventCatalog.Load(settings);
        events.Install(settings, npcs, monsters, items);
        JewelExchangeCatalog jewelExchange = JewelExchangeCatalog.Load(settings);
        jewelExchange.Install(settings, npcs, items);
        SeaWeapons.Build(settings);
        SeaWeapons.Register(items.Goods, npcs);
        ShipFittings.Register(items.Goods);
        // the pirate bosses' own cannons stand only in seacombat.json: without this a merchant paid the 5 silver of an unknown
        // article for them, and they lost their picture when they came off the ship
        foreach (CannonDefinition cannon in SeaContent.Load(settings).Cannons)
            items.Goods.TryAdd(cannon.Name, new GoodsDefinition { Price = cannon.Price, Photo = cannon.Photo });
        foreach ((string key, int photo) in GeneratedContent.DecidedPictures(settings)) // last: every article exists now
            if (items.Goods.TryGetValue(key, out GoodsDefinition? decided)) decided.Photo = photo;
        AddWindowOptions(npcs);
        cashShop.Strip(npcs.Values, items);
        // 0.70 NPC menus (npc_menu/*.ini) and who stands in the world (docs/npc-presence.md)
        TownServices070.Apply(npcs);
        int listedHidden = NpcPresence.ApplyHiddenList(settings, npcs);
        if (listedHidden > 0) Log.Info("Content", $"{listedHidden} NPC(s) of {NpcPresence.HiddenListFile} kept out of the world");
        WorkStuntCatalog.Load(settings, buffs);
        GameRules rules = GameRules.Load(settings);
        rules.Vocation.Dungeons.Mark(monsters.Values);
        Dictionary<int, string> cityKeys = GeneratedContent.PortCityKeys(settings);
        foreach ((int scene, string key) in rules.CityNames) cityKeys[scene / 1000] = key;
        Dictionary<int, NobleCourt> courts = AddNobleCourts(npcs, rules.Nobility);
        // personal names and titles, last: every NPC exists now (docs/npc-names.md)
        int named = NpcNames.Apply(settings, npcs, events);
        if (named > 0) Log.Info("Content", $"{named} of {npcs.Count} NPCs named ({NpcNames.TablePath(settings)})");
        BountyBoards.Install(settings, npcs, sceneFiles.Exists);
        StoryMonsters.Install(settings, sceneFiles, monsters);
        RoomCatalog.Load(settings).AddMonsters(monsters);
        RoomCatalog.Load(settings).AddPeople(npcs, monsters.Values, rules.Combat);
        CompanyBook.For(settings).AddPeople(npcs);
        OverlandBook.For(settings).AddPeople(npcs, settings.World.OverlandUnfinished);
        OutfitVendors? outfits = OutfitVendors.Install(settings, npcs, items); // before anything reads the shelves
        CompanyShipBook.For(settings).AddOffers(npcs);
        // the guards last: posts and patrols keep clear of everybody who stands in a town, also of the people added above
        var townGuards = new CityGuards.TownReport();
        var patrols = new CityGuards.PatrolReport();
        int guards = CityGuards.Install(settings, SceneLinks.Load(settings), monsters, rules.Pvp, npcs, townGuards, patrols, rules.Combat);
        if (guards > 0)
        {
            // the guards stand on the same open ground as any spawn (rocks, trunks, room for the body: SnapToOpenGround)
            // (a patrol starts on its loop, which keeps to open ground already)
            var posts = monsters.Values.Where(m => m.Guard && m.Patrol == null && !m.HandPlaced).ToDictionary(m => m.Id);
            ContentFixes.SnapToOpenGround(settings, posts, sceneFiles.IsSea, fixes);
            int patrolling = patrols.Routes.Sum(r => r.Guards.Count);
            Log.Info("Content", $"{guards} city guards: {guards - townGuards.Placed - patrolling} at the suburb gates, {townGuards.Placed} in {townGuards.PlacedByScene.Count} towns ({townGuards.Skipped.Count} town posts skipped), {patrolling} on {patrols.Routes.Count} patrols ({patrols.Milliseconds:0} ms) (CityGuards)");
        }
        var data = new GameData
        {
            Courts = courts,
            RoomNames = RoomCatalog.Load(settings).Entries.Where(e => OpenVCO.Formats.Scenes.Rooms.Get(e.Room) != null).ToDictionary(e => e.Room, e => e.Name),
            Creation = Read<CreationData>(folder, "creation.json"),
            Items = items,
            Outfits = outfits,
            OffTheShelves = outfits != null ? [] : WeaponVendorTable.Read(settings).Lines.SelectMany(line => line.Items).ToHashSet(StringComparer.Ordinal),
            Npcs = npcs,
            Monsters = new MonsterTable(monsters),
            PlacementFixes = fixes,
            TownGuardReport = townGuards,
            PatrolReport = patrols,
            Bots = Read<BotData>(folder, "bots.json"),
            Scenes = sceneFiles,
            Actions = ActionTable.Load(settings.ResourcePath),
            Rules = rules,
            Research070 = Research070Rules.Load(settings),
            Buffs = buffs,
            CashShop = cashShop,
            Events = events,
            JewelExchange = jewelExchange,
            CityWeather = Read<CityWeatherRules>(folder, "city-weather.json"),
            Strings = GeneratedContent.Strings(settings),
            CityKeys = cityKeys,
            SceneNameKeys = GeneratedContent.SceneNameKeys(settings),
        };
        // Boss waves set outright (InstanceDefinition.BossSummonCount)
        foreach ((string key, int count) in InstanceData.Load(settings, sceneFiles).Instances.SelectMany(i => i.BossSummonCount))
            if (data.Research070.Boss(key) is { } boss) boss.SummonCount = count;
        ItemUse.Define(settings, data);
        DiscoveryBook.Publish(settings);
        data.ShopMadeCaps = ShopMadePrices.Of(rules.Economy, RecipeBook.For(settings), items, npcs.Values);
        // Quests nobody can complete in this world (QuestCompletability) are not offered.
        QuestBook book = QuestBook.For(settings);
        if (sceneFiles.SceneCount == 0)
        {
            // A wrong client path loads no scene: every giver would stand in a scene that "does not exist" and the check
            // below would hide the whole quest book. Hide nothing; the host decides whether to refuse to start
            // (EmbeddedServer.StartAsync, RequireClientScenes; the handbook export always refuses).
            Log.Error("Quests", $"No scene files under {settings.ResourcePath}\\ini\\scenes: the client path is wrong; quest completability not checked");
            return data;
        }
        QuestCompletability completability = QuestCompletability.Check(settings, data, book);
        book.Hide(completability.Problems);
        if (completability.Problems.Count > 0)
            Log.Info("Quests", $"{book.Hidden.Count} of {book.Quests.Count} quest(s) not offered: they cannot be completed in this world (QuestCompletability)");
        NpcPresence.ApplyQuestPurpose(data, book);
        return data;
    }

    /// <summary>
    /// The scene's map name key (resource/ini/window/map/&lt;scene&gt;.ini "name", e.g. IDName00003353 Athens City). The beta's
    /// minimap ribbon (DlgMap lblSenceName) shows the scene state's Name property [RE]; without it the label keeps its XML
    /// default, IDName00005872 "Athens Port".
    /// </summary>
    public string SceneNameKeyOf(int scene) => OpenVCO.Formats.Scenes.RoomFile.IsRoom(scene) ? RoomName(scene) : SceneNameKeys.TryGetValue(scene, out string? key) ? key : "";

    /// <summary>English names of our own rooms.</summary>
    public Dictionary<int, string> RoomNames { get; init; } = [];

    private string RoomName(int scene) => RoomNames.GetValueOrDefault(scene, "");

    /// <summary>English name of a client string key (namelist), else the key.</summary>
    public string NameOf(string key) => Strings.TryGetValue(key, out string? name) ? name : key;

    /// <summary>CityName of a scene: its own rules.json entry, else the city of its port group, else "" (open ocean).</summary>
    public string CityKeyOf(int scene)
        => Rules.CityNames.TryGetValue(scene, out string? key) ? key : CityKeys.TryGetValue(scene, out key) || CityKeys.TryGetValue(scene / 1000, out key) ? key : "";

    /// <summary>The profession outfits the merchants sell; null while the setting is off (the default).</summary>
    public OutfitVendors? Outfits { get; init; }

    /// <summary>Weapons only the optional shelves sell, while the setting is off: nobody can get one then, so the Codex and the auction
    /// search leave them out. Empty while it is on.</summary>
    public IReadOnlySet<string> OffTheShelves { get; init; } = new HashSet<string>();

    public int PhotoOf(string name) => Items.Goods.TryGetValue(name, out GoodsDefinition? goods) ? goods.Photo : 0;

    public int PriceOf(string name) => Items.Goods.TryGetValue(name, out GoodsDefinition? goods) ? goods.Price : 10;

    /// <summary>What an NPC shop charges for the article: its ShopPrice when set, else its base price.</summary>
    public int ShopPriceOf(string name) => Items.Goods.TryGetValue(name, out GoodsDefinition? goods) ? (goods.ShopPrice > 0 ? goods.ShopPrice : goods.Price) : 10;

    /// <summary>Clothes and arms made of shop goods alone: the most a merchant pays for one (ShopMadePrices).</summary>
    public IReadOnlyDictionary<string, int> ShopMadeCaps { get; private set; } = new Dictionary<string, int>();

    /// <summary>What an NPC shop pays for an ordinary article (trade goods go to the port market). A piece bought, found or
    /// given (<paramref name="fullPrice"/>, ItemStack.FullPrice) brings its usual share of the price, also where anybody could make it cheaply (ShopMadeCaps).</summary>
    public int SellBackOf(string name, bool fullPrice = false)
    {
        EconomyRules rules = Rules.Economy;
        int pays = (int)((long)PriceOf(name) * rules.SellBackPercent / 100);
        if (!fullPrice && ShopMadeCaps.TryGetValue(name, out int most)) pays = Math.Min(pays, most);
        return rules.CommandDrawingSellBack > 0 && IsCommandDrawing(name) ? Math.Min(pays, rules.CommandDrawingSellBack) : pays;
    }

    /// <summary>The drawings of the command sword, falchion, battle-axe and gun, levels 1 to 10: IDName_XDJ001009 to 1048.</summary>
    public static bool IsCommandDrawing(string name) => OpenVCO.Bots.Knowledge.MarketPriceRules.IsCommandDrawing(name);

    public int HealOf(string name) => Items.Goods.TryGetValue(name, out GoodsDefinition? goods) ? goods.Heal : 0;

    public int SpOf(string name) => Items.Goods.TryGetValue(name, out GoodsDefinition? goods) ? goods.Sp : 0;

    public bool InstantOf(string name) => Items.Goods.TryGetValue(name, out GoodsDefinition? goods) && goods.Instant;

    private static T Read<T>(string folder, string file) where T : new()
    {
        string path = Path.Combine(folder, file);
        if (!File.Exists(path)) throw new FileNotFoundException($"game data file is missing: {path}");
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), EmulatorSettings.Json) ?? new T();
    }
}
