namespace VoyageCentury.Core.Persistence;

/// <summary>One bounty or crafting order of a board (docs/design/bounty-boards.md): an offer of the day, or one the character
/// took. Everything the target needs is stored, so a relog or a server restart raises the same target again.</summary>
public sealed class Bounty
{
    public const string Open = "open", Taken = "taken", Ready = "ready";

    public int Id { get; set; }
    /// <summary>"land-0" ... "sea-2" (difficulty 0 easy, 1 medium, 2 hard) or "craft-SKILL_...".</summary>
    public string Slot { get; set; } = "";
    /// <summary>"land", "sea" or "craft".</summary>
    public string Kind { get; set; } = "";
    public int Difficulty { get; set; }
    public string State { get; set; } = Open;
    /// <summary>City group (scene / 1000) of the board that posted it.</summary>
    public int City { get; set; }
    /// <summary>The target's full name ("Harald the Red") and what it is ("Viking Axeman", "Peg Leg Raiding Ship").</summary>
    public string Name { get; set; } = "";
    public string Species { get; set; } = "";
    public string Trait { get; set; } = "";
    public string Story { get; set; } = "";
    public int Model { get; set; }
    public int Level { get; set; }

    // ---- where
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>One-way travel from the board the reward was reckoned with, seconds.</summary>
    public int TravelSeconds { get; set; }

    // ---- land target
    public int Hp { get; set; }
    public int Attack { get; set; }
    public int Defence { get; set; }
    public int Hit { get; set; }
    public int Dodge { get; set; }
    public int KillExp { get; set; }

    // ---- sea target
    public int Rank { get; set; }
    public string ShipKind { get; set; } = "";
    public string Prefix { get; set; } = "";
    public int HullPercent { get; set; } = 100;
    public int CannonsPercent { get; set; } = 100;
    public int SailorsPercent { get; set; } = 100;
    public int HitBonus { get; set; }
    /// <summary>The captain's own sail cloth and flag (0.70 texture ids), on the poster and at sea.</summary>
    public int SailCloth { get; set; }
    public int Flag { get; set; }

    // ---- crafting order
    public string Item { get; set; } = "";
    public int Amount { get; set; }

    // ---- reward, fixed when the offer is posted
    public string Skill { get; set; } = "";
    public long Experience { get; set; }
    public int Silver { get; set; }
    public long AcceptedAt { get; set; }
}

/// <summary>A city's sheets of one day.</summary>
public sealed class BountyBoardSheets
{
    public string Day { get; set; } = "";
    public List<Bounty> Sheets { get; set; } = [];
}

/// <summary>A land target a city's board named on a day.</summary>
public sealed class BountyPosted
{
    public string Day { get; set; } = "";
    public int City { get; set; }
    public string Species { get; set; } = "";
    public int Scene { get; set; }
}

/// <summary>What the bounty boards remember of a character.</summary>
public sealed class BountyLog
{
    public int Serial { get; set; }
    /// <summary>Highest fighting strength ever measured (level scale): taking gear off gives no easier target.</summary>
    public double LandPower { get; set; }
    /// <summary>The weapon the land rating was measured with (ClientSession.LandRating).</summary>
    public string LandWeapon { get; set; } = "";
    /// <summary>Day (yyyy-MM-dd) from which the ratings are measured anew after a reset or a demotion; empty when none is due.</summary>
    public string RemeasureOn { get; set; } = "";
    /// <summary>The best ship ever owned and its captain, each value at its highest.</summary>
    public int SeaHull { get; set; }
    public int SeaSailors { get; set; }
    public int SeaCannons { get; set; }
    public string SeaCannon { get; set; } = "";
    public int SeaCannonAttack { get; set; }
    public int SeaBattle { get; set; }
    public int CannonFight { get; set; }
    public Dictionary<int, BountyBoardSheets> Boards { get; set; } = [];
    /// <summary>The land targets the boards named in the last seven days: a board does not repeat itself within a week.</summary>
    public List<BountyPosted> Posted { get; set; } = [];
    public int Done { get; set; }
}

public sealed partial class CharacterRecord
{
    public BountyLog? Bounties { get; set; }
}
