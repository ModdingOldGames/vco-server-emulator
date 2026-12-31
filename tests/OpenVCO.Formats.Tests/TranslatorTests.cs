using System.Collections.Generic;
using OpenVCO.Formats.I18n;
using Xunit;

namespace OpenVCO.Formats.Tests;

/// <summary>The translation lookup (docs/i18n.md): exact texts, templates with holes, names in holes, keyed tables.</summary>
public sealed class TranslatorTests
{
    private static Translator German()
    {
        var de = new Translator("de");
        de.AddTable(new Dictionary<string, string>
        {
            ["Not enough money."] = "Nicht genug Geld.",
            ["You buy {0} x {1} for {2} silver coins."] = "Ihr kauft {0} x {1} für {2} Silberlinge.",
            ["{0} is not online."] = "{0} ist nicht online.",
            ["{0} gives {1} to {0}."] = "{0} gibt sich selbst {1}.",
            ["Goodbye"] = "Lebt wohl",
            ["  "] = "x",
            ["_note"] = "ignored",
        });
        de.AddKeyed("strings", new Dictionary<string, string> { ["IDName00004591"] = "Unreines Erz" });
        de.AddByEnglish("strings", new Dictionary<string, string> { ["IDName00004591"] = "Impure Mineral" });
        return de;
    }

    [Fact]
    public void Exact_texts_and_surrounding_blanks()
    {
        Translator de = German();
        Assert.Equal("Nicht genug Geld.", de.Translate("Not enough money."));
        Assert.Equal("  Lebt wohl ", de.Translate("  Goodbye "));
        Assert.Null(de.Exact("_note"));
    }

    [Fact]
    public void A_counted_list_in_a_hole_is_said_article_by_article()
    {
        Translator de = German();
        de.AddTable(new Dictionary<string, string>
        {
            ["Bring me {0}."] = "Bringt mir {0}.",
            ["Mutton"] = "Hammelfleisch",
            ["Level 4 Timber"] = "Holz der Stufe 4",
            ["{0}{1} Level {2}"] = "{0}{1} Stufe {2}",
            ["Lieutenant, Junior Grade Gun"] = "Oberleutnantspistole",
            ["Bring me 1 Mutton."] = "Bringt mir ein Stück Hammelfleisch.",
        });
        Assert.Equal("Bringt mir 40 Hammelfleisch, 1 Oberleutnantspistole, 2 Unreines Erz.", de.Translate("Bring me 40 Mutton, 1 Lieutenant, Junior Grade Gun, 2 Impure Mineral."));
        Assert.Equal("Bringt mir 5 Hammelfleisch, 150 Holz der Stufe 4.", de.Translate("Bring me 5 Mutton, 150 Level 4 Timber."));
        Assert.Equal("Bringt mir ein Stück Hammelfleisch.", de.Translate("Bring me 1 Mutton."));
    }

    /// <summary>The line of a trade route was left English when its last part, itself a line with a name, had more than 40 letters
    /// (Codex, 2026-12-30: "asking for the quest Delicious Orange Juice").</summary>
    [Fact]
    public void The_line_of_a_trade_route_names_a_quest_of_any_length()
    {
        const string name = "Delicious Orange Juice", longName = "Rare Snakes - The Discovery of the Bushmaster and of others";
        Translator de = German();
        de.AddTable(new Dictionary<string, string>
        {
            ["Stop {0}/{1} {2}: {3}"] = "Halt {0}/{1} {2}: {3}",
            ["asking for the quest {0}"] = "Annahme der Quest: {0}",
            ["handing in {0}"] = "Abgabe: {0}",
            ["Genoa"] = "Genua",
            [HiddenKey.Late(name)] = "Köstlicher Orangensaft",
            [HiddenKey.Late(longName)] = "Seltene Schlangen",
        });
        Assert.Equal("Halt 1/2 Genua: Annahme der Quest: Köstlicher Orangensaft", de.Translate("Stop 1/2 Genoa: asking for the quest " + name));
        Assert.Equal("Halt 1/2 Genua: Abgabe: Seltene Schlangen", de.Translate("Stop 1/2 Genoa: handing in " + longName));
        Assert.Equal("Abgabe: Seltene Schlangen", de.Translate("handing in " + longName));
    }

