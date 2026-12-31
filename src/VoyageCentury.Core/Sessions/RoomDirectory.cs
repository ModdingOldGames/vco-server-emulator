using System.Numerics;
using System.Runtime.CompilerServices;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The rooms of our own while people are in them (docs/models.md section 11): the states of each copy (gates, levers, "all
/// beaten"), each character's own states, what happens on a click, a step into an area or a victory, and the walk grid that
/// goes with it. A copy's states go with the copy; the shared copy of a hall keeps them until the server stops.
/// </summary>
public sealed class RoomDirectory
{
    private sealed class Copy
    {
        public Dictionary<string, string> States { get; } = [];
        /// <summary>"beaten" triggers that have fired and enemies that have come.</summary>
        public HashSet<string> Done { get; } = [];
    }

    private static readonly ConditionalWeakTable<ServerContext, RoomDirectory> Directories = new();
    private readonly ConditionalWeakTable<NavGrid, SpawnGround> _grounds = new();
    private readonly ServerContext _context;
    private readonly Dictionary<(int Room, int Copy), Copy> _copies = [];
    /// <summary>The areas each player stands in: "enter" fires on the way in only.</summary>
    private readonly ConditionalWeakTable<ClientSession, HashSet<string>> _inside = new();

    private RoomDirectory(ServerContext context) => _context = context;

    public static RoomDirectory Of(ServerContext context) => Directories.GetValue(context, key => new RoomDirectory(key));

    private RoomCatalog Catalog => RoomCatalog.Load(_context.Settings);

    private Copy At(int room, int copy)
    {
        if (!_copies.TryGetValue((room, copy), out Copy? found)) _copies[(room, copy)] = found = new Copy();
        return found;
    }

    /// <summary>Whether an enemy of a room of ours starts fights now (its sight and "calm"); any other monster: as it is.</summary>
    public bool Hostile(MonsterDefinition monster, int copy)
        => monster.RoomEnemy is not { } enemy || Rooms.Get(monster.Scene) is not { } room ? monster.Aggressive : enemy.Hostile(monster.Aggressive, StatesOf(room, copy));

    /// <summary>What there is where he is: the room he is in, or the camps on the map.</summary>
    public static IEnumerable<RoomFile> Around(ClientSession session)
        => RoomFile.IsRoom(session.Scene) ? Rooms.Get(session.Scene) is { } room ? [room] : [] : session.AtSea ? [] : Camps.On(session.Scene);

    /// <summary>Whether this player finds the person there now (a story he has not come to, or is past).</summary>
    public bool Finds(ClientSession session, NpcDefinition npc)
        => OverlandDirectory.Of(_context).Finds(session, npc.Id) && (npc.Story.Count == 0 || session.RememberedAny(npc.Story)) && (npc.When.IsAlways || RoomCatalog.File(npc.Room) is not { } room || npc.When.Holds(name => StateFor(session, room, name)));

    /// <summary>A copy's states, or the room's first ones; a character's own states are not among them.</summary>
    private Func<string, string?> StatesOf(RoomFile room, int copy)
    {
        Copy? found = _copies.GetValueOrDefault((room.Room, copy));
        return name => found?.States.GetValueOrDefault(name) ?? room.Start(name);
    }

    /// <summary>A state as this player sees it.</summary>
    public string? StateFor(ClientSession session, RoomFile room, string name)
    {
        if (room.State(name) is not { Personal: true } own) return StatesOf(room, session.Copy)(name);
        string? value = session.Character.RoomStates.GetValueOrDefault(room.Name + "." + name);
        // a value a later version of the room no longer has begins anew
        int at = value == null ? -1 : Array.IndexOf(own.Values, value);
        if (Catalog.Of(room.Room)?.Follows.GetValueOrDefault(name) is { } steps)
            at = Math.Max(at, Math.Min(steps.FindLastIndex(session.Remembered) + 1, own.Values.Length - 1));
        return at >= 0 ? own.Values[at] : room.Start(name);
    }

    public IEnumerable<(string Name, string Value)> StatesFor(ClientSession session, RoomFile room)
        => room.States.Select(state => (state.Name, StateFor(session, room, state.Name) ?? ""));

    /// <summary>The walk grid of a copy as its gates stand now.</summary>
    public NavGrid? Grid(int scene, int copy)
        => Rooms.Get(scene) is { } room && room.Grid(StatesOf(room, copy)) is { OpenCells: > 0 } grid ? grid : null;

    /// <summary>The monsters' ground there.</summary>
    public SpawnGround? Ground(int scene, int copy)
        => Rooms.Get(scene) is { } room && Grid(scene, copy) is { } grid ? _grounds.GetValue(grid, g => SpawnGround.ForRoom(_context.Settings.ResourcePath, room, g)) : null;

    public void Forget(int copy)
    {
        foreach ((int Room, int Copy) key in _copies.Keys.Where(k => k.Copy == copy).ToList()) _copies.Remove(key);
    }

    /// <summary>Changes states for this player and, for the copy's, everybody in it. False (with the reason told) when that would shut
    /// somebody into a gate; then nothing changes.</summary>
    public bool Set(ClientSession? by, RoomFile room, int copy, IEnumerable<(string State, string Value)> changes)
    {
        var shared = new Dictionary<string, string>();
        var own = new Dictionary<string, string>();
        foreach ((string name, string wanted) in changes)
        {
            if (room.State(name) is not { } state) continue;
            if (state.Personal && by == null) continue;
            string now = (state.Personal ? StateFor(by!, room, name) : StatesOf(room, copy)(name)) ?? "";
            string value = wanted == "+1" ? state.Values[Math.Min(Array.IndexOf(state.Values, now) + 1, state.Values.Length - 1)] : wanted;
            if (value == now || Array.IndexOf(state.Values, value) < 0) continue;
            (state.Personal ? own : shared)[name] = value;
        }
        List<ClientSession> told = shared.Count > 0 ? _context.World.InScene(room.Scene, copy).ToList() : own.Count > 0 ? [by!] : [];
        List<NpcDefinition> people = _context.Data.Npcs.Values.Where(n => n.Room == room.Room && !n.When.IsAlways).ToList();
        List<(ClientSession Session, NpcDefinition Npc)> found = told.SelectMany(s => people.Where(n => Finds(s, n)).Select(n => (s, n))).ToList();
        if (shared.Count > 0)
        {
            Func<string, string?> before = StatesOf(room, copy);
            // nothing of a camp that stands in the way comes or goes; on a map of an expedition (a tide, a stack of wood) he steps aside instead
            if (!room.IsCamp && room.Grid(before) is var was && room.Grid(name => shared.GetValueOrDefault(name) ?? before(name)) is var will && was != will)
            {
                bool Caught(float x, float z) => was.IsWalkable(x, z) && !will.IsWalkable(x, z);
                bool stands = _context.World.InScene(room.Scene, copy).Any(s => s.Mover != null && Caught(s.Mover.Now().X, s.Mover.Now().Z))
                    || _context.Data.Monsters.InScene(room.Room).Any(m => _context.World.Monster(m, copy) is { Dead: false } state && Caught(state.X, state.Z));
                if (stands && room.Kind != "trail")
                {
                    by?.SystemMessage("Something stands in the way.", SystemMessageKind.Prompt);
                    return false;
                }
            }
            foreach ((string name, string value) in shared) At(room.Room, copy).States[name] = value;
            if (room.Kind == "trail" && Grid(room.Room, copy) is { } ways && room.Place("entrance") is { } entrance && OverlandReach.Home(ways, entrance) is var home && home.Contains(true))
                foreach (ClientSession session in _context.World.InScene(room.Scene, copy).Where(s => s.Mover != null).ToList())
                {
                    (float x, float z) = session.Mover!.Now();
                    (int cx, int cz) = ways.Cell(x, z);
                    if (cx >= 0 && cz >= 0 && cx < ways.Width && cz < ways.Height && home[cz * ways.Width + cx]) continue;
                    // the nearest spot from which one gets home, not an islet that the water has left
                    (float X, float Z) dry = Enumerable.Range(0, home.Length).Where(i => home[i]).Select(i => ways.Center(i % ways.Width, i / ways.Width)).MinBy(c => (c.X - x) * (c.X - x) + (c.Z - z) * (c.Z - z));
                    session.PutAt(new RoomPlace { X = dry.X, Z = dry.Z, Y = room.HeightAt(dry.X, dry.Z) ?? session.Height });
                }
            Log.Info("Rooms", $"{room.Name} (copy {copy}): {string.Join(", ", shared.Select(s => s.Key + " = " + s.Value))}{(by == null ? "" : " by " + by.Name)}");
            if (!room.IsCamp) WakeEnemies(room, copy);
            foreach (RoomFollow move in Catalog.Of(room.Room)?.Moves ?? [])
                if (RoomWhen.Parse(move.When).Holds(StatesOf(room, copy)) && move.Set.Any(s => StatesOf(room, copy)(s.Key) != s.Value))
                {
                    foreach ((string name, string value) in move.Set) At(room.Room, copy).States[name] = value;
                    Log.Info("Rooms", $"{room.Name} (copy {copy}): {move.When}, so {string.Join(", ", move.Set.Select(s => s.Key + " = " + s.Value))}");
                    if (move.Text.Length > 0) foreach (ClientSession session in told) session.SystemMessage(move.Text);
                }
        }
        foreach ((string name, string value) in own) by!.Character.RoomStates[room.Name + "." + name] = value;
        if (own.Count > 0) _context.Accounts.Save();
        foreach (ClientSession session in told)
        {
            session.SendRoomStates();
            if (shared.Count > 0 && !room.IsCamp) session.RouteAgain();
            foreach (NpcDefinition npc in people)
                if (Finds(session, npc) != found.Contains((session, npc)))
                {
                    if (Finds(session, npc)) session.ShowNpc(npc);
                    else session.Send(Protocol.Packets.ScenePackets.RemoveObject(npc.Id), "(he is no longer there)");
                }
            if (people.Count > 0) session.SendNpcPlaces();
        }
        return true;
    }

    /// <summary>He comes into a private copy where nobody is: it looks as his story wants it (RoomEntry.Looks).</summary>
    public void Dress(ClientSession session)
    {
        if (!RoomCatalog.Private(session.Scene) || Rooms.Get(session.Scene) is not { } room || Catalog.Of(room.Room) is not { Looks.Count: > 0 } entry) return;
        if (_context.World.InScene(room.Room, session.Copy).Any(other => other != session)) return;
        if (entry.Looks.Find(look => look.When.Count == 0 || session.RememberedAny(look.When)) is not { } mine) return;
        foreach ((string name, string value) in mine.States)
            if (room.State(name) is { Personal: false } state && Array.IndexOf(state.Values, value) >= 0) At(room.Room, session.Copy).States[name] = value;
    }

    /// <summary>He has taken or finished a step of a company's story: who is there only for it comes or goes.</summary>
    public void StoryPeople(ClientSession session)
    {
        if (!session.InWorld || session.AtSea) return;
        List<NpcDefinition> people = _context.Data.Npcs.Values.Where(n => n.Story.Count > 0 && n.Scene == session.Scene).ToList();
        foreach (NpcDefinition npc in people)
            if (Finds(session, npc)) session.ShowNpc(npc);
            else session.Send(Protocol.Packets.ScenePackets.RemoveObject(npc.Id), "(he is no longer there)");
        session.SendNpcPlaces();
    }

    /// <summary>He has finished a quest: what follows it where he stands is shown to him at once.</summary>
    public void QuestDone(ClientSession session)
    {
        foreach (RoomFile room in Around(session).ToList())
        {
            if (Catalog.Of(room.Room) is not { Follows.Count: > 0 }) continue;
            session.SendRoomStates();
            bool some = false;
            foreach (NpcDefinition npc in _context.Data.Npcs.Values.Where(n => n.Room == room.Room && !n.When.IsAlways).ToList())
            {
                some = true;
                if (Finds(session, npc)) session.ShowNpc(npc);
                else session.Send(Protocol.Packets.ScenePackets.RemoveObject(npc.Id), "(he is no longer there)");
            }
            if (some) session.SendNpcPlaces();
        }
    }

    /// <summary>The next step of a player's own story (quests): the value itself, or "+1".</summary>
    public void SetStory(ClientSession session, int roomNumber, string story, string value)
    {
        if (RoomCatalog.File(roomNumber) is not { } room || room.State(story) is not { Personal: true } state) return;
        if (session.Scene == room.Scene && session.InWorld) { Set(session, room, session.Copy, [(story, value)]); return; }
        int now = Array.IndexOf(state.Values, StateFor(session, room, story));
        string next = value == "+1" ? state.Values[Math.Min(now + 1, state.Values.Length - 1)] : value;
        if (Array.IndexOf(state.Values, next) >= 0) session.Character.RoomStates[room.Name + "." + story] = next;
    }

    /// <summary>Enemies whose condition holds now and who have not come yet in this copy.</summary>
    public void WakeEnemies(RoomFile room, int copy)
    {
        Func<string, string?> state = StatesOf(room, copy);
        foreach (MonsterDefinition enemy in _context.Data.Monsters.InScene(room.Room).Where(m => m.RoomEnemy is { When.IsAlways: false }).ToList())
            if (enemy.RoomEnemy!.When.Holds(state) && At(room.Room, copy).Done.Add("enemy " + enemy.RoomEnemy.Id)) _context.World.Wake(enemy, copy);
    }

    /// <summary>Whether a trigger works for this player now.</summary>
    public bool Works(ClientSession session, RoomFile room, RoomTrigger trigger) => trigger.When.Holds(name => StateFor(session, room, name));

    /// <summary>A player does what a trigger is for: the item, what he finds, the states, the way on.</summary>
    public bool Fire(ClientSession session, RoomFile room, RoomTrigger trigger)
    {
        if (!Works(session, room, trigger)) return false;
        if (session.UseOverland(trigger.Id)) return true;
        if (trigger.Item.Length > 0 && session.OwnedAnywhereOf(trigger.Item) <= 0)
        {
            session.SystemMessage($"You need the {_context.Data.NameOf(trigger.Item)}.", SystemMessageKind.Prompt);
            return false;
        }
        string found = room.Name + ".!" + trigger.Id;
        RoomFind? find = Catalog.Of(room.Room)?.Finds.GetValueOrDefault(trigger.Id);
        bool finds = find != null && (find.When.Count == 0 ? !session.Character.RoomStates.ContainsKey(found)
            : find.When.All(session.Remembered) && find.Items.All(item => session.OwnedAnywhereOf(item.Item) <= 0));
        if (finds && !session.HasRoomForAll(find!.Items))
        {
            session.SystemMessage("Your bag is full.", SystemMessageKind.Prompt);
            return false;
        }
        if (trigger.Set.Count > 0 && !Set(session, room, session.Copy, trigger.Set)) return false;
        if (trigger.Item.Length > 0 && trigger.Take) session.TakeOwnedAnywhere(trigger.Item, 1);
        if (finds)
        {
            session.Character.RoomStates[found] = "1";
            session.TakeFind(find!);
            _context.Accounts.Save();
        }
        else if (find != null && trigger.Set.Count == 0) session.SystemMessage("There is nothing more here for you.", SystemMessageKind.Prompt);
        if (trigger.Go.Length > 0 && room.Place(trigger.Go) is { } place) session.PutAt(place);
        return true;
    }

    /// <summary>Once a second: who has stepped into an area, and which enemies are all beaten.</summary>
    public void Tick()
    {
        foreach (ClientSession session in _context.World.Sessions.Where(s => s.InWorld && !s.IsBot && !s.AtSea && s.Mover != null && !s.AwaitingReturn && s.Hp > 0 && Camps.On(s.Scene).Count > 0).ToList())
            foreach (RoomFile camp in Camps.On(session.Scene)) StepInto(session, camp);
        foreach (IGrouping<(int Scene, int Copy), ClientSession> group in _context.World.Sessions.Where(s => s.InWorld && RoomFile.IsRoom(s.Scene)).GroupBy(s => (s.Scene, s.Copy)).ToList())
        {
            if (Rooms.Get(group.Key.Scene) is not { } room) continue;
            foreach (ClientSession session in group.ToList())
            {
                if (session.Mover == null || session.AwaitingReturn || session.IsBot) continue;
                StepInto(session, room);
            }
            foreach (RoomTrigger trigger in room.Triggers.Where(t => t.On == "beaten"))
            {
                if (At(room.Room, group.Key.Copy).Done.Contains(trigger.Id) || !trigger.When.Holds(StatesOf(room, group.Key.Copy))) continue;
                List<MonsterDefinition> foes = _context.Data.Monsters.InScene(room.Room).Where(m => m.RoomEnemy != null && trigger.Enemies.Contains(m.RoomEnemy.Id)).ToList();
                // one that has not come yet is not beaten
                if (foes.Count == 0 || foes.Any(m => !_context.World.Monster(m, group.Key.Copy).Dead
                    || !m.RoomEnemy!.When.IsAlways && !At(room.Room, group.Key.Copy).Done.Contains("enemy " + m.RoomEnemy.Id))) continue;
                if (Set(null, room, group.Key.Copy, trigger.Set)) At(room.Room, group.Key.Copy).Done.Add(trigger.Id);
            }
        }
    }

    /// <summary>Areas that do something by themselves.</summary>
    private void StepInto(ClientSession session, RoomFile room)
    {
        (float x, float z) = session.Mover!.Now();
        HashSet<string> inside = _inside.GetOrCreateValue(session);
        foreach (RoomTrigger trigger in room.Triggers.Where(t => t.On == "enter"))
        {
            string key = $"{room.Room}/{session.Copy}/{trigger.Id}";
            if (Vector2.Distance(new Vector2(x, z), new Vector2(trigger.X, trigger.Z)) > trigger.Radius || !Works(session, room, trigger)) inside.Remove(key);
            else if (inside.Add(key)) Fire(session, room, trigger);
        }
    }
}
