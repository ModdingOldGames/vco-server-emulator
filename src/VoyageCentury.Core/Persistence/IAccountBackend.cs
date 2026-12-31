namespace VoyageCentury.Core.Persistence;

public interface IAccountBackend
{
    Dictionary<string, AccountRecord> Load();

    void Save(Dictionary<string, AccountRecord> accounts);

    /// <summary>Stores the accounts and the other save files that belong to the same moment (auction house, guilds, colonies).
    /// A store that can must write all or none: an article that went from a bag into the auction house is in exactly one.</summary>
    void Save(Dictionary<string, AccountRecord> accounts, IReadOnlyList<(string Path, string Text)> others)
    {
        foreach ((string path, string text) in others) AtomicFile.WriteAllText(path, text);
        Save(accounts);
    }

    /// <summary>Keeps a copy of the stored accounts before a migration rewrites them (tag names the copy).</summary>
    void Backup(string tag)
    {
    }

    /// <summary>As Backup, but only the first copy with this tag is made: it is never made again nor written over.</summary>
    void BackupOnce(string tag) => Backup(tag);
}

/// <summary>A backend that stores the accounts as a text: the text is made under the world lock (a consistent copy), the disk
/// is written after it is free again (AccountRepository.Capture / Write).</summary>
public interface ITextAccountBackend : IAccountBackend
{
    /// <summary>The accounts as the text <see cref="Write"/> stores.</summary>
    string Text(Dictionary<string, AccountRecord> accounts);

    /// <summary>Stores a text made by <see cref="Text"/> together with the other files of the same moment, all or none.</summary>
    void Write(string accounts, IReadOnlyList<(string Path, string Text)> others);
}
