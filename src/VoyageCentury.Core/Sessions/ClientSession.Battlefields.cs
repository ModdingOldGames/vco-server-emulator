using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>Sea Battlefields on the session side (SeaWorld.Battlefields): the world-map anchor marks and the entry check.</summary>
public sealed partial class ClientSession
{
    private (SeaBattlefield Battlefield, int Entrance, int Serial)? _battlefieldCourse;

    public void SailToBattlefield(SeaBattlefield battlefield, int entrance)
    {
        if (StallOpen || SeaSunk || Mover == null) return;
        (float x, float z) = Sea.EntranceAt(battlefield, entrance);
        MoveTo(x, z);
        _battlefieldCourse = (battlefield, entrance, ++_linkSerial);
    }

    private long _anchorSince;
    private bool _anchorTold, _anchorKnown;

    /// <summary>A captain whose ship lies still on an entrance without having clicked its anchor is told how to get in: once a
    /// visit, and no more once he has gone in since his login (SEA-07: nothing said that stopping there is not enough) [server].</summary>
    public void HintAtBattlefield(long now)
    {
        if (_anchorKnown || Mover == null || SeaSunk || Sea.BattlefieldRules.EntranceHintSeconds <= 0) return;
        (float x, float z) = Mover.Now();
        if (Sea.EntranceNear(Scene, x, z) is not { } battlefield)
        {
            _anchorSince = 0;
            _anchorTold = false;
            return;
        }
        if (_anchorTold) return;
        if (_battlefieldCourse != null || !LiesStill(x, z))
        {
            _anchorSince = 0;
            return;
        }
        if (_anchorSince == 0) _anchorSince = now;
        if (now - _anchorSince < Sea.BattlefieldRules.EntranceHintSeconds * 1000L) return;
        _anchorTold = true;
        SystemMessage($"Click the blue anchor to sail into the {battlefield.Name}.", SystemMessageKind.Prompt);
    }

    /// <summary>He has found the way into a battlefield: no more hints at the anchors.</summary>
    public void KnowsBattlefieldAnchors() => _anchorKnown = true;

    private bool LiesStill(float x, float z)
        => RouteLegsLeft == 0 && MathF.Abs(x - Mover!.DestinationX) < 0.05f && MathF.Abs(z - Mover.DestinationZ) < 0.05f;

    public void CheckBattlefieldCourse()
    {
        if (_battlefieldCourse is not { } course) return;
        if (course.Serial != _linkSerial || course.Battlefield.Map != Scene || SeaSunk || StallOpen || Mover == null)
        {
            _battlefieldCourse = null;
            return;
        }
        (float x, float z) = Sea.EntranceAt(course.Battlefield, course.Entrance);
        (float px, float pz) = Mover.Now();
        if (SeaDistance(x, z, px, pz) > Sea.BattlefieldRules.EntranceRadius) return;
        _battlefieldCourse = null;
        Sea.EnterBattlefield(this, course.Battlefield, course.Entrance);
    }

    /// <summary>The ship has stopped within the radius of (x, z), or is bound for a point inside it (the sea exits' rule:
    /// one merely sailing through is not taken in).</summary>
    public bool BoundInto(float x, float z, float radius)
    {
        if (Mover == null) return false;
        (float px, float pz) = Mover.Now();
        if (LiesStill(px, pz)) return true;
        (float ex, float ez) = RouteEnd;
        return (ex - x) * (ex - x) + (ez - z) * (ez - z) <= radius * radius;
    }

    /// <summary>A battlefield entrance's anchor mark on the world map, sent like a scene door (name, position, door cursor).</summary>
    public void SendBattlefieldMark(int id, string name, int model, float x, float z)
    {
        if (!DoorProperties.All(PropertyTable.Has)) return;
        var properties = new PropertyBag
        {
            ["Name"] = name,
            ["X"] = x,
            ["Y"] = 0f,
            ["Z"] = z,
            ["Orient"] = 0,
            ["SelectState"] = DoorSelectState,
        };
        if (PropertyTable.Has("ModelID")) properties["ModelID"] = model;
        Send(ScenePackets.CreateObject(id, ObjectKind.Door, model), $"(battlefield mark {name})");
        Send(ScenePackets.ObjectProperties(id, properties), $"(battlefield mark {name} properties)");
        Send(ScenePackets.PlaceObject(id, x, 0f, z), $"(place battlefield mark {name})");
        Send(ScenePackets.ShowObject(id), $"(show battlefield mark {name})");
    }

    /// <summary>The minimap ribbon name inside a battlefield ("Crete Battlefield"): every battlefield borrows the open-sea
    /// scene 1900001, which has no map name of its own (the client showed "Scene 1900001"). Sent as the 0.70 name key
    /// (IDName00006069 "Crete Battlefield", the client resolves it like a map name key), else the plain name. Null elsewhere.</summary>
    public string? BattlefieldSceneName => Sea.BattlefieldOf(this) is { } copy
        ? copy.Battlefield.NameKey.Length > 0 ? copy.Battlefield.NameKey : copy.Battlefield.Name
        : Sea.InOpenSeaBattle(this) && Sea.OpenSeaExitOf(this) is { } back ? Context.Data.SceneNameKeyOf(back.Map) is { Length: > 0 } key ? key : "High Seas"
        : InStorm ? StormRule.NameKey
        : null;

    /// <summary>The Leave button's LeaveGroup in a battlefield (false elsewhere).</summary>
    public bool LeaveBattlefield() => Sea.LeaveBattlefield(this) || Sea.LeaveOpenSeaBattle(this) || Sea.LeaveStormByButton(this);

    /// <summary>In a sea copy the host scene's own exits do not leave: a battlefield, an open-sea battle (SEA-03) or a storm.</summary>
    public bool InSeaCopyBattle => Sea.InBattlefield(this) || Sea.InOpenSeaBattle(this) || InStorm;
}
