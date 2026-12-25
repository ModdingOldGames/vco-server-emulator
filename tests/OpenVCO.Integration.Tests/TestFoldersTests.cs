using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace OpenVCO.Integration.Tests;

/// <summary>The clean-up of the tests' own scratch folders (TestFolders): after a test without a failure, and only what it made.</summary>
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
}
