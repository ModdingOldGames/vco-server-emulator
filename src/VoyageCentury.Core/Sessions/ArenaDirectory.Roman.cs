using System.Numerics;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The Roman Arena (research secE #0 [high], vc.woniu.com/jjzl): a land free-for-all every Friday, Saturday and Sunday
/// 20:00-22:00 server time; no notoriety and no item drop inside; ranked by kills; ties go to the fighter with the LOWER sum
/// of the six land combat skills; the winner earns the title "European War God". The arena is one shared copy of the 0.70
/// Land Battle Arena scene; a knocked-out fighter gets up again at a random spot of the arena (the session lasts the whole
/// window). The champion's silver and the sixth skill of the tie-break sum (Medicine beside the five weapon skills) are
/// [server]. GM: /roman open|close. docs/instances-colonies-arenas.md "Roman Arena".
/// </summary>
public sealed partial class ArenaDirectory
{
    public const long RomanChampionSilver = 1_000_000;

    /// <summary>The six land combat skills of the tie-break (five weapon skills + Medicine [server]).</summary>
    public static readonly string[] LandCombatSkills = ["SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT", "SKILL_LEECHCRAFT"];

    public sealed class RomanSession
    {
        public InstanceCopy Copy { get; init; } = null!;
        public Dictionary<string, int> Kills { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> SkillSum { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Forced { get; init; }
    }

    private RomanSession? _roman;

    public RomanSession? Roman => _roman;

    private RomanArenaRule RomanRule => _context.Data.Research070.Arenas.Roman;

    /// <summary>Whether the weekly window is open at this local time (Days, StartHour..EndHour).</summary>
    public bool RomanWindow(DateTime now)
        => RomanRule.Days.Contains((int)now.DayOfWeek) && now.Hour >= RomanRule.StartHour && now.Hour < RomanRule.EndHour;

    public string RomanSchedule()
    {
        string[] names = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
        return $"{string.Join(", ", RomanRule.Days.Select(d => names[Math.Clamp(d, 0, 6)]))} {RomanRule.StartHour:00}:00-{RomanRule.EndHour:00}:00";
    }

    public string OpenRoman(bool forced)
    {
        if (_roman != null) return "The Roman Arena is open already.";
        if (!Available(false)) return "There is no arena in this world.";
        var definition = new InstanceDefinition { Key = "arena-roman", Name = "Roman Arena", Entry = ManagerScene, Floors = [LandArena] };
        _roman = new RomanSession { Copy = InstanceDirectory.Of(_context).Open(definition, "roman", managed: true), Forced = forced };
        Announce($"The Roman Arena opens its gates: fight everybody until {RomanRule.EndHour:00}:00, no notoriety, nothing lost! Ask the Arena Manager in Seville.");
        Log.Info("Arena", "Roman Arena opened" + (forced ? " (GM)" : ""));
        return "The Roman Arena is open.";
    }

    /// <summary>Enters the free-for-all (land, from the open world; any time the window is open).</summary>
    public string EnterRoman(ClientSession session)
    {
        if (_roman == null) return $"The Roman Arena opens {RomanSchedule()}.";
        if (session.AtSea) return "The Roman Arena is fought on foot.";
        if (MatchOf(session) != null) return "You are fighting in another arena match.";
        if (session.Copy == _roman.Copy.Id) return "You are in the Roman Arena already.";
        if (session.Copy != 0 || session.Imprisoned) return "You cannot enter the arena from here.";
        session.NoteArenaWayIn();
        _roman.Kills.TryAdd(session.Name, 0);
        _roman.SkillSum[session.Name] = LandCombatSkills.Sum(session.SkillLevel);
        InstanceDirectory.Of(_context).Send(session, _roman.Copy);
        session.ForceLand = true;
        session.Travel(LandArena);
        session.ForceLand = false;
        PlaceInRoman(session);
        session.SystemMessage($"Welcome to the Roman Arena! Everybody here is your enemy until {RomanRule.EndHour:00}:00. Most knock-outs wins the title {RomanRule.Title}.", SystemMessageKind.System);
        return "";
    }

    private void PlaceInRoman(ClientSession session)
    {
        var spawn = _context.Data.Scenes.SpawnPoint(LandArena);
        float angle = (float)(Random.Shared.NextDouble() * Math.PI * 2), radius = 4f + (float)Random.Shared.NextDouble() * 10f;
        Vector3 ground = session.OnOpenGround(LandArena, new Vector3(spawn.X + MathF.Cos(angle) * radius, spawn.Y, spawn.Z + MathF.Sin(angle) * radius));
        session.TeleportTo(ground.X, ground.Z);
        session.LoadOffHand(); // an off-hand pistol starts loaded for everybody
    }

    /// <summary>Back to where the fighter came from, before the arena closes (ClientSession.ReturnHome).</summary>
    public bool LeaveRoman(ClientSession session)
    {
        if (!InRoman(session)) return false;
        session.RestoreAfterArena();
        session.LeaveArena();
        return true;
    }

    public bool InRoman(ClientSession session)
        => _roman != null && session.InWorld && session.Copy == _roman.Copy.Id && session.Scene == LandArena && _roman.Kills.ContainsKey(session.Name);

    /// <summary>Two fighters of the open Roman Arena: free PvP, no notoriety, no drop.</summary>
    public bool RomanOpponents(ClientSession a, ClientSession b) => a != b && InRoman(a) && InRoman(b);

    /// <summary>A knock-out in the Roman Arena: a point for the attacker, the victim gets up elsewhere in the arena.</summary>
    public bool RomanKnockOut(ClientSession attacker, ClientSession victim)
    {
        if (!RomanOpponents(attacker, victim)) return false;
        _roman!.Kills[attacker.Name] = _roman.Kills.GetValueOrDefault(attacker.Name) + 1;
        victim.RestoreAfterArena();
        PlaceInRoman(victim);
        foreach (ClientSession fighter in _context.World.InScene(LandArena, _roman.Copy.Id))
            fighter.SystemMessage($"{attacker.Name} knocks out {victim.Name} ({_roman.Kills[attacker.Name]} knock-outs).", SystemMessageKind.System);
        return true;
    }

    /// <summary>Ranking of the open (or just closed) session: knock-outs, then the lower land combat skill sum.</summary>
    public List<(string Name, int Kills, int Skills)> RomanRanking()
        => _roman == null ? [] : _roman.Kills.Select(k => (k.Key, k.Value, _roman.SkillSum.GetValueOrDefault(k.Key)))
            .OrderByDescending(r => r.Value).ThenBy(r => r.Item3).ThenBy(r => r.Key, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The last announcement of a Roman Arena evening (<paramref name="tieSkills"/>: the skill sum that broke a tie).</summary>
    public static string RomanCloseText(string champion, string title, int kills, int? tieSkills)
        => tieSkills is int skills
            ? $"The Roman Arena closes: {champion} is the {title} with {kills} knock-outs (tie broken by the lower land combat skills, {skills})!"
            : $"The Roman Arena closes: {champion} is the {title} with {kills} knock-outs!";

    /// <summary>The first of the open session, at the Arena Manager and for "Arena roman top".</summary>
    public string RomanStandings(int count = 10)
        => string.Join(", ", RomanRanking().Take(count).Select((r, i) => $"{i + 1}. {r.Name} {r.Kills}")) is { Length: > 0 } top ? $"Roman Arena standings: {top}" : "Nobody fights in the Roman Arena.";

    public string CloseRoman()
    {
        if (_roman == null) return "The Roman Arena is closed.";
        List<(string Name, int Kills, int Skills)> ranking = RomanRanking();
        RomanSession session = _roman;
        _roman = null;
        string text;
        if (ranking.Count == 0 || ranking[0].Kills == 0) text = "The Roman Arena closes: nobody won a fight tonight.";
        else
        {
            (string champion, int kills, int skills) = ranking[0];
            bool tie = ranking.Count > 1 && ranking[1].Kills == kills;
            text = RomanCloseText(champion, RomanRule.Title, kills, tie ? skills : null);
            ClientSession? online = _context.World.FindPlayer(champion);
            if ((online?.Character ?? _context.Accounts.FindCharacter(champion)) is { } record)
            {
                if (!record.Titles.Contains(RomanRule.Title)) record.Titles.Add(RomanRule.Title);
                if (online != null) online.SetMoney((int)Math.Min(int.MaxValue, (long)online.Money + RomanChampionSilver));
                else record.Bank = (int)Math.Min(int.MaxValue, (long)record.Bank + RomanChampionSilver);
                online?.SystemMessage($"You win the title {RomanRule.Title} and {RomanChampionSilver:N0} silver coins.", SystemMessageKind.System);
                online?.Save();
                _context.Accounts.Save();
            }
        }
        foreach (ClientSession fighter in _context.World.Sessions.Where(s => s.InWorld && s.Copy == session.Copy.Id).ToList())
        {
            fighter.RestoreAfterArena();
            fighter.LeaveArena();
        }
        InstanceDirectory.Of(_context).Close(session.Copy, "");
        Announce(text);
        Log.Info("Arena", text);
        return text;
    }

    private void TickRoman()
    {
        DateTime now = GameClock.Now;
        if (_roman == null)
        {
            if (RomanWindow(now) && Available(false)) OpenRoman(false);
            return;
        }
        if (!_roman.Forced && !RomanWindow(now)) CloseRoman();
    }

    /// <summary>
    /// Start of the next Glory Arena team cup (unix seconds): the team cups run twice a week (research secE #1 [high]:
    /// "midweek and weekend evening windows"); the slots Glory.Days at Glory.Hour are [server].
    /// </summary>
    public long NextGloryCup(DateTime? from = null)
    {
        GloryArenaRule glory = _context.Data.Research070.Arenas.Glory;
        if (glory.Days.Count == 0) return Now + CupSignupSeconds;
        DateTime now = from ?? GameClock.Now;
        DateTime best = DateTime.MaxValue;
        foreach (int day in glory.Days.Where(d => d is >= 0 and <= 6))
        {
            DateTime next = now.Date.AddDays(((day - (int)now.DayOfWeek) + 7) % 7).AddHours(Math.Clamp(glory.Hour, 0, 23));
            if (next <= now) next = next.AddDays(7);
            if (next < best) best = next;
        }
        return best == DateTime.MaxValue ? Now + CupSignupSeconds : new DateTimeOffset(best).ToUnixTimeSeconds();
    }
}
