using System.Text.Json;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

public sealed class RoomSpot
{
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
}

/// <summary>What a chest, a dig spot or anything else one can use holds: each player finds it once.</summary>
public sealed class RoomFind
{
    public int Silver { get; set; }
    public List<LootDrop> Items { get; set; } = [];
    /// <summary>Said to the finder; empty = the usual lines.</summary>
    public string Text { get; set; } = "";
    /// <summary>Only while all of these hold (ClientSession.Remembered): "q9630302" = that quest is done, "!q9630303" = not yet.
    /// A story's article is then found again by a captain who has lost it.</summary>
    public List<string> When { get; set; } = [];
}

/// <summary>Somebody who stands at a place of a room or camp: an ordinary NPC, for every client.</summary>
public sealed class RoomPerson
{
    /// <summary>0 = the next free one; give one when quests name him.</summary>
    public int Id { get; set; }
    public string Place { get; set; } = "";
    public int Model { get; set; }
    public string Name { get; set; } = "";
    public string Greeting { get; set; } = "Good day.";
    /// <summary>What one of our own animals carries, 0 to 4 (OwnAnimals).</summary>
    public int PackLoad { get; set; }
    /// <summary>He is there only while these states hold for the player who looks: "trench=2|3".</summary>
    public string When { get; set; } = "";
}

/// <summary>How a private copy of a room looks to the captain who comes into it first.</summary>
public sealed class RoomLook
{
    /// <summary>One of these holds for him (ClientSession.RememberedAny); empty = always. The first look that fits counts.</summary>
    public List<string> When { get; set; } = [];
    public Dictionary<string, string> States { get; set; } = [];
}

/// <summary>Something that moves by itself once other states of the room stand right: three rings that agree open a door.</summary>
public sealed class RoomFollow
{
    /// <summary>"ring_a=3&amp;ring_b=2".</summary>
    public string When { get; set; } = "";
    public Dictionary<string, string> Set { get; set; } = [];
    public string Text { get; set; } = "";
}

/// <summary>How a room of ours hangs in the world: data/game/rooms/rooms.json, beside the .room files the client's check tool makes.</summary>
public sealed class RoomEntry
{
    public int Room { get; set; }
    /// <summary>English name; the client has the room's name in its own languages.</summary>
    public string Name { get; set; } = "";
    /// <summary>The door in the world (id and target are filled in); null = reached from a story only.</summary>
    public SceneLink? Door { get; set; }
    /// <summary>Where one comes out; without it, at the door.</summary>
    public RoomSpot? Outside { get; set; }
    /// <summary>Where the other exits lead, by the name of their place ("exit_back"). An exit that is not listed leads outside.</summary>
    public Dictionary<string, RoomSpot> Exits { get; set; } = [];
    public int MinLevel { get; set; }
    /// <summary>Largest party of a dungeon copy (designer: up to 5).</summary>
    public int TeamMax { get; set; } = 5;
    /// <summary>A copy nobody is in is reset after this many minutes (designer: 10). There is no other time limit.</summary>
    public int EmptyMinutes { get; set; } = 10;
    /// <summary>Which monster an enemy of the room is, by the enemy's id: the name of one that stands elsewhere in the world;
    /// "" = nobody stands there (the room file has a place the story does not use).</summary>
    public Dictionary<string, string> Monsters { get; set; } = [];
    public Dictionary<string, RoomFind> Finds { get; set; } = [];
    public List<RoomPerson> People { get; set; } = [];
    /// <summary>Monsters that stand nowhere else in the world, for its enemies.</summary>
    public List<MonsterDefinition> Kinds { get; set; } = [];
    /// <summary>States of a player that go with what he has done: by the state's name, what each value after the first asks for
    /// (ClientSession.Remembered); the furthest that holds counts. A state the room has not got yet is no fault.</summary>
    public Dictionary<string, List<string>> Follows { get; set; } = [];

    /// <summary>What its own states begin with in a private copy, by how far the captain's story has come.</summary>
    public List<RoomLook> Looks { get; set; } = [];
    public List<RoomFollow> Moves { get; set; } = [];

    public RoomSpot? Way => Outside ?? (Door == null ? null : new RoomSpot { Scene = Door.Scene, X = Door.X, Y = Door.Y, Z = Door.Z });
}

public sealed class RoomCatalog
{
    private sealed class Listing { public List<RoomEntry> Rooms { get; set; } = []; }

    /// <summary>Doors and exits of rooms, and their enemies: ids nothing else uses (guards 890000 up, gathering 900000 up).</summary>
    public const int FirstLink = 880000, FirstEnemy = 895000, FirstPerson = 897000;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, RoomCatalog> Loaded = [];

