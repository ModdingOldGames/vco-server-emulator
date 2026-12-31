using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96 2026-12-27: the catch goes into the ship's hold, not the bag (ClientSession.FishHold). Fish, sea animals and the
/// metal, timber and cloth the net brings up land on the ship's Article page and weigh on the ship's load (caught Fish and Salmon
/// at a find's 0.5); a full hold stops the casting before SP or the net are spent; pearls stay in the bag; the fishing contest,
/// crafting, the warehouse and the shops take the catch from the hold; fish already in a bag still count; a ship change keeps it.
/// </summary>
[Collection("server")]
public sealed class FishHoldTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Offshore = 1024003;
    private const int AthensCity = 1024001;
    private const string Cod = "CJ002237";
    private const string Salmon = "IDName_Tw0117";
    private const string PigIron = "IDName00003823";
    private const string ZeroWeight = "IDName00004568";   // Jone's Reply: a protected, weightless quest article
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public FishHoldTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private World World => _fixture.Server!.Context.World;

    private ResourceNode Ground => GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Scene == Offshore && n.Skill == "SKILL_HALIEUTICS");

    private sealed record Player(GameClient Client, string Name, List<string> Heard) : IDisposable
    {
        public bool Said(string text) { lock (Heard) return Heard.Any(line => line.Contains(text, StringComparison.OrdinalIgnoreCase)); }
        public void Dispose() => Client.Dispose();
    }

    private async Task<Player> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += m => { lock (heard) heard.Add(m.Text); try { _output.WriteLine("[sys] " + m.Text); } catch (InvalidOperationException) { } };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        string name = "";
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (World.Sync) name = World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase))?.Name ?? "";
            return name.Length > 0;
        }, Wait), "no session");
        return new Player(client, name, heard);
    }

    private T On<T>(Player p, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Single(s => s.Name == p.Name));
    }

    private async Task GoAsync(Player p, string command, int scene)
    {
        p.Client.Say(command);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == scene && p.Client.World.Self.MoveCount > 0, Wait), "not in " + scene);
    }

    private static int Page(ClientSession s, string name) => s.Bags[ClientSession.CatchPage].Values.Where(i => i.Name == name).Sum(i => i.Amount);

    private static int InBag(ClientSession s, string name)
        => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Concat(s.Bags[ViewId.BagEquip].Values).Where(i => i.Name == name).Sum(i => i.Amount);

    /// <summary>A fisher offshore with Fishing, a fitted net and full SP.</summary>
    private async Task<Player> FisherAsync(string account)
    {
        Player p = await JoinAsync(account);
        await GoAsync(p, "/ship " + Offshore, Offshore);
        On(p, s =>
        {
            s.GrantSkill("SKILL_HALIEUTICS", 60);
            s.Character.ShipNet = new ItemStack { Name = Ground.Tools[0], Amount = 1 };
            s.SetSp(s.MaxSp);
            return 0;
        });
        return p;
    }

    [ClientInstallFact]
    public async Task The_catch_lands_on_the_ship_Article_page_weighs_on_the_ship_load_and_not_in_the_bag()
    {
        using Player p = await FisherAsync("itfishhold");
        ResourceNode node = Ground;
        HashSet<string> aboard = node.Yields.Select(y => y.Item).Where(ClientSession.CatchGoesAboard).ToHashSet();
        GatheringRules rules = GameplayData.For(_fixture.Server!.Settings).Gathering;
        int cooldown = rules.CooldownMilliseconds;
        try
        {
            rules.CooldownMilliseconds = 0;
            var before = On(p, s => (Load: s.ShipLoad, Bag: aboard.Sum(i => InBag(s, i)), PersonalLoad: Convert.ToSingle(s.Properties.GetValueOrDefault("Load", 0f))));
            int caught = On(p, s =>
            {
                for (int i = 0; i < 80 && aboard.Sum(item => Page(s, item)) < 10; i++) { s.SetSp(s.MaxSp); s.TryGatherAt(node); }
                return aboard.Sum(item => Page(s, item));
            });
            _output.WriteLine($"caught {caught}: " + On(p, s => string.Join(", ", s.Bags[ClientSession.CatchPage].Values.Select(i => i.Name + " x" + i.Amount))));
            Assert.True(caught > 0, "nothing landed on the ship's Article page");
            var after = On(p, s => (Load: s.ShipLoad, Bag: aboard.Sum(i => InBag(s, i)), Weight: s.Bags[ClientSession.CatchPage].Values.Where(i => aboard.Contains(i.Name)).Sum(i => ClientSession.CatchWeight(i.Name) * i.Amount)));
            Assert.Equal(before.Bag, after.Bag);
            Assert.Equal(before.Load + (int)MathF.Round(after.Weight), after.Load);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Said("Your catch goes into your ship's hold"), Wait), "the first catch did not say where it went");

            // caught Fish and Salmon weigh what a find weighs in the bag, 0.5, not the 25 of bought goods
            int load = On(p, s => s.ShipLoad);
            On(p, s => s.Bags[ClientSession.CatchPage][ViewId.ShipArticleMaxSlots] = new ItemStack { Name = Salmon, Amount = 10 });
            Assert.Equal(load + 5, On(p, s => s.ShipLoad));
            Assert.Equal(0.5f, ClientSession.CatchWeight(Salmon));
            Assert.Equal(1f, ClientSession.CatchWeight(Cod));
        }
        finally { rules.CooldownMilliseconds = cooldown; }
    }

    [ClientInstallFact]
    public async Task A_full_hold_stops_the_casting_by_load_or_by_slots_before_SP_or_the_net_are_spent()
    {
        using Player p = await FisherAsync("itfishfull");
        ResourceNode node = Ground;
        GatheringRules rules = GameplayData.For(_fixture.Server!.Settings).Gathering;
        int cooldown = rules.CooldownMilliseconds;
        try
        {
            rules.CooldownMilliseconds = 0;
            // the load: iron up to the last unit
            var (sp, wear) = On(p, s =>
            {
                Dictionary<int, ItemStack> page = s.Bags[ClientSession.CatchPage];
                int free = Enumerable.Range(1, 30).First(slot => !page.ContainsKey(slot));
                page[free] = new ItemStack { Name = PigIron, Amount = Math.Max(0, s.ShipLoadMax - s.ShipLoad) };
                s.SetSp(s.MaxSp);
                return (s.Sp, s.Character.ShipNet!.Wear);
            });
            On(p, s => { s.TryGatherAt(node); return 0; });
            Assert.True(await p.Client.PumpUntilAsync(() => p.Said("Your hold is full: load"), Wait), "no load sentence");
            Assert.Equal((sp, wear), On(p, s => (s.Sp, s.Character.ShipNet!.Wear)));

            // the slots: every free cell of the Article page taken by something weightless, no stack the catch could join
            On(p, s =>
            {
                Dictionary<int, ItemStack> page = s.Bags[ClientSession.CatchPage];
                foreach (int slot in page.Where(pair => pair.Value.Name == PigIron).Select(pair => pair.Key).ToList()) page.Remove(slot);
                for (int slot = 1; slot <= ViewId.ShipArticleMaxSlots; slot++) page.TryAdd(slot, new ItemStack { Name = ZeroWeight, Amount = 1 });
                s.RefreshLoad();
                return 0;
            });
            On(p, s => { s.TryGatherAt(node); return 0; });
            Assert.True(await p.Client.PumpUntilAsync(() => p.Said("no free slot for a new kind of catch"), Wait), "no slots sentence");
            Assert.Equal((sp, wear), On(p, s => (s.Sp, s.Character.ShipNet!.Wear)));
        }
        finally { rules.CooldownMilliseconds = cooldown; }
    }

    [ClientInstallFact]
    public async Task Pearls_from_the_net_still_go_to_the_bag()
    {
        using Player p = await FisherAsync("itfishpearl");
        JewelExchangeCatalog jewels = _fixture.Server!.Context.Data.JewelExchange;
        var permille = jewels.Fishing.Select(f => f.Permille).ToList();
        GatheringRules rules = GameplayData.For(_fixture.Server!.Settings).Gathering;
        int cooldown = rules.CooldownMilliseconds;
        try
        {
            rules.CooldownMilliseconds = 0;
            foreach (JewelFishingFind find in jewels.Fishing) find.Permille = 1000;
            On(p, s =>
            {
                for (int i = 0; i < 60 && jewels.Fishing.All(f => InBag(s, f.Item) == 0); i++) { s.SetSp(s.MaxSp); s.TryGatherAt(Ground); }
                return 0;
            });
            Assert.True(On(p, s => jewels.Fishing.Any(f => InBag(s, f.Item) > 0)), "no pearl in the bag");
            Assert.True(On(p, s => jewels.Fishing.All(f => Page(s, f.Item) == 0)), "a pearl went into the hold");
        }
        finally
        {
            for (int i = 0; i < permille.Count; i++) jewels.Fishing[i].Permille = permille[i];
            rules.CooldownMilliseconds = cooldown;
        }
    }

    [ClientInstallFact]
    public async Task The_fishing_contest_counts_and_takes_Cod_from_the_bag_and_the_hold_by_the_same_count()
    {
        using Player p = await JoinAsync("itfishcontest");
        GameEventDefinition contest = _fixture.Server!.Context.Data.Events.Events.First(e => e.Key == "fishing");
        int index = contest.TurnIns.FindIndex(t => t.Needs.ContainsKey(Cod));
        Assert.True(index >= 0, "no Cod turn-in");
        int needed = contest.TurnIns[index].Needs[Cod];
        // 40 in the hold alone: refused with the count of both places
        On(p, s => { s.Bags[ClientSession.CatchPage][30] = new ItemStack { Name = Cod, Amount = 40 }; return 0; });
        string refused = On(p, s => s.TurnIn(contest, index));
        Assert.Contains("(you have 40)", refused);
        // an older save's Cod in the bag counts as well: the bag first, then the hold
        On(p, s => { s.Bags[ViewId.BagArticle][17] = new ItemStack { Name = Cod, Amount = needed - 30 }; return 0; });
        long money = On(p, s => s.Money);
        string reply = On(p, s => s.TurnIn(contest, index));
        _output.WriteLine(reply);
        Assert.DoesNotContain("Bring me", reply);
        Assert.Equal((0, 10), On(p, s => (InBag(s, Cod), Page(s, Cod))));
        Assert.True(On(p, s => s.Money) > money, "no purse");
    }

    [ClientInstallFact]
    public async Task Beside_the_ship_crafting_the_warehouse_and_the_shops_take_the_catch_from_the_hold()
    {
        using Player p = await JoinAsync("itfishport");
        await GoAsync(p, "/go " + AthensCity, AthensCity);
        RecipeBook book = RecipeBook.For(_fixture.Server!.Settings);
        RecipeDefinition recipe = book.ByName.Values.Where(r => r.Ingredients.Count > 0 && r.Ingredients.All(i => i.Name == PigIron))
            .OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).First();
        string? tool = book.NeedsTool(recipe) ? RecipeBook.ToolsOf(recipe.Category).First(t => book.ToolFits(t, recipe)) : null;
        On(p, s =>
        {
            s.GrantSkill(recipe.Category, Math.Max(1, recipe.SkillLevel) + 30);
            if (recipe.Drawing.Length > 0) s.Character.Drawings.Add(recipe.Drawing);
            if (tool != null)
            {
                Assert.True(s.GiveItem(tool, 1), "tool not given");
                s.MoveGear(ViewId.BagEquip, s.Bags[ViewId.BagEquip].First(pair => pair.Value.Name == tool).Key);
            }
            s.Bags[ClientSession.CatchPage][29] = new ItemStack { Name = PigIron, Amount = 200 };
            s.SetSp(s.MaxSp);
            return 0;
        });
        Assert.True(On(p, s => s.HoldInReach()), "Athens City: the ship's hold is not in reach");
        var scripts = new List<string>();
        p.Client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        On(p, s => { s.Craft(recipe.Name); return 0; });
        Assert.True(await p.Client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(t => t.StartsWith("MakingItemOK", StringComparison.Ordinal) || t.StartsWith("MakingItemFailed", StringComparison.Ordinal)); },
            TimeSpan.FromSeconds(recipe.Seconds + 8)), "no compose result: " + string.Join(" | ", p.Heard));
        Assert.DoesNotContain(p.Heard, line => line.Contains("not enough resources", StringComparison.OrdinalIgnoreCase));
        int iron = On(p, s => Page(s, PigIron));
        _output.WriteLine($"{recipe.Name}: Pig Iron aboard 200 -> {iron}");
        Assert.True(iron <= 200 && On(p, s => InBag(s, PigIron)) == 0);

        // the warehouse takes a stack straight from the Article page
        int warehouseNpc = _fixture.Server.Context.Data.Npcs.Values.First(n => n.Options.Any(o => o.Action == DialogueAction.Warehouse)).Id;
        On(p, s => { s.Bags[ClientSession.CatchPage][28] = new ItemStack { Name = Cod, Amount = 7 }; s.OpenWarehouse(warehouseNpc); s.OnWarehouseSelect(ClientSession.CatchPage, 0, 28); return 0; });
        Assert.Equal((0, 7), On(p, s => (Page(s, Cod), s.Character.Warehouse.Values.Where(i => i.Name == Cod).Sum(i => i.Amount))));
        On(p, s => { s.CloseWarehouse(); return 0; });

        // a shop buys the material catch from the page, a Trader the caught Salmon (no trade profit, no Eloquence)
        long money = On(p, s => s.Money);
        On(p, s => { s.OpenShop(new Dictionary<int, List<string>> { [ViewId.ShopMaterial] = [PigIron] }); s.SellToShop(ViewId.ShopMaterial, ClientSession.CatchPage, 29, Page(s, PigIron)); s.CloseShop(); return 0; });
        Assert.Equal(0, On(p, s => Page(s, PigIron)));
        Assert.True(On(p, s => s.Money) > money, "the shop paid nothing for the iron aboard");
        money = On(p, s => s.Money);
        long eloquence = On(p, s => s.Character.SkillExperience.GetValueOrDefault("SKILL_SPEECHCRAFT"));
        On(p, s => { s.Bags[ClientSession.CatchPage][27] = new ItemStack { Name = Salmon, Amount = 4, Found = FoundGoods.Is(Salmon) }; s.OpenShop(new Dictionary<int, List<string>> { [ViewId.TradeGoods] = [Salmon] }); return 0; });
        Assert.True(await p.Client.PumpUntilAsync(() => p.Said("lies on the Article page of Ship Property"), Wait), "the Trader did not say where the catch lies");
        On(p, s => { s.SellToShop(ViewId.TradeGoods, ClientSession.CatchPage, 27, 4); s.CloseShop(); return 0; });
        Assert.Equal(0, On(p, s => Page(s, Salmon)));
        Assert.True(On(p, s => s.Money) > money, "the Trader paid nothing for the caught Salmon");
        Assert.Equal(eloquence, On(p, s => s.Character.SkillExperience.GetValueOrDefault("SKILL_SPEECHCRAFT")));
    }

    [ClientInstallFact]
    public async Task A_ship_change_keeps_the_catch_aboard_and_a_save_keeps_its_plain_form()
    {
        using Player p = await JoinAsync("itfishswap");
        await GoAsync(p, "/go " + AthensCity, AthensCity);
        On(p, s =>
        {
            s.EnsureFleet();
            s.Character.Fleet!.Add(new OwnedShip { Model = s.Character.Fleet[0].Model, Name = "Spare" });
            s.Bags[ClientSession.CatchPage][26] = new ItemStack { Name = Cod, Amount = 12 };
            s.Bags[ClientSession.CatchPage][25] = new ItemStack { Name = Salmon, Amount = 6, Found = FoundGoods.Is(Salmon) };
            s.RefreshLoad();
            return 0;
        });
        int load = On(p, s => s.ShipLoad);
        On(p, s => { s.OpenDock(); s.ChangeShip(2); return 0; });
        Assert.True(await p.Client.PumpUntilAsync(() => p.Said("is now your flagship"), Wait), "no ship change");
        Assert.Equal((12, 6, load), On(p, s => (Page(s, Cod), Page(s, Salmon), s.ShipLoad)));

        // the save: the catch is a plain article of the ship's Article page (no new field), so an older server reads it as one
        // (there Salmon weighs its catalogue 25 and can be taken into the bag beside the Docker; nothing is lost)
        string json = On(p, s => JsonSerializer.Serialize(s.Character.Bags![ClientSession.CatchPage]));
        _output.WriteLine(json);
        using JsonDocument doc = JsonDocument.Parse(json);
        var known = typeof(ItemStack).GetProperties().Select(property => property.Name).ToHashSet();
        foreach (JsonProperty slot in doc.RootElement.EnumerateObject())
            foreach (JsonProperty field in slot.Value.EnumerateObject()) Assert.Contains(field.Name, known);
        Assert.Contains("\"" + Salmon + "\"", json);
    }
}
