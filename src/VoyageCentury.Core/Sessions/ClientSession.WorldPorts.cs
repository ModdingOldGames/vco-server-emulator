using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The ports on the world maps (1000001 / 1000003) and the drifters there.
///
/// World-map links are marked with the 0.70 anchor ring (4000256). Ports with an offshore dock also have a
/// city beacon (4000284). When the chart has a rendered town, the beacon floats above its buildings and
/// the ring marks the harbour. Both actions sail as far as the navigable approach.
///
/// World-map drifters (SeaWorld.Drifters): they are not fought offshore like the NPC ships. A click sails the ship alongside
/// and the crew breaks the wreck up there (ClientSession.Treasure SalvageDrifter: the same yield as offshore).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The 0.70 anchor-ring object of the world maps (ini/objects/4000256.ini "锚特效").</summary>
    public const int PortRingModel = 4000256;
    /// <summary>The 0.70 port beacon of the world maps (ini/objects/4000284.ini "公海城市").</summary>
    public const int PortBeaconModel = 4000284;
    /// <summary>Object ids of the beacons: one per world-map port link, in link id order.</summary>
    public const int FirstPortBeaconId = 937_000;
    /// <summary>MOUSE.INI state 6: the anchor (mouse\m1), the 0.70 dock cursor.</summary>
    public const int PortBeaconSelectState = 6;
    /// <summary>Pick radius of a beacon (world-map units).</summary>
    private const float PortBeaconPickRadius = 1.5f;
    private const float WorldExitReach = 0.85f;
    /// <summary>How close a ship has to come to a world-map drifter to break it up (world-map units).</summary>
    public const float WorldSalvageReach = 4f;

    private (SceneLink Link, float X, float Z, bool Dock, int Serial)? _worldExit;
    private int _salvageBound;
    private int _salvageBoundSerial;

    /// <summary>The port links of both world maps (walk-in links to an offshore scene that has a way ashore), in id order:
    /// the index is the beacon's object id offset.</summary>
    private List<SceneLink> WorldPortLinks()
        => Links.Links.Where(link => SeaWorld.IsOceanScene(link.Scene) && !link.Sail && link.Radius > 0f && link.TargetScene > 0
                && !SeaWorld.IsOceanScene(link.TargetScene) && Context.Data.Scenes.IsSea(link.TargetScene) && DockLinkOf(link.TargetScene) != null)
            .OrderBy(link => link.Id).ToList();

    /// <summary>The way ashore of an offshore scene (its walk-in link to a land scene), or null.</summary>
    private SceneLink? DockLinkOf(int offshore)
        => Links.InScene(offshore).Where(link => !link.Sail && link.Radius > 0f && link.TargetScene > 0 && !Context.Data.Scenes.IsSea(link.TargetScene))
            .OrderBy(link => link.Id).FirstOrDefault();

    /// <summary>The world-map port link a beacon object stands for, or null.</summary>
    private SceneLink? BeaconLink(int objectId)
    {
        if (objectId < FirstPortBeaconId || objectId >= FirstPortBeaconId + 1000) return null;
        List<SceneLink> ports = WorldPortLinks();
        int index = objectId - FirstPortBeaconId;
        return index < ports.Count ? ports[index] : null;
    }

    private static (float X, float Y, float Z) WorldPortBeacon(SceneLink link)
        => link.WorldMapBeaconPosition switch
        {
            [float bx, float by, float bz] => (bx, by, bz),
            [float bx, float bz] => (bx, 0f, bz),
            _ => (link.X, 0f, link.Z),
        };

    // Ring and city share the nearest reachable point at the pier. The city itself is on land.
    private (float X, float Z) WorldPortApproach(SceneLink link)
    {
        (float x, float z) = link.WorldMapRingPosition is [float rx, float rz] ? (rx, rz) : (link.X, link.Z);
        return OntoWater(link.Scene, x, z);
    }

    private (float X, float Z) WorldDeparture(SceneLink port)
    {
        var water = WorldPortApproach(port);
        if (port.WorldMapRingPosition is not [float x, float z] || SeaDistance(water.X, water.Z, x, z) > 0.9f)
            return water;

        // Leave the anchor visible beside the hull. Prefer open water on the seaward side of the pier.
        float bearing = MathF.Atan2(z - port.Z, x - port.X);
        var grid = MovementGridOf(port.Scene, atSea: true);
        for (int i = 0; i < 16; i++)
        {
            float angle = bearing + (i % 2 == 0 ? i / 2 : -(i + 1) / 2) * MathF.PI / 8;
            float sx = x + 1.65f * MathF.Cos(angle), sz = z + 1.65f * MathF.Sin(angle);
            if (grid == null || (InMainWater(grid, sx, sz) && grid.LineOfSight(water.X, water.Z, sx, sz)))
                return (sx, sz);
        }
        return water;
    }

    /// <summary>Shows the anchor ring and the beacon of every port on this world map (called on entering a sea scene).</summary>
    public void SendWorldPortMarks()
    {
        if (!OnOcean || Copy != 0) return;
        List<SceneLink> ports = WorldPortLinks();
        PrepareCitySightings(ports);
        if (!DoorProperties.All(PropertyTable.Has)) return;
        foreach (SceneLink link in Links.InScene(Scene).Where(link => !link.Sail && link.Radius > 0f && link.TargetScene > 0))
        {
            (float x, float z) = link.WorldMapRingPosition is [float rx, float rz] ? (rx, rz) : WorldPortApproach(link);
            SendPortMark(link.Id, link.Name, PortRingModel, x, 0f, z, DoorSelectState, 0f);
        }

        for (int i = 0; i < ports.Count; i++)
        {
            SceneLink link = ports[i];
            if (link.Scene != Scene) continue;
            string place = link.Name.StartsWith("To ", StringComparison.Ordinal) ? link.Name[3..] : link.Name;
            var (x, y, z) = WorldPortBeacon(link);
            SendPortMark(FirstPortBeaconId + i, place, PortBeaconModel, x, y, z, PortBeaconSelectState, PortBeaconPickRadius);
        }
    }

    private void SendPortMark(int id, string name, int model, float x, float y, float z, int selectState, float pickRadius)
    {
        var properties = new PropertyBag
        {
            ["Name"] = name,
            ["X"] = x,
            ["Y"] = y,
            ["Z"] = z,
            ["Orient"] = 0,
            ["SelectState"] = selectState,
        };
        if (pickRadius > 0f && PropertyTable.Has("CollideRadius")) properties["CollideRadius"] = pickRadius;
        if (PropertyTable.Has("ModelID")) properties["ModelID"] = model;
        Send(ScenePackets.CreateObject(id, ObjectKind.Door, model), $"(port mark {name})");
        Send(ScenePackets.ObjectProperties(id, properties), $"(port mark {name} properties)");
        Send(ScenePackets.PlaceObject(id, x, y, z), $"(place port mark {name})");
        Send(ScenePackets.ShowObject(id), $"(show port mark {name})");
    }

    /// <summary>A click on a world-map port beacon: put in at that port's dock, sailing there first when out of reach.</summary>
    public bool OnWorldPortBeaconClicked(int objectId)
    {
        if (BeaconLink(objectId) is not { } link) return false;
        if (OnOcean && Mover != null && link.Scene == Scene && Copy == 0 && !SeaSunk && !StallOpen)
            SailToWorldExit(link, dock: true);
        return true;
    }

    private void SailToWorldExit(SceneLink link, bool dock)
    {
        (float x, float z) = WorldPortApproach(link);
        (float fromX, float fromZ) = Mover!.Now();
        if (SeaDistance(fromX, fromZ, x, z) <= WorldExitReach)
        {
            if (dock) DockDirect(link);
            else UseLink(link);
            return;
        }
        MoveTo(x, z);
        _worldExit = (link, x, z, dock, ++_linkSerial);
    }

    /// <summary>Puts in at the dock of a world-map port link's offshore scene, skipping the offshore scene.</summary>
    private void DockDirect(SceneLink portLink)
    {
        SceneLink? ashore = DockLinkOf(portLink.TargetScene);
        if (ashore == null)
        {
            UseLink(portLink);
            return;
        }
        Log.Info(Tag, $"{Name} puts in directly from scene {Scene} at '{portLink.Name}' (dock of {portLink.TargetScene})");
        UseLink(ashore);
    }

    /// <summary>A click on a drifter on the world map: break it up when alongside, else sail there and break it up on arrival.</summary>
    private bool OnWorldDrifterClicked(SeaNpcState ship)
    {
        if (!OnOcean || !SeaWorld.IsDrifter(ship.Definition)) return false;
        if (ship.Dead || ship.Gone || SeaSunk || Mover == null) return true;
        (float x, float z) = Mover.Now();
        if (SeaDistance(x, z, ship.X, ship.Z) <= WorldSalvageReach)
        {
            SalvageOnMap(ship);
            return true;
        }
        if (StallOpen) return true;
        MoveTo(ship.X, ship.Z);
        _salvageBound = ship.Definition.Id;
        _salvageBoundSerial = ++_linkSerial;
        return true;
    }

    private void SalvageOnMap(SeaNpcState ship)
    {
        _salvageBound = 0;
        if (ship.Dead || ship.Gone) return;
        // WRECK-01: a wreck that holds anything is salvaged crate by crate in its own scene (ClientSession.Salvage)
        if (InWorld && EnterSalvage(ship)) return;
        Sea.Sink(ship);
        if (InWorld) SalvageDrifter(ship);
    }

    /// <summary>Once a second, before the sea exits: a ship bound for a marker takes the selected exit once it reaches the approach, and one bound
    /// for a world-map drifter breaks it up once alongside. A new order of the player's (any move) cancels both.</summary>
    private void TickWorldPorts()
    {
        TickCitySightings();
        if (_worldExit == null && _salvageBound == 0) return;
        if (!OnOcean || SeaSunk || Mover == null)
        {
            _worldExit = null;
            _salvageBound = 0;
            return;
        }
        (float x, float z) = Mover.Now();
        bool stopped = RouteLegsLeft == 0 && MathF.Abs(x - Mover.DestinationX) < 0.05f && MathF.Abs(z - Mover.DestinationZ) < 0.05f;
        if (_worldExit is { } exit)
        {
            if (exit.Serial != _linkSerial || exit.Link.Scene != Scene) _worldExit = null;
            else if (SeaDistance(x, z, exit.X, exit.Z) <= WorldExitReach)
            {
                _worldExit = null;
                if (exit.Dock) DockDirect(exit.Link);
                else UseLink(exit.Link);
                return;
            }
            else if (stopped) _worldExit = null;
        }
        if (_salvageBound != 0)
        {
            SeaNpcState? ship = Sea.Find(_salvageBound, Scene, Copy);
            if (_salvageBoundSerial != _linkSerial || ship == null || ship.Dead || ship.Gone) _salvageBound = 0;
            else if (SeaDistance(x, z, ship.X, ship.Z) <= WorldSalvageReach + (stopped ? 2f : 0f)) SalvageOnMap(ship);
            else if (stopped) _salvageBound = 0;
        }
    }
}
