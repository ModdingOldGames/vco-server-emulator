using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Runs the 2008-2009 events (GameEventCatalog, hand-made events.json from research secH): an event is on when its calendar
/// window says so (months, day range, weekdays) or a GM forced it (/event force &lt;key&gt;). While it runs its NPCs are
/// shown in their scenes and its monsters (the Christmas elks) roam and come back RespawnSeconds after a kill; when it ends
/// they disappear. The regatta's runs and finishing order live here (in memory: a restart voids the running races).
/// docs/content-sources.md "0.70 research import" -> Events.
/// </summary>
public sealed class EventDirectory
{
    /// <summary>Seconds before a killed event monster returns while its event runs [server].</summary>
    public static int RespawnSeconds { get; set; } = 300;

    private static readonly ConditionalWeakTable<ServerContext, EventDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly HashSet<string> _forced = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _off = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _active = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, long> _killedAt = [];
    private long _nextCheck;

    private EventDirectory(ServerContext context) => _context = context;

    public static EventDirectory Of(ServerContext context) => Directories.GetValue(context, key => new EventDirectory(key));

    private GameEventCatalog Catalog => _context.Data.Events;

    /// <summary>A regatta run: checkpoints passed in order, voided by a teleport.</summary>
    public sealed class RaceRun
    {
        public int Passed { get; set; }
        public bool Void { get; set; }
        public long StartedAt { get; init; }
    }

    private readonly Dictionary<string, RaceRun> _races = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Finishers of the regatta by race day (yyyy-MM-dd) in order.</summary>
    private readonly Dictionary<string, List<string>> _finishers = [];

    public bool Active(GameEventDefinition definition)
        => _forced.Contains(definition.Key) || (!_off.Contains(definition.Key) && definition.Scheduled(GameClock.Now));

    public bool Active(string key) => Catalog.Find(key) is { } definition && Active(definition);

    public IEnumerable<GameEventDefinition> Running => Catalog.Events.Where(Active);

    /// <summary>Whether a player sees this NPC now: always for ordinary NPCs, for an event NPC only while its event runs (and
    /// in its months, for the fishing envoys).</summary>
    public bool Visible(NpcDefinition npc)
    {
        // kept out of the world (npc-hidden.csv, no completable quest) or outside its quests' event windows (NpcPresence)
        if (npc.Hidden.Length > 0) return false;
        if (npc.QuestWindows.Count > 0 && !QuestWindowOpen(npc)) return false;
        if (npc.Event.Length == 0) return true;
        if (Catalog.Find(npc.Event) is not { } definition || !Active(definition)) return false;
        if (!Catalog.NpcIds.TryGetValue(npc.Id, out var entry) || entry.Npc.Months.Count == 0 || _forced.Contains(definition.Key)) return true;
        return entry.Npc.Months.Contains(GameClock.Now.Month);
    }

    /// <summary>Whether one of the event windows of this NPC's quests is open now (the quests' own rule, ClientSession.EventActive).</summary>
    public bool QuestWindowOpen(NpcDefinition npc)
        => npc.QuestWindows.Any(window => ClientSession.EventWindowOpen(_context.Data.Rules.Pvp, window, GameClock.Now));

    /// <summary>NPCs with quest windows shown at the last Refresh (null before the first).</summary>
    private HashSet<int>? _windowShown;

    /// <summary>Shows or removes the NPCs whose quests' event window opened or closed since the last check.</summary>
    private void RefreshQuestWindows()
    {
        bool first = _windowShown == null;
        _windowShown ??= [];
        foreach (NpcDefinition npc in _context.Data.Npcs.Values.Where(n => n.QuestWindows.Count > 0 && n.Hidden.Length == 0))
        {
            bool on = Visible(npc);
            if (on == _windowShown.Contains(npc.Id)) continue;
            if (on) _windowShown.Add(npc.Id);
            else _windowShown.Remove(npc.Id);
            if (first) continue;
            Log.Info("Events", $"{npc.Name} ({npc.Id}) {(on ? "arrives for" : "leaves after")} the event window {string.Join(" / ", npc.QuestWindows)}");
            foreach (ClientSession session in _context.World.InScene(npc.Scene, 0))
            {
                if (on) session.ShowNpc(npc);
                else session.Send(ScenePackets.RemoveObject(npc.Id), "(event quest NPC leaves)");
            }
        }
    }

    /// <summary>GM: runs an event now whatever the calendar says ("force"), or stops it ("off"), or back to the calendar.</summary>
    public string Force(string key, bool on)
    {
        if (Catalog.Find(key) is not { } definition) return $"No event '{key}'. Events: {string.Join(", ", Catalog.Events.Select(e => e.Key))}.";
        if (on)
        {
            _off.Remove(definition.Key);
            _forced.Add(definition.Key);
        }
        else
        {
            _forced.Remove(definition.Key);
            _off.Add(definition.Key);
        }
        Refresh();
        return $"{definition.Title} is {(Active(definition) ? "running" : "off")} ({(on ? "forced by GM" : "stopped by GM")}).";
    }

