using System.Diagnostics;
using System.Text.Json;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Saves while another program has the file open (owner's log 2026-12-26: 26 failed saves in 40 seconds), and what a crash
/// leaves behind (AtomicFile, AccountRepository.Join).
/// </summary>
[Collection("server")]
public sealed class SaveRetryTests(ITestOutputHelper output)
{
    private const string Seller = "Itsaveseller", Article = "IDName00000248";

    /// <summary>A second program that has the file open for reading, like a virus scanner, until it is disposed.</summary>
    private sealed class Reader : IDisposable
    {
        private readonly Process _process;

        public Reader(params string[] files)
        {
            string open = string.Join(";", files.Select((f, i) => $"$f{i}=[IO.File]::Open('{f}','Open','Read','ReadWrite')"));
            _process = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -Command \"{open};'held';[Console]::In.ReadLine()\"")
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

    private static string Folder(string kind)
    {
        string folder = TestFolders.New(kind);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>What a crash leaves: the folder as it is at this moment.</summary>
    private static string Crash(string folder)
    {
        string copy = Folder("crash");
        foreach (string file in Directory.GetFiles(folder))
            if (Path.GetFileName(file) != WorldLock.FileName) File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
        return copy;
    }

    private static async Task<bool> UntilAsync(Func<bool> done, int seconds = 10)
    {
        for (int i = 0; i < seconds * 20 && !done(); i++) await Task.Delay(50);
        return done();
    }

    [Fact]
    public void Windows_does_not_replace_a_file_that_another_program_reads()
    {
        string file = Path.Combine(Folder("held"), "guilds.json");
        File.WriteAllText(file, "old");
        File.WriteAllText(file + ".tmp", "new");
        using (new Reader(file))
            Assert.Throws<UnauthorizedAccessException>(() => File.Move(file + ".tmp", file, overwrite: true));
        File.Move(file + ".tmp", file, overwrite: true);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(2_000)]
    [InlineData(30_000)]
    public async Task A_save_outlasts_a_program_that_reads_the_file(int milliseconds)
    {
        string folder = Folder("held"), file = Path.Combine(folder, "guilds.json");
        AtomicFile.WriteAllText(file, "0");
        int saves = 0;
        long slowest = 0;
        using (new Reader(file))
        {
            var held = Stopwatch.StartNew();
            while (held.ElapsedMilliseconds < milliseconds || saves == 0)
            {
                var one = Stopwatch.StartNew();
                AtomicFile.WriteAllText(file, (++saves).ToString());
                slowest = Math.Max(slowest, one.ElapsedMilliseconds);
                Assert.Equal(saves.ToString(), AtomicFile.Read(file));
                await Task.Delay(50);
            }
            Assert.Equal("0", File.ReadAllText(file));
            // only the newest version waits, not one for every save
            Assert.True(Directory.GetFiles(folder).Length <= 4, string.Join(", ", Directory.GetFiles(folder)));
            Assert.Equal(saves.ToString(), AtomicFile.Read(Path.Combine(Crash(folder), "guilds.json")));
        }
        Assert.True(await UntilAsync(() => Directory.GetFiles(folder).Length == 1), string.Join(", ", Directory.GetFiles(folder)));
        Assert.Equal(saves.ToString(), File.ReadAllText(file));
        output.WriteLine($"held {milliseconds} ms: {saves} saves, slowest {slowest} ms");
        Assert.True(slowest < 1000, $"a save took {slowest} ms");
    }

    [Fact]
    public void Two_writers_of_one_file_do_not_get_in_each_others_way()
    {
        string folder = Folder("writers"), file = Path.Combine(folder, "guilds.json");
        Parallel.For(0, 4, writer =>
        {
            for (int i = 0; i < 100; i++) AtomicFile.WriteAllText(file, new string((char)('a' + writer), 20_000));
        });
        Assert.Single(File.ReadAllText(file).Distinct());
        Assert.Equal(20_000, File.ReadAllText(file).Length);
        Assert.Single(Directory.GetFiles(folder));
    }

    /// <summary>A guild file nobody could read counted as "no guilds", and the next save made that final.</summary>
    [Fact]
    public void A_file_that_could_not_be_read_is_kept_and_not_written_over()
    {
        string folder = Folder("unread"), file = Path.Combine(folder, "guilds.json");
        File.WriteAllText(file, "all the guilds");
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => AtomicFile.Read(file));
            AtomicFile.WriteAllText(file, "none");
            Assert.Equal("none", AtomicFile.Read(file));
        }
        Assert.True(AtomicFile.Settle(TimeSpan.FromSeconds(5)));
        Assert.Equal("none", File.ReadAllText(file));
        Assert.Equal("all the guilds", File.ReadAllText(Assert.Single(Directory.GetFiles(folder, "*.unreadable-*"))));
    }

    /// <summary>A crash at every step of a save of two files: always both old or both new.</summary>
    [Fact]
    public void After_a_crash_the_files_of_one_save_are_all_old_or_all_new()
    {
        string[] names = ["accounts.json", "systems070.json"];
        const string number = "0630000000000000001";
        string list = "accounts.json." + number + ".save";
        string whole = JsonSerializer.Serialize(new { Files = names.Select(n => new[] { n, $"{n}.{number}.new" }), Complete = true });
        string At(params (string Name, string Text)[] files)
        {
            string folder = Folder("steps");
            foreach ((string name, string text) in files) File.WriteAllText(Path.Combine(folder, name), text);
            string read = string.Join(" ", names.Select(n => AtomicFile.Read(Path.Combine(folder, n))));
            Assert.Equal(names, Directory.GetFiles(folder).Select(Path.GetFileName).Order());
            Assert.Equal(read, string.Join(" ", names.Select(n => File.ReadAllText(Path.Combine(folder, n)))));
            return read;
        }
        (string, string) oldA = (names[0], "old"), oldB = (names[1], "old"), newA = ($"{names[0]}.{number}.new", "new"), newB = ($"{names[1]}.{number}.new", "new");
        Assert.Equal("old old", At(oldA, oldB, ($"{names[0]}.{number}.new", "ne")));
        Assert.Equal("old old", At(oldA, oldB, newA, newB));
        Assert.Equal("old old", At(oldA, oldB, newA, newB, (list, whole[..^12])));
        Assert.Equal("new new", At(oldA, oldB, newA, newB, (list, whole)));
        Assert.Equal("new new", At((names[0], "new"), oldB, newB, (list, whole)));
        Assert.Equal("new new", At((names[0], "new"), (names[1], "new"), (list, whole)));
    }

    private sealed class FailingStore(int failures) : IAccountBackend
    {
        public int Tries, Saved;
        public List<(string Path, string Text)> Others = [];

        public Dictionary<string, AccountRecord> Load() => [];
        public void Save(Dictionary<string, AccountRecord> accounts) => Save(accounts, []);

        public void Save(Dictionary<string, AccountRecord> accounts, IReadOnlyList<(string Path, string Text)> others)
        {
            if (++Tries <= failures) throw new IOException("There is not enough space on the disk.");
            Saved++;
            Others.AddRange(others);
        }
    }

    [Fact]
    public async Task A_save_that_failed_is_tried_again_by_itself_with_everything_that_belongs_to_it()
    {
        var store = new FailingStore(2);
        var accounts = new AccountRepository(store);
        accounts.Join("guilds.json", () => "guilds").Save();
        Assert.Equal((1, 0, 0L), (store.Tries, store.Saved, accounts.Writes));
        Assert.True(await UntilAsync(() => store.Saved == 1), $"{store.Tries} tries");
        Assert.Equal((3, 1L), (store.Tries, accounts.Writes));
        Assert.Equal([("guilds.json", "guilds")], store.Others);
        await Task.Delay(1500);
        Assert.Equal(1, store.Saved);
    }

    [Fact]
    public void The_last_save_of_a_server_is_tried_several_times()
    {
        var store = new FailingStore(4);
        Assert.True(new AccountRepository(store).FlushLast());
        Assert.True(store.Tries >= 5 && store.Saved >= 1, $"{store.Tries} tries, {store.Saved} saved"); // the try of every second may come in between
    }

    [Fact]
    public async Task Many_changes_are_one_write_and_none_falls_into_the_middle_of_a_change()
    {
        var world = new object();
        var store = new FailingStore(0);
        var accounts = new AccountRepository(store) { MinSaveInterval = TimeSpan.FromMilliseconds(300), Synchronize = write => { lock (world) write(); } };
        int gifts = 0;
        AccountRepository.Companion guilds = accounts.Join("guilds.json", () => gifts.ToString());
        lock (world)
            for (int i = 0; i < 100; i++)
            {
                gifts++;
                guilds.Save();
                if (i % 20 == 0) Thread.Sleep(10);
            }
        Assert.Equal(0, store.Saved);
        Assert.True(await UntilAsync(() => store.Saved == 1));
        await Task.Delay(700);
        Assert.Equal(1, store.Saved);
        Assert.Equal([("guilds.json", "100")], store.Others);
    }

    private static Task<EmbeddedServer> Start(string work, Action<PopulationSettings>? population = null)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.Population.Enabled = population != null;
        population?.Invoke(settings.Population);
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        return EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    /// <summary>(In the bag, in the auction house) as a server that starts on this folder finds it.</summary>
    private static async Task<(int Bag, int House)> FoundIn(string work)
    {
        await using EmbeddedServer server = await Start(work);
        lock (server.Context.World.Sync)
            return (server.Context.Accounts.FindCharacter(Seller)!.Items!.Values.Where(i => i.Name == Article).Sum(i => i.Amount),
                Systems070Directory.Of(server.Context).Lots.Where(l => l.Item == Article).Sum(l => l.Amount));
    }

    /// <summary>The captain moves 3 of his 10 into the auction house while a second program reads both files.</summary>
    [ClientInstallFact]
    public async Task An_article_put_up_for_auction_survives_a_crash_and_a_stop_while_the_files_are_held()
    {
        string work = Folder("auction");
        string accounts = Path.Combine(work, "accounts.json"), systems = Path.Combine(work, "systems070.json");
        await File.WriteAllTextAsync(accounts, JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["itsave"] = new { Characters = new[] { new { Name = Seller, Items = new Dictionary<int, object> { [1] = new { Name = Article, Amount = 10 } } } } },
        }));
        string during, middle;
        EmbeddedServer server = await Start(work);
        Reader reader;
        await using (server)
        {
            void Consign(int amount, Action? between = null)
            {
                lock (server.Context.World.Sync)
                {
                    Systems070Directory.Of(server.Context).List(Seller, Article, 0, amount, 200, 24);
                    between?.Invoke();
                    server.Context.Accounts.FindCharacter(Seller)!.Items!.Values.Single(i => i.Name == Article).Amount -= amount;
                    server.Context.Accounts.Save();
                }
            }
            long writes = server.Context.Accounts.Writes;
            Consign(1);
            Assert.True(await UntilAsync(() => server.Context.Accounts.Writes > writes && File.Exists(systems)), "not saved");
            reader = new Reader(accounts, systems);
            writes = server.Context.Accounts.Writes;
            string copied = "";
            // a crash between the two halves: the save waits for the end of the change
            Consign(1, () => { Thread.Sleep(300); copied = Crash(work); });
            middle = copied;
            Assert.True(await UntilAsync(() => server.Context.Accounts.Writes > writes), "not saved while held");
            during = Crash(work);
            Consign(1);
        }
        reader.Dispose();
        Assert.Equal((9, 1), await FoundIn(middle));
        Assert.Equal((8, 2), await FoundIn(during));
        Assert.Equal((7, 3), await FoundIn(work));
        Assert.Empty(Directory.GetFiles(work, "*.new").Concat(Directory.GetFiles(work, "*.save")));
    }

    /// <summary>Another program has the auction file for itself for longer than the server waits: the server opens with an empty
    /// auction house, the old file is kept, and it comes back by hand as docs/hosting-and-bots.md "Save files" says.</summary>
    [ClientInstallFact]
    public async Task An_auction_house_nobody_could_read_at_the_start_comes_back_by_hand()
    {
        string work = Folder("auctionlocked"), systems = Path.Combine(work, "systems070.json");
        await File.WriteAllTextAsync(Path.Combine(work, "accounts.json"), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["itsave"] = new { Characters = new[] { new { Name = Seller, Items = new Dictionary<int, object> { [1] = new { Name = Article, Amount = 10 } } } } },
        }));
        await using (EmbeddedServer server = await Start(work))
            lock (server.Context.World.Sync)
            {
                Systems070Directory.Of(server.Context).List(Seller, Article, 0, 3, 200, 24);
                server.Context.Accounts.FindCharacter(Seller)!.Items!.Values.Single(i => i.Name == Article).Amount -= 3;
                server.Context.Accounts.Save();
            }
        Assert.Equal((7, 3), await FoundIn(work));
        using (new FileStream(systems, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            // nothing written meanwhile: the file is still in its place, the next start reads it
            Assert.Equal((7, 0), await FoundIn(work));
        }
        Assert.Equal((7, 3), await FoundIn(work));
        EmbeddedServer blind;
        using (new FileStream(systems, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            blind = await Start(work);
            lock (blind.Context.World.Sync) Assert.Empty(Systems070Directory.Of(blind.Context).Lots);
        }
        await using (blind)
            lock (blind.Context.World.Sync)
            {
                Systems070Directory.Of(blind.Context).List(Seller, Article, 0, 1, 200, 24);
                blind.Context.Accounts.FindCharacter(Seller)!.Items!.Values.Single(i => i.Name == Article).Amount -= 1;
                blind.Context.Accounts.Save();
            }
        Assert.Equal((6, 1), await FoundIn(work));
        string kept = Assert.Single(Directory.GetFiles(work, "systems070.json.unreadable-*"));
        // by hand, with the game closed: the new file aside, the old one back under its name
        File.Move(systems, systems + ".aside");
        File.Move(kept, systems);
        Assert.Equal((6, 3), await FoundIn(work));
    }

    /// <summary>A fresh world with bots: how often it saves while they warm up, and how many parcels wait afterwards.</summary>
    [ClientInstallFact]
    public async Task A_fresh_population_does_not_save_with_every_change_nor_pile_up_parcels()
    {
        long started = GameClock.TickCount64; // the tests' clock runs fast, and so does the interval of the saves
        await using EmbeddedServer server = await Start(Folder("warm"), p => { p.Size = 40; p.FullBots = false; p.Guilds = false; });
        await server.Population!.WarmUp;
        double seconds = (GameClock.TickCount64 - started) / 1000.0;
        lock (server.Context.World.Sync)
        {
            long writes = server.Context.Accounts.Writes;
            List<CharacterRecord> all = server.Context.Accounts.AllCharacters();
            Systems070Directory house = Systems070Directory.Of(server.Context);
            output.WriteLine($"{all.Count} characters in {seconds:F0} s, {writes} writes, {house.Lots.Count} lots, parcels {all.Sum(c => c.Parcels.Count)}, most {all.Max(c => c.Parcels.Count)}");
            Assert.True(writes <= seconds / 2 + 5, $"{writes} writes in {seconds:F0} s");
            Assert.True(all.Sum(c => c.Parcels.Count) <= house.Lots.Count, "parcels pile up");
            Assert.True(house.Lots.GroupBy(l => l.Seller).All(l => l.Count() <= Systems070Directory.LotsPerSeller));
        }
    }
}