    [Fact]
    public void Templates_fill_their_holes_and_translate_names_in_them()
    {
        Translator de = German();
        Assert.Equal("Ihr kauft 3 x Unreines Erz für 1200 Silberlinge.", de.Translate("You buy 3 x Impure Mineral for 1200 silver coins."));
        Assert.Equal("Bob ist nicht online.", de.Translate("Bob is not online."));
        // a hole used twice must hold the same text both times
        Assert.Equal("Ann gibt sich selbst Rum.", de.Translate("Ann gives Rum to Ann."));
        Assert.Equal("Ann gives Rum to Bob.", de.Translate("Ann gives Rum to Bob."));
    }

    [Fact]
    public void A_hole_at_the_end_does_not_take_the_next_sentence_along()
    {
        var de = new Translator("de");
        de.AddTable(new Dictionary<string, string>
        {
            ["Your sailors need {0} provisions, you have {1}."] = "Eure Matrosen brauchen {0} Proviant, Ihr habt {1}.",
            ["A Docker sells provisions."] = "Ein Hafenarbeiter verkauft Proviant.",
        });
        Assert.Equal("Eure Matrosen brauchen 40 Proviant, Ihr habt 12. Ein Hafenarbeiter verkauft Proviant.",
            de.Translate("Your sailors need 40 provisions, you have 12. A Docker sells provisions."));
        // a second sentence nobody translated: the template stands, as before
        Assert.Equal("Eure Matrosen brauchen 40 Proviant, Ihr habt 12. Something entirely unknown follows here, and it is long.",
            de.Translate("Your sailors need 40 provisions, you have 12. Something entirely unknown follows here, and it is long."));
    }

    [Fact]
    public void Lines_translate_one_by_one_and_unknown_text_stays_english()
    {
        Translator de = German();
        Assert.Equal("Nicht genug Geld.\nSomething new\nLebt wohl", de.Translate("Not enough money.\nSomething new\nGoodbye"));
        Assert.Equal("Something new", de.Translate("Something new"));
        Assert.False(de.TryTranslate("Something new", out _));
        Assert.Equal("", de.Translate(null));
    }

    [Fact]
    public void English_translates_nothing_and_codes_normalise()
    {
        var en = new Translator("en");
        en.AddTable(new Dictionary<string, string> { ["Goodbye"] = "Bye" });
        Assert.Equal("Goodbye", en.Translate("Goodbye"));
        Assert.Equal("zh", Languages.Normalize("zh-CN"));
        Assert.Equal("en", Languages.Normalize("xx"));
        Assert.Equal("en", Languages.Normalize(null));
    }

    [Fact]
    public void Keyed_tables_fill_from_english_keyed_translations()
    {
        var tr = new Translator("tr");
        tr.AddTable(new Dictionary<string, string> { ["Impure Mineral"] = "Saf Olmayan Maden" });
        int filled = tr.FillKeyed("strings", new Dictionary<string, string> { ["IDName00004591"] = "Impure\u0003 Mineral ", ["IDName1"] = "Unknown" });
        Assert.Equal(1, filled);
        Assert.Equal("Saf Olmayan Maden", tr.Key("strings", "IDName00004591"));
        Assert.Null(tr.Key("strings", "IDName1"));
    }

    [Fact]
    public void Placeholders_must_survive_a_translation()
    {
        Assert.Null(Placeholders.Compare("You buy {0} x {1}.", "{1} x {0} kauft Ihr."));
        Assert.Null(Placeholders.Compare("\\1c4294953984#Athens\\1c0# %d", "%d \\1c4294953984#Atina\\1c0#"));
        Assert.Null(Placeholders.Compare("Go to \\LAskGoToObj CJ024001 NPC02474#Mentor\\E\\#.", "Geht zu \\LAskGoToObj CJ024001 NPC02474#Mentor\\E\\#."));
        Assert.NotNull(Placeholders.Compare("You buy {0} x {1}.", "Ihr kauft {0}."));
        Assert.NotNull(Placeholders.Compare("%d coins", "%s Münzen"));
        Assert.NotNull(Placeholders.Compare("\\1c4294953984#Athens\\1c0#", "Athen"));
    }

