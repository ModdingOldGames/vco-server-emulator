using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenVCO.Client;
using OpenVCO.Client.Hosting;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A start while another program has a save file for itself (nobody else may even read it), and a start on a damaged one. In
/// 0.3.0 a file held for more than five seconds counted as empty.
/// </summary>
[Collection("server")]
public sealed class SaveStartTests(ITestOutputHelper output)
{
    private const string Captain = "Itstartsave", Article = "IDName00000248", Guild = "ItKeptGuild", Colony = "Fort Kept", Bot = "Itkeptbot";

    private static readonly string[] Others =
        ["guilds.json", "systems070.json", "colonies.json", "crops.json", "ground-items.json", "market.json", "population.json"];

    public static TheoryData<string> Kinds => [.. new[] { "accounts.json", "characters.json" }.Concat(Others)];

    /// <summary>A second program that has the files for itself until it is disposed, or for so long.</summary>
    private sealed class Holder : IDisposable
    {
        private readonly Process _process;

        public Holder(int milliseconds, params string[] files)
        {
            string open = string.Join(";", files.Select((f, i) => $"$f{i}=[IO.File]::Open('{f}','Open','Read','None')"));
            string wait = milliseconds > 0 ? $"Start-Sleep -Milliseconds {milliseconds}" : "[Console]::In.ReadLine()";
            _process = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -Command \"{open};'held';{wait}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;
            Assert.Equal("held", _process.StandardOutput.ReadLine());
        }

        public void Dispose()
        {
            if (!_process.HasExited) _process.Kill();
            _process.WaitForExit();
            _process.Dispose();
        }
    }

    /// <summary>A folder with something of the player's in every save file.</summary>
    private static string World()
    {
        string work = TestFolders.New("savestart");
        Directory.CreateDirectory(work);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        void Put(string name, object content) => File.WriteAllText(Path.Combine(work, name), JsonSerializer.Serialize(content));
        Put("accounts.json", new Dictionary<string, object>
        {
            ["itstart"] = new
            {
                Characters = new[] { new { Name = Captain, GroundDropped = new[] { 77 }, Items = new Dictionary<int, object> { [1] = new { Name = Article, Amount = 10 } } } },
            },
        });
        Put("guilds.json", new { Guilds = new[] { new { Name = Guild, Fund = 4711, Level = 1, Members = new[] { new { Name = Captain, Duty = 4 } } } } });
        Put("systems070.json", new { FullPriceVersion = 1, DrawingRefundVersion = 1, NextLot = 2, Lots = new[] { new { Id = 1, Seller = Captain, Item = Article, Amount = 3, Price = 200, ListedAt = now, ExpiresAt = now + 80_000 } } });
        Put("colonies.json", new { Colonies = new[] { new { Guild, Name = Colony, Style = 3, Site = 1, Fund = 2_000_000, LevelledAt = now, FoundedAt = now } } });
        Put("crops.json", new { SavedAt = now, Crops = new[] { new { Seed = "IDName00004413", Owner = Captain, Field = "1024999-4", Scene = 1024999, X = 81, Y = 0, Z = 226, GrownSeconds = 60, WaitedSeconds = 1 } } });
        Put("ground-items.json", new[] { new { Number = 77, Stack = new { Name = Article, Amount = 2 }, Scene = 1024001, X = 1, Y = 0, Z = 1, Model = 4000222, Dropper = Captain } });
        Put("market.json", new { ExtraDemand = new Dictionary<string, double> { [Article] = 47.5 } });
        Put("population.json", new { NextIndex = 4711, Bots = Array.Empty<object>() });
        return work;
    }

    private static Task<EmbeddedServer> Start(string work)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = settings.Population.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "characters.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        return EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    private static string Everything(string work)
        => string.Join("\n", Directory.GetFiles(work).Where(f => Path.GetFileName(f) != WorldLock.FileName).Order().Select(f => Path.GetFileName(f) + ": " + File.ReadAllText(f)));

    /// <summary>Every file has what World() put into it, as a server that starts on the folder sees it.</summary>
    private static void HasEverything(EmbeddedServer server)
    {
        ServerContext context = server.Context;
        lock (context.World.Sync)
        {
            Assert.Equal(10, context.Accounts.FindCharacter(Captain)!.Items!.Values.Single(i => i.Name == Article).Amount);
            Assert.Equal(4711, GuildDirectory.Of(context, Captain)!.Fund);
            Assert.Equal(3, Assert.Single(Systems070Directory.Of(context).Lots, l => l.Seller == Captain).Amount);
            Assert.Equal(Colony, ColonyDirectory.Of(context).OfGuild(Guild)!.Name);
            Assert.Single(FarmDirectory.Of(context).OwnedBy(Captain));
            Assert.Equal(1, GroundDirectory.Of(context).CountOf(Captain));
        }
    }

