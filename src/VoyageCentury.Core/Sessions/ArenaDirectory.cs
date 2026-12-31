using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The 0.70 arenas: Land Battle Arena 1602401 and Sea Battle Arena 1602400 (scene INIs; names CJ602400/CJ602401). A
/// penalty-free 1-v-1 PvP match per pair of queued players in its own copy of the arena scene (Baidu baike "Voyage Century":
/// "the Arena serves as a penalty-free PvP area" with daily matches and rewards [fan, medium]); queue, time limit, points and
/// purse are server rules [server]. docs/instances-colonies-arenas.md.
/// </summary>
public sealed partial class ArenaDirectory
{
    public const int LandArena = 1602401;
    public const int SeaArena = 1602400;

    /// <summary>At sea the two sides start this far apart, bow to bow, and the ships of a side lie abreast with this much between
    /// their middles [server]. Before, it was 12 and 2 as on land, and the hulls (up to 90 long, 30 broad) lay in each other.</summary>
    public const float SeaStartApart = 140f, SeaStartAbreast = 35f;

    /// <summary>Where a ship starts: <paramref name="side"/> -1 or 1, <paramref name="index"/> of <paramref name="count"/> ships of
    /// that side, evenly about the middle, so that neither side has the better place.</summary>
    public static (float X, float Z) SeaStart(float middleX, float middleZ, int side, int index, int count)
        => (middleX + side * SeaStartApart / 2f, middleZ + (index - (count - 1) / 2f) * SeaStartAbreast);
    /// <summary>Length of a round (5 minutes [server]); tests shorten it.</summary>
    public static int MatchSeconds { get; set; } = 300;
    public const int WinPoints = 10;
    /// <summary>A defeat costs and gives nothing (Glory Arena: "losing deducts 0 points", research secE #1 [high]; was 1 [server]).</summary>
    public const int LosePoints = 0;
    public const int WinSilver = 10000;

    /// <summary>Preparation at the start of each round: nobody can hurt anybody (Honor Arena: 60 s invisible preparation,
    /// research secE #2 [high]). Tests set it to 0.</summary>
    public static int PrepSeconds { get; set; } = DefaultPrepSeconds;

    /// <summary>The game's preparation time and rounds; the guide tables print these, not the values a test fixture set.</summary>
    public const int DefaultPrepSeconds = 60, DefaultSoloRounds = 3;

    /// <summary>Rounds of a solo match: best of three (Honor Arena, research secE #2 [high]); the first to two round wins takes it.</summary>
    public static int SoloRounds { get; set; } = DefaultSoloRounds;

    private static readonly ConditionalWeakTable<ServerContext, ArenaDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly Dictionary<bool, List<ClientSession>> _queues = new() { [false] = [], [true] = [] };
    private readonly List<ArenaMatch> _matches = [];

    private ArenaDirectory(ServerContext context) => _context = context;

    public static ArenaDirectory Of(ServerContext context) => Directories.GetValue(context, key => new ArenaDirectory(key));

    /// <summary>A match: two sides (one player each, or two parties for team matches).</summary>
    public sealed class ArenaMatch
    {
        public InstanceCopy Copy { get; init; } = null!;
        public bool Sea { get; init; }
        public List<ClientSession> FirstSide { get; init; } = [];
        public List<ClientSession> SecondSide { get; init; } = [];
        public ClientSession First => FirstSide[0];
        public ClientSession Second => SecondSide[0];
        /// <summary>Fighters knocked out of a team match (sent home; their side fights on).</summary>
        public HashSet<ClientSession> Out { get; } = [];
        public long EndsAt { get; set; }
        /// <summary>No blows count before this (GameClock.TickCount64): the round's preparation.</summary>
        public long FightFrom { get; set; }
        /// <summary>Seconds of the preparation last called out (CountDown); 0 = the fight has begun.</summary>
        public int Called { get; set; }
        public bool Over { get; set; }
        /// <summary>Damage each side has dealt the other in the round (time-out: the higher total wins the round).</summary>
        public long DamageA { get; set; }
        public long DamageB { get; set; }
        /// <summary>Round wins of a solo best-of-three and the round being fought (1-based).</summary>
        public int RoundsA { get; set; }
        public int RoundsB { get; set; }
        public int Round { get; set; } = 1;
        public bool Team => FirstSide.Count > 1 || SecondSide.Count > 1 || LabelA.Length > 0;
        /// <summary>Arena cup and bracket unit of a cup match (0 = a queue match).</summary>
        public int Cup { get; set; }
        public int Unit { get; set; }
        /// <summary>Team labels (named team or "&lt;leader&gt;'s party"); empty for solo matches.</summary>
        public string LabelA { get; init; } = "";
        public string LabelB { get; init; } = "";

