namespace VoyageCentury.Core.Persistence;

/// <summary>0.70 dialog systems (docs/systems-070.md): work route, auto skills, captain fleet, sailor bar quiz.</summary>
public sealed partial class CharacterRecord
{
    /// <summary>Skill development route chosen in the client's SelectWork dialog (1-5; 0 = none).</summary>
    public int WorkRoute { get; set; }
    /// <summary>Auto-play skill slots (csAddAutoSkill): slot -> stunt key.</summary>
    public Dictionary<int, string> AutoSkills { get; set; } = [];
    /// <summary>Captain fleet (player group) the character belongs to ("" = none).</summary>
    public string FleetGroup { get; set; } = "";
    /// <summary>Pet bar order (property dictate): 0 follow, 1 attack, 2 defend.</summary>
    public int PetDictate { get; set; }
    /// <summary>One-key outfits (dlgChangeArm, client table OneKeySuit): 3 suits x 11 equipment slots, item keys ("" = empty).</summary>
    public List<string[]> Suits { get; set; } = [];
    public int QuizCorrect { get; set; }
    public int QuizAnswered { get; set; }
    /// <summary>Sailor bar quiz: the day (yyyy-MM-dd) of <see cref="QuizToday"/> and the questions answered on it (20 a day).</summary>
    public string QuizDay { get; set; } = "";
    public int QuizToday { get; set; }
    /// <summary>Sailor bar boat race: silver won in all (dlgSailorBar "Total Rank", table 23).</summary>
    public long BoatRaceWinnings { get; set; }
}
