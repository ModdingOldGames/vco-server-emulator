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
/// disappear"): they grow on by the time the server was off, wither as they would have, and the owner is told.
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

    [ClientInstallFact]
    public async Task Crops_grow_on_while_the_server_is_off_and_the_owner_hears_what_withered()
    {
        string work = Work();
        await using (EmbeddedServer server = await Start(work))
        {
            Sow(server, 0, grownSeconds: 60);
            Sow(server, 3, grownSeconds: FarmDirectory.GrowSeconds);
            Sow(server, 6, grownSeconds: FarmDirectory.GrowSeconds + FarmDirectory.ProtectSeconds + FarmDirectory.WitherSeconds - 60);
            Sow(server, 9, grownSeconds: 60, owner: "Itcropbot", saved: false);
            FarmDirectory.Of(server.Context).Advance(Owner, 0); // the times set above are saved, whenever the tick wrote last
        }
        Away(work, 10 * 60);
        await using (EmbeddedServer server = await Start(work))
        {
            FarmDirectory farm = FarmDirectory.Of(server.Context);
            List<PlantedCrop> crops = farm.OwnedBy(Owner).OrderBy(c => c.X).ToList();
            Assert.Equal(2, crops.Count);
            Assert.Empty(farm.OwnedBy("Itcropbot"));
            ResourceNode field = Field(server);
            Assert.All(crops, c => Assert.Equal((field.Id, field.Scene, field.Z, Linen), (c.Field.Id, c.Scene, c.Z, c.Kind.Seed)));
            Assert.InRange(FarmDirectory.SecondsToRipe(crops[0], FarmDirectory.Now), FarmDirectory.GrowSeconds - 60 - 600 - 60, FarmDirectory.GrowSeconds - 60 - 600);
            Assert.True(FarmDirectory.Ripe(crops[1], FarmDirectory.Now));
            Assert.Equal(0, FarmDirectory.ProtectionLeft(crops[1], FarmDirectory.Now));

            // the owner comes back: told once of the withered one, and sees the two others
            var heard = new List<string>();
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "itcropsaver", Password = "secret" });
            client.SystemMessageReceived += m => { lock (heard) heard.Add(m.Text); };
            await client.JoinAsync(Owner);
            Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Any(t => t.Contains("1 of your plants withered")); }, Wait), "not told of the withered plant");
            client.Say("/go " + field.Scene);
            Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Count(e => FarmDirectory.IsCropId(e.Id) && Crops070.IsOwnCropName(e.Name, Owner)) == 2, Wait), "the plants are not shown");
            lock (heard) Assert.Single(heard, t => t.Contains("of your plants withered"));
        }
        // told once: nothing is left to tell after the next start
        CropStore last = JsonSerializer.Deserialize<CropStore>(File.ReadAllText(Path.Combine(work, "crops.json")), EmulatorSettings.Json)!;
        Assert.Empty(last.Withered);
        Assert.Equal(2, last.Crops.Count);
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
        Assert.Equal("{ broken", File.ReadAllText(path + ".unreadable"));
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
