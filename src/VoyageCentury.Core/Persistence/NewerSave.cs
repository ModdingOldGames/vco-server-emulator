namespace VoyageCentury.Core.Persistence;

public sealed partial class AccountRecord
{
    /// <summary>
    /// What a program must know to keep everything in this record. Raise it once a release, when an older program would lose
    /// something by reading and saving the file; a program that finds a higher number than its own does not start
    /// (AccountRepository). 0: up to 0.3.2, or a saved record without the field. 1, 2026-12-28, the version after 0.3.2: docked
    /// ships carry their own set (OwnedShip.Gear), pack animals and their goods, achievements, expeditions.
    /// </summary>
    public const int CurrentSave = 1;
    public int SaveVersion { get; set; } = CurrentSave;
}

/// <summary>The world was saved by a newer program, which this one would damage.</summary>
public sealed class NewerSaveException() : InvalidOperationException(Words)
{
    public const string Words = "Saved by a newer version of the game. Please install that version again. Nothing was changed.";
}
