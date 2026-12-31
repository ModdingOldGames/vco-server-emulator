using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>An entrant of an arena cup: a player (solo cups) or a team under its leader (team cups).</summary>
public sealed class CupEntrant
{
    /// <summary>The name shown in the bracket: the player, or the team (named team or "&lt;leader&gt;'s party").</summary>
    public string Label { get; set; } = "";
    public string Leader { get; set; } = "";
    public int Seed { get; set; }
    public long EnteredAt { get; set; }
}

/// <summary>One bracket unit (dlgConfrontQuery "scMatchLayUnit"): a pairing; unit 1 is the final, units 2-3 the semi-finals...</summary>
public sealed class CupUnit
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public int ScoreA { get; set; }
    public int ScoreB { get; set; }
    /// <summary>0 open, 1 A won, 2 B won, 3 nobody (two byes).</summary>
    public int Winner { get; set; }
    public bool Walkover { get; set; }
    public int MatchId { get; set; }
    /// <summary>Unix seconds since both sides were known and the pairing waits for its fighters.</summary>
    public long ReadySince { get; set; }
}

/// <summary>
/// An arena cup: a single-elimination tournament of one arena type (0 solo land, 1 solo sea, 2 team land, 3 team sea),
/// 2-16 entrants seeded by arena points (then sign-up order), byes for the top seeds, rounds advancing the winners, a champion
/// [server]. The bracket is the heap of the 0.70 dlgConfrontQuery window [RE]: unit u (1-15) holds slots btnGroup(2u-1) and
/// btnGroup(2u); its winner moves to unit u/2 (even u: first slot); first round = units Size/2..Size-1.
/// </summary>
public sealed class ArenaCup
{
    public const string Signup = "signup";
    public const string Running = "running";
    public const string Done = "done";

    public int Id { get; set; }
    public int Type { get; set; }
    public string State { get; set; } = Signup;
    public long OpenedAt { get; set; }
    public long StartsAt { get; set; }
    public int Size { get; set; }
    public List<CupEntrant> Entrants { get; set; } = [];
    /// <summary>Index = unit number (0 unused).</summary>
    public List<CupUnit> Units { get; set; } = [];
    public string Champion { get; set; } = "";
    public string RunnerUp { get; set; } = "";
    public string Third { get; set; } = "";
    public string Fourth { get; set; } = "";

    public bool Team => Type >= 2;
    public bool Sea => Type % 2 == 1;

    public CupEntrant? Entrant(string label) => Entrants.FirstOrDefault(e => e.Label.Equals(label, StringComparison.OrdinalIgnoreCase));

    public string WinnerOf(int unit) => Units[unit].Winner switch { 1 => Units[unit].A, 2 => Units[unit].B, _ => "" };

    public string LoserOf(int unit) => Units[unit].Winner switch { 1 => Units[unit].B, 2 => Units[unit].A, _ => "" };

    /// <summary>Standard seeding order of a bracket of size n (1 meets n, 2 meets n-1, seeds 1 and 2 only meet in the final).</summary>
    public static List<int> SeedOrder(int size)
    {
        var order = new List<int> { 1 };
        for (int n = 2; n <= size; n *= 2)
            order = order.SelectMany(s => new[] { s, n + 1 - s }).ToList();
        return order;
    }
}

public sealed partial class ArenaDirectory
{
    /// <summary>Cup rules [server]: sign-up window, bracket size, forfeit wait, prizes.</summary>
    public const int CupMaxEntrants = 16;
    public static int CupSignupSeconds { get; set; } = 600;

