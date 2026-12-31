using System.Collections.Concurrent;
using VoyageCentury.Core.Logging;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestFramework("OpenVCO.Integration.Tests.CleaningTestFramework", "OpenVCO.Integration.Tests")]

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The scratch folders of this test run (accounts, guilds, server logs; a full run leaves gigabytes of them). Every test takes
/// its folder from here. The folders of a test that passed are deleted a few seconds after it; those of a failed test stay,
/// because the server log in them says what happened. Folders made outside a test (the shared server's) go at the end of the
/// run when no test failed. After a crash or a stop only the folders in use at that moment are left.
/// The shared server traces every packet (up to a gigabyte in a run): its log starts afresh between two tests once it is over
/// SharedLogBytes, and a failed test's part is set aside as emulator-failed-N-NAME.log (SharedLogAfter).
/// OPENVCO_KEEP_TEST_FOLDERS=1 keeps them all. Only the exact paths handed out here are deleted, never by pattern.
/// </summary>
public static class TestFolders
{
    /// <summary>Made outside a test: deleted at the end of the run, unless a test failed.</summary>
    private static readonly ConcurrentBag<string> Made = [];
    /// <summary>Passed tests' folders, to be deleted. Not at once: a server that has just stopped still saves for a moment, and
    /// a save into a vanished folder is an ERROR in the log other tests read.</summary>
    private static readonly ConcurrentQueue<(string Path, long From)> Done = new();
    internal const int WaitMilliseconds = 10_000;
    /// <summary>What the running test made; it flows with the test, so tests running side by side keep apart.</summary>
    private static readonly AsyncLocal<ConcurrentBag<string>?> OfTest = new();

    private static bool KeepAll => Environment.GetEnvironmentVariable("OPENVCO_KEEP_TEST_FOLDERS") == "1";

    /// <summary>A new path "openvco-KIND-xxxxxxxx" in the temp folder (not created yet), a file's with an extension.</summary>
    public static string New(string kind, string extension = "")
    {
        string path = Path.Combine(Path.GetTempPath(), $"openvco-{kind}-{Guid.NewGuid().ToString("N")[..8]}{extension}");
        if (Path.Exists(path)) return New(kind, extension);
        (OfTest.Value ?? Made).Add(path);
        return path;
    }

    /// <summary>Runs one test; when it passed, what it made is to be deleted. Deletes what earlier tests left for that.</summary>
    internal static async Task<T> PerTestAsync<T>(Func<Task<T>> test, Func<T, bool> failed, int wait = WaitMilliseconds)
    {
        ConcurrentBag<string> own = [];
        OfTest.Value = own;
        T result = await test();
        if (KeepAll) return result;
        if (!failed(result))
            foreach (string path in own) Done.Enqueue((path, Environment.TickCount64 + wait));
        DeleteDone(Environment.TickCount64);
        return result;
    }

    /// <summary>The shared server's log file (ServerFixture), null before it runs.</summary>
    internal static string? SharedLog { get; set; }
    internal const long SharedLogBytes = 32L * 1024 * 1024;
    private static int _failedLogs;

    /// <summary>
    /// After a test of the shared server's collection (they run one after another): a failed one's log is set aside under its
    /// name, with what came just before it; after a passed one a log over the limit is dropped. The server writes on in a new
    /// file. So a stopped run leaves at most the limit and one test's part, too.
    /// </summary>
    internal static void SharedLogAfter(string? path, string test, bool failed, long limit = SharedLogBytes)
    {
        if (KeepAll || path == null || !string.Equals(Log.FilePath, path, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            if (!File.Exists(path) || !failed && new FileInfo(path).Length <= limit) return;
            string name = string.Concat(test.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.'));
            string aside = Path.Combine(Path.GetDirectoryName(path)!, failed ? $"emulator-failed-{Interlocked.Increment(ref _failedLogs)}-{name[..Math.Min(80, name.Length)]}.log" : "emulator-passed.log");
            File.Move(path, aside, overwrite: true); // the open writer follows its file until Open below
            Log.Open(path);
            if (!failed) File.Delete(aside);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // a reader still holds it: the log simply goes on, the next test tries again
        }
    }

    /// <summary>Deletes the passed tests' folders whose wait is over at this time; what is still held is tried again later.</summary>
    internal static void DeleteDone(long now)
    {
        for (int left = Done.Count; left > 0 && Done.TryDequeue(out var next); left--)
            if (next.From > now || Delete([next.Path], attempts: 1).Count > 0) Done.Enqueue(next);
    }

    /// <summary>The end of the run: deletes what it made unless a test failed.</summary>
    internal static void RunEnded(bool failed)
    {
        if (KeepAll) return;
        Delete(Done.Select(d => d.Path));
        if (!failed) Delete(Made);
    }

    /// <summary>Deletes exactly these folders and files; returns what could not be deleted.</summary>
    internal static List<string> Delete(IEnumerable<string> paths, int attempts = 5)
    {
        List<string> held = [];
        foreach (string path in paths)
        {
            // a server that has just stopped may hold its log a moment longer; what still cannot be deleted stays
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                    else if (File.Exists(path)) File.Delete(path);
                    break;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    if (attempt + 1 < attempts) Thread.Sleep(100);
                }
            }
            if (Path.Exists(path)) held.Add(path);
        }
        return held;
    }
}

