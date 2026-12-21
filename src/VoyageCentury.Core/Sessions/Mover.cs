using System.Diagnostics;

namespace VoyageCentury.Core.Sessions;

public sealed class Mover
{
    private float _startX;
    private float _startZ;
    private long _startedAt;
    private float _startHeading;

    public Mover(float x, float z, float speed, int heading = 0, int turnRate = 0)
    {
        _startX = DestinationX = x;
        _startZ = DestinationZ = z;
        Speed = speed;
        Heading = heading;
        _startHeading = heading;
        TurnRate = turnRate;
        _startedAt = GameClock.Timestamp;
    }

    public float DestinationX { get; private set; }

    public float DestinationZ { get; private set; }

    public float Speed { get; set; }

    public int Heading { get; private set; }

    public int TurnRate { get; set; }

    /// <summary>The wire's signed TURN of the current leg: the rate of turn, negative when the bow swings to port (heading
    /// decreasing), 0 on a straight leg (the original client then keeps its last rate and rights the ship).</summary>
    public int Turn { get; private set; }

    /// <summary>The current leg is a chord of a manoeuvre (<see cref="ShipManeuver"/>).</summary>
    public bool Manoeuvring { get; private set; }

    /// <summary>Speed the ship has through the water now: the leg's speed while under way, 0 once she has arrived.</summary>
    public float SpeedNow
    {
        get
        {
            (float x, float z) = Now();
            return MathF.Abs(x - DestinationX) > 0.01f || MathF.Abs(z - DestinationZ) > 0.01f ? Speed : 0f;
        }
    }

    public (float X, float Z) Now() => At(GameClock.Timestamp);

    private (float X, float Z) At(long timestamp)
    {
        float dx = DestinationX - _startX;
        float dz = DestinationZ - _startZ;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance < 1e-6f) return (DestinationX, DestinationZ);
        float elapsed = MathF.Max(0f, (float)((timestamp - _startedAt) / (double)GameClock.Frequency));
        float fraction = MathF.Min(1f, elapsed * Speed / distance);
        return (_startX + dx * fraction, _startZ + dz * fraction);
    }

    /// <summary>When the current leg ends (GameClock timestamp).</summary>
    private long EndTimestamp
    {
        get
        {
            float dx = DestinationX - _startX, dz = DestinationZ - _startZ;
            float seconds = MathF.Sqrt(dx * dx + dz * dz) / MathF.Max(1e-3f, Speed);
            return _startedAt + (long)(Math.Min(seconds, 1e6) * GameClock.Frequency);
        }
    }

    /// <summary>Seconds until the current leg ends (0 once it has).</summary>
    public float SecondsLeft => MathF.Max(0f, (float)((EndTimestamp - GameClock.Timestamp) / (double)GameClock.Frequency));

    public int HeadingNow()
    {
        if (TurnRate <= 0) return Heading;
        float difference = Wrap(Heading - _startHeading);
        float turned = TurnRate * MathF.Max(0f, (float)((GameClock.Timestamp - _startedAt) / (double)GameClock.Frequency));
        if (turned >= MathF.Abs(difference)) return Heading;
        float heading = _startHeading + MathF.Sign(difference) * turned;
        return ((int)MathF.Round(heading) % 3600 + 3600) % 3600;
    }

    /// <summary>Turns on the spot to face a point (a worker at the tree or rock he works): the next placement carries it.</summary>
    public void Face(float x, float z)
    {
        (float nowX, float nowZ) = Now();
        float dx = x - nowX;
        float dz = z - nowZ;
        if (dx * dx + dz * dz <= 1e-6f) return;
        double tenths = Math.Atan2(dx, dz) * 1800.0 / Math.PI;
        Heading = (int)Math.Round(tenths < 0 ? tenths + 3600.0 : tenths) % 3600;
        _startHeading = Heading;
    }

    public (float X, float Z) MoveTo(float x, float z)
    {
        int heading = HeadingNow();
        (_startX, _startZ) = Now();
        _startHeading = heading;
        float dx = x - _startX;
        float dz = z - _startZ;
        if (dx * dx + dz * dz > 1e-6f)
        {
            double tenths = Math.Atan2(dx, dz) * 1800.0 / Math.PI;
            Heading = (int)Math.Round(tenths < 0 ? tenths + 3600.0 : tenths) % 3600;
        }
        else
        {
            Heading = heading;
        }
        DestinationX = x;
        DestinationZ = z;
        _startedAt = GameClock.Timestamp;
        Manoeuvring = false;
        Turn = ShipManeuver.TurnSign(heading, Heading) * Math.Max(0, TurnRate);
        return (_startX, _startZ);
    }

    /// <summary>
    /// Starts one chord of a manoeuvre. A chord that follows the previous one (chained, the previous leg has ended) starts
    /// when that leg ended, so the ship's dead reckoning runs on without the pause of the timer that sends the next leg;
    /// otherwise it starts now from where the ship is. Returns where the ship is now (the 0x2a start point).
    /// </summary>
    public (float X, float Z) Begin(ManeuverLeg leg, bool chained)
    {
        long now = GameClock.Timestamp;
        long start = now;
        if (chained)
        {
            // the next chord is sent a moment before the last one ends: it starts when the last one ends. When the timer
            // wakes late (a busy machine), it starts now from the last one's end: the clients have stood there since,
            // and a start at the end put the ship that far along the new chord, a jump at every late chord (up to
            // 1.2 m on a loaded test run, ShipManoeuvreTests "chord 18 starts 1,23 from the end of the last").
            long end = EndTimestamp;
            if (Math.Abs(now - end) < GameClock.Frequency) start = Math.Max(end, now);
        }
        _startX = leg.FromX;
        _startZ = leg.FromZ;
        DestinationX = leg.ToX;
        DestinationZ = leg.ToZ;
        Speed = leg.Speed;
        _startHeading = leg.StartHeading;
        Heading = leg.EndHeading;
        if (leg.Turn != 0) TurnRate = Math.Abs(leg.Turn);
        Turn = leg.Turn;
        Manoeuvring = true;
        _startedAt = start;
        return At(now);
    }

    private static float Wrap(float tenths)
    {
        tenths %= 3600f;
        if (tenths > 1800f) tenths -= 3600f;
        if (tenths <= -1800f) tenths += 3600f;
        return tenths;
    }
}
