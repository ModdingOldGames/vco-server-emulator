using OpenVCO.Protocol;

namespace VoyageCentury.Core.Commands;

/// <summary>What a player typed, as it stands in a command.</summary>
public static class TypedText
{
    /// <summary>
    /// The text as he typed it: 0x03 joins its words, and letters beyond Latin-1 (Turkish, Chinese) come as UTF-8 bytes,
    /// one per character (docs/i18n.md "On the wire"). Trimmed only after decoding, because the last byte of a letter can
    /// look like a space (0x85, 0xA0). Bytes that are no UTF-8 stay as they are.
    /// </summary>
    public static string Of(IEnumerable<string> words) => WireText.Decode(string.Join(' ', words).Replace('\u0003', ' ')).Trim();

    /// <summary>The first <paramref name="most"/> letters; a letter of two characters or its mark is not cut off.</summary>
    public static string Cut(string text, int most)
    {
        if (text.Length <= most) return text;
        int end = most;
        while (end > 0 && (char.IsLowSurrogate(text[end]) || char.GetUnicodeCategory(text[end]) == System.Globalization.UnicodeCategory.NonSpacingMark)) end--;
        return text[..end];
    }

    /// <summary>A letter a name may hold: none that cannot be seen, and no space unless <paramref name="spaces"/>.</summary>
    public static bool InName(char letter, bool spaces) => !char.IsControl(letter) && (letter == ' ' ? spaces : !char.IsWhiteSpace(letter));
}
