using System.Numerics;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>A storm adrift on a world map: seen by everybody there, moving on one straight course until it blows out.</summary>
public sealed class ChartStorm
{
    public required int Id { get; init; }
    public required int Map { get; init; }
    public required Mover Mover { get; init; }
    public long Until { get; init; }
    public (float X, float Z) At => Mover.Now();
}

/// <summary>A private copy of the storm scene for one ship and the party members who were with her.</summary>
public sealed class StormScene
{
    public required InstanceCopy Copy { get; init; }
    public int Scene { get; init; }
    public float X { get; init; }
    public float Z { get; init; }
    /// <summary>Since when nobody has been in the copy (0 = somebody is).</summary>
    public long EmptySince { get; set; }
}

/// <summary>
/// The storms of the high seas (StormRules has the sources): clouds drifting along the sea lanes of the world maps, away from
/// ports, battlefield marks, drifters and the waters of the first voyages. A ship under way that comes into one is taken, with
/// her party members near by, into a copy of the 0.70 storm scene 1900003, as pirates take her into an open-sea battle
/// (SeaWorld.OpenSea); she comes back to her place on the chart. What happens inside is in ClientSession.Storm. A ship lying
/// still on the chart is passed over [server choice: nobody away from the keys is drawn in].
/// </summary>
public sealed partial class SeaWorld
{
    private const int FirstStormId = 938_000;
    private const int LastStormId = 938_999;
    private readonly Dictionary<int, ChartStorm> _storms = [];
    private readonly Dictionary<int, StormScene> _stormByCopy = [];
    private readonly Dictionary<ClientSession, (int Map, float X, float Z)> _stormReturn = [];
    // by captain's name, so that they outlast a new login
    private readonly Dictionary<string, long> _stormCalmUntil = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (long Since, int Seconds)> _stormLessons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ClientSession, int> _stormWarned = [];
    private int _nextStormId = FirstStormId;
    private long _nextStormTick;
    private (float X, float Z)? _stormWaters;

    public StormRules StormRules => Data.Rules.Storm;

    public int StormHost => StormRules.Scene;

    public bool StormsOn => StormRules.Enabled && _context.Data.Scenes.Exists(StormHost);

    public List<ChartStorm> StormsOnMap(int map) => _storms.Values.Where(storm => storm.Map == map).ToList();

    public ChartStorm? StormAt(int objectId) => _storms.GetValueOrDefault(objectId);

    public StormScene? StormSceneOf(ClientSession session)
        => session.Copy != 0 && _stormByCopy.TryGetValue(session.Copy, out StormScene? storm) && session.Scene == storm.Scene ? storm : null;

    public bool InStormScene(ClientSession session) => StormSceneOf(session) != null;

    // ---- on the chart ----------------------------------------------------------------------------------------------------

    /// <summary>The storms of a world map for a captain who has just come onto it.</summary>
    public void SendStorms(ClientSession session)
    {
        if (!StormsOn || !session.OnOcean || session.Copy != 0) return;
        EnsureStorms(session.Scene, Now);
        foreach (ChartStorm storm in StormsOnMap(session.Scene)) SendStorm(session, storm);
    }

    private void SendStorm(ClientSession session, ChartStorm storm)
    {
        const string note = "(storm)";
        int model = StormRules.CloudModel;
        session.Send(ScenePackets.CreateObject(storm.Id, ObjectKind.OceanNpc, model), note);
        session.Send(ScenePackets.ObjectProperties(storm.Id, SeaPackets.Known(new PropertyBag
        {
            ["Name"] = StormName,
            ["Model"] = model,
            ["Dead"] = 0,
        })), note);
        session.Send(StormPlace(storm), note);
        session.Send(ScenePackets.ShowObject(storm.Id), note);
    }

    private string StormName => _context.Data.NameOf(StormRules.NameKey) is { Length: > 0 } name && name != StormRules.NameKey ? name : "Wild storm";

    private static byte[] StormPlace(ChartStorm storm)
    {
        (float x, float z) = storm.At;
        Mover mover = storm.Mover;
        return ScenePackets.PlaceObject(storm.Id, x, 0f, z, mover.DestinationX, mover.DestinationZ, mover.Speed, 0, mover.HeadingNow(), mover.Heading, mover.Turn);
    }