        public IEnumerable<ClientSession> Fighters => FirstSide.Concat(SecondSide);

        public List<ClientSession>? SideOf(ClientSession session) => FirstSide.Contains(session) ? FirstSide : SecondSide.Contains(session) ? SecondSide : null;

        public List<ClientSession>? OtherSide(ClientSession session) => FirstSide.Contains(session) ? SecondSide : SecondSide.Contains(session) ? FirstSide : null;

        public bool Standing(ClientSession session) => !Out.Contains(session) && session.InWorld && session.Copy == Copy.Id;

        public ClientSession? Opponent(ClientSession session) => OtherSide(session)?.FirstOrDefault(Standing) ?? OtherSide(session)?.FirstOrDefault();
    }

    /// <summary>Team matches: 2 to 5 members a side, the same number on both sides [server].</summary>
    public const int TeamMin = 2;

    /// <summary>Arena points per member of the winning / losing side of a team match [server].</summary>
    public const int TeamWinPoints = 15;

    /// <summary>A party waiting in the team queue, entered by its leader (a named team leader or the party leader) under a label.</summary>
    public sealed class TeamEntry
    {
        public Team Party { get; init; } = null!;
        public ClientSession Leader { get; init; } = null!;
        public string Label { get; init; } = "";
        /// <summary>Entered by a team leader a guild leader named (dlgAppointCaptain).</summary>
        public bool Named { get; init; }
    }

    private readonly Dictionary<bool, List<TeamEntry>> _teamQueues = new() { [false] = [], [true] = [] };

    public IReadOnlyList<ArenaMatch> Matches => _matches;

    /// <summary>Players waiting in a queue of the 0.70 arena type (0/1 solo land/sea, 2/3 team land/sea).</summary>
    public IEnumerable<ClientSession> Queued(int type)
        => type < 2 ? _queues[type == 1].Where(s => s.InWorld).ToList() : _teamQueues[type == 3].SelectMany(t => t.Party.Members).Where(s => s.InWorld).ToList();

    public bool Available(bool sea) => _context.Data.Scenes.Exists(sea ? SeaArena : LandArena);

    public ArenaMatch? MatchOf(ClientSession session) => _matches.FirstOrDefault(m => !m.Over && m.SideOf(session) != null);

    /// <summary>True when the two face each other in a running match (PvP allowed without the PK switch or notoriety).</summary>
    public bool Opponents(ClientSession a, ClientSession b)
        => RomanOpponents(a, b) || MatchOf(a) is { } match && match.OtherSide(a)!.Contains(b) && match.Standing(a) && match.Standing(b) && GameClock.TickCount64 >= match.FightFrom;

    /// <summary>True from "Fight!" to the end of the round, while the fighter stands (the battle music).</summary>
    public bool RoundOn(ClientSession session)
        => MatchOf(session) is { } match && match.Standing(session) && GameClock.TickCount64 >= match.FightFrom;

    /// <summary>Seconds of the preparation left before these two may strike each other (0: they may, or are no opponents).</summary>
    public int PrepLeft(ClientSession a, ClientSession b)
        => MatchOf(a) is { } match && match.OtherSide(a)!.Contains(b) && match.Standing(a) && match.Standing(b)
            ? (int)Math.Max(0, (match.FightFrom - GameClock.TickCount64 + 999) / 1000) : 0;

