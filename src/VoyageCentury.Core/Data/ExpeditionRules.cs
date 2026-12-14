namespace VoyageCentury.Core.Data;

public enum ExplorationEvent
{
    Progress, Injury, Missing, Fight, Animals, Provisions, Fish, Recruits, Damage, Trail, Rescue
}

/// <summary>Shared by sessions and the population. Events from 17173/52PK 2005, 4Gamer 2007
/// and StrategyWiki. Frequencies, bonus stacking and the speed curve are estimates.</summary>
public static class ExpeditionRules
{
    public const int Steps = 10;
    public const string Compass = "IDName00004404", Ring = "EspRes000419", Necklace = "EspRes000420";
    public const string HighKit = "IDName00004701", Fish = "IDName00003422";
    // The 2005 grade-ten diary describes a tier-9 axe. Substitute the corresponding 0.70 fighter model.
    public const string RescueGift = "IDName00000471";
    public const int RescueSilver = 35000, RescueKits = 6;

    public static int Seconds(int basis, int grade, int sailors)
    {
        double crew = Math.Max(1, sailors);
        double factor = (0.53 + 0.08 * grade + 0.015 * grade * grade) / Math.Pow(crew / 5, 0.26);
        return Math.Max(5, (int)Math.Round(Math.Clamp(basis, 5, 600) * factor));
    }

    // The 0.70 handbook separates time from odds. Only the surviving party, proximity and
    // equipment matter for the final roll. Estimate first-try odds near 30% at grade ten.
    public static int Chance(int grade, float offset, bool clue, bool compass, bool ring, bool necklace)
    {
        double accuracy = Math.Clamp(1 - Math.Max(0, offset - 3) / 22, 0, 1);
        double baseChance = 92 - 7 * (grade - 1) + (clue ? 6 : 0);
        return Math.Clamp((int)Math.Round(accuracy * baseChance *
            (1 + (compass ? 0.5 : 0) + (ring ? 0.05 : 0) + (necklace ? 0.05 : 0))), 0, 98);
    }

    public static ExplorationEvent Incident(int grade, int roll)
    {
        if (grade == 10 && roll < 3) return ExplorationEvent.Rescue;
        int hazard = 24 + 3 * grade * grade;
        if (roll < hazard) return (roll % 5) switch
        {
            0 => ExplorationEvent.Missing, 1 => ExplorationEvent.Fight,
            2 => ExplorationEvent.Animals, _ => ExplorationEvent.Injury
        };
        return (roll - hazard) switch
        {
            < 28 => ExplorationEvent.Provisions, < 43 => ExplorationEvent.Fish,
            < 62 => ExplorationEvent.Recruits, < 80 => ExplorationEvent.Damage,
            < 141 => ExplorationEvent.Trail, _ => ExplorationEvent.Progress
        };
    }

    public static int Casualties(int exposed, int grade, int protection, int severity)
    {
        double loss = exposed * (grade + 1) * Math.Clamp(severity, 1, 3) / 100d;
        return Math.Min(exposed, Math.Max(1, (int)Math.Round(loss * (100 - Math.Clamp(protection, 0, 80)) / 100d)));
    }

    public static int Supplies(DiscoveryDefinition d, float offset) =>
        offset > 8 ? 12 : d.PilotTier ? 215 : d.Grade switch { 1 => 108, 2 => 195, _ => 215 + 20 * (d.Grade - 3) };
}