    public List<RoomEntry> Entries { get; private init; } = [];
    private readonly HashSet<object> _given = new(ReferenceEqualityComparer.Instance);

    private bool First(object list) { lock (_given) return _given.Add(list); }

    public RoomEntry? Of(int room) => RoomFile.IsRoom(room) ? Entries.FirstOrDefault(e => e.Room == room) : null;

    /// <summary>A room or a camp, by its number.</summary>
    public static RoomFile? File(int number) => Rooms.Get(number) ?? Camps.Get(number);

    /// <summary>A copy for each party: everything but halls.</summary>
    public static bool Private(int room) => Rooms.Get(room) is { } file && file.Kind != "hall";

    public static RoomCatalog Load(EmulatorSettings settings)
    {
        string shipped = settings.Resolve(Path.Combine("data", "game", "rooms"));
        string own = settings.World.RoomsFolder.Length > 0 ? settings.Resolve(settings.World.RoomsFolder) : "";
        lock (Gate)
        {
            if (Loaded.TryGetValue(shipped + "|" + own, out RoomCatalog? catalog)) return catalog;
            var entries = new List<RoomEntry>();
            foreach (string folder in new[] { shipped, own }.Where(f => f.Length > 0 && Directory.Exists(f)))
            {
                var bad = new List<string>();
                int read = Rooms.Load(folder, bad);
                foreach (string problem in bad) Log.Warn("Rooms", problem);
                string list = Path.Combine(folder, "rooms.json");
                try
                {
                    if (System.IO.File.Exists(list)) entries.AddRange((JsonSerializer.Deserialize<Listing>(System.IO.File.ReadAllText(list), EmulatorSettings.Json) ?? new Listing()).Rooms);
                }
                catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
                {
                    Log.Warn("Rooms", $"Could not read {list}: {exception.Message}");
                }
                if (read > 0) Log.Info("Rooms", $"{read} room(s) of our own from {folder}");
            }
            foreach (RoomEntry entry in entries.Where(e => File(e.Room) == null)) Log.Warn("Rooms", $"room {entry.Room} ({entry.Name}) has no .room file: it stays away");
            catalog = new RoomCatalog { Entries = entries.Where(e => File(e.Room) != null).DistinctBy(e => e.Room).OrderBy(e => e.Room).ToList() };
            foreach (RoomEntry entry in catalog.Entries)
                foreach (string problem in Unfollowed(entry, File(entry.Room)!)) Log.Warn("Rooms", problem);
            return Loaded[shipped + "|" + own] = catalog;
        }
    }

    /// <summary>What an entry's Follows asks for that the room file does not have. Such a state is passed over: the hall simply does not
    /// show it (rooms.json may be ahead of a delivery, or behind one).</summary>
    public static IEnumerable<string> Unfollowed(RoomEntry entry, RoomFile room)
    {
        foreach ((string name, List<string> steps) in entry.Follows)
            if (room.State(name) is not { } state) yield return $"room {entry.Room} ({entry.Name}): no state \"{name}\" to follow";
            else if (!state.Personal) yield return $"room {entry.Room} ({entry.Name}): state \"{name}\" is not each player's own, so it follows nothing";
            else if (state.Values.Length <= steps.Count) yield return $"room {entry.Room} ({entry.Name}): state \"{name}\" has {state.Values.Length} values for {steps.Count} steps";
    }

    /// <summary>Adds the doors and exits to the world's links, once per list.</summary>
    public void AddLinks(SceneLinkData data)
    {
        if (Entries.Count == 0 || !First(data)) return;
        int id = FirstLink;
        foreach (RoomEntry entry in Entries)
        {
            if (Rooms.Get(entry.Room) is not { } room) continue; // a camp has no doors
            RoomPlace entrance = room.Place("entrance")!;
            if (entry.Door is { } door)
            {
                door.Id = id++;
                if (door.Name.Length == 0) door.Name = entry.Name;
                door.TargetScene = entry.Room;
                (door.TargetX, door.TargetY, door.TargetZ) = (entrance.X, entrance.Y, entrance.Z);
                door.Instance = Private(entry.Room) ? Key(room) : "";
                // a way into a dungeon of one's own that has no door of ours shows the instance gate, as every other one (INST-04)
                if (door.Instance.Length > 0 && door.Model == 0) door.Model = SceneLinks.InstancePortalModel;
                data.Links.Add(door);
            }
            foreach (RoomPlace exit in room.Places.Where(p => p.IsExit))
            {
                RoomSpot? to = entry.Exits.GetValueOrDefault(exit.Name) ?? entry.Way;
                data.Links.Add(new SceneLink
                {
                    Id = id++, Scene = entry.Room, Name = "Exit", X = exit.X, Y = exit.Y, Z = exit.Z, Radius = exit.Radius, Orient = exit.Facing,
                    TargetScene = to?.Scene ?? 0, TargetX = to?.X ?? 0, TargetY = to?.Y ?? 0, TargetZ = to?.Z ?? 0, Message = to == null ? "This way is closed." : "",
                });
            }
        }
    }