    /// <summary>Calls out the end of the preparation: at 30 and 10 seconds, the last five one by one, then the start (ARENA-01: a
    /// player who struck during the preparation was only told that he could not).</summary>
    private static void CountDown(ArenaMatch match, long now)
    {
        int left = (int)Math.Max(0, (match.FightFrom - now + 999) / 1000);
        if (left == match.Called) return;
        bool call = left is 30 or 10 or <= 5;
        if (left > 0 && !call) return;
        match.Called = left;
        foreach (ClientSession fighter in match.Fighters.Where(match.Standing))
        {
            fighter.SystemMessage(left > 0 ? $"The fight begins in {left} s." : "Fight!", SystemMessageKind.Prompt);
            if (left == 0)
            {
                fighter.RefreshSelectionFunctions();
                fighter.LoadOffHand(); // an off-hand pistol starts loaded for everybody
            }
        }
    }

    /// <summary>Counts damage between opponents (the time-out tiebreak: highest total damage, research secE #2 [high]).</summary>
    public void Damage(ClientSession attacker, ClientSession victim, int amount)
    {
        if (amount <= 0 || !Opponents(attacker, victim) || MatchOf(attacker) is not { } match) return;
        if (match.FirstSide.Contains(attacker)) match.DamageA += amount;
        else match.DamageB += amount;
    }

    /// <summary>
    /// A team match (0.70 arena team battles): a team leader named by his guild leader (dlgAppointCaptain, csSetMatchLeader)
    /// enters his party (2-5) under the team's name; a party leader who was not named enters as "&lt;name&gt;'s party". The queue
    /// pairs parties of the same size, named teams with named teams first [server]. Knocked-out fighters leave the arena,
    /// the last side standing wins.
    /// </summary>
    public string JoinTeam(ClientSession session, bool sea)
        => JoinTeam(session, sea, 0);

    /// <summary>
    /// "Arena team land|sea [size]": with a size (2 or 5) a player without a party, or a party leader whose party is short of
    /// it, gets bot team mates of their level first (ArenaDirectory.Bots.cs), then the party queues.
    /// </summary>
    public string JoinTeam(ClientSession session, bool sea, int size)
    {
        if (size > 0 && Available(sea) && MatchOf(session) == null && session.Copy == 0 && !session.Imprisoned
            && (session.Team == null || session.Team.Leader == session && session.Team.Members.Count < size))
        {
            List<int> sizes = _context.Data.Research070.Arenas.Glory.TeamSizes.Where(n => n >= TeamMin).ToList();
            if (sizes.Count > 0 && !sizes.Contains(size)) return $"Team matches are fought {string.Join(" or ", sizes.Select(n => $"{n} against {n}"))}.";
            if (FillMates(session, size, leader =>
                {
                    string reply = JoinTeam(leader, sea, 0);
                    if (reply.Length > 0) leader.SystemMessage(reply, SystemMessageKind.System);
                }, out string looking, sea)) return looking;
        }
        if (!Available(sea)) return "There is no arena in this world.";
        if (TeamRefusal(session, out Team? team) is { } refusal) return refusal;
        if (team!.Members.Any(m => MatchOf(m) != null)) return "Someone in your party is already fighting in the arena.";
        if (team.Members.Any(m => !m.InWorld || m.Copy != 0 || m.Imprisoned)) return "Your whole party must be in the open world.";
        foreach (List<TeamEntry> queue in _teamQueues.Values) queue.RemoveAll(t => t.Party == team);
        List<TeamEntry> waiting = _teamQueues[sea];
        waiting.RemoveAll(t => t.Party.Members.Count == 0 || t.Party.Members.Any(m => !m.InWorld));
        var entry = new TeamEntry { Party = team, Leader = session, Label = TeamLabel(session), Named = Store.TeamLedBy(session.Name) != null };
        List<TeamEntry> sameSize = waiting.Where(t => t.Party != team && t.Party.Members.Count == team.Members.Count).ToList();
        TeamEntry? rival = sameSize.FirstOrDefault(t => t.Named == entry.Named) ?? sameSize.FirstOrDefault();
        if (rival == null)
        {
            waiting.Add(entry);
            foreach (ClientSession member in team.Members)
                if (member != session) member.SystemMessage(EnteredText(session.Name, entry.Label, sea), SystemMessageKind.System);
            return $"{entry.Label} ({team.Members.Count}) waits for a rival party of the same size.";
        }
        waiting.Remove(rival);
        Start(rival.Party.Members.ToList(), team.Members.ToList(), sea, rival.Label, entry.Label);
        return "";
    }

