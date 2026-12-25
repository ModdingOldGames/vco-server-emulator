using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;

namespace OpenVCO.ContentGen;

/// <summary>
/// The translation tables that need the player's own 0.70 files (docs/i18n.md, "Published tables"). "generate" writes
/// <list type="bullet">
/// <item>&lt;out&gt;/i18n/zh: the original Chinese the 0.70 client carries (what tools/i18n/import_official.py writes);</item>
/// <item>&lt;out&gt;/i18n-own/&lt;lang&gt;: the entries of data/i18n whose key is hashed (<see cref="HiddenKey"/>), readable again.</item>
/// </list>
/// "publish-i18n" makes the published copy of data/i18n, with the original game's sentences hashed.
/// </summary>
public static class I18nTables
{
    private static readonly string[] Content = ["names", "dialogue", "quests"];
    public static readonly string[] HoverFiles = ["Buffs_suspend.ini", "Suspend.ini", "suspend_goods.ini"];

    public static void Generate(string voyage, string repository, string output)
    {
        string tables = Path.Combine(repository, "data", "i18n");
        if (!Directory.Exists(tables)) return;
        var install = new InstallText(voyage);
        Dictionary<string, string> known = [];
        foreach (string text in Sentences(install, output)) Add(known, text);
        int official = Chinese(install, tables, known, Path.Combine(output, "i18n", "zh"));
        int restored = 0, missing = 0;
        string own = Path.Combine(output, "i18n-own");
        if (Directory.Exists(own)) Directory.Delete(own, true);
        foreach (string folder in Directory.GetDirectories(tables))
        {
            string language = Path.GetFileName(folder);
            if (language is "en" or "glossary") continue;
            foreach (string file in Directory.GetFiles(folder, "*.json"))
            {
                var found = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach ((string key, string value) in Read(file))
                {
                    if (!HiddenKey.Is(key)) continue;
                    if (known.TryGetValue(key, out string? english)) found[english] = value;
                    else missing++;
                }
                if (found.Count == 0) continue;
                Directory.CreateDirectory(Path.Combine(own, language));
                Write(Path.Combine(own, language, Path.GetFileName(file)), found);
                restored += found.Count;
            }
        }
        Console.WriteLine($"translations: {official} original Chinese texts; {restored} entries matched to the 0.70 English, {missing} without a match");
    }

