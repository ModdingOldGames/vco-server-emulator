using System.Globalization;
using System.Runtime.CompilerServices;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The sailor bar boat race (0.70 dlgSailorBar game type 0, "dragon boat" race) [RE of UILogic_Main 0.70, docs/systems-070.md
/// "Boat race"]: eight boats; a betting phase ("support"), the race, the result; then the next race. The schedule, boat
/// numbers, odds and the stake (silver, or the "Treasures from the Heaven" articles the client counts) are [server].
/// </summary>
public sealed class BoatRaceDirectory
{
    public const int Lanes = 8;
    /// <summary>Course length: the client draws boats at 0-300 and treats -1 as "arrived" [RE: constants 300.0 / -1.0].</summary>
    public const int Course = 300;
    /// <summary>Most points one player may put on one race [RE: the bet window allows 1000 minus the player's own funds].</summary>
    public const int MaxPointsPerRace = 1000;
    /// <summary>Bets are multiples of 20 points [RE: (combo index + 1) * 20].</summary>
    public const int PointStep = 20;
    /// <summary>The article the 0.70 window counts as "Current Quantity" [RE: item Name DJ007052, namelist "Treasures from the Heaven"].</summary>
    public const string ChipItem = "DJ007052";
    /// <summary>Silver per point when no chip article is carried [server].</summary>
    public const int SilverPerPoint = 1000;

    public static int BetSeconds { get; set; } = 240;
    public static int ResultSeconds { get; set; } = 30;
    public static int MaxRaceSeconds { get; set; } = 120;

    private static readonly string[] BoatNames =
    [
        "Sea Swallow", "Golden Carp", "Red Dragon", "Storm Petrel", "Jade Turtle", "Black Pearl", "Silver Marlin", "Morning Star",
        "Iron Oar", "Lucky Wave", "Blue Heron", "Coral Queen", "Wind Runner", "Old Salt", "Flying Fish", "Sea Lion",
    ];

    private static readonly ConditionalWeakTable<ServerContext, BoatRaceDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly Random _random = new();

    private BoatRaceDirectory(ServerContext context)
    {
        _context = context;
        NewRace();
    }

    public static BoatRaceDirectory Of(ServerContext context) => Directories.GetValue(context, key => new BoatRaceDirectory(key));

    public sealed class Boat
    {
        public int Lane { get; init; }
        public string Name { get; init; } = "";
        /// <summary>Picture set 1-3 (LongBoat_0n_ff in draw.ini) [RE].</summary>
        public int Picture { get; init; }
        public int Maneuverability { get; init; }
        public int OarPower { get; init; }
        /// <summary>Return rate: silver paid per point staked on the winner (odds).</summary>
        public double Odds { get; set; }
        public double Position { get; set; }
        public double Speed { get; set; }
        /// <summary>Order of arrival (1 = winner; 0 = still racing).</summary>
        public int Place { get; set; }
        public double Strength => 1 + OarPower * 0.25 + Maneuverability * 0.15;
    }

    public sealed class Bet
    {
        public string Player { get; init; } = "";
        public int Lane { get; init; }
        public int Points { get; set; }
        public int ChipPoints { get; set; }
    }

    public enum Phase { Betting, Racing, Result }

    public int Race { get; private set; }
    public Phase State { get; private set; }
    public long PhaseEnds { get; private set; }
    public List<Boat> Boats { get; private set; } = [];
    public List<Bet> Bets { get; } = [];
    public int Winner { get; private set; } = -1;
    /// <summary>Winners of the last race and what they won (table 22 "Rank for each round").</summary>
    public List<(string Name, long Silver)> LastWinners { get; } = [];
    /// <summary>Players with the race page open (the window's game type 0).</summary>
    private readonly HashSet<ClientSession> _watchers = [];
    private long _lastStep;

    private static long Now => GameClock.TickCount64;

    public int SecondsLeft => (int)Math.Max(0, (PhaseEnds - Now + 999) / 1000);

    private void NewRace()
    {
        Race++;
        State = Phase.Betting;
        PhaseEnds = Now + BetSeconds * 1000L;
        Winner = -1;
        Bets.Clear();
        // The eight lanes carry the client's own boat names (0.70 namelist SHIP_NAME_1..8 [client], research secF #4 [high]);
        // a world without them draws from the server's list.
        List<string> lanes = _context.Data.Research070.SailorBar.BoatNames.Where(n => n.Length > 0).ToList();
        var names = lanes.Count >= Lanes ? lanes.Take(Lanes).ToList() : BoatNames.OrderBy(_ => _random.Next()).Take(Lanes).ToList();
        Boats = Enumerable.Range(0, Lanes).Select(i => new Boat
        {
            Lane = i, Name = names[i], Picture = 1 + _random.Next(3), Maneuverability = 1 + _random.Next(10), OarPower = 1 + _random.Next(10),
        }).ToList();
        // Odds from each boat's share of strength^4 (a rough win chance), 10 % house margin, 1.2-20 [server].
        double total = Boats.Sum(b => Math.Pow(b.Strength, 4));
        foreach (Boat boat in Boats)
            boat.Odds = Math.Round(Math.Clamp(0.9 / (Math.Pow(boat.Strength, 4) / total), 1.2, 20), 1);
    }

    // ---------------------------------------------------------------- client words

    /// <summary>"csShowSailorBarWnd 0 ...": the race page: phase, boats, funds, rankings.</summary>
    public void Open(ClientSession session)
    {
        _watchers.Add(session);
        SendAll(session);
    }

    public void Close(ClientSession session) => _watchers.Remove(session);

    /// <summary>"csGuessWinShip &lt;lane 0-7&gt; &lt;points&gt;" [RE "csGuessWinShip %d %d": the boat combo and (index + 1) * 20].</summary>
    public string PlaceBet(ClientSession session, int lane, int points)
    {
        if (State != Phase.Betting) return "The boats are racing; wait for the next race to support a boat.";
        if (lane < 0 || lane >= Lanes) return "There is no such sea-route.";
        if (points < PointStep || points % PointStep != 0) return $"Support a boat with a multiple of {PointStep} points.";
        // One support is one entry of the window's combo, (index + 1) x 20 = 20 .. 200 (research secF #4 [high]).
        int stakeMax = Math.Max(PointStep, _context.Data.Research070.SailorBar.StakeMax);
        if (points > stakeMax) return $"One support is at most {stakeMax} points.";
        int own = Bets.Where(b => b.Player.Equals(session.Name, StringComparison.OrdinalIgnoreCase)).Sum(b => b.Points);
        if (own + points > MaxPointsPerRace) return $"You can support with {MaxPointsPerRace - own} more points in this race.";
        int chips = Math.Min(points, session.OwnedAnywhereOf(ChipItem));
        long silver = (long)(points - chips) * SilverPerPoint;
        if (session.Money < silver) return $"{points} points cost {silver:N0} silver coins ({SilverPerPoint} a point).";
        if (chips > 0) session.TakeOwnedAnywhere(ChipItem, chips);
        if (silver > 0) session.SetMoney(session.Money - silver);
        Bet? bet = Bets.FirstOrDefault(b => b.Lane == lane && b.Player.Equals(session.Name, StringComparison.OrdinalIgnoreCase));
        if (bet == null) Bets.Add(bet = new Bet { Player = session.Name, Lane = lane });
        bet.Points += points;
        bet.ChipPoints += chips;
        session.Save();
        Log.Info("BoatRace", $"{session.Name} supports boat {lane + 1} with {points} points (race {Race})");
        foreach (ClientSession watcher in _watchers.Where(w => w.InWorld).ToList()) SendFunds(watcher);
        return $"You support {Boats[lane].Name} (sea-route {lane + 1}) with {points} points" + (silver > 0 ? $" ({silver:N0} silver coins)." : ".");
    }

    // ---------------------------------------------------------------- schedule

    public void Tick()
    {
        _watchers.RemoveWhere(w => !w.InWorld);
        switch (State)
        {
            case Phase.Betting when Now >= PhaseEnds:
                StartRace();
                break;
            case Phase.Racing when Now - _lastStep >= 1000:
                Step();
                break;
            case Phase.Result when Now >= PhaseEnds:
                NewRace();
                foreach (ClientSession watcher in _watchers.ToList()) SendAll(watcher);
                break;
        }
    }

    /// <summary>Ends the betting at once (tests, GM).</summary>
    public void StartRace()
    {
        State = Phase.Racing;
        PhaseEnds = Now + MaxRaceSeconds * 1000L;
        _lastStep = Now;
        foreach (Boat boat in Boats) boat.Speed = 0;
        foreach (ClientSession watcher in _watchers.ToList())
        {
            SendPhase(watcher);
            SendBoats(watcher);
            SendFunds(watcher);
            watcher.SendScript("scShipMatchStart", "(boat race start)");
            SendPositions(watcher);
        }
        Log.Info("BoatRace", $"race {Race} starts ({Bets.Sum(b => b.Points)} points staked)");
    }

    /// <summary>One second of racing: pace = strength x (0.7-1.3) x 2.2 units, oar power keeps it steady, maneuverability avoids losing way [server].</summary>
    public void Step()
    {
        _lastStep = Now;
        foreach (Boat boat in Boats.Where(b => b.Place == 0))
        {
            double luck = 0.7 + _random.NextDouble() * 0.6;
            if (_random.Next(10) >= boat.Maneuverability) luck *= 0.8;
            boat.Speed = boat.Strength * luck * 2.2;
            boat.Position = Math.Min(Course, boat.Position + boat.Speed);
        }
        int place = Boats.Max(b => b.Place);
        foreach (Boat boat in Boats.Where(b => b.Place == 0 && b.Position >= Course).OrderByDescending(b => b.Speed))
            boat.Place = ++place;
        if (Winner < 0 && Boats.FirstOrDefault(b => b.Place == 1) is { } first)
        {
            Winner = first.Lane;
            foreach (ClientSession watcher in _watchers.ToList()) watcher.SendScript($"scShipMatchArrive {Winner}", "(boat race winner)");
        }
        foreach (ClientSession watcher in _watchers.ToList()) SendPositions(watcher);
        if (Boats.All(b => b.Place > 0) || Now >= PhaseEnds) FinishRace();
    }

    private void FinishRace()
    {
        if (Winner < 0)
        {
            Boat leader = Boats.OrderByDescending(b => b.Position).First();
            Winner = leader.Lane;
        }
        foreach (Boat boat in Boats.Where(b => b.Place == 0).OrderByDescending(b => b.Position)) boat.Place = Boats.Max(b => b.Place) + 1;
        State = Phase.Result;
        PhaseEnds = Now + ResultSeconds * 1000L;
        Boat won = Boats[Winner];
        LastWinners.Clear();
        foreach (Bet bet in Bets.Where(b => b.Lane == Winner))
        {
            long silver = (long)Math.Round(bet.Points * won.Odds * SilverPerPoint);
            ClientSession? online = _context.World.FindPlayer(bet.Player);
            var record = online?.Character ?? _context.Accounts.FindCharacter(bet.Player);
            if (record == null) continue;
            record.BoatRaceWinnings += silver;
            Data.AchievementMeasures.Count(record, "race");
            if (online != null)
            {
                online.SetMoney(online.Money + silver);
                online.SystemMessage($"{won.Name} wins the boat race! Your {bet.Points} points return {silver:N0} silver coins.", SystemMessageKind.System);
                online.Save();
            }
            else record.Bank = (int)Math.Min(int.MaxValue, (long)record.Bank + silver);
            LastWinners.Add((record.Name, silver));
        }
        LastWinners.Sort((x, y) => y.Silver.CompareTo(x.Silver));
        foreach (string loser in Bets.Where(b => b.Lane != Winner).Select(b => b.Player).Distinct(StringComparer.OrdinalIgnoreCase))
            if (!LastWinners.Any(w => w.Name.Equals(loser, StringComparison.OrdinalIgnoreCase)))
                _context.World.FindPlayer(loser)?.SystemMessage($"{won.Name} wins the boat race; your boat lost.", SystemMessageKind.System);
        _context.Accounts.Save();
        foreach (ClientSession watcher in _watchers.ToList())
        {
            SendPhase(watcher);
            SendBoats(watcher);
            SendFunds(watcher);
            SendPositions(watcher);
            SendRankings(watcher);
        }
        Log.Info("BoatRace", $"race {Race}: {won.Name} (sea-route {Winner + 1}) wins, odds {won.Odds}, {LastWinners.Count} winning supporters");
    }

    // ---------------------------------------------------------------- feeds (object 0 text tables)

    private static string Row(int table, params object[] cells) => ClientSession.TextRow(table, cells);

    private static string Number(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>"scShipMatchInfo &lt;state&gt; &lt;seconds&gt;" [RE: 0 closed, 1 support (countdown), 2 race page]; the client clears the boats on it.</summary>
    private void SendPhase(ClientSession session)
        => session.SendScript($"scShipMatchInfo {(State == Phase.Betting ? 1 : 2)} {SecondsLeft}", "(boat race phase)");

    public void SendAll(ClientSession session)
    {
        SendPhase(session);
        SendBoats(session);
        SendFunds(session);
        if (State != Phase.Betting) SendPositions(session);
        if (State == Phase.Result && Winner >= 0) session.SendScript($"scShipMatchArrive {Winner}", "(boat race winner)");
        SendRankings(session);
    }

    /// <summary>
    /// Table 19 [RE]: lane, picture 1-3, Ship, Maneuverability, Oar Power, Return Rate, speed (float; 0 = drawn by table 24 only).
    /// The 0.70 window empties its boat grid on every scShipMatchInfo (original client, AUDIT 72), so every phase change resends it.
    /// </summary>
    private void SendBoats(ClientSession session)
    {
        session.SendScript("ct 19", "(boats cleared)");
        foreach (Boat boat in Boats)
            session.SendScript(Row(19, boat.Lane, boat.Picture, boat.Name, boat.Maneuverability, boat.OarPower, Number(boat.Odds), 0), "(boat)");
    }

    /// <summary>Table 20 = Total Funds per lane, table 21 = the player's own funds per lane (the window sums table 21 against its 1000 cap) [RE].</summary>
    private void SendFunds(ClientSession session)
    {
        session.SendScript("ct 20", "(total funds cleared)");
        session.SendScript("ct 21", "(own funds cleared)");
        for (int lane = 0; lane < Lanes; lane++)
        {
            session.SendScript(Row(20, lane, Bets.Where(b => b.Lane == lane).Sum(b => b.Points)), "(total funds)");
            int own = Bets.Where(b => b.Lane == lane && b.Player.Equals(session.Name, StringComparison.OrdinalIgnoreCase)).Sum(b => b.Points);
            if (own > 0) session.SendScript(Row(21, lane, own), "(own funds)");
        }
    }

    /// <summary>Table 24 [RE]: lane, place, position 0-300 (-1 = arrived), speed (float).</summary>
    private void SendPositions(ClientSession session)
    {
        session.SendScript("ct 24", "(boat positions cleared)");
        foreach (Boat boat in Boats)
            session.SendScript(Row(24, boat.Lane, boat.Place, boat.Place > 0 ? -1 : (int)boat.Position, "0.0"), "(boat position)");
    }

    /// <summary>Tables 22 ("Rank for each round": the last race's winners) and 23 ("Total rank": silver won in all) [RE: 2 columns].</summary>
    private void SendRankings(ClientSession session)
    {
        session.SendScript("ct 22", "(round rank cleared)");
        foreach ((string name, long silver) in LastWinners.Take(10)) session.SendScript(Row(22, name, silver), "(round rank)");
        session.SendScript("ct 23", "(total rank cleared)");
        foreach (var record in _context.Accounts.AllCharacters().Where(c => c.BoatRaceWinnings > 0).OrderByDescending(c => c.BoatRaceWinnings).Take(10))
            session.SendScript(Row(23, record.Name, record.BoatRaceWinnings), "(total rank)");
    }

    /// <summary>Text summary (beta clients, bots).</summary>
    public string Status(ClientSession session)
    {
        string boats = string.Join(", ", Boats.Select(b => $"{b.Lane}) {b.Name} x{Number(b.Odds)}"));
        return State switch
        {
            Phase.Betting => $"Boat race {Race}: support a boat in the next {SecondsLeft} s (csGuessWinShip <sea-route 0-7> <points, {PointStep}s; {SilverPerPoint:N0} silver a point>): {boats}.",
            Phase.Racing => $"Boat race {Race} is on: " + string.Join(", ", Boats.OrderByDescending(b => b.Position).Select(b => $"{b.Name} {(int)b.Position}/{Course}")),
            _ => $"Boat race {Race}: {Boats[Winner].Name} won. The next race opens in {SecondsLeft} s.",
        };
    }
}