    /// <summary>Teams waiting in a team queue (label, leader, size).</summary>
    public IEnumerable<TeamEntry> TeamQueue(bool sea) => _teamQueues[sea].ToList();

    public string Join(ClientSession session, bool sea)
    {
        if (!Available(sea)) return "There is no arena in this world.";
        if (MatchOf(session) != null) return "You are already fighting in the arena.";
        if (session.Copy != 0 || session.Imprisoned) return "You cannot enter the arena from here.";
        if (sea == session.AtSea || !sea)
        {
            // land matches are joined ashore, sea matches by a captain with a ship (any scene)
        }
        foreach (List<ClientSession> queue in _queues.Values) queue.Remove(session);
        List<ClientSession> waiting = _queues[sea];
        waiting.RemoveAll(s => !s.InWorld);
        ClientSession? opponent = waiting.FirstOrDefault(s => s != session);
        if (opponent == null)
        {
            waiting.Add(session);
            return sea ? "You wait for an opponent in the Sea Battle Arena." : "You wait for an opponent in the Land Battle Arena.";
        }
        waiting.Remove(opponent);
        Start(opponent, session, sea);
        return "";
    }

    public string Leave(ClientSession session)
    {
        bool queued = _queues.Values.Any(queue => queue.Remove(session));
        if (session.Team is { } team && team.Leader == session) queued |= _teamQueues.Values.Any(queue => queue.RemoveAll(t => t.Party == team) > 0);
        if (MatchOf(session) is { } match)
        {
            if (match.Team) KnockOutOf(match, session, $"{session.Name} left the arena.");
            else Finish(match, match.Opponent(session), $"{session.Name} left the arena.");
            return "You leave the match.";
        }
        return queued ? "You leave the arena queue." : "You are not waiting for the arena.";
    }

    /// <summary>The Arena Manager's city: where anybody left over in a closed arena copy is put.</summary>
    private int ManagerScene => _context.Data.Npcs.Values.FirstOrDefault(npc => npc.Extra.Any(option => option.Option == ClientSession.ArenaLandOption))?.Scene
        ?? _context.Settings.World.StartScene;

    /// <summary>"Return home" inside an arena gives up the match and leads back to where the fighter went in (ARENA-02: it led to
    /// the start town). False outside an arena.</summary>
    public bool LeaveForWayIn(ClientSession session)
    {
        if (LeaveRoman(session)) return true;
        if (MatchOf(session) is not { } match || !match.Standing(session)) return false;
        Leave(session);
        return true;
    }

    private void Start(ClientSession first, ClientSession second, bool sea) => Start([first], [second], sea);

