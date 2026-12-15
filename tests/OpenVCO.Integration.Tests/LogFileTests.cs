using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The log file: level filter, packet dumps kept out, no file for an empty path or NUL, rotation at MaxFileMB, and a
/// path that cannot be opened (a warning, never an exception).</summary>
[Collection("server")] // Log is static: run beside the fixture's tests, not across them
public sealed class LogFileTests : IDisposable
{
    private readonly string _work = Path.Combine(Path.GetTempPath(), "openvco-log-" + Guid.NewGuid().ToString("N")[..8]);

    public LogFileTests() => Directory.CreateDirectory(_work);

    public void Dispose()
    {
        try { Directory.Delete(_work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("NUL")]
    [InlineData("nul")]
    [InlineData("logs/NUL")]
    [InlineData("/dev/null")]
    public void Empty_or_null_device_path_means_no_file(string? path)
    {
        var settings = new LoggingSettings { File = path };
        Assert.False(settings.FileOn);
        Assert.Null(LogFile.TryOpen(path, 0, message => throw new Xunit.Sdk.XunitException("warned: " + message)));
    }

    [Fact]
    public void Legacy_FileEnabled_false_still_turns_the_file_off()
    {
        Assert.True(new LoggingSettings().FileOn);
        Assert.False(new LoggingSettings { FileEnabled = false }.FileOn);
        Assert.True(new LoggingSettings { FileEnabled = true }.FileOn);
    }

    [Fact]
    public void File_rotates_to_dot_1_at_the_limit_and_keeps_one_old_file()
    {
        string path = Path.Combine(_work, "sub", "emulator.log");
        using LogFile file = LogFile.TryOpen(path, 1000)!;
        Assert.NotNull(file);
        string line = new('a', 99); // 100 bytes or so with the newline
        for (int i = 0; i < 25; i++) file.WriteLine(line + (i % 10));
        Assert.True(File.Exists(path + ".1"));
        Assert.True(new FileInfo(path + ".1").Length >= 1000);
        Assert.True(new FileInfo(path).Length < 1000);
        // A third generation replaces the .1, no .2 appears.
        for (int i = 0; i < 25; i++) file.WriteLine(line + "b");
        Assert.False(File.Exists(path + ".2"));
        Assert.True(new FileInfo(path).Length < 1000);
    }

    [Fact]
    public void An_existing_file_over_the_limit_is_rotated_when_opened()
    {
        string path = Path.Combine(_work, "big.log");
        File.WriteAllText(path, new string('x', 5000));
        using (LogFile file = LogFile.TryOpen(path, 1000)!) file.WriteLine("fresh");
        Assert.Equal(5000, new FileInfo(path + ".1").Length);
        Assert.Equal("fresh", File.ReadAllText(path).Trim());
    }

    [Fact]
    public void No_limit_never_rotates()
    {
        string path = Path.Combine(_work, "nolimit.log");
        using (LogFile file = LogFile.TryOpen(path, 0)!)
            for (int i = 0; i < 200; i++) file.WriteLine(new string('z', 100));
        Assert.False(File.Exists(path + ".1"));
        Assert.True(new FileInfo(path).Length > 20000);
    }

    [Fact]
    public void A_path_that_cannot_be_opened_warns_and_gives_no_file()
    {
        // A directory where the file should be: opening it fails.
        string path = Path.Combine(_work, "adir");
        Directory.CreateDirectory(path);
        var warnings = new List<string>();
        Assert.Null(LogFile.TryOpen(path, 0, warnings.Add));
        Assert.Single(warnings);
        Assert.Contains("continuing without a log file", warnings[0]);
    }

    [Fact]
    public void FileLevel_and_PacketsToFile_decide_what_reaches_the_file()
    {
        (string? path, LogLevel level, bool packets, long max) previous = (Log.FilePath, Log.FileLevel, Log.PacketsToFile, Log.MaxFileBytes);
        LogLevel console = Log.ConsoleLevel;
        string file = Path.Combine(_work, "levels.log");
        try
        {
            Log.ConsoleLevel = LogLevel.Error;
            Log.FileLevel = LogLevel.Info;
            Log.PacketsToFile = false;
            Log.MaxFileBytes = 0;
            Log.Open(file);
            Log.Debug("T", "debug-line-1");
            Log.Info("T", "info-line-1");
            Log.Warn("T", "warn-line-1");
            Log.Packet("T", "IN", new byte[] { 0x34, 0x12, 0x01 }, "packet-line-1");
            Log.FileLevel = LogLevel.Warn;
            Log.PacketsToFile = true;
            Log.Info("T", "info-line-2");
            Log.Packet("T", "IN", new byte[] { 0x34, 0x12, 0x01 }, "packet-line-2");
            Log.Open(null);
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("debug-line-1", text);
            Assert.Contains("info-line-1", text);
            Assert.Contains("warn-line-1", text);
            Assert.DoesNotContain("packet-line-1", text);
            Assert.DoesNotContain("info-line-2", text);
            Assert.Contains("packet-line-2", text);
            Assert.Contains("id=0x1234", text);
        }
        finally
        {
            Log.ConsoleLevel = console;
            (Log.FileLevel, Log.PacketsToFile, Log.MaxFileBytes) = (previous.level, previous.packets, previous.max);
            Log.Open(previous.path);
        }
    }

    [Fact]
    public void Open_with_an_unusable_path_does_not_throw()
    {
        (string? path, long max) previous = (Log.FilePath, Log.MaxFileBytes);
        LogLevel console = Log.ConsoleLevel;
        string dir = Path.Combine(_work, "isadir");
        Directory.CreateDirectory(dir);
        try
        {
            Log.ConsoleLevel = LogLevel.Error;
            Log.Open(dir);
            Assert.Null(Log.FilePath);
            Log.Info("T", "still logging to the console only");
        }
        finally
        {
            Log.ConsoleLevel = console;
            Log.MaxFileBytes = previous.max;
            Log.Open(previous.path);
        }
    }
}