    /// <summary>Lets the storms that have blown out go and raises new ones up to PerMap.</summary>
    public void EnsureStorms(int map, long now)
    {
        foreach (ChartStorm old in StormsOnMap(map).Where(storm => now >= storm.Until)) RemoveStorm(old);
        for (int have = StormsOnMap(map).Count; have < StormRules.PerMap; have++)
        {
            if (StormCourse(map) is not { } course) return;
            RaiseStorm(map, course.X, course.Z, course.ToX, course.ToZ, now);
        }
    }

    public ChartStorm? RaiseStorm(int map, float x, float z, float toX, float toZ, long now)
    {
        int id = 0;
        for (int tries = 0; tries <= LastStormId - FirstStormId && id == 0; tries++)
        {
            if (_nextStormId > LastStormId) _nextStormId = FirstStormId;
            if (!_storms.ContainsKey(_nextStormId)) id = _nextStormId;
            _nextStormId++;
        }
        if (id == 0) return null;
        float speed = MathF.Max(0.01f, StormRules.DriftSpeed);
        var mover = new Mover(x, z, speed);
        mover.MoveTo(toX, toZ);
        var storm = new ChartStorm { Id = id, Map = map, Mover = mover, Until = now + (long)(Distance(x, z, toX, toZ) / speed * 1000f) };
        _storms[id] = storm;
        foreach (ClientSession session in Sailors(map)) SendStorm(session, storm);
        return storm;
    }

    public void RemoveStorm(ChartStorm storm)
    {
        if (!_storms.Remove(storm.Id)) return;
        foreach (ClientSession session in Sailors(storm.Map)) session.Send(ScenePackets.RemoveObject(storm.Id), "(storm blows out)");
    }

    /// <summary>A straight course for a storm: it starts on a sea lane, a little to one side, out of sight of every captain, and
    /// stays on quiet-free open water to its end.</summary>
    private (float X, float Z, float ToX, float ToZ)? StormCourse(int map)
    {
        NavGrid? grid = GridOf(map);
        List<(float AX, float AZ, float BX, float BZ)> lanes = SeaLanes(map);
        if (grid == null || lanes.Count == 0) return null;
        List<(float X, float Z, float Radius)> closed = StormFreeWaters(map);
        List<(float X, float Z)> captains = Sailors(map).Where(s => s.Mover != null).Select(s => s.Mover!.Now()).ToList();
        bool Open(float x, float z) => grid.IsWalkable(x, z) && !closed.Any(area => Distance(x, z, area.X, area.Z) < area.Radius);
        for (int attempt = 0; attempt < 300; attempt++)
        {
            (float ax, float az, float bx, float bz) = lanes[Random.Next(lanes.Count)];
            float t = (float)Random.NextDouble();
            float length = MathF.Max(1f, Distance(ax, az, bx, bz));
            float side = ((float)Random.NextDouble() * 2f - 1f) * 50f;
            float x = ax + (bx - ax) * t + (az - bz) / length * side, z = az + (bz - az) * t + (bx - ax) / length * side;
            if (!Open(x, z) || captains.Any(at => Distance(x, z, at.X, at.Z) < StormRules.WarnDistance * 1.5f)) continue;
            float run = StormRules.DriftSpeed * Random.Next(StormRules.LifeMinSeconds, Math.Max(StormRules.LifeMinSeconds, StormRules.LifeMaxSeconds) + 1);
            double heading = Random.NextDouble() * Math.PI * 2;
            float dx = (float)Math.Sin(heading), dz = (float)Math.Cos(heading);
            bool clear = true;
            for (float gone = 4f; clear && gone < run + 4f; gone += 4f) clear = Open(x + dx * Math.Min(gone, run), z + dz * Math.Min(gone, run));
            if (clear) return (x, z, x + dx * run, z + dz * run);
        }
        return null;
    }