/// <summary>xUnit's own framework, cleaning up after every test and telling TestFolders at the end whether one failed.</summary>
public sealed class CleaningTestFramework(IMessageSink diagnostics) : XunitTestFramework(diagnostics)
{
    protected override ITestFrameworkExecutor CreateExecutor(System.Reflection.AssemblyName assemblyName)
        => new Executor(assemblyName, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(System.Reflection.AssemblyName assemblyName, ISourceInformationProvider sources, IMessageSink diagnostics)
        : XunitTestFrameworkExecutor(assemblyName, sources, diagnostics)
    {
        protected override void RunTestCases(IEnumerable<IXunitTestCase> testCases, IMessageSink executionMessageSink, ITestFrameworkExecutionOptions executionOptions)
            => base.RunTestCases(testCases.Select(IXunitTestCase (test) => new CleaningTestCase(test)).ToList(), new Watcher(executionMessageSink), executionOptions);
    }

    /// <summary>A test case that takes its scratch folders with it when it passes; all else is the wrapped case's.</summary>
    private sealed class CleaningTestCase(IXunitTestCase inner) : Xunit.LongLivedMarshalByRefObject, IXunitTestCase
    {
        public async Task<RunSummary> RunAsync(IMessageSink diagnosticMessageSink, IMessageBus messageBus, object[] constructorArguments, ExceptionAggregator aggregator, CancellationTokenSource cancellationTokenSource)
        {
            RunSummary summary = await TestFolders.PerTestAsync(() => inner.RunAsync(diagnosticMessageSink, messageBus, constructorArguments, aggregator, cancellationTokenSource), summary => summary.Failed > 0);
            if (inner.TestMethod.TestClass.TestCollection.DisplayName == "server")
                TestFolders.SharedLogAfter(TestFolders.SharedLog, inner.TestMethod.TestClass.Class.Name.Split('.')[^1] + "." + inner.TestMethod.Method.Name, summary.Failed > 0);
            return summary;
        }

        /// <summary>Asked for by xUnit's analyzer; the wrapper is made for a run and never sent anywhere itself.</summary>
        public CleaningTestCase() : this(null!) { }

        public Exception InitializationException => inner.InitializationException;
        public IMethodInfo Method => inner.Method;
        public int Timeout => inner.Timeout;
        public string DisplayName => inner.DisplayName;
        public string SkipReason => inner.SkipReason;
        public ISourceInformation SourceInformation { get => inner.SourceInformation; set => inner.SourceInformation = value; }
        public ITestMethod TestMethod => inner.TestMethod;
        public object[] TestMethodArguments => inner.TestMethodArguments;
        public Dictionary<string, List<string>> Traits => inner.Traits;
        public string UniqueID => inner.UniqueID;
        public void Deserialize(IXunitSerializationInfo info) => inner.Deserialize(info);
        public void Serialize(IXunitSerializationInfo info) => inner.Serialize(info);
    }

    internal sealed class Watcher(IMessageSink inner, Action<bool>? ended = null) : Xunit.LongLivedMarshalByRefObject, IMessageSink
    {
        private volatile bool _failed;

        public bool OnMessage(IMessageSinkMessage message)
        {
            // IFailureInformation: a failed test, a failed clean-up of a test, class, collection or the assembly, an error
            if (message is IFailureInformation) _failed = true;
            if (message is ITestAssemblyFinished) (ended ?? TestFolders.RunEnded)(_failed);
            return inner.OnMessage(message);
        }
    }
}
