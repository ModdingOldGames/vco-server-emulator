using System.Text.Json;
using System.Text.Json.Serialization;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Reads texts typed by players from a save. Up to 0.2.0 letters beyond Latin-1 (Turkish, Chinese) were kept as their UTF-8
/// bytes, one per character; now they are kept as letters. Reading turns the old form into the new one, so a guild with
/// such a name is still found by it.
/// </summary>
public sealed class SavedText : JsonConverter<string>
{
    /// <summary>For the files that hold typed text: accounts, guilds, fleets, colonies.</summary>
    public static readonly JsonSerializerOptions Json = Options();

    private static JsonSerializerOptions Options()
    {
        var options = new JsonSerializerOptions(EmulatorSettings.Json);
        options.Converters.Add(new SavedText());
        return options;
    }

    public override string? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        => reader.GetString() is { } text ? WireText.Decode(text) : null;

    public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => WireText.Decode(reader.GetString() ?? "");

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);

    public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WritePropertyName(value);
}
