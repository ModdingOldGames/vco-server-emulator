using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Sea exits fire while the ship is inside them. A walk-in link used to be taken only by a move whose end point lay inside
/// it and whose start lay outside (Travel.cs); a ship that stopped inside the "To the high seas" circle, drifted into it
/// or was already in it when its course changed stayed in the offshore scene. Once a second the ship's position is checked
/// against the scene's walk-in links (sea scenes only; land keeps the walk-in rule). Links the ship was inside when it
/// entered the scene are held until it has left them, so an arrival point inside an exit does not bounce it straight back.
/// The check uses the same widened reach as moves (InSeaExit / LinkReach).
///
/// Offshore scenes (sea scenes off the world maps) ask instead of moving a player's ship: as in 0.70, a ship that comes
/// into one of the scene's exits ("Go ashore", "To the high seas") opens the "Please choose" window (UILogic_Main
/// dlgExitOffing, opened by the server script `ShowShortWay`, closed by `HideShortWay` [RE]) with "Go to the Dock"
/// (sends `GoPort`) and "Go to the Open Sea" (sends `LeaveGroup`) [RE: dlgExitOffing.cpp handlers]. When the 0.70 server
/// sent ShowShortWay is not recorded; here it is while the ship is inside an exit [server estimate]. Playerbots keep the
/// walk-in rule, and a click on the exit's marker still takes that exit directly.
/// </summary>
public sealed partial class ClientSession
{
    private int _seaExitScene;
    private readonly HashSet<int> _seaExitsHeld = [];
    private bool _shortWayShown;

    /// <summary>Slack (units) beyond an exit's reach within which GoPort / LeaveGroup are still accepted: the window may
    /// have been opened a moment before the ship drifted out.</summary>
    private const float ShortWaySlack = 10f;

    private void TickSeaExits()
    {
        if (!AtSea || SeaSunk || Mover == null)
        {
            _seaExitScene = 0;
            ShowShortWay(false);
            return;
        }
        (float x, float z) = Mover.Now();
        List<SceneLink> exits = SeaExits();
        if (_seaExitScene != Scene)
        {
            _seaExitScene = Scene;
            _seaExitsHeld.Clear();
            ShowShortWay(false);
            foreach (SceneLink link in exits.Where(link => InSeaExit(link, x, z))) _seaExitsHeld.Add(link.Id);
            return;
        }
        _seaExitsHeld.RemoveWhere(id => exits.FirstOrDefault(link => link.Id == id) is not { } held || !InSeaExit(held, x, z));
        if (AsksShortWay)
        {
            ShowShortWay(exits.Any(link => !_seaExitsHeld.Contains(link.Id) && InSeaExit(link, x, z)));
            return;
        }
        // Only a ship that has stopped, or is bound for a point inside the exit, takes it: one merely sailing through a circle on
        // its way elsewhere is not pulled in (soak: a trader bound for the Istanbul mark crossed the "Birthplace sea" circle
        // and was bounced between the two ocean scenes every 2 s).
        (float endX, float endZ) = RouteEnd;
        bool stopped = RouteLegsLeft == 0 && MathF.Abs(x - Mover.DestinationX) < 0.05f && MathF.Abs(z - Mover.DestinationZ) < 0.05f;
        SceneLink? inside = exits.FirstOrDefault(link => !_seaExitsHeld.Contains(link.Id) && InSeaExit(link, x, z)
            && (stopped || InSeaExit(link, endX, endZ)));
        if (inside == null) return;
        Log.Debug(Tag, $"{Name} is inside sea exit '{inside.Name}' ({inside.Id})");
        _seaExitScene = 0;
        UseLink(inside);
    }

    /// <summary>The walk-in exits of the ship's scene (not the docker's sail link).</summary>
    private List<SceneLink> SeaExits() => Links.InScene(Scene).Where(link => !link.Sail && link.Radius > 0f && link.TargetScene > 0).ToList();

