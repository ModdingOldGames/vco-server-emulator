using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>Sitting on a chair, bench or stool (OpenVCO addition, docs/city-life.md "Seats"; <see cref="SeatBoard"/>).</summary>
public sealed partial class ClientSession
{
    /// <summary>How far (m) from a seat a player may sit down on it (the client walks him to its stand point first).</summary>
    public const float SeatReach = 3.5f;

    /// <summary>The seat the player sits on, or -1.</summary>
    public int SeatIndex { get; private set; } = -1;

    private SeatPlace? _seat;

    // Keep the first walking leg at the stand point while the sitter pushes
    // off the bench and steps into the aisle. Replacing the mover (teleport,
    // sitting again, etc.) makes the wait irrelevant.
    private Mover? _risingFromBench;
    private long _benchReadyAt;
    private long RiseRemaining => _risingFromBench == Mover && Mover != null
        ? Math.Max(0, _benchReadyAt - GameClock.TickCount64) : 0;

    /// <summary>Sits down on seat &lt;paramref name="index"/&gt; of the scene: the rest of AskSit (faster HP / SP recovery), placed
    /// on the seat facing its way. Returns null, or why not.</summary>
    public string? SitOnSeat(int index)
    {
        if (AtSea || Mover == null) return "This function cannot be used at sea.";
        if (Hp <= 0 || StallOpen) return "You cannot sit now.";
        SeatBoard board = SeatBoard.Of(Context);
        IReadOnlyList<SeatPlace> seats = board.Seats(Scene);
        if (index < 0 || index >= seats.Count) return "There is no seat there.";
        SeatPlace seat = seats[index];
        (float x, float z) = Mover.Now();
        if ((seat.X - x) * (seat.X - x) + (seat.Z - z) * (seat.Z - z) > SeatReach * SeatReach) return "That seat is too far away.";
        if (Resting) StopResting();
        if (!board.TryClaim(Scene, index, Name)) return "Someone is already sitting there.";
        StopAutoAttack();
        StopAutoGather();
        ClearRoute();
        _seat = seat;
        SeatIndex = index;
        DeedMet("seats", $"{Scene}:{index}");
        Mover = new Mover(seat.X, seat.Z, Mover.Speed, seat.Heading, 0);
        Resting = true;
        Send(ScenePackets.PlaceObject(OpenVCO.Protocol.ProtocolConstants.SelfObjectId, seat.X, Height, seat.Z, orient: seat.Heading), "(to the seat)");
        ToOthers(ScenePackets.PlaceObject(ObjectId, seat.X, Height, seat.Z, orient: seat.Heading), $"({Name} to a seat)");
        int sit = Context.Data.Actions.IndexOf("401");
        PlayAction(sit >= 0 ? sit : Math.Max(0, Context.Data.Actions.IndexOf("105")), "(sits down on a seat)");
        _ = Task.Run(async () =>
        {
            await GameClock.Delay(SitDownMilliseconds);
            lock (Context.World.Sync) HoldSitting();
        });
        return null;
    }

    /// <summary>Gets up from the seat: the claim goes and the player stands on the seat's open floor point.</summary>
    private void LeaveSeat()
    {
        if (_seat == null) return;
        SeatPlace seat = _seat;
        SeatBoard.Of(Context).Release(Scene, SeatIndex, Name);
        _seat = null;
        SeatIndex = -1;
        if (Mover == null || AtSea) return;
        Mover = new Mover(seat.StandX, seat.StandZ, Mover.Speed, Mover.HeadingNow(), Mover.TurnRate);
        if (seat.Kind == "bench" || seat.Kind.StartsWith("ledge", StringComparison.Ordinal))
        {
            _risingFromBench = Mover;
            _benchReadyAt = GameClock.TickCount64 + (seat.Kind == "bench" ? 1540 : 1900);
        }
    }
}
