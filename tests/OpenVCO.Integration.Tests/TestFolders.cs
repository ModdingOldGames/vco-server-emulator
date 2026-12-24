using System.Collections.Concurrent;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestFramework("OpenVCO.Integration.Tests.CleaningTestFramework", "OpenVCO.Integration.Tests")]

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The scratch folders of this test run (accounts, guilds, server logs; a full run leaves gigabytes of them). Every test takes
/// its folder from here. When the run ends and no test of it failed, the folders it made itself are deleted; after a failure,
/// a crash or a hang they all stay, because the server log in them says what happened. OPENVCO_KEEP_TEST_FOLDERS=1 keeps them
/// always. Folders of other runs are never touched.
/// </summary>
public static class TestFolders
{
    private static readonly ConcurrentBag<string> Made = [];

    /// <summary>A new path "openvco-KIND-xxxxxxxx" in the temp folder (not created yet), a file's with an extension.</summary>
    public static string New(string kind, string extension = "")
    {
        string path = Path.Combine(Path.GetTempPath(), $"openvco-{kind}-{Guid.NewGuid().ToString("N")[..8]}{extension}");
        if (Path.Exists(path)) return New(kind, extension);
        Made.Add(path);
        return path;
    }

    /// <summary>The end of the run: deletes what it made unless a test failed.</summary>
    internal static void RunEnded(bool failed)
    {
        if (failed || Environment.GetEnvironmentVariable("OPENVCO_KEEP_TEST_FOLDERS") == "1") return;
        Delete(Made);
    }

    internal static void Delete(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            // a server that has just stopped may hold its log a moment longer; what still cannot be deleted stays
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                    else if (File.Exists(path)) File.Delete(path);
                    break;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(100);
                }
            }
        }
    }
}

/// <summary>xUnit's own framework, telling TestFolders at the end whether a test of the run failed.</summary>
public sealed class CleaningTestFramework(IMessageSink diagnostics) : XunitTestFramework(diagnostics)
{
    protected override ITestFrameworkExecutor CreateExecutor(System.Reflection.AssemblyName assemblyName)
        => new Executor(assemblyName, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(System.Reflection.AssemblyName assemblyName, ISourceInformationProvider sources, IMessageSink diagnostics)
        : XunitTestFrameworkExecutor(assemblyName, sources, diagnostics)
    {
        protected override void RunTestCases(IEnumerable<IXunitTestCase> testCases, IMessageSink executionMessageSink, ITestFrameworkExecutionOptions executionOptions)
            => base.RunTestCases(testCases, new Watcher(executionMessageSink), executionOptions);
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
