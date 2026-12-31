using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The six New World ports are scenes of one group (1603), and the server, looking ports up by group, took them all for Cruz:
/// one dock, one market, and no shipyard in the world that rebuilt to level 11 or 12 (found 2026-12-27).
/// </summary>
[Collection("server")]
public sealed class NewWorldPortTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly (int Scene, string Place)[] Six =
        [(1603001, "Seward"), (1603002, "Cruz"), (1603003, "Salinas"), (1603004, "Magellan Supply Station"), (1603011, "San Francisco"), (1603012, "San Diego")];

    private ServerContext Context => fixture.Server!.Context;
    private GameplayData Gameplay => GameplayData.For(fixture.Server!.Settings);
    private ShipCatalogData Yard => ShipCatalog.Load(fixture.Server!.Settings);
    private IEnumerable<NpcDefinition> Shipwrights => Context.Data.Npcs.Values.Where(n => n.Shop?.ContainsKey(ViewId.Shipyard) == true && n.Hidden.Length == 0 && n.Event.Length == 0);

    private async Task<(GameClient Client, string Name, List<string> Said)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var said = new List<string>();
        client.SystemMessageReceived += m => { lock (said) said.Add(m.Text); };
        client.ScriptReceived += m => { lock (said) said.Add(m.Text); };
        string name = account[..1].ToUpperInvariant() + account[1..];
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return (client, name, said);
    }

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), "not in " + scene);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.FindPlayer(name)!);
    }

    [ClientInstallFact]
    public void Every_port_a_rebuild_level_names_has_a_shipwright_of_its_own()
    {
        var yards = Shipwrights.Select(n => Gameplay.ShipyardOf(n.Scene)?.Place).ToHashSet();
        foreach (RebuildStep step in Yard.Rebuilds)
            Assert.All(step.Cities, city => Assert.True(yards.Contains(city), $"level {step.Tier}: nobody rebuilds ships in {city}"));
    }

    [ClientInstallFact]
    public void The_six_ports_are_told_apart()
    {
        foreach ((int scene, string place) in Six)
        {
            Assert.Equal(place, Gameplay.ShipyardOf(scene)?.Place);
            Assert.Equal(place, Gameplay.PortOf(scene)?.Place);
            Assert.Equal(place, Context.Data.NameOf(Context.Data.CityKeyOf(scene)));
            Assert.All(Six, other => Assert.Equal(other.Scene == scene, Gameplay.SamePort(scene, other.Scene)));
        }
        Assert.True(Gameplay.SamePort(1024001, 1024002)); // town and dock of Athens
        // the simulated captains trade in each of them too
        PopulationWorld world = PopulationWorld.Build(Context);
        Assert.Equal(Six.Select(p => p.Scene), world.Ports.Where(p => p.Scene / 1000 == 1603).Select(p => p.Scene).Order());
        Assert.All(Six, p => Assert.Equal(p.Scene, world.CitySpot(p.Scene).Scene));
    }

    [ClientInstallFact]
    public async Task Nobody_profits_by_buying_and_selling_at_the_same_trader()
    {
        (GameClient client, string name, _) = await JoinAsync("itnwtrade");
        using GameClient owner = client;
        On(name, s =>
        {
            // the best case for the captain: full Eloquence (10 % off, 10 % more) and the best amity with every nation
            Research070Helpers.SetSkill(Context, s, "SKILL_SPEECHCRAFT", 120);
            foreach (string nation in SeaContent.Load(fixture.Server!.Settings).Traffic.Nations.Values.Distinct()) s.Character.NationAmity[nation] = 100000;
            var scene = typeof(ClientSession).GetProperty(nameof(ClientSession.Scene))!;
            int here = s.Scene, checkedGoods = 0;
            var bad = new List<string>();
            try
            {
                foreach (NpcDefinition trader in Context.Data.Npcs.Values.Where(n => n.Shop?.ContainsKey(ViewId.TradeGoods) == true))
                {
                    scene.SetValue(s, trader.Scene);
                    foreach (string item in trader.Shop![ViewId.TradeGoods].Where(s.TradeGoods))
                    {
                        checkedGoods++;
                        int buy = s.ShopPrice(item), sell = s.SalePrice(item);
                        if (sell >= buy) bad.Add($"{trader.Id} in {trader.Scene} ({Gameplay.PortOf(trader.Scene)?.Place ?? "no market"}): {Context.Data.NameOf(item)} buy {buy}, sell {sell}");
                    }
                }
            }
            finally { scene.SetValue(s, here); }
            output.WriteLine($"{checkedGoods} goods; {bad.Count} with a profit: {string.Join("; ", bad)}");
            Assert.True(checkedGoods > 200);
            Assert.Empty(bad);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task A_ship_lies_where_she_was_left_and_one_of_before_in_all_six()
    {
        (GameClient client, string name, List<string> said) = await JoinAsync("itnwdock");
        using GameClient owner = client;
        await GoAsync(client, 1603001);
        On(name, s =>
        {
            s.EnsureFleet();
            s.Character.Fleet!.Add(new OwnedShip { Name = "Oldtimer", Port = "Cruz" }); // a save of before the update
            s.Character.Fleet!.Add(new OwnedShip { Name = "Faraway", Port = "Genoa" });
            return 0;
        });
        await GoAsync(client, 1603011);
        // San Francisco hands out the old one; the flagship left there is marked
        On(name, s => { s.Character.Fleet![0].Name = s.Character.ShipName = "First"; s.OpenDock(); s.ChangeShip(2); return 0; });
        OwnedShip first = On(name, s => { Assert.Equal("Oldtimer", s.ShipName); return s.Character.Fleet!.Single(f => f.Name == "First"); });
        Assert.Equal(("Cruz", "San Francisco"), (first.Port, first.Berth)); // a program of before finds her under "Cruz"
        CharacterRecord saved = On(name, s => JsonSerializer.Deserialize<CharacterRecord>(JsonSerializer.Serialize(s.Character, SavedText.Json), SavedText.Json)!);
        Assert.Equal("San Francisco", saved.Fleet!.Single(f => f.Name == "First").Berth);

        await GoAsync(client, 1603001);
        On(name, s => { s.OpenDock(); s.ChangeShip(2); return 0; });
        Assert.True(await client.PumpUntilAsync(() => { lock (said) return said.Any(t => t.Contains("First is located at San Francisco")); }, Wait), string.Join(" | ", said));
        Assert.Equal("Oldtimer", On(name, s => s.ShipName));
        await GoAsync(client, 1603011);
        On(name, s => { s.OpenDock(); s.ChangeShip(2); return 0; });
        Assert.Equal("First", On(name, s => s.ShipName));
        Assert.Equal("San Francisco", On(name, s => s.Character.Fleet!.Single(f => f.Name == "Oldtimer").Berth));
        // and in the Old World nothing changed
        await GoAsync(client, 1018002);
        On(name, s => { s.OpenDock(); s.ChangeShip(3); return 0; });
        Assert.Equal("Faraway", On(name, s => s.ShipName));
        OwnedShip left = On(name, s => s.Character.Fleet!.Single(f => f.Name == "First"));
        Assert.Equal(("Genoa", ""), (left.Port, left.Berth));
    }

    [ClientInstallTheory]
    [InlineData("itnwseward", 1603001)]
    [InlineData("itnwfrisco", 1603011)]
    [InlineData("itnwdiego", 1603012)]
    public async Task A_battle_ship_grows_to_level_eleven_and_twelve_through_the_shipwrights_talk(string account, int scene)
    {
        (GameClient client, string name, List<string> said) = await JoinAsync(account);
        using GameClient owner = client;
        await GoAsync(client, scene);
        NpcDefinition master = Shipwrights.First(n => n.Scene == scene);
        On(name, s =>
        {
            s.EnsureFleet();
            s.Character.HasEveryAchievement(Context); // a ship of level 10 pays an achievement, and the purse is counted to the coin below
            s.ActiveShip.Model = Yard.Ships.First(ship => ship.Tier == 10 && ship.Kind == ShipRebuildRules.Battle).Model;
            s.ActiveShip.LevelFight = s.ActiveShip.LevelMove = s.ActiveShip.LevelLoad = 100;
            s.Character.WorkRoute = 1;
            foreach (string skill in new[] { "SKILL_NAVIGATE", "SKILL_SEABATTLE" }) Research070Helpers.SetSkill(Context, s, skill, 120);
            s.SendFleetShip();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(master.Id) != null, Wait), "no shipwright in sight");
        On(name, s => { s.TeleportTo(master.X + 2, master.Z); return 0; });
        foreach (int level in new[] { 11, 12 })
        {
            RebuildStep step = Yard.FindRebuild(level)!;
            var needs = ShipRebuildRules.Materials(Yard.Rules, Context.Data, step, level);
            On(name, s =>
            {
                s.SetMoney(step.Silver + 7);
                foreach ((string item, int count) in needs) Assert.True(s.GiveItem(item, count), "no room for " + Context.Data.NameOf(item));
                return 0;
            });
            lock (said) said.Clear();
            On(name, s => { s.Talk(master); return 0; });
            client.ChooseOption(master.Id, FleetOption.Menu);
            client.ChooseOption(master.Id, FleetOption.Rebuild);
            Assert.True(await client.PumpUntilAsync(() => { lock (said) return said.Any(t => t.StartsWith("ShowRebuildShip", StringComparison.Ordinal)); }, Wait), $"level {level}: no rebuild window; {string.Join(" | ", said)}");
            int row = client.World.View(SeaPackets.RebuildView)!.Items.First(i => Convert.ToInt32(i.Value["Level"]) == level && Convert.ToInt32(i.Value["ShipKind"]) == ShipRebuildRules.Battle).Key;
            client.Command("QueryRebuildShip 0 " + row);
            Assert.True(await client.PumpUntilAsync(() => { lock (said) return said.Any(t => t.StartsWith("RebuildShipNeed", StringComparison.Ordinal)); }, Wait));
            string need;
            lock (said) need = said.Last(t => t.StartsWith("RebuildShipNeed", StringComparison.Ordinal));
            Assert.All(need.Split(' ')[1..], line => Assert.StartsWith("+", line));
            client.Command("RebuildShip 0 " + row);
            Assert.True(await client.PumpUntilAsync(() => On(name, s => s.ShipTier) == level, Wait), $"not level {level}: {string.Join(" | ", said)}");
            On(name, s =>
            {
                Assert.Equal(7, s.Money);
                Assert.All(needs, pair => Assert.DoesNotContain(s.Items.Values.Concat(s.Bags.Values.SelectMany(bag => bag.Values)), stack => stack.Name == pair.Key && stack.Amount > 0));
                return 0;
            });
        }
    }
}
