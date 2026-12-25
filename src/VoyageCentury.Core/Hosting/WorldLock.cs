using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Hosting;

/// <summary>
/// One server per world folder: two servers on the same accounts.json write over each other. The lock is an open file, so
/// Windows lets go of it whenever the process ends, also after a crash.
/// </summary>
public sealed class WorldLock : IDisposable
{
    public const string FileName = "world.lock";

    private readonly FileStream _file;

    private WorldLock(FileStream file) => _file = file;

    /// <summary>Null while another server holds the folder.</summary>
    public static WorldLock? TryTake(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            return new WorldLock(new FileStream(Path.Combine(folder, FileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Takes the lock, waiting for a server that is still saving. Gives up (null) after <paramref name="patience"/>, when
    /// <paramref name="serving"/> says that the other server takes players, or when cancelled.
    /// </summary>
    public static async Task<WorldLock?> TakeAsync(string folder, TimeSpan patience, Func<bool> serving, CancellationToken cancellationToken)
    {
        long end = Environment.TickCount64 + (long)patience.TotalMilliseconds;
        bool told = false;
        while (!cancellationToken.IsCancellationRequested)
        {
            if (TryTake(folder) is { } taken) return taken;
            if (serving() || Environment.TickCount64 >= end) return null;
            if (!told) Log.Info("Server", $"Another server still uses {folder}; waiting for it to finish.");
            told = true;
            try { await Task.Delay(250, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        return null;
    }

    public void Dispose() => _file.Dispose();
}
