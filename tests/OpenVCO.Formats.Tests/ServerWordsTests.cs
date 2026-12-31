using System.Text;
using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;

namespace OpenVCO.Formats.Tests;

/// <summary>
/// The server speaks the player's language, and the autopilot, Auto Navigate and the client's windows know some of its lines by
/// their English words (GameClient.English / Notice, Loc.ToEnglish). Here every such word in the source is taken there and back.
/// </summary>
public sealed class ServerWordsTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        for (DirectoryInfo? at = new(AppContext.BaseDirectory); at != null; at = at.Parent)
            if (Directory.Exists(Path.Combine(at.FullName, "data", "i18n"))) return at.FullName;
        throw new DirectoryNotFoundException("data/i18n");
    }

    private static Dictionary<string, string> Table(string language, string name)
        => FlatJson.Parse(File.ReadAllText(Path.Combine(Root, "data", "i18n", language, name + ".json"), Encoding.UTF8));

    /// <summary>The server's way out and the client's way back.</summary>
    private static (Translator Out, Translator Back) Ways(string language)
    {
        var there = new Translator(language);
        var back = new Translator(language) { FromParts = false, ToEnglish = true };
        foreach (string name in new[] { "client-ui", "names", "system" })
        {
            Dictionary<string, string> table = Table(language, name);
            there.AddTable(table);
            var inverted = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string english, string own) in table)
                if (own.Length > 0 && own != english) inverted.TryAdd(own, english);
            back.AddTable(inverted);
        }
        return (there, back);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("tr")]
    [InlineData("zh")]
    public void The_name_of_a_person_and_what_he_says_stay_as_they_are(string language)
    {
        (Translator there, Translator back) = Ways(language);
        foreach (string name in new[] { "Marco", "Rosa", "Rose", "Perle", "Vogel", "Anker", "Marin", "Kaptan", "Pearl", "Captain" })
        {
            foreach (string line in new[] { $"{name} wants to trade with you. Select {name} and click Exchange to accept.", $"{name} refuses trade requests.",
                         $"{name} refuses team invitations.", $"{name} attacks you!", $"{name} attacks your ship!", $"The duel between {name} and Rosa begins! (5 seconds)" })
            {
                string shown = there.Translate(line);
                Assert.NotEqual(line, shown);
                Assert.Contains(name, shown);
                Assert.Equal(line, back.Translate(shown));
            }
            string said = there.Translate($"[Whisper] {name}: hm");
            Assert.StartsWith($"[Whisper] {name}: ", back.Translate(said));
        }
        // goods and enemies are still turned back: other code looks for them by their English names
        string gain = there.Translate("You defeated the Wolf.");
        Assert.Equal("You defeated the Wolf.", back.Translate(gain));
    }

    /// <summary>What the autopilot, Auto Navigate and Find NPC say about themselves, as the client's windows and the chat show it: no English
    /// word is left beside the names (Codex: "Find NPC: walking to Juice" in a Turkish chat).</summary>
    [Theory]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("tr")]
    [InlineData("zh")]
    public void What_the_autopilot_says_of_itself_is_told_in_the_players_language(string language)
    {
        var there = new Translator(language);
        foreach (string name in new[] { "client-ui", "names", "system" }) there.AddTable(Table(language, name));   // the client has no table of the bots
        var left = new List<string>();
        foreach (string line in new[]
                 {
                     "Find NPC: walking to Juice", "Find NPC: walking to Juice (Zzyx)", "Find NPC: walking to Juice again", "Talking to Juice", "Arrived at Juice", "Arrived beside Juice",
                     "Juice attacks you! Find NPC stopped.", "Juice attacks you: Find NPC stopped.", "Find NPC stopped: stuck at (1.0, 2.0) going to (3.0, 4.0)", "Juice is in another city.",
                     "Auto Navigate to Zzyx", "Auto Navigate stopped: the Docker does not answer", "Pirates sighted: Auto Navigate stopped.",
                     "Stop 1/2 Zzyx: going to the market", "Stop 1/2 Zzyx: repairing the ship", "Stop 1/2 Zzyx: buying provisions", "stop 1 Zzyx: 2 to do", "stop 1 Zzyx: nothing to do",
                     "round 1 done, money 500 (+20)", "Route done: 2 round(s), +300 silver.", "battle over: The sea is clear", "cannot buy Zzyx: the hold is full",
                     "sold 5 x Zzyx at 40", "bought 90 provisions (10 days for the crew)", "repaired the ship (100 % hull)", "Zzyx  buy 50   next stop +12", "Zzyx: buy 50 sells 60",
                 })
        {
            string shown = there.Translate(line);
            foreach (Match word in Regex.Matches(line, "[A-Za-z]{4,}"))
                if (word.Value is not ("Juice" or "Zzyx" or "Auto" or "Stop" or "stop" or "Pirates" or "provisions" or "route" or "Route" or "Docker") && Regex.IsMatch(shown, $@"\b{word.Value}\b"))
                { left.Add($"{line} -> {shown}"); break; }
        }
        Assert.True(left.Count == 0, string.Join("\n", left));
    }

    /// <summary>The window of the trade routes (client TradeRoutesPanel): every template it fills has a text of its own in every language
    /// (Codex, round 7: "Buy at Genoa" in a German window), and a filled line stays as it is when a label looks it up again.</summary>
    [Theory]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("tr")]
    [InlineData("zh")]
    public void The_window_of_the_trade_routes_is_told_in_the_players_language(string language)
    {
        var there = new Translator(language);
        foreach (string name in new[] { "client-ui", "names", "system" }) there.AddTable(Table(language, name));
        var left = new List<string>();
        foreach (string template in new[]
                 {
                     "Buy at {0}", "Sell at {0}", "Quests at {0}", "Pay up to {0}", "{0} (copy)", "{0}  buy {1}", "{0}  sells {1}", "{0}  buy {1}   next stop {2}",
                     "{0}   (sold here: low price)", "{0}  {1} x {2}  (accepted)", "{0}  buy {1} for {2}",
                     "{0} is not sold at the stops of this route. Add a stop where it is sold ({1}) and use + Quest there.",
                     "{0} is not sold at the stops of this route. Add a stop where it is sold and use + Quest there.",
                 })
        {
            string? known = there.TemplateText(template);
            if (known == null || known == template) { left.Add(template); continue; }
            string shown = string.Format(known, "Zzyx", "26", "Qqyx");
            if (there.Translate(shown) != shown) left.Add($"{shown} -> {there.Translate(shown)}");
        }
        foreach (string line in new[]
                 {
                     "2 stops, repairs below 60 % hull, until stopped", "2 stops, repairs below 60 % hull, 2 round(s)", "Stop 2 has no port.", "A route needs at least two stops.",
                     "60 x Zzyx to Qqyx in Vvyx", "60 x Zzyx to Qqyx in Vvyx  (not taken yet)", "60 x Zzyx to Qqyx in Vvyx  (delivered 20 of 60)", "until 10 are aboard",
                     "stop 2: no NPC for repairing the ship in port Zzyx", "Running from the enemy (hull 30 %)", "accepted quest Mr. Ether's Cigarette Factory",
                 })
        {
            string shown = there.Translate(line);
            foreach (Match word in Regex.Matches(line, "[A-Za-z]{4,}"))
                if (word.Value is not ("Zzyx" or "Qqyx" or "Vvyx" or "Ether" or "Cigarette" or "Factory") && Regex.IsMatch(shown, $@"\b{word.Value}\b")
                    && !(language == "fr" && word.Value == "port"))
                { left.Add($"{line} -> {shown}"); break; }
        }
        Assert.True(left.Count == 0, string.Join("\n", left));
    }

    private static readonly Regex Compared = new(@"\b(?:text|answer|last|line)\.(?:StartsWith|EndsWith|Contains|IndexOf)\(""((?:[^""\\]|\\.){6,})""", RegexOptions.CultureInvariant);

    /// <summary>The autopilot's readers of server lines; what else is in OpenVCO.Bots runs only for bots, who are sent English.</summary>
    private static readonly string[] Readers =
        ["Autopilot/SeaWatch.cs", "Autopilot/TradeRouteBehaviour.cs", "Behaviours/BotCombatSkills.cs", "Behaviours/PetBehaviours.cs", "Navigation/Navigator.cs",
         "Navigation/NpcFinder.cs", "Navigation/VoyagePilot.cs", "Perception/BotPerception.cs"];

    /// <summary>Lines that come back with other words, looked at one by one: the reader knows both, or it makes no difference to the player.</summary>
    private static readonly Dictionary<string, string> Known = new(StringComparer.Ordinal)
    {
        ["You need the "] = "Navigator also takes \"You need \"",
        ["needs no repair"] = "BotCombatSkills also takes \"does not need any repair\"",
        [" against "] = "arena, bots only",
    };

    [Theory]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("tr")]
    [InlineData("zh")]
    public void Every_server_line_the_autopilot_knows_by_its_words_is_known_in_every_language(string language)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (string reader in Readers)
            foreach (Match m in Compared.Matches(File.ReadAllText(Path.Combine(Root, "src", "OpenVCO.Bots", reader)))) words.Add(Regex.Unescape(m.Groups[1].Value));
        // lists of such words: EncounterLines, ProvisionLines
        foreach (string reader in Readers)
            foreach (Match list in Regex.Matches(File.ReadAllText(Path.Combine(Root, "src", "OpenVCO.Bots", reader)), @"\bstring\[\] \w+Lines =\s*(?:new\[\]\s*)?\{([^}]*)\}"))
                foreach (Match m in Regex.Matches(list.Groups[1].Value, @"""((?:[^""\\]|\\.)+)""")) words.Add(Regex.Unescape(m.Groups[1].Value));
        Assert.Contains("engages you", words);
        Assert.True(words.Count > 60, $"only {words.Count} comparisons found in the source");
        (Translator there, Translator back) = Ways(language);
        string[] names = ["Pedro Silva", "Quint Hale", "Mara Voss", "Ibn Said", "Olga Brandt", "Tom Reed", "Jan Kok", "Lea Roy"];
        var lost = new List<string>();
        int seen = 0;
        foreach (string key in Table(language, "system").Keys)
        {
            string[] inside = words.Where(w => key.Contains(w, StringComparison.Ordinal)).ToArray();
            if (inside.Length == 0) continue;
            foreach (bool numbers in new[] { false, true })
            {
                string line = Regex.Replace(key, @"\{(\d+)\}", m => numbers ? (12 + int.Parse(m.Groups[1].Value)).ToString() : names[int.Parse(m.Groups[1].Value) % names.Length]);
                string shown = there.Translate(line);
                if (shown == line) continue;
                seen++;
                string again = back.Translate(shown);
                foreach (string w in inside)
                    if (!again.Contains(w, StringComparison.Ordinal) && !Known.ContainsKey(w)) lost.Add($"\"{w}\" of \"{line}\": shown \"{shown}\", back \"{again}\"");
            }
        }
        Assert.True(seen > 60, $"only {seen} lines looked at");
        Assert.True(lost.Count == 0, string.Join("\n", lost.Distinct().Take(20)));
    }

    /// <summary>A text of the server compared as it came fails for everybody who does not play in English.</summary>
    [Fact]
    public void No_server_text_is_compared_with_English_words_as_it_came()
    {
        var raw = new Regex(@"(?<!English\(|Notice\()\b(?:message|msg|m|e|entry|option|dialogueLine)\.Text(?:\s*\?\?\s*"""")?\)?\s*(?:\.(?:StartsWith|EndsWith|Contains|IndexOf)\(|==\s*)\$?""([^""]*[A-Za-z]{3}[^""]*)""", RegexOptions.CultureInvariant);
        var command = new Regex(@"^[A-Za-z]*[a-z][A-Z]\w* ?$", RegexOptions.CultureInvariant);   // "scPetShow", "TownSeats ": script commands are not translated
        // an option of a dialogue known by its text: "line.Text.StartsWith", or the text made small letters first (the Navigator looked for
        // "sail off" that way, and in five languages no ship left a port by its Shipyard Boss)
        var option = new Regex(@"\bline\.Text\s*\.(?:StartsWith|EndsWith|Contains|IndexOf)\(|\.Text\s*\.To(?:Lower|Upper)(?:Invariant)?\(", RegexOptions.CultureInvariant);
        string[] botsOnly = ["Behaviours/PartyBehaviours.cs", "Behaviours/ShipRebuildBehaviour.cs", "Behaviours/SocialBehaviours.cs"];   // they are sent English
        var found = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Root, "src", "OpenVCO.Bots"), "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(Path.Combine(Root, "src", "OpenVCO.Bots"), file).Replace('\\', '/');
            if (name.StartsWith("obj/") || name.StartsWith("bin/")) continue;
            string[] lines = File.ReadAllLines(file);
            if (!botsOnly.Contains(name))
                for (int i = 0; i < lines.Length; i++) if (option.IsMatch(lines[i])) found.Add($"{name}:{i + 1}: {lines[i].Trim()}");
            for (int i = 0; i < lines.Length; i++)
                if (raw.Match(lines[i]) is { Success: true } m && !command.IsMatch(m.Groups[1].Value)) found.Add($"{name}:{i + 1}: {lines[i].Trim()}");
        }
        Assert.True(found.Count == 0, "use a number, GameClient.Notice(text) or GameClient.English(text):\n" + string.Join("\n", found));
    }
}
