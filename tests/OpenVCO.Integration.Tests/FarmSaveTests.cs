using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sown crops outlive the server (FarmDirectory.Save.cs; players' report 2026-12-24, FARM-01: "after relaunching crops
/// disappear"): they ripen while the server is off and then wait for their owner:
/// protection and withering run only while he is in the game (owner's decision 2026-12-26).
/// </summary>
[Collection("server")]
public sealed class FarmSaveTests
{
    private const string Owner = "Itcropsaver", Linen = "IDName00004413";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private static Task<EmbeddedServer> Start(string work)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.Population.Enabled = false;
        settings.SeaCombat.Encounters = false;
        settings.Admin.AllAccountsAreAdmins = true;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        return EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static ResourceNode Field(EmbeddedServer server)
        => GameplayData.For(server.Settings).Nodes.First(n => n.Scene == 1024999 && n.Skill == ClientSession.PlantingSkill);

    private static PlantedCrop Sow(EmbeddedServer server, float dx, int grownSeconds, string owner = Owner, bool saved = true)
    {
        ResourceNode field = Field(server);
        PlantedCrop crop = FarmDirectory.Of(server.Context).Sow(Crops070.BySeed(Linen)!, field, field.Scene, field.X + dx, 0, field.Z, owner, saved)!;
        crop.SownAt -= grownSeconds * 1000L;
        return crop;
    }

    private static string Work()
    {
        string work = TestFolders.New("crops");
        Directory.CreateDirectory(work);
        return work;
    }

    /// <summary>Moves the file's time back, as if the server had been off for so long.</summary>
    private static void Away(string work, int seconds)
    {
        string path = Path.Combine(work, "crops.json");
        CropStore store = JsonSerializer.Deserialize<CropStore>(File.ReadAllText(path), EmulatorSettings.Json)!;
        store.SavedAt -= seconds;
        File.WriteAllText(path, JsonSerializer.Serialize(store, EmulatorSettings.Json));
    }

    private static async Task<GameClient> Join(EmbeddedServer server, string name, List<string> heard)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = name.ToLowerInvariant(), Password = "secret" });
        client.SystemMessageReceived += m => { lock (heard) heard.Add(m.Text); };
        await client.JoinAsync(name);
        return client;
    }

    /// <summary>Off for a night: the young crop is ripe and has its whole 35 minutes, one that was withering has as long left as
    /// before, also from a file of 0.2.0 with a crop it lost and has not told of yet.</summary>
    [ClientInstallFact]
    public async Task Crops_ripen_while_the_server_is_off_and_wait_for_their_owner()
    {
        string work = Work(), path = Path.Combine(work, "crops.json");
        int whole = FarmDirectory.GrowSeconds + FarmDirectory.ProtectSeconds + FarmDirectory.WitherSeconds;
        await using (EmbeddedServer server = await Start(work))
        {
            Sow(server, 0, grownSeconds: 60);
            Sow(server, 3, grownSeconds: whole - 300);
            Sow(server, 9, grownSeconds: 60, owner: "Itcropbot", saved: false);
        }
        Away(work, 10 * 3600);
        CropStore store = JsonSerializer.Deserialize<CropStore>(File.ReadAllText(path), EmulatorSettings.Json)!;
        store.Withered[Owner] = new() { [Crops070.BySeed(Linen)!.Crop] = 1 };
        File.WriteAllText(path, JsonSerializer.Serialize(store, EmulatorSettings.Json));
        await using (EmbeddedServer server = await Start(work))
        {
            FarmDirectory farm = FarmDirectory.Of(server.Context);
            List<PlantedCrop> crops = farm.OwnedBy(Owner).OrderBy(c => c.X).ToList();
            Assert.Equal(2, crops.Count);
            Assert.Empty(farm.OwnedBy("Itcropbot"));
            ResourceNode field = Field(server);
            Assert.All(crops, c => Assert.Equal((field.Id, field.Scene, field.Z, Linen), (c.Field.Id, c.Scene, c.Z, c.Kind.Seed)));
            await Task.Delay(3000); // the server runs, the owner is still away
            Assert.True(FarmDirectory.Ripe(crops[0], FarmDirectory.Now));
            Assert.InRange(FarmDirectory.ProtectionLeft(crops[0], FarmDirectory.Now), FarmDirectory.ProtectSeconds - 2, FarmDirectory.ProtectSeconds);
            Assert.InRange((FarmDirectory.Now - crops[1].SownAt) / 1000, whole - 302, whole - 298);
            Assert.All(crops, c => Assert.True(farm.WaitsForOwner(c)));

            // the owner comes back: told once of the lost one, and sees the two others
            var heard = new List<string>();
            using GameClient client = await Join(server, Owner, heard);
            Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains("1 of your plants withered")); }, Wait), "not told of the withered plant");
            client.Say("/go " + field.Scene);
            Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Count(e => FarmDirectory.IsCropId(e.Id) && Crops070.IsOwnCropName(e.Name, Owner)) == 2, Wait), "the plants are not shown");
            lock (heard) Assert.Single(heard, t => t.Contains("of your plants withered"));
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        }
        // told once: nothing is left to tell after the next start
        CropStore last = JsonSerializer.Deserialize<CropStore>(File.ReadAllText(path), EmulatorSettings.Json)!;
        Assert.Empty(last.Withered);
        Assert.Equal(2, last.Crops.Count);
        // the clock ran on while he was there, and is saved
        Assert.True(last.Crops.Min(c => c.GrownSeconds) > FarmDirectory.GrowSeconds, "the time in the game was not saved");
    }

    /// <summary>Seven days of running server without its owner end a ripe plant; days the server was off do not count.</summary>
    [ClientInstallFact]
    public async Task An_abandoned_plant_goes_after_seven_days_of_running_server()
    {
        const int week = 7 * 86400;
        string work = Work();
        await using (EmbeddedServer server = await Start(work))
        {
            Assert.Equal(7f, server.Settings.World.AbandonedCropDays);
            Sow(server, 0, FarmDirectory.GrowSeconds).Waited = (week - 3600) * 1000L;
            Sow(server, 3, FarmDirectory.GrowSeconds).Waited = 1000;
        }
        Away(work, 30 * 86400);
        await using EmbeddedServer again = await Start(work);
        FarmDirectory farm = FarmDirectory.Of(again.Context);
        await Task.Delay(2500);
        PlantedCrop old = farm.OwnedBy(Owner).MinBy(c => c.X)!;
        Assert.Equal(2, farm.OwnedBy(Owner).Count);
        Assert.InRange(old.Waited / 1000, week - 3600, week - 3590);
        lock (again.Context.World.Sync) old.Waited = (week - 1) * 1000L;
        for (int i = 0; i < 100 && farm.Find(old.Id) != null; i++) await Task.Delay(100);
        Assert.Single(farm.OwnedBy(Owner));
        var heard = new List<string>();
        using GameClient client = await Join(again, Owner, heard);
        Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains("1 of your plants withered")); }, Wait), "not told");
        Assert.True(await client.PumpUntilAsync(() => farm.OwnedBy(Owner).Single().Waited == 0, Wait), "his return does not count");
    }

    /// <summary>A server with several players runs on without the owner: his ripe plant waits and is his alone; it goes on from
    /// where it was when he comes back, not from the start; a playerbot's plant withers as ever.</summary>
    [ClientInstallFact]
    public async Task A_ripe_plant_waits_for_an_owner_who_left_and_goes_on_where_it_was()
    {
        (int grow, int protect, int wither) = (FarmDirectory.GrowSeconds, FarmDirectory.ProtectSeconds, FarmDirectory.WitherSeconds);
        try
        {
            (FarmDirectory.GrowSeconds, FarmDirectory.ProtectSeconds, FarmDirectory.WitherSeconds) = (2, 4, 26);
            await using EmbeddedServer server = await Start(Work());
            FarmDirectory farm = FarmDirectory.Of(server.Context);
            PlantedCrop crop, bots;
            double Age() => (FarmDirectory.Now - crop.SownAt) / 1000.0;
            lock (server.Context.World.Sync)
            {
                crop = Sow(server, 0, 0);
                bots = Sow(server, 3, 25, "Itcropbot", saved: false);
            }
            await Task.Delay(10_000);
            Assert.InRange(Age(), 2, 3.5);
            Assert.Null(farm.Find(bots.Id));

            var heard = new List<string>();
            var heardOwner = new List<string>();
            using GameClient other = await Join(server, "Itcropguest", heard);
            other.Say("/go " + crop.Scene);
            Assert.True(await other.PumpUntilAsync(() => other.World.Find(crop.Id) != null, Wait), "the plant is not shown");
            // past its protection, so that only the owner's absence keeps others off
            lock (server.Context.World.Sync) crop.SownAt = FarmDirectory.Now - 8_000;
            other.Interact(crop.Id);
            Assert.True(await other.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains(Owner) && t.Contains("who is away")); }, Wait), "no word of the absent owner");
            Assert.NotNull(farm.Find(crop.Id));

            using (GameClient owner = await Join(server, Owner, heardOwner))
            {
                Assert.True(await owner.PumpUntilAsync(() => !farm.WaitsForOwner(crop), Wait));
                double from = Age();
                await owner.PumpUntilAsync(() => false, TimeSpan.FromSeconds(4));
                Assert.InRange(Age() - from, 3, 6);
            }
            Assert.True(await other.PumpUntilAsync(() => farm.WaitsForOwner(crop), Wait), "the owner did not leave");
            double left = Age();
            await other.PumpUntilAsync(() => false, TimeSpan.FromSeconds(5));
            // the clock of a waiting plant is set back once a tick, so between two looks it may lie up to a tick lower
            Assert.InRange(Age() - left, -1.2, 2);

            using GameClient back = await Join(server, Owner, heardOwner);
            Assert.InRange(Age(), left - 1.2, left + 4);
            Assert.True(await back.PumpUntilAsync(() => farm.Find(crop.Id) == null, TimeSpan.FromSeconds(40)), "it never withers");
            Assert.True(await back.PumpUntilAsync(() => { lock (heardOwner) return heardOwner.Any(t => t.Contains("withered: nobody harvested it")); }, Wait), "not told");
        }
        finally
        {
            (FarmDirectory.GrowSeconds, FarmDirectory.ProtectSeconds, FarmDirectory.WitherSeconds) = (grow, protect, wither);
        }
    }

    /// <summary>Soldier96 2026-12-26: a field that withers plant by plant is told in one line, with the number.</summary>
    [ClientInstallFact]
    public async Task A_field_that_withers_is_told_once_with_the_number()
    {
        string work = Work();
        int whole = FarmDirectory.GrowSeconds + FarmDirectory.ProtectSeconds + FarmDirectory.WitherSeconds;
        await using EmbeddedServer server = await Start(work);
        var heard = new List<string>();
        using GameClient client = await Join(server, Owner, heard);
        for (int i = 0; i < 4; i++) Sow(server, 3 * i, grownSeconds: whole - 2 - 3 * i);
        FarmDirectory farm = FarmDirectory.Of(server.Context);
        Assert.True(await client.PumpUntilAsync(() => farm.OwnedBy(Owner).Count() <= 1, TimeSpan.FromSeconds(20)), "they do not wither");
        lock (heard) Assert.DoesNotContain(heard, t => t.Contains("withered"));
        Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains("withered")); }, TimeSpan.FromSeconds(20)), "not told");
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        lock (heard) Assert.StartsWith("4 of your plants withered", Assert.Single(heard, t => t.Contains("withered")));
    }

    [ClientInstallFact]
    public async Task A_crash_loses_no_crop_older_than_the_save_interval_and_an_unreadable_file_is_kept()
    {
        string work = Work(), path = Path.Combine(work, "crops.json");
        await using (EmbeddedServer server = await Start(work))
        {
            Sow(server, 0, 0);
            // written by the world's tick, without a stop
            for (int i = 0; i < 100 && !File.Exists(path); i++) await Task.Delay(200);
            Assert.True(File.Exists(path), "not written while running");
            Assert.Contains(Owner, File.ReadAllText(path));
        }
        File.WriteAllText(path, "{ broken");
        await using (EmbeddedServer server = await Start(work))
        {
            Assert.Empty(FarmDirectory.Of(server.Context).OwnedBy(Owner));
            Sow(server, 0, 0);
        }
        Assert.Equal("{ broken", File.ReadAllText(Assert.Single(Directory.GetFiles(work, "crops.json.unreadable-*"))));
        Assert.Contains(Owner, File.ReadAllText(path));
    }

    [ClientInstallFact]
    public async Task Thousands_of_crops_are_written_and_read_quickly()
    {
        string work = Work();
        const int count = 3000;
        await using (EmbeddedServer server = await Start(work))
        {
            for (int i = 0; i < count; i++) Sow(server, i * 0.01f, 0, "Itfarmer" + i % 100);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            FarmDirectory.Of(server.Context).Flush();
            Assert.True(clock.ElapsedMilliseconds < 1000, $"{clock.ElapsedMilliseconds} ms");
        }
        Assert.True(new FileInfo(Path.Combine(work, "crops.json")).Length < 400 * count);
        await using EmbeddedServer again = await Start(work);
        Assert.Equal(30, FarmDirectory.Of(again.Context).OwnedBy("Itfarmer7").Count);
    }
}
