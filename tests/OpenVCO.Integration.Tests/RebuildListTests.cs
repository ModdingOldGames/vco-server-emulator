using OpenVCO.Bots.Behaviours;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The rebuild window lists everything a yard rebuilds, whatever the flagship is (Soldier96, 2026-12-27).</summary>
[Collection("server")]
public sealed class RebuildListTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    /// <summary>The server's sentences group thousands with a comma on every machine, not after the Windows region.</summary>
    [ClientInstallFact]
    public void Numbers_in_sentences_have_one_form_on_every_machine()
    {
        Assert.NotNull(fixture.Server);
        string said = "";
        var worker = new Thread(() => said = $"{100000:N0} {0.5}");
        worker.Start();
        worker.Join();
        Assert.Equal("100,000 0.5", said);
    }

    private ShipCatalogData Yard => ShipCatalog.Load(fixture.Server!.Settings);

    private sealed record Captain(GameClient Client, string Name, List<string> Scripts) : IDisposable
    {
        public string Last(string verb) { lock (Scripts) return Scripts.LastOrDefault(s => s.Split(' ')[0] == verb) ?? ""; }
        public void Dispose() => Client.Dispose();
    }

    private async Task<Captain> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        string name = account[..1].ToUpperInvariant() + account[1..];
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return new Captain(client, name, scripts);
    }

    private T On<T>(Captain captain, Func<ClientSession, T> action)
    {
        var context = fixture.Server!.Context;
        lock (context.World.Sync) return action(context.World.FindPlayer(captain.Name)!);
    }

    /// <summary>The list of a port's yard for a flagship of this level.</summary>
    private async Task<List<(int Index, int Kind, int Level, int Model)>> OpenAsync(Captain c, string port, int tier, int route = 0)
    {
        var yards = fixture.Server!.Context.Data.Npcs.Values.Where(n => n.Shop?.ContainsKey(ViewId.Shipyard) == true)
            .GroupBy(n => GameplayData.For(fixture.Server!.Settings).ShipyardOf(n.Scene)?.Place ?? "").ToDictionary(g => g.Key, g => g.First().Scene);
        output.WriteLine("rebuild cities without a shipwright: " + string.Join(", ", Yard.Rebuilds.SelectMany(step => step.Cities).Distinct().Where(city => !yards.ContainsKey(city))));
        Assert.True(yards.TryGetValue(port, out int scene), port + " has no shipwright");
        // a captain already there stays: a second arrival in the same scene would close the window just opened, and nothing on
        // this side tells when it is over
        if (On(c, s => s.Scene) != scene)
        {
            c.Client.Say("/go " + scene);
            Assert.True(await c.Client.PumpUntilAsync(() => c.Client.World.SceneId == scene && c.Client.World.Self.MoveCount > 0, Wait), "not in " + port);
        }
        lock (c.Scripts) c.Scripts.Clear();
        On(c, s =>
        {
            s.EnsureFleet();
            s.Character.WorkRoute = route;
            s.ActiveShip.Company = "";
            s.ActiveShip.Model = Yard.Ships.First(ship => ship.Tier == tier && !ship.Half && !ship.NpcOnly && ship.Profession == 0).Model;
            s.SendFleetShip();
            s.OpenRebuild(0);
            return 0;
        });
        Assert.True(await c.Client.PumpUntilAsync(() => c.Last("ShowRebuildShip").Length > 0, Wait), "no rebuild window in " + port);
        return c.Client.World.View(SeaPackets.RebuildView)!.Items.OrderBy(i => i.Key)
            .Select(i => (i.Key, Number(i.Value, "ShipKind"), Number(i.Value, "Level"), Number(i.Value, "ShipModel"))).ToList();
    }

    private static int Number(IReadOnlyDictionary<string, object> item, string key) => item.TryGetValue(key, out object? v) ? Convert.ToInt32(v) : 0;

    private async Task<string[]> AskAsync(Captain c, int index)
    {
        lock (c.Scripts) c.Scripts.Clear();
        c.Client.Command("QueryRebuildShip 0 " + index);
        Assert.True(await c.Client.PumpUntilAsync(() => c.Last("RebuildShipNeed").Length > 0, Wait), "no answer");
        Assert.StartsWith("RebuildShipEffect Hull ", c.Last("RebuildShipEffect"));
        return c.Last("RebuildShipNeed").Split(' ')[1..];
    }

    [ClientInstallFact]
    public async Task A_yard_lists_all_its_levels_in_rising_order_whatever_the_flagship_is()
    {
        using Captain c = await JoinAsync("itlistall");
        foreach (int tier in new[] { 0, 1, 3, 10 })
        {
            var list = await OpenAsync(c, "Athens", tier);
            for (int kind = 0; kind < 3; kind++)
                Assert.Equal([1, 2, 3, 4], list.Where(o => o.Kind == kind).Select(o => o.Level));
        }
        var hamburg = await OpenAsync(c, "Hamburg", 6);
        Assert.Equal([1, 7, 8, 9, 10], hamburg.Where(o => o.Kind == 2).Select(o => o.Level));
        // the message names every row's own price
        foreach (var (index, _, level, _) in hamburg)
            Assert.Equal(Yard.FindRebuild(level)!.Silver, Number(c.Client.World.View(SeaPackets.RebuildView)!.Items[index], "ShipRebuildCost"));
    }

    [ClientInstallFact]
    public async Task Flagships_of_level_twelve_are_shown_to_their_profession_only()
    {
        using Captain c = await JoinAsync("itlisttwelve");
        for (int route = 0; route <= 5; route++)
        {
            var list = await OpenAsync(c, "San Francisco", 11, route);
            var twelve = list.Where(o => o.Level == 12).Select(o => Yard.Find(o.Model)!).ToList();
            Assert.All(twelve, ship => Assert.True(ship.Profession == 0 || ship.Profession == route));
            Assert.DoesNotContain(twelve, ship => ship.NpcOnly);
            Assert.Equal(route == 0 ? 0 : 1, twelve.Count(ship => ship.Profession == route && route > 0));
        }
    }

    [ClientInstallFact]
    public async Task Higher_levels_can_be_looked_at_but_only_the_next_one_is_built()
    {
        using Captain c = await JoinAsync("itlistlook");
        var list = await OpenAsync(c, "Athens", 1);
        Assert.Equal("ShowRebuildShip 1 2 1 - 0 -", c.Last("ShowRebuildShip"));
        // the present ship's cannons are there to be shown beside the change
        Assert.Equal(On(c, s => 2 * s.FleetCannonsPerSide), Number(c.Client.World.View(ViewId.Ship)!.Items[1], "CabinCannonMax"));

        string[] next = await AskAsync(c, list.First(o => o.Level == 2).Index);
        Assert.DoesNotContain(next, line => line.Contains("First") || line.Contains("already"));
        string[] four = await AskAsync(c, list.First(o => o.Level == 4).Index);
        output.WriteLine(string.Join(" | ", four));
        Assert.Contains("First", four[0]);
        Assert.StartsWith("-", four[0]);
        Assert.True(four.Length > 6, "the materials and skills of a later level are missing");
        Assert.Contains("already", Assert.Single(await AskAsync(c, list.First(o => o.Level == 1).Index)));

        // a captain with everything still can't skip a level or go back
        On(c, s =>
        {
            s.SetMoney(100_000_000);
            foreach (string skill in new[] { "SKILL_NAVIGATE", "SKILL_SEABATTLE", "SKILL_SPEECHCRAFT" }) Research070Helpers.SetSkill(fixture.Server!.Context, s, skill, 100);
            s.ActiveShip.LevelFight = s.ActiveShip.LevelLoad = s.ActiveShip.LevelMove = 100;
            foreach (string material in Yard.Rules.Timber.Take(2).Concat(Yard.Rules.Metal.Take(2))) Assert.True(s.GiveItem(material, 10));
            foreach (int level in new[] { 1, 3, 4 }) s.RebuildShip(list.First(o => o.Level == level).Index);
            Assert.Equal((1, 100_000_000), (s.ShipTier, (int)s.Money));
            s.RebuildShip(list.First(o => o.Level == 2 && o.Kind == 1).Index);
            Assert.Equal((2, 1), (s.ShipTier, s.ActiveShipType.Kind));
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task A_yard_without_her_next_level_opens_too_and_names_the_nearest_that_has_it()
    {
        using Captain c = await JoinAsync("itlistport");
        var list = await OpenAsync(c, "Athens", 4);
        Assert.Equal(12, list.Count);
        string[] words = c.Last("ShowRebuildShip").Split(' ');
        output.WriteLine(string.Join(' ', words));
        Assert.Equal(["4", "5", "0"], words[1..4]);
        string[] ports = ScriptText.Untoken(words[4]).Split(',');
        Assert.Equal(6, ports.Length);
        Assert.All(ports, port => Assert.Contains(port, Yard.FindRebuild(5)!.Cities));
        Assert.Equal(Yard.FindRebuild(5)!.Cities.Count - 6, int.Parse(words[5]));
        // by the time she sails there: Tripoli across the water first, never the Atlantic ports before the Mediterranean ones
        int[] minutes = ScriptText.Untoken(words[6]).Split(',').Select(int.Parse).ToArray();
        Assert.Equal(6, minutes.Length);
        Assert.All(minutes, n => Assert.InRange(n, 1, 120));
        Assert.Equal(minutes.Order(), minutes);
        Assert.DoesNotContain("Amsterdam", ports);
        Assert.DoesNotContain("London", ports);
        // level 6 is done from Algiers on: the straits before the Channel
        await OpenAsync(c, "Athens", 5);
        string[] six = ScriptText.Untoken(c.Last("ShowRebuildShip").Split(' ')[4]).Split(',');
        output.WriteLine(c.Last("ShowRebuildShip"));
        Assert.Equal("Algiers", six[0]);
        Assert.True(Array.IndexOf(six, "Seville") < Array.IndexOf([.. six, "Amsterdam"], "Amsterdam"));
        // nothing further than level 12
        await OpenAsync(c, "San Francisco", 12);
        Assert.Equal("ShowRebuildShip 12 0 0 - 0 -", c.Last("ShowRebuildShip"));
    }
}
