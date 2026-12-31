using System.Text.Json;
using VoyageCentury.Core.Persistence;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Saving outside the world lock (server speed, 2026-12-29): the copy of the characters is made under the lock, the disk is
/// written after it. The copy must be one complete moment, the files never go back in time, a write that breaks off loses
/// nothing, and an explicit save waits until its text is on the disk.
/// </summary>
public sealed class SaveOutsideLockTests
{
    /// <summary>A store that keeps the last whole text as its "disk"; it can be held in the middle of a write or break off.</summary>
    private sealed class Disk : ITextAccountBackend
    {
        public readonly object Gate = new();
        public readonly List<string> Written = [];
        public readonly List<List<(string Path, string Text)>> Others = [];
        public ManualResetEventSlim? Hold;
        public ManualResetEventSlim Writing { get; } = new(false);
        public int BreakOff;

        public Dictionary<string, AccountRecord> Load() => [];
        public void Save(Dictionary<string, AccountRecord> accounts) => Save(accounts, []);
        public void Save(Dictionary<string, AccountRecord> accounts, IReadOnlyList<(string Path, string Text)> others) => Write(Text(accounts), others);
        public string Text(Dictionary<string, AccountRecord> accounts) => JsonSerializer.Serialize(accounts);

        public void Write(string accounts, IReadOnlyList<(string Path, string Text)> others)
        {
            Writing.Set();
            Hold?.Wait(TimeSpan.FromSeconds(20));
            lock (Gate)
            {
                // a write that breaks off halfway leaves the disk as it was
                if (BreakOff > 0) { BreakOff--; throw new IOException("The write broke off in the middle."); }
                Written.Add(accounts);
                Others.Add([.. others]);
            }
        }

        public string Last { get { lock (Gate) return Written[^1]; } }
    }

    private static (AccountRepository Accounts, object World, CharacterRecord A, CharacterRecord B) World(Disk disk)
    {
        var accounts = new AccountRepository(disk);
        var world = new object();
        accounts.Synchronize = write => { lock (world) write(); };
        var a = new CharacterRecord { Name = "Itsavea", Money = 1000 };
        var b = new CharacterRecord { Name = "Itsaveb", Money = 0 };
        lock (world)
        {
            accounts.Characters("itsavea").Add(a);
            accounts.Characters("itsaveb").Add(b);
        }
        return (accounts, world, a, b);
    }

    private static int Money(string text, string account)
        => JsonSerializer.Deserialize<Dictionary<string, AccountRecord>>(text)![account].Characters[0].Money;

    private static async Task<bool> UntilAsync(Func<bool> condition, int seconds = 10)
    {
        for (int i = 0; i < seconds * 50; i++)
        {
            if (condition()) return true;
            await Task.Delay(20);
        }
        return condition();
    }

