using System.Diagnostics;
using System.Reflection;
using OpenVCO.Protocol;
using Xunit;

namespace OpenVCO.Protocol.Tests;

/// <summary>
/// The game clock is a test-only lever: a server or client that never touches it reads the system clock untouched. The
/// integration tests speed it up (GameClock.Faster) to play hours of game in minutes; nothing outside GameClock itself (and
/// the tests) may change its speed or jump it, so production keeps real time. No test of this assembly touches the clock.
/// </summary>
public sealed class GameClockDefaultsTests
{
    [Fact]
    public void The_clock_runs_at_real_time_and_passes_the_system_values_through_by_default()
    {
        Assert.Equal(1.0, GameClock.Speed);
        object state = typeof(GameClock).GetField("_state", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        Assert.True((bool)state.GetType().GetProperty("Real")!.GetValue(state)!, "the game clock left real time in a process that never set it");
        long before = Stopwatch.GetTimestamp();
        long game = GameClock.Timestamp;
        long after = Stopwatch.GetTimestamp();
        Assert.InRange(game, before, after);
        Assert.InRange(GameClock.UtcNow, DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
        Assert.Equal(TimeSpan.FromSeconds(90), GameClock.ToReal(TimeSpan.FromSeconds(90)));
    }

    [Fact]
    public void Only_the_tests_change_the_speed_of_the_game_clock()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "VoyageCentury.sln"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("repository root not found");
        string clock = Path.Combine(root, "src", "OpenVCO.Protocol", "GameClock.cs");
        var offenders = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(path => !string.Equals(Path.GetFullPath(path), Path.GetFullPath(clock), StringComparison.OrdinalIgnoreCase))
            .Where(path => File.ReadAllText(path) is var text && (text.Contains("GameClock.SetSpeed") || text.Contains("GameClock.Faster") || text.Contains("GameClock.Advance")))
            .Select(path => Path.GetRelativePath(root, path))
            .ToList();
        Assert.True(offenders.Count == 0, "production code changes the game clock: " + string.Join(", ", offenders));
    }
}