    private ArenaMatch Start(List<ClientSession> firstSide, List<ClientSession> secondSide, bool sea, string labelA = "", string labelB = "")
    {
        ClientSession first = firstSide[0], second = secondSide[0];
        int scene = sea ? SeaArena : LandArena;
        var definition = new InstanceDefinition { Key = sea ? "arena-sea" : "arena-land", Name = sea ? "Sea Battle Arena" : "Land Battle Arena", Entry = ManagerScene, Floors = [scene] };
        InstanceCopy copy = InstanceDirectory.Of(_context).Open(definition, "arena", managed: true);
        long start = GameClock.TickCount64;
        var match = new ArenaMatch
        {
            Copy = copy, Sea = sea, FirstSide = firstSide, SecondSide = secondSide, FightFrom = start + PrepSeconds * 1000L,
            EndsAt = start + (PrepSeconds + MatchSeconds) * 1000L, LabelA = labelA, LabelB = labelB, Called = PrepSeconds,
        };
        _matches.Add(match);
        var spawn = _context.Data.Scenes.SpawnPoint(scene);
        string title = match.Team ? $"{(labelA.Length > 0 ? labelA : $"{first.Name}'s party")} ({firstSide.Count}) against {(labelB.Length > 0 ? labelB : $"{second.Name}'s party")} ({secondSide.Count})" : $"{first.Name} against {second.Name}";
        int index = 0;
        foreach (ClientSession fighter in match.Fighters.ToList())
        {
            int side = firstSide.Contains(fighter) ? -1 : 1;
            float row = (index++ % 5) * 2f;
            fighter.NoteArenaWayIn();
            InstanceDirectory.Of(_context).Send(fighter, copy);
            fighter.ForceLand = !sea;
            fighter.Travel(scene);
            fighter.ForceLand = false;
            if (sea)
            {
                List<ClientSession> own = side < 0 ? firstSide : secondSide;
                (float x, float z) = SeaStart(spawn.X, spawn.Z, side, own.IndexOf(fighter), own.Count);
                (float nowX, float nowZ) = fighter.Mover?.Now() ?? (x, z);
                fighter.Mover?.Face(nowX - side, nowZ); // bow towards the other side; the teleport keeps the heading
                fighter.TeleportTo(x, z);
                fighter.SystemMessage(StartText(title, match.Team), SystemMessageKind.System);
                continue;
            }
            System.Numerics.Vector3 ground = fighter.OnOpenGround(scene, new System.Numerics.Vector3(spawn.X + side * 6f, spawn.Y, spawn.Z + row));
            fighter.TeleportTo(ground.X, ground.Z);
            fighter.DrawWeapons();
            fighter.SystemMessage(StartText(title, match.Team), SystemMessageKind.System);
        }
        Log.Info("Arena", $"{title} ({definition.Name}, copy {copy.Id})");
        return match;
    }

    /// <summary>A knock-out (land) or a sinking blow (sea) between arena opponents: the attacker wins.</summary>
    public bool KnockOut(ClientSession attacker, ClientSession victim)
    {
        if (RomanKnockOut(attacker, victim)) return true;
        if (!Opponents(attacker, victim)) return false;
        ArenaMatch match = MatchOf(attacker)!;
        if (match.Team) KnockOutOf(match, victim, $"{attacker.Name} knocks {victim.Name} out of the arena!");
        else RoundWon(match, attacker, $"{attacker.Name} defeats {victim.Name}");
        return true;
    }

    // ---- lines put together from several facts: each a whole sentence, since a table cannot translate a piece of one
    // (docs/i18n.md "Templates"; ArenaTextLanguageTests goes over them in every language)

    /// <summary>The line every fighter reads when a match starts.</summary>
    public static string StartText(string title, bool team)
        => (PrepSeconds > 0, team) switch
        {
            (true, false) => $"Arena match: {title}! {PrepSeconds} seconds to prepare, then {MatchSeconds / 60} minutes, best of {SoloRounds} rounds; nobody dies here.",
            (true, true) => $"Arena match: {title}! {PrepSeconds} seconds to prepare, then {MatchSeconds / 60} minutes; nobody dies here.",
            (false, false) => $"Arena match: {title}! {MatchSeconds / 60} minutes, best of {SoloRounds} rounds; nobody dies here.",
            _ => $"Arena match: {title}! {MatchSeconds / 60} minutes; nobody dies here.",
        };

    /// <summary>The end of a solo round that was not the last (<paramref name="next"/>: the round that follows; no winner: even damage).</summary>
    public static string RoundText(string how, int next, string? winner, string score)
        => (PrepSeconds > 0, winner != null) switch
        {
            (true, true) => $"{how}: round {next - 1} goes to {winner} ({score}). Round {next} in {PrepSeconds} seconds!",
            (true, false) => $"{how}: round {next - 1} goes to nobody ({score}). Round {next} in {PrepSeconds} seconds!",
            (false, true) => $"{how}: round {next - 1} goes to {winner} ({score}). Round {next} now!",
            _ => $"{how}: round {next - 1} goes to nobody ({score}). Round {next} now!",
        };