    [Fact]
    public async Task Every_saved_moment_is_complete_while_silver_goes_from_one_character_to_another()
    {
        var disk = new Disk();
        (AccountRepository accounts, object world, CharacterRecord a, CharacterRecord b) = World(disk);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        Task mover = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
                lock (world)
                {
                    if (a.Money == 0) (a.Money, b.Money) = (b.Money, 0);
                    a.Money--;
                    b.Money++;
                }
        });
        while (!stop.IsCancellationRequested)
        {
            accounts.Save();
            await Task.Delay(5);
        }
        await mover;
        lock (world) accounts.Save();
        Assert.True(await UntilAsync(() => { lock (disk.Gate) return disk.Written.Count > 20; }), "too few saves");
        lock (disk.Gate)
            foreach (string text in disk.Written)
                Assert.Equal(1000, Money(text, "itsavea") + Money(text, "itsaveb"));
    }

    [Fact]
    public async Task The_world_goes_on_while_the_disk_is_written_and_nothing_changed_meanwhile_is_lost()
    {
        var disk = new Disk { Hold = new ManualResetEventSlim(false) };
        (AccountRepository accounts, object world, CharacterRecord a, _) = World(disk);
        accounts.Save();
        Assert.True(disk.Writing.Wait(TimeSpan.FromSeconds(10)), "the write did not start");
        // the disk is held in the middle of the write: the world lock is free
        Assert.True(Monitor.TryEnter(world, TimeSpan.FromMilliseconds(500)), "the world lock is held while the disk is written");
        try
        {
            a.Money = 777;
            accounts.Save();
        }
        finally
        {
            Monitor.Exit(world);
        }
        disk.Hold.Set();
        Assert.True(await UntilAsync(() => { lock (disk.Gate) return disk.Written.Count >= 2; }), "the change made meanwhile was not saved");
        Assert.Equal(777, Money(disk.Last, "itsavea"));
    }

    /// <summary>The older moment carries a sign of its own (silver 1) that no other write can have: the save the new accounts start
    /// in World() is made under the world lock, so before both copies (1000) or after them (2). That save may land at any time;
    /// it is waited for and not counted.</summary>
    [Fact]
    public async Task An_older_moment_is_never_written_over_a_newer_one()
    {
        var disk = new Disk();
        (AccountRepository accounts, object world, CharacterRecord a, _) = World(disk);
        lock (world) Assert.True(accounts.Flush());
        await Task.Delay(200); // the background save of the new accounts, if it had not run yet
        AccountRepository.Snapshot older, newer;
        lock (world)
        {
            a.Money = 1;
            older = accounts.Capture();
            a.Money = 2;
            newer = accounts.Capture();
        }
        int before;
        lock (disk.Gate) before = disk.Written.Count;
        Assert.True(accounts.Write(newer));
        Assert.True(accounts.Write(older));
        await Task.Delay(200);
        lock (disk.Gate)
        {
            Assert.DoesNotContain(disk.Written, text => Money(text, "itsavea") == 1);
            Assert.Equal(before + 1, disk.Written.Count); // the newer one, and nothing else
            Assert.Equal(1, disk.Written.Count(text => Money(text, "itsavea") == 2));
        }
        Assert.Equal(2, Money(disk.Last, "itsavea"));
    }

    [Fact]
    public async Task A_write_that_breaks_off_in_the_middle_loses_nothing_and_is_tried_again_with_its_companions()
    {
        var disk = new Disk { BreakOff = 1 };
        (AccountRepository accounts, object world, CharacterRecord a, _) = World(disk);
        AccountRepository.Companion guilds = accounts.Join("guilds.json", () => "guilds of this moment");
        long before = accounts.Captures;
        lock (world)
        {
            a.Money = 5;
            guilds.Save();
        }
        Assert.True(await UntilAsync(() => { lock (disk.Gate) return disk.Written.Count == 1; }), "no new try after the break");
        Assert.Equal(5, Money(disk.Last, "itsavea"));
        lock (disk.Gate) Assert.Equal([("guilds.json", "guilds of this moment")], disk.Others[^1]);
        Assert.True(accounts.Writes > before, "the change counts as written");
    }

    /// <summary>A file that went with an older moment, written after a newer one that did not carry it: the older text never
    /// lands, the file is due again and goes with the next write, as the text of that write's moment.</summary>
    [Fact]
    public async Task A_file_of_an_older_moment_never_lands_over_a_newer_one_and_is_not_lost()
    {
        var disk = new Disk();
        (AccountRepository accounts, object world, CharacterRecord a, _) = World(disk);
        string ground = "older ground";
        AccountRepository.Companion file = accounts.Join("ground-items.json", () => ground);
        AccountRepository.Snapshot older, newer;
        lock (world)
        {
            file.Touch();
            older = accounts.Capture();
            ground = "newer ground";
            a.Money = 3;
            newer = accounts.Capture(); // the file is not due in it
        }
        Assert.True(accounts.Write(newer));
        Assert.True(accounts.Write(older));
        Assert.True(await UntilAsync(() => { lock (disk.Gate) return disk.Others.Any(o => o.Count > 0); }), "the file of the older moment was lost");
        lock (disk.Gate)
        {
            Assert.DoesNotContain(disk.Others, o => o.Any(f => f.Text == "older ground"));
            Assert.Equal([("ground-items.json", "newer ground")], disk.Others.First(o => o.Count > 0));
        }
        Assert.Equal(3, Money(disk.Last, "itsavea"));
    }

    [Fact]
    public void An_explicit_save_returns_only_when_its_text_is_on_the_disk()
    {
        var disk = new Disk { Hold = new ManualResetEventSlim(false) };
        (AccountRepository accounts, object world, CharacterRecord a, _) = World(disk);
        lock (world) a.Money = 42;
        Task<bool> flush = Task.Run(() => { lock (world) return accounts.Flush(); });
        Assert.True(disk.Writing.Wait(TimeSpan.FromSeconds(10)));
        Assert.False(flush.Wait(300), "the save returned before the disk was written");
        disk.Hold.Set();
        Assert.True(flush.Wait(TimeSpan.FromSeconds(10)) && flush.Result);
        Assert.Equal(42, Money(disk.Last, "itsavea"));
    }

    [Fact]
    public void A_change_made_after_the_copy_does_not_count_as_written_by_it()
    {
        var disk = new Disk();
        (AccountRepository accounts, object world, CharacterRecord a, _) = World(disk);
        AccountRepository.Snapshot copy;
        long taken;
        lock (world)
        {
            copy = accounts.Capture();
            a.Money = 9; // after the copy, as an article picked up from the ground
            taken = accounts.Captures;
        }
        Assert.True(accounts.Write(copy));
        Assert.False(accounts.Writes > taken, "a write of an earlier copy counted the later change as saved");
        lock (world) Assert.True(accounts.Flush());
        Assert.True(accounts.Writes > taken);
    }
}