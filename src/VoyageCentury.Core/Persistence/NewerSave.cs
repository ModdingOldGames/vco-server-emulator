namespace VoyageCentury.Core.Persistence;

public sealed partial class AccountRecord
{
    /// <summary>
    /// What a program must know to keep everything in this record. Raise it once a release, when an older program would lose
    /// something by reading and saving the file; a program that finds a higher number than its own does not start
    /// (AccountRepository). 0: up to 0.3.2, or a saved record without the field. 1, 2026-12-28, the version after 0.3.2: docked
    /// ships carry their own set (OwnedShip.Gear), pack animals and their goods, achievements, expeditions. 2, 2027-01-01, 0.4.1: the
    /// fitted Sea Mermaid is in a field of her own (CharacterRecord.ShipMermaid), which 0.4.0 would drop at its first save. 0.4.0 also
    /// has no entry for the three ships between level 10 and 11 and forgets StarterCutSettled; a thrower in the hook's cell it would
    /// only move. The other files of a world (guilds, colonies, crops, market, bots) carry no number: they are read after this one,
    /// and have not changed since 0.4.0.
    /// </summary>
    public const int CurrentSave = 2;
    public int SaveVersion { get; set; } = CurrentSave;
}

/// <summary>The world was saved by a newer program, which this one would damage.</summary>
public sealed class NewerSaveException() : InvalidOperationException(Words)
{
    public const string Words = "Saved by a newer version of the game. Please install that version again. Nothing was changed.";
}