    /// <summary>A player's ship in an offshore scene (a sea scene off the world maps; not the prologue and instance seas
    /// 19xxxxx, whose ways out are scripted) is asked where to go (dlgExitOffing).</summary>
    private bool AsksShortWay => !IsBot && AtSea && !OnOcean && Context.Data.Scenes.IsSea(Scene) && Scene / 100000 != 19;

    /// <summary>Opens or closes the client's "Please choose" window (ShowShortWay / HideShortWay), once per change.</summary>
    private void ShowShortWay(bool show)
    {
        if (show == _shortWayShown) return;
        _shortWayShown = show;
        Send(UiPackets.Custom(show ? "ShowShortWay" : "HideShortWay"), show ? "(offshore exit: go to the dock or the open sea?)" : "(offshore exit window closed)");
    }

    /// <summary>The offshore exit to the port (a walk-in exit to a land scene) or to the high seas (one to a world map).</summary>
    public SceneLink? ShortWay(bool toPort)
        => SeaExits().Where(link => toPort ? !Context.Data.Scenes.IsSea(link.TargetScene) : SeaWorld.IsOceanScene(link.TargetScene))
            .OrderBy(link => Mover == null ? 0f : link.DistanceTo(Mover.Now().X, Mover.Now().Z)).FirstOrDefault();

    /// <summary>
    /// "Go to the Dock" (GoPort) or "Go to the Open Sea" (LeaveGroup) from the dlgExitOffing window: takes the offshore scene's
    /// exit to the port or to the high seas while the ship is inside one of the scene's exits. False when the ship is not in
    /// an offshore scene (LeaveGroup then keeps its other meaning).
    /// </summary>
    public bool TakeShortWay(bool toPort)
    {
        if (!AsksShortWay || Mover == null) return false;
        List<SceneLink> exits = SeaExits();
        if (exits.Count == 0) return false;
        if (SeaSunk) return true;
        (float x, float z) = Mover.Now();
        if (!exits.Any(link => link.DistanceTo(x, z) <= SeaExitReach(Context, link) + ShortWaySlack))
        {
            ShowShortWay(false);
            SystemMessage("Sail into the harbour mouth or out to the open-sea exit first.", SystemMessageKind.Prompt);
            return true;
        }
        SceneLink? link = ShortWay(toPort);
        if (link == null)
        {
            SystemMessage(toPort ? "There is no dock to put in at from these waters." : "There is no way out to the open sea from these waters.", SystemMessageKind.Prompt);
            return true;
        }
        ShowShortWay(false);
        Log.Info(Tag, $"{Name} chooses '{(toPort ? "Go to the Dock" : "Go to the Open Sea")}' in scene {Scene}");
        UseLink(link);
        return true;
    }

    /// <summary>
    /// A course set into an exit the ship is held in (it arrived inside it) is a deliberate one: the hold ends, so the exit
    /// fires (or, offshore, asks) once the ship is there. Before, a ship put on the world map by "Go to the Open Sea" lay
    /// inside the Athens mark's reach, and sailing back onto the mark did nothing until it had sailed out and in again.
    /// </summary>
    private void ReleaseSeaExitsAt(float x, float z)
    {
        if (_seaExitsHeld.Count == 0 || !AtSea) return;
        foreach (SceneLink link in SeaExits().Where(link => _seaExitsHeld.Contains(link.Id) && InSeaExit(link, x, z))) _seaExitsHeld.Remove(link.Id);
    }

    /// <summary>The exits the ship is inside now are held (as at a scene entry): they fire only after it has left them.</summary>
    public void HoldSeaExits() => _seaExitScene = 0;

    /// <summary>
    /// Whether a ship at (x, z) is inside a sea exit. Same reach as a move into the link (LinkReach): the radius, widened by
    /// the distance to the nearest water for links whose centre lies on land (ocean port marks sit on the coast, up to 13
    /// units inland), so a ship that stopped at the coast in front of a port mark enters the port on the next tick.
    /// </summary>
    public bool InSeaExit(SceneLink link, float x, float z) => link.Radius > 0f && link.DistanceTo(x, z) <= SeaExitReach(Context, link);
}
