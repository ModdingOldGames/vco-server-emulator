using System.Globalization;
using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Turns an abstract bot's history (PopulationBot.History notes and counters) into short first-person story lines
/// ("kind|text") for its full-tier small talk (OpenVCO.Bots BotDiary.StoriesKey, docs/bots.md "Interactivity"): a bot that
/// sold silk in Venice while nobody watched can say so when a player stands next to it later.
/// </summary>
public static class BotStories
{
    public const string AchievementNote = "achieved ";

    private static readonly (Regex Pattern, Func<Match, string?> Line)[] Rules =
    [
        (new Regex(@"^sells (\d+) (.+) in (.+): profit (-?\d+)$"), m => long.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) > 0
            ? $"trade|sold {m.Groups[1].Value} {m.Groups[2].Value.ToLowerInvariant()} in {m.Groups[3].Value}, {m.Groups[4].Value} profit"
            : $"trade|{m.Groups[2].Value.ToLowerInvariant()} run to {m.Groups[3].Value} was a loss"),
        (new Regex(@"^hunted (\d+) x (.+)$"), m => $"kill|hunted {m.Groups[1].Value} {m.Groups[2].Value.ToLowerInvariant()} earlier"),
        (new Regex(@"^crafted (.+)$"), m => $"craft|crafted a {m.Groups[1].Value.ToLowerInvariant()}"),
        (new Regex(@"^dug up the (.+) \(level \d+ treasure\)$"), m => $"treasure|dug up a {m.Groups[1].Value.ToLowerInvariant()}"),
        (new Regex(@"^discovered (.+) \(grade \d+\)$"), m => $"treasure|discovered {m.Groups[1].Value}"),
        (new Regex(@"^completed quest \d+ (.+)$"), m => $"quest|finished '{m.Groups[1].Value}'"),
        (new Regex(@"^sank (\d+) pirate ship\(s\)$"), m => $"sea|sank {m.Groups[1].Value} pirates last trip"),
        (new Regex(@"^sunk by the (.+)$"), m => $"voyage|got sunk by a {m.Groups[1].Value.ToLowerInvariant()}, lost everything"),
        (new Regex(@"^sunk at sea$"), _ => "voyage|got sunk out there, lost my cargo"),
        (new Regex(@"^pirates took (\d+) (.+)$"), m => $"voyage|pirates took {m.Groups[1].Value} of my {m.Groups[2].Value.ToLowerInvariant()}"),
        (new Regex(@"^beat (.+) in the arena$"), m => $"quest|beat {m.Groups[1].Value} in the arena"),
        (new Regex(@"^lost to (.+) in the arena$"), m => $"quest|lost to {m.Groups[1].Value} in the arena"),
        (new Regex(@"^rebuilt the .+ into a (.+) \(level \d+\) in (.+) for \d+ silver$"), m => $"voyage|had my ship rebuilt into a {m.Groups[1].Value} in {m.Groups[2].Value}"),
        (new Regex(@"^bought a ship of level \d+$"), _ => "voyage|bought a new ship"),
        (new Regex(@"^joined the guild (.+)$"), m => $"|joined {m.Groups[1].Value}"),
        (new Regex("^" + AchievementNote + "(.+)$"), m => $"deed|got the achievement '{m.Groups[1].Value}'"),
        (new Regex(@"^became a (.+)$"), m => $"|became a {m.Groups[1].Value} lately"),
    ];

    public static List<string> From(PopulationBot bot)
    {
        var lines = new List<string>();
        foreach (string note in bot.History.AsEnumerable().Reverse())
        {
            // "MM-dd HH:mm text"
            string text = note.Length > 12 && note[2] == '-' && note[5] == ' ' ? note[12..] : note;
            foreach ((Regex pattern, Func<Match, string?> line) in Rules)
            {
                Match match = pattern.Match(text);
                if (!match.Success) continue;
                if (line(match) is { } said && !lines.Contains(said)) lines.Add(said);
                break;
            }
            if (lines.Count >= 6) break;
        }
        if (bot.TradeProfit > 0 && lines.Count < 6) lines.Add($"trade|made {bot.TradeProfit} silver trading so far");
        if (bot.Kills >= 50 && lines.Count < 6) lines.Add($"kill|{bot.Kills} kills and counting");
        return lines;
    }
}
