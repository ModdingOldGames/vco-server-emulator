using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Reports of 2027-01-01: the 10.5 ships of Tortue City, thrower and grappling hook in one cell, the Sea Mermaid in the ship window.</summary>
[Collection("server")]
public sealed class ShipReports0101Tests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private const string Mermaid = "DJ006717", Hook = "IDName00003584", Fire = "IDName00003604", Smoke = "IDName00003614";

    private sealed record Captain(GameClient Client, string Name, List<string> Said, List<string> Scripts) : IDisposable
    {
        public void Dispose() => Client.Dispose();
        public string All { get { lock (Said) return string.Join(" | ", Said); } }
    }

    private ServerContext Context => fixture.Server!.Context;
    private ShipCatalogData Yard => ShipCatalog.Load(fixture.Server!.Settings);

    private async Task<Captain> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var captain = new Captain(client, account[..1].ToUpperInvariant() + account[1..], [], []);
        client.SystemMessageReceived += m => { lock (captain.Said) captain.Said.Add(m.Text); };
        client.ScriptReceived += m => { lock (captain.Scripts) captain.Scripts.Add(m.Text); };
        await client.JoinAsync(captain.Name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return captain;
    }

    private T On<T>(Captain captain, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.FindPlayer(captain.Name)!);
    }

    private async Task LeaveAsync(Captain captain)
    {
        captain.Dispose();
        for (int i = 0; i < 100; i++)
        {
            lock (Context.World.Sync) if (Context.World.FindPlayer(captain.Name) == null) return;
            await Task.Delay(100);
        }
    }

    private static async Task HearAsync(Captain captain, string words)
        => Assert.True(await captain.Client.PumpUntilAsync(() => captain.All.Contains(words, StringComparison.Ordinal), Wait), $"not said: {words}; heard: {captain.All}");

    private static async Task GoAsync(Captain captain, int scene)
    {
        captain.Client.Say("/go " + scene);
        Assert.True(await captain.Client.PumpUntilAsync(() => captain.Client.World.SceneId == scene && captain.Client.World.Self.MoveCount > 0, Wait), "not in scene " + scene);
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }

    private static string Shown(Captain captain, int cell)
        => captain.Client.World.View(SeaPackets.ShipEquipmentView)?.Items.TryGetValue(cell, out var item) == true ? Convert.ToString(item["Name"])! : "";

    private static int Held(ClientSession s, string name)
        => s.Items.Values.Concat(s.Bags.Values.SelectMany(page => page.Values)).Concat(s.Character.Warehouse.Values).Where(i => i.Name == name).Sum(i => i.Amount);

    // ------------------------------------------------------------ 10.5

    [ClientInstallTheory]
    [InlineData(0, 2011047, "IDName_CJ002055"), InlineData(1, 2011049, ""), InlineData(2, 2011048, "IDName_CJ002054")]
    public async Task Tortue_rebuilds_a_level_10_ship_into_the_10_5_ship_of_her_class(int kind, int model, string gem)
    {
        using Captain captain = await JoinAsync("ittenhalf" + "abc"[kind]);
        NpcDefinition boss = On(captain, s => s.Context.Data.Npcs.Values.First(npc => npc.Shop?.ContainsKey(ViewId.Shipyard) == true && GameplayData.For(s.Context.Settings).ShipyardOf(npc.Scene)?.Place == "Tortue"));
        await GoAsync(captain, boss.Scene);
        ShipDefinition ten = Yard.Find(kind, 10)!, half = Yard.Find(model)!, nine = Yard.Find(kind, 9)!;
        Assert.Equal((10, true, "10.5", 95), (half.Tier, half.Half, half.LevelText, half.Voyage));
        Assert.True(half.Hull > ten.Hull && half.Cannons > ten.Cannons && half.Sailors > ten.Sailors, "no better than level 10");

        int Open(ShipDefinition flagship) => On(captain, s =>
        {
            s.EnsureFleet();
            (s.ActiveShip.Model, s.ActiveShip.Company) = (flagship.Model, "");
            s.SendFleetShip();
            s.OpenRebuild(0);
            return 0;
        });
        async Task<(int Index, string Needs)> AskAsync(ShipDefinition flagship)
        {
            Open(flagship);
            lock (captain.Scripts) captain.Scripts.Clear();
            int index = 0;
            Assert.True(await captain.Client.PumpUntilAsync(() => (index = captain.Client.World.View(SeaPackets.RebuildView)?.Items.FirstOrDefault(i => Convert.ToInt32(i.Value["ShipModel"]) == model).Key ?? 0) > 0, Wait), "the yard does not offer her");
            captain.Client.Command("QueryRebuildShip 0 " + index);
            string? Last() { lock (captain.Scripts) return captain.Scripts.LastOrDefault(t => t.StartsWith("RebuildShipNeed", StringComparison.Ordinal)); }
            Assert.True(await captain.Client.PumpUntilAsync(() => Last() != null, Wait), "no answer");
            return (index, Last()!);
        }

        Assert.Contains("First", (await AskAsync(nine)).Needs);
        (int place, string needs) = await AskAsync(ten);
        Assert.Contains("50000000", needs);
        Assert.Contains("-", needs);
        captain.Client.Command("RebuildShip 0 " + place);
        string Answer() { lock (captain.Scripts) return captain.Scripts.LastOrDefault(t => t.StartsWith("RebuildShipResult 0 ", StringComparison.Ordinal)) ?? ""; }
        Assert.True(await captain.Client.PumpUntilAsync(() => Answer().Length > 0, Wait), "no refusal without the skill");
        Assert.Contains("95", Answer());
        Assert.Equal(ten.Model, On(captain, s => s.ActiveShip.Model));

        // all she takes, and no more
        RebuildStep step = Yard.FindRebuild(half)!;
        Assert.Equal(["Tortue"], step.Cities);
        Dictionary<string, int> bill = ShipRebuildRules.Materials(Yard.Rules, Context.Data, step, 10).ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal((300, 300, 25), (bill["IDName00003833"], bill["IDName00003855"], bill["IDName_CJ002053"]));
        if (gem.Length > 0) Assert.Equal(25, bill[gem]);
        On(captain, s =>
        {
            Research070Helpers.SetSkill(Context, s, "SKILL_NAVIGATE", 95);
            Research070Helpers.SetSkill(Context, s, half.SecondSkillKey, half.SecondSkill);
            (s.ActiveShip.LevelMove, s.ActiveShip.LevelFight, s.ActiveShip.LevelLoad) = (95, 95, 95);
            s.SetMoney(50_000_100);
            s.Items.Clear();
            s.Bags[ViewId.BagArticle].Clear();
            foreach ((string item, int count) in bill) Assert.True(s.GiveItem(item, count), item);
            return 0;
        });
        (place, needs) = await AskAsync(ten);
        Assert.DoesNotContain(needs.Split(' ').Skip(1), line => line.StartsWith('-'));
        captain.Client.Command("RebuildShip 0 " + place);
        Assert.True(await captain.Client.PumpUntilAsync(() => On(captain, s => s.ActiveShip.Model) == model, Wait), $"not rebuilt: {Answer()}; asked for {needs}");
        // (what is left is the 100 and the silver of achievements)
        Assert.Equal((true, 0), On(captain, s => (s.Money < 1_000_000, bill.Keys.Sum(item => Held(s, item)))));
        Assert.Equal((half.Hull, 10), On(captain, s => (s.ActiveShip.LevelLoad > 0 ? Yard.Find(s.ActiveShip.Model)!.Hull : 0, s.ShipTier)));
        Assert.Contains("10.5", (await AskAsync(half)).Needs);

        // the way to level 11 stays open from both
        foreach (ShipDefinition from in new[] { ten, half })
            Assert.DoesNotContain("First", string.Join(" ", On(captain, s => { s.ActiveShip.Model = from.Model; return s.RebuildNeeds(Yard.Find(kind, 11) ?? Yard.Ships.First(ship => ship.Tier == 11)); })));
    }

    [ClientInstallFact]
    public void The_level_10_ships_and_the_other_yards_stay_as_they_were()
    {
        Assert.Equal([2011016, 2011031, 2011024], Enumerable.Range(0, 3).Select(kind => Yard.Find(kind, 10)!.Model));
        Assert.Equal(3, Yard.Ships.Count(ship => ship.Half));
        Assert.DoesNotContain(Yard.Ships, ship => ship.Half && (ship.Sold || ship.Price > 0));
        Assert.Equal(45_000_000, Yard.FindRebuild(10)!.Silver);
        foreach (string city in Yard.Rebuilds.SelectMany(step => step.Cities).Distinct().Where(city => city != "Tortue"))
            Assert.DoesNotContain(Yard.Rebuilds, step => step.Half && ShipRebuildRules.YardRebuilds(Yard.Rules, step, city));
        foreach (string gem in new[] { "IDName_CJ002053", "IDName_CJ002054", "IDName_CJ002055" })
        {
            NpcDefinition seller = Assert.Single(Context.Data.Npcs.Values, npc => npc.Shop?.Values.Any(shelf => shelf.Contains(gem)) == true);
            Assert.Equal((1521, "Jeweler"), (seller.Scene / 1000, seller.Name));
            Assert.Contains(seller.Options, option => option.Action == DialogueAction.Trade);
            Assert.True(Context.Data.ShopPriceOf(gem) > Context.Data.SellBackOf(gem), gem + " could be sold back at a profit");
        }
        // a shop shelf with the number of a bag, the equipment or a hold would wipe that one on the captain's screen
        int[] shelves = [ViewId.ShopEquip, ViewId.Booth, ViewId.ShopItem, ViewId.Shipyard, ViewId.TradeGoods, ViewId.ShopMaterial, ViewId.Provision];
        Assert.All(Context.Data.Npcs.Values.Where(npc => npc.Shop != null), npc => Assert.All(npc.Shop!.Keys, view => Assert.Contains(view, shelves)));
    }

    // ------------------------------------------------------------ hook and thrower

    /// <summary>Saves of 0.4.0 with hook and thrower side by side: nothing is lost, whatever room there is, and it is told once.</summary>
    [ClientInstallTheory]
    [InlineData("ithookroom", false), InlineData("ithookfull", true)]
    public async Task A_save_with_hook_and_thrower_keeps_both_articles(string account, bool full)
    {
        Captain captain = await JoinAsync(account);
        On(captain, s =>
        {
            s.EnsureFleet();
            (s.Character.ShipHook, s.Character.ShipHookWear, s.Character.ShipThrower, s.Character.ShipThrowerWear) = (Hook, 2, Fire, 3);
            s.Character.Fleet!.Add(new OwnedShip { Model = 2011001, Name = "Both", Port = "Athens", Gear = new ShipGear { Hook = Hook, HookWear = 1, Thrower = Smoke, ThrowerWear = 4 } });
            s.Character.Fleet.Add(new OwnedShip { Model = 2011001, Name = "Lone", Port = "Athens", Gear = new ShipGear { Thrower = Fire, ThrowerWear = 5 } });
            if (full) for (int slot = 1; slot <= ViewId.ShipEquipSlots; slot++) s.Bags[ViewId.ShipEquip][slot] = new ItemStack { Name = "NEW_001", Amount = 1, Wear = 1 };
            return 0;
        });
        for (int login = 1; login <= 2; login++)
        {
            await LeaveAsync(captain);
            captain = await JoinAsync(account);
            if (login == 1) await HearAsync(captain, "either a grappling hook or a thrower");
            else
            {
                await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
                Assert.DoesNotContain("either a grappling hook or a thrower", captain.All);
            }
            On(captain, s =>
            {
                CharacterRecord c = s.Character;
                Assert.Equal((Hook, 2, "", 0), (c.ShipHook, c.ShipHookWear, c.ShipThrower, c.ShipThrowerWear));
                ShipGear both = c.Fleet!.Single(f => f.Name == "Both").Gear!, lone = c.Fleet!.Single(f => f.Name == "Lone").Gear!;
                Assert.Equal((Hook, 1, ""), (both.Hook, both.HookWear, both.Thrower));
                Assert.Equal((Fire, 5, ""), (lone.Hook, lone.HookWear, lone.Thrower));
                List<ItemStack> off = (full ? c.Warehouse.Values : s.Bags[ViewId.ShipEquip].Values.AsEnumerable()).Where(i => i.Name is Fire or Smoke).ToList();
                Assert.Equal([(Fire, 3), (Smoke, 4)], off.Select(i => (i.Name, i.Wear)).Order());
                Assert.Equal((1, 1), (Held(s, Fire), Held(s, Smoke)));
                return 0;
            });
            Assert.True(await captain.Client.PumpUntilAsync(() => Shown(captain, 6) == Hook, Wait), "cell 6 shows " + Shown(captain, 6));
            Assert.Equal("", Shown(captain, 7));
        }
        captain.Dispose();
    }

    // ------------------------------------------------------------ Sea Mermaid

    /// <summary>In port and at sea, by a right-click in the bag or on the ship's page, or dropped on any ship cell: she goes up and shows in the ship window.</summary>
    [ClientInstallTheory]
    [InlineData("itmermaidport", false), InlineData("itmermaidsea", true)]
    public async Task The_Sea_Mermaid_is_fitted_wherever_a_captain_tries(string account, bool atSea)
    {
        using Captain captain = await JoinAsync(account);
        if (atSea)
        {
            captain.Client.Say("/ship 1024003");
            Assert.True(await captain.Client.PumpUntilAsync(() => captain.Client.World.SceneId == 1024003 && captain.Client.World.Self.MoveCount > 0, Wait), "not at sea");
        }
        else await GoAsync(captain, 1024001);
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        void Put(int view) => On(captain, s => { (view == ViewId.BagItems ? s.Items : s.Bags[view])[view == ViewId.ShipArticle ? 9 : 20] = new ItemStack { Name = Mermaid, Amount = 1 }; return 0; });
        async Task UpAsync(string how)
        {
            int cell = On(captain, s => s.CellOf(ClientSession.MermaidSlot));
            Assert.True(await captain.Client.PumpUntilAsync(() => Shown(captain, On(captain, s => s.CellOf(ClientSession.MermaidSlot))) == Mermaid, Wait), $"{how}: not in the ship window; {captain.All}");
            Assert.Equal((true, 0), On(captain, s => (s.MermaidGuards, Held(s, Mermaid))));
            cell = On(captain, s => s.CellOf(ClientSession.MermaidSlot));
            captain.Client.UseItem(SeaPackets.ShipEquipmentView, cell);
            Assert.True(await captain.Client.PumpUntilAsync(() => Shown(captain, cell) == "", Wait), how + ": she does not come down");
            Assert.Equal((false, 1), On(captain, s => (s.MermaidGuards, Held(s, Mermaid))));
            On(captain, s => { foreach (int slot in s.Items.Where(i => i.Value.Name == Mermaid).Select(i => i.Key).ToList()) s.Items.Remove(slot); return 0; });
        }
        Put(ViewId.BagItems);
        captain.Client.UseItem(ViewId.BagItems, 20);
        await UpAsync("right-click in the bag");
        Put(ViewId.ShipArticle);
        captain.Client.UseItem(ViewId.ShipArticle, 9);
        await UpAsync("right-click on the ship's page");
        for (int cell = 1; cell <= 9; cell++)
        {
            Put(ViewId.BagItems);
            captain.Client.Command($"FitShipCell {ViewId.BagItems} 20 {cell} {Mermaid}");
            await UpAsync("dropped on cell " + cell);
        }

        // one is enough, and the second stays where it is
        On(captain, s => { s.Items[20] = new ItemStack { Name = Mermaid, Amount = 2 }; return 0; });
        captain.Client.UseItem(ViewId.BagItems, 20);
        Assert.True(await captain.Client.PumpUntilAsync(() => On(captain, s => s.MermaidGuards), Wait));
        captain.Client.UseItem(ViewId.BagItems, 20);
        await HearAsync(captain, "One is enough");
        Assert.Equal(1, On(captain, s => Held(s, Mermaid)));
    }

    [ClientInstallFact]
    public async Task The_Sea_Mermaid_goes_with_the_captain_and_an_old_save_keeps_her_up()
    {
        Captain captain = await JoinAsync("itmermaidold");
        On(captain, s => { s.Items[20] = new ItemStack { Name = Mermaid, Amount = 2 }; s.Character.SeaMermaidUp = true; return 0; });
        await LeaveAsync(captain);
        captain = await JoinAsync("itmermaidold");
        using Captain owner = captain;
        Assert.True(await captain.Client.PumpUntilAsync(() => Shown(captain, 7) == Mermaid, Wait), "she is not up after the update");
        Assert.Equal((true, 1, false), On(captain, s => (s.MermaidGuards, Held(s, Mermaid), s.Character.SeaMermaidUp)));

        await GoAsync(captain, 1024001);
        On(captain, s =>
        {
            s.EnsureFleet();
            s.Character.AuxiliaryCells = [9, 8, 7];
            s.Character.Fleet!.Add(new OwnedShip { Model = 2011001, Name = "Second", Port = "Athens" });
            s.OpenDock();
            s.ChangeShip(2);
            return 0;
        });
        await HearAsync(captain, "is now your flagship");
        Assert.True(await captain.Client.PumpUntilAsync(() => Shown(captain, 7) == Mermaid && Shown(captain, 9) == "", Wait), $"cells 7 and 9 show {Shown(captain, 7)} and {Shown(captain, 9)}");
        Assert.True(On(captain, s => s.MermaidGuards));
    }
}
