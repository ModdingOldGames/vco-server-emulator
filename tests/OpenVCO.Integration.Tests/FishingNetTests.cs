using OpenVCO.Client;
using OpenVCO.Client.World;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The fishing net on the ship (OpenVCO addition, docs/protocol.md "Fishing net on the ship"): a fishing attempt at sea
/// sets S/FishNet = 1 on the own ship and on the ship other players see (and in the bag a newcomer gets); a move order,
/// leaving the scene or the idle timeout set it back to 0.
/// </summary>
[Collection("server")]
public sealed class FishingNetTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public FishingNetTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private async Task<(GameClient Client, ClientSession Session)> OffshoreAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (World.Sync) session = World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, Wait), "no session");
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not offshore");
        return (client, session!);
    }

    private static int Net(Entity? e) => e != null && e.Properties.TryGetValue("S/FishNet", out object? v) && v != null ? Convert.ToInt32(v) : -1;

    private void Fish(ClientSession s)
    {
        ResourceNode node = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Scene == 1024003 && n.Skill == "SKILL_HALIEUTICS");
        s.GrantSkill("SKILL_HALIEUTICS", 30);
        s.SetSp(s.MaxSp);
        s.TryGatherAt(node);
    }

    [Client070InstallFact]
    public async Task Fishing_at_sea_puts_the_net_out_for_the_own_ship_watchers_and_newcomers_and_moving_hauls_it_in()
    {
        (GameClient fisher, ClientSession s) = await OffshoreAsync("netfisher");
        using GameClient _ = fisher;
        (GameClient watcher, ClientSession _) = await OffshoreAsync("netwatcher");
        using GameClient __ = watcher;
        int shipId;
        lock (World.Sync) shipId = s.ObjectId;
        Assert.True(await watcher.PumpUntilAsync(() => watcher.World.Find(shipId) != null, Wait), "the watcher does not see the fisher's ship");
        Assert.Equal(0, Net(watcher.World.Find(shipId)));

        lock (World.Sync) Fish(s);
        lock (World.Sync) Assert.True(s.FishingNetOut, "no net after a fishing attempt at sea");
        Assert.True(await fisher.PumpUntilAsync(() => Net(fisher.World.Self) == ClientSession.FishingNetShown, Wait), "own ship: no net");
        Assert.True(await watcher.PumpUntilAsync(() => Net(watcher.World.Find(shipId)) == ClientSession.FishingNetShown, Wait), "watcher: no net");

        (GameClient late, ClientSession _) = await OffshoreAsync("netlate");
        using GameClient ___ = late;
        Assert.True(await late.PumpUntilAsync(() => Net(late.World.Find(shipId)) == ClientSession.FishingNetShown, Wait), "newcomer: no net on the ship");

        // a move order hauls the net in
        float x, z;
        lock (World.Sync) (x, z) = s.Mover!.Now();
        fisher.MoveTo(x + 30f, z);
        Assert.True(await fisher.PumpUntilAsync(() => Net(fisher.World.Self) == 0, Wait), "own ship: net not hauled in on moving");
        Assert.True(await watcher.PumpUntilAsync(() => Net(watcher.World.Find(shipId)) == 0, Wait), "watcher: net not hauled in on moving");
        lock (World.Sync) Assert.False(s.FishingNetOut);
    }

    [Client070InstallFact]
    public async Task The_net_comes_in_when_the_ship_leaves_the_scene_and_on_the_idle_timeout()
    {
        (GameClient fisher, ClientSession s) = await OffshoreAsync("netleaver");
        using GameClient _ = fisher;
        lock (World.Sync) Fish(s);
        Assert.True(await fisher.PumpUntilAsync(() => Net(fisher.World.Self) == ClientSession.FishingNetShown, Wait), "own ship: no net");

        // the idle timeout: TickFishingNet past the deadline (the clock runs every World.CombatTickMilliseconds)
        lock (World.Sync) typeof(ClientSession).GetField("_fishingNetUntil", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(s, 0L);
        Assert.True(await fisher.PumpUntilAsync(() => Net(fisher.World.Self) == 0, Wait), "net not hauled in after the idle period");

        lock (World.Sync) Fish(s);
        // Redeploying early shows the net, but cannot spend a second point of wear.
        int Wear() { lock (World.Sync) return s.WornTool(s.NodeInReach()!)!.Wear; }
        Assert.Equal(1, Wear());
        Assert.True(await fisher.PumpUntilAsync(() => Wear() == 2, TimeSpan.FromSeconds(14)), "a stationary net did not repeat");
        Assert.True(await fisher.PumpUntilAsync(() => Net(fisher.World.Self) == ClientSession.FishingNetShown, Wait), "own ship: no net the second time");
        fisher.Say("/go 1024001");
        Assert.True(await fisher.PumpUntilAsync(() => fisher.World.SceneId == 1024001, Wait), "not ashore");
        lock (World.Sync) Assert.False(s.FishingNetOut, "net still out after leaving the sea");
    }
}
