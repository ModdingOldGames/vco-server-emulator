using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>A scheduled or running siege of one port.</summary>
public sealed class PortSiege
{
    public string Port { get; init; } = "";
    public string Attacker { get; init; } = "";
    public string Defender { get; init; } = "";
    public int Offshore { get; init; }
    public int Reserve { get; init; }
    public long StartAt { get; set; }
    public long EndAt { get; set; }
    public bool Active { get; set; }
    public int BarbetteId { get; set; }
    public List<int> Ships { get; } = [];
}

/// <summary>
/// Port sieges (docs/pvp.md "Guild wars and port sieges"). A guild leader declares a siege of a siegeable port
/// (AttackCity.ini) for the SiegeFee from the guild fund; it starts SiegeDelayMinutes later in the port's offshore waters,
/// where the port's barbette and its defender ships appear and fire on the besiegers. The besieging guild is at war with the
/// holder for the siege. Sinking the barbette before SiegeMinutes run out hands the port to the besiegers; otherwise the
/// holder keeps it. The holder's fund gets TaxPercent of every shop purchase in the port. Holdings persist with the guilds;
/// schedules do not survive a restart.
/// </summary>
public sealed class SiegeDirectory
{
    private const int FirstShipId = 900_000;
    private static readonly ConditionalWeakTable<ServerContext, SiegeDirectory> Directories = new();

    private readonly ServerContext _context;
    private readonly List<PortSiege> _sieges = [];
    private readonly Dictionary<string, long> _pendingTax = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _lastSiegeEnd = new(StringComparer.OrdinalIgnoreCase);
    private int _nextShipId = FirstShipId;
    private long _ticks;

    private SiegeDirectory(ServerContext context) => _context = context;

    public static SiegeDirectory Of(ServerContext context) => Directories.GetValue(context, key => new SiegeDirectory(key));

    private SiegeRules Rules => _context.Data.Rules.Siege;

    private static long Now => GameClock.UnixSeconds;

    public IReadOnlyList<PortSiege> Sieges => _sieges;

    public PortSiege? SiegeOf(string port) => _sieges.FirstOrDefault(siege => GuildDirectory.Same(siege.Port, port));

    /// <summary>The siegeable port (rules spelling) matching a name, or null.</summary>
    public string? PortNamed(string name) => Rules.Ports.FirstOrDefault(port => GuildDirectory.Same(port.Replace(" ", ""), name.Replace(" ", "")));

    /// <summary>Scene groups of a port (generated shipyards.json places).</summary>
    private List<int> GroupsOf(string port)
        => GameplayData.For(_context.Settings).Shipyards.FirstOrDefault(yard => GuildDirectory.Same(yard.Place, port))?.Groups ?? [];

    /// <summary>The siegeable port a scene belongs to, if any.</summary>
    public string? PortOfScene(int scene) => Rules.Ports.FirstOrDefault(port => GroupsOf(port).Contains(scene / 1000));

    // ---------------------------------------------------------------- commands

