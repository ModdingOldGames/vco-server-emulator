using System.Numerics;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>One open-sea battle: a private copy of the 0.70 open-sea scene with only the ships that engaged.</summary>
public sealed class OpenSeaBattle
{
    public required InstanceCopy Copy { get; init; }
    public int Scene { get; init; }
    /// <summary>Where the ships meet in the host scene (open water, away from its island).</summary>
    public float X { get; init; }
    public float Z { get; init; }
    /// <summary>WRECK-01: a salvage scene (floating crates), not a battle.</summary>
    public bool Salvage { get; init; }
    /// <summary>Since when no enemy ship has been left in the copy (0 = there still is one).</summary>
    public long ClearSince { get; set; }
    /// <summary>Since when nobody has been in the copy (0 = somebody is, or a deck fight will come back to it).</summary>
    public long EmptySince { get; set; }
}

/// <summary>
/// Battles started on the High Seas (Soldier96 rc8 SEA-03). A fight begun on the world map, away from land, used to move into
/// the offshore scene of the nearest port, with its coast, docks and every other ship of that scene ("it should be an open sea
/// without any land near"; "when i attack one ship, it has others around island, althou i am far from any city"). Now each
/// such battle gets its own copy (InstanceDirectory, managed) of the 0.70 open-sea scene 1900001 (the scene the Sea
/// Battlefields borrow, docs/sea-combat.md 4c), holding only the engaged ships: the captain (and a captain he attacked) and
/// the enemy ship or encounter fleet. The ships meet at the scene's open-water centre (BattlefieldCentre), far from its one
/// island. The 0.70 Leave button (CanLeaveGroup, LeaveGroup) takes the ship back to the High Seas spot where the battle
/// began once she has not been attacked for LeaveQuietSeconds; when no enemy ship is left (sunk or broken off) the ship sails
/// on from that spot by herself after <see cref="ClearSeconds"/>. IGG "Fight in a Sea Battle" ("When the battle begins, it
/// will turn into the scene in offing") is kept for fights begun in an offshore scene, which stay there. [server: the 0.70
/// server's choice of battle scene is not in the client files; the tester's memory of 0.70 and the user's decision]
/// </summary>
public sealed partial class SeaWorld
{
    /// <summary>Seconds the waters must be clear of enemies before the ship sails back out on her own [estimate].</summary>
    public const int ClearSeconds = 5;

    private readonly Dictionary<int, OpenSeaBattle> _openSeaByCopy = [];
    private readonly Dictionary<ClientSession, (int Map, float X, float Z)> _openSeaReturn = [];

    public int OpenSeaHost => Combat.Encounters.OpenSeaScene;

    public bool OpenSeaBattlesOn => Combat.Encounters.OpenSeaBattles && _context.Data.Scenes.Exists(OpenSeaHost);

    public OpenSeaBattle? OpenSeaBattleOf(ClientSession session)
        => session.Copy != 0 && _openSeaByCopy.TryGetValue(session.Copy, out OpenSeaBattle? battle) && session.Scene == battle.Scene ? battle : null;

    public bool InOpenSeaBattle(ClientSession session) => OpenSeaBattleOf(session) != null;

    /// <summary>Opens a new battle copy (one per fight).</summary>
    public OpenSeaBattle OpenSeaBattleFor(ClientSession owner, bool salvage = false)
    {
        int scene = OpenSeaHost;
        var definition = new InstanceDefinition
        {
            Key = "open-sea-battle",
            Name = "Open sea",
            Entry = owner.Scene,
            Floors = [scene],
            LifetimeMinutes = 0,
            Source = "SEA-03 [server]",
        };
        InstanceCopy instance = InstanceDirectory.Of(_context).Open(definition, "open-sea:" + owner.Name, managed: true);
        (float cx, float cz) = BattlefieldCentre(scene);
        var battle = new OpenSeaBattle { Copy = instance, Scene = scene, X = cx, Z = cz, Salvage = salvage };
        _openSeaByCopy[instance.Id] = battle;
        return battle;
    }

