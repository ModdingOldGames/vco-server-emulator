using System.Text;
using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;

namespace OpenVCO.ContentGen;

/// <summary>
/// The published research tables hold no text of the original game (docs/releasing-data.md): such a cell is the
/// <see cref="HiddenKey"/> of the text. A generator run reads the player's own 0.70 files and puts the text back. A text
/// that is not in the 0.70 files (a later game's own name) stays a hash: it matches nothing and is shown nowhere.
/// </summary>
public static class HiddenCells
{
    private static readonly Regex Token = new(Regex.Escape(HiddenKey.Prefix) + "[0-9a-f]{32}", RegexOptions.Compiled);
    private static string? _voyage;
    private static Dictionary<string, string>? _known;

    public static void Use(string voyage)
    {
        _voyage = voyage;
        _known = null;
    }

    public static bool Has(string text) => text.Contains(HiddenKey.Prefix, StringComparison.Ordinal);

    /// <summary>The cell with every hash the 0.70 files answer replaced by its text.</summary>
    public static string Reveal(string cell)
    {
        if (_voyage == null || !Has(cell)) return cell;
        _known ??= Known(new InstallText(_voyage));
        return Token.Replace(cell, m => _known.GetValueOrDefault(m.Value, m.Value));
    }

    /// <summary>Hash to text: the install's texts, its names and the pieces of its hover texts.</summary>
    internal static Dictionary<string, string> Known(InstallText install)
    {
        var known = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string text in install.EnglishTexts().Concat(install.Names("ini", false).Values).Concat(I18nTables.HoverFiles.SelectMany(install.HoverPieces)))
            foreach (string form in new[] { text, text.Trim(), Translator.Collapse(text), Regex.Replace(text, @"\s*\(Limit\s*\d+\)\s*$", "").Trim() })
            {
                if (form.Length == 0) continue;
                string hash = HiddenKey.Of(form);
                if (!known.TryAdd(hash, form) && known[hash] != form) throw new FormatException("hash collision: \"" + known[hash] + "\" and \"" + form + "\"");
            }
        return known;
    }
}