    [ClientInstallTheory]
    [MemberData(nameof(Kinds))]
    public async Task A_file_that_stays_held_stops_the_start_and_nothing_is_touched(string kind)
    {
        string work = World(), held = Path.Combine(work, kind), before;
        if (kind == "characters.json") File.Move(Path.Combine(work, "accounts.json"), held);
        before = Everything(work);
        TimeSpan patience = AtomicFile.ReadPatience;
        AtomicFile.ReadPatience = TimeSpan.FromSeconds(1);
        try
        {
            using (new Holder(0, held))
            {
                SaveFileException stopped = await Assert.ThrowsAsync<SaveFileException>(() => Start(work));
                Assert.Equal((held, false), (stopped.File, stopped.Damaged));
                Assert.Contains(held, stopped.Message);
                output.WriteLine(stopped.Message);
            }
        }
        finally
        {
            AtomicFile.ReadPatience = patience;
        }
        Assert.Equal(before, Everything(work));
    }

    [ClientInstallFact]
    public async Task Files_held_for_some_seconds_are_waited_for_and_everything_is_there()
    {
        string work = World();
        using (new Holder(7000, [.. Others.Append("accounts.json").Select(f => Path.Combine(work, f))]))
        {
            var waited = Stopwatch.StartNew();
            await using EmbeddedServer server = await Start(work);
            Assert.True(waited.ElapsedMilliseconds > 5500, $"{waited.ElapsedMilliseconds} ms");
            HasEverything(server);
        }
        Assert.Contains("47.5", File.ReadAllText(Path.Combine(work, "market.json")));
        Assert.Contains("4711", File.ReadAllText(Path.Combine(work, "population.json")));
        Assert.Empty(Directory.GetFiles(work, "*.unreadable*"));
    }

    /// <summary>A lock that comes after the start (a scanner takes the files one by one) does not reach what is loaded later.</summary>
    [ClientInstallFact]
    public async Task What_is_loaded_late_was_read_at_the_start()
    {
        string work = World();
        await using EmbeddedServer server = await Start(work);
        using (new Holder(0, [.. Others.Select(f => Path.Combine(work, f))]))
            HasEverything(server);
    }

    /// <summary>Nobody else may read or replace the files while the game saves: the new version waits beside them and takes its place.</summary>
    [ClientInstallFact]
    public async Task A_save_while_the_files_are_held_is_not_lost()
    {
        string work = World();
        string[] files = [.. Others.Append("accounts.json").Select(f => Path.Combine(work, f))];
        Holder holder;
        await using (EmbeddedServer server = await Start(work))
        {
            HasEverything(server);
            holder = new Holder(0, files);
            lock (server.Context.World.Sync)
            {
                server.Context.Accounts.FindCharacter(Captain)!.Items!.Values.Single(i => i.Name == Article).Amount = 12;
                GuildDirectory.Of(server.Context, Captain)!.Fund = 4712;
                GuildDirectory.SaveAll();
                server.Context.Accounts.Save();
            }
            await Task.Delay(1500);
        }
        holder.Dispose();
        await using EmbeddedServer again = await Start(work);
        lock (again.Context.World.Sync)
        {
            Assert.Equal(12, again.Context.Accounts.FindCharacter(Captain)!.Items!.Values.Single(i => i.Name == Article).Amount);
            Assert.Equal(4712, GuildDirectory.Of(again.Context, Captain)!.Fund);
        }
        Assert.Empty(Directory.GetFiles(work, "*.unreadable*"));
    }

    [ClientInstallTheory]
    [InlineData("{ broken")]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    public async Task Damaged_files_are_kept_and_the_server_goes_on_without_them(string broken)
    {
        string work = World();
        foreach (string file in Others) File.WriteAllText(Path.Combine(work, file), broken);
        await using (EmbeddedServer server = await Start(work))
            lock (server.Context.World.Sync)
            {
                Assert.Null(GuildDirectory.Of(server.Context, Captain));
                Assert.Empty(Systems070Directory.Of(server.Context).Lots);
                Assert.Null(ColonyDirectory.Of(server.Context).OfGuild(Guild));
                Assert.Empty(FarmDirectory.Of(server.Context).OwnedBy(Captain));
                Assert.Equal(0, GroundDirectory.Of(server.Context).CountOf(Captain));
                GuildDirectory.SaveAll();
                server.Context.Accounts.Save();
            }
        // written anew: the broken one lies beside it; never written: it is still in its place
        foreach (string file in Others)
            Assert.Equal(broken, File.ReadAllText(Directory.GetFiles(work, file + ".unreadable-*").SingleOrDefault() ?? Path.Combine(work, file)));
        Assert.NotEmpty(Directory.GetFiles(work, "guilds.json.unreadable-*"));
    }