    /// <summary>Takes a captain from the world map into the battle copy, <paramref name="side"/> 0 or 1 putting two captains on
    /// opposite sides of the meeting point. False when he could not be moved.</summary>
    public bool EnterOpenSeaBattle(ClientSession session, OpenSeaBattle battle, int side = 0)
    {
        if (session.Mover == null) return false;
        (float x, float z) = session.Mover.Now();
        if (!_openSeaReturn.ContainsKey(session) || session.OnOcean) _openSeaReturn[session] = (session.Scene, x, z);
        session.Character.SeaBattleReturn = [session.Scene, x, z];
        InstanceDirectory.Of(_context).Send(session, battle.Copy);
        float offset = Combat.Encounters.SpawnDistance * 0.5f;
        (float ax, float az) = Afloat(battle.Scene, battle.X, battle.Z + (side == 0 ? -offset : offset));
        session.HoldSeaExits();
        session.Travel(battle.Scene, new Vector3(ax, 0f, az));
        if (session.Copy != battle.Copy.Id) return false;
        _leaveButton.Remove(session);
        RefreshLeaveButton(session, Now);
        Log.Info("Sea", $"{session.Name} fights on the open sea (copy {battle.Copy.Id}), from {x:0},{z:0} on map {_openSeaReturn[session].Map}");
        return true;
    }

    /// <summary>The Leave button in an open-sea battle (false outside one). <paramref name="clear"/>: the waters are clear,
    /// no quiet time is needed.</summary>
    public bool LeaveOpenSeaBattle(ClientSession session, bool clear = false)
    {
        OpenSeaBattle? battle = OpenSeaBattleOf(session);
        if (battle == null) return false;
        if (session.SeaSunk) return true;
        int wait = clear ? 0 : LeaveWait(session, Now);
        if (wait > 0)
        {
            session.SystemMessage($"You can leave once nobody has attacked you for {Combat.BattlefieldRules.LeaveQuietSeconds} seconds ({wait} to go).",
                SystemMessageKind.Prompt);
            RefreshLeaveButton(session, Now);
            return true;
        }
        (int map, float x, float z) = OpenSeaExitOf(session) ?? (battle.Copy.Definition.Entry, float.NaN, float.NaN);
        _openSeaReturn.Remove(session);
        session.Character.SeaBattleReturn = null;
        _leaveButton.Remove(session);
        session.Send(UiPackets.CanLeaveGroup(LeaveGroupState.Hidden), "(leave button hidden)");
        Log.Info("Sea", $"{session.Name} leaves the open-sea battle (copy {battle.Copy.Id})");
        if (float.IsNaN(x)) session.Travel(map);
        else session.Travel(map, new Vector3(x, 0f, z));
        return true;
    }

    /// <summary>Where the captain's battle began on the world map (also after a relog: CharacterRecord.SeaBattleReturn).</summary>
    public (int Map, float X, float Z)? OpenSeaExitOf(ClientSession session)
    {
        if (_openSeaReturn.TryGetValue(session, out var back)) return back;
        return session.Character.SeaBattleReturn is { Length: 3 } saved ? ((int)saved[0], saved[1], saved[2]) : null;
    }

    /// <summary>Any enemy ship left in a battle copy: NPC ships not sunk nor gone, or a captain at war with this one.</summary>
    private bool EnemiesLeft(OpenSeaBattle battle)
        => QuestBattleHolds(battle) || _ships.Values.Any(ship => ship.Definition.Copy == battle.Copy.Id && ship.Definition.Scene == battle.Scene && !ship.Dead && !ship.Gone
            && ship.Definition.BattleSide != SeaBattleSide.Ally && !ship.Definition.Protected);

