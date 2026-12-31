namespace VoyageCentury.Core.Persistence;

/// <summary>An overland expedition under way (docs/design/expeditions.md 11.2). It waits as long as it takes.</summary>
public sealed class OverlandRun
{
    public string Trip { get; set; } = "";
    public int Length { get; set; }
    public int Seed { get; set; }
    /// <summary>From 1.</summary>
    public int Stop { get; set; } = 1;
    public string Now { get; set; } = "";
    public bool Settled { get; set; }
    public bool Rested { get; set; }
    /// <summary>He has chosen the harder fight at the last stop of this run.</summary>
    public bool Hard { get; set; }
    /// <summary>The ways offered at the end of this stop; the same ones after a new login.</summary>
    public List<string> Offered { get; set; } = [];
    /// <summary>The encounters so far, without camps.</summary>
    public List<string> Been { get; set; } = [];
    /// <summary>Words learned on this run.</summary>
    public List<string> Said { get; set; } = [];
    /// <summary>Checks made at this stop, by page and answer: whether they worked. Never rolled again.</summary>
    public Dictionary<string, bool> Rolled { get; set; } = [];
    /// <summary>Pages of this stop whose deeds are done.</summary>
    public List<string> Did { get; set; } = [];
    /// <summary>Where the talk with each person of this stop stands.</summary>
    public Dictionary<string, string> Pages { get; set; } = [];
    public Dictionary<string, string> States { get; set; } = [];
    /// <summary>The fight that runs at this stop; it begins afresh after a new login.</summary>
    public string Fight { get; set; } = "";
    public long Silver { get; set; }
    public long Experience { get; set; }
    /// <summary>Steps walked past, without having settled anything: the finished road pays less by them.</summary>
    public int Past { get; set; }
    /// <summary>By name: what the last steps have already paid of the end (OverlandPay.Carry).</summary>
    public Dictionary<string, double> Carried { get; set; } = [];
    public List<string> Found { get; set; } = [];
    public long Began { get; set; }
    /// <summary>Fights since a skill of the gear was pressed, and whether it has been called to mind on this road.</summary>
    public int GearIdle { get; set; }
    public bool GearReminded { get; set; }
}

/// <summary>What a character has behind him in one country.</summary>
public sealed class OverlandPast
{
    public int Runs { get; set; }
    public int Treasures { get; set; }
    public List<string> Pieces { get; set; } = [];
    /// <summary>The encounters of the last two runs, last one first.</summary>
    public List<List<string>> Last { get; set; } = [];
    /// <summary>Encounters that have paid in full since the last expedition finished here (of a free trip: ever); a camp as "camp 5", by its step.</summary>
    public List<string> Learned { get; set; } = [];
    public string Ending { get; set; } = "";
    /// <summary>When the last run that has ended was begun (unix seconds): a task counts only runs begun after it was taken.</summary>
    public long Began { get; set; }
    /// <summary>Finds that had no room in the bag; the Waymaster keeps them.</summary>
    public Dictionary<string, int> Kept { get; set; } = [];
    /// <summary>Of those, the copies with points of their own (OverlandFinds.Copy).</summary>
    public List<ItemStack> KeptCopies { get; set; } = [];
    /// <summary>The longest road each piece came from, in stops: a longer one may bring a better copy.</summary>
    public Dictionary<string, int> Longest { get; set; } = [];
}

public sealed partial class CharacterRecord
{
    public OverlandRun? Overland { get; set; }
    public Dictionary<string, OverlandPast> OverlandDone { get; set; } = [];
}
