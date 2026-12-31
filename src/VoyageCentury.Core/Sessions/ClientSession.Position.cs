using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Where a character is saved. Every save records the position (not only a clean disconnect: a client that is closed or a
/// server that is stopped never runs that, and the next login used to start wherever the last clean exit had been). A
/// captain saved at sea is saved at the last port he sailed from, beside its Docker, with the ship at the dock: the sea
/// and ocean scenes are not resumed (as the C++ reference server's ship recovery, "brought back to the last port you
/// visited"; no original source documents logging out at sea).
/// </summary>
public sealed partial class ClientSession
{
    private void SnapshotPosition()
    {
        if (Mover == null || Scene == 0) return;
        // Never resume at full HP among the monsters by logging out while fallen.
        // nor on the boarding deck (a copy that does not outlive the fight): in port, as at sea
        if (Fallen || AtSea || Context.Data.Scenes.IsSea(Scene) || Scene == Rule.Boarding.DeckScene)
        {
            (int port, float[]? at) = PortLanding();
            Character.Scene = port;
            Character.Position = at;
            return;
        }
        // who sits is saved where he gets up: the seat itself may hang over the water or stand off the walkable ground
        (float x, float z) = _seat != null ? (_seat.StandX, _seat.StandZ) : Mover.Now();
        Character.Position = [MathF.Round(x, 2), MathF.Round(Height, 2), MathF.Round(z, 2)];
        Character.Scene = Scene;
    }

    /// <summary>A record saved at sea by an older build: move it to its last port before the scene is entered.</summary>
    private void MoveSavedSeaPositionAshore()
    {
        if (Character.Scene == 0 || !Context.Data.Scenes.Exists(Character.Scene) || !Context.Data.Scenes.IsSea(Character.Scene)) return;
        int from = Character.Scene;
        (Character.Scene, Character.Position) = PortLanding(from);
        Log.Info(Tag, $"{Name} was saved at sea in scene {from}: starts in port scene {Character.Scene}");
    }

    /// <summary>The port to come ashore in (the last port sailed from, else the port this sea belongs to, else the start
    /// scene) and the spot beside its Docker (SceneLinkData.AshoreAt), or null for the scene's spawn point.</summary>
    private (int Scene, float[]? Position) PortLanding(int? seaScene = null)
    {
        int sea = seaScene ?? Scene;
        int port = Character.LastPort;
        // A dock is a walked SEA CITY scene: it counts as a port when it has a berth (sail link).
        if (port == 0 || !Context.Data.Scenes.Exists(port) || (Context.Data.Scenes.IsSea(port) && Links.SailFrom(port) == null))
            port = Links.SailBackFrom(sea)?.Scene ?? 0;
        if (port == 0 || !Context.Data.Scenes.Exists(port)) port = WorldSettings.StartScene;
        SceneLink? dock = Links.SailFrom(port) ?? Links.Links.FirstOrDefault(link => link.Sail && link.Scene / 1000 == port / 1000 && Context.Data.Scenes.Exists(link.Scene));
        if (dock == null) return (port, null);
        (float x, float y, float z) = Links.AshoreAt(dock);
        return (dock.Scene, [x, y, z]);
    }
}
