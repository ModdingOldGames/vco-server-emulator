using System.Runtime.InteropServices;

namespace VoyageCentury.Server;

/// <summary>
/// Switches the console's QuickEdit mode off while the server runs (server speed, 2026-12-30). In the classic Windows console a
/// click or drag into the window starts a selection, and every later write to that console then waits until the selection
/// ends; the log writes the console under the world lock, so one click froze the whole world. Only with a real console on
/// Windows; a failed call changes nothing. The old mode comes back when the server ends (it may run in somebody's own
/// command window), also after Ctrl+C. Text is still copied by the window menu (Edit, Mark), and the log file holds the same lines.
/// </summary>
internal static class ConsoleQuickEdit
{
    private const int StdInput = -10;
    private const uint QuickEdit = 0x0040, ExtendedFlags = 0x0080;
    private static readonly object Gate = new();
    private static nint _handle;
    private static uint _before;
    private static bool _changed;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GetStdHandle(int which);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetConsoleMode(nint handle, out uint mode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleMode(nint handle, uint mode);

    /// <summary>Off, when there is a console window whose QuickEdit is on; true when it was switched off.</summary>
    public static bool SwitchOff()
    {
        if (!OperatingSystem.IsWindows() || Console.IsInputRedirected) return false;
        try
        {
            lock (Gate)
            {
                if (_changed) return true;
                nint handle = GetStdHandle(StdInput);
                if (handle == 0 || handle == -1 || !GetConsoleMode(handle, out uint mode) || (mode & QuickEdit) == 0) return false;
                if (!SetConsoleMode(handle, (mode & ~QuickEdit) | ExtendedFlags)) return false;
                (_handle, _before, _changed) = (handle, mode, true);
            }
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Restore();
            return true;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or IOException)
        {
            return false;
        }
    }

    /// <summary>The mode as it was before; once, from any thread.</summary>
    public static void Restore()
    {
        lock (Gate)
        {
            if (!_changed) return;
            _changed = false;
            try
            {
                SetConsoleMode(_handle, _before);
            }
            catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
            {
            }
        }
    }
}
