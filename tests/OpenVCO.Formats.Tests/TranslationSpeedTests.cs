using System.Diagnostics;
using System.Runtime.CompilerServices;
using OpenVCO.Formats.I18n;

namespace OpenVCO.Formats.Tests;

/// <summary>
/// The client translates and fits its captions on its main thread. On 2026-12-23 it hung in German when the Trader's window
/// opened: a caption wider than its box was made smaller for ever, because the original pixel font went back to its own
/// size each time. Looking for that, the reverse lookup of long texts turned out to be slow as well (19 s for 20 chat lines).
/// </summary>
public class TranslationSpeedTests
{
    private static readonly string[] Tabs = ["All channels", "Public Chat", "Inter-city chat", "Guild", "Private Chat", "Team Chat"];
    private static readonly string[] ShortTabs = ["All", "Public", "Cities", "Guild", "Private", "Team"];

    public static TheoryData<string> Others => new("de", "fr", "es", "tr", "zh");

    private static string Folder(string lang, [CallerFilePath] string here = "")
        => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "data", "i18n", lang);

    /// <summary>The tables as the client loads them (Loc.cs): forward, and turned round for shown texts.</summary>
    private static (Translator Forward, Translator Back, List<string> Shown) Load(string lang)
    {
        var forward = new Translator(lang);
        var back = new Translator(lang) { FromParts = false };
        var shown = new List<string>();
        foreach (string path in Directory.GetFiles(Folder(lang), "*.json").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (name is "provenance" or "strings" or "official-strings" or "hover-by-english" or "goods") continue;
            var table = FlatJson.Parse(File.ReadAllText(path));
            forward.AddTable(table);
            var turned = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in table)
                if (!string.IsNullOrEmpty(entry.Value) && entry.Value != entry.Key) turned.TryAdd(entry.Value, entry.Key);
            back.AddTable(turned);
            if (name == "system") shown.AddRange(table.Values.Where(v => v.Length > 30 && !v.Contains('{')));
        }
        return (forward, back, shown);
    }

    /// <summary>Runs on its own thread: an endless loop fails the test instead of stopping the run.</summary>
    private static TimeSpan Within(TimeSpan limit, string what, Action work)
    {
        var watch = Stopwatch.StartNew();
        Exception? error = null;
        var thread = new Thread(() => { try { work(); } catch (Exception e) { error = e; } }) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(limit), $"{what}: not done after {limit.TotalSeconds} s");
        Assert.Null(error);
        return watch.Elapsed;
    }

    [Theory]
    [MemberData(nameof(Others))]
    public void A_long_chat_log_never_holds_the_client_up(string lang)
    {
        var (forward, back, shown) = Load(lang);
        Assert.True(shown.Count > 60, "no system texts");
        string log = string.Join("\n", shown.Skip(20).Take(40).Select((line, i) => $"[12:{i:00}] Zork: {line}"));
        Within(TimeSpan.FromSeconds(10), lang + " first use", () => { forward.Translate("x y zzzz"); back.TryTranslate("x y zzzzz", out _); });
        Within(TimeSpan.FromSeconds(5), lang + " reverse lookup", () => back.TryTranslate(log, out _));
        Within(TimeSpan.FromSeconds(5), lang + " reverse lookup in one line", () => back.TryTranslate(log.Replace('\n', ' '), out _));
        Within(TimeSpan.FromSeconds(5), lang + " translation", () => forward.Translate(log[..400]));
    }

    [Theory]
    [MemberData(nameof(Others))]
    public void The_chat_tabs_are_fitted_in_every_language(string lang)
    {
        var (forward, _, _) = Load(lang);
        string[] full = Tabs.Select(forward.Translate).ToArray(), small = ShortTabs.Select(forward.Translate).ToArray();
        for (int width = 1; width <= 40; width++)
        {
            string[] fitted = [];
            Within(TimeSpan.FromSeconds(5), $"{lang} tabs at {width}", () => fitted = CaptionRow.Fit(full, small, text => text.Length * width + 6, 300));
            Assert.Equal(6, fitted.Length);
            for (int i = 0; i < 6; i++) Assert.Contains(fitted[i], new[] { full[i], small[i] });
        }
    }

    [Fact]
    public void A_row_that_never_fits_still_ends()
    {
        string[] full = ["aaaa", "bbbb"], small = ["aaaaaaaa", "bbbbbbbb"]; // short forms wider than the full ones
        string[] fitted = [];
        Within(TimeSpan.FromSeconds(5), "row", () => fitted = CaptionRow.Fit(full, small, text => text.Length, 1));
        Assert.Equal(small, fitted);
        Assert.Equal(full, CaptionRow.Fit(full, small, text => text.Length, 8));
    }

    /// <summary>A label as the client has them: the original pixel fonts know a few sizes and go back to theirs.</summary>
    private sealed class Label(int[] sizes)
    {
        public int Size = sizes[^1];
        public int Set(int size) => Size = sizes.Contains(size) ? size : sizes[^1];
    }

    [Fact]
    public void A_caption_whose_font_has_no_smaller_size_does_not_hang()
    {
        var label = new Label([12]);
        int size = 0;
        Within(TimeSpan.FromSeconds(5), "caption", () => size = CaptionRow.Shrink(label.Size, 9, label.Set, () => false));
        Assert.Equal(12, size);
        Assert.Equal(12, label.Size);
    }

    [Fact]
    public void A_caption_shrinks_only_as_far_as_it_needs_to()
    {
        var label = new Label([8, 9, 10, 11, 12]);
        Assert.Equal(10, CaptionRow.Shrink(12, 9, label.Set, () => label.Size <= 10));
        Assert.Equal(10, label.Size);
        label.Size = 12;
        Assert.Equal(9, CaptionRow.Shrink(12, 9, label.Set, () => false));
        Assert.Equal(9, label.Size);
    }

    /// <summary>Texts nobody planned: table texts joined and cut at random, in the language and in English, coloured or not.</summary>
    [Theory]
    [MemberData(nameof(Others))]
    public void Random_joins_and_cuts_are_answered_in_time(string lang)
    {
        var (forward, back, _) = Load(lang);
        forward.Missed = (_, _) => { };   // as with the recorder: nothing is remembered
        var table = FlatJson.Parse(File.ReadAllText(Path.Combine(Folder(lang), "system.json")))
            .Concat(FlatJson.Parse(File.ReadAllText(Path.Combine(Folder(lang), "client-ui.json")))).ToList();
        var random = new Random(20261223);
        string[] glue = [" ", "\n", ", ", ".. ", "</color>\n<color=#b2ad8a>", ": "];
        forward.Translate("x y zzzz");
        var slowest = (Time: TimeSpan.Zero, Text: "");
        for (int n = 0; n < 400; n++)
        {
            string text = "";
            for (int parts = 1 + random.Next(6); parts > 0; parts--)
            {
                var entry = table[random.Next(table.Count)];
                string piece = random.Next(2) == 0 ? entry.Key : entry.Value;
                if (random.Next(3) == 0) piece = piece[random.Next(piece.Length)..];
                text += piece + glue[random.Next(glue.Length)];
            }
            if (text.Length > 400) text = text[..400];
            var time = Within(TimeSpan.FromSeconds(10), lang + ": " + text, () => { forward.Translate(text); back.TryTranslate(text, out _); });
            if (time > slowest.Time) slowest = (time, text);
        }
        Assert.True(slowest.Time < TimeSpan.FromSeconds(3), $"{slowest.Time.TotalMilliseconds} ms: {slowest.Text}");
    }
}