    private void TickOpenSea(List<ClientSession> sailors, long now)
    {
        foreach (ClientSession gone in _openSeaReturn.Keys.Where(s => !s.InWorld).ToList()) _openSeaReturn.Remove(gone);
        foreach (OpenSeaBattle battle in _openSeaByCopy.Values.ToList())
        {
            List<ClientSession> inside = _context.World.Sessions.Where(s => s.InWorld && s.Copy == battle.Copy.Id && s.Scene == battle.Scene).ToList();
            // closed once empty for ten seconds; never while a deck fight will bring its captains back (BoardingDirectory). The
            // ten seconds used to count from the copy's opening, so a battle older than that closed on the tick its only
            // captain went onto the boarding deck (research boarding HANDOVER 2.2).
            BoardingDirectory decks = BoardingDirectory.Of(_context);
            bool awaited = decks.HoldsParent(battle.Copy.Id);
            if (inside.Count > 0 || awaited) battle.EmptySince = 0;
            else if (battle.EmptySince == 0) battle.EmptySince = Math.Max(now, battle.Copy.OpenedAt);
            if (inside.Count == 0 && !awaited && now - battle.EmptySince >= 10_000)
            {
                CloseOpenSeaBattle(battle);
                continue;
            }
            // party escorts whose captain has left (sunk and brought home, or sailed out) follow him out
            foreach (ClientSession stray in inside.Where(s => s.IsBot && s.Team?.Leader is { } lead && lead != s && !inside.Contains(lead) && !decks.AwayFrom(lead, battle.Copy.Id) && !s.SeaSunk).ToList())
            {
                LeaveOpenSeaBattle(stray, clear: true);
                inside.Remove(stray);
            }
            // another captain left afloat is an enemy; the captain's own party escorts are not
            bool enemies = EnemiesLeft(battle) || inside.Where(s => !s.SeaSunk).Select(s => s.Team?.Leader ?? s).Distinct().Count() > 1;
            if (enemies)
            {
                battle.ClearSince = 0;
            }
            else
            {
                if (battle.ClearSince == 0) battle.ClearSince = now;
                if (now - battle.ClearSince >= ClearSeconds * 1000L)
                {
                    foreach (ClientSession session in inside.Where(s => !s.SeaSunk && !s.AwaitingReturn))
                    {
                        session.SystemMessage(battle.Salvage ? "Nothing more floats here: you sail on." : "The waters are clear: you sail on.", SystemMessageKind.System);
                        LeaveOpenSeaBattle(session, clear: true);
                    }
                    continue;
                }
            }
            foreach (ClientSession session in inside) RefreshLeaveButton(session, now);
        }
    }

    private const string CratePrefix = "crate:";

    /// <summary>A floating "Goods in Wreck" crate of a salvage scene (WRECK-01): a drifter that holds one find.</summary>
    public static bool IsSalvageCrate(SeaNpcDefinition definition) => IsDrifter(definition) && definition.Loot.StartsWith(CratePrefix, StringComparison.Ordinal);

    public static string SalvageCrateItem(SeaNpcDefinition definition) => IsSalvageCrate(definition) ? definition.Loot[CratePrefix.Length..] : "";

    /// <summary>Crate <paramref name="index"/> of <paramref name="count"/> on a ring round the meeting point, in front of the
    /// arriving ship (she comes in south of it) [estimate: 14-30 units apart].</summary>
    public SeaNpcState SpawnSalvageCrate(OpenSeaBattle battle, string item, int index, int count)
    {
        double angle = Math.PI * 2 * index / Math.Max(1, count) + Random.NextDouble() * 0.4;
        float radius = 14f + (float)Random.NextDouble() * 16f;
        (float x, float z) = Afloat(battle.Scene, battle.X + (float)Math.Sin(angle) * radius, battle.Z + (float)Math.Cos(angle) * radius);
        string label = _context.Data.NameOf(ClientSession.SalvageCrateName);
        var definition = new SeaNpcDefinition
        {
            Id = NextTransientId(),
            Scene = battle.Scene,
            Copy = battle.Copy.Id,
            Model = ClientSession.SalvageCrateModel,
            Name = label.Length > 0 && label != ClientSession.SalvageCrateName ? label : "Goods in Wreck",
            Level = 1,
            Hull = 1,
            Sail = 1,
            Sailors = 1,
            Cannons = 0,
            Gold = 0,
            Kind = DrifterKind,
            Loot = CratePrefix + item,
            Ai = "",
            X = x,
            Z = z,
            Heading = Random.Next(3600),
            RespawnSeconds = 0,
            Transient = true,
            ExperiencePercent = 0,
        };
        return Spawn(definition);
    }

    private void CloseOpenSeaBattle(OpenSeaBattle battle)
    {
        _openSeaByCopy.Remove(battle.Copy.Id);
        foreach (SeaNpcState ship in _ships.Values.Where(s => s.Definition.Copy == battle.Copy.Id && s.Definition.Transient).ToList())
        {
            if (ship.Definition.OriginId != 0) ReleaseOrigin(ship.Definition, sunk: ship.Dead);
            Despawn(ship.Definition.Id);
        }
        InstanceDirectory.Of(_context).Close(battle.Copy, "");
        Log.Info("Sea", $"open-sea battle copy {battle.Copy.Id} closed");
    }
}
