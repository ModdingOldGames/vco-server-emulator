using OpenVCO.Protocol;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Shifts the game clock (<see cref="GameClock"/>) between real time and a fast gear: fast while the test's character is
/// only under way (walking, sailing, waiting out a timer), real time as soon as it stops to talk, trade or change scene, so
/// every request still gets its reply within the game's own timeouts. Back to real time when disposed.
/// <para>
/// Long simulations (world-map voyages, crop growth, bot routines) then take a fraction of their wall time with the same
/// game logic and the same assertions: the server, the headless client and the bots all read the same clock.
/// </para>
/// </summary>
public sealed class ClockGear : IDisposable
{
    private readonly double _fast;
    private readonly Func<bool> _cruising;
    private bool _disposed;

    public ClockGear(double fast, Func<bool> cruising)
    {
        _fast = fast;
        _cruising = cruising;
        Shift();
    }

    /// <summary>Fast while the client's own character or ship is under way, or while <paramref name="also"/> holds (a
    /// timer the test waits out, say).</summary>
    public static ClockGear WhileMoving(OpenVCO.Client.GameClient client, double fast = 20, Func<bool>? also = null)
        => new(fast, () => client.World.Self.IsMoving(OpenVCO.Client.GameClient.Now) || also?.Invoke() == true);

    /// <summary>Call from the test's drive loop: picks the gear for what the character is doing now.</summary>
    public void Shift()
    {
        if (_disposed) return;
        bool cruising;
        try
        {
            cruising = _cruising();
        }
        catch (InvalidOperationException)
        {
            cruising = false;
        }
        double speed = cruising ? _fast : 1.0;
        if (GameClock.Speed != speed) GameClock.SetSpeed(speed);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (GameClock.Speed != 1.0) GameClock.SetSpeed(1.0);
    }
}

/// <summary>Waits measured on the game clock (<see cref="GameClock"/>).</summary>
public static class GameWait
{
    /// <summary>
    /// Like <see cref="OpenVCO.Client.GameClient.PumpUntilAsync"/>, but the timeout is game time and the game clock runs
    /// <paramref name="fast"/> times faster while the client's character or ship is under way (a voyage, a long walk).
    /// </summary>
    public static async Task<bool> PumpUntilUnderWayAsync(this OpenVCO.Client.GameClient client, Func<bool> condition, TimeSpan timeout, double fast = 20)
    {
        using ClockGear gear = ClockGear.WhileMoving(client, fast);
        long deadline = GameClock.TickCount64 + (long)timeout.TotalMilliseconds;
        while (true)
        {
            client.Pump();
            if (condition()) return true;
            if (GameClock.TickCount64 >= deadline) return false;
            gear.Shift();
            await Task.Delay(5);
        }
    }

    /// <summary>Polls a condition until it holds or a span of game time passes.</summary>
    public static async Task<bool> UntilAsync(Func<bool> condition, TimeSpan timeout, int pollMilliseconds = 250)
    {
        long deadline = GameClock.TickCount64 + (long)timeout.TotalMilliseconds;
        while (GameClock.TickCount64 < deadline)
        {
            if (condition()) return true;
            await GameClock.Delay(pollMilliseconds);
        }
        return condition();
    }

    /// <summary>A cancellation that fires after a span of game time.</summary>
    public static CancellationTokenSource Timeout(TimeSpan game) => new(game, VoyageCentury.Core.Hosting.GameTimeProvider.Instance);

    /// <summary>Pumps for a span of game time.</summary>
    public static async Task PumpForAsync(this OpenVCO.Client.GameClient client, TimeSpan game)
    {
        long end = GameClock.TickCount64 + (long)game.TotalMilliseconds;
        do
        {
            client.Pump();
            await GameClock.Delay(TimeSpan.FromMilliseconds(Math.Min(15, Math.Max(1, end - GameClock.TickCount64))));
        }
        while (GameClock.TickCount64 < end);
        client.Pump();
    }
}
