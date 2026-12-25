using System.Collections.Concurrent;
using System.Text;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Localization;

/// <summary>
/// The server's text tables per language (docs/i18n.md). Loaded on first use of a language, in this order (later wins):
/// <list type="number">
/// <item>data/game/generated/i18n/&lt;lang&gt;/*.json: official text (0.70's own Chinese; tools/i18n/import_official.py);</item>
/// <item>for Chinese, the original NPC/quest text of the user's own 0.70 install (ini/window_template, ui_template), read
/// at run time like the English (Data/ClientText);</item>
/// <item>data/i18n/&lt;lang&gt;/*.json: the translations (machine-made, corrected by hand);</item>
/// <item>data/game/generated/i18n-own/&lt;lang&gt;/*.json: those of the published tables whose key is a hash, matched to the
/// player's own 0.70 files (OpenVCO.Formats.I18n.HiddenKey).</item>
/// </list>
/// Tables named strings.json and clienttext.json are keyed by the 0.70 keys; all others by the English text.
/// </summary>
public sealed class Localizer
{
    public const string Strings = "strings";
    public const string ClientTextTable = "clienttext";

    private static readonly ConcurrentDictionary<string, Localizer> ByRoot = new(StringComparer.OrdinalIgnoreCase);

    private readonly string _root;
    private readonly string _resourcePath;
    private readonly IReadOnlyDictionary<string, string> _englishStrings;
    private readonly ConcurrentDictionary<string, Lazy<Tables>> _languages = new();

    private Localizer(string root, string resourcePath, IReadOnlyDictionary<string, string> englishStrings)
    {
        _root = root;
        _resourcePath = resourcePath;
        _englishStrings = englishStrings;
    }

    /// <summary>The tables of a server (one per data root and client install; shared by servers started from the same tree).</summary>
    public static Localizer For(EmulatorSettings settings, IReadOnlyDictionary<string, string> englishStrings)
        => ByRoot.GetOrAdd(settings.Resolve(".") + "|" + settings.ResourcePath, _ => new Localizer(settings.Resolve("."), settings.ResourcePath, englishStrings));

    /// <summary>A localizer over an explicit data root (tests, tools).</summary>
    public static Localizer ForRoot(string root, string resourcePath, IReadOnlyDictionary<string, string> englishStrings)
        => new(root, resourcePath, englishStrings);

    /// <summary>The text of a language; English (an empty translator) for "en" and unknown codes.</summary>
    public Translator Of(string language) => TablesOf(language).All;

    /// <summary>Only the bots' phrases (and names): what bots say in chat is translated, players' own chat is not.</summary>
    public Translator BotsOf(string language) => TablesOf(language).Bots;

    private Tables TablesOf(string language)
    {
        string code = Languages.Normalize(language);
        return _languages.GetOrAdd(code, c => new Lazy<Tables>(() => Load(c))).Value;
    }

    private Tables Load(string code)
    {
        var all = new Translator(code);
        var bots = new Translator(code) { FromParts = false };
        if (code == Languages.English) return new Tables(all, bots);
        int files = 0;
        foreach (string folder in new[] { Path.Combine(_root, "data", "game", "generated", "i18n", code), "install", Path.Combine(_root, "data", "i18n", code),
            Path.Combine(_root, "data", "game", "generated", "i18n-own", code) })
        {
            if (folder == "install")
            {
                if (code == "zh") files += ChineseClientText(all);
                continue;
            }
            if (!Directory.Exists(folder)) continue;
            foreach (string file in Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name is "provenance" or TextFixes.GoodsTable) continue;   // goods descriptions are the client's own
                Dictionary<string, string> table;
                try
                {
                    table = FlatJson.Parse(File.ReadAllText(file, Encoding.UTF8));
                }
                catch (Exception exception) when (exception is IOException or FormatException)
                {
                    Log.Warn("I18n", $"{file}: {exception.Message}");
                    continue;
                }
                files++;
                if (name is Strings or ClientTextTable or HoverText.Table) all.AddKeyed(name, table);
                else
                {
                    all.AddTable(table);
                    if (name is "bots" or "names") bots.AddTable(table);
                }
            }
        }
        // machine translations of the keyed tables are kept by English text: give every key its text
        all.FillKeyed(Strings, _englishStrings);
        all.FillKeyed(ClientTextTable, ClientText.For(_resourcePath).Entries);
        // item, place and skill names inside sentences ("You buy 3 x Impure Mineral") translate through the namelist keys
        all.AddByEnglish(Strings, _englishStrings);
        bots.AddKeyed(Strings, new Dictionary<string, string>(all.Keyed(Strings)));
        bots.AddByEnglish(Strings, _englishStrings);
        Log.Info("I18n", $"{code}: {files} table(s), {all.Count} texts, {all.TemplateCount} templates, {all.Keyed(Strings).Count} names, {all.Keyed(ClientTextTable).Count} client texts");
        return new Tables(all, bots);
    }

    /// <summary>
    /// The original Chinese of the NPC and quest text the server reads from the install (Data/ClientText reads the English):
    /// ini/window_template/{NpcMenuStr,task,newplayertask}.ini and ui_template/lang/china/mapped/NewTask.idres, GBK.
    /// </summary>
    private int ChineseClientText(Translator translator)
    {
        string window = Path.Combine(_resourcePath, "ini", "window_template");
        if (!Directory.Exists(window)) return 0;
        Encoding gbk;
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            gbk = Encoding.GetEncoding(936);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return 0;
        }
        var table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string section, string key, string value) in Ini(Path.Combine(window, "NpcMenuStr.ini"), gbk))
            if (key.Equals("fmt", StringComparison.OrdinalIgnoreCase)) table[section] = value;
        foreach ((string section, string key, string value) in Ini(Path.Combine(window, "task.ini"), gbk))
            if (section.Length == 0 && int.TryParse(key, out int task)) table["task:" + key] = TextFixes.Title(task, chinese: true) ?? value;
        foreach ((string section, string key, string value) in Ini(Path.Combine(window, "newplayertask.ini"), gbk))
            if (key.Equals("text", StringComparison.OrdinalIgnoreCase) && int.TryParse(section, out _)) table["tutorial:" + section] = value;
        foreach ((string section, string key, string value) in Ini(Path.Combine(_resourcePath, "ui_template", "lang", "china", "mapped", "NewTask.idres"), gbk))
            if (key.Equals("name", StringComparison.OrdinalIgnoreCase) && section.StartsWith("NewTask-", StringComparison.Ordinal)) table[section] = value;
        // a Chinese value only (the template files keep some English lines)
        foreach (string key in table.Keys.ToList())
            if (!table[key].Any(c => c >= 0x3400 && c <= 0x9fff)) table.Remove(key);
        if (table.Count == 0) return 0;
        translator.AddKeyed(ClientTextTable, table);
        return 1;
    }

    private static IEnumerable<(string Section, string Key, string Value)> Ini(string path, Encoding encoding)
    {
        if (!File.Exists(path)) yield break;
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            yield break;
        }
        for (int i = 0; i < bytes.Length; i++)
            if (bytes[i] == 3) bytes[i] = (byte)' ';
        string section = "";
        foreach (string raw in encoding.GetString(bytes).Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == ';' || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line[0] == '[' && line.TrimEnd().EndsWith(']'))
            {
                section = line.Trim()[1..^1].Trim();
                continue;
            }
            int equals = line.IndexOf('=');
            if (equals <= 0) continue;
            yield return (section, line[..equals].Trim(), TextFixes.Apply(line[(equals + 1)..].Trim()));
        }
    }

    private sealed record Tables(Translator All, Translator Bots);
}
