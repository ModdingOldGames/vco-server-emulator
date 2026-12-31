using System.Text;
using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;

namespace VoyageCentury.Core.Localization;

/// <summary>
/// One line of a Codex page or list in another language. Such a line is put together from names, links and numbers
/// ("[[npc:20192|Yusuf, Blacksmith]] - Alexandria (1,300 silver)"), so the tables know its parts, not the line. The
/// general look-up (Translator) then fitted loose templates over it and left it English or half translated. Here the links
/// are set aside, and the line is looked up with a hole for every number and link, then part by part.
/// </summary>
public static class CodexText
{
    private const char First = '\uE000';

    private static readonly Regex LinkMark = new(@"\[\[(\w+):([^|\]]+)\|([^\]]*)\]\]", RegexOptions.CultureInvariant);

    /// <summary>What stands in a hole: a list of links with their amounts ("2 x [[..]], [[..]]"), or a number.</summary>
    private static readonly Regex Value = new(@"(?:\d[\d,.]* x )?[\uE000-\uF8FF](?:, (?:\d[\d,.]* x )?[\uE000-\uF8FF])*|\d+(?:[.,]\d+)*", RegexOptions.CultureInvariant);
    private static readonly Regex Hole = new(@"\{(\d+)\}", RegexOptions.CultureInvariant);

    /// <summary>Beginnings of a line whose rest is a name or a list: "Defeat {0}" is one entry of the tables.</summary>
    private static readonly Regex Opening = new("^(Defeat|Bring me|Bring|About the|Talk to|Travel to|Learn|Reach|Dig up|Discover and authenticate|Board and take|finish one of|finish|Before:|Next:|title:|one of:|recipe:|Recipe:|Food:|Whistle:|Manual:|Go to the pet merchant in|Go to|Hear|Go on the expedition|Sign on with a company:) (.+)$",
        RegexOptions.CultureInvariant);

    private static readonly Regex Counted = new(@"^(\d[\d,.]*(?: x)? |x)(.+)$", RegexOptions.CultureInvariant);

    private static readonly Regex Times = new(@"^x\d+$", RegexOptions.CultureInvariant);
    private static readonly Regex Ranked = new(@"^(.+?) (\d[\d,]*(?:-\d+)?)$", RegexOptions.CultureInvariant);                  // "Foundry 12"
    private static readonly Regex Experience = new(@"^(\d[\d,.]*) (.+) EXP$", RegexOptions.CultureInvariant);
    private static readonly Regex Person = new(@"^(\p{Lu}[\p{L}.'-]*(?: \p{Lu}[\p{L}.'-]*){0,3}) the (.+)$", RegexOptions.CultureInvariant);              // "Ivar the Dockmaster"

    private static readonly string[] Separators = [" · ", " - ", "; ", ", ", " (", ": ", ")"];

    public static string Line(string line, Translator text)
    {
        if (text.IsEnglish || !HasLetters(line)) return line;
        if (Known(line, text) is { } known) return known;
        if (Sentences(line, text) is { } sentences) return sentences;
        var links = new List<string>();
        string bare = Bare(line, text, links);
        // a sentence with names in it ("During {0}: a reward from {1}"), when its parts alone are not known
        if (!Part(bare, text, 0, out string done) && !bare.Contains(" · ", StringComparison.Ordinal) && !Opening.IsMatch(line)
            && text.TryTranslate(bare, out string sentence) && Enumerable.Range(0, links.Count).All(i => sentence.Contains((char)(First + i))))
            done = sentence;
        return Filled(done, links);
    }

    private static string? Known(string line, Translator text) => text.Exact(line) ?? HoverText.Translate(text, line, _ => "");

    /// <summary>A skill's description: the game's file has its sentences one by one, a line of the Codex has them end to end,
    /// often without the blank between them ("... attack damagesThe launching possibility ..."). The longest known piece
    /// first; null when one is not known.</summary>
    private static string? Sentences(string line, Translator text)
    {
        string[] pieces = Seam.Split(line);
        if (pieces.Length < 2) return null;
        var done = new List<string>();
        for (int i = 0; i < pieces.Length;)
        {
            int end = pieces.Length;
            string? known = null;
            for (; end > i; end--)
                if ((known = Known(string.Concat(pieces[i..end]).Trim(), text)) != null) break;
            if (known == null)
            {
                // a list of names as a sentence of its own ("Frenzy, Alert, Sense. Pets learn them ...")
                end = i + 1;
                if (!Part(pieces[i].Trim(), text, 0, out known)) return null;
            }
            done.Add(char.IsLetterOrDigit(known[^1]) ? known + (text.Language == "zh" ? "。" : ".") : known);
            i = end;
        }
        return string.Join(text.Language == "zh" ? "" : " ", done);
    }

    private static readonly Regex Seam = new(@"(?<=[.!?])(?=[ \p{Lu}\d])|(?<=\p{Ll})(?=\p{Lu}\p{Ll})", RegexOptions.CultureInvariant);
    private static readonly Regex Fused = new(@"(?<=\p{Ll})(?=\p{Lu}\p{Ll})", RegexOptions.CultureInvariant);
    private static readonly Regex Tight = new(@"(?<=[.!?])(?=\p{Lu}\p{Ll}|\d+ \p{Ll})|(?<=\p{Ll})(?=\d)|(?<=\d)(?=\p{L}{3})", RegexOptions.CultureInvariant);

    /// <summary>A skill's description in English, with the missing full stops and blanks ("within20seconds").</summary>
    public static string Tidy(string line)
    {
        line = Tight.Replace(Fused.Replace(line, ". "), " ").Replace("..", ".").TrimStart('\\');
        return line.Length > 0 ? char.ToUpperInvariant(line[0]) + line[1..] : line;
    }

