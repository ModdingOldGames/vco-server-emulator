using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The ship in a sea storm (SeaWorld.Storms takes her into the storm scene; StormRules has the sources): every few seconds
/// hull and sail lose durability and sailors may be wounded. At anchor she loses far less, nobody is hurt and she cannot sink.
/// One course held for a few minutes, waiting at anchor or the Leave button brings her back to the chart. Nothing happens
/// before the scene has loaded, and nothing at all while the captain is logged out.
/// </summary>
public sealed partial class ClientSession
{
    private long _stormEnteredAt, _stormLoadedAt, _stormNextTick;
    private int _stormSteadySeconds, _stormStillSeconds, _stormCourse = -1;
    private bool _stormLessonTold, _stormGuarded;
    // what this storm has taught beyond the ordinary: paid when she is out of it (EndStorm)
    private long _stormVoyageBonus, _stormMoveBonus;

    public bool InStorm => Sea.InStormScene(this);

    public StormRules StormRule => Sea.Data.Rules.Storm;

    private bool ShipUnderWay => Mover!.SpeedNow > 0f || RouteLegsLeft > 0;

    public void WarnOfStorm(float dx, float dz)
        => SystemMessage($"Dark clouds and lightning gather to the {Compass(dx, dz)}! Keep away from the storm, or it will engulf your ship.",
            SystemMessageKind.Prompt);

    /// <summary>The ship has come into the storm scene.</summary>
    public void EnterStorm()
    {
        EndStorm();
        _stormGuarded = MermaidForfeits;
        _stormEnteredAt = GameClock.TickCount64;
        _stormLoadedAt = _stormNextTick = 0;
        _stormSteadySeconds = _stormStillSeconds = 0;
        _stormCourse = -1;
        _stormLessonTold = false;
        TellStorm();
    }

    /// <summary>0x0f in the storm scene: the storm begins, and the advice again (sent while the client was loading it is lost).</summary>
    public void OnStormLoaded()
    {
        if (!InStorm || _stormLoadedAt != 0) return;
        StartStorm();
        TellStorm();
    }

    private void StartStorm()
    {
        _stormLoadedAt = GameClock.TickCount64;
        _stormNextTick = _stormLoadedAt + Math.Max(1, StormRule.TickSeconds) * 1000L;
    }

    private void TellStorm()
    {
        StormRules rules = StormRule;
        if (_stormGuarded) SystemMessage(MermaidStormNote, SystemMessageKind.Prompt);
        else SystemMessage("Your ship is caught in a storm! Drop anchor: at anchor she takes far less damage and cannot sink.", SystemMessageKind.Prompt);
        SystemMessage($"To get out, hold one course for {rules.EscapeSailSeconds / 60} minutes, wait {rules.EscapeAnchorSeconds / 60} minutes at anchor, or press Leave after {rules.LeaveSeconds} seconds.",
            SystemMessageKind.System);
        TellStormLesson();
    }

    /// <summary>Says so when this storm raises no experience (once a storm, twice at most with the loading).</summary>
    private void TellStormLesson()
    {
        int wait = Sea.StormLessonWait(this, SeaWorld.Now);
        if (wait == 0 || _stormGuarded) return;
        _stormLessonTold = true;
        SystemMessage($"No more extra voyage experience from storms for {(wait + 59) / 60} minutes.", SystemMessageKind.System);
    }

    private bool MermaidForfeits => MermaidGuards && StormRule.MermaidForfeitsReward;

    private const string MermaidStormNote = "The Sea Mermaid keeps this storm off your ship. It brings no extra Voyage EXP, even if you take her down now.";

    /// <summary>The Sea Mermaid is up in this storm: it is hers to the end, and what it taught beyond the ordinary is forfeit.</summary>
    private void GuardStorm()
    {
        if (_stormGuarded || !MermaidForfeits) return;
        _stormGuarded = true;
        _stormVoyageBonus = _stormMoveBonus = 0;
        SystemMessage(MermaidStormNote, SystemMessageKind.Prompt);
    }