    /// <summary>What the other members read when their leader enters the party in a team queue.</summary>
    public static string EnteredText(string leader, string label, bool sea)
        => sea ? $"{leader} entered your party ({label}) in the Sea Battle Arena team queue." : $"{leader} entered your party ({label}) in the Land Battle Arena team queue.";

    /// <summary>A solo round is decided (knock-out or time-out); the first to a majority of SoloRounds wins the match, else a new round.</summary>
    private void RoundWon(ArenaMatch match, ClientSession? winner, string how)
    {
        if (match.Over) return;
        if (winner != null && match.FirstSide.Contains(winner)) match.RoundsA++;
        else if (winner != null) match.RoundsB++;
        int need = SoloRounds / 2 + 1;
        string score = $"{match.RoundsA}:{match.RoundsB}";
        if (match.RoundsA >= need || match.RoundsB >= need || match.Round >= SoloRounds)
        {
            ClientSession? champion = match.RoundsA > match.RoundsB ? match.First : match.RoundsB > match.RoundsA ? match.Second : null;
            Finish(match, champion, champion == null ? $"{how}: the arena match ends {score}, a draw." : $"{how}: {champion.Name} wins the arena match {Math.Max(match.RoundsA, match.RoundsB)}:{Math.Min(match.RoundsA, match.RoundsB)}!");
            return;
        }
        match.Round++;
        match.DamageA = match.DamageB = 0;
        long now = GameClock.TickCount64;
        match.FightFrom = now + PrepSeconds * 1000L;
        match.EndsAt = match.FightFrom + MatchSeconds * 1000L;
        match.Called = PrepSeconds;
        foreach (ClientSession fighter in match.Fighters.Where(f => f.InWorld && f.Copy == match.Copy.Id))
        {
            fighter.RestoreAfterArena();
            fighter.SystemMessage(RoundText(how, match.Round, winner?.Name, score), SystemMessageKind.System);
        }
    }

    /// <summary>The side that dealt more damage in the round (null when even).</summary>
    private static ClientSession? MoreDamage(ArenaMatch match)
        => match.DamageA > match.DamageB ? match.First : match.DamageB > match.DamageA ? match.Second : null;

    /// <summary>A team fighter is out: healed and sent home; when a side has nobody standing the other side wins.</summary>
    private void KnockOutOf(ArenaMatch match, ClientSession fighter, string text)
    {
        if (match.Over || !match.Out.Add(fighter)) return;
        foreach (ClientSession other in match.Fighters)
            if (other.InWorld && other.Copy == match.Copy.Id) other.SystemMessage(text, SystemMessageKind.System);
        if (fighter.InWorld)
        {
            fighter.RestoreAfterArena();
            if (fighter.Copy == match.Copy.Id)
                fighter.LeaveArena();
        }
        List<ClientSession> side = match.SideOf(fighter)!;
        if (side.All(m => !match.Standing(m)))
        {
            ClientSession winner = match.OtherSide(fighter)!.FirstOrDefault(match.Standing) ?? match.OtherSide(fighter)![0];
            Finish(match, winner, $"{winner.Name}'s party wins the team match!");
        }
    }

