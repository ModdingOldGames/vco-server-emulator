using OpenVCO.Formats;

namespace OpenVCO.Formats.Tests;

/// <summary>Locates the original client install: $VCO_CLIENT_PATH, else the developer default (beta 1.21). Inside
/// <see cref="Use070"/> the 0.70 (2009) install is used instead: $VCO_CLIENT_PATH_070, else its developer default.</summary>
public static class ClientInstall
{
    public const string DefaultPath = @"C:\Games\Voyage Century Online\voyage";
    public const string DefaultPath070 = @"C:\Games\Voyage Century Online 0.70\voyage";

    private static readonly AsyncLocal<string?> Override = new();

    public static string Path070 => Environment.GetEnvironmentVariable("VCO_CLIENT_PATH_070") is { Length: > 0 } env ? env : DefaultPath070;

    public static bool Available070 => Directory.Exists(System.IO.Path.Combine(Path070, "resource"));

    /// <summary>Runs the calls inside the returned scope against the 0.70 install (flows with the async context).</summary>
    public static IDisposable Use070()
    {
        string? previous = Override.Value;
        Override.Value = Path070;
        return new Restore(previous);
    }

    private sealed class Restore : IDisposable
    {
        private readonly string? _previous;
        public Restore(string? previous) => _previous = previous;
        public void Dispose() => Override.Value = _previous;
    }

    public static string Path => Override.Value
        ?? (Environment.GetEnvironmentVariable("VCO_CLIENT_PATH") is { Length: > 0 } env ? env : DefaultPath);

    public static bool Available => Directory.Exists(System.IO.Path.Combine(Path, "resource"));

    public static ResourceLocator Locator => new(Path);

    public static string Resource(string relative) =>
        Locator.Find(relative) ?? throw new FileNotFoundException("client resource missing: " + relative);

    public static IEnumerable<string> Files070(string extension) =>
        Directory.EnumerateFiles(System.IO.Path.Combine(Path070, "resource"), "*" + extension, SearchOption.AllDirectories)
            .Where(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<string> Files(string extension) =>
        Directory.EnumerateFiles(System.IO.Path.Combine(Path, "resource"), "*" + extension, SearchOption.AllDirectories)
            .Where(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A fact that is skipped when the client install is not present.</summary>
public sealed class ClientFactAttribute : FactAttribute
{
    public ClientFactAttribute()
    {
        if (!ClientInstall.Available) Skip = "Client install not found (set VCO_CLIENT_PATH).";
    }
}

/// <summary>A fact that is skipped when the 0.70 client install is not present.</summary>
public sealed class Client070FactAttribute : FactAttribute
{
    public Client070FactAttribute()
    {
        if (!ClientInstall.Available070) Skip = "0.70 client install not found (set VCO_CLIENT_PATH_070).";
    }
}
