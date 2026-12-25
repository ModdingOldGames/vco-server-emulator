using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenVCO.Formats;
using OpenVCO.Formats.I18n;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>Reads the client's INI and string files. English text uses 0x03 for spaces; it is turned back into spaces.</summary>
public sealed class ClientData
{
    public ClientData(string clientRoot)
    {
        Resources = new ResourceLocator(clientRoot);
        if (!Directory.Exists(System.IO.Path.Combine(Resources.ResourceRoot, "ini")))
            throw new ArgumentException($"not a client install (no resource/ini): {clientRoot}");
        Names = ReadNameList("UI/lang/china/mapped/namelist.idres");
    }

    public ResourceLocator Resources { get; }

    /// <summary>namelist.idres: string key (IDName00003353, NEW_001, ...) to English text.</summary>
    public Dictionary<string, string> Names { get; }

    public string? Name(string? key) => key != null && Names.TryGetValue(key.Trim(), out string? name) ? name : null;

    public string Path(string relative) => Resources.Find(relative) ?? throw new FileNotFoundException("client file missing: " + relative);

    public bool Exists(string relative) => Resources.Exists(relative);

    public IniFile Ini(string relative) => IniFile.Parse(Clean(File.ReadAllBytes(Path(relative))), null, true);

    public IEnumerable<string> Files(string relativeFolder, string pattern)
    {
        string? folder = Resources.Find(relativeFolder);
        return folder == null ? Array.Empty<string>() : Directory.EnumerateFiles(folder, pattern).OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
    }

    public static byte[] Clean(byte[] data)
    {
        var copy = (byte[])data.Clone();
        for (int i = 0; i < copy.Length; i++)
            if (copy[i] == 3) copy[i] = (byte)' ';
        string text = Encoding.Latin1.GetString(copy), ours = TextFixes.Apply(text);
        return ours == text ? copy : Encoding.Latin1.GetBytes(ours);
    }

    public static string Text(string? value) => TextFixes.Quotes((value ?? "").Replace('\u0003', ' ').Trim());

    private Dictionary<string, string> ReadNameList(string relative)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Exists(relative)) return names;
        string? section = null;
        foreach (string raw in Encoding.Latin1.GetString(Clean(File.ReadAllBytes(Path(relative)))).Split('\n'))
        {
            // Some section headers carry a trailing tab ("[DJ006657]\t": 66 in the 0.70 namelist, 3 in the beta's); without the
            // trim their names were lost and the section before took their text ("Evidence of Hunt" became "senior labor toolbox").
            string line = raw.TrimEnd('\r', '\t', ' ');
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1].Trim();
                continue;
            }
            if (section != null && line.StartsWith("name=", StringComparison.OrdinalIgnoreCase))
                names[section] = TextFixes.Quotes(line[5..].Trim());
        }
        return names;
    }
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Write(string path, object value)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(value, Options).Replace("\r\n", "\n") + "\n");
    }

    public static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options)
        ?? throw new FormatException("empty json: " + path);
}

/// <summary>Header written at the top of every generated file.</summary>
public sealed class GeneratedHeader
{
    public string Generator { get; set; } = "OpenVCO.ContentGen";
    public int Version { get; set; } = Generator_.Version;
    public string Client { get; set; } = DefaultClient;

    /// <summary>Client named in headers; set by Program from the detected install version.</summary>
    public static string DefaultClient { get; set; } = "Voyage Century Online 0.70 (Sept 2009)";
    public string Note { get; set; } = "Generated file: do not edit. Hand-made data/game/*.json wins on conflicts. See docs/content-sources.md.";
    public List<string> Sources { get; set; } = new();
}

internal static class Generator_
{
    public const int Version = 1;
}
