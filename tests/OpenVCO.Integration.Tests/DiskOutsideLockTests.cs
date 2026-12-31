using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// ground-items.json and market.json outside the world lock (server speed, 2026-12-30): their texts are made under the lock
/// together with the characters', the disk is written after it, both in one save list. Nothing is written while the lock is
/// held, a crash finds every article exactly once (on the ground or in a bag), and a normal stop still writes everything.
/// </summary>
[Collection("server")]
public sealed class DiskOutsideLockTests
{
    private const string Plain = "OVR301";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(12);
    private static readonly EmbeddedServerOptions Quiet = new() { ConfigureLogging = false };

    private static EmulatorSettings Settings(string work)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.BindAddress = settings.PublicAddress = "127.0.0.1";
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.Bots.AutoProvision = true;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        return settings;
    }

    private static string NewFolder(string kind)
    {
        string work = TestFolders.New(kind);
        Directory.CreateDirectory(work);
        return work;
    }

    /// <summary>What a crash at this moment leaves: the save files as they lie on the disk now.</summary>
    private static string CrashImage(string work)
    {
        string image = NewFolder("ground-crash-image");
        foreach (string file in Directory.GetFiles(work).Where(f => !f.EndsWith(".log", StringComparison.OrdinalIgnoreCase)))
            File.Copy(file, Path.Combine(image, Path.GetFileName(file)), overwrite: true);
        return image;
    }

    private static async Task<bool> UntilAsync(Func<bool> condition)
    {
        for (int i = 0; i < 600; i++)
        {
            if (condition()) return true;
            await Task.Delay(20);
        }
        return condition();
    }

    private static string Text(string path) => File.Exists(path) ? File.ReadAllText(path) : "";

    private static int InBag(CharacterRecord? record) => record?.Items.Values.Where(i => i.Name == Plain).Sum(i => i.Amount) ?? 0;

    [ClientInstallFact]
    public async Task A_crash_at_any_moment_finds_each_article_once_and_the_world_lock_writes_no_ground()
    {
        string work = NewFolder("ground-crash");
        string groundFile = Path.Combine(work, "ground-items.json");
        var images = new List<(string Folder, int Bag, int Ground)>();
        int scene;
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Settings(work), default, Quiet))
        {
            ServerContext context = server.Context;
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "groundivy", Password = "secret", DrawsItemModels = true });
            await client.JoinAsync("groundivy");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait));
            ClientSession s;
            long bagged;
            lock (context.World.Sync)
            {
                s = context.World.Sessions.Single(x => x.Name == "groundivy");
                s.Items.Clear();
                s.Items[1] = new ItemStack { Name = Plain, Amount = 9 };
                context.Accounts.Save();
                bagged = context.Accounts.Captures;
            }
            Assert.True(await UntilAsync(() => context.Accounts.Writes > bagged), "the bag of nine was not saved");

            long dropped;
            string number;
            lock (context.World.Sync)
            {
                Assert.True(s.DropItem(ViewId.BagItems, 1, 7, Plain));
                scene = s.Scene;
                number = GroundDirectory.Of(context).InScene(scene).Single().Number.ToString();
                dropped = context.Accounts.Captures;
                // a write of its own would have happened inside DropItem; nothing can write it while the lock is held
                Thread.Sleep(300);
                Assert.DoesNotContain(number, Text(groundFile));
                // a crash now: the article is still in the bag
                images.Add((CrashImage(work), 9, 0));
            }
            Assert.True(await UntilAsync(() => context.Accounts.Writes > dropped), "the drop was not written");
            Assert.Contains(number, Text(groundFile));
            images.Add((CrashImage(work), 2, 7));

            long taken;
            lock (context.World.Sync)
            {
                GroundItem item = GroundDirectory.Of(context).InScene(scene).Single();
                Assert.True(s.OnGroundItemClicked(item.Id));
                s.TickGroundPick();
                Assert.Equal(9, s.Items.Values.Where(i => i.Name == Plain).Sum(i => i.Amount));
                taken = context.Accounts.Captures;
            }
            Assert.True(await UntilAsync(() => context.Accounts.Writes > taken), "the pick-up was not written");
            images.Add((CrashImage(work), 9, 0));
        }
        foreach ((string folder, int bag, int ground) in images)
            await using (EmbeddedServer again = await EmbeddedServer.StartAsync(Settings(folder), default, Quiet))
                lock (again.Context.World.Sync)
                {
                    int lying = GroundDirectory.Of(again.Context).InScene(scene).Where(i => i.Stack.Name == Plain).Sum(i => i.Stack.Amount);
                    Assert.Equal((bag, ground), (InBag(again.Context.Accounts.FindCharacter("groundivy")), lying));
                }
    }

    [ClientInstallFact]
    public async Task The_market_is_written_outside_the_world_lock_and_a_normal_stop_writes_the_last_trade()
    {
        string work = NewFolder("market-off-lock");
        string marketFile = Path.Combine(work, "market.json");
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Settings(work), default, Quiet))
        {
            ServerContext context = server.Context;
            long saved;
            lock (context.World.Sync)
            {
                MarketLedger ledger = MarketLedger.Of(context);
                ledger.Record(MarketLedger.Auction, "IDName00000342", 1, 4321, 0, "Offlocka", "Offlockb");
                ledger.Save();
                saved = context.Accounts.Captures;
                Thread.Sleep(300);
                Assert.DoesNotContain("Offlocka", Text(marketFile));
            }
            Assert.True(await UntilAsync(() => context.Accounts.Writes > saved), "the market was not written");
            Assert.Contains("Offlocka", Text(marketFile));
            // recorded, not saved: the stop writes it
            lock (context.World.Sync) MarketLedger.Of(context).Record(MarketLedger.Auction, "IDName00000342", 1, 1234, 0, "Offlockc", "Offlockb");
        }
        await using (EmbeddedServer again = await EmbeddedServer.StartAsync(Settings(work), default, Quiet))
            lock (again.Context.World.Sync)
            {
                var sellers = MarketLedger.Of(again.Context).Trades.Select(t => t.Seller).ToList();
                Assert.Contains("Offlocka", sellers);
                Assert.Contains("Offlockc", sellers);
            }
    }

    [ClientInstallFact]
    public async Task A_normal_stop_writes_the_ground_as_it_is_at_the_end()
    {
        string work = NewFolder("ground-stop");
        int scene;
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Settings(work), default, Quiet))
        {
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "groundjay", Password = "secret", DrawsItemModels = true });
            await client.JoinAsync("groundjay");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait));
            lock (server.Context.World.Sync)
            {
                ClientSession s = server.Context.World.Sessions.Single(x => x.Name == "groundjay");
                s.Items.Clear();
                s.Items[1] = new ItemStack { Name = Plain, Amount = 5 };
                Assert.True(s.DropItem(ViewId.BagItems, 1, 2, Plain));
                Assert.True(s.DropItem(ViewId.BagItems, 1, 1, Plain));
                scene = s.Scene;
            }
            // stopped at once, before the scheduled write had its turn
        }
        await using (EmbeddedServer again = await EmbeddedServer.StartAsync(Settings(work), default, Quiet))
            lock (again.Context.World.Sync)
            {
                Assert.Equal([1, 2], GroundDirectory.Of(again.Context).InScene(scene).Select(i => i.Stack.Amount).Order());
                Assert.Equal(2, InBag(again.Context.Accounts.FindCharacter("groundjay")));
            }
    }
    /// <summary>The world the 0.3.2 server left (Saves/v032-world), which wrote ground and market on their own: an article put down
    /// and a trade made in the first start are there in the second, taken up again in it, and the third finds the bag as it was.</summary>
    [Client070InstallFact]
    public async Task A_0_3_2_world_keeps_ground_and_market_through_three_starts()
    {
        string from = Path.Combine(TestEnvironment.RepositoryRoot, "tests", "OpenVCO.Integration.Tests", "Saves", "v032-world"), work = NewFolder("v032-off-lock");
        foreach (string file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(work, Path.GetFileName(file)));
        EmulatorSettings Old()
        {
            EmulatorSettings settings = Settings(work);
            settings.Population.Enabled = settings.SeaCombat.Encounters = false;
            settings.PlayerBots.Count = 0;
            return settings;
        }
        async Task<GameClient> Join(EmbeddedServer server)
        {
            var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "oldveteran", Password = "secret" });
            await client.ConnectAsync();
            Assert.Equal(1, (await client.LoginAsync()).Count);
            await client.EnterWorldAsync(0);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, TimeSpan.FromSeconds(15)), "Oldveteran is not in the world");
            return client;
        }
        static int Pieces(ClientSession s, string name) => s.Items.Values.Where(i => i.Name == name).Sum(i => i.Amount);
        string article = "";
        int had = 0, scene = 0;
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Old(), default, Quiet))
        {
            using GameClient veteran = await Join(server);
            lock (server.Context.World.Sync)
            {
                ClientSession v = server.Context.World.FindPlayer("Oldveteran")!;
                foreach ((int slot, ItemStack item) in v.Items.OrderBy(i => i.Key).ToList())
                {
                    if (item.Pet != null) continue;
                    (string name, int before) = (item.Name, Pieces(v, item.Name));
                    if (!v.DropItem(ViewId.BagItems, slot, 1, name)) continue;
                    (article, had) = (name, before);
                    break;
                }
                Assert.NotEqual("", article);
                scene = v.Scene;
                MarketLedger.Of(server.Context).Record(MarketLedger.Auction, "IDName00000342", 1, 4321, 0, "Oldveteran", "Oldmate");
            }
        }
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Old(), default, Quiet))
        {
            using GameClient veteran = await Join(server);
            lock (server.Context.World.Sync)
            {
                ClientSession v = server.Context.World.FindPlayer("Oldveteran")!;
                Assert.Equal(had - 1, Pieces(v, article));
                Assert.Contains(MarketLedger.Of(server.Context).Trades, t => t.Seller == "Oldveteran" && t.Unit == 4321);
                GroundItem item = GroundDirectory.Of(server.Context).InScene(scene).Single(i => i.Dropper == "Oldveteran");
                Assert.Equal((article, 1), (item.Stack.Name, item.Stack.Amount));
                Assert.True(v.OnGroundItemClicked(item.Id));
                v.TickGroundPick();
                Assert.Equal(had, Pieces(v, article));
            }
        }
        await using (EmbeddedServer server = await EmbeddedServer.StartAsync(Old(), default, Quiet))
            lock (server.Context.World.Sync)
            {
                Assert.Empty(GroundDirectory.Of(server.Context).InScene(scene));
                Assert.Equal(had, server.Context.Accounts.FindCharacter("Oldveteran")!.Items.Values.Where(i => i.Name == article).Sum(i => i.Amount));
                Assert.Single(MarketLedger.Of(server.Context).Trades, t => t.Seller == "Oldveteran" && t.Unit == 4321);
            }
    }
}
