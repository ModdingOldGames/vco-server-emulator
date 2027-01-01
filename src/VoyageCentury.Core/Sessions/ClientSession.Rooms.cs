using System.Numerics;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>The rooms of our own from a player's side (RoomDirectory, docs/models.md section 11).</summary>
public sealed partial class ClientSession
{
    private RoomDirectory RoomStates => RoomDirectory.Of(Context);

    /// <summary>Where somebody belongs who cannot be in the room or map he was saved in or sent to: outside its door. Null = he can be there.</summary>
    private (int Scene, Vector3 At)? OutsideOf(int scene, bool login)
    {
        if (!RoomFile.IsRoom(scene))
            return Links.OutsideClosed(scene) is { } shut && Context.Data.Scenes.Exists(shut.Scene) ? (shut.Scene, new Vector3(shut.X, shut.Y, shut.Z)) : null;
        bool stays = Rooms.Get(scene) != null && (OpensRooms || IsBot) && !(login && RoomCatalog.Private(scene));
        if (stays) return null;
        if (OverlandBook.IsTrail(scene) && (Overland.Book.Trip(Character.Overland?.Trip ?? "") ?? Overland.Book.TripOf(scene)) is { } trip && Context.Data.Scenes.Exists(trip.Waymaster.Scene)) return WaymasterPlace(trip);
        return RoomCatalog.Load(Context.Settings).Of(scene)?.Way is { } way && Context.Data.Scenes.Exists(way.Scene)
            ? (way.Scene, new Vector3(way.X, way.Y, way.Z)) : (WorldSettings.StartScene, StartPosition);
    }

    /// <summary>The door of a room of ours stays shut for a client that cannot open it (said, true).</summary>
    private bool DoorStaysShut(SceneLink link)
    {
        if (!RoomFile.IsRoom(link.TargetScene) || OpensRooms) return false;
        RefuseAt(link, "The door is shut. The doorkeeper beside it can help you.");
        return true;
    }

    public void SendRoomStates()
    {
        if (!RoomFile.IsRoom(Scene) && _showsCamps && Camps.On(Scene) is { Count: > 0 } camps)
        {
            // a row for the camp itself: the client shows only what this server knows of
            if (!_roomTable) Send(Protocol.Packets.LoginPackets.TableCreate(ProgressTables.RoomStates), "(Room_States table)");
            _roomTable = true;
            SendTable(ProgressTables.RoomStates, camps.SelectMany(camp => RoomStates.StatesFor(this, camp).Select(s => new object[] { camp.Name + "/" + s.Name, s.Value }).Prepend([camp.Name, "here"])));
            return;
        }
        if (!OpensRooms || Rooms.Get(Scene) is not { } room) return;
        _roomSince = GameClock.Now;
        if (!_roomTable) Send(Protocol.Packets.LoginPackets.TableCreate(ProgressTables.RoomStates), "(Room_States table)");
        _roomTable = true;
        SendTable(ProgressTables.RoomStates, RoomStates.StatesFor(this, room).Select(s => new object[] { s.Name, s.Value }));
    }

    private bool _roomTable;
    private DateTime _roomSince = DateTime.MinValue;

    /// <summary>His client says right after coming in that it cannot show this room (files missing or damaged): he stands outside
    /// its door again, and until his next login rooms are shut to him as to a client that knows none. Later than a minute after
    /// the door it is no way out.</summary>
    public void LeaveUnreadableRoom()
    {
        if (!InWorld || !OpensRooms || Rooms.Get(Scene) == null || Hp <= 0 || GameClock.Now - _roomSince > TimeSpan.FromMinutes(1)) return;
        Log.Warn(Tag, $"cannot show room {Scene}; put outside");
        int room = Scene;
        OpensRooms = false;
        EnterScene(room);
        SystemMessage("This room could not be loaded. Repair the game in the launcher.", SystemMessageKind.Prompt);
    }

