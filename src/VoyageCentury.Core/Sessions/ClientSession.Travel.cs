using System.Numerics;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    /// <summary>Looks at a traveller who stands still before an arrival is given up.</summary>
    private const int MaxArrivalChecks = 40;
    private const float ArrivalSlack = 1.5f;

    /// <summary>The way a door of our own models looks, in tenths of a degree from north, clockwise.</summary>
    internal static int OwnDoorFacing(SceneLink door) => door.Model is >= 4990000 and < 4995000 ? ((int)MathF.Round(door.Orient * 10f) % 3600 + 3600) % 3600 : 0;

    private static readonly string[] DoorProperties = ["Name", "X", "Y", "Z", "Orient"];
    private static bool _doorPropertiesReported;

    private int _linkSerial;

    /// <summary>SelectState of door objects: the door cursor (window/MOUSE.INI state 5; no MouseShape.ini section).</summary>
    public const int DoorSelectState = 5;

    private SceneLinkData Links => SceneLinks.Load(Context.Settings);

    public void SendSceneLinks()
    {
        _linkSerial++;
        // a battlefield copy shows none of its host scene's exits (it is left by the Leave button)
        if (InSeaCopyBattle) return;
        // the boarding deck (1016014, data of a Barcelona suburb way) has no exits: the fight ends it (BoardingDirectory)
        if (OnBoardingDeck) return;
        if (ArenaShut) return;
        SendDock();
        List<SceneLink> doors = Links.InScene(Scene).Where(link => !(OnOcean && !link.Sail && link.Radius > 0f && link.TargetScene > 0)
            && (link.HasObject || ShowsGate(link))).ToList();
        if (doors.Count == 0) return;
        if (!DoorProperties.All(PropertyTable.Has))
        {
            if (!_doorPropertiesReported)
                Log.Warn(Tag, "scene doors are not shown: properties.json needs X, Y and Z (Float)");
            _doorPropertiesReported = true;
            return;
        }
        foreach (SceneLink door in doors)
        {
            var properties = new PropertyBag
            {
                ["Name"] = door.Name,
                ["X"] = door.X,
                ["Y"] = door.Y,
                ["Z"] = door.Z,
                ["Orient"] = door.Orient,
                // MOUSE.INI state 5 (men1-3, a door swinging open): the original client shows that cursor over the object and
                // sends one Interact on a click (live 0.70, audit 101); without SelectState the object is not pickable.
                ["SelectState"] = DoorSelectState,
            };
            if (door.ModelId > 0 && PropertyTable.Has("ModelID")) properties["ModelID"] = door.ModelId;
            Send(ScenePackets.CreateObject(door.Id, ObjectKind.Door, DoorModel(door)), $"(door {door.Name})");
            Send(ScenePackets.ObjectProperties(door.Id, properties), $"(door {door.Name} properties)");
            // Placed as well: a client that builds the door before it reads X/Y/Z (0.70) would leave it at the origin.
            // The client turns an object by its placement only; our own doors (wall props) look away from their wall, 0.70's marks are round.
            Send(ScenePackets.PlaceObject(door.Id, door.X, door.Y, door.Z, orient: OwnDoorFacing(door)), $"(place door {door.Name})");
            Send(ScenePackets.ShowObject(door.Id), $"(show door {door.Name})");
        }
    }

    /// <summary>
    /// The object a door is drawn with: its own model, else the ordinary gate 4000190, also for caves, mazes, their floors
    /// and exits. Only the entrance to an instance copy is the 0.70 instance gate 7000001 (effect\fuben: the light cone with
    /// the turning ribbons); its link names it (SceneLinks.AlignInstancePortals). 0.70 has the two objects for this and BBO
    /// uses them so (owner 2026-12-26; replaces his rc10 wish that every dungeon door looks like the instance portal, with
    /// which the open cave and the instance beside it could not be told apart).
    /// </summary>
    private int DoorModel(SceneLink door) => door.HasObject ? door.Model : Links.GateModel;

    /// <summary>
    /// A walk-in exit on land (city gate, port gate, suburb road) is marked with the 0.70 gate object (4000190 "å¤§é—¨": the
    /// blue anchor over a turning ring of light), so the way out can be seen, shows the door cursor and can be clicked; walking
    /// into its circle still crosses as before. Exits that lead nowhere (a closed tavern) stay unmarked.
    /// The exits of an offshore scene ("Go ashore", "To the high seas") carry the same gate on the water, so the harbour
    /// mouth and the way out to the open sea can be seen from the ship; sailing into one opens the dlgExitOffing choice
    /// (ClientSession.SeaExits.cs), a click on the gate sails there and takes it [server: 0.70 shows only the minimap's
    /// "go ashore" mark]. World-map markers are sent by SendWorldPortMarks.
    /// </summary>
    private bool ShowsGate(SceneLink link)
        => Links.GateModel > 0 && !link.Sail && link.Radius > 0f && link.TargetScene > 0
           && (!AtSea && !Context.Data.Scenes.IsSea(link.Scene)
               || AtSea && Context.Data.Scenes.IsSea(link.Scene) && !SeaWorld.IsOceanScene(link.Scene));

    public bool OnLinkClicked(int objectId)
    {
        if (Mover == null) return false;
        if (Sea.OnBattlefieldMarkClicked(this, objectId)) return true;
        SceneLink? link = Links.Find(Scene, objectId);
        if (link == null) return false;
        if (OnOcean && !link.Sail && link.Radius > 0f && link.TargetScene > 0)
        {
            if (!SeaSunk && !StallOpen && Copy == 0) SailToWorldExit(link, dock: false);
            return true;
        }
        _askedAt = link;
        (float x, float z) = Mover.Now();
        if (link.DistanceTo(x, z) <= LinkReach(link, Links.UseRange))
        {
            UseLink(link);
            return true;
        }
        if (StallOpen) return true;
        MoveTo(link.X, link.Z);
        WatchArrival(link);
        return true;
    }

    public void OnMoveRequested(float x, float z)
    {
        _linkSerial++;
        _askedAt = null;
        if (_refusedAt is { } refused && refused.Link.DistanceTo(x, z) > RefusalLeave) _refusedAt = null;
        InterruptResipiscence("you moved");
        if (Mover == null || OnOcean || (AtSea && SeaSunk)) return;
        (float fromX, float fromZ) = Mover.Now();
        ReleaseSeaExitsAt(x, z);
        SceneLink? link = LinkEnteredBy(fromX, fromZ, x, z);
        // offshore, a move into an exit opens the dlgExitOffing choice instead (ClientSession.SeaExits.cs)
        if (link != null && !(AsksShortWay && !link.Sail)) WatchArrival(link);
    }

    public bool SailByLink()
    {
        if (Mover == null || OnBoardingDeck) return false;
        if (AtSea)
        {
            SceneLink? home = Links.SailBackFrom(Scene);
            if (home == null || !Context.Data.Scenes.Exists(home.Scene)) return false;
            _linkSerial++;
            Log.Info(Tag, $"{Name} comes ashore in scene {home.Scene}");
            (float ashoreX, float ashoreY, float ashoreZ) = Links.AshoreAt(home);
            GoTo(home.Scene, ashoreX, ashoreY, ashoreZ);
            return true;
        }
        SceneLink? link = Links.SailFrom(Scene);
        if (link == null || !Context.Data.Scenes.Exists(link.TargetScene)) return false;
        UseLink(link);
        return true;
    }

    /// <param name="agreed">The silver he has said yes to (PayAtDoor).</param>
    private void UseLink(SceneLink link, int agreed = 0)
    {
        _linkSerial++;
        // A stall keeps its owner in place: no door or exit while it is open (a click or an arrival watched before it opened).
        if (StallOpen) return;
        if (SceneLocked()) return;
        if (OnBoardingDeck) return;
        if (ArenaShut)
        {
            RefuseAt(link, "This way is closed.", SystemMessageKind.Information);
            return;
        }
        if (link.TargetScene <= 0 || !Context.Data.Scenes.Exists(link.TargetScene))
        {
            RefuseAt(link, link.Message.Length > 0 ? link.Message : "This way is closed.", SystemMessageKind.Information);
            return;
        }
        if (DoorStaysShut(link)) return;
        if (link.When.Count > 0 && !RememberedAny(link.When))
        {
            RefuseAt(link, link.Message.Length > 0 ? link.Message : "This way is closed.", SystemMessageKind.Information);
            return;
        }
        if (link.RequiredItem.Length > 0 && OwnedAnywhere(link.RequiredItem) <= 0)
        {
            RefuseAt(link, link.Message.Length > 0 ? link.Message : $"You need the {Context.Data.NameOf(link.RequiredItem)} to pass.");
            return;
        }
        // AUDIT 60: colony scenes are a guild's own copy; from outside they are only reached through the Colonial Minister
        // ("Go to our colony" / Colony visit), which checks membership and the lock. GM /go stays free.
        if (link.TargetScene / 1000 is >= 1701 and <= 1704 && Scene / 1000 is < 1701 or > 1704)
        {
            RefuseAt(link, "Colonies are reached through a Colonial Minister (\"Go to our colony\").");
            return;
        }
        int fee = FeeOf(link);
        if (fee > agreed && Money >= fee)
        {
            AskAtDoor(link, fee);
            return;
        }
        if (!InstanceDirectory.Of(Context).Admit(this, link.TargetScene, link.Instance)) return;
        if (fee > 0)
        {
            if (Money < fee)
            {
                RefuseAt(link, link.Message.Length > 0 ? link.Message : $"Passing costs {fee:N0} silver coins.");
                return;
            }
            SetMoney(Money - fee);
            SystemMessage($"You pay {fee:N0} silver coins to pass.");
        }
        Log.Info(Tag, $"{Name} takes '{link.Name}' from scene {Scene} to scene {link.TargetScene}");
        if (SeaWorld.IsOceanScene(link.TargetScene) && !SeaWorld.IsOceanScene(link.Scene)
            && Links.InScene(link.TargetScene).FirstOrDefault(port => port.TargetScene == link.Scene && !port.Sail && port.Radius > 0) is { } origin)
        {
            var departure = WorldDeparture(origin);
            GoTo(link.TargetScene, departure.X, link.TargetY, departure.Z);
            return;
        }
        GoTo(link.TargetScene, link.TargetX, link.TargetY, link.TargetZ);
    }

    /// <summary>What the door costs him now: nothing while a task that leads through it is open.</summary>
    public int FeeOf(SceneLink link) => link.FreeFor.Any(QuestActive) ? 0 : link.Fee;

    /// <summary>Asks before the silver is taken, as seldom as a refusal is repeated; a click after his no asks at once.</summary>
    private void AskAtDoor(SceneLink link, int fee)
    {
        string text = (link.Message.Length > 0 ? link.Message : $"Passing costs {fee:N0} silver coins.") + " Do you pay?";
        bool clicked = _askedAt == link && _payment == null;
        if (ToldAlready(link, text) && !clicked) return;
        _refusedAt = (link, text, GameClock.TickCount64);
        AskToPay(text, () => PayAtDoor(link, fee));
    }

    private void PayAtDoor(SceneLink link, int fee)
    {
        if (Mover == null || Hp <= 0 || Scene != link.Scene) return;
        (float x, float z) = Mover.Now();
        if (link.DistanceTo(x, z) > LinkReach(link, Links.UseRange))
        {
            SystemMessage("You have left the door: go back to it to pay.");
            return;
        }
        UseLink(link, fee);
    }

    private (SceneLink Link, string Text, long At)? _refusedAt;

    /// <summary>Metres from a portal that end the visit: coming back, the traveller is told again why it stays shut [server].</summary>
    private const float RefusalLeave = 12f;

    /// <summary>Milliseconds after which a player still standing there is told again [server].</summary>
    private const long RefusalAgain = 30_000;

    /// <summary>A click on the portal asks for an answer: only a repeat within this time (ms) is left out [server].</summary>
    private const long RefusalClickAgain = 5_000;

    /// <summary>The portal the player clicked last, until he walks somewhere else.</summary>
    private SceneLink? _askedAt;

    /// <summary>
    /// Says why a portal does not let the player through: once a visit to who steps into it, and again to who clicks it. Every
    /// step back into its circle tries the portal again, and each try wrote the line again ("You need the Key of the Pyramid
    /// to enter" four times, players' report 2026-12-24). Auto Navigate clicks a shut door to hear the reason.
    /// </summary>
    private void RefuseAt(SceneLink link, string text, SystemMessageKind kind = SystemMessageKind.Prompt)
    {
        if (ToldAlready(link, text)) return;
        _refusedAt = (link, text, GameClock.TickCount64);
        SystemMessage(text, kind);
    }

    private bool ToldAlready(SceneLink link, string text)
    {
        long again = _askedAt == link ? RefusalClickAgain : RefusalAgain;
        _askedAt = null;
        return _refusedAt is { } last && last.Link == link && last.Text == text && GameClock.TickCount64 - last.At < again;
    }

    private void GoTo(int scene, float x, float y, float z)
    {
        ForceLand = false;
        // A link's arrival point off the walk grid (inside rock: the 0.70 Hurricane floors) moves to the nearest walkable cell.
        if (!Context.Data.Scenes.IsSea(scene) && MovementGridOf(scene, atSea: false) is { } walk && !walk.IsWalkable(x, z)
            && walk.NearestWalkable(x, z, 40) is { } open)
            (x, z) = open;
        SendLeaveScene();
        EnterScene(scene, new Vector3(x, y, z));
    }

    /// <summary>Takes the link once the traveller has reached it. Only looks at someone who stands still are counted: a ship
    /// turning in a manoeuvre is looked at once a chord (0.4 s), and a slowly turning one sailed more than 40 chords to a gate,
    /// so the count ran out on the way and she lay at the gate for ever. A route has an end, and a new order ends the
    /// watch.</summary>
    private void WatchArrival(SceneLink link)
    {
        int serial = ++_linkSerial;
        int scene = Scene;
        TimeSpan delay = TimeToDestination();
        _ = Task.Run(async () =>
        {
            int still = 0;
            while (still < MaxArrivalChecks)
            {
                await GameClock.Delay(delay);
                lock (Context.World.Sync)
                {
                    if (serial != _linkSerial || Mover == null || Scene != scene) return;
                    try
                    {
                        float reach = LinkReach(link, ArrivalSlack);
                        (float x, float z) = Mover.Now();
                        if (link.DistanceTo(x, z) <= reach)
                        {
                            UseLink(link);
                            if (Scene == scene) WaitOnSill(link);
                            return;
                        }
                        (float endX, float endZ) = RouteEnd;
                        if (link.DistanceTo(endX, endZ) > reach) return;
                        if (RouteLegsLeft == 0 && Mover.SecondsLeft <= 0f) still++;
                        delay = TimeToDestination();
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

    private SceneLink? _sill;

    /// <summary>A room of ours may have no other ground to wait on: who was held back on its sill because he is under attack goes out
    /// as soon as he may. He may fight, turn or pick something up meanwhile; stepping off the sill ends it.</summary>
    private void WaitOnSill(SceneLink link)
    {
        if (!OpenVCO.Formats.Scenes.RoomFile.IsRoom(Scene) || LockedFor <= TimeSpan.Zero || _sill == link) return;
        _sill = link;
        int scene = Scene;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                TimeSpan wait;
                lock (Context.World.Sync) wait = LockedFor;
                await GameClock.Delay(TimeSpan.FromMilliseconds(Math.Clamp(wait.TotalMilliseconds, 100, 1000)));
                lock (Context.World.Sync)
                {
                    try
                    {
                        if (_sill != link) return;
                        bool there = Mover != null && Scene == scene && Hp > 0 && !StallOpen;
                        if (there)
                        {
                            (float x, float z) = Mover!.Now();
                            there = link.DistanceTo(x, z) <= LinkReach(link, ArrivalSlack);
                        }
                        if (there && LockedFor > TimeSpan.Zero) continue;
                        _sill = null;
                        if (there) UseLink(link);
                        return;
                    }
                    catch (Exception exception)
                    {
                        _sill = null;
                        Log.Error(Tag, exception);
                        return;
                    }
                }
            }
        });
    }

    private TimeSpan TimeToDestination()
    {
        if (Mover == null) return TimeSpan.FromMilliseconds(200);
        (float x, float z) = Mover.Now();
        float dx = Mover.DestinationX - x;
        float dz = Mover.DestinationZ - z;
        float seconds = MathF.Sqrt(dx * dx + dz * dz) / MathF.Max(0.5f, Mover.Speed);
        return TimeSpan.FromSeconds(Math.Clamp(seconds + 0.15f, 0.2f, 600f));
    }
}
