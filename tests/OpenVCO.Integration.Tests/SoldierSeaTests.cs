using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96's sea points of 2026-12-26 and the coordinator's decisions on them: the Caraoelle Sailboat an NPC hull only,
/// the Cross Wave mine's blast like the others', smoke against players by the thrower's level, the Cape skeleton ships
/// not aggressive, and the Command window's "Fish" at sea.
/// </summary>
[Collection("server")]
public sealed class SoldierSeaTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private World World => fixture.Server!.Context.World;
    private const int Caraoelle = 2011070;

    [Client070InstallFact]
    public void The_Caraoelle_Sailboat_is_sold_and_rebuilt_nowhere_but_an_owner_keeps_her_type()
    {
        ShipCatalogData yard = ShipCatalog.Load(fixture.Server!.Context.Settings);
        ShipDefinition? ship = yard.Find(Caraoelle);
        Assert.NotNull(ship); // a captain who owns one keeps her figures
        Assert.True(ship!.NpcOnly);
        Assert.False(ship.Sold);
        Assert.DoesNotContain(GameplayData.For(fixture.Server!.Settings).Shipyards, port => port.Ships.Contains(Caraoelle));
        for (int route = 0; route <= 5; route++)
            Assert.DoesNotContain(ShipRebuildRules.Offers(yard, ship.Tier, route), offer => offer.Model == Caraoelle);
    }

    [Client070InstallFact]
    public void The_Cross_Wave_mine_blasts_as_far_as_the_others_and_the_Sticky_mine_goes_off_after_10_seconds()
    {
        for (int level = 0; level < 10; level++)
        {
            MineDefinition time = SeaWeapons.Mines.Values.Single(m => m.Series == "Time" && m.Level == level + 1);
            MineDefinition cross = SeaWeapons.Mines.Values.Single(m => m.Series == "Cross Wave" && m.Level == level + 1);
            MineDefinition sticky = SeaWeapons.Mines.Values.Single(m => m.Series == "Sticky" && m.Level == level + 1);
            Assert.Equal(time.Radius, cross.Radius, 3);
            Assert.Equal(20, cross.FuseSeconds);
            Assert.Equal(10, sticky.FuseSeconds);
        }
    }

    [Client070InstallFact]
    public void The_Cape_skeleton_ships_do_not_attack_on_their_own()
    {
        SeaCombatData sea = SeaContent.Load(fixture.Server!.Context.Settings);
        foreach (string key in new[] { "cape-skeleton", "cape-corsairs" })
            Assert.False(sea.WorldSpawns.Single(spawn => spawn.Key == key).Aggressive, key);
    }

    private async Task<(GameClient Client, ClientSession Session, List<string> Heard)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (World.Sync) session = World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, Wait), "no session");
        return (client, session!, heard);
    }

    private static Task<bool> HeardAsync(GameClient client, List<string> heard, string start)
        => client.PumpUntilAsync(() => { lock (heard) return heard.Any(h => h.StartsWith(start, StringComparison.Ordinal)); }, Wait);

    [Client070InstallFact]
    public async Task Smoke_thrown_at_a_player_costs_his_cannons_the_throwers_percent()
    {
        var (a, thrower, _) = await JoinAsync("smokethrower");
        using GameClient _a = a;
        var (b, target, _) = await JoinAsync("smoketarget");
        using GameClient _b = b;
        ThrowerDefinition smoke = SeaWeapons.Throwers.Values.First(t => t.Kind == "Smoke" && t.Level == 5);
        lock (World.Sync)
        {
            target.TakeSmoke(thrower, smoke.Amount, smoke.Seconds);
            Assert.True(target.HasBuff("BF2056"), "no Smoke state icon");
            // as against an NPC ship (RouteMechanicsTests: level 5 costs 25): the icon's -2 and the cloud together
            Assert.Equal(smoke.Amount, target.SmokeHitPenalty - target.BuffEffect("ShipHitPercent"));
            target.TakeSmoke(thrower, smoke.Amount, smoke.Seconds);
            Assert.Equal(smoke.Amount, target.SmokeHitPenalty - target.BuffEffect("ShipHitPercent")); // a second cloud does not add up
        }
    }

    [Client070InstallFact]
    public async Task Fish_in_the_Command_window_casts_the_net_offshore_and_says_why_not_elsewhere()
    {
        var (client, s, heard) = await JoinAsync("fishaction");
        using GameClient _ = client;
        // ashore
        client.Command("Fish");
        Assert.True(await HeardAsync(client, heard, "You fish from your ship"), "no word ashore");

        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not offshore");
        // no skill yet
        client.Command("Fish");
        Assert.True(await HeardAsync(client, heard, "You need the "), "no word about the skill");
        lock (World.Sync)
        {
            s.GrantSkill("SKILL_HALIEUTICS", 30);
            s.SetSp(s.MaxSp);
            Assert.True(s.GiveItem("IDName00003395", 1), "no room for the net"); // carried in the bag, not fitted
        }
        // moving: refused with the reason
        float x, z;
        lock (World.Sync) (x, z) = s.Mover!.Now();
        client.MoveTo(x + 60f, z);
        Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return s.Mover!.Now() != s.RouteEnd; }, Wait), "the ship did not get going");
        client.Command("Fish");
        Assert.True(await HeardAsync(client, heard, "Stop your ship first"), "no word about moving");
        lock (World.Sync)
        {
            (float px, float pz) = s.Mover!.Now();
            s.MoveTo(px, pz); // stop here
        }
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.Command("Fish");
        Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return s.FishingNetOut; }, Wait), "Fish did not cast the net offshore");
    }
}