    /// <summary>
    /// Start of the next Honor Arena cup (unix seconds): land Thursday 19:00, sea Sunday 14:00, server local time (research
    /// secE #2 [high]); team cups keep the [server] sign-up window CupSignupSeconds.
    /// </summary>
    public long NextHonorCup(bool sea, DateTime? from = null)
    {
        HonorArenaRule honor = _context.Data.Research070.Arenas.Honor;
        int day = sea ? honor.SeaDay : honor.LandDay, hour = sea ? honor.SeaHour : honor.LandHour;
        if (day is < 0 or > 6 || hour is < 0 or > 23) return Now + CupSignupSeconds;
        DateTime now = from ?? GameClock.Now;
        DateTime next = now.Date.AddDays(((day - (int)now.DayOfWeek) + 7) % 7).AddHours(hour);
        if (next <= now) next = next.AddDays(7);
        return new DateTimeOffset(next).ToUnixTimeSeconds();
    }
    public static int CupForfeitSeconds { get; set; } = 120;
    public const int CupChampionPoints = 50, CupRunnerUpPoints = 25, CupSemiPoints = 10;
    public const int CupChampionSilver = 100_000, CupRunnerUpSilver = 50_000;

    private Systems070Directory Store => Systems070Directory.Of(_context);

    public static string TypeName(int type) => (type >= 2 ? "team " : "") + (type % 2 == 1 ? "sea" : "land");

    public ArenaCup? OpenCup(int type) => Store.Cups.LastOrDefault(c => c.Type == type && c.State != ArenaCup.Done);

    public ArenaCup? LatestCup(int type) => Store.Cups.LastOrDefault(c => c.Type == type);

    /// <summary>The newest cup of the type that was drawn (Size &gt; 0): a later sign-up must not hide the last bracket (AUDIT 72).</summary>
    public ArenaCup? LatestPlayedCup(int type) => Store.Cups.LastOrDefault(c => c.Type == type && c.Size > 0);

    public ArenaCup? Cup(int id) => Store.Cups.FirstOrDefault(c => c.Id == id);

    private static long Now => GameClock.UnixSeconds;

    /// <summary>The label a team leader enters under: the team a guild leader named him to lead, else "&lt;name&gt;'s party".</summary>
    public string TeamLabel(ClientSession leader)
        => Store.TeamLedBy(leader.Name) is { } led ? led.Team : $"{leader.Name}'s party";

    /// <summary>A named team leader (or the party leader) may enter his party (2-5) in team matches and cups.</summary>
    private string? TeamRefusal(ClientSession session, out Team? team)
    {
        team = session.Team;
        bool named = Store.TeamLedBy(session.Name) != null;
        if (team == null || (team.Leader != session && !named)) return "Only a party leader or a named team leader can enter the party.";
        if (team.Members.Count < TeamMin) return $"A team needs a party of at least {TeamMin}.";
        // Glory Arena modes are 1v1, 2v2 and 5v5 (research secE #1 [high]).
        List<int> sizes = _context.Data.Research070.Arenas.Glory.TeamSizes.Where(n => n >= TeamMin).ToList();
        if (sizes.Count > 0 && !sizes.Contains(team.Members.Count)) return $"Team matches are fought {string.Join(" or ", sizes.Select(n => $"{n} against {n}"))}: your party has {team.Members.Count}.";
        return null;
    }

