using System.Reflection;

namespace VoyageCentury.Core.Hosting;

/// <summary>
/// The server's version as the build stamped it: the release packaging (Installer/release.py in the client's publication
/// repo) publishes with -p:Version=0.1.0-rc10, and the .NET SDK appends the git commit ("0.1.0-rc10+d8b2e9d..."). A plain
/// dotnet build/run has no release version and reads "dev" + the commit. Shown on the console at start and by /version.
/// </summary>
public static class ServerVersion
{
    private static readonly (string Version, string Commit) Parts = Read(
        (Assembly.GetEntryAssembly() ?? typeof(ServerVersion).Assembly).GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>The release version (0.1.0-rc10), or "dev" for a build without one.</summary>
    public static string Version => Parts.Version;

    /// <summary>The short git commit the server was built from ("" when unknown).</summary>
    public static string Commit => Parts.Commit;

    /// <summary>"0.1.0-rc10 (d8b2e9d)", "dev d8b2e9d".</summary>
    public static string Text => Parts.Version == "dev"
        ? (Parts.Commit.Length > 0 ? "dev " + Parts.Commit : "dev")
        : Parts.Version + (Parts.Commit.Length > 0 ? " (" + Parts.Commit + ")" : "");

    /// <summary>Splits an informational version ("1.2.3-rc1+sha"); the SDK default 1.0.0 counts as a dev build.</summary>
    public static (string Version, string Commit) Read(string? informational)
    {
        string text = informational?.Trim() ?? "";
        int plus = text.IndexOf('+');
        string version = plus >= 0 ? text[..plus] : text;
        string commit = plus >= 0 ? text[(plus + 1)..] : "";
        if (commit.Length > 7) commit = commit[..7];
        if (version.Length == 0 || version == "1.0.0" || version.StartsWith("0.0.0", StringComparison.Ordinal)) version = "dev";
        return (version, commit);
    }
}