    /// <summary>Writes the published copy of data/i18n to <paramref name="target"/>; returns the translations players of the
    /// release lose, per language. There should be none: word a text of ours so that it shares no run of words with the game.</summary>
    public static SortedDictionary<string, List<string>> Publish(string voyage, string repository, string output, string target, string? baseline)
    {
        var install = new InstallText(voyage);
        var known = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string text in Sentences(install, output)) Add(known, text);
        HashSet<string> ours = OwnTexts(repository);
        var english = new OriginalWords();
        foreach (string text in install.EnglishTexts().Concat(HoverFiles.SelectMany(install.HoverPieces))) english.Learn(text);
        var chinese = new OriginalWords();
        foreach (string text in install.ChineseTexts()) chinese.Learn(text);
        TextAudit.ForgetPublished(english, baseline);
        var lost = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string language in Languages.All.Select(l => l.Code).Where(c => c != Languages.English)) lost[language] = [];
        foreach (string folder in Directory.GetDirectories(Path.Combine(repository, "data", "i18n")))
        {
            string language = Path.GetFileName(folder);
            foreach (string file in Directory.GetFiles(folder, "*.json"))
            {
                string to = Path.Combine(target, language, Path.GetFileName(file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (language == "glossary") { File.Copy(file, to, true); continue; }
                var table = new Dictionary<string, string>(StringComparer.Ordinal);
                int hidden = 0, dropped = 0;
                bool names = Path.GetFileName(file) == "names.json";   // "Cape of Good Hope Golden Eye Smuggling Ship" is long, but no sentence
                foreach ((string key, string value) in Read(file))
                {
                    if (HiddenKey.Is(key)) { table[key] = value; continue; }
                    string hash = HiddenKey.Of(key);
                    bool original = known.ContainsKey(hash) && !ours.Contains(key) || !names && english.Overlaps(key);
                    void Drop(string why)
                    {
                        dropped++;
                        if (language == "en" || value == key) return;   // nothing a player misses
                        lost[language].Add(Path.GetFileName(file) + ": " + key);
                        Console.WriteLine($"  LOST {language}/{Path.GetFileName(file)} ({why}): {key}");
                    }
                    bool late = original && !known.ContainsKey(hash);
                    if (late && (language == "en" || Translator.IsTemplate(key))) { Drop("shares words with the game, and has holes"); continue; }
                    if (language != "en" && !names && english.Overlaps(value)) { Drop("the translation holds the game's English"); continue; }
                    if (language == "zh" && chinese.Overlaps(value)) { Drop("the translation holds the game's Chinese"); continue; }
                    if (late) hash = HiddenKey.Late(key);
                    if (original) hidden++;
                    table[original ? hash : key] = language == "en" && original ? "" : value;
                }
                Write(to, table);
                Console.WriteLine($"{language}/{Path.GetFileName(file)}: {table.Count} entries, {hidden} hashed, {dropped} left out");
            }
        }
        foreach ((string language, List<string> texts) in lost) Console.WriteLine($"lost in the release, {language}: {texts.Count}");
        return lost;
    }

    /// <summary>Two different sentences with one hash would show a wrong text: stop.</summary>
    private static void Add(Dictionary<string, string> known, string text)
    {
        string hash = HiddenKey.Of(text);
        if (!known.TryAdd(hash, text) && known[hash] != text) throw new FormatException($"hash collision: \"{known[hash]}\" and \"{text}\"");
    }

    /// <summary>Every English text a hashed key can stand for: the install's and what the generator made of it.</summary>
    private static IEnumerable<string> Sentences(InstallText install, string output)
    {
        IEnumerable<string> all = install.EnglishTexts();
        foreach (string file in Directory.GetFiles(output, "*.json")) all = all.Concat(Strings(file));
        foreach (string text in all)
        {
            yield return text;
            string trimmed = text.Trim(), collapsed = Translator.Collapse(text);
            if (trimmed != text) yield return trimmed;
            if (collapsed != trimmed) yield return collapsed;
        }
        foreach (string file in HoverFiles)
            foreach (string piece in install.HoverPieces(file)) yield return HoverText.Key(piece, []);
    }

    private static IEnumerable<string> Strings(string file)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
        var found = new HashSet<string>(StringComparer.Ordinal);
        Walk(document.RootElement);
        return found;

        void Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.String) found.Add(e.GetString()!);
            else if (e.ValueKind == JsonValueKind.Array) foreach (JsonElement x in e.EnumerateArray()) Walk(x);
            else if (e.ValueKind == JsonValueKind.Object) foreach (JsonProperty x in e.EnumerateObject()) Walk(x.Value);
        }
    }

    /// <summary>The texts of the hand-made data and of the code, which are published as they are.</summary>
    internal static HashSet<string> OwnTexts(string repository)
    {
        var ours = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(Path.Combine(repository, "data", "game"), "*.json"))
            foreach (string text in Strings(file)) ours.Add(text.Trim());
        var literal = new Regex("\"((?:[^\"\\\\\\n]|\\\\.)*)\"");
        foreach (string file in Directory.GetFiles(Path.Combine(repository, "src"), "*.cs", SearchOption.AllDirectories))
            foreach (Match m in literal.Matches(File.ReadAllText(file))) ours.Add(m.Groups[1].Value.Replace("\\\"", "\"").Replace("\\n", "\n").Trim());
        return ours;
    }

    // ---------------------------------------------------------------- the original Chinese (tools/i18n/import_official.py)

    private static int Chinese(InstallText install, string tables, Dictionary<string, string> known, string target)
    {
        Dictionary<string, string> en = install.Names("ini", false), zh = install.Names("ini", true);
        Dictionary<string, string> enClient = install.ClientTexts(false), zhClient = install.ClientTexts(true);
        zh = zh.Where(e => en.ContainsKey(e.Key) && IsChinese(e.Value)).ToDictionary(e => e.Key, e => e.Value);
        zhClient = zhClient.Where(e => enClient.ContainsKey(e.Key) && IsChinese(e.Value)).ToDictionary(e => e.Key, e => e.Value);
        if (zh.Count == 0) return 0;
        var byEnglish = new Dictionary<string, List<(string Text, int Count)>>(StringComparer.Ordinal);
        void Pair(string english, string text)
        {
            if (english.Length == 0) return;
            if (!byEnglish.TryGetValue(english, out var list)) byEnglish[english] = list = [];
            int at = list.FindIndex(x => x.Text == text);
            if (at < 0) list.Add((text, 1)); else list[at] = (text, list[at].Count + 1);
        }
        foreach ((string key, string text) in zh) Pair(en[key], text);
        foreach ((string key, string text) in zhClient) Pair(enClient[key], text);
        foreach ((string english, string text) in install.JournalPairs()) if (IsChinese(text)) Pair(english, text);
        Directory.CreateDirectory(target);
        Write(Path.Combine(target, "strings.json"), zh);
        int count = zh.Count;
        foreach (string name in Content)
        {
            string catalogue = Path.Combine(tables, "en", name + ".json");
            if (!File.Exists(catalogue)) continue;
            var hit = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string key in Read(catalogue).Keys)
            {
                string? english = HiddenKey.Is(key) ? known.GetValueOrDefault(key) : key;
                if (english != null && byEnglish.TryGetValue(english, out var list) && Best(list, english) is { Length: > 0 } text) hit[english] = text;
            }
            if (hit.Count > 0) Write(Path.Combine(target, name + ".json"), hit);
            count += hit.Count;
        }
        return count;
    }

    /// <summary>The clear majority of the texts that share an English one; none on a tie or where the file kept the English.</summary>
    private static string? Best(List<(string Text, int Count)> list, string english)
    {
        var ranked = list.OrderByDescending(x => x.Count).ToList();   // stable: the first met wins among equals
        if (ranked.Count > 1 && ranked[0].Count == ranked[1].Count) return null;
        string text = ranked[0].Text;
        if (text == english && Regex.IsMatch(english, "[a-z]{3,} [a-z]{3,}")) return null;
        return english.Contains("\\1c") ? text : Regex.Replace(text, @"\\1c\d+#", "");
    }

    internal static bool IsChinese(string text) => text.Any(c => c is >= '\u3400' and <= '\u9fff');

    private static Dictionary<string, string> Read(string file) => FlatJson.Parse(File.ReadAllText(file, Encoding.UTF8));

    private static void Write(string file, Dictionary<string, string> table) => File.WriteAllText(file, FlatJson.Write(table), new UTF8Encoding(false));
}