    /// <summary>Where no storm drifts: round the ports, the battlefield marks and the drifters, and the regions of the first
    /// voyages (their pirates start at QuietRegionRank).</summary>
    public List<(float X, float Z, float Radius)> StormFreeWaters(int map)
    {
        StormRules rules = StormRules;
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports.Where(port => port.Map == map).ToList();
        var closed = ports.Select(port => (port.X, port.Z, rules.PortClearance)).ToList();
        foreach (SeaRegion region in Combat.Regions.Where(region => region.MinRank <= rules.QuietRegionRank))
            closed.AddRange(ports.Where(port => region.Ports.Contains(port.Place)).Select(port => (port.X, port.Z, region.Radius)));
        foreach (SeaBattlefield battlefield in Combat.Battlefields.Where(field => field.Map == map))
        {
            for (int i = 0; i < battlefield.Entrances.Count; i++)
            {
                (float x, float z) = EntranceAt(battlefield, i);
                closed.Add((x, z, rules.PortClearance * 0.5f));
            }
        }
        closed.AddRange(_ships.Values.Where(ship => ship.Definition.Scene == map && IsDrifter(ship.Definition)).Select(ship => (ship.X, ship.Z, rules.PortClearance * 0.5f)));
        return closed;
    }

    private void TickStorms(Dictionary<int, List<ClientSession>> byScene, long now)
    {
        TickStormScenes(now);
        if (now < _nextStormTick) return;
        _nextStormTick = now + 1000;
        foreach (ClientSession gone in _stormWarned.Keys.Where(s => !s.InWorld).ToList()) _stormWarned.Remove(gone);
        if (!StormsOn) return;
        foreach ((int map, List<ClientSession> sailors) in byScene)
        {
            if (!IsOceanScene(map)) continue;
            EnsureStorms(map, now);
            List<ChartStorm> storms = StormsOnMap(map);
            foreach (ClientSession session in sailors) MeetStorms(session, map, storms, now);
        }
    }

