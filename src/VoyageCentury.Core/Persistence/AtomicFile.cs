namespace VoyageCentury.Core.Persistence;

/// <summary>Writes a file beside its old version and swaps them, so a server ended in the middle of a save leaves the old
/// version whole. A half-written guilds.json loaded as "no guilds" and the next save made that final.</summary>
public static class AtomicFile
{
    public static void WriteAllText(string path, string text)
    {
        string? folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }
}
