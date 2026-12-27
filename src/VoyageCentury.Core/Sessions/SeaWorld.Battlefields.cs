using System.Numerics;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>One running battlefield copy: the waters behind one world-map entrance, shared by every captain who sails in.</summary>
public sealed class BattlefieldCopy
{
    public required SeaBattlefield Battlefield { get; init; }
    public required int Entrance { get; init; }
    public required InstanceCopy Copy { get; init; }
    public int Scene { get; init; }
    public int Rank { get; init; }
    /// <summary>Centre of the pirate waters in the host scene (the wreck).</summary>
    public float X { get; init; }
    public float Z { get; init; }
    public List<int> Ships { get; } = [];
    public int FlagshipId { get; set; }
}

/// <summary>
/// Sea Battlefields as instanced sea areas (docs/sea-combat.md 4c, docs/research-battlefields-070.md). The 0.70 client only
/// marks them on the world map (map2 name points); this is the BBO-style form the project chose: the guide's zone points are
/// world-map entrances marked with the blue anchor (0.70 world-map anchor ring 4000256). A player clicks the anchor
/// to sail into a copy of the open-sea host scene, one copy per entrance shared by every captain (team mates follow their team
/// into the copy it is in). Pirates of the entrance's rank stand in three bands around the centre, thickest at the wreck,
/// and come back endlessly after their respawn time; the battlefield's flagship sails in the hardest entrance's copy on its
/// long timer. The 0.70 "leave scene" button (control Other_00000546 "Click to return to High Sea", script CanLeaveGroup,
/// click LeaveGroup) takes the ship back out to the entrance once it has gone BattlefieldRules.LeaveQuietSeconds without
/// being attacked. PvP inside follows the offshore rules (nothing special is set). Numbers are [estimate].
/// </summary>
public sealed partial class SeaWorld
{
    private const int FirstBattlefieldShipId = 990_000;
    private const int FirstBattlefieldMarkId = 939_000;
    private int _nextBattlefieldShipId = FirstBattlefieldShipId;
    private readonly Dictionary<(string Key, int Entrance), BattlefieldCopy> _battlefieldCopies = [];
    private readonly Dictionary<int, BattlefieldCopy> _battlefieldsByCopy = [];
    /// <summary>Entrance a captain is inside of but must sail out of before it takes him in (arrival, leaving).</summary>
    private readonly Dictionary<ClientSession, (string Key, int Entrance)> _entranceHeld = [];
    /// <summary>Where a captain left the world map: Leave puts him back there.</summary>
    private readonly Dictionary<ClientSession, (int Map, float X, float Z, string Key, int Entrance)> _battlefieldReturn = [];
    private readonly Dictionary<ClientSession, int> _leaveButton = [];
    private readonly Dictionary<ClientSession, (long At, int Again)> _leaveSentAt = [];
    private readonly Dictionary<int, (float X, float Z)> _battlefieldCentres = [];

    public BattlefieldRules BattlefieldRules => Combat.BattlefieldRules;

    private readonly Dictionary<(string Key, int Entrance), (float X, float Z)> _entrancePoints = [];

    /// <summary>Where an entrance lies: the guide's point (whole world-map units, some a little inland) moved onto the water
    /// nearest to it. Any water, not only the main sea: the Black Sea is its own basin on the world-map grid.</summary>
    public (float X, float Z) EntranceAt(SeaBattlefield battlefield, int entrance)
    {
        if (_entrancePoints.TryGetValue((battlefield.Key, entrance), out var known)) return known;
        BattlefieldEntrance e = battlefield.Entrances[entrance];
        (float X, float Z) point = (e.X, e.Z);
        NavGrid? grid = GridOf(battlefield.Map) ?? SceneNavigation.ForMovement(_context.Settings.ResourcePath, battlefield.Map, atSea: true);
        if (grid != null && !grid.IsWalkable(e.X, e.Z) && grid.NearestWalkable(e.X, e.Z, 40) is { } water) point = water;
        return _entrancePoints[(battlefield.Key, entrance)] = point;
    }

    public bool BattlefieldsOn => _context.Settings.SeaCombat.Battlefields && Combat.BattlefieldRules.Enabled && Combat.Battlefields.Count > 0;

    public IReadOnlyCollection<BattlefieldCopy> BattlefieldCopies => _battlefieldCopies.Values;