    /// <summary>The warning of a storm on the ship's course, and the storm itself once she is in it.</summary>
    private void MeetStorms(ClientSession session, int map, List<ChartStorm> storms, long now)
    {
        if (!MayMeetStorm(session, map) || !(session.Mover!.SpeedNow > 0f)) return;
        // an escort follows its captain: he is the one who sails into a storm
        if (session.IsBot && session.Team?.Leader is { } leader && leader != session) return;
        if (_stormCalmUntil.TryGetValue(session.Name, out long calm) && now < calm) return;
        (float x, float z) = session.Mover.Now();
        float dx = session.Mover.DestinationX - x, dz = session.Mover.DestinationZ - z, length = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dz * dz));
        foreach (ChartStorm storm in storms.OrderBy(storm => Distance(x, z, storm.At.X, storm.At.Z)))
        {
            (float sx, float sz) = storm.At;
            float distance = Distance(x, z, sx, sz);
            if (distance > StormRules.WarnDistance) return;
            if (distance <= StormRules.Radius)
            {
                CatchInStorm(session);
                return;
            }
            float ahead = Math.Clamp(((sx - x) * dx + (sz - z) * dz) / length, 0f, length);
            bool onCourse = Distance(x + dx / length * ahead, z + dz / length * ahead, sx, sz) <= StormRules.Radius * 2.5f;
            if (!onCourse || _stormWarned.GetValueOrDefault(session) == storm.Id) continue;
            _stormWarned[session] = storm.Id;
            session.WarnOfStorm(sx - x, sz - z);
        }
    }

    private bool MayMeetStorm(ClientSession session, int map)
        => session.InWorld && session.OnOcean && session.Scene == map && session.Copy == 0 && session.Mover != null && !session.SeaSunk && !session.AwaitingReturn
            // pirates at the same moment: their demand is settled first
            && PendingFor(session) == null;

    // ---- in the storm ----------------------------------------------------------------------------------------------------

    /// <summary>Takes the ship into a storm scene of her own, with the party members sailing near her. False when she stays.</summary>
    public bool CatchInStorm(ClientSession session)
    {
        int map = session.Scene;
        if (!StormsOn || !MayMeetStorm(session, map)) return false;
        (float x, float z) = session.Mover!.Now();
        List<ClientSession> mates = (session.Team?.Members ?? []).Where(mate => mate != session && MayMeetStorm(mate, map)
            && Distance(x, z, mate.Mover!.Now().X, mate.Mover.Now().Z) <= StormRules.PartyDistance).ToList();
        StormScene storm = OpenStormScene(session);
        if (!EnterStormScene(session, storm)) return false;
        foreach (ClientSession mate in mates) EnterStormScene(mate, storm);
        return true;
    }

    private StormScene OpenStormScene(ClientSession owner)
    {
        int scene = StormHost;
        var definition = new InstanceDefinition
        {
            Key = "storm",
            Name = "Wild storm",
            Entry = owner.Scene,
            Floors = [scene],
            LifetimeMinutes = 0,
            Source = "0.70 scene 1900003, BBO \"Wild storm\"",
        };
        InstanceCopy copy = InstanceDirectory.Of(_context).Open(definition, "storm:" + owner.Name, managed: true);
        (float x, float z) = StormWaters(scene);
        var storm = new StormScene { Copy = copy, Scene = scene, X = x, Z = z };
        _stormByCopy[copy.Id] = storm;
        return storm;
    }

    /// <summary>Open water with room to hold any course until the storm is over (the scene has one island in 12,000 units of sea).</summary>
    private (float X, float Z) StormWaters(int scene)
    {
        if (_stormWaters is { } known) return known;
        (float X, float Z) centre = BattlefieldCentre(scene);
        (float X, float Z) best = centre;
        int most = -1;
        if (GridOf(scene) is { } grid)
        {
            const float Room = 1900f;
            for (int i = 0; i < 48 && most < 16; i++)
            {
                double angle = Math.PI * 2 * (i % 16) / 16;
                float away = 1500f + 1000f * (i / 16);
                float x = centre.X + (float)Math.Sin(angle) * away, z = centre.Z + (float)Math.Cos(angle) * away;
                if (!grid.IsWalkable(x, z) || grid.IsWaterLevel && !ClientSession.InMainWater(grid, x, z)) continue;
                int free = Enumerable.Range(0, 16).Count(k => grid.LineOfSight(x, z, x + (float)Math.Sin(Math.PI * 2 * k / 16) * Room, z + (float)Math.Cos(Math.PI * 2 * k / 16) * Room));
                if (free > most) (best, most) = ((x, z), free);
            }
        }
        _stormWaters = best;
        return best;
    }

    public bool EnterStormScene(ClientSession session, StormScene storm)
    {
        if (session.Mover == null || !session.OnOcean) return false;
        (float x, float z) = session.Mover.Now();
        int place = _context.World.Sessions.Count(s => s != session && s.Copy == storm.Copy.Id);
        _stormReturn[session] = (session.Scene, x, z);
        session.Character.SeaBattleReturn = [session.Scene, x, z];
        // held from now on (a logout inside brings her to the last port, as anywhere at sea)
        _stormCalmUntil[session.Name] = Now + (StormRules.EscapeAnchorSeconds + StormRules.CalmSeconds) * 1000L;
        InstanceDirectory.Of(_context).Send(session, storm.Copy);
        (float ax, float az) = Afloat(storm.Scene, storm.X + (place % 2 == 0 ? 1 : -1) * 30f * ((place + 1) / 2), storm.Z);
        session.HoldSeaExits();
        session.Travel(storm.Scene, new Vector3(ax, 0f, az));
        if (session.Copy != storm.Copy.Id) return false;
        session.EnterStorm();
        _leaveButton.Remove(session);
        RefreshLeaveButton(session, Now);
        Log.Info("Sea", $"{session.Name} is caught in a storm (copy {storm.Copy.Id}), from {x:0},{z:0} on map {_stormReturn[session].Map}");
        return true;
    }

    /// <summary>The Leave button in a storm (false outside one).</summary>
    public bool LeaveStormByButton(ClientSession session)
    {
        if (!InStormScene(session)) return false;
        if (session.SeaSunk) return true;
        if (session.StormLeaveWait(Now) is int wait and > 0)
        {
            session.SystemMessage($"The storm holds your ship: you can leave in {wait} seconds.", SystemMessageKind.Prompt);
            RefreshLeaveButton(session, Now);
            return true;
        }
        return LeaveStorm(session, "You sail out of the storm. The sea calms down.");
    }

    /// <summary>Back to the ship's place on the chart.</summary>
    public bool LeaveStorm(ClientSession session, string message)
    {
        if (StormSceneOf(session) is not { } storm || session.SeaSunk) return false;
        (int map, float x, float z) = StormExitOf(session) ?? (storm.Copy.Definition.Entry, float.NaN, float.NaN);
        _stormReturn.Remove(session);
        session.Character.SeaBattleReturn = null;
        _stormCalmUntil[session.Name] = Now + StormRules.CalmSeconds * 1000L;
        _leaveButton.Remove(session);
        // behind the Sea Mermaid nobody has come through a storm
        if (session.EndStorm()) session.Deed("storm");
        session.Send(UiPackets.CanLeaveGroup(LeaveGroupState.Hidden), "(leave button hidden)");
        Log.Info("Sea", $"{session.Name} leaves the storm (copy {storm.Copy.Id})");
        if (float.IsNaN(x)) session.Travel(map);
        else session.Travel(map, new Vector3(x, 0f, z));
        session.SystemMessage(message, SystemMessageKind.Prompt);
        return true;
    }

    private (int Map, float X, float Z)? StormExitOf(ClientSession session)
    {
        if (_stormReturn.TryGetValue(session, out var back)) return back;
        return session.Character.SeaBattleReturn is { Length: 3 } saved ? ((int)saved[0], saved[1], saved[2]) : null;
    }

    private void TickStormScenes(long now)
    {
        foreach (ClientSession gone in _stormReturn.Keys.Where(s => !s.InWorld || !InStormScene(s)).ToList())
        {
            // sunk and brought to port, or moved away by a GM: the way back is spent
            if (gone.InWorld && !gone.SeaSunk && !InOpenSeaBattle(gone)) gone.Character.SeaBattleReturn = null;
            _stormReturn.Remove(gone);
        }
        foreach (StormScene storm in _stormByCopy.Values.ToList())
        {
            List<ClientSession> inside = _context.World.Sessions.Where(s => s.InWorld && s.Copy == storm.Copy.Id && s.Scene == storm.Scene).ToList();
            if (inside.Count == 0)
            {
                if (storm.EmptySince == 0) storm.EmptySince = now;
                if (now - storm.EmptySince < 10_000) continue;
                _stormByCopy.Remove(storm.Copy.Id);
                InstanceDirectory.Of(_context).Close(storm.Copy, "");
                continue;
            }
            storm.EmptySince = 0;
            foreach (ClientSession session in inside)
            {
                bool escort = session.Team?.Leader is { } lead && lead != session && inside.Contains(lead);
                // a playerbot runs for calm water as soon as it can; an escort stays with its captain
                if (session.IsBot && !session.SeaSunk && !escort && session.StormLeaveWait(now) == 0)
                    LeaveStorm(session, "You sail out of the storm. The sea calms down.");
                else RefreshLeaveButton(session, now);
            }
        }
    }

    // ---- the storm's lesson ----------------------------------------------------------------------------------------------

    /// <summary>Seconds until storms raise this captain's voyage experience again (0 = they do now).</summary>
    public int StormLessonWait(ClientSession session, long now)
    {
        if (!_stormLessons.TryGetValue(session.Name, out (long Since, int Seconds) lesson)) return 0;
        long left = lesson.Since + StormRules.ExperienceWindowSeconds * 1000L - now;
        return left <= 0 || lesson.Seconds < StormRules.ExperienceSeconds ? 0 : (int)((left + 999) / 1000);
    }

    /// <summary>Counts a stretch of raised experience.</summary>
    public void SpendStormLesson(ClientSession session, int seconds, long now)
    {
        if (!_stormLessons.TryGetValue(session.Name, out (long Since, int Seconds) lesson) || now - lesson.Since >= StormRules.ExperienceWindowSeconds * 1000L)
            lesson = (now, 0);
        _stormLessons[session.Name] = (lesson.Since, lesson.Seconds + seconds);
    }
}
