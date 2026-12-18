using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A stand-in for a local model server: an OpenAI-compatible /v1/chat/completions on 127.0.0.1 (a bare TCP listener, no
/// GPU, no model). It records each request body and answers with what <see cref="Answer"/> returns, after <see cref="Delay"/>.
/// </summary>
internal sealed class StubModelServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    public ConcurrentQueue<string> Bodies { get; } = new();
    public Func<JsonNode, string> Answer { get; set; } = _ => "ok";
    public TimeSpan Delay { get; set; }
    public int Status { get; set; } = 200;
    public string Endpoint => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/v1/chat/completions";

    public StubModelServer()
    {
        _listener.Start();
        _ = Task.Run(AcceptAsync);
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (Exception) { return; }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                var buffer = new List<byte>();
                var chunk = new byte[4096];
                int headerEnd = -1, length = 0;
                while (true)
                {
                    int read = await stream.ReadAsync(chunk, _stop.Token);
                    if (read == 0) return;
                    buffer.AddRange(chunk.Take(read));
                    if (headerEnd < 0)
                    {
                        string text = Encoding.ASCII.GetString(buffer.ToArray());
                        headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                        if (headerEnd >= 0)
                        {
                            foreach (string line in text[..headerEnd].Split("\r\n"))
                                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line[15..].Trim());
                            headerEnd += 4;
                        }
                    }
                    if (headerEnd >= 0 && buffer.Count - headerEnd >= length) break;
                }
                string body = Encoding.UTF8.GetString(buffer.ToArray(), headerEnd, length);
                Bodies.Enqueue(body);
                if (Delay > TimeSpan.Zero) await Task.Delay(Delay, _stop.Token);
                string content = Answer(JsonNode.Parse(body)!);
                string json = new JsonObject
                {
                    ["choices"] = new JsonArray { new JsonObject { ["index"] = 0, ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content } } },
                }.ToJsonString();
                byte[] payload = Encoding.UTF8.GetBytes(json);
                string head = $"HTTP/1.1 {Status} X\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _stop.Token);
                await stream.WriteAsync(payload, _stop.Token);
            }
            catch (Exception)
            {
                // the client gave up (timeout test)
            }
        }
    }

    /// <summary>The FACTS line of a request's user message.</summary>
    public static string Facts(JsonNode request)
    {
        string user = request["messages"]![1]!["content"]!.GetValue<string>();
        int at = user.IndexOf("FACTS: ", StringComparison.Ordinal);
        return at >= 0 ? user[(at + 7)..] : "";
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}

