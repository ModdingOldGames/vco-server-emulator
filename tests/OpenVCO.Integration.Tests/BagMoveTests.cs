using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Moving articles within a page (ClientSession.BagMoves): move, swap, pile, every refusal, and that nothing is ever
/// lost or doubled on the server or in what the client shows.</summary>
[Collection("server")]
public sealed class BagMoveTests(ServerFixture fixture)
{
    private const string Plain = "OVR301", Other = "OVR302", Third = "OVR303", Sword = "IDName00000342";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly int[] Pages = [ViewId.BagEquip, ViewId.BagArticle, ViewId.BagItems, ViewId.ShipEquip, ViewId.ShipArticle];

    private ServerContext Context => fixture.Server!.Context;

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.Sessions.First(s => s.Name == name));
    }

    private async Task<(GameClient Client, List<string> Notices, List<string> Scripts)> JoinAsync(string account, bool openVco = true)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = openVco });
        var notices = new List<string>();
        var scripts = new List<string>();
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return (client, notices, scripts);
    }

    private static Dictionary<int, ItemStack> Slots(ClientSession s, int view)
    {
        if (view == ViewId.BagItems) return s.Items;
        s.Bags.TryAdd(view, []);
        return s.Bags[view];
    }

    /// <summary>Puts articles straight into a page (the client is told, as the page is shown again).</summary>
    private static void Put(ClientSession s, int view, int slot, string name, int amount = 1, Action<ItemStack>? more = null)
    {
        var item = new ItemStack { Name = name, Amount = amount };
        more?.Invoke(item);
        Slots(s, view)[slot] = item;
    }

    private static string Content(ClientSession s, int view)
        => string.Join("|", Slots(s, view).OrderBy(p => p.Key).Select(p => $"{p.Key}:{p.Value.Name}x{p.Value.Amount}"));

    private static string Shown(GameClient client, int view)
        => string.Join("|", client.World.View(view)!.Items.OrderBy(p => p.Key).Select(p => $"{p.Key}:{p.Value["Name"]}x{p.Value["Amount"]}"));

    private async Task Same(string account, GameClient client, int view)
    {
        string server = "";
        bool same = await client.PumpUntilAsync(() => (server = On(account, s => Content(s, view))) == Shown(client, view), Wait);
        Assert.True(same, $"view {view}\nserver {server}\nclient {Shown(client, view)}");
    }

    [ClientInstallFact]
    public async Task An_article_moves_swaps_and_piles_up_by_command()
    {
        const string account = "movebasic";
        var (client, _, scripts) = await JoinAsync(account);
        using (client)
        {
            await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(l => l.StartsWith("SlotUnlocks ", StringComparison.Ordinal)); }, Wait);
            lock (scripts) Assert.EndsWith(" moves", scripts.Last(l => l.StartsWith("SlotUnlocks ", StringComparison.Ordinal)));
            On(account, s => { s.Items.Clear(); Assert.True(s.GiveItem(Plain, 5)); Assert.True(s.GiveItem(Other, 2)); return 0; });
            int plain = On(account, s => s.Items.First(p => p.Value.Name == Plain).Key), other = On(account, s => s.Items.First(p => p.Value.Name == Other).Key);

            client.Command($"MoveBagItem 3 {plain} 11 {Plain}");
            client.Command($"MoveBagItem 3 11 {other} {Plain}");
            Assert.True(await client.PumpUntilAsync(() => On(account, s => Content(s, 3)) == $"{other}:{Plain}x5|11:{Other}x2", Wait), On(account, s => Content(s, 3)));
            // an article the client still shows and the bag no longer holds: the refused move takes its picture away
            On(account, s => { Put(s, 3, 5, Third); s.Send(ViewPackets.AddItem(3, 5, ClientSession.ItemProperties(s.Items[5], 5)), "test"); s.Items.Remove(5); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.View(3)!.Items.ContainsKey(5), Wait), "no ghost");
            client.Command($"MoveBagItem 3 5 6 {Third}");
            Assert.True(await client.PumpUntilAsync(() => !client.World.View(3)!.Items.ContainsKey(5), Wait), "the ghost stays");
            // a request that comes too late: the slot holds another article by now
            client.Command($"MoveBagItem 3 11 4 {Plain}");
            client.Command($"MoveBagItem 3 {other} 18 {Plain}");
            Assert.True(await client.PumpUntilAsync(() => On(account, s => Content(s, 3)) == $"11:{Other}x2|18:{Plain}x5", Wait), On(account, s => Content(s, 3)));

            On(account, s => { Put(s, 3, 2, Plain, 7); return 0; });
            client.Command($"MoveBagItem 3 18 2 {Plain}");
            Assert.True(await client.PumpUntilAsync(() => On(account, s => Content(s, 3)) == $"2:{Plain}x12|11:{Other}x2", Wait), On(account, s => Content(s, 3)));
        }
    }

    [ClientInstallFact]
    public async Task Foreign_locked_and_wrong_slots_are_refused()
    {
        const string account = "moverefuse";
        var (client, _, _) = await JoinAsync(account);
        using (client)
        {
            On(account, s =>
            {
                s.Items.Clear();
                Put(s, 3, 1, Plain, 3);
                string before = Content(s, 3);
                string worn = string.Join("|", s.Bags.GetValueOrDefault(ViewId.Equipped)?.Select(p => p.Key + p.Value.Name) ?? []);
                foreach (int to in new[] { 0, -1, 1, 19, 36, 37, int.MaxValue, int.MinValue }) Assert.False(s.MoveBagItem(3, 1, to, Plain), $"to {to}");
                foreach (int from in new[] { 0, -5, 2, 40 }) Assert.False(s.MoveBagItem(3, from, 5, Plain), $"from {from}");
                foreach (int view in new[] { 0, 4, 5, 8, 9, 10, 14, 26, 40, -3, 999 }) Assert.False(s.MoveBagItem(view, 1, 2, Plain), $"view {view}");
                Assert.False(s.MoveBagItem(3, 1, 2, Other));
                Assert.Equal(before, Content(s, 3));
                Assert.Equal(worn, string.Join("|", s.Bags.GetValueOrDefault(ViewId.Equipped)?.Select(p => p.Key + p.Value.Name) ?? []));
                // the grown bag takes the new slots
                s.SetVocationLevel(30);
                Assert.True(s.MoveBagItem(3, 1, 20, Plain));
                Assert.False(s.MoveBagItem(3, 20, 21, Plain));

                // a full bag of 36
                s.SetVocationLevel(120);
                foreach (string bag in new[] { Plain, Other, Third }) s.Character.SlotItemsUsed.Add(bag);
                s.Character.BagQuests[1] = 4;
                Assert.Equal(36, s.BagCapacity);
                for (int slot = 1; slot <= 36; slot++) Put(s, 3, slot, Third, slot, i => i.Wear = slot);
                Assert.False(s.MoveBagItem(3, 1, 37, Third));
                Assert.True(s.MoveBagItem(3, 1, 36, Third));
                Assert.Equal((36, 1, 36), (s.Items[1].Amount, s.Items[36].Amount, s.Items.Count));
                return 0;
            });
        }
    }

    [ClientInstallFact]
    public async Task Gear_wear_bonus_and_whistles_keep_what_is_theirs_and_never_pile()
    {
        const string account = "movegear";
        var (client, _, _) = await JoinAsync(account);
        using (client)
        {
            On(account, s =>
            {
                Slots(s, 1).Clear();
                Put(s, 1, 1, Sword, 1, i => i.Wear = 7);
                Put(s, 1, 2, Sword, 1, i => i.Bonus = new Dictionary<string, int> { ["AddAT"] = 3 });
                ItemStack a = Slots(s, 1)[1], b = Slots(s, 1)[2];
                Assert.True(s.MoveBagItem(1, 1, 2, Sword));
                Assert.Same(a, Slots(s, 1)[2]);
                Assert.Same(b, Slots(s, 1)[1]);
                Assert.Equal(7, a.Wear);
                Assert.Equal(3, b.Bonus!["AddAT"]);

                Put(s, 1, 5, Sword);
                Put(s, 1, 6, Sword);
                ItemStack fifth = Slots(s, 1)[5];
                Assert.True(s.MoveBagItem(1, 5, 6, Sword));
                Assert.Same(fifth, Slots(s, 1)[6]);
                Assert.Equal((1, 1), (Slots(s, 1)[5].Amount, Slots(s, 1)[6].Amount));

                s.Items.Clear();
                Put(s, 3, 1, Plain, 1, i => i.Pet = new PetRecord());
                Put(s, 3, 2, Plain, 4);
                ItemStack whistle = s.Items[1];
                Assert.True(s.MoveBagItem(3, 1, 2, Plain));
                Assert.Same(whistle, s.Items[2]);
                Assert.Equal(4, s.Items[1].Amount);
                // a full stack takes what fits, the rest stays
                s.Items.Clear();
                Put(s, 3, 1, Plain, 10);
                Put(s, 3, 2, Plain, int.MaxValue - 4);
                Assert.True(s.MoveBagItem(3, 1, 2, Plain));
                Assert.Equal((6, int.MaxValue), (s.Items[1].Amount, s.Items[2].Amount));
                Assert.False(s.MoveBagItem(3, 1, 2, Plain));
                s.Items.Clear();
                return 0;
            });
        }
    }

    [ClientInstallFact]
    public async Task What_is_offered_stays_where_it_is_and_the_hand_locks_nothing()
    {
        const string account = "movepromise", partner = "movepartner";
        var (client, notices, _) = await JoinAsync(account);
        var (second, _, _) = await JoinAsync(partner);
        using (client)
        using (second)
        {
            On(account, s =>
            {
                ClientSession other = Context.World.Sessions.First(o => o.Name == partner);
                s.Items.Clear();
                Put(s, 3, 1, Plain, 5);
                Put(s, 3, 2, Other, 5);
                Put(s, 3, 3, Third, 5);

                s.RequestTrade(other);
                other.RequestTrade(s);
                Assert.True(s.Trading, "no trade");
                s.OfferTradeItem(3, 1, 2);
                Assert.False(s.MoveBagItem(3, 1, 9, Plain));
                Assert.False(s.MoveBagItem(3, 2, 1, Other));
                Assert.True(s.MoveBagItem(3, 2, 9, Other));
                s.SetTradeReady(true);
                other.SetTradeReady(true);
                s.ConfirmTrade();
                other.ConfirmTrade();
                Assert.Equal(3, s.Items[1].Amount);
                Assert.Equal(2, other.Items.Values.Where(i => i.Name == Plain).Sum(i => i.Amount));
                Assert.True(s.MoveBagItem(3, 1, 10, Plain));

                Assert.True(s.Consign(3, 3));
                Assert.Equal(Third, s.ConsignedItem);
                // the auction window is closed: the sale slot lets go
                Assert.True(s.MoveBagItem(3, 3, 12, Third));
                Assert.Null(s.ConsignedItem);
                return 0;
            });
            client.Command("Select 3 0 12");
            Assert.True(await client.PumpUntilAsync(() => On(account, s => s.Hand != null), Wait), "nothing in the hand");
            // the hand of the 0.70 protocol, which our client never shows, does not lock the article (UI-06)
            On(account, s =>
            {
                Assert.True(s.MoveBagItem(3, 12, 13, Third));
                Assert.Null(s.Hand);
                Assert.True(s.MoveBagItem(3, 10, 12, Plain));
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => { lock (notices) return notices.Any(n => n.Contains("offered in your trade")); }, Wait),
                string.Join(" | ", notices));
        }
    }

    [ClientInstallFact]
    public async Task A_stall_entry_keeps_its_article()
    {
        const string account = "movestall";
        var (client, _, _) = await JoinAsync(account);
        using (client)
        {
            On(account, s => { s.Items.Clear(); Put(s, 3, 1, Plain, 5); Put(s, 3, 2, Other, 5); return 0; });
            client.Command("StallSell 3 1 2 100");
            Assert.True(await client.PumpUntilAsync(() => (client.World.View(14)?.Items.Count ?? 0) == 1, Wait), "not on the stall");
            On(account, s =>
            {
                // listed, the stall not open: the list goes with the article (UI-06)
                Assert.True(s.MoveBagItem(3, 1, 9, Plain));
                Assert.True(s.MoveBagItem(3, 2, 9, Other));
                Assert.Equal($"2:{Plain}x5|9:{Other}x5", Content(s, 3));
                s.StartStall(0, "");
                Assert.True(s.StallOpen);
                Assert.False(s.MoveBagItem(3, 2, 10, Plain));
                Assert.False(s.MoveBagItem(3, 9, 2, Other));
                Assert.True(s.MoveBagItem(3, 9, 11, Other));
                s.StopStall();
                Assert.True(s.MoveBagItem(3, 2, 10, Plain));
                // onto a stack of its kind: one entry, on the stack that is left
                Put(s, 3, 4, Plain, 3);
                Assert.True(s.MoveBagItem(3, 10, 4, Plain));
                s.StartStall(0, "");
                Assert.False(s.MoveBagItem(3, 4, 5, Plain));
                s.StopStall();
                return 0;
            });
            client.Command("CancelStallItem 1");
            Assert.True(await client.PumpUntilAsync(() => (client.World.View(14)?.Items.Count ?? 0) == 0, Wait), "still on the stall");
            Assert.Equal($"4:{Plain}x8|11:{Other}x5", On(account, s => Content(s, 3)));
        }
    }

    [ClientInstallFact]
    public async Task The_order_survives_logout_and_death_and_the_original_client()
    {
        const string account = "moveorder";
        string wanted;
        var (client, _, _) = await JoinAsync(account, openVco: false);
        using (client)
        {
            wanted = On(account, s =>
            {
                s.Items.Clear();
                Slots(s, 1).Clear();
                for (int i = 1; i <= 18; i++) Put(s, 3, i, i % 3 == 0 ? Third : i % 2 == 0 ? Plain : Other, i, x => x.Wear = i);
                Put(s, 1, 4, Sword);
                foreach ((int from, int to) in new[] { (1, 18), (7, 3), (18, 9), (2, 1) }) Assert.True(s.MoveBagItem(3, from, to, s.Items[from].Name));
                Assert.True(s.MoveBagItem(1, 4, 17, Sword));
                string ordered = Content(s, 3) + "/" + Content(s, 1);
                typeof(ClientSession).GetMethod("FallInPlace", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(s, ["a wolf", false]);
                Assert.Equal(ordered, Content(s, 3) + "/" + Content(s, 1));
                return ordered;
            });
        }
        for (int round = 0; round < 2; round++)
        {
            Assert.True(await Until(() => { lock (Context.World.Sync) return Context.World.Sessions.All(s => s.Name != account); }), "still online");
            var (again, _, _) = await JoinAsync(account, openVco: round == 0);
            using (again)
            {
                Assert.Equal(wanted, On(account, s => Content(s, 3) + "/" + Content(s, 1)));
                await Same(account, again, 3);
                await Same(account, again, 1);
            }
        }
    }

    private static async Task<bool> Until(Func<bool> condition)
    {
        for (int i = 0; i < 100; i++)
        {
            if (condition()) return true;
            await Task.Delay(100);
        }
        return condition();
    }

    [ClientInstallFact]
    public async Task Thousands_of_moves_lose_and_double_nothing()
    {
        const string account = "moverandom";
        var random = new Random(20261224);
        string[] names = [Plain, Other, Third, Sword];
        var (first, _, _) = await JoinAsync(account);
        using (first)
        {
            On(account, s =>
            {
                foreach (int view in Pages)
                {
                    Slots(s, view).Clear();
                    for (int slot = 1; slot <= 18; slot++)
                        if (view == ViewId.BagItems || random.Next(3) > 0)
                            Put(s, view, slot, names[random.Next(names.Length)], random.Next(1, 50), i => { if (i.Name == Sword) i.Amount = 1; if (random.Next(4) == 0) i.Wear = random.Next(1, 9); });
                }
                return 0;
            });
        }
        // a new login, so that the client has been told the whole content
        Assert.True(await Until(() => { lock (Context.World.Sync) return Context.World.Sessions.All(s => s.Name != account); }), "still online");
        var (client, _, _) = await JoinAsync(account);
        using (client)
        {
            Dictionary<string, long> before = On(account, Count);
            Assert.True(before.Count > 20, $"only {before.Count} kinds");
            int moved = 0;
            for (int round = 0; round < 20; round++)
            {
                moved += On(account, s =>
                {
                    int done = 0;
                    for (int i = 0; i < 500; i++)
                    {
                        int view = Pages[random.Next(Pages.Length)], from = random.Next(-1, 21), to = random.Next(-1, 21);
                        string name = random.Next(10) == 0 ? names[random.Next(names.Length)] : Slots(s, view).GetValueOrDefault(from)?.Name ?? Plain;
                        if (s.MoveBagItem(view, from, to, name)) done++;
                        Assert.All(Slots(s, view), p => Assert.True(p.Key >= 1 && p.Key <= (view == ViewId.ShipEquip ? ViewId.ShipEquipSlots : 18) && p.Value.Amount > 0, $"{view} {p.Key} {p.Value.Amount}"));
                    }
                    Assert.Equal(before, Count(s));
                    return done;
                });
            }
            Assert.True(moved > 2000, $"only {moved} moved");
            foreach (int view in Pages.Where(v => client.World.View(v) != null)) await Same(account, client, view);
        }

        static Dictionary<string, long> Count(ClientSession s)
            => Pages.SelectMany(view => Slots(s, view).Values.Select(i => (Key: $"{view} {i.Name} {i.Wear}", i.Amount))).GroupBy(p => p.Key).OrderBy(g => g.Key)
                .ToDictionary(g => g.Key, g => g.Sum(p => (long)p.Amount));
    }
}