    /// <summary>"Arena cup land|sea" / "Arena cup team land|sea": signs a player (or his team) up for the open cup of that type.</summary>
    public string SignUp(ClientSession session, int type, long agreed = 0)
    {
        if (!Available(type % 2 == 1)) return "There is no arena in this world.";
        string label = session.Name;
        if (type >= 2)
        {
            // a player without a party gets a bot team mate of their level, then enters as a team of two (ArenaDirectory.Bots.cs)
            if (session.Team == null && FillMates(session, TeamMin, leader =>
                {
                    string entered = SignUp(leader, type);
                    if (entered.Length > 0) leader.SystemMessage(entered, SystemMessageKind.System);
                }, out string looking, type % 2 == 1)) return looking;
            if (TeamRefusal(session, out _) is { } refusal) return refusal;
            label = TeamLabel(session);
        }
        ArenaCup? cup = OpenCup(type);
        if (cup is { State: ArenaCup.Running }) return $"The {TypeName(type)} arena cup is under way; sign up for the next one when it is over.";
        HonorArenaRule honor = _context.Data.Research070.Arenas.Honor;
        if (cup != null && cup.Entrants.Any(e => e.Leader.Equals(session.Name, StringComparison.OrdinalIgnoreCase) || e.Label.Equals(label, StringComparison.OrdinalIgnoreCase)))
            return $"You are already entered for the {TypeName(type)} arena cup.";
        if (type < 2)
        {
            // The solo cups are Seville's Honor Arena: profession level 100 and 5,000,000 silver (research secE #2 [high]).
            if (session.ProfessionLevel < honor.MinLevel) return $"The Honor Arena admits captains of level {honor.MinLevel} and above.";
            if (session.Money < honor.Fee) return $"Signing up for the Honor Arena costs {honor.Fee:N0} silver coins.";
            if (honor.Fee > agreed)
            {
                long fee = honor.Fee;
                return session.AskToPay($"Signing up for the Honor Arena costs {fee:N0} silver coins. Do you pay?", () => SignUp(session, type, fee));
            }
            session.SetMoney(session.Money - honor.Fee);
        }
        cup ??= Store.NewCup(type, type < 2 ? NextHonorCup(type == 1) : NextGloryCup());
        cup.Entrants.Add(new CupEntrant { Label = label, Leader = session.Name, EnteredAt = Now });
        Store.Save();
        string reply = $"{label} is entered for the {TypeName(type)} arena cup ({cup.Entrants.Count} entrants; it starts in {Math.Max(0, cup.StartsAt - Now) / 60 + 1} minute(s) or with {CupMaxEntrants}).";
        if (cup.Entrants.Count >= CupMaxEntrants) StartCup(cup);
        return reply;
    }

    public string Withdraw(ClientSession session, int type)
    {
        ArenaCup? cup = OpenCup(type);
        if (cup is not { State: ArenaCup.Signup }) return "You can only withdraw before the cup starts.";
        int removed = cup.Entrants.RemoveAll(e => e.Leader.Equals(session.Name, StringComparison.OrdinalIgnoreCase));
        Store.Save();
        // The Honor Arena fee comes back to who withdraws before the cup starts [server].
        if (removed > 0 && type < 2) session.SetMoney(session.Money + _context.Data.Research070.Arenas.Honor.Fee);
        return removed > 0 ? "You withdraw from the arena cup." : "You are not entered for that cup.";
    }

    /// <summary>
    /// Starts a cup: players still waiting in the queue of its type join the entrants, entrants are seeded (arena points, then
    /// sign-up order), the bracket is the next power of two (2-16) and the top seeds get byes [server].
    /// </summary>
    public string StartCup(ArenaCup cup)
    {
        if (cup.State != ArenaCup.Signup) return "That cup has started already.";
        // The queue of the same type feeds the cup (they were waiting for a fight anyway).
        if (cup.Type < 2)
            foreach (ClientSession waiting in _queues[cup.Sea].Where(s => s.InWorld).ToList())
            {
                if (cup.Entrants.Count >= CupMaxEntrants) break;
                if (cup.Entrant(waiting.Name) != null) continue;
                cup.Entrants.Add(new CupEntrant { Label = waiting.Name, Leader = waiting.Name, EnteredAt = Now });
                _queues[cup.Sea].Remove(waiting);
            }
        else
            foreach (TeamEntry waiting in _teamQueues[cup.Sea].Where(t => t.Party.Members.Count > 0).ToList())
            {
                if (cup.Entrants.Count >= CupMaxEntrants) break;
                if (cup.Entrant(waiting.Label) != null) continue;
                cup.Entrants.Add(new CupEntrant { Label = waiting.Label, Leader = waiting.Leader.Name, EnteredAt = Now });
                _teamQueues[cup.Sea].Remove(waiting);
            }
        if (cup.Entrants.Count < 2)
        {
            cup.StartsAt = Now + CupSignupSeconds;
            Store.Save();
            return "An arena cup needs at least two entrants.";
        }
        if (cup.Entrants.Count > CupMaxEntrants) cup.Entrants.RemoveRange(CupMaxEntrants, cup.Entrants.Count - CupMaxEntrants);
        int Points(CupEntrant e) => MailDirectory.Find(_context, e.Leader)?.ArenaPoints ?? 0;
        List<CupEntrant> seeded = cup.Entrants.OrderByDescending(Points).ThenBy(e => e.EnteredAt).ToList();
        for (int i = 0; i < seeded.Count; i++) seeded[i].Seed = i + 1;
        int size = 2;
        while (size < seeded.Count) size *= 2;
        cup.Size = size;
        cup.Units = Enumerable.Range(0, size).Select(_ => new CupUnit()).ToList();
        List<int> order = ArenaCup.SeedOrder(size);
        for (int slot = 0; slot < size; slot++)
        {
            int seed = order[slot];
            string label = seed <= seeded.Count ? seeded[seed - 1].Label : "";
            CupUnit unit = cup.Units[size / 2 + slot / 2];
            if (slot % 2 == 0) unit.A = label;
            else unit.B = label;
        }
        cup.State = ArenaCup.Running;
        AdvanceByes(cup);
        Store.Save();
        Announce($"The {TypeName(cup.Type)} arena cup begins: {seeded.Count} entrants, {string.Join(", ", seeded.Select(e => $"{e.Seed}. {e.Label}"))}.");
        Log.Info("Arena", $"cup {cup.Id} ({TypeName(cup.Type)}) starts with {seeded.Count} entrants, bracket {size}");
        RunCup(cup);
        return "";
    }

