using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Data;

/// <summary>Plain English captions for the NPC menu and journal. Navigation and item IDs stay in the data.</summary>
public static class JournalMarkup
{
    // NewTask.idres sometimes omits a slash, leaves out the object key, or spells the command "AskGo toObj".
    private static readonly Regex Link = new(@"\\?LAskGo\s*ToObj\s+\S+\s+[^#\s]*#(.*?)\\?E\\#", RegexOptions.IgnoreCase);
    private static readonly Regex Item = new(@"\\LShowItem\s+([^#\s]+?)(?:\.ini)?#(.*?)\\E\\#\s*(\d+)?");
    private static readonly Regex Colour = new(@"\\1c\d+#?");

    public static string Plain(string text)
    {
        if (text.Contains("AskGo", StringComparison.OrdinalIgnoreCase))
        {
            text = Link.Replace(text, m => " " + m.Groups[1].Value.Trim() + " ");
            // Some links and the following sentence both contain the same full stop.
            text = Regex.Replace(text, @"\.(?:\s*\.)?(?=[A-Z][a-z])", ". ");
        }
        if (text.Contains('\\'))
        {
            text = Item.Replace(text, m => m.Groups[2].Value + (m.Groups[3].Success ? " " + m.Groups[3].Value : ""));
            // A colour change may be the only separator between words (e.g. task 5060300).
            text = Colour.Replace(text, " ").Replace("\\n", " ").Replace("\\L", "").Replace("\\E", "").Replace("\\#", "");
            text = Regex.Replace(text, @"\\(?=[A-Z][a-z])", " ");
        }
        // a colour code that lost its backslash in the English file (task.ini 4090100, 5280400 "antiquaries 1c1# there")
        text = Regex.Replace(text, @"(?<![\w\\])1c\d+#", " ");
        text = Regex.Replace(text.Replace('\u0003', ' '), @"\s+([,.;?!:])", "$1");
        return Regex.Replace(text, @"\s+", " ").Trim();
    }
}