/// <summary>The texts of a 0.70 install, English and Chinese, as the server and the client read them.</summary>
public sealed class InstallText
{
    private readonly string _voyage;
    private readonly Encoding _latin = Encoding.Latin1, _gbk;

    public InstallText(string voyage)
    {
        _voyage = voyage;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _gbk = Encoding.GetEncoding(936);
    }

    /// <summary>A multiplication sign cut to its first byte (ClientText.Read).</summary>
    private static readonly Regex CutSign = new("\u00D7(?=[0-9])", RegexOptions.CultureInvariant);

    public IEnumerable<string> EnglishTexts() => Texts("resource/ini/window", "resource/UI/lang/china/mapped", _latin, false);

    public IEnumerable<string> ChineseTexts() => Texts("resource/ini/window_template", "resource/ui_template/lang/china/mapped", _gbk, true)
        .Concat(Ini("resource/ini/window/MAPPED/namelist.idres", _gbk).Select(e => e.Value));

    private IEnumerable<string> Texts(string ini, string idres, Encoding encoding, bool chinese)
    {
        foreach (string folder in new[] { ini, idres })
        {
            string? path = Find(folder);
            if (path == null) continue;
            foreach (string file in Directory.GetFiles(path).OrderBy(f => f, StringComparer.Ordinal))
                if (Path.GetExtension(file).ToLowerInvariant() is ".ini" or ".idres")
                    foreach ((_, _, string value) in Ini(file, encoding))
                        if (chinese ? I18nTables.IsChinese(value) : value.Any(char.IsAsciiLetter))
                        {
                            yield return value;
                            // still the game's sentence: with our wording, and with its quotation marks and signs mended
                            string ours = TextFixes.Apply(value), quoted = TextFixes.Quotes(ours), whole = CutSign.Replace(quoted, " x ");
                            if (ours != value) yield return ours;
                            if (quoted != ours) yield return quoted;
                            if (whole != quoted) yield return whole;
                        }
        }
    }