    /// <summary>A unit with one side empty (bye) or two empty sides is decided at once.</summary>
    private void AdvanceByes(ArenaCup cup)
    {
        for (int u = cup.Size - 1; u >= 1; u--)
        {
            CupUnit unit = cup.Units[u];
            if (unit.Winner != 0 || !Decidable(cup, u)) continue;
            if (unit.A.Length > 0 && unit.B.Length > 0) continue;
            unit.Winner = unit.A.Length > 0 ? 1 : unit.B.Length > 0 ? 2 : 3;
            unit.Walkover = true;
            Promote(cup, u);
        }
    }

    /// <summary>Both sides of a unit are known (its child units are decided, or it is a first-round unit).</summary>
    private static bool Decidable(ArenaCup cup, int u)
        => u >= cup.Size / 2 || (cup.Units[2 * u].Winner != 0 && cup.Units[2 * u + 1].Winner != 0);

    private void Promote(ArenaCup cup, int u)
    {
        if (u == 1)
        {
            FinishCup(cup);
            return;
        }
        CupUnit parent = cup.Units[u / 2];
        if (u % 2 == 0) parent.A = cup.WinnerOf(u);
        else parent.B = cup.WinnerOf(u);
    }

    /// <summary>Starts every pairing whose fighters are ready; a side not ready after CupForfeitSeconds loses by walkover [server].</summary>
    private void RunCup(ArenaCup cup)
    {
        if (cup.State != ArenaCup.Running) return;
        bool changed = false;
        for (int u = cup.Size - 1; u >= 1 && cup.State == ArenaCup.Running; u--)
        {
            CupUnit unit = cup.Units[u];
            if (unit.Winner != 0 || unit.A.Length == 0 || unit.B.Length == 0 || !Decidable(cup, u)) continue;
            if (_matches.Any(m => m.Cup == cup.Id && m.Unit == u && !m.Over)) continue;
            if (unit.ReadySince == 0)
            {
                unit.ReadySince = Now;
                changed = true;
            }
            List<ClientSession>? a = Fighters(cup, unit.A), b = Fighters(cup, unit.B);
            if (a != null && b != null)
            {
                ArenaMatch match = Start(a, b, cup.Sea, cup.Team ? unit.A : "", cup.Team ? unit.B : "");
                match.Cup = cup.Id;
                match.Unit = u;
                foreach (ClientSession fighter in match.Fighters)
                    fighter.SystemMessage($"Arena cup, {RoundName(cup, u)}: {unit.A} against {unit.B}.", SystemMessageKind.System);
                continue;
            }
            if (Now - unit.ReadySince < CupForfeitSeconds) continue;
            // Walkover: the side that is ready goes through; neither ready: the better seed [server].
            unit.Winner = a != null ? 1 : b != null ? 2 : (cup.Entrant(unit.A)?.Seed ?? 99) <= (cup.Entrant(unit.B)?.Seed ?? 99) ? 1 : 2;
            unit.Walkover = true;
            Announce($"Arena cup: {cup.WinnerOf(u)} goes through, {cup.LoserOf(u)} did not come to the {RoundName(cup, u)}.");
            Promote(cup, u);
            changed = true;
        }
        if (changed) Store.Save();
    }

