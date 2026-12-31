using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Rows of slots for the warehouse (WarehouseSpace): bought at the Warehouse Manager after a question that names the price, for
/// good, without any load; load in lots of 10, 100 and 500. Saves of other versions lose nothing.
/// </summary>
[Collection("server")]
public sealed class WarehouseRowsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Mineral = "IDName00004591";
    private const DialogueAction Row = (DialogueAction)640, RowYes = (DialogueAction)641, LoadYes = (DialogueAction)642, Lot100 = (DialogueAction)643, Lot500 = (DialogueAction)644;
    private readonly ServerFixture _fixture;

    public WarehouseRowsTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private async Task<GameClient> JoinAsync(string account, string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private T OnServer<T>(string name, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Last(s => s.InWorld && s.Name == name));
    }

    [Fact]
    public void Six_rows_lead_from_18_to_54_slots_at_the_agreed_prices()
    {
        var rules = new EconomyRules();
        var record = new CharacterRecord();
        Assert.Equal(18, WarehouseSpace.Slots(record, rules));
        Assert.Equal(54, WarehouseSpace.Most(rules));
        foreach ((int price, int slots) in new[] { (10_000, 24), (40_000, 30), (120_000, 36), (400_000, 42), (1_500_000, 48), (5_000_000, 54) })
        {
            Assert.Equal(price, WarehouseSpace.NextPrice(record, rules));
            WarehouseSpace.AddRow(record);
            Assert.Equal(slots, WarehouseSpace.Slots(record, rules));
        }
        Assert.Equal(0, WarehouseSpace.NextPrice(record, rules));
    }

    [Fact]
    public void Bought_rows_stand_where_an_older_version_keeps_them_and_open_no_bag_slots()
    {
        var record = new CharacterRecord();
        int bag = BagSpace.Capacity(record), ship = BagSpace.ShipCapacity(record);
        WarehouseSpace.AddRow(record);
        WarehouseSpace.AddRow(record);
        // 0.2.0 reads and writes this list as it is; anything it has no field for it would drop
        Assert.Equal(2, record.SlotItemsUsed.Count);
        Assert.Equal((bag, ship), (BagSpace.Capacity(record), BagSpace.ShipCapacity(record)));
        var again = JsonSerializer.Deserialize<CharacterRecord>(JsonSerializer.Serialize(record))!;
        Assert.Equal(30, WarehouseSpace.Slots(again, new EconomyRules()));
    }

    [ClientInstallFact]
    public async Task The_manager_asks_before_a_row_is_paid_and_the_open_window_grows()
    {
        const string name = "Itrows";
        using GameClient client = await JoinAsync("itrows", name);
        int npc = _fixture.Server!.Context.Data.Npcs.Values.First(n => n.Options.Any(o => o.Action == DialogueAction.Warehouse)).Id;
        NpcDialogueMessage? menu = null;
        client.DialogueOpened += m => menu = m;

        OnServer(name, s =>
        {
            s.SetMoney(12_000);
            s.Character.Warehouse[3] = new ItemStack { Name = Mineral, Amount = 4 };
            s.ChooseOption(npc, DialogueAction.Warehouse);
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => menu?.Entries.Any(e => e.Number == (int)Row && e.Text.Contains("24") && e.Text.Contains("10,000")) == true, Wait), "no row on offer");
        Assert.Contains(menu!.Entries, e => e.Text.Contains("500 more loads (250,000 silver)"));

        // a yes nobody was asked for buys nothing
        OnServer(name, s => { s.ChooseOption(npc, RowYes); Assert.Equal((12_000, 18), (s.Money, s.WarehouseSlots)); return 0; });

        menu = null;
        OnServer(name, s => { s.ChooseOption(npc, Row); Assert.Equal((12_000, 18), (s.Money, s.WarehouseSlots)); return 0; });
        Assert.True(await client.PumpUntilAsync(() => menu?.Entries.Any(e => e.Number == (int)RowYes) == true, Wait), "no question");
        string words = string.Join(" ", menu!.Entries.Select(e => e.Text));
        Assert.Contains("10,000 silver", words);
        Assert.Contains("No load comes with the row", words);
        Assert.Contains("500 silver a load", words);
        // the answer that changes nothing comes first
        Assert.Equal((int)DialogueAction.Warehouse, menu.Entries.First(e => e.Number != 0).Number);

        OnServer(name, s =>
        {
            float load = s.WarehouseLoadMax;
            s.ChooseOption(npc, RowYes);
            s.ChooseOption(npc, RowYes); // pressed twice: only one row
            Assert.Equal((2_000, 24, load), (s.Money, s.WarehouseSlots, s.WarehouseLoadMax));
            // the next row costs more than he has
            s.ChooseOption(npc, Row);
            s.ChooseOption(npc, RowYes);
            Assert.Equal((2_000, 24), (s.Money, s.WarehouseSlots));
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.Warehouse) is { Capacity: 24 } v && v.Items.ContainsKey(3), Wait), "the window did not grow with its contents");
    }

    [ClientInstallFact]
    public async Task Load_is_sold_in_three_lots_at_one_price_and_the_large_ones_are_asked_first()
    {
        const string name = "Itloads";
        using GameClient client = await JoinAsync("itloads", name);
        int npc = _fixture.Server!.Context.Data.Npcs.Values.First(n => n.Options.Any(o => o.Action == DialogueAction.Warehouse)).Id;
        OnServer(name, s =>
        {
            s.SetMoney(305_000);
            s.ChooseOption(npc, DialogueAction.Warehouse);
            s.ChooseOption(npc, DialogueAction.WarehouseExpand);
            Assert.Equal((300_000, 510f), (s.Money, s.WarehouseLoadMax));
            s.ChooseOption(npc, Lot100);
            Assert.Equal((300_000, 510f), (s.Money, s.WarehouseLoadMax));
            s.ChooseOption(npc, LoadYes);
            Assert.Equal((250_000, 610f), (s.Money, s.WarehouseLoadMax));
            s.ChooseOption(npc, Lot500);
            s.ChooseOption(npc, LoadYes);
            Assert.Equal((0, 1110f, 18), (s.Money, s.WarehouseLoadMax, s.WarehouseSlots));
            // the shared storage sells nothing
            s.SetMoney(20_000);
            s.ChooseOption(npc, DialogueAction.SharedStorage);
            s.ChooseOption(npc, Row);
            s.ChooseOption(npc, RowYes);
            Assert.Equal((20_000, 18), (s.Money, s.WarehouseSlots));
            return 0;
        });
    }

    [ClientInstallFact]
    public void A_bot_buys_a_row_only_when_its_warehouse_is_full_and_it_owns_ten_times_the_price()
    {
        var progress = new RecordProgress(_fixture.Server!.Context.Data, true);
        CharacterRecord Full(int money, int stacks) => new()
        {
            Money = money, WarehouseLoad = 100_000,
            Warehouse = Enumerable.Range(1, stacks).ToDictionary(i => i, i => new ItemStack { Name = "Itkeeps" + i, Amount = 1 }),
            Items = new() { [1] = new ItemStack { Name = Mineral, Amount = 1 } },
        };
        CharacterRecord room = Full(1_000_000, 17), poor = Full(99_999, 18), rich = Full(100_000, 18);
        Assert.True(progress.Store(room, 1));
        Assert.Equal((1_000_000, 0), (room.Money, WarehouseSpace.Rows(room)));
        Assert.False(progress.Store(poor, 1));
        Assert.Equal((99_999, 0), (poor.Money, WarehouseSpace.Rows(poor)));
        Assert.True(progress.Store(rich, 1));
        Assert.Equal((90_000, 1), (rich.Money, WarehouseSpace.Rows(rich)));
        Assert.Equal(Mineral, rich.Warehouse![19].Name);
    }
}
