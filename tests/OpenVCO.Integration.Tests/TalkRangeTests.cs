using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Talk range (owner bug 2026-12-21: townsfolk and guards talked from any distance): the server refuses a talk click on a
/// standing or a patrolling guard from farther than ClientSession.TalkReach; walked up, the same click talks. (Townsfolk are client
/// side; the client walks up to them and to any NPC first: TownLife.TalkTo, AutoPilot.ApproachNpc.)</summary>
[Collection("server")]
public sealed class TalkRangeTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int AthensCity = 1024001;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public TalkRangeTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>An open spot at about the given distance from a point, in Athens City.</summary>
    private (float X, float Z) Spot(float x, float z, float distance)
    {
        var ground = MonsterGround.Of(_fixture.Server!.Settings, AthensCity)!;
        for (int i = 0; i < 72; i++)
        {
            float a = i * MathF.PI / 36f, px = x + distance * MathF.Cos(a), pz = z + distance * MathF.Sin(a);
            if (ground.Reachable(px, pz) && !Context.Data.Npcs.Values.Any(n => n.Scene == AthensCity && Distance(n.X, n.Z, px, pz) < 1f)) return (px, pz);
        }
        throw new Xunit.Sdk.XunitException($"no open spot {distance} m from ({x}, {z})");
    }

    private static async Task Teleport(GameClient client, (float X, float Z) at)
    {
        client.Say(FormattableString.Invariant($"/tp {at.X} {at.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
    }

    [ClientInstallFact]
    public async Task Npcs_and_guards_talk_only_within_talk_range()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "ittalkrange", Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += m => { lock (heard) heard.Add(m.Text); };
        await client.JoinAsync("Ittalkrange");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait));
        client.Say("/go " + AthensCity);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensCity && client.World.Self.MoveCount > 0, Wait));
        float reach = ClientSession.TalkReach;
        Assert.True(reach >= OpenVCO.Bots.Navigation.NpcFinder.TalkDistance + 1f, "the server's reach leaves the client's walk-up no room");

        // a standing guard and a patrolling one of the town
        MonsterDefinition post = Context.Data.Monsters.Values.Where(m => m.TownGuard && m.Patrol == null && m.Scene == AthensCity).OrderBy(m => m.Id).First();
        MonsterDefinition patrol = Context.Data.Monsters.Values.Where(m => m.Patrol != null && m.PatrolLeader == 0 && m.Scene == AthensCity).OrderBy(m => m.Id).First();
        foreach ((int id, string what) in new[] { (post.Id, "guard"), (patrol.Id, "patrol guard") })
        {
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(id) != null, Wait), $"no {what} {id} in sight");
            (float x, float z) = client.World.Find(id)!.PositionAt(GameClient.Now);
            lock (heard) heard.Clear();
            await Teleport(client, Spot(x, z, reach + 8f));
            client.Interact(id);
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(1200));
            Assert.True(client.World.Dialogue == null || client.World.Dialogue.ObjectId != id, $"the {what} talked from {reach + 8f:0} m");
            lock (heard) Assert.Contains(heard, t => t.Contains("too far away", StringComparison.OrdinalIgnoreCase));
            // nothing else happened: no fight with the guard
            Assert.True(Context.World.Sessions.First(s => s.Name == "Ittalkrange").Character.Notoriety == 0);
            (x, z) = client.World.Find(id)!.PositionAt(GameClient.Now);
            await Teleport(client, Spot(x, z, 1.8f));
            client.Interact(id);
            Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue is { } d && d.ObjectId == id, Wait), $"the {what} does not talk from 1.8 m");
            _output.WriteLine($"{what} {id}: refused from {reach + 8f:0} m, talks from 1.8 m");
        }
    }
}
