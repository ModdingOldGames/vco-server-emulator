using System.Collections.Concurrent;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Bots that talk (docs/bots.md "Interactivity"): the chat parser, answers from the game data, the chat limits, the
/// acquaintance memory, abstract-tier stories, and full bots in the start town answering a player's "hi", a "where can I
/// buy" question and a wave, within the limits.
/// </summary>
[Collection("server")]
public sealed class BotChatTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotChatTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    /// <summary>An article some shop of the port sells, whose name reads back to the same key, with that shop.</summary>
    private static (string Key, string Name, AtlasNpc Shop) ShopItemIn(int port)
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
        throw new InvalidOperationException($"no shop article in port {port}");
    }

    [ClientInstallFact]
    public void Parser_reads_intents_shorthand_and_game_names()
    {
        ChatRead Read(string text) => ChatParser.Read(text, "Marco Polo", Atlas);
        Assert.Equal(ChatIntent.Greeting, Read("hi").Intent);
        Assert.Equal(ChatIntent.Greeting, Read("hey marco").Intent);
        Assert.True(Read("hey marco").Named);
        Assert.False(Read("hey there").Named);
        Assert.Equal(ChatIntent.Party, Read("wanna pt?").Intent);
        Assert.Equal(ChatIntent.Level, Read("wat lvl r u").Intent);
        Assert.Equal(ChatIntent.Thanks, Read("thx m8").Intent);
        Assert.Equal(ChatIntent.Insult, Read("u noob").Intent);
        Assert.Equal(ChatIntent.CalledBot, Read("r u a bot?").Intent);
        Assert.Equal(ChatIntent.Farewell, Read("gtg cya").Intent);
        Assert.Equal(ChatIntent.HowAreYou, Read("how r u").Intent);
        Assert.Equal(ChatIntent.Compliment, Read("nice ship").Intent);
        Assert.Equal(ChatIntent.WhereHunt, Read("where to level?").Intent);
        // game names: a monster, a port, a trade good
        AtlasMonster monster = Atlas.Monsters.First(m => m.Name.Length >= 5 && !m.Name.Contains(' '));
        ChatRead hunt = Read($"where are the {BotKnowledge.Plural(monster.Name)}?");
        Assert.Equal(ChatIntent.WhereHunt, hunt.Intent);
        Assert.Equal(monster.Name, hunt.Subject, ignoreCase: true);
        ChatRead go = Read("how do i get to venice");
        Assert.Equal(ChatIntent.HowToGo, go.Intent);
        Assert.Equal("Venice", go.Subject);
        AtlasMarket market = Atlas.Markets.First(m => m.Produces.Count > 0);
        string good = market.Produces.Keys.First(k => Atlas.DisplayName(k) != k);
        ChatRead price = Read($"how much is {Atlas.DisplayName(good).ToLowerInvariant()}");
        Assert.Equal(ChatIntent.Price, price.Intent);
        _output.WriteLine($"{good} {Atlas.DisplayName(good)} -> {price}");
    }

    [ClientInstallFact]
    public void Answers_come_from_the_game_data()
    {
        int athens = Atlas.Scenes.Values.First(s => s.Place == "Athens" && s.Name.Contains("City")).Id;
        int port = WorldAtlas.PortOf(athens);
        (string key, string name, AtlasNpc shop) = ShopItemIn(port);
        string? where = BotKnowledge.WhereToBuy(Atlas, athens, key);
        _output.WriteLine($"where to buy {name}: {where}");
        Assert.NotNull(where);
        Assert.Contains(shop.Name, where);
        Assert.Contains(Atlas.NameOf(shop.Scene), where);
        // a trade good: the cheapest producer
        AtlasMarket market = Atlas.Markets.First(m => m.Produces.Count > 0);
        string good = market.Produces.Keys.First();
        AtlasMarket cheapest = Atlas.Markets.Where(m => m.Produces.ContainsKey(good)).OrderBy(m => m.Produces[good]).First();
        string? goods = BotKnowledge.WhereToBuy(Atlas, athens, good);
        _output.WriteLine($"where to buy {Atlas.DisplayName(good)}: {goods}");
        Assert.Contains(cheapest.Place, goods!);
        Assert.Contains(cheapest.Produces[good].ToString(), goods!);
        // a monster: its scene and level
        AtlasMonster monster = Atlas.Monsters.First(m => WorldAtlas.PortOf(m.Scene) == port && m.Level > 0);
        string? hunt = BotKnowledge.WhereToHunt(Atlas, athens, monster.Name);
        _output.WriteLine($"where are {monster.Name}: {hunt}");
        Assert.Contains("level", hunt!);
        // directions between ports of the west map, and "already here"
        string? venice = BotKnowledge.HowToGet(Atlas, athens, "Venice");
        _output.WriteLine($"to Venice: {venice}");
        Assert.Contains("Venice", venice!);
        Assert.Contains("north", venice!);
        Assert.Contains("already", BotKnowledge.HowToGet(Atlas, athens, "Athens")!);
        _output.WriteLine($"price of {Atlas.DisplayName(good)}: {BotKnowledge.PriceOf(Atlas, athens, good, _ => 0)}");
        _output.WriteLine($"quests: {BotKnowledge.Quests(Atlas, athens, new Random(1))}");
        _output.WriteLine($"level 60: {BotKnowledge.WhereToLevel(Atlas, athens, 60)}");
    }

    [Fact]
    public void Chat_limits_hold_per_bot_per_area_and_one_bot_answers_a_line()
    {
        var t = new DateTime(2026, 12, 13, 20, 0, 0, DateTimeKind.Utc);
        ChatBoard.Reset();
        ChatBoard.Clock = () => t;
        try
        {
            // a bot: a gap of 4 s, 4 lines a minute
            Assert.True(ChatBoard.TrySpeak("Ana", 1, 0, 0));
            Assert.False(ChatBoard.TrySpeak("Ana", 1, 0, 0));
            for (int i = 0; i < 3; i++)
            {
                t = t.AddSeconds(5);
                Assert.True(ChatBoard.TrySpeak("Ana", 1, 100 + i * 100, 0));
            }
            t = t.AddSeconds(5);
            Assert.False(ChatBoard.TrySpeak("Ana", 1, 900, 0));
            t = t.AddSeconds(45);
            Assert.True(ChatBoard.TrySpeak("Ana", 1, 900, 0));
            // an area: 6 lines a minute within 25 m from all bots; farther away or in another scene is another area
            ChatBoard.Reset();
            for (int i = 0; i < ChatBoard.AreaLinesPerMinute; i++) Assert.True(ChatBoard.TrySpeak("Bot" + i, 2, i, 0));
            Assert.False(ChatBoard.TrySpeak("Late", 2, 10, 10));
            Assert.True(ChatBoard.TrySpeak("Late", 2, 60, 0));
            Assert.True(ChatBoard.TrySpeak("Late2", 3, 10, 10));
            // bids: the named / nearest wins once the window is over
            ChatBoard.Reset();
            ChatBoard.Bid("line", "Far", 12);
            ChatBoard.Bid("line", "Near", 3);
            ChatBoard.Bid("line", "Mid", 6);
            Assert.Null(ChatBoard.Won("line", "Near"));
            t = t.AddSeconds(1);
            Assert.True(ChatBoard.Won("line", "Near"));
            Assert.False(ChatBoard.Won("line", "Far"));
            // claims: one reaction per event
            Assert.True(ChatBoard.Claim("lvl:Ike", 60));
            Assert.False(ChatBoard.Claim("lvl:Ike", 60));
            t = t.AddSeconds(61);
            Assert.True(ChatBoard.Claim("lvl:Ike", 60));
        }
        finally
        {
            ChatBoard.Clock = () => DateTime.UtcNow;
            ChatBoard.Reset();
        }
    }

    [Fact]
    public void Acquaintances_are_remembered_for_days_friends_longer()
    {
        var t = new DateTime(2026, 12, 13, 20, 0, 0, DateTimeKind.Utc);
        Acquaintances.Reset();
        Acquaintances.Clock = () => t;
        try
        {
            Acquaintances.Remember("Ana", "Ike", "WhereBuy", "sabre", 0.5, false);
            Acquaintances.Remember("Ana", "Kim", "", "", 1, true);
            Acquaintances.Remember("Ana", "Rude", "", "", -5, false);
            Assert.Equal("WhereBuy", Acquaintances.Recall("Ana", "Ike")!.LastTopic);
            Assert.Null(Acquaintances.Recall("Ben", "Ike")); // another bot never met him
            Assert.Equal(-5, Acquaintances.Recall("Ana", "Rude")!.Friendliness);
            t = t.AddDays(Acquaintances.MemoryDays + 0.5);
            Assert.Null(Acquaintances.Recall("Ana", "Ike"));
            Assert.NotNull(Acquaintances.Recall("Ana", "Kim"));
            t = t.AddDays(Acquaintances.FriendDays);
            Assert.Null(Acquaintances.Recall("Ana", "Kim"));
        }
        finally
        {
            Acquaintances.Clock = () => DateTime.UtcNow;
            Acquaintances.Reset();
        }
    }

    [Fact]
    public void Abstract_history_becomes_first_person_stories()
    {
        var bot = new PopulationBot { Name = "Storya", TradeProfit = 5400, Kills = 120 };
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        bot.Note("sells 20 Silk in Venice: profit 840", now);
        bot.Note("hunted 12 x Crab", now);
        bot.Note("crafted Short Sword", now);
        bot.Note("dug up the Silver Ring (level 2 treasure)", now);
        bot.Note("a line nobody tells", now);
        List<string> stories = BotStories.From(bot);
        foreach (string s in stories) _output.WriteLine(s);
        Assert.Contains("trade|sold 20 silk in Venice, 840 profit", stories);
        Assert.Contains("kill|hunted 12 crab earlier", stories);
        Assert.Contains("craft|crafted a short sword", stories);
        Assert.Contains("treasure|dug up a silver ring", stories);
        Assert.DoesNotContain(stories, s => s.Contains("nobody"));
    }

    [ClientInstallFact]
    public void Emotes_are_answered_in_kind()
    {
        var codes = ActionCodes.Load(TestEnvironment.ClientPath);
        Assert.NotEmpty(codes);
        int wave = _fixture.Server!.Context.Data.Actions.Resolve(Emotes070.Wave);
        Assert.Equal(Emotes070.Wave, ActionCodes.Answer(ActionCodes.CodeOf(TestEnvironment.ClientPath, wave), false));
        int bow = _fixture.Server!.Context.Data.Actions.Resolve(Emotes070.Bow);
        Assert.Equal(Emotes070.Bow, ActionCodes.Answer(ActionCodes.CodeOf(TestEnvironment.ClientPath, bow), false));
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return true;
            await Task.Delay(100);
        }
        return condition();
    }

    /// <summary>
    /// Three full bots stand in the start town; a player walks up. "hi": one of them answers (a bid, not three) within 10 s.
    /// "where can i buy X": the answer names the shop and the scene from the game data. A wave: a bot waves back. Then the
    /// player floods the area with questions: the bots together stay within the area limit (6 lines a minute).
    /// </summary>
    [ClientInstallFact]
    public async Task Bots_answer_a_player_nearby_with_game_facts_and_emotes_within_the_limits()
    {
        var server = _fixture.Server!;
        ChatBoard.Reset();
        Acquaintances.Reset();
        GroupTalk.Reset();
        GreetingEtiquette.Reset();
        SocialBoard.Reset();
        var names = new[] { "Chatta", "Chattb", "Chattc" };
        var runner = new BotRunner(new BotRunnerOptions { ListPort = server.ListPort, ClientPath = TestEnvironment.ClientPath, Atlas = Atlas, Seed = 53 }, _ => new WanderBrain());
        string logFile = Path.Combine(_fixture.WorkDirectory, "chat-bots.log");
        runner.Log += line => { lock (runner) File.AppendAllText(logFile, $"{DateTime.Now:HH:mm:ss.f} {line}{Environment.NewLine}"); };
        _output.WriteLine("bot log: " + logFile);
        using var stop = new CancellationTokenSource();
        var loops = new List<Task>();
        var handles = new List<BotHandle>();
        for (int i = 0; i < names.Length; i++)
        {
            Persona persona = (i == 1 ? PersonaCatalog.Trader() : PersonaCatalog.Socialite()).Clone(names[i]);
            persona.Chattiness = 1.2;
            foreach (string key in persona.Weights.Keys.ToList()) persona.Weights[key] = key is "Defend" or "Rest" ? persona.Weights[key] : 0;
            PersonaBrain brain = PersonaBrain.Create(persona);
            (BotHandle handle, Task loop) = runner.StartBot(names[i], brain, stop.Token, 200 + i);
            handles.Add(handle);
            loops.Add(loop);
        }

        using var human = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "chatasker", Password = "x" });
        var said = new ConcurrentQueue<(DateTime At, string Speaker, string Text)>();
        var actions = new ConcurrentQueue<(DateTime At, int Id, int Action)>();
        human.ChatReceived += line => { if (line.Kind == ChatKind.Say && names.Contains(line.Speaker)) said.Enqueue((DateTime.UtcNow, line.Speaker, line.Text)); };
        human.ActionPlayed += a => actions.Enqueue((DateTime.UtcNow, a.ObjectId, a.Action));
        await human.JoinAsync("Asker");
        try
        {
            Assert.True(await human.PumpUntilAsync(() => names.All(n => human.World.Players.Any(p => p.Name == n)), TimeSpan.FromSeconds(40)), "the bots never showed up");
            var pump = Task.Run(async () => { while (!stop.IsCancellationRequested) { human.Pump(); await Task.Delay(50); } });
            await WaitAsync(() => false, TimeSpan.FromSeconds(3));
            // walk up to the first bot
            Entity first = human.World.Players.First(p => p.Name == names[0]);
            (float bx, float bz) = first.PositionAt(GameClient.Now);
            human.MoveTo(bx + 2.5f, bz);
            await WaitAsync(() => false, TimeSpan.FromSeconds(4));
            foreach (Entity p in human.World.Players.Where(p => names.Contains(p.Name)).ToList())
                _output.WriteLine($"{p.Name} at {Math.Sqrt(Math.Pow(p.X - human.World.Self.X, 2) + Math.Pow(p.Z - human.World.Self.Z, 2)):F1} m");

            // "hi": one bot answers, within 10 s
            DateTime asked = DateTime.UtcNow;
            human.Say("hi");
            Assert.True(await WaitAsync(() => said.Any(s => s.At >= asked), TimeSpan.FromSeconds(10)), "nobody answered hi");
            await WaitAsync(() => false, TimeSpan.FromSeconds(4));
            var hello = said.Where(s => s.At >= asked).ToList();
            foreach (var s in hello) _output.WriteLine($"hi -> {s.Speaker}: {s.Text} ({(s.At - asked).TotalSeconds:F1} s)");
            Assert.True(hello.Count <= GreetingEtiquette.AnswersPerGreeting, $"{hello.Count} bots answered one hi");

            // "where can i buy X": the shop of this port that sells it
            int scene = human.World.SceneId;
            (string key, string name, AtlasNpc shop) = ShopItemIn(WorldAtlas.PortOf(scene));
            asked = DateTime.UtcNow;
            human.Say($"where can i buy {name.ToLowerInvariant()}?");
            Assert.True(await WaitAsync(() => said.Any(s => s.At >= asked), TimeSpan.FromSeconds(12)), "nobody answered the shop question");
            var answer = said.First(s => s.At >= asked);
            _output.WriteLine($"where can i buy {name} -> {answer.Speaker}: {answer.Text}");
            Assert.Contains(shop.Name, answer.Text, StringComparison.OrdinalIgnoreCase);

            // a wave: a bot waves back
            int waveIndex = server.Context.Data.Actions.Resolve(Emotes070.Wave);
            int[] botIds = human.World.Players.Where(p => names.Contains(p.Name)).Select(p => p.Id).ToArray();
            DateTime waved = DateTime.UtcNow;
            human.DoAction(Emotes070.Wave);
            Assert.True(await WaitAsync(() => actions.Any(a => a.At >= waved && botIds.Contains(a.Id) && a.Action == waveIndex), TimeSpan.FromSeconds(8)), "nobody waved back");

            // flooding: 10 questions in 25 s; the bots stay within the area limit
            await WaitAsync(() => false, TimeSpan.FromSeconds(2));
            DateTime flood = DateTime.UtcNow;
            string[] questions = { "anyone know where to level?", "wanna pt?", "how r u", "where is venice", "what lvl r u", "nice clothes", "any quests here?",
                "where can i buy rope?", "how much is silk", "ne1 trade?" };
            foreach (string q in questions)
            {
                human.Say(q);
                await WaitAsync(() => false, TimeSpan.FromSeconds(2.5));
            }
            await WaitAsync(() => false, TimeSpan.FromSeconds(8));
            var flooded = said.Where(s => s.At >= flood).ToList();
            foreach (var s in flooded) _output.WriteLine($"flood -> {s.Speaker}: {s.Text}");
            Assert.InRange(flooded.Count, 1, ChatBoard.AreaLinesPerMinute);
            foreach (string bot in names)
                Assert.True(flooded.Count(s => s.Speaker == bot) <= ChatBoard.BotLinesPerMinute, $"{bot} said too much");
            _output.WriteLine($"board: said {ChatBoard.Said}, refused {ChatBoard.Refused}; acquaintances {Acquaintances.Count}");
            Assert.NotNull(Acquaintances.Recall(hello.Count > 0 ? hello[0].Speaker : answer.Speaker, "Asker"));
            stop.Cancel();
            await pump;
        }
        finally
        {
            stop.Cancel();
            await Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(10)).ContinueWith(_ => { });
            human.Disconnect();
            ChatBoard.Reset();
            Acquaintances.Reset();
        }
    }
}