    public static string RoundName(ArenaCup cup, int unit)
        => unit == 1 ? "final" : unit <= 3 ? "semi-final" : unit <= 7 ? "quarter-final" : "first round";

    /// <summary>The fighters of an entrant who can fight now: online, in the open world, not fighting; a team = the leader's party (2-5).</summary>
    private List<ClientSession>? Fighters(ArenaCup cup, string label)
    {
        CupEntrant? entrant = cup.Entrant(label);
        if (entrant == null) return null;
        ClientSession? leader = _context.World.FindPlayer(entrant.Leader);
        bool Ready(ClientSession s) => s.InWorld && s.Copy == 0 && !s.Imprisoned && MatchOf(s) == null;
        if (leader == null || !Ready(leader)) return null;
        if (!cup.Team) return [leader];
        Team? team = leader.Team;
        if (team == null) return null;
        List<ClientSession> members = team.Members.Where(Ready).ToList();
        return members.Count >= TeamMin ? members : null;
    }

    /// <summary>A cup match ended: the score is the knock-outs; a draw goes to the side with more knock-outs, then the better seed [server].</summary>
    private void ReportCupMatch(ArenaMatch match, int winner, int knockOutsA, int knockOutsB, int resultId)
    {
        if (Cup(match.Cup) is not { State: ArenaCup.Running } cup || match.Unit < 1 || match.Unit >= cup.Units.Count) return;
        CupUnit unit = cup.Units[match.Unit];
        if (unit.Winner != 0) return;
        unit.ScoreA = knockOutsA;
        unit.ScoreB = knockOutsB;
        unit.MatchId = resultId;
        unit.Winner = winner != 0 ? winner
            : knockOutsA != knockOutsB ? (knockOutsA > knockOutsB ? 1 : 2)
            : (cup.Entrant(unit.A)?.Seed ?? 99) <= (cup.Entrant(unit.B)?.Seed ?? 99) ? 1 : 2;
        if (match.Unit > 1) Announce($"Arena cup {RoundName(cup, match.Unit)}: {cup.WinnerOf(match.Unit)} beats {cup.LoserOf(match.Unit)}.");
        Promote(cup, match.Unit);
        Store.Save();
        RunCup(cup);
    }

    /// <summary>The final is decided: champion, runner-up, third (lost to the champion) and fourth; prizes [server].</summary>
    private void FinishCup(ArenaCup cup)
    {
        cup.State = ArenaCup.Done;
        cup.Champion = cup.WinnerOf(1);
        cup.RunnerUp = cup.LoserOf(1);
        if (cup.Size >= 4)
        {
            string champion = cup.Champion;
            int championSemi = cup.Units[2].Winner != 0 && cup.WinnerOf(2) == champion ? 2 : 3;
            cup.Third = cup.LoserOf(championSemi);
            cup.Fourth = cup.LoserOf(championSemi == 2 ? 3 : 2);
            if (cup.Third.Length == 0) (cup.Third, cup.Fourth) = (cup.Fourth, "");
        }
        Reward(cup, cup.Champion, CupChampionPoints, CupChampionSilver);
        Reward(cup, cup.RunnerUp, CupRunnerUpPoints, CupRunnerUpSilver);
        Reward(cup, cup.Third, CupSemiPoints, 0);
        Reward(cup, cup.Fourth, CupSemiPoints, 0);
        Store.Save();
        Announce(CupWonText(cup.Champion, TypeName(cup.Type), cup.RunnerUp));
        Log.Info("Arena", $"cup {cup.Id} champion {cup.Champion}");
    }

