using System.Runtime.InteropServices;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The processor load of the whole machine since the last call, for the health line: whether a slow minute was the server's
/// own work or something beside it. Numbers only, never the names of other programs.
/// </summary>
public sealed class MachineLoad
{
    private long _busy, _total;

    public MachineLoad() => Read(out _busy, out _total);

    /// <summary>Percent of all cores busy since the last call (-1 when this system does not tell).</summary>
    public double Percent()
    {
        if (!Read(out long busy, out long total)) return -1;
        double percent = total > _total ? (busy - _busy) * 100.0 / (total - _total) : -1;
        (_busy, _total) = (busy, total);
        return percent;
    }

    private static bool Read(out long busy, out long total)
    {
        busy = total = 0;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (!GetSystemTimes(out long idle, out long kernel, out long user)) return false;
                total = kernel + user; // kernel time includes the idle time
                busy = total - idle;
                return true;
            }
            if (OperatingSystem.IsLinux())
            {
                string[] cpu = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                long[] parts = cpu.Skip(1).Select(long.Parse).ToArray();
                total = parts.Sum();
                busy = total - parts[3] - (parts.Length > 4 ? parts[4] : 0);
                return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or DllNotFoundException or EntryPointNotFoundException)
        {
        }
        return false;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
}