    [ClientInstallTheory]
    [InlineData("{ broken")]
    [InlineData("")]
    [InlineData("null")]
    public async Task Damaged_characters_stop_the_start(string broken)
    {
        string work = World(), accounts = Path.Combine(work, "accounts.json");
        File.WriteAllText(accounts, broken);
        string before = Everything(work);
        SaveFileException stopped = await Assert.ThrowsAsync<SaveFileException>(() => Start(work));
        Assert.Equal((accounts, true), (stopped.File, stopped.Damaged));
        Assert.Equal(before, Everything(work));
    }

    private static async Task<ServerProcessOptions> Exe(string work)
    {
        string config = Path.Combine(work, "emulator.json");
        await File.WriteAllTextAsync(config, JsonSerializer.Serialize(new
        {
            AccountsFile = Path.Combine(work, "accounts.json"),
            GuildsFile = Path.Combine(work, "guilds.json"),
            LegacyCharactersFile = Path.Combine(work, "none.json"),
            Logging = new { ConsoleLevel = "Info", File = Path.Combine(work, "emulator.log") },
            Bots = new { Enabled = false },
        }));
        return new ServerProcessOptions
        {
            ServerPath = ServerProcessTests.ServerDll,
            StartTimeout = TimeSpan.FromMinutes(3),
            Root = TestEnvironment.RepositoryRoot,
            ClientPath = TestEnvironment.ClientPath,
            ExtraArguments = "--no-population --no-playerbots --config \"" + config + "\"",
        };
    }

    /// <summary>As the game starts it, with the real patience of a minute: what the start window is told, and the reason at the end.</summary>
    [ClientInstallFact]
    public async Task The_game_is_told_what_its_server_waits_for_and_why_it_did_not_start()
    {
        string work = World(), held = Path.Combine(work, "guilds.json");
        ServerProcessOptions options = await Exe(work);
        var told = new List<string?>();
        options.WaitsForFile = file => { lock (told) told.Add(file); };
        using (new Holder(0, held))
        {
            var waited = Stopwatch.StartNew();
            var stopped = await Assert.ThrowsAsync<SaveFileStartException>(() => ServerProcess.StartAsync(options));
            Assert.Equal((held, false), (stopped.File, stopped.Damaged));
            Assert.InRange(waited.Elapsed.TotalSeconds, 55, 150);
        }
        lock (told)
        {
            Assert.True(told.Count >= 4, $"told {told.Count} times");
            Assert.All(told, file => Assert.Equal("guilds.json", file));
        }
        Assert.Contains("did not start, because another program keeps this save file locked", await File.ReadAllTextAsync(Path.Combine(work, "emulator.log")));

        // held for some seconds only: it starts, and a login and a stop leave the guild as it was
        told.Clear();
        string kept = Path.Combine(work, "systems070.json.unreadable-20261227-120000"), broken = Path.Combine(work, "crops.json.unreadable-20261227-120000");
        File.WriteAllText(kept, "{ \"Lots\": [] }");
        File.WriteAllText(broken, "{ broken");
        File.Delete(Path.Combine(work, "emulator.log"));
        using (new Holder(8000, held))
        {
            using ServerProcess server = await ServerProcess.StartAsync(options);
            using var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "itstart", Password = "pw" });
            await client.JoinAsync(Captain);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
            client.Disconnect();
            await Task.Delay(300);
            server.Stop();
        }
        lock (told) Assert.Equal(["guilds.json", null], told.Distinct());
        Assert.Contains("4711", File.ReadAllText(held));
        // the way back is offered for the whole copy only, and nothing was done by itself
        string log = await File.ReadAllTextAsync(Path.Combine(work, "emulator.log"));
        Assert.Contains($"as {Path.GetFileName(kept)}, and it is whole", log);
        Assert.DoesNotContain(Path.GetFileName(broken), log);
        Assert.Equal("{ \"Lots\": [] }", File.ReadAllText(kept));
        Assert.Equal("{ broken", File.ReadAllText(broken));

        File.WriteAllText(Path.Combine(work, "accounts.json"), "{ broken");
        var damaged = await Assert.ThrowsAsync<SaveFileStartException>(() => ServerProcess.StartAsync(options));
        Assert.Equal((Path.Combine(work, "accounts.json"), true), (damaged.File, damaged.Damaged));
        Assert.Equal("{ broken", File.ReadAllText(Path.Combine(work, "accounts.json")));
    }
}