    /// <summary>The pieces of a hover text file between two colour codes: its "n.item" lines and its article descriptions.</summary>
    public IEnumerable<string> HoverPieces(string file)
    {
        foreach ((string section, string key, string value) in Ini("resource/ini/window/suspend/data/" + file, _gbk))
            if (key.EndsWith(".item", StringComparison.Ordinal) && !IsArticles(section))
                foreach (string piece in Pieces(value)) yield return piece;
        foreach ((_, string piece) in ArticlePieces(file)) yield return piece;
    }

    /// <summary>The article descriptions of a hover text file, section [only]: "DJ003159.0=...". The article key is in lower
    /// case.</summary>
    public IEnumerable<(string Article, string Piece)> ArticlePieces(string file)
    {
        foreach ((string section, string key, string value) in Ini("resource/ini/window/suspend/data/" + file, _gbk))
            if (IsArticles(section) && key.LastIndexOf('.') is > 0 and int dot)
                foreach (string piece in Pieces(value)) yield return (key[..dot], piece);
    }

    /// <summary>The trade goods' descriptions (buyview.ini BaleIntro) by goods key, as the client shows them in English.</summary>
    public Dictionary<string, string> GoodsTexts()
        => Ini("resource/ini/window/buyview.ini", _latin).Where(e => e.Key == "baleintro" && e.Value.Length > 0)
            .GroupBy(e => e.Section).ToDictionary(g => g.Key, g => TextFixes.Goods(g.Key, g.First().Value));

    private static bool IsArticles(string section) => section.Equals("only", StringComparison.OrdinalIgnoreCase);

    private static string[] Pieces(string value) => Regex.Split(value, @"\\1c\d*#?");

