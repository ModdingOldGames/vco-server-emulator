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
}
