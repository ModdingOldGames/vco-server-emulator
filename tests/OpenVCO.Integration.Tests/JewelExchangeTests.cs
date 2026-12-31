using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// rc10 owner request: what Rare Gold (DJ007069) is for. The 0.70 tooltip names the Seville Gold Exchange Staff and the
/// Mayan Jeweler at the Rain Forest Relic; the IGG jewelry guide gives the pieces and prices (data/game/jewel-exchange.json,
/// docs/research/rare-gold.md): Superior jewels of levels 63-93 for 10/20/40/80 Rare Gold, as many Pearls and 1-8 million
/// silver; levels 103-120 for 150/300/600 Rare Gold, 2/10/50 Black Pearls and 50/100/400 million.
/// </summary>
[Collection("server")]
public sealed class JewelExchangeTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const string RareGold = "DJ007069", Pearl = "CJ002333", BlackPearl = "CJ002334";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private ServerContext Context => fixture.Server!.Context;

    [Client070InstallFact]
    public void The_exchange_lists_the_guide_pieces_and_prices()
    {
        JewelExchangeCatalog catalog = Context.Data.JewelExchange;
        Assert.Equal(42, catalog.Offers.Count);
        Assert.Equal(14, catalog.Groups.Count);
        Assert.All(catalog.Offers, o => Assert.True(o.Needs.GetValueOrDefault(RareGold) > 0, o.Item));
        (int Level, int Gold, int Pearls, int Black, long Silver)[] prices =
            [(63, 10, 1, 0, 1_000_000), (73, 20, 2, 0, 2_000_000), (83, 40, 4, 0, 4_000_000), (93, 80, 8, 0, 8_000_000),
             (103, 150, 0, 2, 50_000_000), (113, 300, 0, 10, 100_000_000), (120, 600, 0, 50, 400_000_000)];
        foreach ((int level, int gold, int pearls, int black, long silver) in prices)
        {
            var tier = catalog.Offers.Where(o => o.Group.StartsWith($"Level {level} ", StringComparison.Ordinal)).ToList();
            Assert.Equal(6, tier.Count);
            Assert.All(tier, o =>
            {
                Assert.Equal(level <= 93 ? "gold-exchange-staff" : "mayan-jeweler", o.Npc);
                Assert.Equal(gold, o.Needs[RareGold]);
                Assert.Equal(pearls, o.Needs.GetValueOrDefault(Pearl));
                Assert.Equal(black, o.Needs.GetValueOrDefault(BlackPearl));
                Assert.Equal(silver, o.Silver);
                // every piece is a wearable jewel of its tier's level, with a picture and a goods row
                Assert.Equal(level, ItemCatalog.Number(o.Item, "NeedSkillLevel"));
                Assert.Contains(ItemCatalog.Text(o.Item, "WearProp"), new[] { "Ring", "Necklace", "Badge" });
                Assert.True(Context.Data.PhotoOf(o.Item) > 0, o.Item);
            });
        }
        // the top pieces are the 0.70 namelist's level 120 series (IGG guide: Grey Dragon, Dominate, Polar Region; Icecap,
        // Hidden Dragon, Snowy Mountain)
        string[] top = catalog.Offers.Where(o => o.Group.StartsWith("Level 120", StringComparison.Ordinal)).Select(o => Context.Data.NameOf(o.Item)).ToArray();
        foreach (string name in new[] { "Grey Dragon(Superior)", "Dominate(Superior)", "Polar Region(Superior)", "Icecap(Superior)", "Hidden Dragon(Superior)", "Snowy Mountain(Superior)" })
            Assert.Contains(name, top);
        // each tier is stronger than the one below it, in every slot and line
        foreach (var chain in catalog.Offers.GroupBy(o => (Line: o.Group.Contains("land") ? "land" : "sea", Slot: ItemCatalog.Text(o.Item, "WearProp"))))
        {
            var ladder = chain.OrderBy(o => ItemCatalog.Number(o.Item, "NeedSkillLevel")).Select(o => ItemCatalog.Number(o.Item, "AddDF")).ToList();
            Assert.Equal(7, ladder.Count);
            for (int i = 1; i < ladder.Count; i++) Assert.True(ladder[i] > ladder[i - 1], $"{chain.Key}: {string.Join(",", ladder)}");
        }
        Assert.Equal("Pearl", Context.Data.NameOf(Pearl));
        Assert.Equal("Black Pearl", Context.Data.NameOf(BlackPearl));
        Assert.All(catalog.Fishing, f => Assert.InRange(f.Permille, 1, 50));
    }

    [Client070InstallFact]
    public void The_exchange_NPCs_stand_where_the_070_client_and_the_guide_put_them()
    {
        JewelExchangeCatalog catalog = Context.Data.JewelExchange;
        NpcDefinition staff = Context.Data.Npcs[catalog.NpcByKey("gold-exchange-staff")!.Id];
        Assert.Equal("Gold Exchange Staff", staff.Name);
        Assert.Equal(1012002, staff.Scene); // Seville Port, map2/1012002.ini dhnpc1003 (-37.9, 30.8)
        Assert.InRange(MathF.Sqrt((staff.X + 37.9f) * (staff.X + 37.9f) + (staff.Z - 30.8f) * (staff.Z - 30.8f)), 0f, 6f);
        Assert.Equal(8, staff.Extra.Count(e => e.Option is >= JewelExchangeCatalog.FirstGroupOption and < JewelExchangeCatalog.FirstOfferOption));
        NpcDefinition jeweler = Context.Data.Npcs[catalog.NpcByKey("mayan-jeweler")!.Id];
        Assert.Equal("Mayan Jeweler", jeweler.Name);
        Assert.Equal(1602101, jeweler.Scene); // Rain Forest Relic, IGG [-122 / -126]
        Assert.InRange(MathF.Sqrt((jeweler.X + 122f) * (jeweler.X + 122f) + (jeweler.Z + 126f) * (jeweler.Z + 126f)), 0f, 6f);
        Assert.Equal(6, jeweler.Extra.Count(e => e.Option is >= JewelExchangeCatalog.FirstGroupOption and < JewelExchangeCatalog.FirstOfferOption));
        Assert.True(staff.Hidden.Length == 0 && jeweler.Hidden.Length == 0);
    }

    [Client070InstallFact]
    public async Task The_Gold_Exchange_Staff_takes_Rare_Gold_Pearls_and_silver_for_a_Dark_Ring()
    {
        JewelExchangeCatalog catalog = Context.Data.JewelExchange;
        NpcDefinition staff = Context.Data.Npcs[catalog.NpcByKey("gold-exchange-staff")!.Id];
        int offer = catalog.Offers.FindIndex(o => o.Item == "EspRes001007");
        int group = catalog.Groups.IndexOf((catalog.Offers[offer].Npc, catalog.Offers[offer].Group));
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itjewelx", Password = "secret" });
        await client.JoinAsync("Itjewelx");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        T OnServer<T>(Func<ClientSession, T> action)
        {
            lock (Context.World.Sync) return action(Context.World.FindPlayer("Itjewelx")!);
        }
        client.Say("/go " + staff.Scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == staff.Scene && client.World.Self.MoveCount > 0, Wait), "not in Seville Port");
        client.Say(FormattableString.Invariant($"/tp {staff.X + 1.5f} {staff.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));

        async Task<string> Option(int option)
        {
            NpcDialogueMessage? dialogue = null;
            void Opened(NpcDialogueMessage message) { if (message.ObjectId == staff.Id) dialogue = message; }
            client.DialogueOpened += Opened;
            try
            {
                client.ChooseOption(staff.Id, option);
                Assert.True(await client.PumpUntilAsync(() => dialogue != null, Wait), $"no answer to option {option}");
                return string.Join(" | ", dialogue!.Entries.Select(e => $"{e.Number}:{e.Text}"));
            }
            finally { client.DialogueOpened -= Opened; }
        }

        // not enough: 9 Rare Gold
        long paid = OnServer(s => { s.SetMoney(1_500_000); long before = s.AchievementSilver(); s.GiveItem(RareGold, 9); s.GiveItem(Pearl, 1); return before; });
        string list = await Option(JewelExchangeCatalog.FirstGroupOption + group);
        output.WriteLine(list);
        Assert.Contains("10 Rare Gold, 1 Pearl and 1,000,000 silver", list);
        Assert.Contains($"{JewelExchangeCatalog.FirstOfferOption + offer}:Dark Ring", list);
        string ask = await Option(JewelExchangeCatalog.FirstOfferOption + offer);
        Assert.Contains($"{JewelExchangeCatalog.FirstConfirmOption + offer}:Exchange", ask);
        string refused = await Option(JewelExchangeCatalog.FirstConfirmOption + offer);
        Assert.Contains("You have 9 Rare Gold", refused);
        Assert.Equal(0, OnServer(s => s.Owned("EspRes001007")));

        OnServer(s => { s.GiveItem(RareGold, 1); return 0; });
        string done = await Option(JewelExchangeCatalog.FirstConfirmOption + offer);
        output.WriteLine(done);
        Assert.Contains("Here is your Dark Ring", done);
        Assert.Equal(1, OnServer(s => s.Owned("EspRes001007")));
        Assert.Equal(0, OnServer(s => s.Owned(RareGold)));
        Assert.Equal(0, OnServer(s => s.Owned(Pearl)));
        Assert.Equal(500_000, OnServer(s => s.Money - (s.AchievementSilver() - paid)));

        // the Mayan Jeweler's offers belong to him: the staff will not sell a level 120 piece
        int mayan = catalog.Offers.FindIndex(o => o.Npc == "mayan-jeweler");
        string foreign = await OptionOrNone(client, staff.Id, JewelExchangeCatalog.FirstConfirmOption + mayan);
        Assert.DoesNotContain("Here is your", foreign);
    }

    private static async Task<string> OptionOrNone(GameClient client, int npc, int option)
    {
        NpcDialogueMessage? dialogue = null;
        void Opened(NpcDialogueMessage message) { if (message.ObjectId == npc) dialogue = message; }
        client.DialogueOpened += Opened;
        try
        {
            client.ChooseOption(npc, option);
            await client.PumpUntilAsync(() => dialogue != null, TimeSpan.FromSeconds(2));
            return dialogue == null ? "" : string.Join(" | ", dialogue.Entries.Select(e => e.Text));
        }
        finally { client.DialogueOpened -= Opened; }
    }

    [Client070InstallFact]
    public void The_Codex_tells_what_Rare_Gold_and_the_pearls_are_for()
    {
        CodexBook book = CodexBook.Wait(Context, TimeSpan.FromSeconds(60));
        string Text(CodexPage page) => string.Join("\n", page.Blocks.Select(b => b.Text + " " + b.Value));
        string gold = Text(book.Page("item", RareGold));
        Assert.Contains("Exchanged for jewels", gold);
        // by their names and titles (docs/npc-names.md): "<name>, Gold Exchange Clerk", "<name>, Jeweler"
        Assert.Contains("Gold Exchange Clerk", gold);
        Assert.Contains("Jeweler", gold);
        string ring = Text(book.Page("item", "EspRes001013"));
        Assert.Contains("Exchanged at", ring);
        Assert.Contains("600 x", ring);
        Assert.DoesNotContain(VoyageCentury.Core.Data.Codex.CodexBook.NoSource, ring);
        string pearl = Text(book.Page("item", BlackPearl));
        Assert.Contains("Fished", pearl);
    }
}
