using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;

namespace VoyageCentury.Core.Localization;

/// <summary>
/// Records every text the server sends that the translation tables do not know, with how often it was sent (docs/i18n.md
/// "Finding untranslated text"). Off unless the environment variable OPENVCO_I18N_MISSING names a folder: then every
/// outgoing packet of an English session is also looked up in the German tables, and the misses are written to
/// server-&lt;process id&gt;.json there. Nothing sent changes. tools/i18n/missing.py reads the files.
/// </summary>
public static class MissingText
{
    private const int Most = 40000;

    private static readonly string? Folder = Environment.GetEnvironmentVariable("OPENVCO_I18N_MISSING") is { Length: > 0 } folder ? folder : null;
    private static readonly ConcurrentDictionary<string, int> Seen = new(StringComparer.Ordinal);
    private static readonly Timer? Writer = Folder == null ? null : Start();

    public static bool Enabled => Folder != null;

    /// <summary>The language whose tables stand for all five (they share their keys).</summary>
    public const string Language = "de";

    private static Timer Start()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Write();
        return new Timer(_ => Write(), null, 5000, 5000);
    }

    /// <summary>Looks a packet's text up, as for a German player.</summary>
    public static void Check(byte[] body, Translator text, Translator bots)
    {
        if (Writer == null) return;
        text.Missed ??= (english, template) => Add(template == null ? "text" : "part", english, template);
        bots.Missed ??= (english, template) => Add(template == null ? "chat" : "part", english, template);
        LocalizedPackets.Rewrite(body, text, bots);
        var report = text.Missed;
        text.Missed = null;
        string? script = LocalizedPackets.Unhandled(body, text);
        text.Missed = report;
        if (script != null) Add("script", script, null);
    }

    private static void Add(string kind, string english, string? template)
    {
        string key = kind + "\t" + english + "\t" + template;
        if (Seen.Count < Most || Seen.ContainsKey(key)) Seen.AddOrUpdate(key, 1, (_, n) => n + 1);
    }

    private static void Write()
    {
        try
        {
            Directory.CreateDirectory(Folder!);
            string path = Path.Combine(Folder!, "server-" + Environment.ProcessId + ".json");
            File.WriteAllText(path, JsonSerializer.Serialize(Seen.ToArray().ToDictionary(p => p.Key, p => p.Value)), new UTF8Encoding(false));
        }
        catch (IOException)
        {
            // the next write has everything again
        }
    }
}
