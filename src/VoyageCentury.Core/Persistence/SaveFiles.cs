using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Persistence;

/// <summary>A save file that stops the start: the server must not go on as if it were empty. The message is for the player.</summary>
public sealed class SaveFileException(string file, bool damaged, string message, Exception? inner = null) : Exception(message, inner)
{
    public string File { get; } = file;
    /// <summary>False: another program holds the file, it is whole as far as anybody knows. True: its content is broken.</summary>
    public bool Damaged { get; } = damaged;
}

/// <summary>
/// The files of a world at the start (docs/hosting-and-bots.md "Save files"). All of them are read before anything is loaded:
/// one that another program holds is waited for, and if it stays held the server does not start. It is never replaced, renamed
/// or taken for empty.
/// </summary>
public static class SaveFiles
{
    public static IReadOnlyList<string> Of(EmulatorSettings settings)
    {
        string guilds = settings.Resolve(settings.GuildsFile);
        string Beside(string name) => Path.Combine(Path.GetDirectoryName(guilds) ?? ".", name);
        string accounts = settings.Resolve(settings.AccountsFile), legacy = settings.Resolve(settings.LegacyCharactersFile);
        return
        [
            // the characters of the first versions are read only when there is no accounts file yet
            accounts, .. File.Exists(accounts) ? Array.Empty<string>() : [legacy], guilds, Beside("systems070.json"),
            Beside("colonies.json"), Beside("crops.json"), Beside("ground-items.json"), Beside("market.json"),
            Path.IsPathRooted(settings.Population.File) ? settings.Population.File : Beside(settings.Population.File),
        ];
    }

    /// <summary>Reads them all or throws <see cref="SaveFileException"/>.</summary>
    public static void Prepare(EmulatorSettings settings, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<string> files = Of(settings);
        AtomicFile.Prepare(files, cancellationToken);
        foreach (string file in files) TellKept(file);
    }

    /// <summary>
    /// The content of a save file: a new one when there is no file, null when its content is broken. The broken file is kept as
    /// "name.unreadable-date" before the next save writes a new one in its place.
    /// </summary>
    public static T? Load<T>(string path, JsonSerializerOptions options, string tag) where T : class, new()
    {
        if (AtomicFile.Read(path) is not { } saved) return new T();
        string why = "it holds nothing";
        try
        {
            if (JsonSerializer.Deserialize<T>(saved, options) is { } store) return store;
        }
        catch (JsonException exception)
        {
            why = exception.Message;
        }
        Log.Error(tag, $"{Path.GetFileName(path)} is damaged ({why}). The server goes on without it; the file is kept as {Path.GetFileName(path)}.unreadable-<date>.");
        AtomicFile.Keep(path);
        return null;
    }

    /// <summary>0.3.0 took a file that was only held by another program for a broken one and went on empty. The old file is still
    /// there; a whole one is named here with the way back. Nothing is done by itself: both may hold something of the player's.</summary>
    private static void TellKept(string file)
    {
        string? folder = Path.GetDirectoryName(Path.GetFullPath(file));
        if (folder == null || !Directory.Exists(folder)) return;
        string name = Path.GetFileName(file);
        foreach (string kept in Directory.GetFiles(folder, name + ".unreadable*").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                using FileStream stream = File.OpenRead(kept);
                using JsonDocument whole = JsonDocument.Parse(stream);
                if (whole.RootElement.ValueKind == JsonValueKind.Null) continue;
            }
            catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
            {
                continue;
            }
            string copy = Path.GetFileName(kept);
            Log.Warn("Save", $"An older {name} is kept in {folder} as {copy}, and it is whole. If something is missing in the game since then: " +
                             $"close the game and the server, copy the whole folder, rename {name} to {name}.aside and {copy} to {name}, and start again. " +
                             $"What was added since is only in the .aside file. If nothing is missing, move {copy} elsewhere and this line is gone.");
        }
    }
}
