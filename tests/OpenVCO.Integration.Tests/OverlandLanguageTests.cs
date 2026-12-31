using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Texts left in English on the roads that are translated: the Honey Road of the tutorial and Athens with the stops of its region.</summary>
public sealed class OverlandLanguageTests
{
    private static readonly string[] Languages = ["de", "fr", "es", "tr", "zh"];
    private static readonly string[] Spoken = ["Greeting", "Rules", "Hearsay", "Arrive", "Says", "Text", "Say", "Cry"];
    private static string Roads => Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "overland");

    private static JsonDocument Read(string name)
        => JsonDocument.Parse(File.ReadAllText(Path.Combine(Roads, name + ".json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

    /// <summary>What a language says itself; overland-english.json only lists the names that stay English.</summary>
    private static Dictionary<string, string> Table(string language)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language), "*.json").Where(f => Path.GetFileName(f) != "overland-english.json"))
            foreach ((string key, JsonElement value) in JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(file))!)
                if (value.ValueKind == JsonValueKind.String) table[key] = value.GetString()!;
        return table;
    }

    /// <summary>Read from the roads themselves, not from the English catalogue: a road that was never put into the catalogue is found as well.</summary>
    [Theory]
    [InlineData("athens-honey-road")]
    [InlineData("athens")]
    [InlineData("shared-a")]
    public void Nothing_on_the_Honey_Road_and_in_Athens_is_left_in_English(string road)
    {
        var said = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        void Walk(JsonElement o, string under)
        {
            if (o.ValueKind == JsonValueKind.Array) foreach (JsonElement x in o.EnumerateArray()) Walk(x, under);
            else if (o.ValueKind == JsonValueKind.Object) foreach (JsonProperty p in o.EnumerateObject()) Walk(p.Value, p.Name);
            else if (o.ValueKind == JsonValueKind.String && o.GetString() is { } text && text.Any(char.IsLetter))
            {
                if (Spoken.Contains(under)) said.Add(text);
                else if (under is "Name" or "Title" or "Why") names.Add(text);
            }
        }
        using JsonDocument file = Read(road);
        Walk(file.RootElement, "");
        Assert.True(said.Count > 50, "the road was not read");
        var left = new List<string>();
        foreach (string language in Languages)
        {
            Dictionary<string, string> table = Table(language);
            // a person's name may be the same in both languages, a sentence never is
            left.AddRange(said.Where(t => !table.TryGetValue(t, out string? own) || own == t).Concat(names.Where(t => !table.ContainsKey(t))).Select(t => $"{language}: {t}"));
        }
        Assert.True(left.Count == 0, $"{left.Count} texts of {road} are left in English:\n" + string.Join("\n", left.Take(20)));
    }

    /// <summary>What stands round the conversations of every city: the lengths, the roads' names and the lines put together from them.</summary>
    [Fact]
    public void The_lengths_and_names_of_the_roads_are_translated_everywhere()
    {
        using JsonDocument rules = Read("rules");
        string[] lengths = [.. rules.RootElement.GetProperty("Lengths").EnumerateArray().Select(l => l.GetProperty("Name").GetString()!)];
        var roads = new List<string>();
        foreach (string path in Directory.GetFiles(Roads, "*.json"))
        {
            using JsonDocument file = Read(Path.GetFileNameWithoutExtension(path));
            if (file.RootElement.ValueKind == JsonValueKind.Object && file.RootElement.TryGetProperty("Waymaster", out _)) roads.Add(file.RootElement.GetProperty("Name").GetString()!);
        }
        Assert.Equal(3, lengths.Length);
        Assert.True(roads.Count > 50);
        var bad = new List<string>();
        var tables = Localizer.ForRoot(TestEnvironment.RepositoryRoot, "", new Dictionary<string, string>());
        foreach (string language in Languages)
        {
            Dictionary<string, string> table = Table(language);
            var text = tables.Of(language);
            void Whole(string name, string line)
            {
                if (!table.TryGetValue(name, out string? own)) { bad.Add($"{language}: {name}"); return; }
                string shown = text.Translate(line);
                if (!shown.StartsWith(own, StringComparison.Ordinal) || shown.Contains("stop", StringComparison.Ordinal)) bad.Add($"{language}: {line} -> {shown}");
            }
            foreach (string length in lengths) Whole(length, length + ", 10 stops");
            foreach (string road in roads.Where(r => r != "Seward")) Whole(road, road + ": stop 3 of 10");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(20)));
    }
}

