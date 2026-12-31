namespace VoyageCentury.Core.Persistence;

/// <summary>One achievement step a captain has (docs/design/achievements.md section 9).</summary>
public sealed class AchievedStep
{
    /// <summary>The day it was done (yyyy-MM-dd); empty for a deed that is older than the system.</summary>
    public string Day { get; set; } = "";
    /// <summary>Credited from what an older save proves, not earned while the system was there.</summary>
    public bool Old { get; set; }
    /// <summary>The captain has not been told yet: the notice waits, or the game was closed before it came.</summary>
    public bool New { get; set; }
    /// <summary>What was paid for it (0 for an old deed: those were paid together).</summary>
    public long Exp { get; set; }
    public long Silver { get; set; }
}

public sealed partial class CharacterRecord
{
    /// <summary>The version of the achievement list this record was credited for (AchievementBook.CurrentVersion). A new record
    /// starts current; a saved one without the field is from before the system (OnDeserializing sets 0) and is credited once.</summary>
    public int AchievementsVersion { get; set; } = Data.AchievementBook.CurrentVersion;
    /// <summary>Counters no other field keeps, by name ("kill", "boarding", "strongest").</summary>
    public Dictionary<string, long> Deeds { get; set; } = [];
    /// <summary>Different things met, by name ("places", "species"), each once.</summary>
    public Dictionary<string, SortedSet<string>> DeedSets { get; set; } = [];
    /// <summary>Steps done: "sea.sunk.3" is the third step of sea.sunk.</summary>
    public Dictionary<string, AchievedStep> Achieved { get; set; } = [];
    /// <summary>What was paid at once for the deeds an older save proved.</summary>
    public long OldDeedsExp { get; set; }
    public long OldDeedsSilver { get; set; }
    /// <summary>The port the ship last sailed from (scene), until she lands: a voyage goes to another one.</summary>
    public int SailedFrom { get; set; }
}
