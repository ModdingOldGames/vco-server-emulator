using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The masts and helms of Ship-building, fitted by the shipwright (Data/ShipParts.cs, owner's decision 2026-12-26).</summary>
[Collection("server")]
public sealed class ShipPartTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private async Task<(GameClient Client, string Name, List<string> Said)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var said = new List<string>();
        client.SystemMessageReceived += m => { lock (said) said.Add(m.Text); };
        string name = account[..1].ToUpperInvariant() + account[1..];
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/go 1024001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in Athens");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        return (client, name, said);
    }

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) return action(context.World.FindPlayer(name)!);
    }

    private GameData Data => fixture.Server!.Context.Data;
    private ShipCatalogData Yard => ShipCatalog.Load(fixture.Server!.Settings);
    private int Shipwright => Data.Npcs.Values.First(npc => npc.Scene / 1000 == 1024 && npc.Shop?.ContainsKey(ViewId.Shipyard) == true).Id;
    private string Part(string part, int tier) => ShipParts.KeyFor(Data, part, tier)!;
    private static int Carried(ClientSession s, string item) => s.Bags.Values.Append(s.Items).Distinct().Sum(bag => bag.Values.Where(stack => stack.Name == item).Sum(stack => stack.Amount));

    private static int Model(ShipCatalogData yard, int tier) => yard.Ships.First(ship => ship.Tier == tier && !ship.NpcOnly && ship.Profession == 0).Model;

    /// <summary>The flagship becomes a sound ship of this level, without parts.</summary>
    private void Sail(ClientSession s, int tier)
    {
        s.ActiveShip.Model = Model(Yard, tier);
        ShipParts.Clear(s.ActiveShip);
        s.Character.ShipHull = s.Character.ShipSail = -1;
    }

    [ClientInstallFact]
    public void All_ten_levels_of_both_can_be_made_without_a_drawing()
    {
        IReadOnlyList<RecipeDefinition> book = RecipeBook.For(fixture.Server!.Settings).All;
        string[] made = book.Select(r => r.Name).ToArray();
        for (int tier = 1; tier <= ShipParts.HighestLevel; tier++)
            foreach (string part in new[] { ShipParts.Mast, ShipParts.Helm })
            {
                string item = Part(part, tier);
                RecipeDefinition recipe = Assert.Single(book, r => r.Name == item);
                Assert.Equal("SKILL_SHIPBUILDING", recipe.Category);
                Assert.True(recipe.KnownWith([]), $"{Data.NameOf(item)} asks for a drawing nobody can get");
                Assert.Equal(1 + 10 * (tier - 1), recipe.SkillLevel); // level 9 says 11 in the client's list, a typo for 81
                int number = int.Parse(item.AsSpan(6));
                Assert.Equal((150 + 120 * (tier - 1)) * 3 / 2, Data.PriceOf("IDName" + (number - 1).ToString("D8"))); // the drawing is no dearer than before
                // the timber and metal in it are what lumberjacks and miners make
                Assert.All(recipe.Ingredients, i => Assert.Contains(i.Name, made));
                // worth building: a piece brings more than its materials cost at 60 % success, and an NPC shop pays less than them
                int materials = recipe.Ingredients.Sum(i => Data.PriceOf(i.Name) * i.Amount);
                Assert.True(Data.PriceOf(item) * 0.6 > materials, $"{Data.NameOf(item)}: {Data.PriceOf(item)} for {materials} of materials");
                // no loop: materials from the shops (or, where none sells them, at their list price, which is lower), sold to a shop as a
                // player's or a bot's piece, bring nothing even if every try succeeds (stunt and Knowledge raise the 60 %)
                int bought = recipe.Ingredients.Sum(i => Math.Min(Data.PriceOf(i.Name), Data.ShopPriceOf(i.Name)) * i.Amount);
                foreach (int chance in new[] { recipe.SuccessPercent, 75, 90, 100 })
                    Assert.True((long)Math.Max(Data.SellBackOf(item), Data.SellBackOf(item, fullPrice: true)) * Math.Max(1, recipe.Amount) * chance <= bought * 100L,
                        $"{Data.NameOf(item)} makes silver at a shop at {chance} %");
            }
        Assert.Null(ShipParts.KeyFor(Data, ShipParts.Mast, 0));
        Assert.Equal(Part(ShipParts.Mast, 10), Part(ShipParts.Mast, 12));
    }

    [Fact]
    public void The_numbers_and_the_share_of_the_sails()
    {
        FleetRules rules = Yard.Rules;
        Assert.Equal((0, 3, 3), (rules.RebuildShipParts, rules.MastSailPercent, rules.HelmTurnPercent));
        Assert.Equal(1030, ShipParts.SailMax(rules, new OwnedShip { Mast = 5 }, 1000));
        Assert.Equal(1000, ShipParts.SailMax(rules, new OwnedShip { Helm = 5 }, 1000));
        Assert.Equal((3, 0), (ShipParts.TurnPercent(rules, new OwnedShip { Helm = 1 }), ShipParts.TurnPercent(rules, new OwnedShip { Mast = 1 })));
        Assert.Equal(515, ShipParts.SameShare(500, 1000, 1030));
        Assert.Equal(1030, ShipParts.SameShare(1000, 1000, 1030));
        Assert.Equal(0, ShipParts.SameShare(0, 1000, 1030));
        Assert.Equal(-1, ShipParts.SameShare(-1, 1000, 1030));
        ShipRules sea = SeaNpcs.Load(fixture.Server!.Settings).Rules;
        Assert.Equal(CombatRules.TurnRate(sea, 10, 100, 100) * 1.03, CombatRules.TurnRate(sea, 10, 100, 100, 3), 1.0);
        Assert.Equal(1800, CombatRules.TurnRate(sea, 1000, 100, 100, 3));
    }

    [Fact]
    public void Parts_are_saved_with_their_ship_and_an_old_save_has_none()
    {
        var record = new CharacterRecord { Name = "Rigger", Fleet = [new OwnedShip { Name = "A", Mast = 4 }, new OwnedShip { Name = "B", Helm = 7 }] };
        string text = JsonSerializer.Serialize(record, SavedText.Json);
        Assert.Equal([(4, 0), (0, 7)], JsonSerializer.Deserialize<CharacterRecord>(text, SavedText.Json)!.Fleet!.Select(s => (s.Mast, s.Helm)));
        string old = text.Replace("\"Mast\"", "\"X\"", StringComparison.OrdinalIgnoreCase).Replace("\"Helm\"", "\"Y\"", StringComparison.OrdinalIgnoreCase);
        Assert.All(JsonSerializer.Deserialize<CharacterRecord>(old, SavedText.Json)!.Fleet!, ship => Assert.Equal((0, 0), (ship.Mast, ship.Helm)));
    }

    [ClientInstallFact]
    public async Task The_shipwright_fits_both_once_in_port_and_the_sails_keep_their_share()
    {
        (GameClient client, string name, List<string> said) = await JoinAsync("itrigger");
        using GameClient owner = client;
        int npc = Shipwright;
        string mast = Part(ShipParts.Mast, 5), helm = Part(ShipParts.Helm, 5);
        (int max, int turn) = On(name, s =>
        {
            s.EnsureFleet();
            Sail(s, 5);
            Assert.True(s.OpenFleetMenu(npc));
            // none carried, and a part of another level does not count
            Assert.Equal(("none in your bag", "none in your bag"), (s.PartRefusal(ShipParts.Mast), s.PartRefusal(ShipParts.Helm)));
            Assert.True(s.GiveItem(Part(ShipParts.Mast, 4), 1));
            Assert.False(s.FitShipPart(npc, ShipParts.Mast));
            Assert.True(s.GiveItem(mast, 2));
            Assert.True(s.GiveItem(helm, 1));
            return (s.FleetSailMax, s.ShipTurnRate);
        });
        On(name, s =>
        {
            s.Character.ShipSail = max / 2;
            long money = s.Money;
            Assert.True(s.HandleFleetOption(npc, FleetOption.FitMast));
            Assert.Equal((5, 0, 1), (s.ActiveShip.Mast, s.ActiveShip.Helm, Carried(s, mast)));
            Assert.Equal(max + max * 3 / 100, s.FleetSailMax);
            Assert.InRange(s.ShipSail, s.FleetSailMax / 2 - 1, s.FleetSailMax / 2 + 1);
            Assert.Equal(turn, s.ShipTurnRate);
            // the second mast stays in the bag
            Assert.Equal("already fitted", s.PartRefusal(ShipParts.Mast));
            Assert.False(s.FitShipPart(npc, ShipParts.Mast));
            Assert.Equal((1, max + max * 3 / 100), (Carried(s, mast), s.FleetSailMax));
            Assert.True(s.HandleFleetOption(npc, FleetOption.FitHelm));
            Assert.Equal((5, 0), (s.ActiveShip.Helm, Carried(s, helm)));
            Assert.InRange(s.ShipTurnRate, turn * 1.03 - 1, turn * 1.03 + 1);
            Assert.Equal(money, s.Money);
            Assert.Equal("5,3,5,3", s.FleetShipDetails()["ShipParts"]);
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => { lock (said) return said.Any(t => t.Contains("Level 5 Mast fitted", StringComparison.Ordinal)); }, Wait), string.Join(" | ", said));
        // another ship has her own, and the first keeps hers in the dock
        On(name, s =>
        {
            s.Character.Fleet!.Add(new OwnedShip { Model = Model(Yard, 5), Name = "Second" });
            Assert.Equal("already fitted", s.PartRefusal(ShipParts.Mast));
            Assert.Equal((0, 0), (s.Character.Fleet[^1].Mast, s.Character.Fleet[^1].Helm));
            return 0;
        });
        // nobody fits a mast without a shipwright
        On(name, s =>
        {
            ShipParts.Clear(s.ActiveShip);
            Assert.False(s.FitShipPart(npc + 1, ShipParts.Mast));
            Assert.Equal((0, 1), (s.ActiveShip.Mast, Carried(s, mast)));
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task Not_at_sea_and_not_for_the_beginner_ship()
    {
        (GameClient client, string name, _) = await JoinAsync("itriggersea");
        using GameClient owner = client;
        int npc = Shipwright;
        On(name, s =>
        {
            s.EnsureFleet();
            Sail(s, 0);
            Assert.True(s.GiveItem(Part(ShipParts.Mast, 1), 1));
            Assert.Equal("she must be of level 1 first", s.PartRefusal(ShipParts.Mast));
            Sail(s, 1);
            Assert.Equal("", s.PartRefusal(ShipParts.Mast));
            return 0;
        });
        client.Say("/ship 1505003");
        Assert.True(await client.PumpUntilAsync(() => On(name, s => s.AtSea), Wait), "not at sea");
        On(name, s =>
        {
            Assert.Equal("only in port", s.PartRefusal(ShipParts.Mast));
            Assert.False(s.FitShipPart(npc, ShipParts.Mast));
            Assert.Equal((0, 1), (s.ActiveShip.Mast, Carried(s, Part(ShipParts.Mast, 1))));
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task A_rebuild_never_needs_parts_and_takes_the_old_ones_off()
    {
        (GameClient client, string name, _) = await JoinAsync("itriggerbuild");
        using GameClient owner = client;
        int npc = Shipwright;
        On(name, s =>
        {
            s.EnsureFleet();
            Sail(s, 0);
            s.SetMoney(1_000_000);
            Assert.True(s.GiveItem(Yard.Rules.Timber[0], 2));
            Assert.True(s.GiveItem(Yard.Rules.Metal[0], 2));
            // a part that could not be there any more must not outlive the rebuild
            s.ActiveShip.Mast = s.ActiveShip.Helm = 1;
            s.OpenFleetMenu(npc);
            s.OpenRebuild(npc);
            s.RebuildShip(1);
            Assert.Equal(1, s.ShipTier);
            Assert.Equal((0, 0), (s.ActiveShip.Mast, s.ActiveShip.Helm));
            Assert.Equal("0,3,0,3", s.FleetShipDetails()["ShipParts"]);
            // and the parts of the new level go on right after it
            Assert.True(s.GiveItem(Part(ShipParts.Mast, 1), 1));
            Assert.True(s.FitShipPart(npc, ShipParts.Mast));
            Assert.Equal(s.FleetSailMax, s.ShipSail);
            return 0;
        });
    }
}
