using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The three equal auxiliary cells of the ship window (Soldier96 2026-12-27; ClientSession.AuxiliaryCells) and what a telescope
/// asks of the ship (owner 2026-12-27; ClientSession.TelescopeRefusal).
/// </summary>
[Collection("server")]
public sealed class ShipAuxiliaryCellsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Net = "IDName00003395", BetterNet = "IDName00003396", Hook = "IDName00003584", Thrower = "IDName00003604", Mines = "IDName00004807";
    private const string Telescope = "IDName00004798", Pilot = "IDName00004799", Compass = ExpeditionRules.Compass;
    private readonly ServerFixture _fixture;

    public ShipAuxiliaryCellsTests(ServerFixture fixture) => _fixture = fixture;

    private async Task<(GameClient Client, List<string> Heard)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return (client, heard);
    }

    private T On<T>(string account, Func<ClientSession, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context.World.FindPlayer(account[..1].ToUpperInvariant() + account[1..])!);
    }

    private static string Shown(GameClient client, int cell)
        => client.World.View(SeaPackets.ShipEquipmentView)?.Items.TryGetValue(cell, out var item) == true ? Convert.ToString(item["Name"])! : "";

    private static async Task Shows(GameClient client, string seven, string eight, string nine)
        => Assert.True(await client.PumpUntilAsync(() => Shown(client, 7) == seven && Shown(client, 8) == eight && Shown(client, 9) == nine, Wait),
            $"cells 7-9 show {Shown(client, 7)}, {Shown(client, 8)}, {Shown(client, 9)}");

    /// <summary>A save from before: thrower, net and mines each in the cell they always had.</summary>
    private void Load(string account) => On(account, s =>
    {
        s.EnsureShipState();
        s.Character.AuxiliaryCells = null;
        s.Character.ShipHook = Hook;
        s.Character.ShipThrower = Thrower;
        s.Character.ShipThrowerWear = 3;
        s.Character.ShipNet = new ItemStack { Name = Net, Amount = 1, Wear = 7 };
        s.Character.ShipMine = new ItemStack { Name = Mines, Amount = 5 };
        return 0;
    });

    [Client070InstallFact]
    public async Task Old_saves_keep_their_cells_and_any_auxiliary_article_goes_into_any_of_the_three()
    {
        const string account = "auxcells";
        (GameClient client, _) = await JoinAsync(account);
        using (client) Load(account);
        await Task.Delay(500);
        (client, List<string> heard) = await JoinAsync(account);
        using (client)
        {
            await Shows(client, Thrower, Net, Mines);
            Assert.Equal(Hook, Shown(client, 6));

            // two full cells change places; wear and number stay with their article
            client.Command($"FitShipCell 10 9 7 {Mines}");
            await Shows(client, Mines, Net, Thrower);
            On(account, s =>
            {
                Assert.Equal((3, 7, 5), (s.Character.ShipThrowerWear, s.Character.ShipNet!.Wear, s.Character.ShipMine!.Amount));
                Assert.Equal(new[] { 9, 8, 7 }, s.Character.AuxiliaryCells);
                Assert.True(s.SellToShop(ClientSession.YardPartsView, SeaPackets.ShipEquipmentView, 9, 1) || true);
                Assert.Equal(5, s.Character.ShipMine.Amount); // cell 9 is the thrower's now: no mine is sold from it
                return 0;
            });

            // a request that comes too late, one from the grappling cell and one into it change nothing
            client.Command($"FitShipCell 10 9 8 {Mines}");
            client.Command($"FitShipCell 10 6 7 {Hook}");
            client.Command($"FitShipCell 10 7 6 {Mines}");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
            await Shows(client, Mines, Net, Thrower);
            Assert.Equal(Hook, Shown(client, 6));

            // a right-click takes off what is really there
            client.UseItem(SeaPackets.ShipEquipmentView, 8);
            await Shows(client, Mines, "", Thrower);
            Assert.Null(On(account, s => s.Character.ShipNet));

            // another net dropped on the thrower's cell goes there; the thrower takes the free one
            int slot = On(account, s => { s.Bags[ViewId.BagEquip][30] = new ItemStack { Name = BetterNet, Amount = 1 }; return 30; });
            client.Command($"FitShipCell {ViewId.BagEquip} {slot} 9 {BetterNet}");
            await Shows(client, Mines, Thrower, BetterNet);
        }
        // and the places survive a logout
        await Task.Delay(500);
        (client, heard) = await JoinAsync(account);
        using (client)
        {
            await Shows(client, Mines, Thrower, BetterNet);
            On(account, s => { s.Character.AuxiliaryCells = [7, 7, 9]; return 0; });
        }
        await Task.Delay(500);
        (client, heard) = await JoinAsync(account);
        using (client) await Shows(client, Thrower, BetterNet, Mines); // nonsense in a save: the first cells
        Assert.NotNull(heard);
    }

    [Client070InstallFact]
    public async Task Nothing_moves_at_sea_and_a_refused_article_leaves_the_cells_alone()
    {
        const string account = "auxrefuse";
        (GameClient client, List<string> heard) = await JoinAsync(account);
        using (client)
        {
            // a thrower asks for the Grappling stunt, which a new captain has not learnt
            On(account, s => { s.Bags[ViewId.BagEquip][30] = new ItemStack { Name = Thrower, Amount = 1 }; return 0; });
            client.Command($"FitShipCell {ViewId.BagEquip} 30 9 {Thrower}");
            Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains("Grappling")); }, Wait));
            On(account, s =>
            {
                Assert.Equal("", s.Character.ShipThrower);
                Assert.Null(s.Character.AuxiliaryCells);
                Assert.Equal(Thrower, s.Bags[ViewId.BagEquip][30].Name);
                return 0;
            });
        }
    }

    public static TheoryData<int, int, int> Ladder => new()
    {
        { 4798, 2, 11 }, { 4799, 3, 21 }, { 4800, 4, 31 }, { 4801, 5, 41 }, { 4802, 6, 51 }, { 4803, 7, 61 }, { 4804, 8, 71 }, { 4805, 9, 81 }, { 4806, 10, 91 },
    };

    [Theory]
    [MemberData(nameof(Ladder))]
    public void Each_telescope_asks_for_a_ship_level_and_maneuverability(int number, int level, int move)
    {
        Assert.NotNull(_fixture.Server);
        string key = $"IDName{number:D8}";
        Assert.Equal((level, move), ClientSession.TelescopeNeeds(key));
        Assert.True(ClientSession.TelescopeFits(key, level, move));
        Assert.False(ClientSession.TelescopeFits(key, level - 1, move));
        Assert.False(ClientSession.TelescopeFits(key, level, move - 1));
        var bag = ClientSession.ItemProperties(new ItemStack { Name = key, Amount = 1 }, 1);
        Assert.Equal((level, move), (Convert.ToInt32(bag["NeedShipLevel"]), Convert.ToInt32(bag["NeedShipMove"])));
    }

    [Fact]
    public void The_compasses_ask_for_maneuverability_only_and_other_articles_for_nothing()
    {
        Assert.NotNull(_fixture.Server);
        Assert.Equal((0, 91), ClientSession.TelescopeNeeds(Compass));
        foreach (string other in new[] { "IDName00004462", "IDName00013041", "DJ003001", Net }) Assert.True(ClientSession.TelescopeFits(other, 0, 0), other);
    }

    [Client070InstallFact]
    public async Task A_telescope_the_ship_cannot_use_is_not_put_on_and_one_worn_already_stays_without_effect()
    {
        const string account = "auxscope";
        (GameClient client, List<string> heard) = await JoinAsync(account);
        using (client)
        {
            On(account, s =>
            {
                Dictionary<int, ItemStack> bag = s.Bags[ViewId.BagEquip], worn = s.Bags[ViewId.Equipped];
                worn.Remove(ClientSession.BadgeSlot);
                worn.Remove(ClientSession.SecondBadgeSlot);
                bag[30] = new ItemStack { Name = Pilot, Amount = 1 };
                s.MoveGear(ViewId.BagEquip, 30);
                Assert.Equal(Pilot, bag[30].Name);
                Assert.DoesNotContain(worn.Values, item => item.Name == Pilot);

                // worn in an old save: it stays in its cell, counts for nothing and may be taken off
                worn[ClientSession.SecondBadgeSlot] = new ItemStack { Name = Telescope, Amount = 1 };
                Assert.Equal(1, s.DiscoveryGrade);
                Assert.Equal(Telescope, worn[ClientSession.SecondBadgeSlot].Name);
                s.MoveGear(ViewId.Equipped, ClientSession.SecondBadgeSlot);
                Assert.False(worn.ContainsKey(ClientSession.SecondBadgeSlot));
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.StartsWith("The Pilot needs a ship of level 3 with Maneuverability 21; yours has level ", StringComparison.Ordinal)); }, Wait),
                string.Join(" | ", heard));
        }
    }

    [Client070InstallFact]
    public async Task A_worn_telescope_that_stops_working_is_told_once_and_not_at_every_login()
    {
        const string account = "auxonce";
        const string words = "The Pilot needs a ship of level 3";
        (GameClient client, _) = await JoinAsync(account);
        using (client) On(account, s => { s.Bags[ViewId.Equipped][ClientSession.SecondBadgeSlot] = new ItemStack { Name = Pilot, Amount = 1 }; return 0; });
        for (int login = 1; login <= 3; login++)
        {
            await Task.Delay(500);
            (client, List<string> heard) = await JoinAsync(account);
            using (client)
            {
                await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
                lock (heard) Assert.Equal(login == 1 ? 1 : 0, heard.Count(t => t.StartsWith(words, StringComparison.Ordinal)));
                Assert.Equal(Pilot, On(account, s => s.Bags[ViewId.Equipped][ClientSession.SecondBadgeSlot].Name));
            }
        }
    }

    /// <summary>No task asks to wear a telescope, and what a task wants from the sea lies within a telescope a yard's ship can carry.</summary>
    [Fact]
    public void No_task_is_stuck_behind_a_telescope()
    {
        Assert.NotNull(_fixture.Server);
        ServerContext context = _fixture.Server!.Context;
        var gated = Enumerable.Range(4798, 9).Select(n => $"IDName{n:D8}").Append(Compass).ToHashSet();
        var quests = QuestBook.For(context.Settings).Quests;
        Assert.DoesNotContain(quests, q => gated.Contains(q.Item) || q.Requires.Any(i => gated.Contains(i.Name)) || q.GiveItems.Any(i => gated.Contains(i.Name)));
        Assert.Equal(new[] { 91802, 92202, 92408, 92602, 93002, 93202, 93302 },
            quests.Where(q => q.RewardItems.Any(i => gated.Contains(i.Name))).Select(q => q.Id).Order());
        // whatever telescope a grade needs, the ship the grade needs can carry it; grade 10 has the compasses beside Starry Night
        for (int grade = 2; grade <= 10; grade++)
        {
            string key = grade == 10 ? Compass : $"IDName{4796 + grade:D8}";
            Assert.True(ClientSession.TelescopeFits(key, DiscoveryBook.RequiredShipTier(grade), DiscoveryBook.RequiredManoeuvrability(grade)), "grade " + grade);
        }
    }
}
