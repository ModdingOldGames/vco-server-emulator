namespace VoyageCentury.Core.Persistence;

public sealed partial class AccountRecord
{
    /// <summary>
    /// What a program must know to keep everything in this record. Raised when an older program would lose something by reading and
    /// saving the file; a program that finds a higher number than its own does not start (AccountRepository). Numbers above 0
    /// come from later versions.
    /// </summary>
    public const int CurrentSave = 0;
    public int SaveVersion { get; set; } = CurrentSave;
}

/// <summary>The world was saved by a newer program, which this one would damage.</summary>
public sealed class NewerSaveException() : InvalidOperationException(Words)
{
    public const string Words = "Saved by a newer version of the game. Please install that version again. Nothing was changed.";
}