    [Fact]
    public void Flat_json_tables_read_and_write()
    {
        var table = FlatJson.Parse("{\"a\": \"x\\n\\u00fc\", \"_note\": {\"n\": 1}, \"b\": \"\\\"q\\\"\"}");
        Assert.Equal("x\nü", table["a"]);
        Assert.Equal("\"q\"", table["b"]);
        Assert.False(table.ContainsKey("_note"));
        Assert.Equal(table, FlatJson.Parse(FlatJson.Write(table)));
    }

    [Fact]
    public void Untranslated_text_and_untranslated_parts_of_a_template_are_reported()
    {
        var t = new Translator("de");
        t.AddTable(new Dictionary<string, string> { ["Required Skill: {0}"] = "Benötigte Fertigkeit: {0}", ["Medicine"] = "Medizin" });
        var missed = new List<string>();
        t.Missed = (text, template) => missed.Add(text + "|" + template);
        t.Translate("Required Skill: Medicine");
        t.Translate("120 / 500");
        Assert.Empty(missed);
        t.Translate("Required Skill: Sword-playing");
        t.Translate("Warehouse");
        Assert.Equal(["Sword-playing|Required Skill: {0}", "Warehouse|"], missed);
    }

    private static Translator Parts() 
    {
        var t = new Translator("de");
        t.AddTable(new Dictionary<string, string>
        {
            ["The siege of {0} has begun: {1} attacks the {0} Barbette. "] = "Die Belagerung von {0} hat begonnen: {1} greift die Barbette an. ",
            ["Sink it within {0} minutes to take the port."] = "Versenkt sie binnen {0} Minuten, um den Hafen einzunehmen.",
            ["{0} and {1} {2}."] = "{0} und {1} {2}.",
            ["Arena match: {0}! {1}{2} minutes{3}; nobody dies here."] = "Arenakampf: {0}! {1}{2} Minuten{3}; hier stirbt niemand.",
            ["{0} seconds to prepare, then "] = "{0} Sekunden Vorbereitung, dann ",
            [", best of {0} rounds"] = ", über {0} Runden",
            ["The tutor gives you {0} to start with."] = "Der Lehrer gibt Euch für den Anfang {0}.",
            ["Report to {0} to finish it."] = "Meldet Euch bei {0}.",
            ["Inferior Pickaxe"] = "Minderwertige Spitzhacke",
            ["Profession Mentor"] = "Berufsmentor",
            ["Athens"] = "Athen",
            ["${0:temp_s}, why are you back?"] = "${0:temp_s}, warum seid Ihr zurück?",
            ["{0}: you hand over {1}."] = "{0}: Ihr übergebt {1}.",
        });
        return t;
    }

    [Theory]
    [InlineData("The siege of Athens has begun: Red Lions attacks the Athens Barbette. Sink it within 20 minutes to take the port.",
        "Die Belagerung von Athen hat begonnen: Red Lions greift die Barbette an. Versenkt sie binnen 20 Minuten, um den Hafen einzunehmen.")]
    [InlineData("Arena match: Ann against Ben! 10 seconds to prepare, then 5 minutes, best of 3 rounds; nobody dies here.",
        "Arenakampf: Ann against Ben! 10 Sekunden Vorbereitung, dann 5 Minuten, über 3 Runden; hier stirbt niemand.")]
    [InlineData("Arena match: Ann against Ben! 5 minutes; nobody dies here.", "Arenakampf: Ann against Ben! 5 Minuten; hier stirbt niemand.")]
    [InlineData("The tutor gives you an Inferior Pickaxe to start with.", "Der Lehrer gibt Euch für den Anfang Minderwertige Spitzhacke.")]
    [InlineData("Report to Verne the Profession Mentor to finish it.", "Meldet Euch bei Verne (Berufsmentor).")]
    [InlineData("Ann, why are you back?", "Ann, warum seid Ihr zurück?")]
    [InlineData("Help: you hand over 1 x Athens.", "Help: Ihr übergebt 1 x Athen.")]
    [InlineData("Help: you hand over 3 x Inferior Pickaxe (3/5), 1 x Athens.", "Help: Ihr übergebt 3 x Minderwertige Spitzhacke (3/5), 1 x Athen.")]
    [InlineData("Your crew has no provisions left. It goes hungry: the ship is slow and the voyage teaches nothing.",
        "Your crew has no provisions left. It goes hungry: the ship is slow and the voyage teaches nothing.")]
    public void A_message_built_from_several_texts_is_put_together_from_their_translations(string english, string german)
        => Assert.Equal(german, Parts().Translate(english));