    public static string Key(RoomFile room) => "room:" + room.Name;

    /// <summary>Adds an instance for each room that is copied per party, once per list.</summary>
    public void AddInstances(InstanceData data)
    {
        if (Entries.Count == 0 || !First(data)) return;
        foreach (RoomEntry entry in Entries.Where(e => Private(e.Room) && e.Way != null))
        {
            RoomFile room = Rooms.Get(entry.Room)!;
            data.Instances.Add(new InstanceDefinition
            {
                Key = Key(room), Name = entry.Name, Entry = entry.Way!.Scene, Floors = [entry.Room], MinLevel = entry.MinLevel,
                TeamMax = entry.TeamMax, LifetimeMinutes = 0, EmptyMinutes = entry.EmptyMinutes, Source = "our own room",
            });
        }
    }

    /// <summary>Puts the rooms' enemies into the world's monster list: a monster of that name from elsewhere, at the enemy's place.</summary>
    public void AddMonsters(Dictionary<int, MonsterDefinition> monsters)
    {
        int id = FirstEnemy;
        foreach (RoomEntry entry in Entries)
        {
            if (Rooms.Get(entry.Room) is not { } room) continue;
            foreach (RoomEnemy enemy in room.Enemies)
            {
                int own = id++;
                string name = entry.Monsters.GetValueOrDefault(enemy.Id) ?? enemy.Monster;
                if (name.Length == 0) continue;
                MonsterDefinition? kind = entry.Kinds.Find(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? monsters.Values.Where(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && !m.Guard && m.Bounty == null && !RoomFile.IsRoom(m.Scene)).MinBy(m => m.Id);
                if (kind == null) { Log.Warn("Rooms", $"{entry.Name}: enemy {enemy.Id}: there is no monster \"{name}\""); continue; }
                monsters[own] = kind.At(own, entry.Room, enemy);
            }
        }
    }

    /// <summary>Puts the people of the rooms and camps into the world, and tells when a monster stands too near a camp.</summary>
    public void AddPeople(Dictionary<int, NpcDefinition> npcs, IEnumerable<MonsterDefinition> monsters, CombatRuleSet rules)
    {
        int next = FirstPerson;
        foreach (RoomEntry entry in Entries)
        {
            RoomFile room = File(entry.Room)!;
            foreach (RoomPerson person in entry.People)
            {
                if (room.Place(person.Place) is not { } place) { Log.Warn("Rooms", $"{entry.Name}: {person.Name}: there is no place \"{person.Place}\""); continue; }
                int id = person.Id > 0 ? person.Id : next++;
                if (npcs.ContainsKey(id)) { Log.Warn("Rooms", $"{entry.Name}: {person.Name}: number {id} is taken"); continue; }
                string load = OwnAnimals.Wrong(person.Model, person.PackLoad);
                if (load.Length > 0) Log.Warn("Rooms", $"{entry.Name}: {person.Name}: {load}; it stands there without");
                npcs[id] = new NpcDefinition
                {
                    PackLoad = load.Length > 0 ? 0 : person.PackLoad, Id = id, Scene = room.Scene, Model = person.Model, Name = person.Name, Greeting = person.Greeting, X = place.X, Y = place.Y, Z = place.Z,
                    Facing = (int)(((place.Facing % 360) + 360) % 360 * 10), Room = entry.Room, When = RoomWhen.Parse(person.When),
                };
            }
        }
        foreach (RoomFile camp in Entries.Select(e => Camps.Get(e.Room)).OfType<RoomFile>())
            foreach (MonsterDefinition monster in monsters.Where(m => m.Scene == camp.Map && !m.Guard && m.SummonedBy.Length == 0))
            {
                float room = MathF.Sqrt((monster.X - camp.MapX) * (monster.X - camp.MapX) + (monster.Z - camp.MapZ) * (monster.Z - camp.MapZ)) - camp.Radius
                    - rules.RoamOf(monster) - (monster.Aggressive ? rules.AggroRadius : 0);
                if (room < 0) Log.Warn("Rooms", $"camp {camp.Name}: {monster.Name} ({monster.Id}) comes {-room:0} m too near");
            }
    }
}
