using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Feeds of the 0.70 arena windows [RE] (docs/systems-070.md "Window feeds (decoded)"): dlgBattleQuery (history, tables
/// 31-34, side lists 35-38, team labels 43), dlgHeroQuery (table 39), dlgConfrontQuery (scOpenMatchLay / scMatchLayUnit),
/// dlgMatchActorQuery (tables 25-28) and dlgAppointCaptain (scOpenMatchLeaderWnd, csSetMatchLeader); and the celebrity
/// lists (dlgCelebrityList: "_Ask*List" + client table Top10List). Types: 0 solo land, 1 solo sea, 2 team land, 3 team sea.
/// All tables key on column 0 and are not per object (object id 0); tokens carry no spaces.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Rows per page of the arena lists [server].</summary>
    public const int ArenaPageRows = 10;

    private readonly Dictionary<string, int> _arenaPages = [];

    private static int ArenaType(string? text) => int.TryParse(text, out int type) && type is >= 0 and <= 3 ? type : 0;

    private IEnumerable<ArenaResult> ArenaResults(int type) => Systems.ArenaHistory.Where(r => r.Type == type);

    private int ArenaPage(string list, int type, int delta)
    {
        string key = list + type;
        int page = Math.Max(0, _arenaPages.GetValueOrDefault(key) + delta);
        _arenaPages[key] = delta == 0 ? 0 : page;
        return _arenaPages[key];
    }

    /// <summary>dlgBattleQuery: "scOpenMatchHistry &lt;type&gt;" and table 31+type rows name, Win, Loss, KO, wins (points).</summary>
    public string ShowArenaHistory(int type, int delta = 0)
    {
        var players = ArenaResults(type).SelectMany(r => r.SideA.Concat(r.SideB)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name =>
            {
                var mine = ArenaResults(type).Where(r => r.SideA.Contains(name, StringComparer.OrdinalIgnoreCase) || r.SideB.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList();
                bool A(ArenaResult r) => r.SideA.Contains(name, StringComparer.OrdinalIgnoreCase);
                int wins = mine.Count(r => r.Winner == (A(r) ? 1 : 2)), losses = mine.Count(r => r.Winner == (A(r) ? 2 : 1));
                int knockOuts = mine.Sum(r => A(r) ? r.KnockOutsA : r.KnockOutsB);
                return (Name: name, Wins: wins, Losses: losses, KnockOuts: knockOuts, Points: MailDirectory.Find(Context, name)?.ArenaPoints ?? 0);
            })
            .OrderByDescending(p => p.Wins).ThenBy(p => p.Losses).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
        int page = Math.Min(ArenaPage("history", type, delta), Math.Max(0, (players.Count - 1) / ArenaPageRows));
        _arenaPages["history" + type] = page;
        SendText($"scOpenMatchHistry {type}", "(arena history)");
        SendText($"ct {31 + type}", "(arena history cleared)");
        foreach (var p in players.Skip(page * ArenaPageRows).Take(ArenaPageRows))
            SendText(TextRow(31 + type, p.Name, p.Wins, p.Losses, p.KnockOuts, p.Points), "(arena history row)");
        return players.Count == 0 ? "Nobody has fought this kind of arena match yet." : "";
    }

    /// <summary>"scQueryMatchPlayerHonor &lt;type&gt; &lt;name&gt;": the player's matches (table 35+type: token, text) and for team types the party (table 43).</summary>
    public string ShowArenaPlayer(int type, string name)
    {
        var matches = ArenaResults(type).Where(r => r.SideA.Concat(r.SideB).Contains(name, StringComparer.OrdinalIgnoreCase)).Reverse().Take(ArenaPageRows * 2).ToList();
        SendText($"ct {35 + type}", "(arena side list cleared)");
        foreach (ArenaResult r in matches)
        {
            bool a = r.SideA.Contains(name, StringComparer.OrdinalIgnoreCase);
            string result = r.Winner == 0 ? "draw" : r.Winner == (a ? 1 : 2) ? "won" : "lost";
            SendText(TextRow(35 + type, r.Token, $"{result} against {string.Join(", ", a ? r.SideB : r.SideA)}"), "(arena side row)");
        }
        if (type >= 2)
        {
            SendText("ct 43", "(arena team cleared)");
            ArenaResult? last = matches.FirstOrDefault();
            List<string> party = last == null ? [] : last.SideA.Contains(name, StringComparer.OrdinalIgnoreCase) ? last.SideA : last.SideB;
            foreach (string member in party.Take(5)) SendText(TextRow(43, member), "(arena team row)");
        }
        return "";
    }

    /// <summary>
    /// dlgConfrontQuery: "scOpenMatchLay &lt;type&gt; 0 &lt;own name&gt;" and the bracket; the server's matches are single fights, so
    /// a match is shown as its final (unit 1) and the result line (unit 0: champion, runner-up). Fields of scMatchLayUnit are
    /// 0x08-separated [RE]; scores are the knock-outs (0-6).
    /// </summary>
    public string ShowArenaBracket(int type, string token, string player)
    {
        ArenaResult? match = ArenaResults(type).LastOrDefault(r => r.Token == token);
        ArenaDirectory arenas = ArenaDirectory.Of(Context);
        // A cup match (or a player of the type's latest cup) shows the whole bracket.
        ArenaCup? cup = match is { Cup: > 0 } ? arenas.Cup(match.Cup) : match == null ? arenas.LatestPlayedCup(type) : null;
        if (cup != null && cup.Size > 0 && (match != null || player.Length == 0 || cup.Entrants.Any(e => e.Label.Equals(player, StringComparison.OrdinalIgnoreCase) || e.Leader.Equals(player, StringComparison.OrdinalIgnoreCase))))
            return ShowCupBracket(cup);
        match ??= ArenaResults(type).LastOrDefault(r => player.Length > 0 && r.SideA.Concat(r.SideB).Contains(player, StringComparer.OrdinalIgnoreCase));
        if (match == null) return "No such arena match.";
        string sep = UiPackets.FieldSeparator.ToString();
        string a = match.SideA.FirstOrDefault() ?? "", b = match.SideB.FirstOrDefault() ?? "";
        SendText($"scOpenMatchLay {type} 0 {Name}", "(arena bracket)");
        SendText(string.Join(sep, "scMatchLayUnit 1", a, Math.Min(6, match.KnockOutsA).ToString(), b, Math.Min(6, match.KnockOutsB).ToString()), "(arena bracket unit)");
        if (match.Winner != 0)
            SendText(string.Join(sep, "scMatchLayUnit 0", match.Winner == 1 ? a : b, " ", match.Winner == 1 ? b : a), "(arena bracket result)");
        return "";
    }

    /// <summary>
    /// dlgConfrontQuery for an arena cup [RE: unit u (1-15) fills btnGroup(2u-1)/btnGroup(2u) and their score digits (1-6
    /// shown); unit 0 = champion (btnGroup0, btnForth0) and runner-up (btnForth1); unit 16 = third and fourth (btnForth2/3)].
    /// Scores are knock-outs; a walkover shows no digits.
    /// </summary>
    public string ShowCupBracket(ArenaCup cup)
    {
        string sep = UiPackets.FieldSeparator.ToString();
        SendText($"scOpenMatchLay {cup.Type} 0 {Name}", "(arena cup bracket)");
        for (int u = 1; u < cup.Units.Count; u++)
        {
            CupUnit unit = cup.Units[u];
            if (unit.A.Length == 0 && unit.B.Length == 0) continue;
            string Score(int s) => unit.Walkover || unit.Winner == 0 ? "0" : Math.Clamp(s, 0, 6).ToString();
            SendText(string.Join(sep, $"scMatchLayUnit {u}", unit.A, Score(unit.ScoreA), unit.B, Score(unit.ScoreB)), "(arena cup unit)");
        }
        if (cup.Champion.Length > 0) SendText(string.Join(sep, "scMatchLayUnit 0", cup.Champion, " ", cup.RunnerUp), "(arena cup podium)");
        if (cup.Third.Length > 0) SendText(string.Join(sep, "scMatchLayUnit 16", cup.Third, " ", cup.Fourth), "(arena cup third/fourth)");
        return "";
    }

    /// <summary>dlgHeroQuery ("ASkTable39"): "scOpenMatchTop &lt;type&gt;" and table 39 rows MatchTime token, winner (latest first).</summary>
    public string ShowArenaTop(int type = 0)
    {
        SendText($"scOpenMatchTop {type}", "(arena heroes)");
        SendText("ct 39", "(arena heroes cleared)");
        foreach (ArenaResult r in Systems.ArenaHistory.Where(r => r.Winner != 0).Reverse().Take(ArenaPageRows * 2))
            SendText(TextRow(39, r.Token, r.Winner == 1 ? r.SideA.FirstOrDefault() ?? "" : r.SideB.FirstOrDefault() ?? ""), "(arena hero row)");
        return "";
    }

    /// <summary>dlgMatchActorQuery: "scOpenMatchPlayers &lt;type&gt;" and table 25+type rows name, fighting ability, Win, Loss, team.</summary>
    public string ShowArenaPlayers(int type, int delta = 0)
    {
        ArenaDirectory arenas = ArenaDirectory.Of(Context);
        var fighters = arenas.Matches.Where(m => !m.Over && (m.Team ? 2 : 0) + (m.Sea ? 1 : 0) == type)
            .SelectMany((m, i) => m.FirstSide.Select(f => (f, m.Team ? 2 * i + 1 : 0)).Concat(m.SecondSide.Select(f => (f, m.Team ? 2 * i + 2 : 0))))
            .Concat(arenas.Queued(type).Select(f => (f, 0)))
            .Concat((arenas.OpenCup(type)?.Entrants ?? []).Select(e => Context.World.FindPlayer(e.Leader)).Where(f => f != null).Select(f => (f!, 0)))
            .GroupBy(e => e.Item1).Select(g => g.First())
            .ToList();
        int page = Math.Min(ArenaPage("players", type, delta), Math.Max(0, (fighters.Count - 1) / ArenaPageRows));
        _arenaPages["players" + type] = page;
        SendText($"scOpenMatchPlayers {type}", "(arena entrants)");
        SendText($"ct {25 + type}", "(arena entrants cleared)");
        foreach ((ClientSession f, int team) in fighters.Skip(page * ArenaPageRows).Take(ArenaPageRows))
            SendText(TextRow(25 + type, f.Name, f.TotalSkillLevel, f.Character.ArenaWins, f.Character.ArenaLosses, team), "(arena entrant)");
        return fighters.Count == 0 ? "Nobody is entered for that arena now." : "";
    }

    // ---------------------------------------------------------------- match team leaders (dlgAppointCaptain)

    /// <summary>
    /// "csSetMatchLeader &lt;team&gt; &lt;leader&gt;" [RE] (or "&lt;oldTeam&gt; &lt;leader&gt; &lt;newTeam&gt;"): a guild leader names the team
    /// leader (a guild member) who queues the guild's party for team matches; answered "scSetMatchLeader 1|0" and
    /// "scMatchLeader &lt;row&gt; &lt;team&gt; &lt;leader&gt;" [server rule: up to 4 teams per guild, in memory].
    /// </summary>
    public string SetMatchLeader(string[] args)
    {
        Guild? guild = GuildDirectory.Of(Context, Name);
        string team = args.Length > 2 ? args[2] : args.Length > 0 ? args[0] : "", leader = args.Length > 1 ? args[1] : "";
        bool ok = guild != null && guild.Member(Name)?.Duty == GuildDuty.Leader && team.Length > 0 && guild.Member(leader) != null;
        if (ok)
        {
            Dictionary<string, string> teams = Systems.MatchLeaders(guild!.Name);
            if (args.Length > 2) teams.Remove(args[0]);
            if (teams.Count >= 4 && !teams.ContainsKey(team)) ok = false;
            else teams[team] = guild.Member(leader)!.Name;
            Systems.Save();
        }
        SendText($"scSetMatchLeader {(ok ? 1 : 0)}", "(match leader)");
        if (ok) ShowMatchLeaders();
        return ok ? $"{leader} leads team {team} in arena team matches." : "Only the guild leader names team leaders from the guild's members (4 teams at most).";
    }

    public string ShowMatchLeaders()
    {
        Guild? guild = GuildDirectory.Of(Context, Name);
        SendText("scOpenMatchLeaderWnd", "(match leaders)");
        if (guild == null) return "You are in no guild.";
        int row = 0;
        foreach ((string team, string leader) in Systems.MatchLeaders(guild.Name).Take(4))
            SendText($"scMatchLeader {row++} {SpaceFree(team)} {leader}", "(match leader row)");
        return "";
    }

    // ---------------------------------------------------------------- celebrity lists (dlgCelebrityList)

    private static readonly string[] CelebrityWords =
        ["AskConsList", "AskLandList", "AskSeaList", "AskRichList", "AskTreasureList", "AskFishingList", "AskLuckDayList", "AskLuckWeekList", "AskLuckMonthList"];

    public static IReadOnlyList<string> CelebrityLists => CelebrityWords;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerContext, Dictionary<string, (DateTime Day, List<(string Name, long Value)> List)>> CelebritySnapshots = new();

    /// <summary>Test/GM helper: drops today's celebrity snapshots (the next ask takes new ones).</summary>
    public static void ResetCelebritySnapshots(ServerContext context) => CelebritySnapshots.Remove(context);

    private int RecordSkill(CharacterRecord record, string key)
    {
        int id = Context.Data.Creation.Skills.IndexOf(key);
        return id >= 0 ? record.Skills.FirstOrDefault(s => s.Id == id)?.Level ?? 0 : record.LearnedSkills.GetValueOrDefault(key);
    }

    /// <summary>
    /// "_&lt;word&gt;" and the client table Top10List [RE]: rank 1-10 and the asker's own row as rank 0; value = High * 0x7FFFFFFF + Low.
    /// Guilds by level (then fund), land = the five fighting skills' levels, sea = Sea Battle, rich = silver + bank, treasure =
    /// discoveries, fishing = Halieutics; the luck lists stay empty [server].
    /// </summary>
    public string ShowCelebrities(string word)
    {
        List<(string Name, long Value)> list;
        string own;
        if (word == "AskConsList")
        {
            list = GuildDirectory.All(Context).OrderByDescending(g => g.Level).ThenByDescending(g => g.Fund).Select(g => (g.Name, (long)g.Level)).ToList();
            own = GuildDirectory.Of(Context, Name)?.Name ?? "";
        }
        else
        {
            Func<CharacterRecord, long>? value = word switch
            {
                "AskLandList" => r => BattleSkills.Sum(k => RecordSkill(r, k)),
                "AskSeaList" => r => RecordSkill(r, "SKILL_SEABATTLE"),
                "AskRichList" => r => (long)Math.Max(0, r.Money) + r.Bank,
                "AskTreasureList" => r => r.Discoveries.Count,
                "AskFishingList" => r => RecordSkill(r, "SKILL_HALIEUTICS"),
                _ => null,
            };
            list = value == null ? [] : Context.Accounts.AllCharacters().Select(r => (r.Name, value(r))).Where(e => e.Item2 > 0)
                .OrderByDescending(e => e.Item2).ThenBy(e => e.Name, StringComparer.Ordinal).ToList();
            own = Name;
        }
        // The window first, then the rows [RE: dlgCelebrities]: "_<word>" opens it and empties gridCelebrities, and the grid is
        // refilled only by the window's Top10List table listener (rank 1-10 -> grid rows "rank, name, %u value"; rank 0 -> the
        // lblNameRole / lblPowerRole line). Rows sent before the "_<word>" were wiped by the open: the empty window of audit 73.3.
        SendText("_" + word, "(celebrity list)");
        Send(TablePackets.Clear(Feeds070Tables.Top10List), "(clear Top10List)");
        // The lists are refreshed once a day at 00:00 (research secF #6, vc.woniu.com/jjzl/mrb.html [high]): ranks 1-10 come
        // from the day's snapshot (taken by the first asker of the day), the asker's own line stays live [server].
        List<(string Name, long Value)> live = list;
        DateTime day = GameClock.Now.AddHours(-Context.Data.Research070.Rankings.RefreshHour).Date;
        Dictionary<string, (DateTime Day, List<(string Name, long Value)> List)> snapshots = CelebritySnapshots.GetValue(Context, _ => new());
        lock (snapshots)
        {
            if (!snapshots.TryGetValue(word, out var snapshot) || snapshot.Day != day) snapshots[word] = snapshot = (day, live);
            list = snapshot.List;
        }
        var rows = list.Take(10).Select((e, i) => Top10Row(i + 1, e.Name, e.Value)).ToList();
        int mine = live.FindIndex(e => e.Name.Equals(own, StringComparison.OrdinalIgnoreCase));
        if (own.Length > 0) rows.Add(Top10Row(0, own, mine >= 0 ? live[mine].Value : 0));
        if (rows.Count > 0) Send(TablePackets.Rows(Feeds070Tables.Top10List, rows), "(Top10List)");
        return WindowEcho(string.Join(", ", list.Take(10).Select((e, i) => $"{i + 1}. {e.Name} {e.Value}")));
    }

    private static object[] Top10Row(int rank, string name, long value) => [rank, name, (int)(value % int.MaxValue), (int)(value / int.MaxValue)];
}
