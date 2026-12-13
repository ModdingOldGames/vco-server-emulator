namespace VoyageCentury.Core.Persistence;

public interface IAccountBackend
{
    Dictionary<string, AccountRecord> Load();

    void Save(Dictionary<string, AccountRecord> accounts);

    /// <summary>Keeps a copy of the stored accounts before a migration rewrites them (tag names the copy).</summary>
    void Backup(string tag)
    {
    }
}