    public int HostOf(SeaBattlefield battlefield) => battlefield.HostScene != 0 ? battlefield.HostScene : Combat.BattlefieldRules.HostScene;

    /// <summary>The battlefield copy a captain is in (null outside battlefields).</summary>
    public BattlefieldCopy? BattlefieldOf(ClientSession session)
        => session.Copy != 0 && _battlefieldsByCopy.TryGetValue(session.Copy, out BattlefieldCopy? copy) && session.Scene == copy.Scene ? copy : null;

    public bool InBattlefield(ClientSession session) => BattlefieldOf(session) != null;

    /// <summary>A world-map ship spawn whose ships now live inside a battlefield.</summary>
    public bool ReplacedByBattlefield(WorldShipSpawn spawn)
        => BattlefieldsOn && Combat.Battlefields.Any(battlefield => battlefield.Replaces.Contains(spawn.Key, StringComparer.OrdinalIgnoreCase));

    public SeaBattlefield? Battlefield(string key)
        => Combat.Battlefields.FirstOrDefault(b => string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase));

    private void TickBattlefields(List<ClientSession> sailors, long now)
    {
        if (!BattlefieldsOn) return;
        foreach (ClientSession gone in _entranceHeld.Keys.Concat(_battlefieldReturn.Keys).Concat(_leaveButton.Keys).Where(s => !s.InWorld).Distinct().ToList())
        {
            _entranceHeld.Remove(gone);
            _battlefieldReturn.Remove(gone);
            _leaveButton.Remove(gone);
            _leaveSentAt.Remove(gone);
        }
        foreach (ClientSession session in sailors)
        {
            if (session.Mover == null) continue;
            if (session.OnOcean && session.Copy == 0)
            {
                if (_leaveButton.Remove(session)) session.Send(UiPackets.CanLeaveGroup(LeaveGroupState.Hidden), "(leave button hidden)");
                // an escort is not bound anywhere by herself: she crossed the mark beside her captain and was taken in alone
                if (session.IsBot) { if (session.EscortCaptain == null) CheckEntrances(session); }
                else
                {
                    session.CheckBattlefieldCourse();
                    session.HintAtBattlefield(now);
                }
                continue;
            }
            if (BattlefieldOf(session) == null && !InOpenSeaBattle(session) && !InStormScene(session))
            {
                if (_leaveButton.Remove(session)) session.Send(UiPackets.CanLeaveGroup(LeaveGroupState.Hidden), "(leave button hidden)");
                continue;
            }
            RefreshLeaveButton(session, now);
        }
    }

    /// <summary>0x0f SceneLoaded: the Leave button again (a CanLeaveGroup sent while the client was still loading the
    /// battlefield is lost, as offshore: ClientSession.ResendLeaveGroup).</summary>
    public void ResendBattlefieldLeave(ClientSession session)
    {
        if (!_leaveButton.Remove(session) || !(InBattlefield(session) || InOpenSeaBattle(session) || InStormScene(session))) return;
        RefreshLeaveButton(session, Now);
    }

    /// <summary>The Leave button: shown in a battlefield, greyed while the ship was attacked within LeaveQuietSeconds.</summary>
    private void RefreshLeaveButton(ClientSession session, long now)
    {
        LeaveGroupState state = LeaveWait(session, now) > 0 ? LeaveGroupState.Disabled : LeaveGroupState.Scene;
        if (_leaveButton.TryGetValue(session, out int shown) && shown == (int)state)
        {
            // the first state goes out with the scene change and can be lost while the client still loads the battlefield
            // (seen in game: no Leave button): sent again 2 and 6 seconds after it
            if (!_leaveSentAt.TryGetValue(session, out (long At, int Again) sent) || sent.Again >= 2 || now - sent.At < (sent.Again == 0 ? 2000 : 6000)) return;
            _leaveSentAt[session] = (sent.At, sent.Again + 1);
        }
        else _leaveSentAt[session] = (now, 0);
        _leaveButton[session] = (int)state;
        session.Send(UiPackets.CanLeaveGroup(state), state == LeaveGroupState.Scene ? "(leave button)" : "(leave button greyed: not yet)");
    }

    /// <summary>Seconds until the captain may leave (0 = now).</summary>
    public int LeaveWait(ClientSession session, long now)
    {
        if (InStormScene(session)) return session.StormLeaveWait(now);
        if (session.AttackedAt == 0) return 0;
        long left = Combat.BattlefieldRules.LeaveQuietSeconds * 1000L - (now - session.AttackedAt);
        return left <= 0 ? 0 : (int)((left + 999) / 1000);
    }

    /// <summary>The battlefield whose entrance lies within reach of a point of the world map (null elsewhere).</summary>
    public SeaBattlefield? EntranceNear(int map, float x, float z)
    {
        foreach (SeaBattlefield battlefield in Combat.Battlefields)
        {
            if (battlefield.Map != map) continue;
            for (int i = 0; i < battlefield.Entrances.Count; i++)
                if (EntranceAt(battlefield, i) is var at && Distance(x, z, at.X, at.Z) <= Combat.BattlefieldRules.EntranceRadius) return battlefield;
        }
        return null;
    }

    private void CheckEntrances(ClientSession session)
    {
        (float x, float z) = session.Mover!.Now();
        float reach = Combat.BattlefieldRules.EntranceRadius;
        if (_entranceHeld.TryGetValue(session, out var held))
        {
            SeaBattlefield? heldField = Battlefield(held.Key);
            if (heldField == null || held.Entrance >= heldField.Entrances.Count) _entranceHeld.Remove(session);
            else if (EntranceAt(heldField, held.Entrance) is var h && Distance(x, z, h.X, h.Z) > reach + 1f) _entranceHeld.Remove(session);
            else return;
        }
        foreach (SeaBattlefield battlefield in Combat.Battlefields)
        {
            if (battlefield.Map != session.Scene) continue;
            for (int i = 0; i < battlefield.Entrances.Count; i++)
            {
                (float ex, float ez) = EntranceAt(battlefield, i);
                if (Distance(x, z, ex, ez) > reach) continue;
                // only a ship that stops at the anchor mark or is bound into it goes in (one sailing past is not pulled in)
                if (!session.BoundInto(ex, ez, reach)) continue;
                EnterBattlefield(session, battlefield, i);
                return;
            }
        }
    }

    /// <summary>Takes a captain into a battlefield through one of its entrances (false when refused).</summary>
    public bool EnterBattlefield(ClientSession session, SeaBattlefield battlefield, int entranceIndex)
    {
        if (!BattlefieldsOn || entranceIndex < 0 || entranceIndex >= battlefield.Entrances.Count) return false;
        (float ex, float ez) = EntranceAt(battlefield, entranceIndex);
        int level = session.SkillLevel("SKILL_SEABATTLE");
        if (_context.Settings.SeaCombat.EnforceInstanceLevels && level < battlefield.MinSeaBattleLevel)
        {
            _entranceHeld[session] = (battlefield.Key, entranceIndex);
            session.SystemMessage($"The {battlefield.Name} needs Sea Battle level {battlefield.MinSeaBattleLevel} (yours is {level}).", SystemMessageKind.Prompt);
            return false;
        }
        // a team stays together: a mate already inside this battlefield draws the newcomer into his copy
        BattlefieldCopy copy = TeamCopy(session, battlefield) ?? CopyFor(battlefield, entranceIndex);
        (float x, float z) = session.Mover?.Now() ?? (ex, ez);
        _battlefieldReturn[session] = (session.Scene, x, z, battlefield.Key, entranceIndex);
        session.KnowsBattlefieldAnchors();
        InstanceDirectory.Of(_context).Send(session, copy.Copy);
        float ax = copy.X, az = copy.Z - Combat.BattlefieldRules.ArrivalDistance;
        (ax, az) = Afloat(copy.Scene, ax, az);
        Log.Info("Sea", $"{session.Name} enters {battlefield.Name} (entrance {entranceIndex + 1}, copy {copy.Copy.Id}, rank {copy.Rank})");
        session.HoldSeaExits();
        session.Travel(copy.Scene, new Vector3(ax, 0f, az));
        if (session.Copy != copy.Copy.Id) return false;
        session.SystemMessage(string.Format(Combat.BattlefieldRules.EntryText, battlefield.Pirates.Length > 0 ? battlefield.Pirates : battlefield.Name), SystemMessageKind.System);
        session.SeaEvent(0, "BattlefieldEnter", battlefield.Key, entranceIndex + 1, copy.Rank, battlefield.Name);
        _leaveButton.Remove(session);
        RefreshLeaveButton(session, Now);
        return true;
    }

    private BattlefieldCopy? TeamCopy(ClientSession session, SeaBattlefield battlefield)
    {
        if (session.Team is not { } team) return null;
        foreach (ClientSession mate in team.Members)
        {
            if (mate == session || !mate.InWorld) continue;
            if (BattlefieldOf(mate) is { } copy && copy.Battlefield == battlefield) return copy;
        }
        return null;
    }

    /// <summary>
    /// The Leave button (LeaveGroup in a battlefield): back to the world map where the ship came in, once it has gone
    /// LeaveQuietSeconds without being attacked; otherwise the reason. False outside battlefields.
    /// </summary>
    public bool LeaveBattlefield(ClientSession session)
    {
        BattlefieldCopy? copy = BattlefieldOf(session);
        if (copy == null) return false;
        if (session.SeaSunk) return true;
        int wait = LeaveWait(session, Now);
        if (wait > 0)
        {
            session.SystemMessage($"You can leave once nobody has attacked you for {Combat.BattlefieldRules.LeaveQuietSeconds} seconds ({wait} to go).",
                SystemMessageKind.Prompt);
            RefreshLeaveButton(session, Now);
            return true;
        }
        SeaBattlefield battlefield = copy.Battlefield;
        (float ex, float ez) = EntranceAt(battlefield, Math.Clamp(copy.Entrance, 0, battlefield.Entrances.Count - 1));
        (int map, float x, float z) = _battlefieldReturn.TryGetValue(session, out var back) && back.Key == battlefield.Key
            ? (back.Map, back.X, back.Z) : (battlefield.Map, ex, ez);
        _battlefieldReturn.Remove(session);
        _leaveButton.Remove(session);
        // put down at the anchor mark, held there: the ship sails out of it before it can take her in again
        _entranceHeld[session] = (battlefield.Key, copy.Entrance);
        session.Send(UiPackets.CanLeaveGroup(LeaveGroupState.Hidden), "(leave button hidden)");
        Log.Info("Sea", $"{session.Name} leaves {battlefield.Name}");
        session.Travel(map, new Vector3(x, 0f, z));
        return true;
    }

    /// <summary>Where a captain who logs out in a battlefield comes back: the world map at the entrance he used.</summary>
    public (int Map, float X, float Z)? BattlefieldExitOf(ClientSession session)
        => _battlefieldReturn.TryGetValue(session, out var back) ? (back.Map, back.X, back.Z) : null;

    public bool IsBattlefieldHost(int scene) => BattlefieldsOn && Combat.Battlefields.Any(b => HostOf(b) == scene);

    /// <summary>The copy behind an entrance, opened and stocked with its pirates the first time.</summary>
    public BattlefieldCopy CopyFor(SeaBattlefield battlefield, int entranceIndex)
    {
        if (_battlefieldCopies.TryGetValue((battlefield.Key, entranceIndex), out BattlefieldCopy? existing)) return existing;
        int scene = HostOf(battlefield);
        var definition = new InstanceDefinition
        {
            Key = "battlefield-" + battlefield.Key + "-" + (entranceIndex + 1),
            Name = battlefield.Name,
            Entry = battlefield.Map,
            Floors = [scene],
            LifetimeMinutes = 0,
            Source = battlefield.Source,
        };
        InstanceCopy instance = InstanceDirectory.Of(_context).Open(definition, "battlefield:" + battlefield.Key + ":" + (entranceIndex + 1), managed: true);
        (float cx, float cz) = BattlefieldCentre(scene);
        var copy = new BattlefieldCopy
        {
            Battlefield = battlefield, Entrance = entranceIndex, Copy = instance, Scene = scene,
            Rank = battlefield.Entrances[entranceIndex].Rank, X = cx, Z = cz,
        };
        _battlefieldCopies[(battlefield.Key, entranceIndex)] = copy;
        _battlefieldsByCopy[instance.Id] = copy;
        StockBattlefield(copy);
        return copy;
    }

    /// <summary>A ring ship of a battlefield: the pirate of the rank in the battlefield's kind, dressed for its waters (also the
    /// handbook's roster, SeaWorld.Roster).</summary>
    private SeaNpcDefinition BattlefieldShip(SeaBattlefield battlefield, int id, int scene, int rank, float x, float z)
    {
        SeaNpcDefinition ship = SeaContent.Pirate(Combat, id, scene, battlefield.Prefix, rank, battlefield.Kind, x, z);
        Dress(ship, SeaShipLooks.Pirate, battlefield.Prefix, scene, x, z);
        return ship;
    }

    /// <summary>A battlefield's flagship: an elite of its rank with its loot, hull and guns (also SeaWorld.Roster).</summary>
    private SeaNpcDefinition BattlefieldFlagship(SeaBattlefield battlefield, SeaInstanceBoss flag, int id, int scene, float x, float z)
    {
        SeaNpcDefinition ship = SeaContent.Pirate(Combat, id, scene, battlefield.Prefix, flag.Rank, flag.Kind, x, z, flag.Name, Combat.Elite);
        ship.Elite = true;
        ship.Loot = flag.Loot;
        ship.FleePercent = 0;
        if (flag.Model > 0) ship.Model = flag.Model;
        Dress(ship, SeaShipLooks.Pirate, battlefield.Prefix, scene, x, z);
        if (flag.Cannon.Length > 0) ship.Cannon = flag.Cannon;
        return ship;
    }

    /// <summary>
    /// Pirates of a copy: InnerShips / MiddleShips / OuterShips in three bands (to 35 %, 70 % and 100 % of the radius), the
    /// entrance's rank in the two inner bands and one rank lower outside; the flagship at the centre of the hardest entrance's
    /// copy [estimate: counts, bands, timers].
    /// </summary>
    private void StockBattlefield(BattlefieldCopy copy)
    {
        SeaBattlefield battlefield = copy.Battlefield;
        BattlefieldRules rules = Combat.BattlefieldRules;
        float radius = rules.Radius;
        var bands = new (int Count, float From, float To, int Rank)[]
        {
            (rules.InnerShips, 0.12f, 0.35f, copy.Rank),
            (rules.MiddleShips, 0.35f, 0.7f, copy.Rank),
            (rules.OuterShips, 0.7f, 1f, Math.Max(1, copy.Rank - 1)),
        };
        int band = 0;
        foreach ((int count, float from, float to, int rank) in bands)
        {
            for (int i = 0; i < count; i++)
            {
                double angle = 2 * Math.PI * (i + 0.5 * band) / Math.Max(1, count);
                float distance = radius * (from + (to - from) * (float)Random.NextDouble());
                float x = copy.X + (float)Math.Sin(angle) * distance, z = copy.Z + (float)Math.Cos(angle) * distance;
                SeaNpcDefinition ship = BattlefieldShip(battlefield, _nextBattlefieldShipId++, copy.Scene, rank, x, z);
                ship.Copy = copy.Copy.Id;
                ship.Ai = "Hunter";
                ship.Instance = "battlefield:" + battlefield.Key;
                ship.RespawnSeconds = rules.RespawnSeconds;
                ship.RespawnMaxSeconds = rules.RespawnMaxSeconds;
                ship.AggroRadius = Math.Min(AggroRadiusOf(ship), radius * 0.6f);
                ship.LeashRadius = radius * 1.6f;
                ship.WanderRadius = Math.Min(35f, radius * 0.2f);
                ship.Heading = (int)(angle * 1800.0 / Math.PI + 1800) % 3600;
                AddBattlefieldShip(copy, ship);
            }
            band++;
        }
        int hardest = battlefield.Entrances.Select((e, i) => (e.Rank, i)).OrderByDescending(e => e.Rank).ThenBy(e => e.i).First().i;
        if (battlefield.Flagship is { } flag && copy.Entrance == hardest)
        {
            SeaNpcDefinition ship = BattlefieldFlagship(battlefield, flag, _nextBattlefieldShipId++, copy.Scene, copy.X, copy.Z);
            ship.Copy = copy.Copy.Id;
            ship.Ai = "Hunter";
            ship.Instance = "battlefield:" + battlefield.Key;
            ship.RespawnSeconds = Math.Max(10, flag.RespawnSeconds);
            ship.RespawnMaxSeconds = battlefield.FlagshipRespawnMaxSeconds;
            ship.AggroRadius = radius * 0.5f;
            ship.LeashRadius = radius * 1.2f;
            ship.WanderRadius = 20f;
            copy.FlagshipId = AddBattlefieldShip(copy, ship);
        }
        Log.Info("Sea", $"{battlefield.Name} entrance {copy.Entrance + 1}: copy {copy.Copy.Id} in scene {copy.Scene} at ({copy.X:F0}, {copy.Z:F0}), {copy.Ships.Count} ships, rank {copy.Rank}{(copy.FlagshipId != 0 ? ", flagship" : "")}");
    }

    private int AddBattlefieldShip(BattlefieldCopy copy, SeaNpcDefinition ship)
    {
        KeepAfloat(_context, ship);
        var state = new SeaNpcState(ship);
        _ships[ship.Id] = state;
        copy.Ships.Add(ship.Id);
        return ship.Id;
    }

    /// <summary>
    /// Centre of the pirate waters in a host scene: the scene's spawn point (the prologue ship's start, open water) when the
    /// radius around it is water, else the nearest main-water point that has it.
    /// </summary>
    private (float X, float Z) BattlefieldCentre(int scene)
    {
        if (_battlefieldCentres.TryGetValue(scene, out var known)) return known;
        if (Combat.BattlefieldRules is { CentreX: float fx, CentreZ: float fz } && scene == Combat.BattlefieldRules.HostScene)
            return _battlefieldCentres[scene] = Afloat(scene, fx, fz);
        Vector3 spawn = _context.Data.Scenes.SpawnPoint(scene);
        float radius = Combat.BattlefieldRules.Radius, arrival = Combat.BattlefieldRules.ArrivalDistance;
        NavGrid? grid = GridOf(scene) ?? SceneNavigation.ForMovement(_context.Settings.ResourcePath, scene, atSea: true);
        (float X, float Z) best = (spawn.X, spawn.Z + arrival);
        if (grid != null)
        {
            bool Open(float x, float z)
            {
                if (!ClientSession.InMainWater(grid, x, z)) return false;
                for (int k = 0; k < 16; k++)
                {
                    double a = Math.PI * 2 * k / 16;
                    if (!grid.IsWalkable(x + (float)Math.Sin(a) * radius, z + (float)Math.Cos(a) * radius)) return false;
                }
                return grid.IsWalkable(x, z - arrival);
            }
            if (!Open(best.X, best.Z))
            {
                int step = Math.Max(1, (int)(10f / grid.CellSize));
                float bestDistance = float.MaxValue;
                for (int cz = 0; cz < grid.Height; cz += step)
                {
                    for (int cx = 0; cx < grid.Width; cx += step)
                    {
                        (float x, float z) = grid.Center(cx, cz);
                        float d = Distance(x, z, spawn.X, spawn.Z);
                        if (d >= bestDistance || !Open(x, z)) continue;
                        (best, bestDistance) = ((x, z), d);
                    }
                }
            }
        }
        _battlefieldCentres[scene] = best;
        return best;
    }

    // ---------------------------------------------------------------- world-map anchor marks

    private static int MarkId(int battlefield, int entrance) => FirstBattlefieldMarkId + battlefield * 10 + entrance;

    /// <summary>The anchor marks of the world map's battlefield entrances (door objects: the click sails there).</summary>
    public void SendBattlefieldMarks(ClientSession session)
    {
        if (!BattlefieldsOn || !session.OnOcean || session.Copy != 0) return;
        for (int b = 0; b < Combat.Battlefields.Count; b++)
        {
            SeaBattlefield battlefield = Combat.Battlefields[b];
            if (battlefield.Map != session.Scene) continue;
            for (int i = 0; i < battlefield.Entrances.Count; i++)
            {
                (float x, float z) = EntranceAt(battlefield, i);
                session.SendBattlefieldMark(MarkId(b, i), battlefield.MarkName, Combat.BattlefieldRules.MarkerModel, x, z);
            }
        }
    }

    /// <summary>A click on a anchor mark sets course into it (the entrance takes the ship in when she is there).</summary>
    public bool OnBattlefieldMarkClicked(ClientSession session, int objectId)
    {
        if (!BattlefieldsOn || objectId < FirstBattlefieldMarkId || objectId >= FirstBattlefieldMarkId + Combat.Battlefields.Count * 10) return false;
        int b = (objectId - FirstBattlefieldMarkId) / 10, i = (objectId - FirstBattlefieldMarkId) % 10;
        SeaBattlefield battlefield = Combat.Battlefields[b];
        if (!session.OnOcean || session.Copy != 0 || battlefield.Map != session.Scene || i >= battlefield.Entrances.Count) return false;
        _entranceHeld.Remove(session);
        session.SailToBattlefield(battlefield, i);
        return true;
    }
}
