using OpenVCO.Client;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// What a starter character can carry for the tasks of the profession chain: 745 "Warm Cloth" (10 Wool, 5 Fine Wool) and the
/// deposit of 755 "Finance Management" (a player's report, 2026-12-24).
/// </summary>
[Collection("server")]
public sealed class QuestLoadTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private const string Wool = "IDName00000248", FineWool = "IDName00000250";
    private const int WarmCloth = 745, Finance = 755;

    private World World => fixture.Server!.Context.World;
    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    private async Task<(GameClient Client, List<string> Said)> Join(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        var said = new List<string>();
        client.SystemMessageReceived += m => { output.WriteLine($"[{name}] {m.Text}"); lock (said) said.Add(m.Text); };
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return (client, said);
    }

    private T On<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Single(s => s.Name == client.Options.Account));
    }

    [Client070InstallFact]
    public async Task A_starter_finds_all_ten_wool_and_bought_wool_keeps_its_weight()
    {
        (GameClient client, List<string> said) = await Join("Itloadwool");
        using GameClient _ = client;
        On(client, s =>
        {
            s.StartQuest(Book.Find(WarmCloth)!);
            for (int n = 1; n <= 10; n++) Find(s, Wool);
            Assert.Equal(10, s.Owned(Wool));
            Assert.True(s.ShipLoad > s.ShipLoadMax, "the ten did not go past the hold: the test proves nothing");
            for (int n = 0; n < 5; n++) Find(s, FineWool);
            Assert.Equal(5, s.Owned(FineWool));
            // the eleventh is cargo like any other, and so is wool that is not found but given
            Assert.Equal(0, s.TaskGoodsMissing(Wool));
            Find(s, Wool);
            Assert.Equal(10, s.Owned(Wool));
            Assert.False(s.GiveItem(Wool, 1));
            Assert.Equal(30f, ItemCatalog.Weight(Wool));
            // dropped: no more room than any other captain has
            s.Character.Quests.RemoveAll(q => q.Id == WarmCloth);
            Assert.Equal(0, s.TaskGoodsMissing(Wool));
            s.TakeOwned(Wool, 1, "(test)");
            Assert.False(s.GiveItem(Wool, 1));
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => { lock (said) return said.Any(l => l.StartsWith("Your ship cannot carry 1 x Wool: its load is 330/300, 60 too much.", StringComparison.Ordinal)); }, Wait), "no reason given");
        lock (said) Assert.DoesNotContain(said, l => l.StartsWith("Your bag is full", StringComparison.Ordinal));
    }

    /// <summary>An accepted task is no free hold: 300 past the limit at most, and nothing for a Merchant's order.</summary>
    [Client070InstallFact]
    public async Task Task_goods_never_go_far_past_the_hold()
    {
        (GameClient client, List<string> _) = await Join("Itloadabuse");
        using GameClient __ = client;
        On(client, s =>
        {
            s.StartQuest(Book.Find(80302)!); // 60 Coffee of weight 20
            string asked = Book.Find(80302)!.Requires.Count > 0 ? Book.Find(80302)!.Requires[0].Name : Book.Find(80302)!.Item;
            for (int n = 0; n < 60; n++) Find(s, asked);
            Assert.InRange(s.ShipLoad, s.ShipLoadMax + 1, s.ShipLoadMax + ClientSession.TaskGoodsOverload);
            Assert.True(s.TaskGoodsMissing(asked) > 0);
            s.StartQuest(Book.Find(70304)!); // Merchant: 500 antlers of weight 50
            string cargo = Book.Find(70304)!.Requires.Count > 0 ? Book.Find(70304)!.Requires[0].Name : Book.Find(70304)!.Item;
            Assert.Equal(0, s.TaskGoodsMissing(cargo));
            return 0;
        });
    }

    /// <summary>Tasks that ask for one each of many goods, or for goods beside findings, go in parts and finish.</summary>
    [Client070InstallFact]
    public async Task Goods_too_heavy_for_one_trip_are_handed_in_by_parts()
    {
        foreach (int id in new[] { 31, 65102, 94403 }) await HandInByParts(id);
    }

    private async Task HandInByParts(int id)
    {
        (GameClient client, List<string> _) = await Join("Itloadpart" + id);
        using GameClient __ = client;
        QuestDefinition quest = Book.Find(id)!;
        On(client, s =>
        {
            s.StartQuest(quest);
            QuestProgress progress = s.Character.Quests.Single(q => q.Id == id);
            s.Character.AuthenticatedDiscoveries ??= [];
            foreach (int finding in quest.Findings) s.Character.AuthenticatedDiscoveries.Add(finding);
            int trips = 0;
            for (; trips < 20 && !s.QuestCompleted(id); trips++)
            {
                foreach (QuestItem item in quest.Requires)
                    while (s.Owned(item.Name) + (progress.Counts?.GetValueOrDefault(item.Name) ?? 0) < Math.Max(1, item.Amount) && s.GiveItem(item.Name, 1)) { }
                Assert.True(s.ShipLoad <= s.ShipLoadMax, "past the hold");
                if (trips == 0)
                    Assert.EndsWith("to its quest giver, also in parts.", quest.Requires.Select(i => s.HoldRefusal(i.Name, 1)).First(refusal => refusal != null));
                s.OnNpcTalked(quest.ReturnTo);
            }
            Assert.True(s.QuestCompleted(id), $"{id} is still open after {trips} trips");
            Assert.True(trips > 1, "one trip was enough: the test proves nothing");
            foreach (QuestItem item in quest.Requires) Assert.Equal(0, s.Owned(item.Name));
            return 0;
        });
    }

    /// <summary>One piece in the spoils window, taken with a click as after a kill.</summary>
    private static void Find(ClientSession s, string item)
    {
        s.OfferSpoils([(item, 1)], "(test)");
        s.OnSpoilsSelect(25, 0, 1);
    }

    /// <summary>
    /// No task may ask for more than its player can bring: the goods and provisions it asks for fit the hold of a ship of its
    /// level at once, or they are handed in trip by trip and no single piece is heavier than the hold.
    /// </summary>
    [Client070InstallFact]
    public async Task No_task_asks_for_more_than_its_player_can_carry()
    {
        (GameClient client, List<string> _) = await Join("Itloadall");
        using GameClient __ = client;
        ShipCatalogData yard = ShipCatalog.Load(fixture.Server!.Settings);
        On(client, s =>
        {
            var bad = new List<string>();
            foreach (QuestDefinition quest in Book.Quests)
            {
                var asked = quest.Requires.Select(i => (i.Name, Amount: Math.Max(1, i.Amount))).ToList();
                if (asked.Count == 0 && quest.Item.Length > 0 && quest.Kind == QuestKind.Bring) asked.Add((quest.Item, Math.Max(1, quest.Count)));
                asked.RemoveAll(i => ItemCatalog.Number(i.Name, "ItemType") != VoyageCentury.Core.Protocol.Packets.SeaPackets.ItemTypeGoods && i.Name != ClientSession.ProvisionItem);
                if (asked.Count == 0) continue;
                int level = Math.Max(1, quest.MinLevel);
                int tier = yard.Classes.Where(c => c.Voyage <= level).Max(c => c.Tier);
                // the smallest hold of that tier, less the provisions of the way (a starter's 300 weigh 30) [estimate for the larger ships]
                float room = yard.Classes.Where(c => c.Tier == tier).Min(c => c.Load) - Math.Min(100, 30 + 10 * tier);
                float all = asked.Sum(i => i.Amount * ItemCatalog.Weight(i.Name)), piece = asked.Max(i => ItemCatalog.Weight(i.Name));
                if (all <= room || (s.CarryingQuest(quest) || s.OversizeQuest(quest)) && piece <= room) continue;
                bad.Add($"{quest.Id} {quest.Name} (level {level}): {all} of {room}, {string.Join(", ", asked.Select(i => i.Amount + " x " + ItemCatalog.Weight(i.Name)))}");
            }
            Assert.True(bad.Count == 0, string.Join("\n", bad));
            return 0;
        });
    }

    /// <summary>Accounts written by the code of 0.1.0-rc11: one captain stands with 9 Wool and a full hold, one before the Jute.</summary>
    [Client070InstallFact]
    public async Task Characters_stuck_in_rc11_go_on()
    {
        string root = TestEnvironment.RepositoryRoot, folder = TestFolders.New("rc11");
        Directory.CreateDirectory(folder);
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.BindAddress = settings.PublicAddress = "127.0.0.1";
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.AccountsFile = Path.Combine(folder, "accounts.json");
        settings.GuildsFile = Path.Combine(folder, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(folder, "none.json");
        settings.Logging.File = Path.Combine(folder, "emulator.log");
        settings.Admin.AllAccountsAreAdmins = true;
        File.Copy(Path.Combine(root, "tests", "OpenVCO.Integration.Tests", "Saves", "rc11-stuck.json"), settings.AccountsFile);
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings);
        foreach (string name in new[] { "Rcstuckwool", "Rcstuckflax" })
        {
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = name, Password = "secret" });
            client.SystemMessageReceived += m => output.WriteLine($"[{name}] {m.Text}");
            await client.JoinAsync(name);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
            ClientSession Me() => server.Context.World.Sessions.Single(s => s.Name == name);
            if (name == "Rcstuckwool")
            {
                lock (server.Context.World.Sync)
                {
                    ClientSession s = Me();
                    Assert.Equal((9, 300), (s.Owned(Wool), s.ShipLoad));
                    Find(s, Wool);
                    Assert.Equal(10, s.Owned(Wool));
                    QuestProgress wool = s.Character.Quests.Single(q => q.Id == WarmCloth);
                    wool.Counts ??= [];
                    foreach (var target in Book.Find(WarmCloth)!.Targets) wool.Counts[target.Name] = target.Amount;
                    wool.Count = Book.Find(WarmCloth)!.Count;
                    s.OnNpcTalked(Book.Find(WarmCloth)!.ReturnTo);
                    Assert.True(s.QuestCompleted(WarmCloth), "745 was not handed in");
                }
                continue;
            }
            lock (server.Context.World.Sync) Assert.Contains(Me().Character.Quests, q => q.Id == 746);
            foreach (string crop in new[] { "IDName00000247", "IDName00000245" })
            {
                GatherSpot spot;
                lock (server.Context.World.Sync)
                {
                    WildPlants wild = WildPlants.Of(server.Context);
                    int model = OpenVCO.Bots.Knowledge.Crops070.ByCrop(crop)!.Model;
                    spot = wild.Current(Me().GatherSpots.First(p => p.Node.Scene == 1024999 && WildPlants.IsWildPlant(p) && p.Model == model && !wild.Gone(p.Id)));
                }
                client.Say(FormattableString.Invariant($"/tp {spot.X} {spot.Z}"));
                Assert.True(await client.PumpUntilAsync(() => client.World.Find(spot.Id) != null, Wait), "the plant is not shown");
                await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
                client.Interact(spot.Id);
                Assert.True(await client.PumpUntilAsync(() => { lock (server.Context.World.Sync) return Me().Owned(crop) == 1; }, Wait), crop + " was not picked");
            }
        }
    }

    [Client070InstallFact]
    public Task One_silver_in_the_bank_finishes_the_deposit_task() => Deposit(0);

    [Client070InstallFact]
    public Task Money_already_in_the_bank_finishes_the_deposit_task() => Deposit(500);

    private async Task Deposit(int before)
    {
        (GameClient client, List<string> _) = await Join("Itloadbank" + before);
        using GameClient __ = client;
        On(client, s =>
        {
            s.Character.Bank = before;
            s.StartQuest(Book.Find(Finance)!);
            s.OnNpcTalked(Book.Find(Finance)!.ReturnTo);
            // money already kept there is what the task asks for ("deposit at least 1 Silver Coin")
            Assert.Equal(before > 0, s.QuestCompleted(Finance));
            if (before > 0) return 0;
            s.Deposit(1);
            Assert.Equal(1, s.Character.Bank);
            s.OnNpcTalked(Book.Find(Finance)!.ReturnTo);
            Assert.True(s.QuestCompleted(Finance), "one silver in the bank did not finish the task");
            return 0;
        });
    }
}
