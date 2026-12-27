using System.Globalization;
using System.Text.Json;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Writes the save files. Each new version is written whole beside the old one and then takes its place, so a server ended
/// in the middle of a save leaves the old version whole. (A half-written guilds.json loaded as "no guilds" and the next save
/// made that final.)
/// <para>
/// Windows does not let a file be replaced while another program (a virus scanner, a backup) has it open, even only for
/// reading. The new version then stays beside it as "name.number.new", with a list "name.number.save" that says it is
/// complete. It takes its place as soon as the file is free; <see cref="Read"/> already reads the new version, also after a
/// restart or a crash.
/// </para>
/// <para>
/// Files that belong together (<see cref="WriteTogether"/>: the characters, the auction house, the guilds) are always written
/// with such a list: after a crash the next start finds all of them new or all of them old.
/// </para>
/// </summary>
public static class AtomicFile
{
    /// <summary>Milliseconds between the quick tries to replace a file; after them it is tried once a second.</summary>
    private static readonly int[] QuickTries = [15, 40];
    private const int LaterTryMilliseconds = 1000;
    /// <summary>From then on a player is told what the start waits for.</summary>
    private const int TellAfterMilliseconds = 3000, TellAgainMilliseconds = 10_000;

    /// <summary>So long a file held by another program is waited for, all files of a start together. The game gives its server
    /// three minutes to start.</summary>
    public static TimeSpan ReadPatience { get; set; } = TimeSpan.FromSeconds(60);

    // One writer at a time, for all files.
    private static readonly object Gate = new();
    /// <summary>Files whose new version could not take its place yet: full path of the file -> the new version.</summary>
    private static readonly Dictionary<string, Waiting> Waits = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The lists on the disk -> the new versions they name.</summary>
    private static readonly Dictionary<string, List<string>> Lists = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Files with a broken content: they are kept under another name before anything is written there.</summary>
    private static readonly HashSet<string> Unread = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Files read by <see cref="Prepare"/> and not asked for yet.</summary>
    private static readonly Dictionary<string, string> Prepared = new(StringComparer.OrdinalIgnoreCase);
    private static long _number;
    private static bool _placing;

    private sealed class Waiting
    {
        public required string New { get; init; }
        public bool Told { get; set; }
    }

    private sealed class SaveList
    {
        /// <summary>File and its new version, both relative to the folder of the list.</summary>
        public List<string[]> Files { get; set; } = [];
        /// <summary>Written last: a list that breaks off before it does not parse and counts for nothing.</summary>
        public bool Complete { get; set; }
    }

    public static void WriteAllText(string path, string text) => WriteTogether(path, [(path, text)]);

    /// <summary>
    /// Writes all the files or none. Returns when the new versions are safe on the disk, whether or not they could already
    /// take the places of the old ones. Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when
    /// they could not be written at all (disk full); the old versions then still count.
    /// </summary>
    /// <param name="path">The file beside which the list is laid.</param>
    public static void WriteTogether(string path, IReadOnlyList<(string Path, string Text)> files)
    {
        lock (Gate)
        {
            path = Path.GetFullPath(path);
            string number = Next().ToString("D19", CultureInfo.InvariantCulture);
            var written = new List<(string File, string New)>();
            string list = $"{path}.{number}.save";
            try
            {
                foreach ((string file, string text) in files)
                {
                    string target = Path.GetFullPath(file);
                    Prepared.Remove(target);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    string fresh = $"{target}.{number}.new";
                    written.Add((target, fresh));
                    File.WriteAllText(fresh, text);
                }
                // One file that nothing older waits for needs no list, unless somebody holds it.
                if (written.Count == 1 && !Waits.ContainsKey(written[0].File) && !Unread.Contains(written[0].File) && Replace(written[0].New, written[0].File, QuickTries) == null) return;
                string folder = Path.GetDirectoryName(path)!;
                File.WriteAllText(list, JsonSerializer.Serialize(new SaveList
                {
                    Files = written.Select(f => new[] { Path.GetRelativePath(folder, f.File), Path.GetRelativePath(folder, f.New) }).ToList(),
                    Complete = true,
                }));
            }
            catch
            {
                Drop(list);
                foreach ((_, string fresh) in written) Drop(fresh);
                throw;
            }
            Enlist(list, written);
            Place(QuickTries);
        }
    }

