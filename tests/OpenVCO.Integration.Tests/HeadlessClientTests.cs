using OpenVCO.Bots;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

[CollectionDefinition("server")]
public sealed class ServerCollection : ICollectionFixture<ServerFixture>
{
}

[Collection("server")]
public sealed class HeadlessClientTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public HeadlessClientTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameClient NewClient(string account) => new(new GameClientOptions
    {
        Host = "127.0.0.1",
        ListPort = _fixture.Server!.ListPort,
        GamePort = 0,
        Account = account,
        Password = "secret",
    });

    [ClientInstallFact]
    public async Task Client_logs_in_creates_a_character_enters_the_world_moves_chats_and_talks_to_an_npc()
    {
        var server = _fixture.Server!;

        IReadOnlyList<ServerEntry> servers = await GameClient.GetServerListAsync("127.0.0.1", server.ListPort, Wait);
        Assert.Single(servers);
        Assert.Equal(server.GamePort, servers[0].Port);

        using GameClient client = NewClient("ittester");
        var spawned = new List<Entity>();
        var stats = new List<string>();
        int scenes = 0;
        client.EntitySpawned += spawned.Add;
        client.StatsChanged += changes => stats.AddRange(changes.Keys);
        client.SceneEntered += _ => scenes++;

        await client.ConnectAsync();
        Assert.Equal(ClientState.Connected, client.State);
        Assert.False(client.Handshake!.Scrambled);

        CharacterListMessage list = await client.LoginAsync();
        Assert.Equal(0, list.Count);

        CreateInfoMessage info = await client.RequestCreateInfoAsync();
        Assert.NotEmpty(info.Roles);
        Assert.NotEmpty(info.Cities);

        list = await client.CreateCharacterAsync(new CharacterCreation { Name = "ItTester", RoleIndex = 0, FaceIndex = 0 });
        Assert.Equal(1, list.Count);
        Assert.Equal("ItTester", list.Slots[0]!.Name);

        await Assert.ThrowsAsync<LoginFailedException>(() => client.CreateCharacterAsync(new CharacterCreation { Name = "bad name!" }));

        await client.EnterWorldAsync(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Npcs.Any() && client.World.Views.Count > 0, Wait),
            "no self placement, NPCs or inventory");

        WorldState world = client.World;
        Assert.Equal(1, scenes);
        Assert.Equal(server.Settings.World.StartScene, world.SceneId);
        Assert.Equal("ItTester", world.Self.Name);
        Assert.Contains("HP", stats);
        Assert.True(world.Self.Int("MaxHP") > 0);
        Assert.NotNull(world.Table("Skill"));
        Assert.NotEmpty(world.Views);
        Assert.Contains(spawned, entity => entity.Category == EntityCategory.Npc);
        Assert.Contains(spawned, entity => entity.Category == EntityCategory.Monster);
        _output.WriteLine($"scene {world.SceneId}, self at ({world.Self.X:F1}, {world.Self.Z:F1}), {world.Entities.Count} objects: " +
                          string.Join(", ", world.Entities.Values.Select(entity => entity.Name)));

        // A second player sees the first one, its movement and its chat.
        using GameClient watcher = NewClient("itwatcher");
        await watcher.JoinAsync("ItWatcher");
        Assert.True(await watcher.PumpUntilAsync(() => watcher.World.Players.Any(p => p.Name == "ItTester"), Wait), "watcher does not see ItTester");
        Assert.True(await client.PumpUntilAsync(() => client.World.Players.Any(p => p.Name == "ItWatcher"), Wait), "ItTester does not see the watcher");
        Entity seen = watcher.World.Players.Single(p => p.Name == "ItTester");
        int seenMoves = seen.MoveCount;

        // Move.
        (float startX, float startZ) = (world.Self.X, world.Self.Z);
        (float targetX, float targetZ) = (startX + 3f, startZ + 2f);
        client.MoveTo(targetX, targetZ);
        Assert.True(await client.PumpUntilAsync(() => Math.Abs(world.Self.DestX - targetX) < 0.01f && Math.Abs(world.Self.DestZ - targetZ) < 0.01f, Wait), "move not confirmed");
        Assert.True(world.Self.Speed > 0);
        await Task.Delay(1200);
        client.Pump();
        (float nowX, float nowZ) = world.Self.PositionAt(GameClient.Now);
        Assert.True(Math.Abs(nowX - targetX) < 0.05f && Math.Abs(nowZ - targetZ) < 0.05f, $"not at the target after 1.2 s: ({nowX}, {nowZ})");
        Assert.True(await watcher.PumpUntilAsync(() => seen.MoveCount > seenMoves && Math.Abs(seen.DestX - targetX) < 0.01f, Wait), "watcher did not see the move");
        client.Stop();

        // Chat.
        client.Say("Hello from the headless client");
        Assert.True(await client.PumpUntilAsync(() => world.Chat.Any(line => line.Text == "Hello from the headless client" && line.SpeakerId == ProtocolConstants.SelfObjectId), Wait), "no chat echo");
        Assert.True(await watcher.PumpUntilAsync(() => watcher.World.Chat.Any(line => line.Text == "Hello from the headless client" && line.Speaker == "ItTester"), Wait),
            "watcher did not hear the chat");

        // Talk to an NPC.
        // a standing NPC: a patrolling guard walks on while the client walks up and is out of talk reach on arrival
        Entity npc = world.Entities.Values.Where(e => e.Category == EntityCategory.Npc && !e.Name.Contains("Guard", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.PositionAt(GameClient.Now) is var (ex, ez) && world.Self.PositionAt(GameClient.Now) is var (sx, sz) ? (ex - sx) * (ex - sx) + (ez - sz) * (ez - sz) : 0f)
            .FirstOrDefault() ?? world.Nearest(EntityCategory.Npc, GameClient.Now)!;
        // walk up first: a guard talks only within the talk reach (ClientSession.TalkReach)
        (float npcX, float npcZ) = npc.PositionAt(GameClient.Now);
        (float meX, float meZ) = world.Self.PositionAt(GameClient.Now);
        float apart = MathF.Sqrt((npcX - meX) * (npcX - meX) + (npcZ - meZ) * (npcZ - meZ));
        if (apart > 2f)
        {
            float k = (apart - 1.5f) / apart;
            (float goX, float goZ) = (meX + (npcX - meX) * k, meZ + (npcZ - meZ) * k);
            client.MoveTo(goX, goZ);
            await client.PumpUntilAsync(() => world.Self.PositionAt(GameClient.Now) is var (x, z) && (x - goX) * (x - goX) + (z - goZ) * (z - goZ) < 0.25f, TimeSpan.FromSeconds(20));
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        }
        NpcDialogueMessage? dialogue = null;
        client.DialogueOpened += message => dialogue = message;
        client.Interact(npc);
        Assert.True(await client.PumpUntilAsync(() => dialogue != null, Wait), $"no dialogue from {npc.Name} {npc.Id} ({npc.PositionAt(GameClient.Now)}), me at {world.Self.PositionAt(GameClient.Now)} first {apart:0.0} m");
        Assert.Equal(npc.Id, dialogue!.ObjectId);
        Assert.NotEmpty(dialogue.Entries);
        _output.WriteLine($"{npc.Name} says: " + string.Join(" | ", dialogue.Entries.Select(entry => $"{entry.Type}:{entry.Number}:{entry.Text}")));
        client.ChooseOption(npc.Id, DialogueAction.Bye);

        client.Pump();
        Assert.DoesNotContain(client.Problems, problem => !problem.Contains("not modelled"));
        _output.WriteLine("Received: " + string.Join(", ", client.Received.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}")));
        foreach (string problem in client.Problems) _output.WriteLine("note: " + problem);
    }

    [ClientInstallFact]
    public async Task Three_wander_bots_move_for_ten_seconds_and_the_server_stays_healthy()
    {
        var server = _fixture.Server!;
        // All servers of a test run write into one log, and other tests provoke errors there on purpose: only this test's part counts.
        long logStart = new FileInfo(_fixture.LogFile).Length;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort,
            AccountPrefix = server.Settings.Bots.AccountPrefix,
            Seed = 42,
        }, _ => new WanderBrain { Radius = 6f, MinInterval = 1.0, MaxInterval = 2.0, TalkChance = 0.5 });
        runner.Log += line => _output.WriteLine(line);

        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Task running = runner.RunAsync(3, stop.Token);
        Assert.True(await WaitAsync(() => runner.Bots.Count == 3 && runner.Bots.All(bot => bot.Status == BotStatus.Running), TimeSpan.FromSeconds(8)),
            "bots did not all enter the world: " + string.Join(", ", runner.Bots.Select(bot => $"{bot.Name}={bot.Status} {bot.Error?.Message}")));
        Assert.True(server.OnlineCount >= 3);
        await running;

        foreach (BotHandle bot in runner.Bots)
        {
            var brain = (WanderBrain)bot.Brain;
            _output.WriteLine($"{bot.Name}: {bot.Status}, {bot.Ticks} ticks, {brain.MovesIssued} moves, {brain.LinesSaid} lines, " +
                              $"{bot.SelfMoves} placements, max {bot.MaxDistanceFromSpawn:F1} from spawn, error {bot.Error?.Message ?? "none"}");
            Assert.Equal(BotStatus.Stopped, bot.Status);
            Assert.True(brain.MovesIssued >= 3, $"{bot.Name} issued {brain.MovesIssued} moves");
            Assert.True(bot.SelfMoves > brain.MovesIssued / 2, $"{bot.Name}: server confirmed only {bot.SelfMoves} placements");
            Assert.True(bot.MaxDistanceFromSpawn > 0.5f, $"{bot.Name} did not move");
            Assert.Equal(server.Settings.World.StartScene, bot.Client.World.SceneId);
        }

        // Healthy: still serving, a new client gets in, nothing logged as an error.
        Assert.False(server.Completion.IsCompleted);
        using GameClient probe = NewClient("ovbotprobe");
        await probe.JoinAsync();
        Assert.True(await probe.PumpUntilAsync(() => probe.World.Self.MoveCount > 0, Wait));
        Assert.Equal("ovbotprobe", probe.World.Self.Name);
        string log;
        await using (var stream = new FileStream(_fixture.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            stream.Seek(logStart, SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            log = await reader.ReadToEndAsync();
        }
        Assert.DoesNotContain(" ERROR ", log);
        lock (server.Context.World.Sync) Assert.NotEmpty(server.Context.Accounts.Characters("ovbot01")); // provisioned on joining
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            if (condition()) return true;
            await Task.Delay(50);
        }
        return condition();
    }
}
