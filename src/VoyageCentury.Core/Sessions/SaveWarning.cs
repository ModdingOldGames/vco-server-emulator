using System.Runtime.CompilerServices;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Tells the players when the game cannot be saved (a full disk, a file held by another program): once saving has failed for
/// &lt;see cref="AfterMilliseconds"/&gt; without a good write in between, every real player online gets one notice (chat and the
/// notice line, in his language), again every &lt;see cref="RepeatMilliseconds"/&gt; while it lasts, and one when it works again.
/// A single failed try that the next one mends says nothing; bots hear nothing; the reason stays in the log.
/// </summary>
public sealed class SaveWarning
{
    public const int AfterMilliseconds = 10_000, RepeatMilliseconds = 300_000;
    public const string Failing = "The game cannot be saved at the moment. The disk may be full. Please do not quit the game yet.";
    public const string SavedAgain = "The game is saved again. Thank you for waiting.";

    private static readonly ConditionalWeakTable<ServerContext, SaveWarning> All = new();
    private readonly ServerContext? _context;
    private long _warnedAt = -1;

    public SaveWarning() { }

    private SaveWarning(ServerContext context) => _context = context;

    public static SaveWarning Of(ServerContext context) => All.GetValue(context, key => new SaveWarning(key));

    /// <summary>What to tell the players now (null: nothing), from the real clock and the first failure since the last good
    /// write (&lt;see cref="Persistence.AccountRepository.FailingSince"/&gt;).</summary>
    public string? Step(long now, long? failingSince)
    {
        if (failingSince is not { } since)
        {
            if (_warnedAt < 0) return null;
            _warnedAt = -1;
            return SavedAgain;
        }
        if (now - since < AfterMilliseconds) return null;
        if (_warnedAt >= 0 && now - _warnedAt < RepeatMilliseconds) return null;
        _warnedAt = now;
        return Failing;
    }

    /// <summary>Once a second (World.Tick).</summary>
    public void Tick()
    {
        if (_context == null || Step(Environment.TickCount64, _context.Accounts.FailingSince) is not { } text) return;
        var players = _context.World.Sessions.Where(session => session.InWorld && !session.IsBot).ToList();
        Log.Warn("Accounts", text == Failing ? $"saving fails for {AfterMilliseconds / 1000} s or longer: {players.Count} player(s) told" : $"saving works again: {players.Count} player(s) told");
        foreach (ClientSession player in players) player.SystemMessage(text, SystemMessageKind.Prompt);
    }
}