public sealed partial class OverlandTests
{
    /// <summary>The pages as they arrive: the Waymaster of Athens and of a city whose conversations are English, and Photini at the first fork.</summary>
    [ClientInstallFact]
    public async Task The_Waymaster_and_the_first_fork_speak_the_players_language()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"), shipped: true);
        using Player p = await JoinAsync(server, "overlandlang");
        var english = new System.Text.RegularExpressions.Regex(@"\b(day|week|inland|road|stops?|about|supplies|silver|steps|experience|hard|alone|today|behind|the|stream|ridge|shade)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var left = new List<string>();
        void Look(string language, string where, IEnumerable<string> lines) => left.AddRange(lines.Where(l => english.IsMatch(l)).Select(l => $"{language}, {where}: {l}"));
        string[] languages = ["fr", "es", "tr", "zh", "de"];
        p.On(() => p.Session.SetMoney(100000));
        foreach (string city in new[] { "istanbul", "athens" })
        {
            OverlandTrip trip = p.Directory.Book.Trip(city)!;
            int way = server.Context.Data.Npcs.Values.Single(n => n.Title == "Waymaster" && n.Scene == trip.Waymaster.Scene).Id;
            p.On(() => p.Session.Travel(trip.Waymaster.Scene));
            Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == trip.Waymaster.Scene && p.Client.World.Entities.ContainsKey(way), Wait), "no Waymaster in " + city);
            foreach (string language in languages)
            {
                p.On(() => p.Session.Language = language);
                NpcDialogueMessage page = await Talk(p, way);
                Assert.True(page.Entries.Count(e => e.Number >= ClientSession.FirstOverlandOption) >= 4);
                Look(language, city, page.Entries.Where(e => city == "athens" || e.Number >= ClientSession.FirstOverlandOption).Select(e => e.Text));
                if (city == "athens" && language == "de") await Choose(p, way, page, "Die Honigstraße", () => p.Run != null);
            }
        }
        await Arrived(p);
        int pack = PersonOf(p, "pack");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.Entities.ContainsKey(pack), Wait), "no Photini");
        foreach (string language in languages)
        {
            p.On(() => p.Session.Language = language);
            Look(language, "first fork", (await Talk(p, pack)).Entries.Select(e => e.Text));
        }
        Look("de", "chat", p.Heard.Where(h => h.StartsWith("Photini", StringComparison.Ordinal)));
        Assert.True(left.Count == 0, string.Join("\n", left.Distinct()));
    }

    private static readonly System.Text.RegularExpressions.Regex FrameWords = new(@"\b(a|day|days|week|inland|road|roads|stops?|about|supplies|silver|steps?|experience|hard|alone|today|behind|the|you|your|of|and|with|from|enemies|quarter|expedition|party|chance|hit|points|rest|home|nothing|stuck|bring|keep|find|pays?|works?|settled|over|done|bag|donkey|last|fight|danger|voices|riddle|quiet|camp|until|end|hour|minutes|unknown|something|is|are|not|this|here|level|lasts|ready)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    /// <summary>Words of the frame that the language has as well.</summary>
    private static readonly Dictionary<string, string[]> SameWord = new()
    {
        ["de"] = ["expedition", "rest", "last", "party", "hat", "die", "chance"], ["fr"] = ["a", "danger", "points", "camp", "chance", "minutes", "es", "stop", "pays"], ["es"] = ["a"], ["tr"] = [], ["zh"] = [],
    };

    /// <summary>Every road of every city in five languages: the Waymaster's page and rules, the Packmaster's page before and after a stop, the choice before
    /// the last stop, going home, and the lines in the chat. What people say on the roads outside Athens may be English, nothing around it.</summary>
    [ClientInstallFact]
    public async Task What_stands_around_the_talk_is_translated_on_every_road()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"), shipped: true);
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "overlandwide", Password = "secret", OpensRooms = true });
        var lines = new List<string>();
        var pages = new List<JsonElement>();
        var piece = new System.Text.StringBuilder();
        client.SystemMessageReceived += m => lines.Add(m.Text);
        client.ScriptReceived += m =>
        {
            ScriptCommand command = ScriptCommand.Parse(m.Text);
            if (command.Verb != "NpcPage") return;
            if (command.Words[1] == "0") piece.Clear();
            piece.Append(command.Words[3]);
            if (piece.Length == int.Parse(command.Words[2])) pages.Add(JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(piece.ToString())));
        };
        await client.JoinAsync("overlandwide");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (server.Context.World.Sync) session = server.Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals("overlandwide", StringComparison.OrdinalIgnoreCase));
            return session != null && client.World.Self.MoveCount > 0;
        }, Wait), "not in the world");
        using var p = new Player { Server = server, Client = client, Session = session! };
        p.On(() => p.Session.Character.HasEveryAchievement(server.Context)); // else the line of one arrives a turn later, in the language before
        client.Command("Talk window new");
        Assert.True(await client.PumpUntilAsync(() => session!.TalkPages, Wait), "no pages");
        object? Call(string method, params object?[] with) => typeof(ClientSession).GetMethods(Any).First(m => m.Name == method && m.GetParameters().Length == with.Length && m.GetParameters().Zip(with).All(x => x.Second == null || x.First.ParameterType.IsInstanceOfType(x.Second))).Invoke(p.Session, with);

        string[] languages = ["de", "fr", "es", "tr", "zh"];
        var bad = new SortedDictionary<string, string>(StringComparer.Ordinal); // each kind of line once
        int seen = 0, mark = 0;
        async Task Said(string language, string where, HashSet<string> spoken, Action act)
        {
            string end = "[[" + ++mark + "]]";
            pages.Clear();
            lines.Clear();
            p.On(() => { p.Session.Language = language; act(); p.Session.SystemMessage(OpenVCO.Formats.I18n.Translator.AsItIs + end); });
            Assert.True(await client.PumpUntilAsync(() => lines.Any(l => l.Contains(end)), Wait), where + ": nothing arrives");
            void Look(string? text)
            {
                if (string.IsNullOrEmpty(text) || text.Contains(end)) return;
                seen++;
                string rest = text;
                // names and speeches of the road stay as they are written; the longest first
                if (!spoken.Contains(text)) foreach (string own in spoken.Where(s => s.Length > 2 && text.Contains(s, StringComparison.Ordinal)).OrderByDescending(s => s.Length)) rest = rest.Replace(own, "");
                else return;
                if (FrameWords.Matches(rest).Any(m => !SameWord[language].Contains(m.Value.ToLowerInvariant()))) bad.TryAdd($"{language}: {System.Text.RegularExpressions.Regex.Replace(rest, @"\d+", "#")}", $"{where}: {text}");
            }
            foreach (string line in lines.ToList()) Look(line);
            foreach (JsonElement page in pages.ToList())
            {
                foreach (string part in new[] { "Heading", "Speech", "Warning", "FactsTitle" }) Look(page.GetProperty(part).GetString());
                foreach (string list in new[] { "Facts", "Answers" })
                    foreach (JsonElement row in page.GetProperty(list).EnumerateArray())
                        foreach (JsonProperty cell in row.EnumerateObject()) if (cell.Value.ValueKind == JsonValueKind.String && cell.Name != "Mark") Look(cell.Value.GetString());
            }
        }

        int turn = 0;
        foreach (OverlandTrip trip in p.Directory.Book.Trips)
        {
            string language = languages[turn++ % 5];
            var spoken = new HashSet<string>(trip.Stops.SelectMany(s => s.Talk.SelectMany(t => t.Answers.Select(a => a.Text).Concat(t.Instead.Select(i => i.Says)).Append(t.Says)).Concat(s.Ends.Values.Select(e => e.Say))
                .Concat(s.People.SelectMany(x => new[] { x.Name, x.Title })).Append(s.Name).Append(s.Hearsay).Append(s.Arrive)).Concat(trip.Waymaster.Rules).Append(trip.Waymaster.Greeting).Append(trip.Waymaster.Name)
                .Append(trip.Packmaster.Greeting).Append(trip.Packmaster.Name).Where(s => s.Length > 0), StringComparer.Ordinal);
            NpcDefinition way = server.Context.Data.Npcs.Values.Single(n => n.Title == "Waymaster" && n.Scene == trip.Waymaster.Scene);
            p.On(() => { p.Session.SetMoney(1000000); if (p.Session.Scene != way.Scene) p.Session.Travel(way.Scene); });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == way.Scene, Wait), "not in the city of " + trip.Key);
            foreach (string l in languages) await Said(l, trip.Key + " Waymaster", spoken, () => { Call("WaymasterPage", way, trip); Call("RulesPage", way, trip, 0); });
            Assert.True(p.On(() => p.Session.StartOverland(trip, trip.IsFixed ? trip.Fixed.Count : 15, seed: 7)), trip.Key + " cannot be begun");
            await Arrived(p);
            foreach (string l in languages) await Said(l, trip.Key + " Packmaster", spoken, () => { Call("PackmasterPage", p.Live); Call("HomePage", p.Live); });
            await Said(language, trip.Key + " settled", spoken, () =>
            {
                Call("FeelOnTheRoad", p.Live, trip.Stops.SelectMany(s => s.Talk).SelectMany(t => t.Do.Feel).FirstOrDefault() ?? new OverlandFeeling { Effect = "ROAD_BRUISED", Why = "from a comb of thyme honey" });
                Call("SettleStop", p.Live, p.Live.Stop.Ends.Keys.First());
            });
            foreach (string l in languages) await Said(l, trip.Key + " ways", spoken, () => Call("PackmasterPage", p.Live));
            if (!trip.IsFixed)
                foreach (string l in languages) await Said(l, trip.Key + " before the end", spoken, () => { p.Run!.Stop = p.Run.Length - 1; p.Run.Offered.Clear(); Call("PackmasterPage", p.Live); });
            await Said(language, trip.Key + " home", spoken, () => p.Session.OverlandEnds("early", travel: true));
        }
        Assert.True(seen > 5000, $"only {seen} texts were looked at");
        Assert.True(bad.Count == 0, $"{bad.Count} kinds of lines with English in them:\n" + string.Join("\n", bad.Take(80).Select(b => $"{b.Key}  <- {b.Value}")));
    }
}
