using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Sea storms on the high seas (StormRules: IGG "Sea Storm" guide, 2009). While a captain sails a world map a storm may
/// gather ahead of him ("dark clouds and lightning": a warning with its direction); steering clear of it avoids it. Sailing
/// into it catches the ship: the scene state turns to the storm sky (WeatherType 5, gale wind; OpenVCO draws rain,
/// lightning and thunder), hull and sail lose durability and sailors are wounded every few seconds (less at anchor), the
/// ship can sink, and voyage experience runs faster. Sailing one course for a few minutes, or lying still for a while,
/// brings her out. Each captain has his own storm [server simplification: the storm is not shared with other ships].
/// </summary>
public sealed partial class ClientSession
{
    public enum StormPhase { None, Gathering, Caught }

    public StormPhase Storm { get; private set; }
    private float _stormX, _stormZ;
    private long _stormGatherUntil, _stormCalmUntil, _stormNextTick;
    private int _stormSteadySeconds, _stormStillSeconds, _stormCourse = -1;

    public bool InStorm => Storm == StormPhase.Caught;

    public StormRules StormRule => Sea.Data.Rules.Storm;

    /// <summary>Once a second at sea (TickSecond).</summary>
    private void TickStorm()
    {
        StormRules rules = StormRule;
        if (!OnOcean || SeaSunk || Mover == null || !rules.Enabled)
        {
            if (Storm != StormPhase.None) EndStorm(null);
            return;
        }
        long now = Environment.TickCount64;
        (float x, float z) = Mover.Now();
        bool moving = MathF.Abs(x - Mover.DestinationX) >= 0.01f || MathF.Abs(z - Mover.DestinationZ) >= 0.01f;
        switch (Storm)
        {
            case StormPhase.None:
                if (_stormCalmUntil == 0) _stormCalmUntil = now + rules.CalmSeconds * 1000L;
                if (!moving || now < _stormCalmUntil) return;
                if (Random.Shared.NextDouble() * 100.0 >= rules.ChancePercentPerMinute / 60.0) return;
                GatherStormAhead();
                return;
            case StormPhase.Gathering:
                if (SeaDistance(x, z, _stormX, _stormZ) <= rules.Radius)
                {
                    CatchInStorm();
                    return;
                }
                if (now >= _stormGatherUntil) EndStorm("The dark clouds break up: the storm has passed you by.");
                return;
            case StormPhase.Caught:
                int course = Mover.HeadingNow();
                if (moving)
                {
                    _stormStillSeconds = 0;
                    int turn = _stormCourse < 0 ? 0 : Math.Abs(((course - _stormCourse) % 3600 + 5400) % 3600 - 1800);
                    if (_stormCourse < 0 || turn > rules.SteadyCourseDegrees * 10)
                    {
                        _stormCourse = course;
                        _stormSteadySeconds = 0;
                    }
                    else _stormSteadySeconds++;
                }
                else
                {
                    _stormSteadySeconds = 0;
                    _stormCourse = -1;
                    _stormStillSeconds++;
                }
                if (_stormSteadySeconds >= rules.EscapeSailSeconds)
                {
                    EndStorm("You sail out of the storm. The sea calms down.");
                    return;
                }
                if (_stormStillSeconds >= rules.EscapeAnchorSeconds)
                {
                    EndStorm("The storm has blown over.");
                    return;
                }
                if (now < _stormNextTick) return;
                _stormNextTick = now + Math.Max(1, rules.TickSeconds) * 1000L;
                BatterInStorm(anchored: !moving);
                return;
        }
    }

    /// <summary>A storm gathers AheadDistance ahead of the ship, on the line to where she is sailing (her heading when she lies
    /// still: the heading can lag behind the course while she still turns onto it).</summary>
    public void GatherStormAhead()
    {
        (float x, float z) = Mover!.Now();
        float dx = Mover.DestinationX - x, dz = Mover.DestinationZ - z, length = MathF.Sqrt(dx * dx + dz * dz);
        if (length < 0.5f)
        {
            double heading = Mover.HeadingNow() * Math.PI / 1800.0;
            (dx, dz, length) = ((float)Math.Sin(heading), (float)Math.Cos(heading), 1f);
        }
        float ahead = StormRule.AheadDistance;
        GatherStorm(x + dx / length * ahead, z + dz / length * ahead);
    }

    /// <summary>A storm gathers at (x, z): the warning with its direction.</summary>
    public void GatherStorm(float x, float z)
    {
        StormRules rules = StormRule;
        (float sx, float sz) = Mover!.Now();
        Storm = StormPhase.Gathering;
        _stormX = x;
        _stormZ = z;
        _stormGatherUntil = Environment.TickCount64 + rules.GatherSeconds * 1000L;
        SystemMessage($"Dark clouds and lightning gather to the {Compass(x - sx, z - sz)}! Keep away from the storm, or it will engulf your ship.",
            SystemMessageKind.Prompt);
        Log.Info(Tag, $"{Name}: storm gathers at ({x:F0}, {z:F0}) in {Scene}");
    }

    /// <summary>The ship is caught: storm sky and wind, the battering starts.</summary>
    public void CatchInStorm()
    {
        Storm = StormPhase.Caught;
        _stormSteadySeconds = _stormStillSeconds = 0;
        _stormCourse = -1;
        _stormNextTick = Environment.TickCount64 + Math.Max(1, StormRule.TickSeconds) * 1000L;
        SendSceneState(Context.World.Time);
        SystemMessage("Your ship is caught in a storm! Hull and sails are battered and sailors may be hurt. Drop anchor to ride it out, "
            + "or hold one course for a few minutes to escape.", SystemMessageKind.System);
        Log.Info(Tag, $"{Name} is caught in a storm in {Scene}");
    }

    private void BatterInStorm(bool anchored)
    {
        StormRules rules = StormRule;
        EnsureShipState();
        float share = anchored ? rules.AnchoredDamagePercent / 100f : 1f;
        // the figurehead's "Withstand storm damage" (Stormproof) keeps its percent of the battering off hull and sails
        share *= (100 - StormResistPercent) / 100f;
        int hullLoss = Math.Max(1, (int)MathF.Round(ShipHullMax * rules.HullPercentPerTick / 100f * share));
        int sailLoss = Math.Max(1, (int)MathF.Round(FleetSailMax * rules.SailPercentPerTick / 100f * share));
        SetShipSail(ShipSail - sailLoss);
        if (Character.Sailors > 0 && Random.Shared.NextDouble() * 100.0 < rules.WoundChancePercent * share)
        {
            SetSailors(Character.Sailors - 1, Character.SailorsWounded + 1);
            SystemMessage("A sailor is hurt by the storm.", SystemMessageKind.Prompt);
        }
        if (ShipHull - hullLoss <= 0)
        {
            Storm = StormPhase.None;
            _stormCalmUntil = Environment.TickCount64 + rules.CalmSeconds * 1000L;
            LoseShip("storm");
            return;
        }
        SetShipHull(ShipHull - hullLoss);
    }

    /// <summary>The storm is over (message null: silently, e.g. on leaving the high seas).</summary>
    public void EndStorm(string? message)
    {
        bool caught = Storm == StormPhase.Caught;
        Storm = StormPhase.None;
        _stormCalmUntil = Environment.TickCount64 + StormRule.CalmSeconds * 1000L;
        if (caught && InWorld) SendSceneState(Context.World.Time);
        if (message != null) SystemMessage(message, SystemMessageKind.Prompt);
    }
}
