using OpenVCO.Formats.I18n;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The note beside an answer on the road, in the player's language: the odds in the first line, what may come of it in the lines under it
/// (the client puts the first at the end of the row and the others below the words). It is put together from translated pieces and
/// marked as finished: looked up as one text, "Bare Hand 31 against 1: 95 %" and a sentence behind it came out half English.
/// </summary>
public static class OverlandNote
{
    public static string Odds(Translator text, string who, string skill, int have, int needed, int percent, IEnumerable<string> said)
    {
        string note = Fill(text, "{0} {1} against {2}: {3} %", text.Translate(skill), have, needed, percent);
        if (who.Length > 0) note = Fill(text, "{0} tries, {1}", who, note);
        return string.Join(text.Language == "zh" ? "，" : ", ", said.Prepend(note));
    }

    public static string Whole(Translator text, string first, IEnumerable<string> hints)
    {
        string note = string.Join("\n", hints.Select(h => text.Translate(h)).Prepend(first).Where(t => t.Length > 0));
        return text.IsEnglish || note.Length == 0 ? note : Translator.AsItIs + note;
    }

    private static string Fill(Translator text, string template, params object[] with)
        => string.Format(System.Globalization.CultureInfo.InvariantCulture, text.TemplateText(template) ?? template, with);
}
