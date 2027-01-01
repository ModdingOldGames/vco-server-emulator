using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The three reports of 2027-01-01 as a player sees them, by what the client is sent alone: all red in 0.4.0. The rules behind them: ShipReports0101Tests.</summary>
[Collection("server")]
public sealed class ShipReportsSeenTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private async Task<(GameClient Client, Func<Func<ClientSession, int>, int> On)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        string name = account[..1].ToUpperInvariant() + account[1..];
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        var context = fixture.Server!.Context;
        return (client, action => { lock (context.World.Sync) return action(context.World.FindPlayer(name)!); });
    }

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), "not in scene " + scene);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
    }

    private static string Cell(GameClient client, int cell)
        => client.World.View(SeaPackets.ShipEquipmentView)?.Items.TryGetValue(cell, out var item) == true ? Convert.ToString(item["Name"])! : "";

    [ClientInstallFact]
    public async Task The_yard_of_Tortue_offers_the_three_ships_between_level_10_and_11()
    {
        var (client, on) = await JoinAsync("itseenhalf");
        using GameClient owner = client;
        int scene = on(s => s.Context.Data.Npcs.Values.First(npc => npc.Shop?.ContainsKey(ViewId.Shipyard) == true && GameplayData.For(s.Context.Settings).ShipyardOf(npc.Scene)?.Place == "Tortue").Scene);
        await GoAsync(client, scene);
        on(s => { s.EnsureFleet(); s.ActiveShip.Model = 2011016; s.OpenRebuild(0); return 0; });
        Assert.True(await client.PumpUntilAsync(() => client.World.View(SeaPackets.RebuildView)?.Items.Count > 0, Wait), "no list");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        List<string> names = client.World.View(SeaPackets.RebuildView)!.Items.Values.Select(item => Convert.ToString(item["Name"])!).ToList();
        foreach (string ship in new[] { "NEWCM001", "NEWCM002", "NEWCM003" }) Assert.Contains(ship, names);
    }

    [ClientInstallFact]
    public async Task A_ship_shows_a_hook_or_a_thrower_but_not_both()
    {
        const string Hook = "IDName00003584", Fire = "IDName00003604";
        var (client, on) = await JoinAsync("itseenhook");
        using GameClient owner = client;
        await GoAsync(client, 1024001);
        on(s =>
        {
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 10 });
            s.Items[20] = new ItemStack { Name = Hook, Amount = 1 };
            s.Items[21] = new ItemStack { Name = Fire, Amount = 1 };
            return 0;
        });
        client.UseItem(ViewId.BagItems, 20);
        Assert.True(await client.PumpUntilAsync(() => Cell(client, 6) == Hook, Wait), "the hook is not fitted");
        client.UseItem(ViewId.BagItems, 21);
        Assert.True(await client.PumpUntilAsync(() => Cell(client, 6) == Fire, Wait), $"cell 6 shows {Cell(client, 6)}, cell 7 {Cell(client, 7)}");
        Assert.DoesNotContain(Enumerable.Range(7, 3), cell => Cell(client, cell) is Hook or Fire);
    }

    [ClientInstallFact]
    public async Task A_Sea_Mermaid_dropped_on_the_ship_window_stands_there()
    {
        const string Mermaid = "DJ006717";
        var (client, on) = await JoinAsync("itseenmermaid");
        using GameClient owner = client;
        await GoAsync(client, 1024001);
        on(s => { s.Items[20] = new ItemStack { Name = Mermaid, Amount = 1 }; return 0; });
        client.Command($"FitShipCell {ViewId.BagItems} 20 8 {Mermaid}");
        Assert.True(await client.PumpUntilAsync(() => Cell(client, 8) == Mermaid, Wait), "she is not in the ship window");
        Assert.Equal(1, on(s => s.MermaidGuards ? 1 : 0));
    }
}
