using OpenVCO.Formats;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The pier of an offshore scene and the "Leave" button.
///
/// Pier: every offshore scene ("Athens Offshore", 10NN003) has a clickable dock in front of its port wall. Its place is the
/// scene's own dock door, the label "MEN..." of group "npc" in the scene's main model (Athens 1024003: MEN02403 at (399.8,
/// 257.7), by the port's gate; "men_sealand" labels are skipped), else the scene's "Go ashore" exit. The 0.70 offshore models
/// carry no jetty mesh, so the dock is an invisible pick object (model 4000065, MODVISIBLE 0, as the gathering markers) with
/// the anchor cursor (MOUSE.INI state 6: mouse\m1/m2, the 0.70 dock cursor; MouseShape.ini remaps state 3 to the crosshair).
/// A click sails the ship to the water in front of it and puts in at the port, as "Go to the Dock" (GoPort) does
/// [server: 0.70 pier objects are placed by the original server for some ports only, with no recorded placement].
///
/// Leave: the 0.70 HUD button Other_00000546 ("切出场景", interface\part12.tga; disabled face part14.tga) is driven by the
/// server script `CanLeaveGroup <state>` (-1 disabled, 0 hidden, 1 scene, 2 collecting field) and sends `LeaveGroup`
/// (wn_3dwnd strings, Suspend.ini [CanLeaveGroup2]). Offshore it shows while the ship may leave for the world map and
/// greys out while leaving is refused (attacked within LeaveSceneLockSeconds, a boarding fight, prison): the click then says
/// why. A click takes the scene's high-seas exit from anywhere in the scene (TakeShortWay).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Object id of the offshore pier (one per scene; below the gathering objects 900000+).</summary>
    public const int DockObjectId = 899_900;
    /// <summary>MOUSE.INI state 6: the anchor (mouse\m1, m2), the 0.70 dock cursor.</summary>
    public const int DockSelectState = 6;
    /// <summary>Pick radius of the pier (the client widens SelectState 6 objects up to this).</summary>
    private const float DockPickRadius = 10f;
    /// <summary>How close to the water in front of the pier a ship has to come to put in.</summary>
    private const float DockReach = 14f;

    private static readonly Dictionary<(string Root, int Scene), (float X, float Z)?> DockDoors = [];
    private LeaveGroupState _leaveGroupSent = LeaveGroupState.Hidden;
    private int _leaveGroupScene;

    /// <summary>The dock door of an offshore scene (its "MEN" label), else its "Go ashore" exit; null when it has no way ashore.</summary>
    public static (float X, float Z)? DockDoor(ServerContext context, int scene)
    {
        SceneLink? ashore = SceneLinks.Load(context.Settings).InScene(scene).Where(link => !link.Sail && link.Radius > 0f && link.TargetScene > 0
            && !context.Data.Scenes.IsSea(link.TargetScene)).FirstOrDefault();
        if (ashore == null) return null;
        string root = context.Settings.ResourcePath;
        lock (DockDoors)
        {
            if (!DockDoors.TryGetValue((root, scene), out (float X, float Z)? door))
                DockDoors[(root, scene)] = door = LabelledDockDoor(root, scene);
            return door ?? (ashore.X, ashore.Z);
        }
    }

    private static (float X, float Z)? LabelledDockDoor(string root, int scene)
    {
        try
        {
            var locator = new ResourceLocator(root);
            string? sceneFile = locator.FindScene(scene);
            if (sceneFile == null) return null;
            foreach (SceneModelEntry entry in SceneDefinition.Load(sceneFile).Models)
            {
                if (!entry.IsMainModel) continue;
                (string Path, string Folder)? found = locator.FindSceneModel(entry);
                if (found == null) continue;
                GmModel model = GmModel.Load(found.Value.Path);
                GmLabel? men = model.Labels.FirstOrDefault(label => label.Group.Equals("npc", StringComparison.OrdinalIgnoreCase)
                    && label.Name.StartsWith("men", StringComparison.OrdinalIgnoreCase)
                    && !label.Name.Contains("sealand", StringComparison.OrdinalIgnoreCase));
                if (men != null) return (men.Position.X, men.Position.Z);
            }
        }
        catch (Exception exception) when (exception is IOException or FormatException or UnauthorizedAccessException)
        {
            Log.Debug("Dock", $"scene {scene}: no dock label ({exception.Message})");
        }
        return null;
    }

    /// <summary>Where a ship lies at the pier: the main water nearest the dock door.</summary>
    private (float X, float Z) DockWater((float X, float Z) door)
        => MovementGrid is { IsWaterLevel: true } grid && Afloat(grid, door.X, door.Z) is { } water ? water : door;

    /// <summary>Shows the pier of an offshore scene (called with the scene's doors).</summary>
    private void SendDock()
    {
        if (!HasOffshoreWays || DockDoor(Context, Scene) is not { } door || ShortWay(toPort: true) == null) return;
        Send(ScenePackets.CreateObject(DockObjectId, ObjectKind.Door, GatherMarkerModel), "(pier)");
        Send(ScenePackets.ObjectProperties(DockObjectId, new PropertyBag
        {
            ["Name"] = "Pier",
            ["X"] = door.X,
            ["Y"] = 0f,
            ["Z"] = door.Z,
            ["SelectState"] = DockSelectState,
            ["CollideRadius"] = DockPickRadius,
        }), "(pier properties)");
        Send(ScenePackets.PlaceObject(DockObjectId, door.X, 0f, door.Z), "(place pier)");
        Send(ScenePackets.ShowObject(DockObjectId), "(show pier)");
    }

    /// <summary>A click on the pier: sail to it and put in at the port ("Go to the Dock").</summary>
    public bool OnDockClicked(int objectId)
    {
        if (objectId != DockObjectId || Mover == null || !HasOffshoreWays) return false;
        if (SeaSunk || StallOpen) return true;
        SceneLink? port = ShortWay(toPort: true);
        if (port == null || DockDoor(Context, Scene) is not { } door) return true;
        (float bx, float bz) = DockWater(door);
        (float x, float z) = Mover.Now();
        if (Dist(x, z, bx, bz) <= DockReach)
        {
            PutIn(port);
            return true;
        }
        MoveTo(bx, bz);
        // watched by the once-a-second sea tick (TickOffshore); any new order (a move, a door) ends the watch
        _dockSerial = ++_linkSerial;
        _dockWater = (bx, bz);
        return true;
    }

    private int _dockSerial = -1;
    private (float X, float Z) _dockWater;

    /// <summary>Once a second at sea: the Leave button's state, and a ship bound for the pier puts in once she is there.</summary>
    private void TickOffshore()
    {
        RefreshLeaveGroup();
        if (_dockSerial < 0) return;
        if (_dockSerial != _linkSerial || Mover == null || !HasOffshoreWays || SeaSunk || ShortWay(toPort: true) is not { } port)
        {
            _dockSerial = -1;
            return;
        }
        (float x, float z) = Mover.Now();
        if (Dist(x, z, _dockWater.X, _dockWater.Z) <= DockReach)
        {
            _dockSerial = -1;
            PutIn(port);
            return;
        }
        (float endX, float endZ) = RouteEnd;
        if (Dist(endX, endZ, _dockWater.X, _dockWater.Z) > DockReach) _dockSerial = -1;
    }

    private void PutIn(SceneLink port)
    {
        if (LeaveRefused(say: true)) return;
        ShowShortWay(false);
        Log.Info(Tag, $"{Name} puts in at the pier of scene {Scene}");
        UseLink(port);
    }

    /// <summary>An offshore scene of the shared world: instance copies (sea battlefields, SeaWorld.Battlefields) keep their own
    /// Leave button and ways out.</summary>
    private bool HasOffshoreWays => AsksShortWay && Copy == 0;

    private static float Dist(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>Leaving the scene is refused now: attacked within <see cref="LeaveSceneLockSeconds"/>, a boarding fight, prison.
    /// With say, the reason goes to the chat.</summary>
    private bool LeaveRefused(bool say)
    {
        if (InBoardingFight)
        {
            if (say) SystemMessage("You cannot leave in the middle of a boarding fight.", SystemMessageKind.Prompt);
            return true;
        }
        if (say) return SceneLocked();
        return Imprisoned || _attackedAt != 0 && Environment.TickCount64 - _attackedAt < LeaveSceneLockSeconds * 1000L;
    }

    /// <summary>Sends the Leave button's state again (the client reported its scene loaded: a script that came in while it was
    /// still loading is lost, seen in Alexandria Offshore, where CanLeaveGroup went out 0.3 s after the scene change).</summary>
    public void ResendLeaveGroup()
    {
        if (_leaveGroupSent == LeaveGroupState.Hidden) return;
        _leaveGroupScene = 0;
        RefreshLeaveGroup();
    }

    /// <summary>The Leave button's state for the client (CanLeaveGroup), sent once per change and again in each new scene.</summary>
    private void RefreshLeaveGroup()
    {
        // a sea battlefield drives the button itself (SeaWorld.Battlefields: shown, greyed under attack)
        if (Sea.InBattlefield(this))
        {
            _leaveGroupSent = LeaveGroupState.Hidden;
            return;
        }
        LeaveGroupState state = !InWorld || !HasOffshoreWays || SeaSunk || Mover == null || ShortWay(toPort: false) == null ? LeaveGroupState.Hidden
            : LeaveRefused(say: false) ? LeaveGroupState.Disabled : LeaveGroupState.Scene;
        if (state == _leaveGroupSent && (Scene == _leaveGroupScene || state == LeaveGroupState.Hidden)) return;
        _leaveGroupSent = state;
        _leaveGroupScene = Scene;
        Send(UiPackets.CanLeaveGroup(state), $"(leave button {state})");
    }
}
