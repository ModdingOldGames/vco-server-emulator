extern alias contentgen;

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using contentgen::OpenVCO.ContentGen;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

[Collection("server")]
public sealed class PlayerTextLanguageTests(ServerFixture fixture, ITestOutputHelper output)
{
    [ClientInstallTheory]
    [InlineData("de", "eisenbarren")]
    [InlineData("tr", "çatlak yeşim")]
    [InlineData("tr", "catlak yesim")]
    [InlineData("zh", "雅典")]
    public async Task The_codex_is_searched_in_the_players_language(string language, string words)
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itfind" + language, Password = "secret", Language = language });
        string payload = "";
        bool done = false, busy = false;
        client.ScriptReceived += m =>
        {
            if (m.Command == "CodexBusy") busy = true;
            var c = ScriptCommand.Parse(m.Text);
            if (c.Verb != "Codex" || c.Words.Length < 4 || c.Words[0] != "Found") return;
            payload += c.Words[3];
            done = payload.Length >= int.Parse(c.Words[2]);
        };
        await client.JoinAsync("Itfind" + language);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        for (int i = 0; i < 100 && !done; i++)
        {
            busy = false;
            client.Command("Codex Search " + words);
            await client.PumpUntilAsync(() => done || busy, TimeSpan.FromSeconds(5));
            if (busy) await Task.Delay(200);
        }
        Assert.True(done, "no answer");
        var hits = JsonNode.Parse(Convert.FromBase64String(payload))!["Groups"]!.AsArray().SelectMany(g => g!["Hits"]!.AsArray()).Select(h => (string)h!["Name"]!).ToList();
        output.WriteLine(string.Join(", ", hits));
        Assert.NotEmpty(hits);
        if (words == "çatlak yeşim") Assert.Contains("Çatlak Yeşim", hits);
        if (language == "zh") Assert.Contains(hits, h => h.Contains(words));
    }

    [ClientInstallFact]
    public async Task No_name_and_no_line_of_the_codex_stays_english()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itprobelang", Password = "secret" });
        await client.JoinAsync("Itprobelang");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server.Context;
        CodexBook book = CodexBook.Wait(context, TimeSpan.FromSeconds(120));
        var rows = new List<Row>();
        var leaves = new Dictionary<string, string>();
        var totals = new SortedDictionary<string, int>();
        foreach (string language in Others)
        {
            Translator t = Localizer.ForRoot(TestEnvironment.RepositoryRoot, context.Settings.ResourcePath, context.Data.Strings).Of(language);
            HashSet<string> own = OwnWords(language);
            string now2 = "";
            t.Missed = (text, template) => { if (now2.Length > 0) leaves.TryAdd(text, now2); };
            var all = new HashSet<string>();
            void Look(string area, string at, string english, Func<string, string> now)
            {
                if (!Regex.IsMatch(Shown(english), "[A-Za-z]{3}") || !all.Add(area + "|" + english)) return;
                if (language == "de") totals[area] = totals.GetValueOrDefault(area) + 1;
                string old = t.Translate(english); now2 = area + " " + at; string got = now(english); now2 = "";
                string wasLeft = Left(english, old, own), left = area == "codex guide pages" ? Phrase(english, got) : Left(english, got, own);
                if (left.Length > 0 || wasLeft.Length > 0) rows.Add(new Row(language, area, at, english, old, got, wasLeft, left));
            }
            string Line(string s) => CodexText.Line(s, t);
            // names over heads, on the map and in the bag are looked up by the client, in the tables it gets
            Translator c = SeaScriptTextTests.Client(language);
            string official = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "i18n", language, "strings.json");
            c.AddKeyed("strings", File.Exists(official) ? FlatJson.Parse(File.ReadAllText(official)) : new Dictionary<string, string>());
            c.FillKeyed("strings", context.Data.Strings);   // Loc.FillStrings
            c.AddByEnglish("strings", context.Data.Strings);
            foreach (NpcDefinition npc in context.Data.Npcs.Values.Where(n => n.Hidden.Length == 0)) { Look("names in the client", npc.Id + "", npc.Title, c.Translate); Look("names in the client", npc.Id + "", npc.Label, c.Translate); }
            foreach (MonsterDefinition m in context.Data.Monsters.Values) Look("names in the client", m.Id + "", book.Name(m.Name), c.Translate);
            foreach (var s in context.Data.SceneNameKeys) Look("names in the client", s.Key + "", book.Name(s.Value), c.Translate);
            foreach (string key in I18nTableTests.ObtainableArticles()) if (context.Data.Strings.ContainsKey(key)) Look("names in the client", key, book.Name(key), c.Translate);
            foreach (NpcDefinition npc in context.Data.Npcs.Values.Where(n => n.Hidden.Length == 0))
            {
                string at = npc.Id + " " + npc.Label;
                Look("npc names", at, npc.Title, t.Translate); Look("npc names", at, npc.Label, t.Translate);
                Look("npc greetings", at, npc.Greeting, t.Translate);
                foreach (var o in npc.Options) Look("npc options", at, o.Text, t.Translate);
                foreach (var o in npc.Extra) Look("npc options", at, o.Text, t.Translate);
            }
            foreach (MonsterDefinition m in context.Data.Monsters.Values) Look("monster names", m.Id + "", book.Name(m.Name), t.Translate);
            foreach (var s in context.Data.SceneNameKeys) Look("place names", s.Key + "", book.Name(s.Value), t.Translate);
            foreach ((string kind, string label) in CodexBook.Kinds)
            {
                Look("codex lists", kind, label, Line);
                CodexList list = book.List(kind, "");
                // the answers as they are sent: every hit of a list and of a search, and the names of the groups
                foreach (object answer in list.Groups.Select(g => (object)book.List(kind, g)).Append(list).Concat(label.Split(' ').Append("a").Append("iron").Append("captain").Select(q => (object)book.Search(q))))
                {
                    string json = JsonSerializer.Serialize(answer, answer.GetType(), CodexBook.Wire);
                    JsonNode english = JsonNode.Parse(json)!, sent = JsonNode.Parse(LocalizedText.Codex(json, t))!;
                    if (answer is CodexList) { ((JsonObject)english).Remove("Groups"); ((JsonObject)sent).Remove("Groups"); ((JsonObject)english).Remove("Group"); ((JsonObject)sent).Remove("Group"); }
                    foreach (var o in new[] { english, sent }) foreach (string id in new[] { "Kind", "Query" }) Drop(o, id);
                    var before = new List<string>(); var after = new List<string>();
                    Collect(english, before); Collect(sent, after);
                    Assert.Equal(before.Count, after.Count);
                    for (int i = 0; i < before.Count; i++) { string got = after[i]; Look(answer is CodexList ? "codex lists as sent" : "codex search as sent", kind, before[i], _ => got); }
                }
                foreach (string group in list.Groups) Look("codex lists", kind, group, Line);
                var ids = list.Hits.Select(h => h.Id).Concat(list.Groups.SelectMany(g => book.List(kind, g).Hits).Select(h => h.Id)).Distinct().ToList();
                foreach (string id in ids)
                {
                    var hit = book.Hit(kind, id)!;
                    Look("codex " + kind + " names", id, hit.Name, Line); Look("codex " + kind + " lines", id, hit.Sub, Line);
                    string area = "codex " + kind + " pages";
                    var was = new List<string>(); var now = new List<string>();
                    Collect(JsonNode.Parse(book.PageJson(kind, id))!["Blocks"]!, was); Collect(JsonNode.Parse(book.PageJson(kind, id, t))!["Blocks"]!, now);
                    if (was.Count != now.Count) { string got = string.Join(" / ", now); Look(area, id, string.Join(" / ", was), _ => got); continue; }
                    for (int i = 0; i < was.Count; i++) { string got = now[i]; Look(area, id, was[i], _ => got); }
                }
            }
            foreach (string key in I18nTableTests.ObtainableArticles())
                if (context.Data.Strings.ContainsKey(key)) Look("article names", key, book.Name(key), t.Translate);
            output.WriteLine(language + " " + rows.Count);
        }
        Report(new { totals, leaves, rows }, "i18n-probe.json");
        List<string> waiting = RoadsNotTranslated();
        var left = rows.Where(r => r.Left.Length > 0 && !Allowed(r.Language, r.Left) && !waiting.Any(w => r.English.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        output.WriteLine(rows.Count(r => r.Left.Length > 0) - left.Count + " wait for the translation of their road, or are allowed");
        Assert.True(left.Count == 0, left.Count + " texts with English left:\n" + string.Join("\n", left.Take(40).Select(r => $"{r.Language} {r.Area} {r.At} [{r.Left}]: {r.English} => {r.Got}")));
    }

    /// <summary>Names of the overland roads whose texts are not settled yet (SETTLED_ROADS in tools/i18n/extract.py): they are written in English
    /// first and translated when they no longer change. Before a release every road that opens belongs in that list.</summary>
    static List<string> RoadsNotTranslated()
    {
        string root = TestEnvironment.RepositoryRoot, folder = Path.Combine(root, "data", "game", "overland");
        var settled = Regex.Matches(Regex.Match(File.ReadAllText(Path.Combine(root, "tools", "i18n", "extract.py")), @"SETTLED_ROADS = \[(.*?)\]", RegexOptions.Singleline).Groups[1].Value, "'([^']+)'").Select(m => m.Groups[1].Value).ToHashSet();
        var names = new HashSet<string>();
        foreach (string file in new[] { folder, Path.Combine(folder, "articles"), Path.Combine(folder, "recipes") }.SelectMany(d => Directory.GetFiles(d, "*.json")))
        {
            string road = Path.GetFileNameWithoutExtension(file);
            if (road is "rules" or "effects" || road.StartsWith("athens") || settled.Contains(road)) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(Name|Title|Note|Greeting|Landform|OnlyHere|Hearsay|Arrive|Text|Why)\": \"((?:[^\"\\\\]|\\\\.)*)\""))
                if (JsonNode.Parse("\"" + m.Groups[2].Value + "\"")!.ToString() is { Length: > 3 } text && !text.StartsWith("IDName") && !text.StartsWith("OVR")) names.Add(text);
        }
        return names.ToList();
    }

    /// <summary>The description of an article as the client's tooltip looks it up (ItemTips.Rich): the raw piece between two
    /// colour codes, with 0x03 for blanks, doubled ones too, and its numbers. A Turkish player read "It is used to refine
    /// the aggressive weapon and Jewelry.  Every success refining ..." in the 1.2 test release: the table lacked the row.</summary>
    [ClientInstallFact]
    public void Every_article_description_is_shown_in_the_players_language()
    {
        HashSet<string> obtainable = I18nTableTests.ObtainableArticles();
        var install = new InstallText(TestEnvironment.ClientPath!);
        var pieces = I18nTables.HoverFiles.SelectMany(install.ArticlePieces).Where(p => obtainable.Contains(p.Article) && p.Piece != "null").Distinct().ToList();
        var strings = GameStrings.Value;
        var problems = new List<string>();
        var totals = new SortedDictionary<string, int>();
        foreach (string language in Others)
        {
            Translator t = Localizer.ForRoot(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.ClientPath!, "resource"), strings).Of(language);
            HashSet<string> own = OwnWords(language);
            foreach ((string article, string piece) in pieces)
            {
                string plain = Translator.Collapse(piece);
                if (!Regex.IsMatch(Regex.Replace(plain, @"\$\d?\{[^}]*\}", ""), "[A-Za-z]{2}")) continue;
                totals[language] = totals.GetValueOrDefault(language) + 1;
                // as in the file, with every blank doubled, and with a line break: the look-up must not mind
                foreach (string raw in new[] { piece, plain.Replace(" ", "\u0003\u0003"), plain.Replace(". ", ".\n") })
                {
                    string? got = HoverText.Translate(t, raw, _ => "7");
                    if (got == null) { problems.Add($"{language} {article}: no translation: {plain}"); break; }
                    string left = Left(plain, got, own);
                    var numbers = Regex.Matches(Regex.Replace(plain, @"\$\d?\{[^}]*\}", "7"), @"\d+").Select(m => m.Value).Order().ToList();
                    var kept = Regex.Matches(got, @"\d+").Select(m => m.Value).Order().ToList();
                    if (left.Length > 0 && !Allowed(language, left)) problems.Add($"{language} {article}: [{left}] {plain} => {got}");
                    else if (numbers.Except(kept).Any()) problems.Add($"{language} {article}: numbers {string.Join(",", numbers.Except(kept))} lost: {plain} => {got}");
                    else continue;
                    break;
                }
            }
        }
        Report(new { totals, problems }, "i18n-articles.json");
        output.WriteLine(string.Join(", ", totals.Select(e => e.Key + " " + e.Value)));
        Assert.True(totals["tr"] > 700 && problems.Count == 0, problems.Count + " of " + totals["tr"] + "\n" + string.Join("\n", problems.Take(60)));
    }

    /// <summary>What a quest says: the client's own text by its key (NpcTxt..., task:N), as the server sends it after its
    /// corrections (TextFixes). The table is kept by the English text, so a corrected text can miss its row.</summary>
    [ClientInstallFact]
    public void Every_quest_text_of_the_client_is_translated()
    {
        string root = TestEnvironment.RepositoryRoot;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(Path.Combine(root, "data", "game"), "*.json", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').Contains("/i18n"))
            .Concat(Directory.GetFiles(Path.Combine(root, "src", "VoyageCentury.Core"), "*.cs", SearchOption.AllDirectories)))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"NpcTxt\d+|(?:task|tutorial):\d+", RegexOptions.IgnoreCase)) used.Add(m.Value);
        // the Quest Guide's groups and stories
        bool Used(string key) => used.Contains(key) || Regex.IsMatch(key, @"^NewTask-\d+(-\d+-T)?$");
        ClientText english = ClientText.For(Path.Combine(TestEnvironment.ClientPath!, "resource"));
        var texts = english.Entries.Where(e => Used(e.Key) && Regex.IsMatch(Shown(e.Value), "[A-Za-z]{3}")).ToList();
        Assert.True(texts.Count > 500, "quest texts found: " + texts.Count);
        var problems = new List<string>();
        foreach (string language in Others)
        {
            Translator t = Localizer.ForRoot(root, Path.Combine(TestEnvironment.ClientPath!, "resource"), GameStrings.Value).Of(language);
            foreach ((string key, string value) in texts)
                if (t.Key(Localizer.ClientTextTable, key) is not { } got) problems.Add($"{language} {key}: no translation: {value}");
                else if (Phrase(value, got) is { Length: > 0 } phrase) problems.Add($"{language} {key}: [{phrase}] {value} => {got}");
        }
        Report(new { total = texts.Count, problems }, "i18n-quests.json");
        Assert.True(problems.Count == 0, problems.Count + " of " + texts.Count + "\n" + string.Join("\n", problems.Take(60)));
    }

    /// <summary>The window texts written in the Unity client's code (Loc.Tr("...")), when its folder is on this machine
    /// (VCO_UNITY_CLIENT): each must be in a table.</summary>
    [Fact]
    public void Every_window_text_of_the_unity_client_is_translated()
    {
        string root = TestEnvironment.RepositoryRoot;
        string? client = Environment.GetEnvironmentVariable("VCO_UNITY_CLIENT");
        if (string.IsNullOrEmpty(client)) return;
        var texts = new HashSet<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(client, "Assets", "OpenVCO", "Runtime"), "*.cs", SearchOption.AllDirectories))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), "Loc\\.(?:Tr|Exact)\\(\"((?:[^\"\\\\]|\\\\.)*)\"\\)"))
                if (Regex.IsMatch(Shown(m.Groups[1].Value), "[A-Za-z]{3}")) texts.Add(Regex.Unescape(m.Groups[1].Value));
        Assert.True(texts.Count > 100, "window texts found: " + texts.Count);
        var problems = new List<string>();
        foreach (string language in Others)
        {
            Translator t = Localizer.ForRoot(root, Path.Combine(TestEnvironment.ClientPath ?? root, "resource"), GameStrings.Value).Of(language);
            problems.AddRange(texts.Where(text => !t.TryTranslate(text, out _) && !NotShown.Contains(text)).Select(text => language + ": " + text));
        }
        Report(new { total = texts.Count, problems }, "i18n-windows.json");
        Assert.True(problems.Count == 0, problems.Count + " of " + texts.Count + "\n" + string.Join("\n", problems.Take(60)));
    }

    /// <summary>The texts the client's windows write in their code without Loc.Tr (a label translates what it shows), and what
    /// it reads from the player's own files outside the string tables: the tips of the loading screen and the words before a
    /// message ("[Prompt]").</summary>
    [ClientInstallFact]
    public void Every_label_loading_tip_and_message_prefix_is_translated()
    {
        string root = TestEnvironment.RepositoryRoot, voyage = Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "window");
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var gbk = System.Text.Encoding.GetEncoding(936);
        string[] Lines(string file) => File.ReadAllLines(Path.Combine(voyage, file), gbk).Where(l => !l.StartsWith(';') && l.Contains('=')).Select(l => l[(l.IndexOf('=') + 1)..].Replace('\u0003', ' ').Replace("  ", " ").Trim()).ToArray();
        var tips = Lines("switchscene.ini").Where(l => l.StartsWith('[') && l.Contains(' ') && !l.Contains("Mall")).ToHashSet();
        Assert.InRange(tips.Count, 15, 60);
        tips.UnionWith(Lines("systeminfo.ini").SelectMany(l => Regex.Matches(l, @"\[[A-Za-z]+\]").Select(m => m.Value)).Where(t => t is not ("[GM]" or "[Debug]")));
        string? client = Environment.GetEnvironmentVariable("VCO_UNITY_CLIENT");
        if (!string.IsNullOrEmpty(client))
        {
            const string calls = @"(UiKit\.(Label|Button|Row|Toggle|Check)\w*|ScriptUi\.\w+|UiTooltip\.Attach\w*|\bTitle|\bHeader|\bAsk|ShowPrompt|\bConfirm|TipText\.\w+)\(";
            foreach (string file in Directory.GetFiles(Path.Combine(client, "Assets", "OpenVCO", "Runtime", "UI"), "*.cs", SearchOption.AllDirectories))
                foreach (string line in File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//") && Regex.IsMatch(l, calls)))
                    foreach (Match m in Regex.Matches(line, "\"((?:[^\"\\\\]|\\\\.)*)\""))
                    {
                        string text = Regex.Replace(m.Groups[1].Value.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\"), "<[^>]*>", "").Trim();
                        if (Regex.IsMatch(text, "^[A-Z(\\[]") && Regex.IsMatch(text, "[A-Za-z]{3}") && !text.Contains('/') &&
                            !Regex.IsMatch(text, @"^\w*([a-z][A-Z]|_|\d)\w*$")) tips.Add(text);
                    }
        }
        var problems = new List<string>();
        foreach (string language in Others)
        {
            Translator t = SeaScriptTextTests.Client(language);
            var keys = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "data", "i18n", language, "client-ui.json")))!.AsObject().Select(e => e.Key).ToArray();
            foreach (string text in tips)
                // the start of a label that code completes is a key of its own or the start of one with holes
                if (!t.TryTranslate(text, out _) && t.Exact(text) == null && t.Exact(text + " ") == null && t.Exact(text.TrimEnd(':')) == null && !keys.Any(k => k.StartsWith(text, StringComparison.Ordinal)))
                    problems.Add(language + ": " + text);
        }
        Assert.True(problems.Count == 0, problems.Count + " of " + tips.Count + "\n" + string.Join("\n", problems.Take(60)));
    }

    /// <summary>Messages the server builds out of pieces (a list, a place, a second sentence), as they are sent: the whole line
    /// is said in the language, with no English piece left in it.</summary>
    [ClientInstallFact]
    public void Messages_put_together_from_pieces_leave_no_english_behind()
    {
        string root = TestEnvironment.RepositoryRoot;
        string[] lines =
        [
            "The Crete Peg Leg Raiding Ship",
            "Welcome to the shipyard. The Ana's ship: hull 220/220, sail 300/300, 10/30 sailors (0 wounded), 4 cannons.",
            "You have nothing Rex would eat (The food in canine' favor or meat).",
            "Rex has died (its health gave out). Its loyalty falls by 5; it can be called again in 5 minutes.",
            "Invention Drawing needs High-level Development level 3.",
            "3/6 ships taken: The Order of the Dragon (2/7): The Chest in the Hold.",
            "The race is on! Sail to Istanbul, then Alexander, then Tripoli, then Venice and come back to me. A teleport voids the run.",
            "2 x Falconet taken off the larboard side and put in your ship's Equip page.",
            "Your ship cannot carry 2 x Falconet: load 299/300. Unload some cargo first.",
            "land arena cup 1 is under way: final Ana - Ben",
            "team sea arena cup 1 is under way: semi-final Ana - Ben, Cem - Dan",
            "Pig Iron (2,000 silver, you have 1)",
            "Level 1 Timber (2,000 silver, you have 2)",
            "You send 1 sailor to explore. Keep the ship still.",
            "You send 3 sailors to explore. Keep the ship still.",
            "Discovery! Statue of Laocoon (grade 5, relic). Statue of Laocoon added to your bag. Take it to an identifier such as Pascal in Athens City. Choose Findings Authentication for silver and reputation.",
            "Discovery! Statue of Laocoon (grade 5, conch). Statue of Laocoon added to your bag's Article tab. Take it to an identifier such as Pascal in Athens City. Choose Findings Authentication for silver and reputation.",
            "You found Statue of Laocoon. Free a slot in your bag's Article tab and try again to record it.",
            "The tavern is closed.",
            "No open stall sells Pig Iron.",
            "No open stall buys Pig Iron.",
            "The guild Red declares a siege of Athens. The battle starts in 120 minutes in the waters off Athens and lasts 30 minutes.",
            "The guild Red declares a siege of Athens, held by Blue. The battle starts on 2027-01-03 at 20:00 in the waters off Athens and lasts 30 minutes.",
        ];
        var problems = new List<string>();
        foreach (string language in Others)
        {
            Translator t = Localizer.ForRoot(root, Path.Combine(TestEnvironment.ClientPath!, "resource"), GameStrings.Value).Of(language);
            foreach (string line in lines)
            {
                bool found = t.TryTranslate(line, out string said);
                output.WriteLine($"{language}: {said}");
                if (!found || Regex.IsMatch(said, @"\b(the|your|you|and|then|side|with|starts|minutes left|semi-final|quarter-final|sailors?|relic|conch|bag|tavern|sells|buys|at|or meat)\b") || said.Contains("舷舷"))
                    problems.Add($"{language}: {line} -> {said}");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>What the client's windows put together in their code: the figures of the market window and the shortcut in the
    /// hints of the HUD. The hints are drawn line by line.</summary>
    [Fact]
    public void Figures_and_shortcut_hints_of_the_client_leave_no_english_behind()
    {
        const string y = "<color=#dfb943>", g = "<color=#0af804>", e = "</color>";
        string[] lines =
        [
            "Traded (24 h): 0 sales", "Traded (24 h): 1 sale",
            "Quality premium (learned from 12 sales):  +5",
            "5 days ago (a day):  average <color=#ffd26e>90</color> (80 - 100), 12 sales, 40 pcs;  sell offers <color=#e25a46>95</color>, buy offers <color=#5ec25a>-</color>",
            "this hour:  no sales;  sell offers <color=#e25a46>-</color>, buy offers <color=#5ec25a>-</color>",
            "3 h ago (an hour):  no sales;  sell offers <color=#e25a46>-</color>, buy offers <color=#5ec25a>-</color>",
            $"{y}Codex{e} {y}(Shortcut Key {e}{g}Ctrl+G{e}{y}){e}", $"{y}Voyage Log{e} {y}(Shortcut Key {e}{g}Ctrl+F{e}{y}){e}", $"{y}Next page{e} {y}(Shortcut Key {e}{g}PageDown{e}{y}){e}",
            $"{y}Codex{e} {y}(Shortcut Key {e}{g}Ctrl+G{e}{y}){e}\nTasks, exploration rewards and the archive",
            $"{y}Auto navigate{e}, Shortcut Key {g}Ctrl+N{e}\nOn the high seas: choose a port, the ship sails there and docks.\nIt pauses at once on pirates, a hit or your own orders.",
            $"{y}Trade routes{e}, Shortcut Key {g}Ctrl+R{e}\nPorts, goods to buy and sell, carrying quests; the captain sails them.",
            $"{y}Find NPC{e}, Shortcut Key {g}Ctrl+J{e}\nOn land: choose anyone in this city, its port, suburbs and houses;\nyou walk there and the dialogue opens. Pauses when you are attacked or move yourself.",
            $"{y}Autopilot settings{e}, Shortcut Key {g}Ctrl+P{e}\nTargets, potions, retreat, strategy.",
            $"{y}Find NPC{e}, Shortcut Key {g}Ctrl+J{e}\nChoose anyone in this city, its port, suburbs and houses:\nyou walk there and the dialogue opens.\nIt stops at once when you are attacked or move yourself.",
            $"{y}Farm{e}\nFights the monsters around where you stand, by the Autopilot settings\n(level window, potions, rest, retreat, loot).",
            $"{y}Auto battle{e}\nAt sea: hunts and fights the ships the Autopilot settings allow\n(targets, strategy, retreat: Settings...).",
            $"{y}Auto play{e}\nFarm, auto navigate, auto battle, trade routes and harvesting run by themselves.\nSettings: Shortcut Key {g}Ctrl+P{e}, routes {g}Ctrl+R{e}, auto navigate {g}Ctrl+N{e}, Find NPC {g}Ctrl+J{e}.",
        ];
        var problems = new List<string>();
        foreach (string language in Others)
        {
            Translator t = SeaScriptTextTests.Client(language);
            foreach (string line in lines)
            {
                // as UiTooltip does it: the whole text first, then what is still English line by line
                string said = string.Join("\n", t.Translate(line).Split('\n').Select(l => t.Translate(l)));
                output.WriteLine($"{language}: {said.Replace("\n", " | ")}");
                if (Regex.IsMatch(Regex.Replace(said, "<[^>]*>", ""), @"\b(Shortcut|Traded|sales?|ago|hour|day|average|offers|the|you|your|and|Auto play|Farm|Auto battle|Find NPC|Settings|Tasks|Targets)\b")) problems.Add($"{language}: {line} -> {said}");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>A player who types an article's name as his client shows it finds it: market prices, stalls and auctions
    /// looked in the English names only.</summary>
    [ClientInstallFact]
    public async Task Searches_find_articles_by_the_name_the_player_reads()
    {
        Assert.True(SearchText.Contains("İstanbul", "istanbul"));
        Assert.True(SearchText.Contains("Öl", "ol"));
        Assert.False(SearchText.Contains("Öl", "el"));
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itsearchlang", Password = "secret" });
        await client.JoinAsync("Itsearchlang");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server.Context;
        const string pigIron = "IDName00003823";
        lock (context.World.Sync)
        {
            ClientSession me = context.World.FindPlayer("Itsearchlang")!;
            MarketLedger ledger = MarketLedger.Of(context);
            Assert.Empty(ledger.Search("Roheisen"));
            foreach ((string language, string typed) in new[] { ("de", "roheisen"), ("fr", "Fonte"), ("es", "arrabio"), ("tr", "pik demir"), ("zh", "生铁"), ("en", "pig iron"), ("de", "pig iron") })
            {
                me.Language = language;
                Assert.True(me.ArticleMatches(pigIron, typed), language + " " + typed);
                Assert.Contains(ledger.Search(typed, shown: me.English ? null : me.ArticleShown), f => f.Item == pigIron);
            }
            me.Language = "en";
            Assert.False(me.ArticleMatches(pigIron, "Roheisen"));
        }
    }

    private static readonly string[] Others = ["de", "fr", "es", "tr", "zh"];
    private static readonly HashSet<string> NotShown = [];

    private static readonly Lazy<Dictionary<string, string>> GameStrings = new(() =>
    {
        using JsonDocument d = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "strings.json")));
        return d.RootElement.GetProperty("Strings").EnumerateObject().ToDictionary(e => e.Name, e => e.Value.GetString() ?? "");
    });

    private sealed record Row(string Language, string Area, string At, string English, string Old, string Got, string WasLeft, string Left);

    /// <summary>Words that are the same in the language, or names that stay.</summary>
    private static bool Allowed(string language, string left) => left.Split(' ').All(w => Same[language].Contains(w));

    private static readonly Dictionary<string, HashSet<string>> Same = new()
    {
        ["de"] = new(["Bots", "Regatta"], StringComparer.OrdinalIgnoreCase),
        ["fr"] = new(["Bots", "duels", "Classes", "districts"], StringComparer.OrdinalIgnoreCase),
        ["es"] = new(["Bots", "bases"], StringComparer.OrdinalIgnoreCase),
        ["tr"] = [], ["zh"] = [],
    };

    private void Report(object value, string name)
    {
        string file = Path.Combine(TestEnvironment.RepositoryRoot, "TestResults", name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, JsonSerializer.Serialize(value, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true }));
    }

    /// <summary>The launcher is in English only, so the guide names its option as it stands there, in every language.</summary>
    private const string LauncherOption = "More outfits and weapons in shops";

    /// <summary>Four English words in a row that the translation still has: the test for long texts, where single words can be alike.</summary>
    private static string Phrase(string english, string got)
    {
        got = got.Replace(LauncherOption, " | ");
        static string[] Words(string s) => Regex.Matches(Regex.Replace(Shown(s), "`[^`]*`|\"[^\"]*\"|“[^”]*”|\\S+\\.png|\\*\\([^)]*\\)\\*", " | "), @"[\p{L}']+|[|/*,]").Select(m => m.Value).ToArray();
        string source = " " + string.Join(" ", Words(english)) + " ";
        string[] words = Words(got);
        for (int i = 0; i + 4 <= words.Length; i++)
        {
            string run = string.Join(" ", words[i..(i + 4)]);
            if (words[i..(i + 4)].All(w => w.Length > 1 && char.IsLetter(w[0])) && words[i..(i + 4)].Count(w => char.IsLower(w[0])) > 1 && source.Contains(" " + run + " ", StringComparison.Ordinal)) return run;
        }
        return "";
    }

    private static string Shown(string text) => Regex.Replace(text, @"\[\[\w+:[^|\]]*\|?|\\1c\d*#?|\\[LE][^#]*#|<[^>]*>|\{[^}]*\}", " ");

    /// <summary>Every word the language's own tables use (a name that stays, a word that is the same), and the personal names.</summary>
    private static HashSet<string> OwnWords(string language)
    {
        string root = TestEnvironment.RepositoryRoot;
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string text) { foreach (Match m in Regex.Matches(Shown(text), @"\p{L}{4,}")) words.Add(m.Value); }
        foreach (string folder in new[] { Path.Combine(root, "data", "i18n", language), Path.Combine(root, "data", "game", "generated", "i18n", language) })
            if (Directory.Exists(folder))
                foreach (string file in Directory.GetFiles(folder, "*.json").Where(f => Path.GetFileNameWithoutExtension(f) is not ("guides" or "system" or "bots" or "client-ui" or "provenance")))
                    foreach (string value in FlatJson.Parse(File.ReadAllText(file)).Values) Add(value);
        foreach (string line in File.ReadLines(Path.Combine(root, "data", "game", "npc-names.csv")).Skip(1)) Add(line.Split(',') is { Length: > 5 } c ? c[4] : "");
        return words;
    }

    /// <summary>The English words a translation still has and the language's own tables never use.</summary>
    private static string Left(string english, string got, HashSet<string> own)
    {
        var source = Regex.Matches(Shown(english), @"\p{L}{4,}").Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return string.Join(" ", Regex.Matches(Shown(got), @"\p{L}{4,}").Select(m => m.Value).Where(w => source.Contains(w) && !own.Contains(w)).Distinct());
    }

    private static void Drop(JsonNode? node, string field)
    {
        if (node is JsonObject o) { o.Remove(field); foreach (var p in o) Drop(p.Value, field); }
        else if (node is JsonArray a) foreach (JsonNode? child in a) Drop(child, field);
    }

    private static void Collect(JsonNode node, List<string> texts, string field = "")
    {
        if (node is JsonObject o) { foreach (var p in o) if (p.Value != null && p.Key is not ("T" or "Mark" or "Id" or "Scene")) Collect(p.Value, texts, p.Key); }
        else if (node is JsonArray a) { foreach (JsonNode? child in a) if (child != null) Collect(child, texts, field); }
        else if (node is JsonValue v && v.TryGetValue(out string? s)) texts.Add(s);
    }
}