    /// <summary>Reads the files of a world before any of them is needed, so that none is found held in the middle of the game.</summary>
    public static void Prepare(IEnumerable<string> files, CancellationToken cancellationToken = default)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        foreach (string file in files.Select(Path.GetFullPath))
        {
            string? text = Read(file, waited, fresh: true, cancellationToken);
            lock (Gate)
                if (text != null) Prepared[file] = text;
        }
    }

    /// <summary>The text of a save file in its newest version; null when there is none. A file held by another program is waited
    /// for (<see cref="ReadPatience"/>); then <see cref="SaveFileException"/>, for a save that counts as empty would soon be
    /// written over.</summary>
    public static string? Read(string path) => Read(Path.GetFullPath(path), System.Diagnostics.Stopwatch.StartNew(), fresh: false, default);

    private static string? Read(string path, System.Diagnostics.Stopwatch waited, bool fresh, CancellationToken cancellationToken)
    {
        long tell = TellAfterMilliseconds;
        for (bool told = false; ; )
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                lock (Gate)
                {
                    if (Prepared.Remove(path, out string? prepared) && !fresh) return prepared;
                    Recover(Path.GetDirectoryName(path)!);
                    string file = Waits.TryGetValue(path, out Waiting? waiting) ? waiting.New : path;
                    string? text = File.Exists(file) ? File.ReadAllText(file) : null;
                    if (told) Log.Info("Save", $"{Path.GetFileName(path)} is free again; the start goes on.");
                    return text;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (waited.Elapsed >= ReadPatience)
                    throw new SaveFileException(path, damaged: false,
                        $"The server did not start, because another program keeps this save file locked: {path} ({exception.Message}) " +
                        "Nothing was changed or lost. Close the program that uses the file (a backup, a virus scanner, a cloud folder, an editor) or restart the computer, then start the game again.", exception);
                if (waited.ElapsedMilliseconds >= tell)
                {
                    told = true;
                    tell = waited.ElapsedMilliseconds + TellAgainMilliseconds;
                    Log.Warn("Save", $"Waiting for a save file that another program has locked: {path}");
                }
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>The content is broken, and the server goes on without it: the next save does not write over the file but keeps
    /// it as "name.unreadable-date".</summary>
    public static void Keep(string path)
    {
        lock (Gate) Unread.Add(Path.GetFullPath(path));
    }

    /// <summary>Tries for so long to bring the last new versions into their places (the server stops). False when some still wait:
    /// they are safe beside their files and the next start reads them.</summary>
    public static bool Settle(TimeSpan patience)
    {
        long end = Environment.TickCount64 + (long)patience.TotalMilliseconds;
        while (true)
        {
            lock (Gate)
            {
                Place([]);
                if (Waits.Count == 0) return true;
            }
            if (Environment.TickCount64 >= end) return false;
            Thread.Sleep(100);
        }
    }

    private static long Next() => _number = Math.Max(_number + 1, DateTime.UtcNow.Ticks);

    /// <summary>The new versions count from now on; older ones of the same files are dropped.</summary>
    private static void Enlist(string list, List<(string File, string New)> files)
    {
        Lists[list] = files.Select(f => f.New).ToList();
        foreach ((string file, string fresh) in files)
        {
            bool told = false;
            if (Waits.Remove(file, out Waiting? older))
            {
                told = older.Told;
                Drop(older.New);
            }
            Waits[file] = new Waiting { New = fresh, Told = told };
        }
    }

    private static void Place(int[] tries)
    {
        foreach ((string file, Waiting waiting) in Waits.ToList())
        {
            // nothing there any more: it took its place before a crash, or the folder is gone
            Exception? refused = File.Exists(waiting.New) ? Replace(waiting.New, file, tries) : null;
            if (refused == null)
            {
                Waits.Remove(file);
                if (waiting.Told) Log.Info("Save", $"{Path.GetFileName(file)} is free again: its new version is in place");
                continue;
            }
            tries = []; // one held file must not stop the world longer than that
            if (waiting.Told) continue;
            waiting.Told = true;
            Log.Warn("Save", $"{Path.GetFileName(file)} is held by another program ({refused.Message}). Nothing is lost: the new version lies beside it and takes its place when the file is free.");
        }
        foreach ((string list, List<string> named) in Lists.ToList())
            if (!Waits.Values.Any(waiting => named.Contains(waiting.New)) && Drop(list))
                Lists.Remove(list);
        if (Waits.Count + Lists.Count == 0 || _placing) return;
        _placing = true;
        _ = Task.Run(PlaceLater);
    }

    private static async Task PlaceLater()
    {
        while (true)
        {
            await Task.Delay(LaterTryMilliseconds).ConfigureAwait(false);
            lock (Gate)
            {
                try
                {
                    Place([]);
                }
                catch (Exception exception)
                {
                    Log.Error("Save", exception);
                }
                if (Waits.Count + Lists.Count > 0) continue;
                _placing = false;
                return;
            }
        }
    }

    /// <summary>Takes up what an ended server left in a folder: complete lists count, everything else is tidied away.</summary>
    private static void Recover(string folder)
    {
        if (!Directory.Exists(folder)) return;
        bool found = false;
        foreach (string list in Directory.GetFiles(folder, "*.save").Where(f => NumberOf(f, ".save") > 0).OrderBy(f => NumberOf(f, ".save")))
        {
            if (Lists.ContainsKey(list)) continue;
            SaveList? saved = null;
            string text = File.ReadAllText(list); // held by somebody: Read tries again
            try
            {
                saved = JsonSerializer.Deserialize<SaveList>(text);
            }
            catch (JsonException)
            {
            }
            if (saved is not { Complete: true })
            {
                Drop(list);
                continue;
            }
            _number = Math.Max(_number, NumberOf(list, ".save"));
            var files = saved.Files.Where(f => f.Length == 2).Select(f => (File: Path.GetFullPath(f[0], folder), New: Path.GetFullPath(f[1], folder)))
                .Where(f => File.Exists(f.New)).ToList();
            Enlist(list, files);
            found = true;
        }
        foreach (string fresh in Directory.GetFiles(folder, "*.new").Where(f => NumberOf(f, ".new") > 0))
            if (!Waits.Values.Any(waiting => waiting.New.Equals(fresh, StringComparison.OrdinalIgnoreCase))) Drop(fresh);
        if (found) Place(QuickTries);
    }

    /// <summary>The number in "name.number.new" or "name.number.save"; 0 for any other file.</summary>
    private static long NumberOf(string file, string ending)
    {
        if (!file.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) return 0;
        string digits = Path.GetExtension(file[..^ending.Length]).TrimStart('.');
        return digits.Length == 19 && long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : 0;
    }

    private static Exception? Replace(string fresh, string file, int[] tries)
    {
        for (int i = 0; ; i++)
        {
            try
            {
                if (Unread.Contains(file))
                {
                    if (File.Exists(file)) File.Move(file, $"{file}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}");
                    Unread.Remove(file);
                }
                File.Move(fresh, file, overwrite: true);
                return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (i >= tries.Length) return exception;
                Thread.Sleep(tries[i]);
            }
        }
    }

    private static bool Drop(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