    /// <summary>GM: every event back to its calendar.</summary>
    public string Calendar()
    {
        _forced.Clear();
        _off.Clear();
        Refresh();
        return "Events follow the calendar again: " + Describe();
    }

    public string Describe()
    {
        var running = Running.Select(e => e.Title).ToList();
        return running.Count == 0 ? "no event runs now." : "running: " + string.Join(", ", running) + ".";
    }

    public void Tick()
    {
        long now = GameClock.TickCount64;
        if (now < _nextCheck) return;
        _nextCheck = now + 5000;
        Refresh();
        foreach ((int id, var entry) in Catalog.MonsterIds)
        {
            if (!_active.Contains(entry.Event.Key) || !_context.Data.Monsters.TryGetValue(id, out MonsterDefinition? monster)) continue;
            MonsterState state = _context.World.Monster(monster);
            if (!state.Dead) continue;
            long killed = _killedAt.GetValueOrDefault(id);
            if (killed != 0 && now - killed < RespawnSeconds * 1000L) continue;
            Wake(monster, state);
        }
    }

    /// <summary>Applies the start or end of events: NPCs shown or removed, monsters woken or sent away.</summary>
    public void Refresh()
    {
        RefreshQuestWindows();
        foreach (GameEventDefinition definition in Catalog.Events)
        {
            bool on = Active(definition);
            if (on == _active.Contains(definition.Key)) continue;
            if (on) _active.Add(definition.Key);
            else _active.Remove(definition.Key);
            Log.Info("Events", $"{definition.Title} {(on ? "starts" : "ends")}");
            foreach (NpcDefinition npc in _context.Data.Npcs.Values.Where(n => n.Event == definition.Key))
                foreach (ClientSession session in _context.World.InScene(npc.Scene, 0))
                {
                    if (on && Visible(npc)) session.ShowNpc(npc);
                    else session.Send(ScenePackets.RemoveObject(npc.Id), "(event NPC leaves)");
                }
            foreach ((int id, var entry) in Catalog.MonsterIds.Where(m => m.Value.Event == definition))
            {
                if (!_context.Data.Monsters.TryGetValue(id, out MonsterDefinition? monster)) continue;
                MonsterState state = _context.World.Monster(monster);
                if (on)
                {
                    _killedAt.Remove(id);
                    Wake(monster, state);
                }
                else if (!state.Dead)
                {
                    state.Dead = true;
                    state.Target = null;
                    foreach (ClientSession session in _context.World.InScene(monster.Scene, 0)) session.Send(ScenePackets.RemoveObject(monster.Id), "(event monster leaves)");
                }
            }
            if (definition.Key.Equals(ClientSession.HolidaySnowEvent, StringComparison.OrdinalIgnoreCase)) ClientSession.HolidaySnowChanged(_context);
            foreach (ClientSession session in _context.World.Sessions.Where(s => s.InWorld).ToList())
                session.SystemMessage(on ? $"The {definition.Title} has begun!" : $"The {definition.Title} is over.", SystemMessageKind.System);
        }
    }

    private void Wake(MonsterDefinition monster, MonsterState state)
    {
        state.Hp = monster.Hp;
        state.Dead = false;
        state.Fled = false;
        state.X = monster.X;
        state.Z = monster.Z;
        state.Target = null;
        _context.World.ClearCorpse(monster, 0);
        foreach (ClientSession session in _context.World.InScene(monster.Scene, 0)) session.SendMonster(monster, "(event monster)");
    }

    public void MonsterKilled(MonsterDefinition monster) => _killedAt[monster.Id] = GameClock.TickCount64;

    // ---------------------------------------------------------------- regatta

    public static string RaceDay => GameClock.Now.ToString("yyyy-MM-dd");

    public RaceRun? RaceOf(string player) => _races.GetValueOrDefault(player);

    public RaceRun StartRace(string player) => _races[player] = new RaceRun { StartedAt = GameClock.TickCount64 };

    public void EndRace(string player) => _races.Remove(player);

    /// <summary>Records a finisher of today's race; returns his place (1-based).</summary>
    public int Finish(string player)
    {
        if (!_finishers.TryGetValue(RaceDay, out List<string>? list)) _finishers[RaceDay] = list = [];
        if (!list.Contains(player, StringComparer.OrdinalIgnoreCase)) list.Add(player);
        return list.FindIndex(p => p.Equals(player, StringComparison.OrdinalIgnoreCase)) + 1;
    }

    private Dictionary<int, GeneratedContent.SceneSummary>? _scenes;

    /// <summary>The port (place) of a scene and its kind (generated scenes.json).</summary>
    public (string Place, string Kind) PlaceOf(int scene)
    {
        _scenes ??= GeneratedContent.SceneSummaries(_context.Settings);
        return _scenes.TryGetValue(scene, out var summary) ? (summary.Place, summary.Kind) : ("", "");
    }

    public bool FinishedToday(string player) => _finishers.TryGetValue(RaceDay, out List<string>? list) && list.Contains(player, StringComparer.OrdinalIgnoreCase);
}
