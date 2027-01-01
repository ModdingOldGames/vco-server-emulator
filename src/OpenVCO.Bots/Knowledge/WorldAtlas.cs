using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenVCO.Bots.Util;
using OpenVCO.Formats.Misc;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Bots.Knowledge
{
    /// <summary>Scene kinds as the content pipeline names them (see docs/content-sources.md).</summary>
    public enum SceneKind
    {
        Unknown,
        City,
        Dock,
        Offshore,
        Suburb,
        Island,
        Interior,
        Instance,
        Ocean,
    }

    /// <summary>A walk-in exit or a sail link between two scenes.</summary>
    public sealed class AtlasLink
    {
        public int Id { get; set; }
        public int Scene { get; set; }
        public string Name { get; set; } = "";
        public float X { get; set; }
        public float Z { get; set; }
        public float Radius { get; set; }
        /// <summary>Sail link: taken by asking the docker to sail off, not by walking into it.</summary>
        public bool Sail { get; set; }
        public int TargetScene { get; set; }
        public float TargetX { get; set; }
        public float TargetZ { get; set; }

        public override string ToString() => $"{Name} ({Scene} -> {TargetScene})";
    }

    /// <summary>A tame place: a species of the client guide, where its marked animals live and the food that tames it.</summary>
    public sealed class AtlasTameSpot
    {
        public string Species { get; set; } = "";
        public string Name { get; set; } = "";
        public int Scene { get; set; }
        public float X { get; set; }
        public float Z { get; set; }
        public string Bait { get; set; } = "";
        public string Whistle { get; set; } = "";
        public int Tier { get; set; } = 1;
        public bool EatsMeat { get; set; }

        public override string ToString() => $"{Name} in {Scene}";
    }

    public sealed class AtlasNpc
    {
        public int Id { get; set; }
        public int Scene { get; set; }
        /// <summary>The 0.70 name ("Skill Tutor"): the key every lookup matches on (data/game/npc-names.csv keeps it).</summary>
        public string Name { get; set; } = "";
        /// <summary>Personal name players see ("Nico"); "" = the 0.70 name (docs/npc-names.md).</summary>
        public string PersonalName { get; set; } = "";
        /// <summary>Title shown under the personal name ("Skill Tutor"); "" = none.</summary>
        public string Title { get; set; } = "";
        /// <summary>The name players see.</summary>
        public string Shown => NpcNameTable.Shown(PersonalName, Name);
        /// <summary>"Nico, Skill Tutor".</summary>
        public string Label => NpcNameTable.Label(PersonalName, Title, Name);
        /// <summary>"Nico the Skill Tutor", for a sentence.</summary>
        public string Called => NpcNameTable.Called(PersonalName, Title, Name);
        public float X { get; set; }
        public float Z { get; set; }
        /// <summary>Dialogue option names ("Trade", "Sail", "Bank", ...).</summary>
        public HashSet<string> Options { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Shop shelves: view id -> item keys.</summary>
        public Dictionary<int, List<string>> Shop { get; } = new Dictionary<int, List<string>>();

        public bool Sells(string item) => Shop.Values.Any(list => list.Contains(item));

        public override string ToString() => $"{Name} #{Id} in {Scene}";
    }

    public sealed class AtlasMonster
    {
        public int Id { get; set; }
        public int Scene { get; set; }
        public string Name { get; set; } = "";
        public int Level { get; set; }
        public int Hp { get; set; }
        public int Attack { get; set; }
        public bool Aggressive { get; set; }
        public float X { get; set; }
        public float Z { get; set; }
        /// <summary>The model and own loot table (the server's Gameplay.LootFor: own table, else the model's).</summary>
        public int Model { get; set; }
        public string Loot { get; set; } = "";
    }

    public sealed class AtlasSeaNpc
    {
        public int Id { get; set; }
        public int Scene { get; set; }
        public string Name { get; set; } = "";
        public int Level { get; set; }
        public float X { get; set; }
        public float Z { get; set; }
    }

    /// <summary>A cannonball kind (seanpcs.json Ammunition): multipliers of a volley's damage to hull, sails and crew.</summary>
    public sealed class AtlasAmmunition
    {
        public string Name { get; set; } = "";
        public double Hull { get; set; }
        public double Sail { get; set; }
        public double Sailor { get; set; }
    }

    /// <summary>Pirate waters of a sea instance (seacombat.json Instances): where sea hunters farm fleets and bosses.</summary>
    public sealed class AtlasSeaGround
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public int Scene { get; set; }
        /// <summary>Sea Battle level the server asks for at the edge of the waters.</summary>
        public int MinLevel { get; set; }
        /// <summary>A sea battlefield (seacombat.json "Battlefields"): Scene is the battlefield's sea scene, reached only by
        /// stopping in the entrance's anchor mark at (EntranceX, EntranceZ) on the world map EntranceMap; 0 for an instance.</summary>
        public int EntranceMap { get; set; }
        public float EntranceX { get; set; }
        public float EntranceZ { get; set; }
        /// <summary>The pirate ships of a battlefield entrance ("Crete Peg Leg Armed Ship": the battlefield's prefix, the rank's
        /// name and the battlefield's kind), for quests that ask for ships of a class.</summary>
        public List<string> ShipNames { get; } = new List<string>();
    }

    /// <summary>A gathering district (mining, timber, agriculture) or fishing ground.</summary>
    public sealed class AtlasNode
    {
        // Old catalogues inferred timber from ordinary dock scenery and Venice
        // City stalls. Keep explicit districts, Beirut Dock and island beaches.
        public static bool IsObsoleteTimber(int scene, string id, string skill)
            => skill == "SKILL_LUMBER" && id == $"{scene}-wood" &&
                (scene == 1022001 || (scene >= 1000000 && scene < 1500000 && scene % 1000 == 2 && scene != 1030002));

        public string Id { get; set; } = "";
        public int Scene { get; set; }
        public string Name { get; set; } = "";
        public string Skill { get; set; } = "";
        /// <summary>Any one of these tools is needed (empty = none).</summary>
        public List<string> Tools { get; } = new List<string>();
        public float X { get; set; }
        public float Z { get; set; }
        public float Reach { get; set; } = 25f;
        /// <summary>What it yields (item key, material level 1..): the harvest autopilot stores these.</summary>
        public List<(string Item, int Level)> Yields { get; } = new List<(string, int)>();
    }

    /// <summary>A gathering skill's own recipe (WorldAtlas.ProcessOf): Mining smelts ore, Lumber saws logs.</summary>
    public sealed class AtlasProcess
    {
        public string Skill { get; set; } = "";
        public int Level { get; set; } = 1;
        public List<(string Item, int Amount)> Inputs { get; } = new List<(string, int)>();
    }

    /// <summary>A quest of the server's quest book (hand-made data/game/quests.json + generated), as far as bots need it.</summary>
    public sealed class AtlasQuest
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Category { get; set; } = "";
        public int Giver { get; set; }
        public int Target { get; set; }
        public string TargetName { get; set; } = "";
        public string Item { get; set; } = "";
        public int Scene { get; set; }
        public int Count { get; set; } = 1;
        public List<int> Prerequisites { get; } = new List<int>();
        public List<int> PrerequisiteAny { get; } = new List<int>();
        public bool Gated { get; set; }
        public int Next { get; set; }
        /// <summary>A Kill step's articles to bring along (0.70 742 "kill 1 Turtle ... collect 5 Crab Pincers"): monster loot.</summary>
        public List<(string Item, int Amount)> Collect { get; } = new List<(string Item, int Amount)>();
        /// <summary>A Kill step's several kinds of prey and how many of each (0.70 744 "10 Pheasants and 10 Red Foxes"); empty
        /// when TargetName alone is hunted.</summary>
        public List<(string Name, int Amount)> Targets { get; } = new List<(string Name, int Amount)>();
        /// <summary>What a Bring step hands in: its Requires, else Count of its Item.</summary>
        public List<(string Item, int Amount)> Needs { get; } = new List<(string Item, int Amount)>();
        /// <summary>Sailors the quest wants aboard when it is handed in (0.70 751 "recruit 50 sailors").</summary>
        public int Sailors { get; set; }
        /// <summary>The quest's skill (a Skill step's skill or stunt key, e.g. SKILL_HAND, US_HOOK).</summary>
        public string Skill { get; set; } = "";
        /// <summary>Silver the step takes when it is handed in (a story purchase: 0.70 5280600 "sold ... for 10000 silver coins").</summary>
        public int Fee { get; set; }
        /// <summary>Top profession level of the task (0: none).</summary>
        public int MaxLevel { get; set; }
        /// <summary>A story step (Category "Story"): its people live in several ports, so its errands may sail.</summary>
        public bool Story => Category == "Story";

        /// <summary>Where the quest is handed in: the giver for Kill/Visit/Earn/Skill/Rank, else the target (the server's ReturnTo).</summary>
        public int ReturnTo => Kind is "Kill" or "Visit" or "Earn" or "Skill" or "Rank" or "Level" or "Learn" or "Deposit" ? Giver : Target != 0 ? Target : Giver;

        public override string ToString() => $"{Id} {Name} ({Kind})";
    }

    /// <summary>A port's trade-goods market (economy.json): produced goods with their local buy price, world-map position.</summary>
    public sealed class AtlasMarket
    {
        public string Place { get; set; } = "";
        public List<int> Groups { get; } = new List<int>();
        /// <summary>The port's own scenes where it shares its group with others (New World), else empty.</summary>
        public List<int> Scenes { get; } = new List<int>();
        public bool Is(int port) => Scenes.Count > 0 ? Scenes.Contains(port) : Groups.Contains(port);
        /// <summary>World map the position is on (1000001 west: Europe, Africa, Atlantic; 1000003 east: Asia, Pacific). On the
        /// west map +X is west and -Z is north (London lies at larger X and smaller Z than Athens).</summary>
        public int Map { get; set; }
        public float X { get; set; }
        public float Z { get; set; }
        public Dictionary<string, int> Produces { get; } = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    public sealed class AtlasScene
    {
        public int Id { get; set; }
        public SceneKind Kind { get; set; }
        public string Name { get; set; } = "";
        public string Place { get; set; } = "";
        public float SpawnX { get; set; }
        public float SpawnZ { get; set; }
    }

    /// <summary>One step of a route: be in Scene, then take Link (null on the last step).</summary>
    public sealed class RouteStep
    {
        public RouteStep(int scene, AtlasLink? link)
        {
            Scene = scene;
            Link = link;
        }

        public int Scene { get; }
        public AtlasLink? Link { get; }

        public override string ToString() => Link == null ? Scene.ToString() : $"{Scene} via {Link.Name}";
    }

    /// <summary>
    /// What a seasoned player knows about the world beyond the current scene: the exits of every scene (the minimap marks),
    /// which service NPC stands where, what the traders stock, where monsters of which level live and where pirates sail.
    /// Loaded from the emulator's data/game folder (hand-made files win over data/game/generated, with the same merge rules
    /// as the server), so bots plan with the same world the server runs. Read-only after loading; share one instance.
    /// </summary>
    public sealed class WorldAtlas
    {
        private const float SameSpot = 6f;
        private const float SameLinkSpot = 4f;

        private readonly Dictionary<int, List<AtlasLink>> _linksByScene = new Dictionary<int, List<AtlasLink>>();

        public List<AtlasLink> Links { get; } = new List<AtlasLink>();
        public List<AtlasNpc> Npcs { get; } = new List<AtlasNpc>();
        public List<AtlasMonster> Monsters { get; } = new List<AtlasMonster>();
        public List<AtlasSeaNpc> SeaNpcs { get; } = new List<AtlasSeaNpc>();
        public List<AtlasSeaGround> SeaGrounds { get; } = new List<AtlasSeaGround>();
        public List<AtlasNode> Nodes { get; } = new List<AtlasNode>();
        public Dictionary<int, AtlasScene> Scenes { get; } = new Dictionary<int, AtlasScene>();
        public Dictionary<int, AtlasQuest> Quests { get; } = new Dictionary<int, AtlasQuest>();
        public float UseRange { get; private set; } = 6f;

        /// <summary>Problems while loading (missing or unreadable files).</summary>
        public List<string> Problems { get; } = new List<string>();

        public static WorldAtlas Empty() => new WorldAtlas();

        /// <summary>Loads from a data/game folder (the one holding npcs.json and generated/). generatedFolder: the ContentGen
        /// set under it - "generated" (0.70 client) or "generated-121" (beta 1.21), see OpenVCO.Formats.ClientVersion.</summary>
        public static WorldAtlas Load(string dataFolder, string generatedFolder = "generated")
        {
            var atlas = new WorldAtlas();
            string generated = Path.Combine(dataFolder, generatedFolder);
            if (!Directory.Exists(generated)) generated = Path.Combine(dataFolder, "generated");
            atlas.LoadScenes(Path.Combine(generated, "scenes.json"));
            atlas.LoadLinks(Path.Combine(dataFolder, "scenelinks.json"), Path.Combine(generated, "scenelinks.json"));
            atlas.LoadRooms(Path.Combine(dataFolder, "rooms"));
            atlas.LoadFloors(Path.Combine(dataFolder, "instances.json"));
            atlas.LoadNpcs(Path.Combine(dataFolder, "npcs.json"), Path.Combine(generated, "npcs.json"));
            atlas.LoadBoards(Path.Combine(dataFolder, "bounty-boards.json"));
            atlas.LoadNpcNames(Path.Combine(dataFolder, NpcNameTable.FileName));
            atlas.LoadMonsters(Path.Combine(dataFolder, "monsters.json"), Path.Combine(generated, "monsters.json"));
            atlas.LoadSeaNpcs(Path.Combine(dataFolder, "seanpcs.json"));
            atlas.LoadSeaGrounds(Path.Combine(dataFolder, "seacombat.json"));
            atlas.LoadNodes(Path.Combine(generated, "resources.json"));
            atlas.LoadStrings(Path.Combine(generated, "strings.json"));
            atlas.LoadPrices(Path.Combine(dataFolder, "items.json"));
            atlas.LoadPrices(Path.Combine(generated, "items.json"));
            atlas.LoadWeapons(Path.Combine(dataFolder, "itemprops.json"));
            atlas.LoadMaterials(Path.Combine(generated, "resources.json"));
            atlas.LoadProcessing(Path.Combine(generated, "recipes.json"));
            atlas.LoadQuests(Path.Combine(dataFolder, "quests.json"));
            atlas.LoadQuests(Path.Combine(generated, "quests.json"));
            atlas.LoadMarkets(Path.Combine(generated, "economy.json"));
            atlas.LoadPets(Path.Combine(dataFolder, "pets.json"));
            atlas.AddLandings();
            atlas.LoadGuards(Path.Combine(generated, "guards.json"));
            foreach (AtlasLink link in atlas.Links)
            {
                if (!atlas._linksByScene.TryGetValue(link.Scene, out List<AtlasLink>? list))
                    atlas._linksByScene[link.Scene] = list = new List<AtlasLink>();
                list.Add(link);
            }
            return atlas;
        }

        // ---- queries ----------------------------------------------------------------------------------------------------

        public IReadOnlyList<AtlasLink> LinksFrom(int scene)
            => _linksByScene.TryGetValue(scene, out List<AtlasLink>? list) ? (IReadOnlyList<AtlasLink>)list : Array.Empty<AtlasLink>();

        public SceneKind KindOf(int scene)
        {
            if (Scenes.TryGetValue(scene, out AtlasScene? info) && info.Kind != SceneKind.Unknown) return info.Kind;
            return GuessKind(scene);
        }

        /// <summary>Kind from the id pattern (xx001 city, xx002 dock, xx003 offshore, xx999 suburb, 1000xxx ocean).</summary>
        public static SceneKind GuessKind(int scene)
        {
            if (scene / 1000 == 1000) return SceneKind.Ocean;
            // the rooms of our own are numbered one after the other: 1990003 is a house, no sea
            if (RoomFile.IsRoom(scene)) return SceneKind.Interior;
            switch (scene % 1000)
            {
                case 1: return SceneKind.City;
                case 2: return SceneKind.Dock;
                case 3: return SceneKind.Offshore;
                case 999: return SceneKind.Suburb;
                case 4:
                case 6:
                case 7: return SceneKind.Interior;
                default: return SceneKind.Unknown;
            }
        }

        public static bool IsSeaKind(SceneKind kind) => kind == SceneKind.Offshore || kind == SceneKind.Ocean;

        /// <summary>
        /// A scene whose guards take a marked captain (server PvpRules.Guarded with its default safe and haven groups): the
        /// cities and docks (xx001/xx002, the second town scenes xx011/xx012), not the prologue and test copies (1900, 1999),
        /// and not Tortue (1521) for a pirate. Where town guards stand (server CityGuards) they set on him on sight, elsewhere the
        /// gate guards arrest him on entry: a marked bot keeps out of both (docs/research/town-guards.md).
        /// </summary>
        public static bool GuardedTown(int scene, bool pirate)
        {
            // the suburbs have guards too, but only at their gates: GuardedGate
            int group = scene / 1000;
            // nor the high seas (1000001 only ends like a city)
            if (group == 1000 || group == 1900 || group == 1999 || (pirate && group == 1521)) return false;
            int suffix = scene % 1000;
            return suffix == 1 || suffix == 2 || suffix == 11 || suffix == 12;
        }

        /// <summary>Where guards stand (server CityGuards): the posts of guards.json, and the four of a suburb gate without one.
        /// Spread: how far from the point they may stand. Patrols are not here: they are only known by sight.</summary>
        public IReadOnlyList<(float X, float Z, float Spread)> GuardPosts(int scene)
            => _guardPosts.TryGetValue(scene, out var posts) ? posts : (IReadOnlyList<(float, float, float)>)Array.Empty<(float, float, float)>();

        /// <summary>A suburb whose guards stand where one walks in: they shoot a marked captain before he has taken ten steps.</summary>
        public bool GuardedGate(int scene) => _guardedGates.Contains(scene);

        private readonly Dictionary<int, List<(float X, float Z, float Spread)>> _guardPosts = new Dictionary<int, List<(float X, float Z, float Spread)>>();
        private readonly HashSet<int> _guardedGates = new HashSet<int>();

        private void LoadGuards(string path)
        {
            if (!(Read(path) is Dictionary<string, object?> root)) return;
            void Add(int scene, float x, float z, float spread)
            {
                int group = scene / 1000;
                if (group == 1900 || group == 1999 || group == 1521) return; // server PvpRules.SafeGroups and PirateHavenGroups
                if (!_guardPosts.TryGetValue(scene, out var posts)) _guardPosts[scene] = posts = new List<(float X, float Z, float Spread)>();
                posts.Add((x, z, spread));
            }
            var surveyed = new HashSet<int>();
            if (root.TryGetValue("Surveyed", out object? list) && list is List<object?> scenes)
                foreach (object? scene in scenes) surveyed.Add(Convert.ToInt32(scene, CultureInfo.InvariantCulture));
            if (root.TryGetValue("Posts", out object? rows) && rows is List<object?> all)
                foreach (object? row in all)
                    if (row is Dictionary<string, object?> post) Add(post.Int("Scene"), (float)post.Num("X"), (float)post.Num("Z"), Math.Max(0f, (float)post.Num("WanderRadius")));
            // the server's own guess for the suburbs without such a post (CityGuards.Install, step 2)
            foreach (var gate in Links.Where(link => !link.Sail && (link.Scene % 1000 == 1 || link.Scene % 1000 == 2) && link.TargetScene == link.Scene / 1000 * 1000 + 999
                         && link.Name.IndexOf("Suburb", StringComparison.OrdinalIgnoreCase) >= 0 && !surveyed.Contains(link.TargetScene)).GroupBy(link => link.TargetScene))
            {
                AtlasLink first = gate.OrderBy(link => link.Scene).First();
                Add(first.TargetScene, first.TargetX, first.TargetZ, 18f);
            }
            foreach (AtlasLink link in Links.Where(link => !link.Sail && link.TargetScene % 1000 == 999))
                if (GuardPosts(link.TargetScene).Any(post => Math.Sqrt((post.X - link.TargetX) * (post.X - link.TargetX) + (post.Z - link.TargetZ) * (post.Z - link.TargetZ)) < post.Spread + 25))
                    _guardedGates.Add(link.TargetScene);
        }

        /// <summary>Athens Prison (server PvpRules.PrisonScene): only the guards take anybody in.</summary>
        public const int PrisonScene = 1024005;

        public string NameOf(int scene) => Scenes.TryGetValue(scene, out AtlasScene? info) && info.Name.Length > 0 ? info.Name : scene.ToString();

        /// <summary>The scene group the six New World ports share: each scene of it is a port of its own.</summary>
        public const int NewWorldGroup = 1603;

        /// <summary>The port of a scene: its scene group (Athens = 1024), in the New World the scene itself (Seward = 1603001).</summary>
        /// A room of our own belongs to the port its door is in (the Astrolabe Society's house: Lisbon).
        public static int PortOf(int scene) => scene / 1000 == NewWorldGroup ? scene
            : RoomFile.IsRoom(scene) && RoomDoors.TryGetValue(scene, out int door) ? PortOf(door) : scene / 1000;

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, int> RoomDoors = new System.Collections.Concurrent.ConcurrentDictionary<int, int>();

        public IEnumerable<AtlasNpc> NpcsIn(int scene) => Npcs.Where(npc => npc.Scene == scene);

        /// <summary>NPCs in a port group (any scene of it) offering an option.</summary>
        public IEnumerable<AtlasNpc> NpcsOffering(string option, int? port = null)
            => Npcs.Where(npc => npc.Options.Contains(option) && (port == null || PortOf(npc.Scene) == port.Value));

        public IEnumerable<AtlasNpc> Shops(int shopView, int? port = null)
            => Npcs.Where(npc => npc.Shop.ContainsKey(shopView) && npc.Shop[shopView].Count > 0 && (port == null || PortOf(npc.Scene) == port.Value));

        /// <summary>
        /// Shortest route (fewest links, then shortest walk) from one scene to another over walk-in exits and sail links.
        /// Returns the steps including the final scene, or null when unreachable. Sail links are only used when allowed.
        /// </summary>
        public List<RouteStep>? Route(int from, int to, bool allowSea = true) => Route(from, to, allowSea, null);

        /// <summary><see cref="Route(int, int, bool)"/> that never passes through (or ends in) a scene &lt;paramref name="avoid"/&gt; rejects;
        /// the start itself is never avoided.</summary>
        public List<RouteStep>? Route(int from, int to, bool allowSea, Func<int, bool>? avoid)
        {
            if (from == to) return new List<RouteStep> { new RouteStep(to, null) };
            var previous = new Dictionary<int, AtlasLink>();
            var queue = new Queue<int>();
            queue.Enqueue(from);
            var seen = new HashSet<int> { from };
            while (queue.Count > 0)
            {
                int scene = queue.Dequeue();
                foreach (AtlasLink link in LinksFrom(scene))
                {
                    if (link.TargetScene <= 0 || seen.Contains(link.TargetScene)) continue;
                    if (!allowSea && (link.Sail || IsSeaKind(KindOf(link.TargetScene)))) continue;
                    if (avoid != null && avoid(link.TargetScene)) continue;
                    if (ClosedFloor(scene, link.TargetScene, to)) continue;
                    seen.Add(link.TargetScene);
                    previous[link.TargetScene] = link;
                    if (link.TargetScene == to) return Build(from, to, previous);
                    queue.Enqueue(link.TargetScene);
                }
            }
            return null;
        }

        /// <summary>A team instance is entered on its first floor and never crossed to somewhere else: its other gates let nobody in, and
        /// deeper floors are no way out (Cruz to the Rain Forest Relic led through Grave City).</summary>
        private bool ClosedFloor(int scene, int target, int to)
        {
            if (!_floors.TryGetValue(target, out var floor) || floor.Index == 0) return false;
            if (!_floors.TryGetValue(scene, out var here) || here.Instance != floor.Instance) return true;
            return floor.Index > here.Index && !(_floors.TryGetValue(to, out var goal) && goal.Instance == floor.Instance);
        }

        private readonly Dictionary<int, (string Instance, int Index)> _floors = new Dictionary<int, (string Instance, int Index)>();

        private void LoadFloors(string path)
        {
            if (!File.Exists(path)) return;
            foreach (object? item in Items(Read(path), "Instances"))
            {
                // the shared floors are open dungeons too, and where every floor has its own door outside (Hurricane Island) that is the way
                if (!(item is Dictionary<string, object?> instance) || instance.Bool("SharedFloors")) continue;
                List<int> floors = MiniJson.AsList(instance.Get("Floors")).OfType<double>().Select(scene => (int)scene).ToList();
                if (!Links.Any(link => floors.Contains(link.Scene) && floors.Contains(link.TargetScene))) continue;
                for (int i = 0; i < floors.Count; i++) _floors[floors[i]] = (instance.Str("Key"), i);
            }
        }

        private static List<RouteStep> Build(int from, int to, Dictionary<int, AtlasLink> previous)
        {
            var steps = new List<RouteStep> { new RouteStep(to, null) };
            int scene = to;
            while (scene != from)
            {
                AtlasLink link = previous[scene];
                steps.Insert(0, new RouteStep(link.Scene, link));
                scene = link.Scene;
            }
            return steps;
        }

        /// <summary>The walk-in "go ashore" link of an offshore scene, if the port has one.</summary>
        public AtlasLink? AshoreLink(int offshoreScene)
            => LinksFrom(offshoreScene).FirstOrDefault(link => !link.Sail && !IsSeaKind(KindOf(link.TargetScene)));

        /// <summary>The ocean-side link that leads to a port's offshore scene.</summary>
        public AtlasLink? OceanEntryTo(int port)
            => Links.FirstOrDefault(link => KindOf(link.Scene) == SceneKind.Ocean && PortOf(link.TargetScene) == port);

        // ---- loading ----------------------------------------------------------------------------------------------------

        private object? Read(string path)
        {
            if (!File.Exists(path))
            {
                Problems.Add("missing " + path);
                return null;
            }
            try
            {
                return MiniJson.Parse(File.ReadAllText(path));
            }
            catch (Exception exception) when (exception is IOException || exception is FormatException || exception is UnauthorizedAccessException)
            {
                Problems.Add($"{path}: {exception.Message}");
                return null;
            }
        }

        private static List<object?> Items(object? root, string key)
        {
            if (root is List<object?> list) return list;
            return root is Dictionary<string, object?> obj ? MiniJson.AsList(obj.Get(key)) : new List<object?>();
        }

        private void LoadQuests(string path)
        {
            if (!File.Exists(path)) return;
            foreach (object? item in Items(Read(path), "Quests"))
            {
                if (!(item is Dictionary<string, object?> q)) continue;
                int id = q.Int("Id");
                if (id <= 0 || Quests.ContainsKey(id)) continue;
                var quest = new AtlasQuest
                {
                    Id = id, Name = q.Str("Name"), Kind = q.Str("Kind"), Category = q.Str("Category"), Giver = q.Int("Giver"), Target = q.Int("Target"),
                    TargetName = q.Str("TargetName"), Item = q.Str("Item"), Scene = q.Int("Scene"), Count = Math.Max(1, q.Int("Count")), Next = q.Int("Next"),
                };
                foreach (object? p in MiniJson.AsList(q.Get("Prerequisites"))) if (p is double d) quest.Prerequisites.Add((int)d);
                foreach (object? p in MiniJson.AsList(q.Get("PrerequisiteAny"))) if (p is double d) quest.PrerequisiteAny.Add((int)d);
                quest.Sailors = q.Int("Sailors");
                quest.Skill = q.Str("Skill");
                quest.Fee = q.Int("Fee");
                quest.MaxLevel = q.Int("MaxLevel");
                foreach (object? r in MiniJson.AsList(q.Get("Requires")))
                {
                    if (!(r is Dictionary<string, object?> need) || need.Str("Name").Length == 0) continue;
                    if (quest.Kind == "Kill") quest.Collect.Add((need.Str("Name"), Math.Max(1, need.Int("Amount"))));
                    else if (quest.Kind == "Bring") quest.Needs.Add((need.Str("Name"), Math.Max(1, need.Int("Amount"))));
                }
                if (quest.Kind == "Bring" && quest.Needs.Count == 0 && quest.Item.Length > 0) quest.Needs.Add((quest.Item, quest.Count));
                foreach (object? t in MiniJson.AsList(q.Get("Targets")))
                    if (t is Dictionary<string, object?> target && target.Str("Name").Length > 0) quest.Targets.Add((target.Str("Name"), Math.Max(1, target.Int("Amount"))));
                quest.Gated = q.Str("Event").Length > 0 || (quest.Kind != "Kill" && quest.Kind != "Bring" && MiniJson.AsList(q.Get("Requires")).Count > 0)
                    || (q.Get("MinSkills") is Dictionary<string, object?> skills && skills.Count > 0) || (q.Get("MinAnySkill") is Dictionary<string, object?> any && any.Count > 0) || q.Int("MinWeapon") > 1 || q.Int("WaitDays") > 0
                    || q.Get("Repeatable") is true;
                Quests[id] = quest;
            }
        }

        private void LoadScenes(string path)
        {
            foreach (object? item in Items(Read(path), "Scenes"))
            {
                if (!(item is Dictionary<string, object?> s)) continue;
                var scene = new AtlasScene
                {
                    Id = s.Int("Id"),
                    Name = s.Str("Name"),
                    Place = s.Str("Place"),
                    SpawnX = (float)s.Num("SpawnX"),
                    SpawnZ = (float)s.Num("SpawnZ"),
                    Kind = Enum.TryParse(s.Str("Kind"), true, out SceneKind kind) ? kind : SceneKind.Unknown,
                };
                if (scene.Id > 0) Scenes[scene.Id] = scene;
            }
        }

        private static AtlasLink ToLink(Dictionary<string, object?> l) => new AtlasLink
        {
            Id = l.Int("Id"),
            Scene = l.Int("Scene"),
            Name = l.Str("Name"),
            X = (float)l.Num("X"),
            Z = (float)l.Num("Z"),
            Radius = (float)l.Num("Radius"),
            Sail = l.Bool("Sail"),
            TargetScene = l.Int("TargetScene"),
            TargetX = (float)l.Num("TargetX"),
            TargetZ = (float)l.Num("TargetZ"),
        };

        private void LoadLinks(string handPath, string generatedPath)
        {
            object? handRoot = Read(handPath);
            if (handRoot is Dictionary<string, object?> handObject && handObject.Get("UseRange") is double range) UseRange = (float)range;
            var ids = new HashSet<int>();
            foreach (object? item in Items(handRoot, "Links"))
            {
                if (!(item is Dictionary<string, object?> l)) continue;
                AtlasLink link = ToLink(l);
                if (link.Id <= 0 || link.Scene <= 0 || !ids.Add(link.Id)) continue;
                Links.Add(link);
            }
            var hand = Links.ToList();
            var pairs = new HashSet<(int, int)>(hand.Select(link => (link.Scene, link.TargetScene)));
            foreach (object? item in Items(Read(generatedPath), "Links"))
            {
                if (!(item is Dictionary<string, object?> l)) continue;
                AtlasLink link = ToLink(l);
                if (link.Id <= 0 || link.Scene <= 0 || ids.Contains(link.Id) || pairs.Contains((link.Scene, link.TargetScene))) continue;
                if (hand.Any(h => h.Scene == link.Scene && Distance(h.X, h.Z, link.X, link.Z) <= SameLinkSpot)) continue;
                Links.Add(link);
                ids.Add(link.Id);
            }
        }

        /// <summary>First id of the doors and exits of rooms (server RoomCatalog.FirstLink).</summary>
        public const int FirstRoomLink = 880000;

        /// <summary>
        /// The doors and exits of the rooms of our own (data/game/rooms), numbered as the server numbers them (RoomCatalog.AddLinks:
        /// by room, the door before the exits). Without them no way led to the people of a company's house.
        /// </summary>
        private void LoadRooms(string folder)
        {
            string list = Path.Combine(folder, "rooms.json");
            if (!File.Exists(list)) return;
            var files = new Dictionary<int, RoomFile>();
            foreach (string path in Directory.GetFiles(folder, "*" + RoomFile.Extension, SearchOption.AllDirectories))
                try { RoomFile file = RoomFile.Parse(File.ReadAllLines(path)); files[file.Room] = file; }
                catch (Exception e) when (e is FormatException || e is IOException || e is UnauthorizedAccessException) { Problems.Add(path + ": " + e.Message); }
            var entries = new SortedDictionary<int, Dictionary<string, object?>>();
            foreach (object? item in Items(Read(list), "Rooms"))
                if (item is Dictionary<string, object?> entry && !entries.ContainsKey(entry.Int("Room"))) entries[entry.Int("Room")] = entry;
            int id = FirstRoomLink;
            foreach (KeyValuePair<int, Dictionary<string, object?>> pair in entries)
            {
                if (!files.TryGetValue(pair.Key, out RoomFile? room) || room.IsCamp) continue;
                var door = pair.Value.Get("Door") as Dictionary<string, object?>;
                var way = pair.Value.Get("Outside") as Dictionary<string, object?> ?? door;
                var exits = pair.Value.Get("Exits") as Dictionary<string, object?>;
                if (door != null)
                {
                    AtlasLink link = ToLink(door);
                    link.Id = id++;
                    link.TargetScene = pair.Key;
                    if (room.Place("entrance") is { } entrance) (link.TargetX, link.TargetZ) = (entrance.X, entrance.Z);
                    if (link.Name.Length == 0) link.Name = pair.Value.Str("Name");
                    Links.Add(link);
                    RoomDoors[pair.Key] = link.Scene;
                }
                foreach (RoomPlace exit in room.Places.Where(p => p.IsExit))
                {
                    var to = exits?.Get(exit.Name) as Dictionary<string, object?> ?? way;
                    var link = new AtlasLink { Id = id++, Scene = pair.Key, Name = "Exit", X = exit.X, Z = exit.Z, Radius = exit.Radius };
                    if (to == null) continue;
                    link.TargetScene = to.Int("Scene");
                    link.TargetX = (float)to.Num("X");
                    link.TargetZ = (float)to.Num("Z");
                    Links.Add(link);
                }
                if (!Scenes.ContainsKey(pair.Key)) Scenes[pair.Key] = new AtlasScene { Id = pair.Key, Name = pair.Value.Str("Name"), Kind = SceneKind.Interior };
            }
        }

        /// <summary>
        /// Sailing back from an offshore scene without a walk-in "go ashore" exit lands at the docker that sailed off
        /// (the server's sail-back rule; the client asks for it with /land). Model it as a virtual link with a negative id.
        /// </summary>
        private void AddLandings()
        {
            foreach (AtlasLink sail in Links.Where(link => link.Sail && link.TargetScene > 0).ToList())
            {
                int offshore = sail.TargetScene;
                bool walkIn = Links.Any(link => link.Scene == offshore && !link.Sail && link.TargetScene > 0 && !IsSeaKind(KindOf(link.TargetScene)));
                if (walkIn || Links.Any(link => link.Id == -sail.Id)) continue;
                Links.Add(new AtlasLink
                {
                    Id = -sail.Id,
                    Scene = offshore,
                    Name = "Come ashore",
                    X = sail.TargetX,
                    Z = sail.TargetZ,
                    Sail = true,
                    TargetScene = sail.Scene,
                    TargetX = sail.X,
                    TargetZ = sail.Z,
                });
            }
        }

        private static AtlasNpc ToNpc(Dictionary<string, object?> n)
        {
            var npc = new AtlasNpc
            {
                Id = n.Int("Id"),
                Scene = n.Int("Scene"),
                Name = n.Str("Name"),
                PersonalName = n.Str("PersonalName"),
                Title = n.Str("Title"),
                X = (float)n.Num("X"),
                Z = (float)n.Num("Z"),
            };
            foreach (object? option in MiniJson.AsList(n.Get("Options")))
                if (option is Dictionary<string, object?> o) npc.Options.Add(o.Str("Action"));
            // Findings Authentication (ClientSession.AuthenticateDiscoveriesOption 690) marks the authenticators
            foreach (object? extra in MiniJson.AsList(n.Get("Extra")))
                if (extra is Dictionary<string, object?> e && e.Int("Option") == 690) npc.Options.Add("Authenticate");
            if (n.Get("Shop") is Dictionary<string, object?> shop)
            {
                foreach (KeyValuePair<string, object?> shelf in shop)
                {
                    if (!int.TryParse(shelf.Key, out int view)) continue;
                    npc.Shop[view] = MiniJson.AsList(shelf.Value).Select(x => x as string ?? "").Where(x => x.Length > 0).ToList();
                }
            }
            return npc;
        }

        private void LoadNpcs(string handPath, string generatedPath)
        {
            var ids = new HashSet<int>();
            foreach (object? item in Items(Read(handPath), "Npcs"))
                if (item is Dictionary<string, object?> n && ToNpc(n) is AtlasNpc npc && ids.Add(npc.Id)) Npcs.Add(npc);
            var hand = Npcs.ToList();
            foreach (object? item in Items(Read(generatedPath), "Npcs"))
            {
                if (!(item is Dictionary<string, object?> n)) continue;
                AtlasNpc npc = ToNpc(n);
                if (ids.Contains(npc.Id)) continue;
                if (hand.Any(h => h.Scene == npc.Scene && (string.Equals(h.Name, npc.Name, StringComparison.OrdinalIgnoreCase)
                    || Distance(h.X, h.Z, npc.X, npc.Z) <= SameSpot))) continue;
                Npcs.Add(npc);
                ids.Add(npc.Id);
            }
        }

        /// <summary>The bounty boards (data/game/bounty-boards.json; ids and names as the server's BountyBoards): on the Find NPC list
        /// and the routes of every city, without any dialogue option.</summary>
        private void LoadBoards(string path)
        {
            if (!(Read(path) is List<object?> cities)) return;
            foreach (object? item in cities)
            {
                if (!(item is Dictionary<string, object?> city)) continue;
                int scene = city.Int("Scene");
                foreach ((string board, string name, int offset) in new[] { ("Combat", "Bounty Board", 0), ("Crafting", "Craft Order Board", 1) })
                    if (city.TryGetValue(board, out object? spot) && spot is Dictionary<string, object?> at)
                        Npcs.Add(new AtlasNpc { Id = 45_000 + scene / 1000 % 1000 * 2 + offset, Scene = scene, Name = name, X = (float)at.Num("X"), Z = (float)at.Num("Z") });
            }
        }

        /// <summary>The personal names and titles of data/game/npc-names.csv (the server's NpcNames rule: by id when the 0.70
        /// name matches), for the NPCs whose data carries none (the hand-made ones).</summary>
        private void LoadNpcNames(string path)
        {
            var rows = new Dictionary<int, NpcNameRow>();
            foreach (NpcNameRow row in NpcNameTable.Read(path))
                if (int.TryParse(row.Id, out int id)) rows[id] = row;
            foreach (AtlasNpc npc in Npcs)
                if (rows.TryGetValue(npc.Id, out NpcNameRow? row) && string.Equals(row.Original, npc.Name, StringComparison.OrdinalIgnoreCase))
                {
                    npc.PersonalName = row.Name;
                    npc.Title = row.Title;
                }
        }

        private static AtlasMonster ToMonster(Dictionary<string, object?> m) => new AtlasMonster
        {
            Id = m.Int("Id"),
            Scene = m.Int("Scene"),
            Name = m.Str("Name"),
            Level = m.Int("Level"),
            Hp = m.Int("Hp"),
            Attack = m.Int("Attack"),
            Aggressive = m.Bool("Aggressive"),
            X = (float)m.Num("X"),
            Z = (float)m.Num("Z"),
            Model = m.Int("Model"),
            Loot = m.Str("Loot"),
        };

        private void LoadMonsters(string handPath, string generatedPath)
        {
            var ids = new HashSet<int>();
            var models = new HashSet<(int, int)>();
            foreach (object? item in Items(Read(handPath), "Monsters"))
            {
                if (!(item is Dictionary<string, object?> m)) continue;
                AtlasMonster monster = ToMonster(m);
                if (!ids.Add(monster.Id)) continue;
                models.Add((monster.Scene, m.Int("Model")));
                Monsters.Add(monster);
            }
            foreach (object? item in Items(Read(generatedPath), "Spawns"))
            {
                if (!(item is Dictionary<string, object?> m)) continue;
                AtlasMonster monster = ToMonster(m);
                if (ids.Contains(monster.Id) || models.Contains((monster.Scene, m.Int("Model")))) continue;
                ids.Add(monster.Id);
                Monsters.Add(monster);
            }
        }

        private readonly Dictionary<string, List<string>> _keysByName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Base price of an article (items.json Goods Price; hand-made first, then generated); 0 = unknown.</summary>
        public int PriceOf(string item) => _prices.TryGetValue(item, out int price) ? price : 0;

        /// <summary>Articles made cheaply of shop goods -> the most a merchant, and so a bot, pays for one (the server's
        /// GameData.ShopMadeCaps, handed over by the bots' host); empty when the bots run without one.</summary>
        public IReadOnlyDictionary<string, int> ShopMadeCaps { get; set; } = new Dictionary<string, int>();

        /// <summary>What an NPC shop (and the shipyard's supply list) charges for an article: items.json Goods ShopPrice when
        /// set (gatherables at the BBO live price, docs/market-prices.md section 8), else the base price; 0 = unknown.</summary>
        public int ShopPriceOf(string item) => _shopPrices.TryGetValue(item, out int price) ? price : PriceOf(item);

        private readonly Dictionary<string, int> _prices = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _shopPrices = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>HP an article heals (items.json Goods Heal; potions), 0 = none or unknown.</summary>
        public int HealOf(string item) => _heals.TryGetValue(item, out int heal) ? heal : 0;

        /// <summary>Every article that heals HP (potions and provisions with a Heal).</summary>
        public IEnumerable<string> HealItems => _heals.Where(pair => pair.Value > 0).Select(pair => pair.Key);

        /// <summary>Potions and provisions: articles that restore HP or SP (items.json Goods Heal / Sp).</summary>
        public bool Restores(string item) => _heals.ContainsKey(item) && _heals[item] > 0 || _sp.ContainsKey(item);

        /// <summary>SP an article restores (items.json Goods Sp; SP potions), 0 = none or unknown.</summary>
        public int SpOf(string item) => _sp.TryGetValue(item, out int sp) ? sp : 0;

        /// <summary>A potion that works at once (items.json Goods Instant) rather than over a few seconds.</summary>
        public bool IsInstant(string item) => _instant.Contains(item);

        private readonly Dictionary<string, int> _sp = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _instant = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Cannonball kinds (seanpcs.json Ammunition): damage factors against hull, sails and crew.</summary>
        public List<AtlasAmmunition> Ammunition { get; } = new List<AtlasAmmunition>();

        /// <summary>A gathering yield (resources.json node yields): a crafting material.</summary>
        public bool IsMaterial(string item) => _materials.Contains(item);

        /// <summary>Land monsters whose loot holds the article (their own table, else their model's), weakest first.</summary>
        public IEnumerable<AtlasMonster> DroppersOf(string item)
            => Monsters.Where(m => (m.Loot.Length > 0 && _loot.ContainsKey(m.Loot) ? m.Loot : _lootByModel.TryGetValue(m.Model, out string? t) ? t : "") is { Length: > 0 } table
                                   && _loot.TryGetValue(table, out HashSet<string>? items) && items.Contains(item))
                .OrderBy(m => m.Level).ThenBy(m => m.Id);

        private readonly Dictionary<string, HashSet<string>> _loot = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private readonly Dictionary<int, string> _lootByModel = new Dictionary<int, string>();

        /// <summary>A good some port's trader sells (shelf 21, trade goods).</summary>
        public bool IsTradeGood(string item) => Npcs.Any(npc => npc.Shop.TryGetValue(21, out List<string>? goods) && goods.Contains(item));

        private readonly Dictionary<string, int> _heals = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _materials = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>How a gathering skill makes an article itself (the 0.70 recipes of Mining and Lumber: ore smelted into
        /// metal, logs sawn into timber): the skill, its level and the raw inputs; null = not a gatherer's product.</summary>
        public AtlasProcess? ProcessOf(string item) => _processing.TryGetValue(item, out AtlasProcess? process) ? process : null;

        private readonly Dictionary<string, AtlasProcess> _processing = new Dictionary<string, AtlasProcess>(StringComparer.Ordinal);

        private void LoadProcessing(string path)
        {
            if (!File.Exists(path) || !(Read(path) is Dictionary<string, object?> root) || !(root.Get("Recipes") is List<object?> recipes)) return;
            foreach (object? entry in recipes)
            {
                if (!(entry is Dictionary<string, object?> recipe) || !(recipe.Get("Name") is string name) || !(recipe.Get("Category") is string skill)) continue;
                if (skill != "SKILL_MINING" && skill != "SKILL_LUMBER" || _processing.ContainsKey(name)) continue;
                var process = new AtlasProcess
                {
                    Skill = skill,
                    Level = recipe.Get("SkillLevel") is object level ? Convert.ToInt32(level, System.Globalization.CultureInfo.InvariantCulture) : 1,
                };
                if (recipe.Get("Ingredients") is List<object?> ingredients)
                    foreach (object? i in ingredients)
                        if (i is Dictionary<string, object?> ingredient && ingredient.Get("Name") is string input)
                            process.Inputs.Add((input, ingredient.Get("Amount") is object amount ? Convert.ToInt32(amount, System.Globalization.CultureInfo.InvariantCulture) : 1));
                _processing[name] = process;
            }
        }

        private void LoadMaterials(string path)
        {
            if (!File.Exists(path)) return;
            if (!(Read(path) is Dictionary<string, object?> root)) return;
            if (root.Get("LootTables") is Dictionary<string, object?> tables)
                foreach (KeyValuePair<string, object?> table in tables)
                    _loot[table.Key] = new HashSet<string>(MiniJson.AsList(table.Value).OfType<Dictionary<string, object?>>()
                        .Where(d => d.Num("ChancePercent") > 0 || d.Get("ChancePercent") == null).Select(d => d.Str("Item")), StringComparer.Ordinal);
            if (root.Get("LootByModel") is Dictionary<string, object?> byModel)
                foreach (KeyValuePair<string, object?> pair in byModel)
                    if (int.TryParse(pair.Key, out int model) && pair.Value is string name) _lootByModel[model] = name;
            if (!(root.Get("Nodes") is List<object?> nodes)) return;
            foreach (object? node in nodes)
                if (node is Dictionary<string, object?> n && n.Get("Yields") is List<object?> yields)
                    foreach (object? y in yields)
                        if (y is Dictionary<string, object?> yield && yield.Get("Item") is string item) _materials.Add(item);
        }

        private void LoadPrices(string path)
        {
            if (!File.Exists(path)) return;
            if (!(Read(path) is Dictionary<string, object?> root) || !(root.Get("Goods") is Dictionary<string, object?> goods)) return;
            foreach (KeyValuePair<string, object?> pair in goods)
            {
                if (!(pair.Value is Dictionary<string, object?> good)) continue;
                if (!_shopPrices.ContainsKey(pair.Key) && good.Get("ShopPrice") is object shopPrice
                    && Convert.ToInt32(shopPrice, System.Globalization.CultureInfo.InvariantCulture) is int shop && shop > 0)
                    _shopPrices[pair.Key] = shop;
                if (_prices.ContainsKey(pair.Key)) continue;
                object? price = good.Get("Price");
                if (price != null) _prices[pair.Key] = Convert.ToInt32(price, System.Globalization.CultureInfo.InvariantCulture);
                if (good.Get("Heal") is object heal) _heals[pair.Key] = Convert.ToInt32(heal, System.Globalization.CultureInfo.InvariantCulture);
                if (good.Get("Sp") is object sp && Convert.ToInt32(sp, System.Globalization.CultureInfo.InvariantCulture) > 0)
                    _sp[pair.Key] = Convert.ToInt32(sp, System.Globalization.CultureInfo.InvariantCulture);
                if (good.Get("Instant") is bool instant && instant) _instant.Add(pair.Key);
            }
        }

        /// <summary>The weapons of itemprops.json (Kind 5-8): the skill and level they ask for and the attack they add.</summary>
        private void LoadWeapons(string path)
        {
            if (!File.Exists(path) || !(Read(path) is Dictionary<string, object?> root)) return;
            foreach (KeyValuePair<string, object?> pair in root)
            {
                if (!(pair.Value is Dictionary<string, object?> props) || !(props.Get("NeedSkill") is string skill)) continue;
                int kind = (int)props.Num("Kind");
                if (kind < 5 || kind > 8) continue;
                _weapons[pair.Key] = (skill, (int)props.Num("NeedSkillLevel"), (int)props.Num("AddAT"));
            }
        }

        private readonly Dictionary<string, (string Skill, int Level, int Attack)> _weapons = new Dictionary<string, (string, int, int)>(StringComparer.Ordinal);

        /// <summary>A weapon's need and attack (itemprops.json), null for an article that is not a known weapon.</summary>
        public (string Skill, int Level, int Attack)? WeaponOf(string item) => _weapons.TryGetValue(item, out var weapon) ? weapon : null;

        /// <summary>Every known weapon (itemprops.json).</summary>
        public IEnumerable<string> Weapons => _weapons.Keys;

        private void LoadStrings(string path)
        {
            if (!File.Exists(path)) return;
            if (!(Read(path) is Dictionary<string, object?> root) || !(root.Get("Strings") is Dictionary<string, object?> strings)) return;
            foreach (KeyValuePair<string, object?> pair in strings)
            {
                if (!(pair.Value is string text) || text.Length == 0) continue;
                if (!_keysByName.TryGetValue(text.Trim(), out List<string>? keys)) _keysByName[text.Trim()] = keys = new List<string>();
                keys.Add(pair.Key);
                _nameByKey[pair.Key] = text.Trim();
            }
        }

        private readonly Dictionary<string, string> _nameByKey = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The display name of an item, NPC or skill key (strings.json); the key itself when unknown.</summary>
        public string DisplayName(string key) => _nameByKey.TryGetValue(key, out string? name) && name.Length > 0 ? name : key;

        /// <summary>Trade-goods markets of the ports (generated economy.json): where each good is produced and its local buy
        /// price, and the port's place on the world map.</summary>
        public List<AtlasMarket> Markets { get; } = new List<AtlasMarket>();

        private void LoadMarkets(string path)
        {
            if (!File.Exists(path)) return;
            foreach (object? item in Items(Read(path), "Ports"))
            {
                if (!(item is Dictionary<string, object?> p)) continue;
                var market = new AtlasMarket { Place = p.Str("Place"), Map = p.Int("Map"), X = (float)p.Num("X"), Z = (float)p.Num("Z") };
                foreach (object? g in MiniJson.AsList(p.Get("Groups"))) if (g is double d) market.Groups.Add((int)d);
                foreach (object? s in MiniJson.AsList(p.Get("Scenes"))) if (s is double d) market.Scenes.Add((int)d);
                if (p.Get("Produces") is Dictionary<string, object?> produces)
                    foreach (KeyValuePair<string, object?> good in produces)
                        if (good.Value is double price) market.Produces[good.Key] = (int)price;
                if (market.Place.Length > 0) Markets.Add(market);
            }
        }

        /// <summary>The market of a port group (Athens = 1024), null when the port has no trader.</summary>
        public AtlasMarket? MarketOf(int port) => Markets.FirstOrDefault(m => m.Is(port));

        /// <summary>Every item key with this display name (several articles share a name: the namelist repeats them).</summary>
        public IReadOnlyList<string> KeysNamed(string shown)
            => _keysByName.TryGetValue(shown.Replace('\u0003', ' ').Trim(), out List<string>? keys) ? keys : (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>
        /// The item key behind a name the server shows (MIRes material labels: display text with 0x03 for spaces). Keys pass
        /// through; among several keys with that name the one some shop sells wins.
        /// </summary>
        public string ItemKey(string shown)
        {
            if (shown.StartsWith("IDName", StringComparison.Ordinal) || shown.StartsWith("NEW_", StringComparison.Ordinal)) return shown;
            string name = shown.Replace('\u0003', ' ').Trim();
            if (!_keysByName.TryGetValue(name, out List<string>? keys) || keys.Count == 0) return shown;
            return keys.FirstOrDefault(key => Npcs.Any(npc => npc.Sells(key))) ?? keys[0];
        }

        private void LoadNodes(string path)
        {
            if (!File.Exists(path)) return;
            foreach (object? item in Items(Read(path), "Nodes"))
            {
                if (!(item is Dictionary<string, object?> n)) continue;
                var node = new AtlasNode
                {
                    Id = n.Str("Id"),
                    Scene = n.Int("Scene"),
                    Name = n.Str("Name"),
                    Skill = n.Str("Skill"),
                    X = (float)n.Num("X"),
                    Z = (float)n.Num("Z"),
                    Reach = (float)n.Num("Reach", 25),
                };
                if (AtlasNode.IsObsoleteTimber(node.Scene, node.Id, node.Skill)) continue;
                foreach (object? tool in MiniJson.AsList(n.Get("Tools"))) if (tool is string name) node.Tools.Add(name);
                foreach (object? y in MiniJson.AsList(n.Get("Yields")))
                    if (y is Dictionary<string, object?> yield && yield.Str("Item").Length > 0) node.Yields.Add((yield.Str("Item"), yield.Int("Level", 1)));
                if (node.Skill == "SKILL_PLANTING")
                {
                    // an agricultural district: its wild plants give seeds, the plants sown from them the crops (Crops070)
                    node.Yields.Clear();
                    foreach (CropKind kind in Crops070.WildIn(node.Scene)) node.Yields.Add((kind.Crop, kind.Level));
                }
                if (node.Scene > 0 && node.Skill.Length > 0) Nodes.Add(node);
            }
        }

        // ---- pets (data/game/pets.json, docs/pets.md) ------------------------------------------------------------------

        /// <summary>The tame places of the client guide (one per species) and their capture foods.</summary>
        public List<AtlasTameSpot> TameSpots { get; } = new List<AtlasTameSpot>();

        /// <summary>Pet goods by key: kind (food, kit, medicine, manual, bagslot, equipment, whistle) and the manual's skill.</summary>
        public Dictionary<string, (string Kind, string Skill, int Price)> PetGoods { get; } = new Dictionary<string, (string, string, int)>();

        /// <summary>The Pet Merchants the server installs (PetCatalog.Install): their shelf is the pet goods with a price.</summary>
        private void LoadPets(string path)
        {
            if (!File.Exists(path)) return;
            object? root = Read(path);
            var stock = new List<string>();
            foreach (object? item in Items(root, "Items"))
            {
                if (!(item is Dictionary<string, object?> i)) continue;
                string key = i.Str("Key"), kind = i.Str("Kind").ToLowerInvariant();
                PetGoods[key] = (kind, i.Str("Skill"), i.Int("Price"));
                if (i.Int("Price") > 0 && kind != "whistle" && (kind != "equipment" || i.Bool("Sold"))) stock.Add(key);
            }
            if (stock.Count > 48) stock = stock.GetRange(0, 48);
            foreach (object? item in Items(root, "Merchants"))
            {
                if (!(item is Dictionary<string, object?> m) || Npcs.Any(n => n.Id == m.Int("Id"))) continue;
                var npc = new AtlasNpc { Id = m.Int("Id"), Scene = m.Int("Scene"), Name = m.Str("Name", "Pet Merchant"), X = (float)m.Num("X"), Z = (float)m.Num("Z") };
                npc.Options.Add("Trade");
                npc.Shop[17] = new List<string>(stock);
                Npcs.Add(npc);
            }
            foreach (object? item in Items(root, "Species"))
            {
                if (!(item is Dictionary<string, object?> s)) continue;
                TameSpots.Add(new AtlasTameSpot
                {
                    Species = s.Str("Key"), Name = s.Str("Name"), Scene = s.Int("Scene"), X = (float)s.Num("X"), Z = (float)s.Num("Z"),
                    Bait = s.Str("Bait"), Whistle = s.Str("Whistle"), Tier = s.Int("Tier", 1), EatsMeat = s.Bool("EatsMeat"),
                });
            }
        }

        private void LoadSeaNpcs(string path)
        {
            object? root = Read(path);
            foreach (object? item in Items(root, "Ammunition"))
            {
                if (!(item is Dictionary<string, object?> a) || a.Str("Name").Length == 0) continue;
                Ammunition.Add(new AtlasAmmunition { Name = a.Str("Name"), Hull = a.Num("Hull"), Sail = a.Num("Sail"), Sailor = a.Num("Sailor") });
            }
            foreach (object? item in Items(root, "Ships"))
            {
                if (!(item is Dictionary<string, object?> s)) continue;
                SeaNpcs.Add(new AtlasSeaNpc
                {
                    Id = s.Int("Id"),
                    Scene = s.Int("Scene"),
                    Name = s.Str("Name"),
                    Level = s.Int("Level"),
                    X = (float)s.Num("X"),
                    Z = (float)s.Num("Z"),
                });
            }
        }

        private void LoadSeaGrounds(string path)
        {
            if (!File.Exists(path)) return;
            foreach (object? item in Items(Read(path), "Instances"))
            {
                if (!(item is Dictionary<string, object?> s)) continue;
                var ground = new AtlasSeaGround
                {
                    Key = s.Str("Key"),
                    Name = s.Str("Name"),
                    Scene = s.Int("Scene"),
                    MinLevel = s.Int("MinSeaBattleLevel"),
                };
                if (ground.Scene > 0) SeaGrounds.Add(ground);
            }
            // sea battlefields: one ground per entrance, its level the level of the entrance's ship rank less five (the
            // bots' Prey margin), entered by stopping in its anchor mark on the world map (SeaWorld.Battlefields)
            object? root = Read(path);
            var rankLevels = new Dictionary<int, int>();
            var rankNames = new Dictionary<int, string>();
            foreach (object? item in Items(root, "Ranks"))
                if (item is Dictionary<string, object?> r)
                {
                    rankLevels[r.Int("Rank")] = r.Int("Level");
                    rankNames[r.Int("Rank")] = r.Str("Name");
                }
            int host = root is Dictionary<string, object?> top && top.TryGetValue("BattlefieldRules", out object? rules)
                && rules is Dictionary<string, object?> ruleSet ? ruleSet.Int("HostScene", 1900001) : 1900001;
            foreach (object? item in Items(root, "Battlefields"))
            {
                if (!(item is Dictionary<string, object?> b)) continue;
                int map = b.Int("Map", 1000001);
                int index = 0;
                foreach (object? entrance in Items(b, "Entrances"))
                {
                    if (!(entrance is Dictionary<string, object?> e)) continue;
                    int level = rankLevels.TryGetValue(e.Int("Rank"), out int l) ? l : 1;
                    var ground = new AtlasSeaGround
                    {
                        Key = b.Str("Key") + "#" + index++,
                        Name = b.Str("Name"),
                        Scene = b.Int("HostScene") > 0 ? b.Int("HostScene") : host,
                        MinLevel = Math.Max(b.Int("MinSeaBattleLevel"), Math.Max(1, level - 5)),
                        EntranceMap = map,
                        EntranceX = (float)e.Num("X"),
                        EntranceZ = (float)e.Num("Z"),
                    };
                    // the entrance's rank in the inner bands, one rank lower in the outer band (SeaWorld.StockBattlefield)
                    foreach (int shipRank in new[] { e.Int("Rank"), Math.Max(1, e.Int("Rank") - 1) }.Distinct())
                        if (rankNames.TryGetValue(shipRank, out string? rank) && rank.Length > 0)
                            ground.ShipNames.Add($"{b.Str("Prefix")} {rank} {(b.Str("Kind").Length > 0 ? b.Str("Kind") : "Armed")} Ship".Trim());
                    SeaGrounds.Add(ground);
                }
            }
        }

        /// <summary>The sea scene of a battlefield (entered through a world-map anchor mark, left with the Leave button).</summary>
        public bool IsBattlefieldScene(int scene) => SeaGrounds.Any(g => g.EntranceMap != 0 && g.Scene == scene);

        private static float Distance(float ax, float az, float bx, float bz)
            => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    }
}
