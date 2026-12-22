using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The 0.70 (2009) client's login order (docs/protocol.md "0.70 differences"): 0x00 Login straight after the 0x32 handshake,
/// 0x07 afterwards, no 0x31 verification picture. The server must recognise it and still serve beta 1.21 clients.
/// </summary>
[Collection("server")]
public sealed class Client070ProtocolTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public Client070ProtocolTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameClient NewClient(string account, ProtocolVersion version) => new(new GameClientOptions
    {
        Host = "127.0.0.1",
        ListPort = _fixture.Server!.ListPort,
        Account = account,
        Password = "secret",
        ClientVersion = version,
    });

    private ClientSession? Session(string name)
    {
        lock (_fixture.Server!.Context.World.Sync) return _fixture.Server.Context.World.FindPlayer(name);
    }

    [ClientInstallFact]
    public async Task A_070_client_logs_in_without_a_picture_creates_a_character_and_plays()
    {
        using GameClient client = NewClient("it070", ProtocolVersion.V070);
        var received = new List<ServerMsg>();
        client.MessageReceived += (id, _) => { lock (received) received.Add(id); };

        await client.ConnectAsync();
        Assert.Equal(ClientState.Connected, client.State);
        CharacterListMessage list = await client.LoginAsync();
        Assert.Equal(0, list.Count);
        await client.RequestCreateInfoAsync();
        list = await client.CreateCharacterAsync(new CharacterCreation { Name = "Seventy" });
        Assert.Equal("Seventy", list.Slots[0]!.Name);
        await client.EnterWorldAsync(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Npcs.Any(), Wait), "no self placement or NPCs");

        ClientSession session = Session("Seventy")!;
        Assert.Equal(ProtocolVersion.V070, session.ClientVersion);
        lock (received) Assert.DoesNotContain(ServerMsg.VerifyPicture, received);

        // The properties the 0.70 UI looks up by name when it opens the main interface (InterFace_Main::Init asserts on them).
        foreach (string name in new[] { "FleetOpen", "PsSearchPage", "FleetName" })
            Assert.True(client.Schema.Has(name), name + " missing from the property table");

        // The queries the 0.70 client sends on entering the world are understood.
        client.Command("AskUnionInfo");
        client.Command("AskUnionInfo");

        // Walk, chat, talk to an NPC.
        WorldState world = client.World;
        (float x, float z) = (world.Self.X + 2f, world.Self.Z + 1f);
        client.MoveTo(x, z);
        Assert.True(await client.PumpUntilAsync(() => Math.Abs(world.Self.DestX - x) < 0.01f, Wait), "move not confirmed");
        // 0.70 joins chat words with 0x03; the server restores the spaces and never reads such a line as a command.
        client.Say("hello from 0.70");
        Assert.True(await client.PumpUntilAsync(() => world.Chat.Any(line => line.Text == "hello from 0.70"), Wait), "no chat echo");
        await Task.Delay(2100); // the Normal channel takes one line every 2 s
        client.Say("Buy low in Lisbon");
        Assert.True(await client.PumpUntilAsync(() => world.Chat.Any(line => line.Text == "Buy low in Lisbon"), Wait), "command-like chat not said");
        client.Command("CalcArmSex 1");
        // a standing NPC: a patrolling guard walks on while the client walks up and is out of talk reach on arrival
        Entity npc = world.Entities.Values.Where(e => e.Category == EntityCategory.Npc && !e.Name.Contains("Guard", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.PositionAt(GameClient.Now) is var (ex, ez) && world.Self.PositionAt(GameClient.Now) is var (sx, sz) ? (ex - sx) * (ex - sx) + (ez - sz) * (ez - sz) : 0f)
            .FirstOrDefault() ?? world.Nearest(EntityCategory.Npc, GameClient.Now)!;
        // NPCs and guards talk within ClientSession.TalkReach only: stand beside it first, as the client's walk-up does
        (float npcX, float npcZ) = npc.PositionAt(GameClient.Now);
        (float meX, float meZ) = world.Self.PositionAt(GameClient.Now);
        float apart = MathF.Sqrt((npcX - meX) * (npcX - meX) + (npcZ - meZ) * (npcZ - meZ));
        if (apart > 2f)
        {
            float k = (apart - 1.5f) / apart;
            (float goX, float goZ) = (meX + (npcX - meX) * k, meZ + (npcZ - meZ) * k);
            client.MoveTo(goX, goZ);
            await client.PumpUntilAsync(() => world.Self.PositionAt(GameClient.Now) is var (px, pz) && (px - goX) * (px - goX) + (pz - goZ) * (pz - goZ) < 0.25f, TimeSpan.FromSeconds(20));
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        }
        NpcDialogueMessage? dialogue = null;
        client.DialogueOpened += message => dialogue = message;
        client.Interact(npc);
        Assert.True(await client.PumpUntilAsync(() => dialogue != null, Wait), $"no dialogue from {npc.Name}");

        await Task.Delay(300);
        using (var log = new StreamReader(new FileStream(_fixture.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
        {
            string text = await log.ReadToEndAsync();
            Assert.DoesNotContain("MISSING command 'AskUnion", text);
            Assert.DoesNotContain("MISSING command 'CalcArmSex", text);
        }
        _output.WriteLine($"0.70 session in scene {world.SceneId}; talked to {npc.Name}");
    }

    [ClientInstallFact]
    public async Task A_beta_client_still_gets_the_verification_picture_and_is_recognised_as_beta()
    {
        // ConnectAsync of a beta client waits for the 0x31 picture, so joining proves the server still sends it.
        using GameClient client = NewClient("it121", ProtocolVersion.Beta121);
        await client.JoinAsync("BetaOne");
        Assert.Equal(ProtocolVersion.Beta121, Session("BetaOne")!.ClientVersion);
    }
}