    private void Finish(ArenaMatch match, ClientSession? winner, string text)
    {
        if (match.Over) return;
        match.Over = true;
        _matches.Remove(match);
        List<ClientSession>? winners = winner == null ? null : match.SideOf(winner);
        foreach (ClientSession fighter in match.Fighters)
        {
            bool won = winners != null && winners.Contains(fighter);
            if (winner != null)
            {
                fighter.Character.ArenaPoints += won ? (match.Team ? TeamWinPoints : WinPoints) : LosePoints;
                if (won) fighter.Character.ArenaWins++;
                else fighter.Character.ArenaLosses++;
                if (won) fighter.SetMoney(fighter.Money + WinSilver);
            }
            if (!fighter.InWorld) continue;
            fighter.SystemMessage(text + (winner == null ? "" : won ? $" You win {(match.Team ? TeamWinPoints : WinPoints)} arena points and {WinSilver:N0} silver coins." : LosePoints > 0 ? $" You gain {LosePoints} arena point{(LosePoints == 1 ? "" : "s")}." : ""), SystemMessageKind.System);
            if (match.Out.Contains(fighter)) { fighter.Save(); continue; }
            fighter.RestoreAfterArena();
            if (fighter.Copy == match.Copy.Id)
                fighter.LeaveArena();
            fighter.Save();
        }
        // History for the 0.70 arena windows (docs/systems-070.md "Window feeds"): type 0/1 solo land/sea, 2/3 team.
        int side = winner == null ? 0 : match.FirstSide.Contains(winner) ? 1 : 2;
        int knockOutsA = match.Team ? match.SecondSide.Count(match.Out.Contains) : side == 1 ? 1 : 0;
        int knockOutsB = match.Team ? match.FirstSide.Count(match.Out.Contains) : side == 2 ? 1 : 0;
        ArenaResult result = Systems070Directory.Of(_context).RecordMatch((match.Team ? 2 : 0) + (match.Sea ? 1 : 0), match.FirstSide.Select(f => f.Name), match.SecondSide.Select(f => f.Name),
            side, knockOutsA, knockOutsB, match.Cup, match.Unit, match.LabelA, match.LabelB);
        InstanceDirectory.Of(_context).Close(match.Copy, "");
        Log.Info("Arena", text);
        if (match.Cup > 0) ReportCupMatch(match, side, knockOutsA, knockOutsB, result.Id);
    }

    /// <summary>The countdowns, on the quick combat clock: the one-second clock drifts past whole seconds and skipped numbers.</summary>
    public void TickCountDowns()
    {
        long now = GameClock.TickCount64;
        foreach (ArenaMatch match in _matches) CountDown(match, now);
    }

    public void Tick()
    {
        TickCups();
        TickRoman();
        TickBots();
        long now = GameClock.TickCount64;
        foreach (ArenaMatch match in _matches.ToList())
        {
            if (match.Team)
            {
                foreach (ClientSession fighter in match.Fighters.Where(f => !match.Out.Contains(f) && !match.Standing(f)).ToList())
                    KnockOutOf(match, fighter, $"{fighter.Name} left the arena.");
                if (!match.Over && now >= match.EndsAt)
                {
                    // Time-out: the side that dealt more damage wins (research secE #2 [high]); even damage is a draw.
                    ClientSession? ahead = MoreDamage(match);
                    Finish(match, ahead, ahead == null ? "Time is up: the team match is a draw." : $"Time is up: {ahead.Name}'s side dealt more damage ({Math.Max(match.DamageA, match.DamageB)}) and wins the team match!");
                }
                continue;
            }
            if (!match.First.InWorld || match.First.Copy != match.Copy.Id) Finish(match, match.Second, $"{match.First.Name} left the arena; {match.Second.Name} wins.");
            else if (!match.Second.InWorld || match.Second.Copy != match.Copy.Id) Finish(match, match.First, $"{match.Second.Name} left the arena; {match.First.Name} wins.");
            else if (now >= match.EndsAt) RoundWon(match, MoreDamage(match), MoreDamage(match) is { } ahead ? $"Time is up, {ahead.Name} dealt more damage" : "Time is up with even damage");
        }
    }

    /// <summary>The arena ranking (points), best first.</summary>
    public IEnumerable<(string Name, int Points, int Wins, int Losses)> Ranking()
        => _context.Accounts.AllCharacters().Where(c => c.ArenaPoints > 0)
            .OrderByDescending(c => c.ArenaPoints).ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => (c.Name, c.ArenaPoints, c.ArenaWins, c.ArenaLosses));
}