    /// <summary>A gate has moved: the way he is walking is planned anew.</summary>
    public void RouteAgain()
    {
        if (Mover == null || AtSea || AwaitingReturn) return;
        (float x, float z) = Mover.Now();
        (float toX, float toZ) = RouteEnd;
        if (MathF.Abs(toX - x) + MathF.Abs(toZ - z) > 0.5f) MoveTo(toX, toZ);
    }

    /// <summary>Moves him to a place of the room he is in (a ladder, a hole).</summary>
    public void PutAt(RoomPlace place)
    {
        if (Mover == null) return;
        Height = place.Y;
        TeleportTo(place.X, place.Z);
    }

    public bool HasRoomForAll(IEnumerable<LootDrop> items) => items.All(item => HasRoomFor(item.Item, Math.Max(1, item.Amount)));

    public void TakeFind(RoomFind find)
    {
        if (find.Text.Length > 0) SystemMessage(find.Text);
        if (find.Silver > 0)
        {
            SetMoney(Money + find.Silver);
            SystemMessage($"You find {find.Silver:N0} silver coins.");
        }
        foreach (LootDrop item in find.Items)
            if (GiveItem(item.Item, Math.Max(1, item.Amount))) SystemMessage($"You find {Context.Data.NameOf(item.Item)}.");
    }

    /// <summary>GM: a state of the room or camp he is at, for looking at it.</summary>
    public void SetRoomState(string name, string value)
    {
        // like "/room use": "loads", or "digcamp/loads" where several stand on the same map
        int slash = name.IndexOf('/');
        string only = slash < 0 ? "" : name[..slash];
        name = name[(slash + 1)..];
        foreach (RoomFile room in RoomDirectory.Around(this).Where(r => only.Length == 0 || r.Name == only))
            if (room.State(name) != null)
            {
                RoomStates.Set(this, room, Copy, [(name, value)]);
                SystemMessage($"{room.Name}: {name} = {RoomStates.StateFor(this, room, name)}");
                return;
            }
        SystemMessage("states here: " + string.Join(", ", RoomDirectory.Around(this).SelectMany(r => r.States.Select(s => $"{s.Name} ({string.Join("|", s.Values)})"))));
    }

    /// <summary>He clicked something in the room: walks there first if he is not near it.</summary>
    public void UseInRoom(string id)
    {
        if (!InWorld || Mover == null || AwaitingReturn || StallOpen || Hp <= 0) return;
        // in a room "lever"; on a map "digcamp/chest"
        int slash = id.IndexOf('/');
        RoomFile? room = RoomDirectory.Around(this).FirstOrDefault(r => slash < 0 ? !r.IsCamp : r.IsCamp && r.Name == id[..slash]);
        if (room?.Triggers.Find(t => t.Id == id[(slash + 1)..] && t.On == "use") is not { } trigger) return;
        if (!RoomStates.Works(this, room, trigger)) return;
        if (Near(trigger)) { RoomStates.Fire(this, room, trigger); return; }
        MoveTo(trigger.X, trigger.Z);
        int serial = ++_linkSerial, scene = Scene, copy = Copy;
        _ = Task.Run(async () =>
        {
            for (int check = 0; check < MaxArrivalChecks; check++)
            {
                TimeSpan delay;
                lock (Context.World.Sync) delay = TimeToDestination();
                await GameClock.Delay(delay);
                lock (Context.World.Sync)
                {
                    if (serial != _linkSerial || Mover == null || Scene != scene || Copy != copy || AwaitingReturn || Hp <= 0) return;
                    try
                    {
                        if (Near(trigger)) { RoomStates.Fire(this, room, trigger); return; }
                        (float x, float z) = Mover.Now();
                        (float endX, float endZ) = RouteEnd;
                        if (MathF.Abs(endX - x) + MathF.Abs(endZ - z) < 0.1f) return; // he stands, and not there
                    }
                    catch (Exception exception)
                    {
                        Log.Error(Tag, exception);
                        return;
                    }
                }
            }
        });
    }

    private bool Near(RoomTrigger trigger)
    {
        (float x, float z) = Mover!.Now();
        return Vector2.Distance(new Vector2(x, z), new Vector2(trigger.X, trigger.Z)) <= trigger.Radius + 0.3f;
    }
}
