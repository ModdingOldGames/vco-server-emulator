using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// When the early warning of low provisions stands (ours, 2027-01-01; 0.70 warns below three "days" of the ship sheet, which
/// is two minutes at full sail). It begins LowProvisionMinutes before the food runs out at the present consumption. A ship whose
/// full hold of food does not last long is warned from a part of it (LowProvisionHoldPart), else the warning would never go out.
/// It ends only once the food lasts LowProvisionMarginPercent longer than that for LowProvisionCalmSeconds, so that a change of
/// the sails or a short stop does not make the icon flicker.
/// </summary>
public sealed class ProvisionWatch
{
    private long _calmSince = -1;
    private bool _told;

    public bool On { get; private set; }

    /// <summary>A new leg of the voyage: the captain is in port.</summary>
    public void InPort()
    {
        On = false;
        _told = false;
        _calmSince = -1;
    }

    /// <summary>Minutes before the end at which the warning begins, for a ship whose full hold of food lasts <paramref name="fullHold"/> minutes.</summary>
    public static double Begins(ShipRules rules, double fullHold)
        => Math.Min(rules.LowProvisionMinutes, fullHold / Math.Max(1, rules.LowProvisionHoldPart));

    /// <summary>One look at the food: minutes it and a full hold last now, and whether 0.70's own threshold is reached. True when the
    /// captain is to be told in the chat: the first time on this leg.</summary>
    public bool Look(ShipRules rules, double minutes, double fullHold, bool original, long now)
    {
        double begins = Begins(rules, fullHold);
        if (original || minutes < begins)
        {
            _calmSince = -1;
            On = true;
        }
        else if (On)
        {
            if (minutes < begins * (100 + Math.Max(0, rules.LowProvisionMarginPercent)) / 100.0) _calmSince = -1;
            else if (_calmSince < 0) _calmSince = now;
            else if (now - _calmSince >= 1000L * rules.LowProvisionCalmSeconds) On = false;
        }
        if (!On || _told || minutes <= 0) return false;
        return _told = true;
    }
}