    /// <summary>namelist, TextList and ui: key -> name.</summary>
    public Dictionary<string, string> Names(string _, bool chinese)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        string folder = chinese ? "resource/ui_template/lang/china/mapped/" : "resource/UI/lang/china/mapped/";
        foreach (string file in new[] { chinese ? "resource/ini/window/MAPPED/namelist.idres" : folder + "namelist.idres", folder + "TextList.idres", folder + "ui.idres" })
            foreach ((string section, string key, string value) in Ini(file, chinese ? _gbk : _latin))
                if (key == "name" && section.Length > 0 && value.Length > 0) names[section] = Translator.Collapse(TextFixes.Quotes(TextFixes.Apply(value)));
        return names;
    }

    /// <summary>The keys of VoyageCentury.Core Data/ClientText (NpcTxt..., task:N, tutorial:N, NewTask-...) -> text.</summary>
    public Dictionary<string, string> ClientTexts(bool chinese)
    {
        Encoding encoding = chinese ? _gbk : _latin;
        string folder = chinese ? "resource/ini/window_template/" : "resource/ini/window/";
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string section, string key, string value) in Ini(folder + "NpcMenuStr.ini", encoding)) if (key == "fmt") texts[section] = Translator.Collapse(TextFixes.Quotes(TextFixes.Apply(value)));
        foreach ((string section, string key, string value) in Ini(folder + "task.ini", encoding)) if (section.Length == 0 && int.TryParse(key, out int task)) texts["task:" + key] = TextFixes.Title(task, chinese) ?? Translator.Collapse(TextFixes.Quotes(TextFixes.Apply(value)));
        foreach ((string section, string key, string value) in Ini(folder + "newplayertask.ini", encoding)) if (key == "text" && int.TryParse(section, out _)) texts["tutorial:" + section] = Translator.Collapse(TextFixes.Quotes(TextFixes.Apply(value)));
        foreach ((string section, string key, string value) in Ini((chinese ? "resource/ui_template" : "resource/UI") + "/lang/china/mapped/NewTask.idres", encoding))
            if (key == "name" && section.StartsWith("NewTask-", StringComparison.Ordinal)) texts[section] = Translator.Collapse(TextFixes.Quotes(TextFixes.Apply(value)));
        return texts;
    }

    /// <summary>The quest journal (Tasks.ini), English and Chinese by section and field.</summary>
    public IEnumerable<(string English, string Chinese)> JournalPairs()
    {
        var chinese = new Dictionary<(string, string), string>();
        foreach ((string section, string key, string value) in Ini("resource/ini/window_template/Tasks.ini", _gbk)) chinese[(section, key)] = value;
        var english = new Dictionary<(string, string), string>();
        foreach ((string section, string key, string value) in Ini("resource/ini/window/Tasks.ini", _latin)) english[(section, key)] = value;
        foreach (((string, string) key, string value) in english)
            if (value.Length > 0 && chinese.TryGetValue(key, out string? text)) yield return (Translator.Collapse(TextFixes.Quotes(TextFixes.Apply(value))), Translator.Collapse(TextFixes.Apply(text)));
    }

    /// <summary>[section] key=value; 0x03 is a blank, keys in lower case.</summary>
    private IEnumerable<(string Section, string Key, string Value)> Ini(string file, Encoding encoding)
    {
        string? path = Path.IsPathRooted(file) ? file : Find(file);
        if (path == null) yield break;
        byte[] bytes = File.ReadAllBytes(path);
        for (int i = 0; i < bytes.Length; i++) if (bytes[i] == 3) bytes[i] = (byte)' ';
        string section = "";
        foreach (string raw in encoding.GetString(bytes).Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == ';' || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line[0] == '[' && line.TrimEnd().EndsWith(']')) { section = line.Trim()[1..^1].Trim(); continue; }
            int equals = line.IndexOf('=');
            if (equals > 0) yield return (section, line[..equals].Trim().ToLowerInvariant(), line[(equals + 1)..].Trim());
        }
    }

    /// <summary>The file or folder whatever the case of its name (Linux).</summary>
    private string? Find(string relative)
    {
        string path = _voyage;
        foreach (string part in relative.Split('/'))
        {
            if (!Directory.Exists(path)) return null;
            string? match = Directory.GetFileSystemEntries(path).FirstOrDefault(e => Path.GetFileName(e).Equals(part, StringComparison.OrdinalIgnoreCase));
            if (match == null) return null;
            path = match;
        }
        return path;
    }
}

/// <summary>
/// Recognises text of the original game: seven English words in a row, or fourteen Chinese characters of one
/// passage, that stand in the install in the same order.
/// </summary>
public sealed class OriginalWords
{
    private const int EnglishRun = 7, ChineseRun = 14;
    private readonly HashSet<ulong> _runs = [];

    public void Learn(string text) { foreach ((ulong run, _) in Runs(text)) _runs.Add(run); }

    public void Forget(string text) { foreach ((ulong run, _) in Runs(text)) _runs.Remove(run); }

    public bool Overlaps(string text) => Runs(text).Any(r => _runs.Contains(r.Run));

    /// <summary>The first runs of a text that are the game's.</summary>
    public IEnumerable<string> Find(string text) => Runs(text).Where(r => _runs.Contains(r.Run)).Select(r => r.Words);

