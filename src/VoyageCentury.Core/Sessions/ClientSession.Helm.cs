using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The held helm (the left and right arrow keys at sea, command "Helm -1 / 0 / 1") [reborn-addition: the 0.70 client has no such
/// key]. While it is held the bow swings at the ship's own rate of turn, built up and dying away as in every manoeuvre; the
/// server sails it in chords of HelmChordSeconds, so the client only ever says which way the helm lies. A ship under way keeps
/// her way and sails on along the new heading; a ship that lies still turns where she lies and never gets under way by it.
/// The client repeats the word while the key is down: without it for HelmSilence the helm goes back amidships (a lost window
/// or connection must not leave her circling).
/// </summary>
public sealed partial class ClientSession
{
    private const float HelmStep = 0.05f, HelmChordSeconds = 0.3f;
    private const int HelmSilence = 1500;

    /// <summary>On the charts a click turns a ship at once. A held key needs a rate one can steer by: tenths of a degree a second
    /// for every ship [estimate].</summary>
    public const int ChartHelmRate = 450;

    private int _handSerial, _handSide;
    private long _handHeardAt;
    private double _handSwing;      // radians a second, + to starboard
    private float _handWay;         // her own way, without the wind
    private bool _handUnderWay, _atAnchor;

    /// <summary>The captain steers by hand: the keys are down, or the swing is still dying away.</summary>
    public bool SteeringByHand { get; private set; }

    private int _helmWord;
    private long _helmWordAt;

    public void SetHelm(int side)
    {
        side = Math.Sign(side);
        // a key just pressed, not one that is still down
        bool pressed = side != 0 && (side != _helmWord || GameClock.TickCount64 - _helmWordAt > HelmSilence);
        (_helmWord, _helmWordAt) = (side, GameClock.TickCount64);
        if (!InWorld || !AtSea || Mover == null || AwaitingReturn || SeaSunk || StallOpen)
        {
            EndHandHelm();
            return;
        }
        // a key pressed in a ram breaks the charge off, at once: unlike a click it cannot be the one that chose the target. A key
        // held down since before it does not, and nothing breaks the rebound or a grapple; it is heard again while it is held.
        if (HelmHeld && pressed && _ramStarted > 0) RamMissed(_helmSerial, "You break off the ram.");
        if (HelmHeld)
        {
            EndHandHelm();
            return;
        }
        _handHeardAt = GameClock.TickCount64;
        if (SteeringByHand)
        {
            if (side == _handSide) return;
            _handSide = side;
            SailByHand(++_handSerial, chained: false);
            return;
        }
        if (side == 0) return;

        // the helm is taken, as by a click on the sea: the ship is no longer turned for the guns, which fire on by themselves
        StopAutoAttack();
        StopAutoGather();
        OnSeaSteered();
        if (Resting) StopResting();
        _linkSerial++;
        if (SeaStance == SeaStancePursuit) StopPursuitChase();
        PotshotMoved();
        if (_discoveryExpedition != null) RecallDiscoveryParty(SearchInterrupted);

        bool moving = RouteLegsLeft > 0 || Mover.SecondsLeft > 0f;
        bool underWay = moving && !_atAnchor;
        float wind = Math.Clamp(WindSpeed(1f, Mover.HeadingNow()), 0.1f, 10f);
        float way = Mover.SpeedNow / wind;
        double swing = Mover is { Manoeuvring: true } && Mover.HeadingNow() != Mover.Heading ? Mover.Turn * Math.PI / 1800.0 : 0.0;
        bool anchored = _atAnchor;
        ClearRoute();
        _atAnchor = anchored;
        (_handUnderWay, _handWay, _handSwing, _handSide) = (underWay, way, swing, side);
        SteeringByHand = true;
        SailByHand(++_handSerial, chained: false);
    }

    /// <summary>Another order, a stunt or a new scene takes the helm (from ClearRoute).</summary>
    private void EndHandHelm()
    {
        if (!SteeringByHand) return;
        _handSerial++;
        _handSide = 0;
        SteeringByHand = false;
    }

    /// <summary>One chord: the bow towards the helm, the way towards what the sails give, both as ShipManeuver has them.</summary>
    private void SailByHand(int serial, bool chained)
    {
        if (serial != _handSerial || !SteeringByHand) return;
        if (!InWorld || !AtSea || Mover == null || AwaitingReturn || SeaSunk || HelmHeld)
        {
            EndHandHelm();
            return;
        }
        if (_handSide != 0 && GameClock.TickCount64 - _handHeardAt > HelmSilence) _handSide = 0;

        ManeuverSettings settings = ManoeuvreSettings();
        bool chart = OnOcean;
        double rate = (chart ? ChartHelmRate : settings.TurnRate) * Math.PI / 1800.0;
        double build = 3.0 / Math.Max(0.05, settings.TurnAccelerationSeconds), die = 3.0 / Math.Max(0.05, settings.TurnDecelerationSeconds);
        float gather = 3f / MathF.Max(0.05f, settings.AccelerationSeconds), lose = 3f / MathF.Max(0.05f, settings.DecelerationSeconds);

        (float x, float z) = chained ? (Mover.DestinationX, Mover.DestinationZ) : Mover.Now();
        int start = chained ? Mover.Heading : Mover.HeadingNow();
        if (_handSide == 0 && Math.Abs(_handSwing) < rate * 0.04)
        {
            HandHelmAmidships();
            return;
        }

        float cruise = settings.CruiseSpeed;
        // no water for her way ahead: she takes it off, and lying still she can always turn
        float wanted = _handUnderWay ? cruise : 0f;
        if (wanted > 0f && !WaterAhead(x, z, start, _handWay, settings)) wanted = 0f;

        ManeuverLeg Chord(float way, float aim, out float wayAfter, out double swingAfter)
        {
            double px = x, pz = z, th = start * Math.PI / 1800.0, w = _handSwing;
            float v = way;
            for (float t = 0f; t < HelmChordSeconds - 1e-3f; t += HelmStep)
            {
                double targetSwing = _handSide * rate;
                w += (targetSwing - w) * Math.Min(1.0, (targetSwing != 0 ? build : die) * HelmStep);
                if (chart) v = aim;
                else v += (aim - v) * MathF.Min(1f, (aim > v ? gather : lose) * HelmStep);
                if (aim <= 0f && v < 0.15f) v = 0f;
                double mid = th + w * HelmStep / 2.0;
                float ground = v * Math.Clamp(WindSpeed(1f, ShipManeuver.Tenths(mid)), 0.1f, 10f);
                px += Math.Sin(mid) * ground * HelmStep;
                pz += Math.Cos(mid) * ground * HelmStep;
                th += w * HelmStep;
            }
            (wayAfter, swingAfter) = (v, w);
            int end = ShipManeuver.Tenths(th);
            float length = MathF.Sqrt((float)((px - x) * (px - x) + (pz - z) * (pz - z)));
            double swung = th - start * Math.PI / 1800.0;
            int turn = ShipManeuver.TurnSign(start, end) == 0 ? 0 : Math.Sign(swung) * Math.Max(1, (int)Math.Round(Math.Abs(swung) * 1800.0 / Math.PI / HelmChordSeconds));
            return new ManeuverLeg(x, z, (float)px, (float)pz, length / HelmChordSeconds, start, end, turn);
        }

        ManeuverLeg chord = Chord(_handWay, wanted, out float after, out double swingNow);
        if (MovementGrid is { } grid && chord.Length > 0f && grid.IsWalkable(x, z) && !grid.LineOfSight(x, z, chord.ToX, chord.ToZ))
            chord = Chord(0f, 0f, out after, out swingNow);
        (_handWay, _handSwing) = (after, swingNow);
        if (chord.Length < 1e-3f) chord = chord with { ToX = x, ToZ = z, Speed = 0f };
        SailChord(chord, chained);

        double wait = chord.Speed > 0f ? Math.Clamp(Mover.SecondsLeft - ChordLead, 0.05f, HelmChordSeconds) : HelmChordSeconds;
        Sea.Later(wait, () => SailByHand(serial, chained: true));
    }

    /// <summary>Open water along the bow for the way she needs to stop in, and a little more.</summary>
    private bool WaterAhead(float x, float z, int heading, float way, ManeuverSettings settings)
    {
        if (MovementGrid is not { } grid || !grid.IsWalkable(x, z)) return true;
        double bow = heading * Math.PI / 1800.0;
        float reach = OnOcean ? MathF.Max(0.5f, way * 2f * HelmChordSeconds) : ShipManeuver.BrakingDistance(way, settings) + way * HelmChordSeconds + 4f;
        return grid.LineOfSight(x, z, x + (float)Math.Sin(bow) * reach, z + (float)Math.Cos(bow) * reach);
    }

    /// <summary>The swing has died away: a ship under way sails on along her bow until the anchor is cast, one at rest lies still.</summary>
    private void HandHelmAmidships()
    {
        bool underWay = _handUnderWay;
        EndHandHelm();
        if (!underWay) return;
        if (!SailAhead())
        {
            EndSailOn();
            CastAnchor();
            SystemMessage("Land lies ahead: the anchor is cast.", SystemMessageKind.Prompt);
            return;
        }
        if (!SailsOn) SetProperty("AutoDrive", 1);
        WatchSailOn(++_sailOnSerial, Scene);
    }
}