    [Fact]
    public void Hover_text_is_one_entry_for_all_numbers_and_properties()
    {
        var t = new Translator("de");
        t.AddKeyed(HoverText.Table, new Dictionary<string, string> { ["Increases damage by {0}% for {1} seconds."] = "{1} Sekunden lang {0} % mehr Schaden.", ["Ship Load {0}/{1}"] = "Ladung {0}/{1}" });
        Assert.Equal(" 20 Sekunden lang 5 % mehr Schaden.", HoverText.Translate(t, "\u0003Increases\u0003damage\u0003by\u00035%\u0003for\u000320\u0003seconds.", _ => ""));
        Assert.Equal("Ladung 40/90", HoverText.Translate(t, "Ship\u0003Load\u0003${S/Load}/${S/LoadMax}", name => name == "S/Load" ? "40" : "90"));
        Assert.Null(HoverText.Translate(t, "Unknown", _ => ""));
    }

    [Fact]
    public void A_long_text_without_an_entry_is_given_up_quickly()
    {
        var t = new Translator("de");
        t.AddTable(new Dictionary<string, string> { ["The {0} {1} {2} {3} {4} {5} ends here."] = "{0}{1}{2}{3}{4}{5}", ["{0} {1}{2}{3} of {4} {5}!"] = "{0}" });
        string text = string.Concat(Enumerable.Repeat("The ship of the crown sails on and on. ", 28));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(t.TryTranslate(text, out _));
        Assert.InRange(watch.ElapsedMilliseconds, 0, 5000);
    }

    [Fact]
    public void Chat_is_not_put_together_from_parts()
    {
        var t = Parts();
        t.FromParts = false;
        const string line = "lol Sink it within 20 minutes to take the port.";
        Assert.Equal(line, t.Translate(line));
    }

    [Fact]
    public void A_template_does_not_end_inside_a_word()
    {
        var t = new Translator("es");
        t.AddTable(new Dictionary<string, string> { ["{0} sold"] = "{0} vend." });
        const string own = "800,000 de plata, 1 Plano de armadura de soldado raso";   // looked at again by the client
        Assert.Equal(own, t.Translate(own));
    }

    [Fact]
    public void A_persons_label_keeps_the_name_and_translates_the_title()
    {
        var t = new Translator("de");
        t.AddTable(new Dictionary<string, string> { ["Profession Mentor"] = "Berufsmentor", ["yes"] = "ja" });
        Assert.Equal("Verne, Berufsmentor", t.Translate("Verne, Profession Mentor"));
        Assert.Equal("Verne, yes", t.Translate("Verne, yes"));
        Assert.Equal("Verne, ", t.Translate("Verne, "));
        Assert.Equal("Verne, Nobody", t.Translate("Verne, Nobody"));
    }

    [Fact]
    public void An_inverted_table_reads_translated_text_back_to_english()
    {
        // the client recognises some server lines by their English words (Core/Loc.ToEnglish): the same tables, inverted
        var back = new Translator("de");
        back.AddTable(new Dictionary<string, string>
        {
            ["{0} ist nicht online."] = "{0} is not online.",
            ["Ihr kauft {0} x {1} für {2} Silberlinge."] = "You buy {0} x {1} for {2} silver coins.",
            ["Unreines Erz"] = "Impure Mineral",
        });
        Assert.Equal("Quintus is not online.", back.Translate("Quintus ist nicht online."));
        Assert.Equal("You buy 3 x Impure Mineral for 120 silver coins.", back.Translate("Ihr kauft 3 x Unreines Erz für 120 Silberlinge."));
        Assert.Equal("Something else.", back.Translate("Something else."));
    }
}