    private static IEnumerable<(ulong Run, string Words)> Runs(string text)
    {
        var words = Regex.Matches(Regex.Replace(text, @"\\1c\d*#?|\\L<\w*>|\\E\\?#?", " "), @"[A-Za-z0-9]+(?:'[a-z]+)?").Select(m => m.Value.ToLowerInvariant()).ToList();
        for (int i = 0; i + EnglishRun <= words.Count; i++)
        {
            // a row of numbers or ids is not a sentence
            var run = words.GetRange(i, EnglishRun);
            if (run.Count(w => w.Length > 1 && w.All(char.IsAsciiLetter)) < EnglishRun - 1) continue;
            string joined = string.Join(' ', run);
            yield return (Hash(joined), joined);
        }
        if (!I18nTables.IsChinese(text)) yield break;
        foreach (string passage in Regex.Split(text, @"[^\u3400-\u9fff\u3000-\u303f\uff00-\uff1f]+"))   // a list of names between numbers or links is not one
        {
            string chinese = string.Concat(passage.Where(c => c is >= '\u3400' and <= '\u9fff'));
            for (int i = 0; i + ChineseRun <= chinese.Length; i++) yield return (Hash(chinese.Substring(i, ChineseRun)), chinese.Substring(i, ChineseRun));
        }
    }

    private static ulong Hash(string text)
    {
        ulong hash = 14695981039346656037;
        foreach (char c in text) hash = (hash ^ c) * 1099511628211;
        return hash;
    }
}

/// <summary>"audit-text": the original game's sentences in files that are to be published.</summary>
public static class TextAudit
{
    public static int Run(string voyage, string? baseline, IEnumerable<string> folders)
    {
        var words = new OriginalWords();
        var install = new InstallText(voyage);
        foreach (string text in install.EnglishTexts().Concat(install.ChineseTexts())) words.Learn(text);
        foreach (string piece in I18nTables.HoverFiles.SelectMany(install.HoverPieces)) words.Learn(piece);
        ForgetPublished(words, baseline);
        int bad = 0;
        foreach (string folder in folders)
            foreach (string file in Files(folder))
            {
                // the entries of a table one by one: two neighbours are no sentence
                IEnumerable<string> texts = Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase)
                    ? Text(file).Replace("\\n", " ").Replace("\\\"", " ").Split('"') : [Text(file)];
                var found = texts.SelectMany(words.Find).Distinct().ToList();
                if (found.Count == 0) continue;
                bad++;
                Console.WriteLine($"{Path.GetRelativePath(folder, file)}: {found.Count} runs, such as \"{found[0]}\"");
            }
        Console.WriteLine(bad == 0 ? "no sentence of the original game" : $"{bad} file(s) hold sentences of the original game");
        return bad == 0 ? 0 : 3;
    }

    /// <summary>What an earlier release has published already (folders, ';' between them) is no new find.</summary>
    public static void ForgetPublished(OriginalWords words, string? baseline)
    {
        foreach (string folder in (baseline ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            foreach (string file in Files(folder)) words.Forget(Text(file));
    }

    private static IEnumerable<string> Files(string folder)
        => File.Exists(folder) ? [folder] : Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + ".git" + Path.DirectorySeparatorChar)
                && Path.GetExtension(f).ToLowerInvariant() is not (".png" or ".jpg" or ".glb" or ".wav" or ".ttf" or ".meta" or ".webp" or ".ico"));

    /// <summary>A file's text; of a program file both its UTF-8 and its UTF-16 strings.</summary>
    private static string Text(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        string text = Encoding.UTF8.GetString(bytes);
        if (text.Contains("\\u")) text = Regex.Replace(text, @"\\u([0-9a-fA-F]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
        return bytes.AsSpan(0, Math.Min(bytes.Length, 4096)).Contains((byte)0) ? text + "\n" + Encoding.Unicode.GetString(bytes) + "\n" + Encoding.Unicode.GetString(bytes, 1, bytes.Length - 1) : text;
    }
}