    private void Reward(ArenaCup cup, string label, int points, int silver)
    {
        if (label.Length == 0 || cup.Entrant(label) is not { } entrant) return;
        IEnumerable<string> names = [entrant.Leader];
        if (cup.Team && _context.World.FindPlayer(entrant.Leader)?.Team is { } team) names = team.Members.Select(m => m.Name);
        foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ClientSession? online = _context.World.FindPlayer(name);
            CharacterRecord? record = online?.Character ?? _context.Accounts.FindCharacter(name);
            if (record == null) continue;
            record.ArenaPoints += points;
            if (silver > 0)
            {
                if (online != null) online.SetMoney(online.Money + silver);
                else record.Bank = (int)Math.Min(int.MaxValue, (long)record.Bank + silver);
            }
            online?.SystemMessage(silver > 0 ? $"Arena cup prize: {points} arena points and {silver:N0} silver coins." : $"Arena cup prize: {points} arena points.", SystemMessageKind.System);
            online?.Save();
        }
        _context.Accounts.Save();
    }

    private void TickCups()
    {
        foreach (ArenaCup cup in Store.Cups.Where(c => c.State != ArenaCup.Done).ToList())
        {
            // a cup waits for the bots being made for it (ArenaDirectory.Bots.cs FillCups, at most BotFillTimeoutSeconds)
            if (cup.State == ArenaCup.Signup && (Now >= cup.StartsAt || cup.Entrants.Count >= CupMaxEntrants) && !CupFillPending(cup)) StartCup(cup);
            else if (cup.State == ArenaCup.Running) RunCup(cup);
        }
    }

    private void Announce(string text)
    {
        foreach (ClientSession session in _context.World.Sessions.Where(s => s.InWorld).ToList())
            session.SystemMessage(text, SystemMessageKind.System);
    }

    /// <summary>The announcement of a cup's champion.</summary>
    public static string CupWonText(string champion, string type, string runnerUp)
        => runnerUp.Length > 0 ? $"{champion} wins the {type} arena cup, {runnerUp} is runner-up!" : $"{champion} wins the {type} arena cup!";

    /// <summary>Text summary of a cup (status command).</summary>
    public string CupStatus(int type)
    {
        ArenaCup? cup = OpenCup(type) ?? LatestCup(type);
        if (cup == null) return $"No {TypeName(type)} arena cup yet: sign up with \"Arena cup {(type >= 2 ? "team " : "")}{(type % 2 == 1 ? "sea" : "land")}\".";
        return cup.State switch
        {
            ArenaCup.Signup => $"{TypeName(type)} arena cup {cup.Id}: {cup.Entrants.Count} entrants ({string.Join(", ", cup.Entrants.Select(e => e.Label))}), starts in {Math.Max(0, cup.StartsAt - Now)} s.",
            ArenaCup.Running => $"{TypeName(type)} arena cup {cup.Id} is under way: " + string.Join(", ", Enumerable.Range(1, cup.Size - 1).Where(u => cup.Units[u].A.Length > 0 && cup.Units[u].B.Length > 0 && cup.Units[u].Winner == 0).GroupBy(u => RoundName(cup, u)).Select(g => g.Key + " " + string.Join(", ", g.Select(u => $"{cup.Units[u].A} - {cup.Units[u].B}")))),
            _ => $"{TypeName(type)} arena cup {cup.Id}: champion {cup.Champion}, runner-up {cup.RunnerUp}" + (cup.Third.Length > 0 ? $", third {cup.Third}, fourth {cup.Fourth}." : "."),
        };
    }
}