/// <summary>
/// The local-model option for bot chat (docs/bots.md "Local model option"), tested against <see cref="StubModelServer"/>
/// only: loopback-only endpoints, the output filter, the request (exactly the documented fields), cache, timeout and busy
/// fallbacks, a full bot saying the model's line or its template line, and bot memory of players kept across a restart.
/// </summary>
[Collection("server")]
public sealed class LocalModelTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public LocalModelTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    [Theory]
    [InlineData("http://127.0.0.1:11434/v1/chat/completions", true)]
    [InlineData("http://localhost:1234/v1/chat/completions", true)]
    [InlineData("http://[::1]:8080/v1/chat/completions", true)]
    [InlineData("https://127.0.0.1/v1/chat/completions", true)]
    [InlineData("http://192.168.1.20:11434/v1/chat/completions", false)]
    [InlineData("http://10.0.0.1/v1/chat/completions", false)]
    [InlineData("https://api.openai.com/v1/chat/completions", false)]
    [InlineData("http://127.0.0.1.example.com/v1/chat/completions", false)]
    [InlineData("http://localhost.example.com/v1", false)]
    [InlineData("http://user:pw@127.0.0.1/v1", false)]
    [InlineData("ftp://127.0.0.1/x", false)]
    [InlineData("not a url", false)]
    public void Only_endpoints_on_this_machine_are_accepted(string endpoint, bool accepted)
    {
        Assert.Equal(accepted, LocalChatModel.IsLocal(endpoint, out _, out string reason));
        if (!accepted) _output.WriteLine(reason);
        Assert.Null(LocalChatModel.Create(new LocalModelSettings { Enabled = !accepted, Endpoint = endpoint }));
        if (accepted) Assert.NotNull(LocalChatModel.Create(new LocalModelSettings { Enabled = true, Endpoint = endpoint }));
    }

    [Fact]
    public void The_option_is_off_by_default()
    {
        Assert.False(new LocalModelSettings().Enabled);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.Admin.AllAccountsAreAdmins = true; // GM / QA commands drive the test
        Assert.False(settings.Bots.LocalModel.Enabled);
        Assert.Null(LocalChatModel.Create(settings.Bots.LocalModel));
    }

    private static ChatPrompt Prompt(string facts, bool bot = false) => new()
    {
        Bot = "Marco", Persona = "trader", Tone = "business", Level = 37, BestSkill = "fencing", Doing = "on a trade run", Place = "Athens Port",
        Player = "Ike", PlayerSaid = "where can i buy inferior pickaxe?", Intent = "WhereBuy", Facts = facts, AskedIfBot = bot,
    };

    [Fact]
    public void The_filter_keeps_facts_and_period_voice()
    {
        ChatPrompt p = Prompt("Inferior Pickaxe: Blacksmith in Athens City, 80 silver");
        Assert.Equal("blacksmith in athens city has inferior pickaxe, 80 silver", ChatFilter.Accept("blacksmith in athens city has inferior pickaxe, 80 silver", p));
        Assert.Equal("blacksmith in athens city, inferior pickaxe 80 silver np", ChatFilter.Accept("Marco: \"blacksmith in athens city, inferior pickaxe 80 silver np\"\nsecond line", p));
        Assert.Null(ChatFilter.Accept("blacksmith in athens city has inferior pickaxe, 75 silver", p));          // changed price
        Assert.Null(ChatFilter.Accept("blacksmith in athens city has inferior pickaxe, 80 silver, 2 left", p));  // invented number
        Assert.Null(ChatFilter.Accept("the shop in athens has inferior pickaxe, 80 silver", p));                 // lost the shop
        Assert.Null(ChatFilter.Accept("see www.vco-wiki.com: blacksmith athens city inferior pickaxe 80", p));  // link
        Assert.Null(ChatFilter.Accept("as an AI, blacksmith in athens city sells inferior pickaxe for 80", p));  // machine
        Assert.Null(ChatFilter.Accept("blacksmith in athens city, inferior pickaxe 80 silver \U0001F600", p));     // emoji
        Assert.Null(ChatFilter.Accept("google it lol, blacksmith in athens city, inferior pickaxe 80", p));      // modern
        Assert.Null(ChatFilter.Accept(new string('a', 81), Prompt("ok")));
        Assert.Null(ChatFilter.Accept("", p));
        ChatPrompt botQuestion = Prompt("lol im not a bot", bot: true);
        Assert.Equal("haha no, just slow at typing", ChatFilter.Accept("haha no, just slow at typing", botQuestion));
        Assert.Null(ChatFilter.Accept("yes i am a bot", botQuestion));
        Assert.Null(ChatFilter.Accept("i'm an assistant", botQuestion));
    }

    [Fact]
    public async Task The_request_carries_only_the_documented_fields_and_answers_are_cached()
    {
        using var stub = new StubModelServer { Answer = r => "yo, " + StubModelServer.Facts(r).ToLowerInvariant() };
        using LocalChatModel model = LocalChatModel.Create(new LocalModelSettings { Enabled = true, Endpoint = stub.Endpoint, Model = "stub-1b", TimeoutMs = 2000 })!;
        ChatPrompt prompt = Prompt("Inferior Pickaxe: Blacksmith in Athens City, 80 silver");
        prompt.Memory = "talked 2 time(s) before, last about WhereBuy Rope";
        string? line = await model.ComposeAsync(prompt);
        Assert.Equal("yo, inferior pickaxe: blacksmith in athens city, 80 silver", line);
        Assert.Equal(line, ChatFilter.Accept(line, prompt));
        Assert.Single(stub.Bodies);
        stub.Bodies.TryPeek(out string? body);
        _output.WriteLine(body);
        JsonObject request = JsonNode.Parse(body!)!.AsObject();
        Assert.Equal(new[] { "max_tokens", "messages", "model", "stream", "temperature" }, request.Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal("stub-1b", request["model"]!.GetValue<string>());
        JsonArray messages = request["messages"]!.AsArray();
        Assert.Equal(2, messages.Count);
        Assert.Equal(prompt.SystemText(), messages[0]!["content"]!.GetValue<string>());
        Assert.Equal(prompt.UserText(), messages[1]!["content"]!.GetValue<string>());
        foreach (string field in new[] { "Marco", "37", "fencing", "on a trade run", "Athens Port", "Ike", "where can i buy inferior pickaxe?", "WhereBuy Rope", "Blacksmith in Athens City, 80 silver" })
            Assert.Contains(field, prompt.SystemText() + prompt.UserText());
        // the same answer again: from the cache, no request
        Assert.Equal(line, await model.ComposeAsync(prompt));
        Assert.Single(stub.Bodies);
        Assert.Equal(1, model.CacheHits);
    }

    [Fact]
    public async Task A_slow_failing_or_busy_model_gives_null_quickly()
    {
        using var slow = new StubModelServer { Delay = TimeSpan.FromSeconds(5) };
        using LocalChatModel model = LocalChatModel.Create(new LocalModelSettings { Enabled = true, Endpoint = slow.Endpoint, TimeoutMs = 300, MaxConcurrent = 1 })!;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Task<string?> first = model.ComposeAsync(Prompt("a"));
        // the one slot is taken: the next bot gets null at once
        Assert.Null(await model.ComposeAsync(Prompt("b")));
        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(200), "a busy composer blocked");
        Assert.Null(await first);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"the timeout did not hold ({watch.Elapsed.TotalSeconds:F1} s)");
        Assert.Equal(1, model.Busy);
        Assert.Equal(1, model.Failures);
        using var broken = new StubModelServer { Status = 500 };
        using LocalChatModel failing = LocalChatModel.Create(new LocalModelSettings { Enabled = true, Endpoint = broken.Endpoint, TimeoutMs = 1000 })!;
        Assert.Null(await failing.ComposeAsync(Prompt("c")));
        // nothing listening at all
        using LocalChatModel nobody = LocalChatModel.Create(new LocalModelSettings { Enabled = true, Endpoint = "http://127.0.0.1:9/v1/chat/completions", TimeoutMs = 1000 })!;
        Assert.Null(await nobody.ComposeAsync(Prompt("d")));
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            if (condition()) return true;
            await Task.Delay(100);
        }
        return condition();
    }

    /// <summary>
    /// A full bot with the stub as its model: the shop question is answered with the model's line (built from the facts it
    /// was sent); a model that writes "as an AI" or answers too late is replaced by the template line, said in time.
    /// </summary>
    [ClientInstallFact]
    public async Task A_full_bot_says_the_models_line_or_its_template_line()
    {
        var server = _fixture.Server!;
        ChatBoard.Reset();
        Acquaintances.Reset();
        GreetingEtiquette.Reset();
        using var stub = new StubModelServer { Answer = r => "hey, " + StubModelServer.Facts(r).ToLowerInvariant() };
        using LocalChatModel model = LocalChatModel.Create(new LocalModelSettings { Enabled = true, Endpoint = stub.Endpoint, TimeoutMs = 1500 })!;
        var runner = new BotRunner(new BotRunnerOptions { ListPort = server.ListPort, ClientPath = TestEnvironment.ClientPath, Atlas = Atlas, Seed = 61 }, _ => new WanderBrain());
        using var stop = new CancellationTokenSource();
        Persona persona = PersonaCatalog.Socialite().Clone("Modela");
        persona.Chattiness = 1.5;
        foreach (string key in persona.Weights.Keys.ToList()) persona.Weights[key] = key is "Defend" or "Rest" ? persona.Weights[key] : 0;
        PersonaBrain brain = PersonaBrain.Create(persona);
        (BotHandle handle, Task loop) = runner.StartBot("Modela", brain, stop.Token, 300, c => c.ChatComposer = model);

        using var human = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "modelasker", Password = "x" });
        var said = new ConcurrentQueue<(DateTime At, string Text)>();
        human.ChatReceived += line => { if (line.Kind == ChatKind.Say && line.Speaker == "Modela") said.Enqueue((GameClock.UtcNow, line.Text)); };
        await human.JoinAsync("ModelAsker");
        try
        {
            Assert.True(await human.PumpUntilAsync(() => human.World.Players.Any(p => p.Name == "Modela"), TimeSpan.FromSeconds(40)), "the bot never showed up");
            var pump = Task.Run(async () => { while (!stop.IsCancellationRequested) { human.Pump(); await Task.Delay(50); } });
            Entity bot = human.World.Players.First(p => p.Name == "Modela");
            (float bx, float bz) = bot.PositionAt(GameClient.Now);
            human.MoveTo(bx + 2f, bz);
            await WaitAsync(() => false, TimeSpan.FromSeconds(4));

            async Task<string?> AskAsync(string text)
            {
                await WaitAsync(() => false, TimeSpan.FromSeconds(5)); // the bot's own line gap
                DateTime asked = GameClock.UtcNow;
                human.Say(text);
                await WaitAsync(() => said.Any(s => s.At >= asked), TimeSpan.FromSeconds(12));
                await WaitAsync(() => false, TimeSpan.FromSeconds(1));
                string? reply = said.Where(s => s.At >= asked).Select(s => s.Text).FirstOrDefault();
                _output.WriteLine($"{text} -> {reply ?? "(nothing)"} ({(said.Where(s => s.At >= asked).Select(s => (s.At - asked).TotalSeconds).FirstOrDefault()):F1} s)");
                return reply;
            }

            (string key, string name, AtlasNpc shop) = ShopItem(WorldAtlas.PortOf(human.World.SceneId));
            string? first = await AskAsync($"where can i buy {name.ToLowerInvariant()}?");
            Assert.NotNull(first);
            Assert.StartsWith("hey, ", first);
            Assert.Contains(shop.Name.ToLowerInvariant(), first);
            Assert.Equal(1, brain.Brain.Reflexes.OfType<SocialReflex>().Single().Conversation.ModelLines);
            Assert.True(stub.Bodies.Count >= 1);

            // a model line the filter rejects: the template line instead
            stub.Answer = _ => "as an AI language model I cannot say";
            string? second = await AskAsync("how much is " + Atlas.DisplayName(Atlas.Markets.First(m => m.Produces.Count > 0).Produces.Keys.First()).ToLowerInvariant());
            Assert.NotNull(second);
            Assert.DoesNotContain("AI", second);

            // a model that is too slow: the template line, said within the timeout plus the typing time
            stub.Answer = _ => "too late";
            stub.Delay = TimeSpan.FromSeconds(6);
            string? third = await AskAsync("where is venice");
            Assert.NotNull(third);
            Assert.DoesNotContain("too late", third);
            Assert.Contains("Venice", third);
            Conversation conversation = brain.Brain.Reflexes.OfType<SocialReflex>().Single().Conversation;
            _output.WriteLine($"model lines {conversation.ModelLines}, fallbacks {conversation.ModelFallbacks}; requests {model.Requests}, failures {model.Failures}");
            Assert.True(conversation.ModelFallbacks >= 2);
            stop.Cancel();
            await pump;
        }
        finally
        {
            stop.Cancel();
            await loop.WaitAsync(TimeSpan.FromSeconds(10)).ContinueWith(_ => { });
            human.Disconnect();
            ChatBoard.Reset();
            Acquaintances.Reset();
        }
    }

    private static (string Key, string Name, AtlasNpc Shop) ShopItem(int port)
    {
        foreach (AtlasNpc npc in Atlas.Npcs.Where(n => WorldAtlas.PortOf(n.Scene) == port))
            foreach ((int view, List<string> shelf) in npc.Shop)
            {
                if (view == ViewId.TradeGoods) continue;
                foreach (string key in shelf)
                {
                    string name = Atlas.DisplayName(key);
                    if (name == key || name.Length < 5) continue;
                    ChatRead read = ChatParser.Read($"where can i buy {name.ToLowerInvariant()}?", "Nobody", Atlas);
                    if (read.Intent == ChatIntent.WhereBuy && read.Subject == key) return (key, name, npc);
                }
            }
        throw new InvalidOperationException("no shop article");
    }

    /// <summary>Bot memory of players is saved with the population store and read back by the next server (pruned).</summary>
    [ClientInstallFact]
    public async Task Bot_memory_of_players_survives_a_restart()
    {
        string work = Path.Combine(Path.GetTempPath(), "openvco-memory-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        EmulatorSettings Settings()
        {
            string root = TestEnvironment.RepositoryRoot;
            EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
            settings.Admin.AllAccountsAreAdmins = true; // GM / QA commands drive the test
            settings.ClientPath = TestEnvironment.ClientPath!;
            settings.ListPort = 0;
            settings.GamePort = 0;
            settings.Bots.Enabled = false;
            settings.PlayerBots.Count = 0;
            settings.AccountsFile = Path.Combine(work, "accounts.json");
            settings.GuildsFile = Path.Combine(work, "guilds.json");
            settings.LegacyCharactersFile = Path.Combine(work, "none.json");
            settings.Logging.File = Path.Combine(work, "emulator.log");
            settings.Population.Enabled = true;
            settings.Population.Size = 3;
            settings.Population.FullBots = false;
            settings.Population.InitialAgeDaysMax = 0;
            settings.Population.MinBotsAroundPlayer = 0;
            settings.Population.Guilds = false;
            settings.Population.Seed = 77;
            return settings;
        }
        Acquaintances.Reset();
        string botName;
        await using (EmbeddedServer first = await EmbeddedServer.StartAsync(Settings(), default, new EmbeddedServerOptions { ConfigureLogging = false }))
        {
            BotPopulation population = first.Population!;
            Assert.True(await WaitAsync(() => population.IsWarm, TimeSpan.FromSeconds(60)));
            botName = population.Bots[0].Name;
            Acquaintances.Remember(botName, "Ike", "WhereBuy", "IDName00000342", 1.5, false);
            Acquaintances.Remember(botName, "Kim", "", "", 2, true);
            Acquaintances.Remember("NotAPopulationBot", "Ike", "", "", 1, false);
            // an old one: pruned at save
            Func<DateTime> clock = Acquaintances.Clock;
            Acquaintances.Clock = () => GameClock.UtcNow.AddDays(-10);
            Acquaintances.Remember(botName, "Old", "", "", 1, false);
            Acquaintances.Clock = clock;
            population.Save();
        }
        string saved = File.ReadAllText(Directory.GetFiles(work, "population.json", SearchOption.AllDirectories).Single());
        Assert.Contains("\"Ike\"", saved);
        Assert.DoesNotContain("NotAPopulationBot", saved);
        Assert.DoesNotContain("\"Old\"", saved);
        Acquaintances.Reset();
        Assert.Null(Acquaintances.Recall(botName, "Ike"));
        await using (EmbeddedServer second = await EmbeddedServer.StartAsync(Settings(), default, new EmbeddedServerOptions { ConfigureLogging = false }))
        {
            Acquaintances.Memory? skipper = Acquaintances.Recall(botName, "Ike");
            Assert.NotNull(skipper);
            Assert.Equal("WhereBuy", skipper!.LastTopic);
            Assert.Equal(1.5, skipper.Friendliness);
            Assert.True(Acquaintances.Recall(botName, "Kim")!.Friend);
            Assert.Null(Acquaintances.Recall(botName, "Old"));
        }
        Acquaintances.Reset();
    }
}