    /// <summary>The ship is out of the storm, sunk and brought home, or her captain logs out: pays what the storm taught beyond the
    /// ordinary. True when he came through it without the Sea Mermaid.</summary>
    public bool EndStorm()
    {
        (long voyage, long move) = (_stormVoyageBonus, _stormMoveBonus);
        _stormVoyageBonus = _stormMoveBonus = 0;
        if (_stormGuarded) return false;
        if (voyage > 0)
        {
            SystemMessage($"The storm taught your crew something: {voyage} extra Voyage EXP.", SystemMessageKind.System);
            GainSkillExperience("SKILL_NAVIGATE", voyage);
        }
        if (move > 0) GainShipExperience(ShipAttribute.Move, move);
        return true;
    }

    /// <summary>Seconds until the Leave button works.</summary>
    public int StormLeaveWait(long now)
    {
        if (_stormLoadedAt == 0) return StormRule.LeaveSeconds;
        long left = StormRule.LeaveSeconds * 1000L - (now - _stormLoadedAt);
        return left <= 0 ? 0 : (int)((left + 999) / 1000);
    }

    /// <summary>Once a second (TickSecond).</summary>
    private void TickStorm()
    {
        if (!InStorm)
        {
            if (_stormVoyageBonus > 0 || _stormMoveBonus > 0) EndStorm();
            return;
        }
        if (SeaSunk || Mover == null) return;
        GuardStorm();
        StormRules rules = StormRule;
        long now = GameClock.TickCount64;
        if (_stormLoadedAt == 0)
        {
            if (now - _stormEnteredAt < rules.LoadGraceSeconds * 1000L) return;
            StartStorm();
        }
        bool moving = ShipUnderWay;
        if (moving)
        {
            _stormStillSeconds = 0;
            int course = Mover.HeadingNow();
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
            Sea.LeaveStorm(this, "You sail out of the storm. The sea calms down.");
            return;
        }
        if (_stormStillSeconds >= rules.EscapeAnchorSeconds)
        {
            Sea.LeaveStorm(this, "The storm has blown over.");
            return;
        }
        if (now < _stormNextTick) return;
        _stormNextTick = now + Math.Max(1, rules.TickSeconds) * 1000L;
        if (MermaidGuards) return;
        BatterInStorm(anchored: !moving);
    }

    /// <summary>One blow of the storm. At anchor it never takes the last of the hull.</summary>
    public void BatterInStorm(bool anchored)
    {
        StormRules rules = StormRule;
        EnsureShipState();
        float share = anchored ? rules.AnchoredDamagePercent / 100f : 1f;
        // the figurehead's "Withstand storm damage" (Stormproof) keeps its percent of the battering off hull and sails
        share *= (100 - StormResistPercent) / 100f;
        int hullLoss = Math.Max(1, (int)MathF.Round(ShipHullMax * rules.HullPercentPerTick / 100f * share));
        int sailLoss = Math.Max(1, (int)MathF.Round(FleetSailMax * rules.SailPercentPerTick / 100f * share));
        SetShipSail(ShipSail - sailLoss);
        if (!anchored && Character.Sailors > 0 && Random.Shared.NextDouble() * 100.0 < rules.WoundChancePercent * share)
        {
            SetSailors(Character.Sailors - 1, Character.SailorsWounded + 1);
            SystemMessage("A sailor is hurt by the storm.", SystemMessageKind.Prompt);
        }
        if (anchored) hullLoss = Math.Min(hullLoss, Math.Max(0, ShipHull - 1));
        if (hullLoss == 0) return;
        if (ShipHull - hullLoss <= 0)
        {
            Log.Info(Tag, $"{Name} is lost in a storm");
            LoseShip("storm");
            return;
        }
        SetShipHull(ShipHull - hullLoss);
    }
}
