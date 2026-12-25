using OpenVCO.Protocol;

namespace VoyageCentury.Core.Commands;

/// <summary>Words a player typed into a search box, as they stand in a command.</summary>
public static class TypedText
{
    /// <summary>
    /// The text as he typed it: 0x03 joins its words, and letters beyond Latin-1 (Turkish, Chinese) come as UTF-8 bytes,
    /// one per character (docs/i18n.md "On the wire"). Trimmed only after decoding, because the last byte of a letter can
    /// look like a space (0x85, 0xA0). Bytes that are no UTF-8 stay as they are.
    /// </summary>
    public static string Of(IEnumerable<string> words) => WireText.Decode(string.Join(' ', words).Replace('\u0003', ' ')).Trim();
}