    /// <summary>Only the labels of the links: the text around them is translated already (a guide).</summary>
    public static string Links(string line, Translator text)
    {
        if (text.IsEnglish || !HasLetters(line)) return line;
        if (text.Exact(line) is { } known) return known;
        var links = new List<string>();
        return Filled(Bare(line, text, links), links);
    }

    private static string Bare(string line, Translator text, List<string> links) => LinkMark.Replace(line, m =>
    {
        Part(m.Groups[3].Value, text, 0, out string label);
        links.Add("[[" + m.Groups[1].Value + ":" + m.Groups[2].Value + "|" + label.Replace("[", "(").Replace("]", ")").Replace("|", "/") + "]]");
        return ((char)(First + links.Count - 1)).ToString();
    });

    private static string Filled(string line, List<string> links)
    {
        if (links.Count == 0) return line;
        var result = new StringBuilder();
        foreach (char c in line)
            if (c >= First && c < First + links.Count) result.Append(links[c - First]);
            else result.Append(c);
        return result.ToString();
    }

    /// <summary>A part of a line. False when some of it is in no table; the rest is translated all the same.</summary>
    private static bool Part(string part, Translator text, int separator, out string done)
    {
        done = part;
        string trimmed = part.Trim();
        if (!HasLetters(trimmed) || Times.IsMatch(trimmed)) return true;
        if (text.Exact(trimmed) is { } known) { done = part.Replace(trimmed, known); return true; }
        // "[[npc]] in [[scene]]": the preposition is a comma in most languages
        if (trimmed.Length == 6 && trimmed[1..5] == " in " && trimmed[0] >= First && trimmed[5] >= First)
        {
            done = part.Replace(trimmed, trimmed[0] + (text.Language switch { "zh" => "，", "de" => " in ", _ => ", " }) + trimmed[5]);
            return true;
        }
        // "[[npc]] in East India House": a place without a page of its own
        if (trimmed.Length > 5 && trimmed[0] is >= First and <= '\uF8FF' && trimmed[1..5] == " in ")
        {
            bool all = Part(trimmed[5..], text, 0, out string place);
            done = part.Replace(trimmed, trimmed[0] + (text.Language == "zh" ? "，" : ", ") + place);
            return all;
        }
        if (Numbered(trimmed, text) is { } numbered) { done = part.Replace(trimmed, numbered); return true; }
        if (Opening.Match(trimmed) is { Success: true } opening && text.TemplateText(opening.Groups[1].Value + " {0}") is { } sentence)
        {
            string list = opening.Groups[2].Value;
            bool stop = list[^1] == '.', all = Part(stop ? list[..^1] : list, text, 0, out string rest);
            if (stop) rest += text.Language == "zh" ? "。" : ".";
            done = part.Replace(trimmed, sentence.Replace("{0}", rest));
            return all;
        }
        for (int i = separator; i < Separators.Length; i++)
        {
            if (!part.Contains(Separators[i], StringComparison.Ordinal)) continue;
            string[] pieces = part.Split(Separators[i]);
            bool all = true;
            for (int k = 0; k < pieces.Length; k++) all &= Part(pieces[k], text, i + 1, out pieces[k]);
            done = string.Join(Separators[i], pieces);
            return all;
        }
        if (Experience.Match(trimmed) is { Success: true } experience && text.TemplateText("{0} {1} EXP") is { } gained)
        {
            bool all = Part(experience.Groups[2].Value, text, 0, out string skill);
            done = part.Replace(trimmed, gained.Replace("{0}", experience.Groups[1].Value).Replace("{1}", skill));
            return all;
        }
        if (Person.Match(trimmed) is { Success: true } person && text.Exact(person.Groups[2].Value) is { } title)
        {
            string name = text.Exact(person.Groups[1].Value) ?? person.Groups[1].Value;
            done = part.Replace(trimmed, text.Language == "zh" ? name + "（" + title + "）" : name + " (" + title + ")");
            return true;
        }
        if (part.EndsWith(" ...", StringComparison.Ordinal))
        {
            bool all = Part(part[..^4], text, separator, out string cut);
            done = cut + " ...";
            return all;
        }
        if (part.Length > 1 && part[^1] == '.' && char.IsLetter(part[^2]))
        {
            bool all = Part(part[..^1], text, separator, out string whole);
            done = whole + (text.Language == "zh" ? "。" : ".");
            return all;
        }
        if (Ranked.Match(part) is { Success: true } ranked)
        {
            bool all = Part(ranked.Groups[1].Value, text, separator, out string name);
            done = name + " " + ranked.Groups[2].Value;
            return all;
        }
        if (Counted.Match(part) is { Success: true } counted)
        {
            bool all = Part(counted.Groups[2].Value, text, separator, out string name);
            done = counted.Groups[1].Value + name;
            return all;
        }
        // a name the tables put together from its parts ("Corsica Iron Hand Armed Ship"); this also notes what is missing
        if (!text.TryTranslate(trimmed, out string made)) return false;
        done = part.Replace(trimmed, made);
        return true;
    }

    /// <summary>The entry with a hole for every number and link ("Lv {0}", "{0} (material level {1}) at {2}").</summary>
    private static string? Numbered(string part, Translator text)
    {
        var values = new List<string>();
        string key = Value.Replace(part, m =>
        {
            values.Add(m.Value);
            return "{" + (values.Count - 1) + "}";
        });
        return values.Count > 0 && text.TemplateText(key) is { } found
            ? Hole.Replace(found, m => int.Parse(m.Groups[1].Value) is var n && n < values.Count ? values[n] : "")
            : null;
    }

    private static bool HasLetters(string text)
    {
        foreach (char c in text)
            if (c is < First or > '\uF8FF' && char.IsLetter(c)) return true;
        return false;
    }
}
