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
        bool stopped = RouteLegsLeft == 0 && MathF.Abs(px - Mover.DestinationX) < 0.05f && MathF.Abs(pz - Mover.DestinationZ) < 0.05f;
        if (stopped) return true;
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
        : null;

    /// <summary>The Leave button's LeaveGroup in a battlefield (false elsewhere).</summary>
    public bool LeaveBattlefield() => Sea.LeaveBattlefield(this) || Sea.LeaveOpenSeaBattle(this);

    /// <summary>In a sea copy left only by its Leave button: a battlefield or an open-sea battle (SEA-03).</summary>
    public bool InSeaCopyBattle => Sea.InBattlefield(this) || Sea.InOpenSeaBattle(this);
}
