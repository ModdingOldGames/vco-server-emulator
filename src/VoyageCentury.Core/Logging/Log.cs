using System.Text;

namespace VoyageCentury.Core.Logging;

public enum LogLevel
{
    Debug,
    Info,
    Warn,
    Error,
}

public static class Log
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, int> MissingSeen = [];
    private static volatile LogFile? _file;

    public static LogLevel ConsoleLevel { get; set; } = LogLevel.Info;

    public static bool PacketsToConsole { get; set; }

    /// <summary>Lines below this level are left out of the log file (packet dumps follow &lt;see cref="PacketsToFile"/&gt;).</summary>
    public static LogLevel FileLevel { get; set; } = LogLevel.Info;

    /// <summary>Packet hex dumps go to the log file (they are Debug lines, but only this switch lets them in).</summary>
    public static bool PacketsToFile { get; set; }

    /// <summary>Size at which the log file is rotated to "&lt;file&gt;.1" (0 = no limit); applies to the next &lt;see cref="Open"/&gt;.</summary>
    public static long MaxFileBytes { get; set; }

    /// <summary>The open log file, or null when there is none.</summary>
    public static string? FilePath => _file?.Path;

    // A disabled configuration must also release any writer left by an earlier embedded server. An empty path or a null
    // device ("NUL") means no file; a file that cannot be opened is reported on the console and skipped.
    public static void Open(string? path)
    {
        lock (Gate)
        {
            _file?.Dispose();
            _file = null;
            _file = LogFile.TryOpen(path, MaxFileBytes, FileWarning);
        }
    }

    private static void FileWarning(string message)
    {
        // Called under the file's own lock; console only, the file is what failed.
        lock (Gate) WriteConsole(LogLevel.Warn, $"{DateTime.Now:HH:mm:ss.fff} WARN  Log {message}");
    }

    public static void Debug(string tag, string message) => Write(LogLevel.Debug, tag, message, null, null);

    public static void Info(string tag, string message) => Write(LogLevel.Info, tag, message, null, null);

    public static void Warn(string tag, string message) => Write(LogLevel.Warn, tag, message, null, null);

    public static void Error(string tag, string message) => Write(LogLevel.Error, tag, message, null, null);

    public static void Error(string tag, Exception exception) => Write(LogLevel.Error, tag, exception.ToString(), null, null);

    public static void Packet(string tag, string direction, ReadOnlySpan<byte> body, string note)
    {
        if (!PacketsToConsole && !(PacketsToFile && _file != null)) return; // Avoid building a hex dump for every bot packet.
        int id = body.Length >= 2 ? body[0] | body[1] << 8 : -1;
        string text = $"{direction} id=0x{id:x4} len={body.Length} {note}\n{HexDump(body)}";
        Write(LogLevel.Debug, tag, text, PacketsToConsole, PacketsToFile);
    }

    public static void Missing(string tag, string what, ReadOnlySpan<byte> body)
    {
        int seen;
        lock (Gate)
        {
            MissingSeen.TryGetValue(what, out seen);
            MissingSeen[what] = ++seen;
        }
        string text = $"MISSING {what} (seen {seen} time{(seen == 1 ? "" : "s")})";
        if (body.Length > 0 && seen <= 3) text += "\n" + HexDump(body);
        Write(LogLevel.Warn, tag, text, true, null);
    }

    public static IReadOnlyList<KeyValuePair<string, int>> MissingSummary()
    {
        lock (Gate) return MissingSeen.OrderByDescending(pair => pair.Value).ToList();
    }

    public static string HexDump(ReadOnlySpan<byte> data)
    {
        var text = new StringBuilder();
        for (int offset = 0; offset < data.Length; offset += 16)
        {
            ReadOnlySpan<byte> row = data.Slice(offset, Math.Min(16, data.Length - offset));
            var hex = new StringBuilder();
            var chars = new StringBuilder();
            foreach (byte value in row)
            {
                hex.Append(value.ToString("x2")).Append(' ');
                chars.Append(value is >= 32 and < 127 ? (char)value : '.');
            }
            if (offset > 0) text.Append('\n');
            text.Append($"    {offset:x4}  {hex.ToString().TrimEnd(),-47}  {chars}");
        }
        return text.ToString();
    }

    private static void Write(LogLevel level, string tag, string message, bool? console, bool? toFileOverride)
    {
        bool toConsole = console ?? level >= ConsoleLevel;
        LogFile? file = _file;
        bool toFile = file != null && (toFileOverride ?? level >= FileLevel);
        if (!toConsole && !toFile) return;
        string line = $"{DateTime.Now:HH:mm:ss.fff} {level.ToString().ToUpperInvariant(),-5} {tag} {message}";
        lock (Gate)
        {
            if (toConsole) WriteConsole(level, line);
            if (toFile) file!.WriteLine(line);
        }
    }

    private static void WriteConsole(LogLevel level, string line)
    {
        ConsoleColor previous = Console.ForegroundColor;
        Console.ForegroundColor = level switch
        {
            LogLevel.Error => ConsoleColor.Red,
            LogLevel.Warn => ConsoleColor.Yellow,
            LogLevel.Debug => ConsoleColor.DarkGray,
            _ => previous,
        };
        Console.WriteLine(line);
        Console.ForegroundColor = previous;
    }
}
