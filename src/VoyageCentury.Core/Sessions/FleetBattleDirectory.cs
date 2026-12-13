using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using OpenVCO.Formats.Navigation;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Oslo Fleet Contention (research secF #1 [high], vc.woniu.com/jjzl/jd.html, v0.56-0.70): captains' fleets register with
/// the Fleet Contention Envoy in Oslo and fight over 20 bases on the water off Oslo; every scoring tick a base held by one
/// fleet scores for it (Devil bases 1 point, Hades bases 5); the battle pays Fleet Glory (the points) and the winner's Fleet
/// Fund. A base is held by the only fleet with a ship within CaptureRadius of it (contested or empty bases keep their
/// holder). Number of Hades bases, scoring tick, weekly slot (Sunday 21:00, 60 minutes), base layout, capture radius and
/// the fund prize are [server]. GM: /fleetbattle start|stop|status. docs/systems-070.md "Oslo Fleet Contention".
/// </summary>
public sealed class FleetBattleDirectory
{
    /// <summary>Oslo Offshore, where the bases lie.</summary>
    public const int BattleScene = 1001003;
    public const float CaptureRadius = 30f;

    private static readonly ConditionalWeakTable<ServerContext, FleetBattleDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly HashSet<string> _registered = new(StringComparer.OrdinalIgnoreCase);

    private FleetBattleDirectory(ServerContext context) => _context = context;

    public static FleetBattleDirectory Of(ServerContext context) => Directories.GetValue(context, key => new FleetBattleDirectory(key));

    public sealed class FleetBase
    {
        public int Index { get; init; }
        public bool Hades { get; init; }
        public float X { get; init; }
        public float Z { get; init; }
        public string Holder { get; set; } = "";
        public string Name => Hades ? $"Hades Base {Index}" : $"Devil Base {Index}";
    }

    public sealed class Battle
    {
        public List<FleetBase> Bases { get; } = [];
        public Dictionary<string, long> Scores { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Fleets { get; } = new(StringComparer.OrdinalIgnoreCase);
        public long EndsAt { get; set; }
        public long NextScoreAt { get; set; }
        public bool Forced { get; init; }
    }

    public Battle? Current { get; private set; }

    public IReadOnlyCollection<string> Registered => _registered;

    private FleetRule070 Rule => _context.Data.Research070.Fleets;

    private Systems070Directory Fleets => Systems070Directory.Of(_context);

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public bool InWindow(DateTime now)
    {
        if (!Rule.ContentionDays.Contains((int)now.DayOfWeek)) return false;
        DateTime start = now.Date.AddHours(Math.Clamp(Rule.ContentionHour, 0, 23));
        return now >= start && now < start.AddMinutes(Math.Max(1, Rule.ContentionMinutes));
    }

    /// <summary>The captain or vice captain registers his fleet for the next (or the running) contention.</summary>
    public string Register(ClientSession session)
    {
        FleetGroup? fleet = Fleets.FleetOf(session.Name);
        if (fleet == null) return "Only a captain's fleet can enter the Fleet Contention.";
        if (!fleet.Captain.Equals(session.Name, StringComparison.OrdinalIgnoreCase) && !fleet.ViceCaptain.Equals(session.Name, StringComparison.OrdinalIgnoreCase))
            return "Only the captain or the vice captain can register the fleet.";
        _registered.Add(fleet.Name);
        Current?.Fleets.Add(fleet.Name);
        return $"{fleet.Name} is registered for the Oslo Fleet Contention ({_registered.Count} fleets). It is fought off Oslo {Schedule()}.";
    }

    public string Schedule()
    {
        string[] names = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
        return $"{string.Join(", ", Rule.ContentionDays.Select(d => names[Math.Clamp(d, 0, 6)]))} {Rule.ContentionHour:00}:00 for {Rule.ContentionMinutes} minutes";
    }

    /// <summary>Opens the battle: the bases are laid out on the open water around the Oslo Offshore spawn.</summary>
    public string Start(bool forced)
    {
        if (Current != null) return "The Fleet Contention is under way.";
        if (!_context.Data.Scenes.Exists(BattleScene)) return "There are no waters off Oslo in this world.";
        var battle = new Battle { Forced = forced, EndsAt = Now + Math.Max(1, Rule.ContentionMinutes) * 60L, NextScoreAt = Now + Math.Max(1, Rule.ScoreSeconds) };
        foreach (string name in _registered) battle.Fleets.Add(name);
        var spawn = _context.Data.Scenes.SpawnPoint(BattleScene);
        NavGrid? grid = _context.Settings.World.Collision ? SceneNavigation.ForMovement(_context.Settings.ResourcePath, BattleScene, true) : null;
        int count = Math.Max(1, Rule.Bases), hades = Math.Clamp(Rule.HadesBases, 0, count);
        for (int i = 0; i < count; i++)
        {
            double angle = 2 * Math.PI * i / count;
            float radius = i % 2 == 0 ? 70f : 130f;
            float x = spawn.X + (float)Math.Cos(angle) * radius, z = spawn.Z + (float)Math.Sin(angle) * radius;
            if (grid != null && !grid.IsWalkable(x, z) && grid.NearestWalkable(x, z, 64) is { } water) (x, z) = water;
            // Every count/hades-th base is a Hades base (spread round the ring).
            bool isHades = hades > 0 && i % Math.Max(1, count / hades) == 0 && battle.Bases.Count(b => b.Hades) < hades;
            battle.Bases.Add(new FleetBase { Index = i + 1, Hades = isHades, X = x, Z = z });
        }
        Current = battle;
        Announce($"The Oslo Fleet Contention begins: {battle.Fleets.Count} fleets fight for {count} bases ({hades} Hades bases worth {Rule.HadesPoints} points, the others {Rule.DevilPoints}) off Oslo!");
        Log.Info("FleetBattle", $"started ({battle.Fleets.Count} fleets){(forced ? " by GM" : "")}");
        return "The Fleet Contention has started.";
    }

    /// <summary>Holders of the bases now: the only registered fleet with a ship near a base takes it.</summary>
    public void UpdateHolders()
    {
        if (Current is not { } battle) return;
        var ships = _context.World.Sessions.Where(s => s.InWorld && s.AtSea && !s.SeaSunk && s.Scene == BattleScene && s.Copy == 0)
            .Select(s => (Session: s, Fleet: Fleets.FleetOf(s.Name)?.Name)).Where(p => p.Fleet != null && battle.Fleets.Contains(p.Fleet)).ToList();
        foreach (FleetBase fleetBase in battle.Bases)
        {
            var present = ships.Where(p => { (float x, float z) = p.Session.Mover?.Now() ?? (float.MaxValue, float.MaxValue); return Math.Sqrt((x - fleetBase.X) * (x - fleetBase.X) + (z - fleetBase.Z) * (z - fleetBase.Z)) <= CaptureRadius; })
                .Select(p => p.Fleet!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (present.Count != 1 || present[0].Equals(fleetBase.Holder, StringComparison.OrdinalIgnoreCase)) continue;
            fleetBase.Holder = present[0];
            foreach ((ClientSession s, _) in ships)
                s.SystemMessage($"{present[0]} takes {fleetBase.Name}!", SystemMessageKind.System);
        }
    }

    /// <summary>One scoring tick: each held base scores for its holder.</summary>
    public void Score()
    {
        if (Current is not { } battle) return;
        foreach (FleetBase fleetBase in battle.Bases.Where(b => b.Holder.Length > 0))
            battle.Scores[fleetBase.Holder] = battle.Scores.GetValueOrDefault(fleetBase.Holder) + (fleetBase.Hades ? Rule.HadesPoints : Rule.DevilPoints);
    }

    public string Status()
    {
        if (Current is not { } battle) return $"The Oslo Fleet Contention is fought {Schedule()}; {_registered.Count} fleets registered.";
        string scores = battle.Scores.Count == 0 ? "no points yet" : string.Join(", ", battle.Scores.OrderByDescending(s => s.Value).Select(s => $"{s.Key} {s.Value}"));
        return $"Fleet Contention: {battle.Bases.Count(b => b.Holder.Length > 0)}/{battle.Bases.Count} bases held; {scores}; {Math.Max(0, battle.EndsAt - Now) / 60} minutes left.";
    }

    public string Stop()
    {
        if (Current is not { } battle) return "No Fleet Contention is under way.";
        Current = null;
        _registered.Clear();
        var ranking = battle.Scores.Where(s => s.Value > 0).OrderByDescending(s => s.Value).ToList();
        foreach ((string name, long points) in ranking)
            if (Fleets.Fleet(name) is { } fleet) fleet.Glory += points;
        string text;
        if (ranking.Count == 0) text = "The Oslo Fleet Contention ends: no fleet held a base.";
        else
        {
            (string winner, long points) = (ranking[0].Key, ranking[0].Value);
            if (Fleets.Fleet(winner) is { } fleet) fleet.Fund += Rule.WinnerFund;
            text = $"The Oslo Fleet Contention ends: {winner} wins with {points} points and {Rule.WinnerFund} silver for its fleet fund!";
        }
        Fleets.Save();
        Announce(text);
        Log.Info("FleetBattle", text);
        return text;
    }

    public void Tick()
    {
        DateTime now = DateTime.Now;
        if (Current == null)
        {
            if (InWindow(now) && _registered.Count >= 2) Start(false);
            return;
        }
        UpdateHolders();
        if (Now >= Current.NextScoreAt)
        {
            Current.NextScoreAt = Now + Math.Max(1, Rule.ScoreSeconds);
            Score();
        }
        if (Now >= Current.EndsAt || (!Current.Forced && !InWindow(now))) Stop();
    }

    private void Announce(string text)
    {
        foreach (ClientSession session in _context.World.Sessions.Where(s => s.InWorld).ToList())
            session.SystemMessage(text, SystemMessageKind.System);
    }
}