    public void Declare(ClientSession session, string name, long bid = 0)
    {
        if (!Rules.Enabled)
        {
            session.SystemMessage("Port sieges are switched off on this server.");
            return;
        }
        string? port = PortNamed(name);
        if (port == null)
        {
            session.SystemMessage($"{name} cannot be besieged. Ports that can: {string.Join(", ", Rules.Ports)}.");
            return;
        }
        Guild? guild = GuildDirectory.GuildWithDuty(session, GuildDuty.Leader, "Only the guild leader bids for a siege.");
        if (guild == null) return;
        if (guild.Level < Rules.SiegeMinGuildLevel)
        {
            session.SystemMessage($"A guild must reach level {Rules.SiegeMinGuildLevel} to besiege a port.");
            return;
        }
        Guild? holder = GuildDirectory.HolderOf(_context, port);
        if (holder == guild)
        {
            session.SystemMessage($"Your guild already holds {port}.");
            return;
        }
        if (holder != null && guild.Relation(holder) is not (GuildRelation.Hostile or GuildRelation.War))
        {
            session.SystemMessage($"{port} is held by {holder.Name}: your guilds must be hostile before you can besiege it.");
            return;
        }
        if (_sieges.Any(other => GuildDirectory.Same(other.Attacker, guild.Name)))
        {
            session.SystemMessage("Your guild is already besieging another port.");
            return;
        }
        long reserve = bid > 0 ? bid : Rules.SiegeFee;
        if (reserve < Rules.MinBid || reserve > Rules.MaxBid || reserve > int.MaxValue)
        {
            session.SystemMessage($"A siege bid is {Rules.MinBid:N0} to {Rules.MaxBid:N0} silver from the guild fund.");
            return;
        }
        if (SiegeOf(port) is { } running)
        {
            session.SystemMessage($"{running.Attacker} has already declared a siege of {port}.");
            return;
        }
        if (_lastSiegeEnd.TryGetValue(port, out long ended) && ended + Math.Max(0, Rules.SiegeCooldownMinutes) * 60L is long calm && calm > Now)
        {
            session.SystemMessage($"{port} was besieged lately; it can be attacked again in {(calm - Now + 59) / 60} minutes.");
            return;
        }
        int offshore = OffshoreOf(port);
        if (offshore == 0)
        {
            session.SystemMessage($"{port} has no offshore waters to fight in.");
            return;
        }
        if (!GuildDirectory.TakeFund(guild, (int)reserve))
        {
            session.SystemMessage($"The bid of {reserve:N0} silver must come from the guild fund; the fund holds {guild.Fund:N0}.");
            return;
        }
        var siege = new PortSiege
        {
            Port = port,
            Attacker = guild.Name,
            Defender = holder?.Name ?? "",
            Offshore = offshore,
            Reserve = (int)reserve,
            StartAt = ScheduledStart(),
        };
        siege.EndAt = siege.StartAt + Math.Max(1, Rules.SiegeMinutes) * 60L;
        _sieges.Add(siege);
        Broadcast($"The guild {guild.Name} declares a siege of {port}" + (holder != null ? $", held by {holder.Name}" : "")
            + $". The battle starts {StartText(siege.StartAt)} in the waters off {port} and lasts {Rules.SiegeMinutes} minutes.");
        if (holder != null)
            GuildDirectory.StartWar(_context, guild, holder, siege.EndAt, $"are at war over {port} until the siege ends");
        Log.Info(session.Tag, $"{session.Name} declares a siege of {port} for {guild.Name} (start {siege.StartAt}, offshore {offshore})");
    }

    /// <summary>The next siege slot: SiegeDay at SiegeHour (local time) at least SiegeDelayMinutes away, or just the delay.</summary>
    private long ScheduledStart()
    {
        long earliest = Now + Math.Max(0, Rules.SiegeDelayMinutes) * 60L;
        if (!Enum.TryParse(Rules.SiegeDay, true, out DayOfWeek day)) return earliest;
        DateTimeOffset local = DateTimeOffset.FromUnixTimeSeconds(earliest).ToLocalTime();
        DateTimeOffset slot = new DateTimeOffset(local.Year, local.Month, local.Day, Math.Clamp(Rules.SiegeHour, 0, 23), 0, 0, local.Offset);
        while (slot.DayOfWeek != day || slot.ToUnixTimeSeconds() < earliest) slot = slot.AddDays(1);
        return slot.ToUnixTimeSeconds();
    }

