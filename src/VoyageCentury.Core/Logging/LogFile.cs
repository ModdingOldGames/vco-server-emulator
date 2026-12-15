using System.Text;

namespace VoyageCentury.Core.Logging;

/// <summary>
/// The server's log file: an appending writer that keeps the file under a size limit by renaming it to "&lt;file&gt;.1" (one
/// old file kept, overwritten) and starting a new one. Every failure (path not writable, disk full, file locked) turns
/// the file off with a console warning instead of throwing: a log file must never stop the server.
/// </summary>
public sealed class LogFile : IDisposable
{
    private readonly object _gate = new();
    private StreamWriter? _writer;
    private long _bytes;

    private LogFile(string path, long maxBytes)
    {
        Path = path;
        MaxBytes = Math.Max(0, maxBytes);
    }

    /// <summary>Full path of the current file.</summary>
    public string Path { get; }

    /// <summary>Size at which the file is rotated; 0 = no limit.</summary>
    public long MaxBytes { get; }

    /// <summary>The rotated file ("emulator.log.1").</summary>
    public string RotatedPath => Path + ".1";

    /// <summary>False once the file failed and was turned off.</summary>
    public bool IsOpen => _writer != null;

    /// <summary>Called with a warning when the file cannot be opened or written (default: none).</summary>
    public Action<string>? Warn { get; set; }

    /// <summary>"NUL", "/dev/null" and the like: a request for no file at all.</summary>
    public static bool IsNullDevice(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        string trimmed = path.Trim();
        if (trimmed.Equals("/dev/null", StringComparison.Ordinal)) return true;
        string name = System.IO.Path.GetFileName(trimmed.TrimEnd('\\', '/'));
        int dot = name.IndexOf('.');
        string stem = dot >= 0 ? name[..dot] : name;
        return stem.Equals("NUL", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Opens (appends to) path, rotating it first when it is already over the limit. Null when path is empty or a null
    /// device, or when the file cannot be opened (warn says why).
    /// </summary>
    public static LogFile? TryOpen(string? path, long maxBytes, Action<string>? warn = null)
    {
        if (IsNullDevice(path)) return null;
        try
        {
            string full = System.IO.Path.GetFullPath(path!);
            string? directory = System.IO.Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var file = new LogFile(full, maxBytes) { Warn = warn };
            lock (file._gate)
            {
                if (file.MaxBytes > 0 && File.Exists(full) && new FileInfo(full).Length >= file.MaxBytes) file.RotateLocked();
                if (file._writer == null) file.OpenLocked();
            }
            return file.IsOpen ? file : null;
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            warn?.Invoke($"cannot open the log file {path} ({exception.Message}); continuing without a log file");
            return null;
        }
    }

    /// <summary>Appends one line; rotates when the line takes the file past the limit.</summary>
    public void WriteLine(string line)
    {
        lock (_gate)
        {
            if (_writer == null) return;
            try
            {
                _writer.WriteLine(line);
                _bytes += Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
                if (MaxBytes > 0 && _bytes >= MaxBytes) RotateLocked();
            }
            catch (Exception exception) when (IsFileProblem(exception))
            {
                FailLocked($"cannot write the log file {Path} ({exception.Message}); continuing without a log file");
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            try { _writer?.Dispose(); }
            catch (Exception exception) when (IsFileProblem(exception)) { }
            _writer = null;
        }
    }

    private void OpenLocked()
    {
        var stream = new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _bytes = stream.Length;
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
    }

    /// <summary>Renames the file to RotatedPath (replacing the older one) and starts an empty one. When the rename is refused
    /// (another program holds the old file), the file is emptied instead, so the limit holds either way.</summary>
    private void RotateLocked()
    {
        try { _writer?.Dispose(); }
        catch (Exception exception) when (IsFileProblem(exception)) { }
        _writer = null;
        try
        {
            File.Move(Path, RotatedPath, overwrite: true);
            OpenLocked();
            return;
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            Warn?.Invoke($"cannot rename the log file {Path} to {RotatedPath} ({exception.Message}); starting it afresh");
        }
        try
        {
            var stream = new FileStream(Path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            _bytes = 0;
            _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            FailLocked($"cannot restart the log file {Path} ({exception.Message}); continuing without a log file");
        }
    }

    private void FailLocked(string warning)
    {
        try { _writer?.Dispose(); }
        catch (Exception exception) when (IsFileProblem(exception)) { }
        _writer = null;
        Warn?.Invoke(warning);
    }

    private static bool IsFileProblem(Exception exception)
        => exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
            or System.Security.SecurityException or ObjectDisposedException;
}
