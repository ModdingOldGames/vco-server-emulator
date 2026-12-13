using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// Text commands of the 0.70 systems (docs/instances-colonies-arenas.md); the client has no own command for them, so they
/// are reached by NPC options and, for players and bots, by "/cmd &lt;line&gt;":
/// Instance [reset]; Arena land|sea|leave|top; Colony found &lt;style 1-4&gt; [site] [name] | visit [name] | status | donate &lt;silver&gt;
/// | deliver &lt;item&gt; &lt;n&gt; | develop &lt;index&gt; &lt;silver&gt; | level | lock | unlock.
/// </summary>
public sealed class Content070Commands : ITextCommand
{
    public IEnumerable<string> Names => ["Instance", "Arena", "Colony"];

    public bool Execute(ClientSession session, string[] words)
    {
        string sub = words.Length > 1 ? words[1].ToLowerInvariant() : "";
        string reply = words[0] switch
        {
            "Instance" => sub == "reset" ? InstanceDirectory.Of(session.Context).Reset(session) : Status(session),
            "Arena" => sub switch
            {
                "land" or "sea" => ArenaDirectory.Of(session.Context).Join(session, sub == "sea"),
                "leave" => ArenaDirectory.Of(session.Context).Leave(session),
                // "Arena team land|sea [2|5]": with a size, bots of the player's level complete the party (docs/bots.md).
                "team" => ArenaDirectory.Of(session.Context).JoinTeam(session, words.Length > 2 && words[2].Equals("sea", StringComparison.OrdinalIgnoreCase),
                    words.Skip(2).Select(w => int.TryParse(w, out int n) ? n : 0).FirstOrDefault(n => n > 0)),
                // Roman Arena free-for-all (Fri-Sun 20:00-22:00): enter, or the standings.
                "roman" => words.Length > 2 && words[2].Equals("top", StringComparison.OrdinalIgnoreCase)
                    ? string.Join(", ", ArenaDirectory.Of(session.Context).RomanRanking().Take(10).Select((r, i) => $"{i + 1}. {r.Name} {r.Kills}")) is { Length: > 0 } roman ? "Roman Arena: " + roman : "Nobody fights in the Roman Arena."
                    : ArenaDirectory.Of(session.Context).EnterRoman(session),
                // Oslo Fleet Contention: register the fleet, or the standings.
                "fleet" => words.Length > 2 && words[2].Equals("join", StringComparison.OrdinalIgnoreCase)
                    ? FleetBattleDirectory.Of(session.Context).Register(session) : FleetBattleDirectory.Of(session.Context).Status(),
                // 0.70 arena windows (docs/systems-070.md "Window feeds"): history, entrants, heroes, team leaders.
                "history" => session.ShowArenaHistory(words.Length > 2 && int.TryParse(words[2], out int h) ? Math.Clamp(h, 0, 3) : 0),
                "players" => session.ShowArenaPlayers(words.Length > 2 && int.TryParse(words[2], out int p) ? Math.Clamp(p, 0, 3) : 0),
                "heroes" => session.ShowArenaTop(),
                "leaders" => session.ShowMatchLeaders(),
                // Arena cups (single elimination): sign up, withdraw, status / bracket (docs/systems-070.md).
                "cup" => Cup(session, words),
                _ => string.Join(", ", ArenaDirectory.Of(session.Context).Ranking().Take(10).Select((r, i) => $"{i + 1}. {r.Name} {r.Points}")) is { Length: > 0 } top
                    ? "Arena heroes: " + top : "Nobody has fought in the arena yet.",
            },
            "Colony" => Colony(session, sub, words),
            _ => "",
        };
        if (reply.Length > 0) session.SystemMessage(reply);
        return true;
    }

    /// <summary>"Arena cup [team] land|sea" signs up; "Arena cup leave [type]"; "Arena cup [type]" status + bracket window; "Arena cup start &lt;type&gt;" starts the sign-up now.</summary>
    private static string Cup(ClientSession session, string[] words)
    {
        ArenaDirectory arenas = ArenaDirectory.Of(session.Context);
        var rest = words.Skip(2).Select(w => w.ToLowerInvariant()).ToList();
        bool team = rest.Remove("team");
        int type = (team ? 2 : 0) + (rest.Contains("sea") ? 1 : 0);
        if (rest.FirstOrDefault(w => int.TryParse(w, out _)) is { } number) type = Math.Clamp(int.Parse(number), 0, 3);
        string verb = rest.FirstOrDefault(w => w is "leave" or "start" or "land" or "sea") ?? "";
        switch (verb)
        {
            case "land" or "sea":
                return arenas.SignUp(session, type);
            case "leave":
                return arenas.Withdraw(session, type);
            case "start":
                return arenas.OpenCup(type) is { State: ArenaCup.Signup } open ? arenas.StartCup(open) is { Length: > 0 } r ? r : arenas.CupStatus(type) : "No cup is taking entrants.";
        }
        if (arenas.OpenCup(type) is { Size: > 0 } running) session.ShowCupBracket(running);
        else if (arenas.LatestPlayedCup(type) is { } last) session.ShowCupBracket(last);
        return arenas.CupStatus(type);
    }

    private static string Status(ClientSession session)
    {
        InstanceDirectory instances = InstanceDirectory.Of(session.Context);
        if (instances.Copy(session.Copy) is { } copy)
            return $"{copy.Definition.Name}: copy {copy.Id} of {copy.Owner}'s party, {instances.Inside(copy)} player(s) inside.";
        return string.Join(" ", instances.Data.Instances.Select(i => $"{i.Name} (from scene {i.Entry}, level {i.MinLevel}+)."));
    }

    private static string Colony(ClientSession session, string sub, string[] words)
    {
        ColonyDirectory colonies = ColonyDirectory.Of(session.Context);
        string Arg(int i) => words.Length > i ? words[i] : "";
        long Number(int i) => long.TryParse(Arg(i), out long n) ? n : 0;
        switch (sub)
        {
            case "found":
                return colonies.Found(session, (int)Number(2), (int)Number(3), string.Join(' ', words.Skip(4)));
            case "visit":
            {
                ColonyRecord? colony = words.Length > 2 ? colonies.Find(string.Join(' ', words.Skip(2)))
                    : GuildDirectory.Of(session.Context, session.Name) is { } guild ? colonies.OfGuild(guild.Name) : null;
                return colony == null ? "No such colony." : colonies.Visit(session, colony);
            }
            case "donate":
                return colonies.Donate(session, Number(2));
            case "deliver":
                return colonies.Deliver(session, Arg(2), (int)Math.Max(1, Number(3)));
            case "develop":
                return colonies.Develop(session, Arg(2), Number(3));
            case "level":
                return colonies.LevelUp(session);
            case "talent" when Arg(2).Length == 0 && session.IsV070:
                // The 0.70 client gets its development route window (ShowDLMap) besides the text.
                session.ShowDevRoute();
                return colonies.Talent(session, "");
            case "talent":
                return colonies.Talent(session, Arg(2));
            case "route":
                return session.ShowDevRoute((int)Number(2));
            case "tax":
                return colonies.SetTax(session, (int)Number(2));
            case "siege":
                return colonies.DeclareSiege(session, string.Join(' ', words.Skip(2)));
            case "lock":
            case "unlock":
                return colonies.Lock(session, sub == "lock");
            default:
            {
                ColonyRecord? own = GuildDirectory.Of(session.Context, session.Name) is { } guild ? colonies.OfGuild(guild.Name) : null;
                return own == null ? $"Colonies: {colonies.Colonies.Count}. Your guild has none." : string.Join(" ", colonies.Requirements(own));
            }
        }
    }
}