    private static string StartText(long start)
    {
        long minutes = (start - Now + 59) / 60;
        return minutes <= 120 ? $"in {minutes} minutes" : "on " + DateTimeOffset.FromUnixTimeSeconds(start).ToLocalTime().ToString("yyyy-MM-dd 'at' HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>GM: starts a declared siege now.</summary>
    public void StartNow(ClientSession session, string name)
    {
        string? port = PortNamed(name);
        PortSiege? siege = port == null ? null : SiegeOf(port);
        if (siege == null)
        {
            session.SystemMessage($"No siege of {name} is declared.");
            return;
        }
        if (siege.Active) return;
        siege.StartAt = Now;
        siege.EndAt = siege.StartAt + Math.Max(1, Rules.SiegeMinutes) * 60L;
        Begin(siege);
    }

    public void Report(ClientSession session)
    {
        var lines = new List<string>();
        foreach (string port in Rules.Ports)
        {
            Guild? holder = GuildDirectory.HolderOf(_context, port);
            string line = $"{port}: {(holder == null ? "held by the crown" : "held by " + holder.Name)}";
            if (SiegeOf(port) is { } siege)
                line += siege.Active
                    ? $", under siege by {siege.Attacker} ({(siege.EndAt - Now + 59) / 60} min left)"
                    : $", siege by {siege.Attacker} in {(siege.StartAt - Now + 59) / 60} min";
            lines.Add(line);
        }
        session.SystemMessage($"Ports (tax {Rules.TaxPercent} % to the holder): {string.Join("; ", lines)}.");
    }

    // ---------------------------------------------------------------- the battle

    private int OffshoreOf(string port)
    {
        foreach (int group in GroupsOf(port))
            if (_context.Data.Scenes.Exists(group * 1000 + 3)) return group * 1000 + 3;
        return 0;
    }

    /// <summary>The barbette stands between the sail-off arrival point and the go-ashore mark of the offshore scene.</summary>
    private (float X, float Z) BarbetteSpot(PortSiege siege)
    {
        int dock = siege.Offshore - 1;
        SceneLink? sailOff = SceneLinks.Load(_context.Settings).Links.FirstOrDefault(link => link.Scene == dock && link.TargetScene == siege.Offshore);
        SceneLink? ashore = SceneLinks.Load(_context.Settings).InScene(siege.Offshore).FirstOrDefault(link => link.TargetScene / 1000 == siege.Offshore / 1000);
        (float x, float z) = sailOff != null && ashore != null
            ? ((sailOff.TargetX + ashore.X) / 2f, (sailOff.TargetZ + ashore.Z) / 2f)
            : sailOff != null ? (sailOff.TargetX + 25f, sailOff.TargetZ)
            : ashore != null ? (ashore.X + 30f, ashore.Z) : (0f, 0f);
        // Out of every walk-in exit circle with room to fight around it: a ship that stops inside "Go ashore" (radius 45 off
        // Athens) is taken ashore by the sea-exit check.
        foreach (SceneLink exit in SceneLinks.Load(_context.Settings).InScene(siege.Offshore).Where(link => !link.Sail && link.Radius > 0f))
        {
            float clear = exit.Radius + 35f;
            float dx = x - exit.X, dz = z - exit.Z, distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance >= clear) continue;
            if (sailOff != null && distance < 0.5f) (dx, dz, distance) = (sailOff.TargetX - exit.X, sailOff.TargetZ - exit.Z, 1f);
            if (distance < 0.5f) (dx, dz, distance) = (1f, 0f, 1f);
            float length = MathF.Sqrt(dx * dx + dz * dz);
            (x, z) = (exit.X + dx / length * clear, exit.Z + dz / length * clear);
        }
        return (x, z);
    }

    private void Begin(PortSiege siege)
    {
        siege.Active = true;
        SeaWorld sea = SeaWorld.Of(_context);
        (float x, float z) = BarbetteSpot(siege);
        SiegeRules rules = Rules;
        SeaNpcState barbette = sea.Spawn(new SeaNpcDefinition
        {
            Id = _nextShipId++,
            Scene = siege.Offshore,
            Model = rules.BarbetteModel,
            Name = $"{siege.Port} Barbette",
            Level = 10,
            Hull = rules.BarbetteHull,
            Sail = rules.BarbetteHull / 4,
            Sailors = rules.BarbetteSailors,
            Cannons = rules.BarbetteCannons,
            HitPercent = rules.BarbetteHitPercent,
            Gold = 0,
            Reputation = rules.CaptureReputation,
            RespawnSeconds = 0,
            X = x,
            Z = z,
        });
        siege.BarbetteId = barbette.Definition.Id;
        siege.Ships.Add(barbette.Definition.Id);
        for (int i = 0; i < rules.DefenderShips; i++)
        {
            double angle = 2 * Math.PI * i / Math.Max(1, rules.DefenderShips);
            SeaNpcState guard = sea.Spawn(new SeaNpcDefinition
            {
                Id = _nextShipId++,
                Scene = siege.Offshore,
                Model = rules.DefenderModel,
                Name = $"{siege.Port} Defender",
                Level = 6,
                Hull = rules.DefenderHull,
                Sail = rules.DefenderSail,
                Sailors = rules.DefenderSailors,
                Cannons = rules.DefenderCannons,
                HitPercent = 65,
                Gold = 500,
                Reputation = 20,
                RespawnSeconds = 0,
                X = x + 22f * (float)Math.Cos(angle),
                Z = z + 22f * (float)Math.Sin(angle),
                Heading = (int)(angle * 180 / Math.PI),
            });
            siege.Ships.Add(guard.Definition.Id);
        }
        Broadcast($"The siege of {siege.Port} has begun: {siege.Attacker} attacks the {siege.Port} Barbette off the port. "
            + $"Sink it within {rules.SiegeMinutes} minutes to take the port.");
        Log.Info("Siege", $"siege of {siege.Port} by {siege.Attacker} begins in {siege.Offshore} (barbette {siege.BarbetteId} at {x:F0},{z:F0})");
    }

    private void End(PortSiege siege, Guild? winner)
    {
        _sieges.Remove(siege);
        _lastSiegeEnd[siege.Port] = Now;
        SeaWorld sea = SeaWorld.Of(_context);
        foreach (int id in siege.Ships.Where(id => id != siege.BarbetteId || winner == null)) sea.Despawn(id);
        if (winner != null) sea.Later(sea.Data.Rules.SinkSeconds + 1, () => sea.Despawn(siege.BarbetteId));
        Guild? defender = siege.Defender.Length > 0 ? GuildDirectory.Find(_context, siege.Defender) : null;
        if (winner != null)
        {
            GuildDirectory.SetHolder(_context, siege.Port, winner);
            string spoils = "";
            if (defender != null)
            {
                // Research 6.2 [high]: the winners plunder half the defenders' treasury; the losers lose 30 % commerce and industry.
                int plunder = (int)((long)defender.Fund * Math.Clamp(Rules.PlunderPercent, 0, 100) / 100);
                if (plunder > 0 && GuildDirectory.TakeFund(defender, plunder))
                {
                    GuildDirectory.AddFund(winner, plunder);
                    spoils = $" and plunders {plunder:N0} silver from {defender.Name}'s treasury";
                }
                int keep = 100 - Math.Clamp(Rules.DefeatCommerceIndustryLossPercent, 0, 100);
                defender.Commerce = defender.Commerce * keep / 100;
                defender.Industry = defender.Industry * keep / 100;
                GuildDirectory.SaveAll();
            }
            Broadcast($"{siege.Port} has fallen: the guild {winner.Name} now holds the port and collects its tax{spoils}.");
        }
        else
        {
            string holder = defender?.Name ?? "the crown";
            // Research 6.2 [high]: defenders who hold claim the attackers' war reserve (the siege fee).
            if (defender != null && siege.Reserve > 0) GuildDirectory.AddFund(defender, siege.Reserve);
            Broadcast($"The siege of {siege.Port} is over: the barbette stands and {holder} keeps the port"
                + (defender != null ? $" and claims {siege.Attacker}'s war reserve of {siege.Reserve:N0} silver." : "."));
        }
        Log.Info("Siege", $"siege of {siege.Port} by {siege.Attacker} ends: {(winner == null ? "held" : "taken by " + winner.Name)}");
    }

    public void Tick()
    {
        _ticks++;
        if (_ticks % 60 == 0) GuildDirectory.ExpireWars(_context);
        if (_ticks % Math.Max(1, Rules.TaxPaySeconds) == 0) PayTaxes();
        if (_sieges.Count == 0) return;
        long now = Now;
        SeaWorld sea = SeaWorld.Of(_context);
        foreach (PortSiege siege in _sieges.ToList())
        {
            if (!siege.Active)
            {
                if (now >= siege.StartAt) Begin(siege);
                continue;
            }
            if (now >= siege.EndAt)
            {
                End(siege, null);
                continue;
            }
            List<ClientSession> besiegers = sea.Sailors(siege.Offshore, 0)
                .Where(sailor => !sailor.SeaSunk && GuildDirectory.Of(_context, sailor.Name) is { } guild && GuildDirectory.Same(guild.Name, siege.Attacker))
                .ToList();
            if (besiegers.Count == 0) continue;
            foreach (int id in siege.Ships)
            {
                SeaNpcState? ship = sea.Find(id, siege.Offshore, 0);
                if (ship == null || ship.Dead || ship.Target != null) continue;
                ClientSession? nearest = besiegers.Where(sailor => sailor.Mover != null)
                    .Select(sailor => (sailor, distance: Distance(ship, sailor)))
                    .Where(pair => pair.distance <= Rules.DefenceRange)
                    .OrderBy(pair => pair.distance).Select(pair => pair.sailor).FirstOrDefault();
                if (nearest != null) sea.Provoke(ship, nearest);
            }
        }
    }

    private static float Distance(SeaNpcState ship, ClientSession sailor)
    {
        (float x, float z) = sailor.Mover!.Now();
        return MathF.Sqrt((ship.Definition.X - x) * (ship.Definition.X - x) + (ship.Definition.Z - z) * (ship.Definition.Z - z));
    }

    /// <summary>Only the besieging guild fights the barbette and the defenders of a running siege.</summary>
    public bool MayAttack(ClientSession session, SeaNpcState ship, out string reason)
    {
        reason = "";
        // a quest battle's ally, or a boat that may no longer be fired on (SeaWorld.QuestBattles)
        if (ship.Definition.BattleSide == SeaBattleSide.Ally || ship.Definition.Protected)
        {
            reason = $"The {ship.Definition.Name} is not your enemy.";
            return false;
        }
        PortSiege? siege = _sieges.FirstOrDefault(entry => entry.Active && entry.Ships.Contains(ship.Definition.Id));
        if (siege == null) return true;
        Guild? guild = GuildDirectory.Of(_context, session.Name);
        if (guild != null && GuildDirectory.Same(guild.Name, siege.Attacker)) return true;
        reason = $"Only the besieging guild {siege.Attacker} fights the defences of {siege.Port}.";
        return false;
    }

    /// <summary>Called when a sea NPC sinks: the barbette of a running siege falls to the besiegers.</summary>
    public void OnShipSunk(ClientSession sinker, SeaNpcState ship)
    {
        PortSiege? siege = _sieges.FirstOrDefault(entry => entry.Active && entry.BarbetteId == ship.Definition.Id);
        if (siege == null) return;
        Guild? guild = GuildDirectory.Of(_context, sinker.Name);
        End(siege, guild != null && GuildDirectory.Same(guild.Name, siege.Attacker) ? guild : null);
    }

    /// <summary>Port tax: a share of a purchase in a held port goes into the holder's fund (the price is unchanged).</summary>
    public void CollectTax(ClientSession buyer, long price)
    {
        if (price <= 0 || Rules.TaxPercent <= 0 || PortOfScene(buyer.Scene) is not { } port) return;
        if (GuildDirectory.HolderOf(_context, port) is not { } holder) return;
        long tax = price * Rules.TaxPercent / 100;
        if (tax <= 0) return;
        _pendingTax[holder.Name] = _pendingTax.GetValueOrDefault(holder.Name) + tax;
        Log.Debug("Siege", $"{port} tax {tax} from {buyer.Name} for {holder.Name}");
    }

    /// <summary>Pays the collected port tax into the holders' funds (every TaxPaySeconds; research: hourly).</summary>
    public void PayTaxes()
    {
        foreach ((string name, long amount) in _pendingTax.ToList())
            if (GuildDirectory.Find(_context, name) is { } holder) GuildDirectory.AddFund(holder, (int)Math.Min(int.MaxValue, amount));
        _pendingTax.Clear();
    }

    private void Broadcast(string text)
    {
        foreach (ClientSession session in _context.World.Sessions.Where(session => session.InWorld).ToList())
            session.SystemMessage(text, SystemMessageKind.System);
    }
}
