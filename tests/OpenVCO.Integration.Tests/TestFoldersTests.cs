using VoyageCentury.Core.Logging;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace OpenVCO.Integration.Tests;

/// <summary>The clean-up of the tests' own scratch folders (TestFolders): after a test without a failure, and only what it made.</summary>
[Collection("server")] // one test swaps the program-wide log file for a moment
public sealed class TestFoldersTests
{
    private sealed class Sink : Xunit.LongLivedMarshalByRefObject, IMessageSink
    {
        public bool OnMessage(IMessageSinkMessage message) => true;
    }

    private sealed class Failure : Xunit.LongLivedMarshalByRefObject, IMessageSinkMessage, IFailureInformation
    {
        public string[] ExceptionTypes => [];
        public string[] Messages => [];
        public string[] StackTraces => [];
        public int[] ExceptionParentIndices => [];
    }

    private sealed class Other : Xunit.LongLivedMarshalByRefObject, IMessageSinkMessage;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_end_of_a_run_says_whether_a_test_failed(bool fails)
    {
        bool? failed = null;
        var watcher = new CleaningTestFramework.Watcher(new Sink(), f => failed = f);
        watcher.OnMessage(new Other());
        if (fails) watcher.OnMessage(new Failure());
        Assert.Null(failed);
        watcher.OnMessage(new TestAssemblyFinished([], null, 0, 0, 0, 0));
        Assert.Equal(fails, failed);
    }

    [Fact]
    public async Task A_passed_test_takes_its_folders_with_it_and_a_failed_one_leaves_them()
    {
        static async Task<(string Folder, string File, bool Failed)> RunAsync(bool fail)
        {
            string folder = TestFolders.New("folders");
            await Task.Yield(); // the folder still belongs to this test after a change of thread
            string second = TestFolders.New("folders", ".json");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "emulator.log"), "log");
            File.WriteAllText(second, "{}");
            return (folder, second, fail);
        }
        if (Environment.GetEnvironmentVariable("OPENVCO_KEEP_TEST_FOLDERS") == "1") return;
        string mine = TestFolders.New("folders");
        Directory.CreateDirectory(mine);
        var passing = TestFolders.PerTestAsync(() => RunAsync(false), r => r.Failed, wait: 0);
        var recent = TestFolders.PerTestAsync(() => RunAsync(false), r => r.Failed);
        var failing = TestFolders.PerTestAsync(() => RunAsync(true), r => r.Failed);
        var passed = await passing;
        var failed = await failing;
        Assert.True(Directory.Exists((await recent).Folder)); // its server may still be saving
        Assert.False(Directory.Exists(passed.Folder));
        Assert.False(File.Exists(passed.File));
        Assert.True(File.Exists(Path.Combine(failed.Folder, "emulator.log")));
        Assert.True(File.Exists(failed.File));
        Assert.True(Directory.Exists(mine));
        TestFolders.Delete([failed.Folder, failed.File]);
    }

    [Fact]
    public void Only_the_folders_and_files_named_are_deleted()
    {
        string folder = TestFolders.New("folders"), file = TestFolders.New("folders", ".json"), other = TestFolders.New("folders"), missing = TestFolders.New("folders");
        Assert.Equal(4, new[] { folder, file, other, missing }.Distinct().Count());
        foreach (string made in new[] { folder, other })
        {
            Directory.CreateDirectory(Path.Combine(made, "sub"));
            File.WriteAllText(Path.Combine(made, "sub", "emulator.log"), "log");
        }
        File.WriteAllText(file, "{}");
        TestFolders.Delete([folder, file, missing]);
        Assert.False(Directory.Exists(folder));
        Assert.False(File.Exists(file));
        Assert.True(File.Exists(Path.Combine(other, "sub", "emulator.log")));
    }

    [Fact]
    public void The_shared_log_starts_afresh_when_large_and_a_failed_tests_part_is_set_aside()
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_KEEP_TEST_FOLDERS") == "1") return;
        string? previous = Log.FilePath;
        LogLevel level = Log.FileLevel;
        string folder = TestFolders.New("folders"), path = Path.Combine(folder, "emulator.log");
        try
        {
            Log.FileLevel = LogLevel.Debug;
            Log.Open(path);
            Log.Debug("Test", "first");
            TestFolders.SharedLogAfter(path, "Class.Passed", failed: false, limit: 1000);
            Assert.Contains("first", Read(path)); // small: it goes on
            Log.Debug("Test", new string('x', 2000));
            TestFolders.SharedLogAfter(path, "Class.Passed", failed: false, limit: 1000);
            Assert.Equal("", Read(path));
            Assert.Single(Directory.GetFiles(folder));
            Log.Debug("Test", "second");
            TestFolders.SharedLogAfter(path, "Class.Failed(a: 1)", failed: true, limit: 1000);
            Log.Debug("Test", "third");
            string kept = Assert.Single(Directory.GetFiles(folder, "emulator-failed-*"));
            Assert.EndsWith("-Class.Faileda1.log", kept);
            Assert.Contains("second", Read(kept));
            Assert.Contains("third", Read(path));
            Assert.DoesNotContain("second", Read(path));
            // another server's log is left alone
            TestFolders.SharedLogAfter(Path.Combine(folder, "other.log"), "Class.Failed", failed: true);
            Assert.Equal(2, Directory.GetFiles(folder).Length);
        }
        finally
        {
            Log.Open(previous);
            Log.FileLevel = level;
        }

        static string Read(string file)
        {
            using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return reader.ReadToEnd();
        }
    }
}
