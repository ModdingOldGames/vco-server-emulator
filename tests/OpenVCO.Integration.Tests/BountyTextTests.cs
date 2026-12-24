using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>What the sheets of the bounty boards say: one epithet to a name, a story that suits the creature, and no English left in
/// any part of either in the other five languages (docs/design/bounty-boards.md "Generation").</summary>
[Collection("server")]
public sealed class BountyTextTests(ServerFixture fixture)
{
    private ServerContext Context => fixture.Server!.Context;

    private static readonly string[] Others = ["de", "fr", "es", "tr", "zh"];

    private static readonly Regex Word = new(@"\p{L}{3,}", RegexOptions.CultureInvariant);

    /// <summary>Words both languages share.</summary>
    private static readonly Dictionary<string, string[]> Shared = new()
    {
        ["de"] = ["viper", "will", "hospital", "admiral", "hand", "champion", "gorilla", "tiger", "alchemist", "zebra", "phantom", "goblin"],
        ["fr"] = ["marque", "cruel", "bronze", "village", "arsenic", "mule", "passage", "grain", "patience", "archer", "champion", "golem", "grizzly", "jungle", "pirate", "scorpion", "serpent", "viking"],
        ["es"] = ["cruel", "hospital", "terror"], ["tr"] = ["golem", "tarantula", "viking", "zebra", "goblin", "siren"], ["zh"] = [],
    };

    /// <summary>English words still standing in a translation, the proper names aside.</summary>
    internal static IEnumerable<string> English(Translator to, string language, string text, params string[] names)
    {
        string translated = to.Translate(text);
        foreach (string name in names.Where(n => n.Length > 0)) (text, translated) = (text.Replace(name, " "), translated.Replace(name, " "));
        HashSet<string> left = Word.Matches(translated).Select(m => m.Value.ToLowerInvariant()).ToHashSet();
        List<string> words = Word.Matches(text).Select(m => m.Value.ToLowerInvariant()).Distinct().Where(w => left.Contains(w) && !Shared[language].Contains(w)).ToList();
        if (words.Count > 0) yield return $"{language}: \"{string.Join(", ", words)}\" in \"{translated.Trim()}\"";
    }

    /// <summary>The proper name inside a target's name: one entry of bounties.json, in exactly one epithet.</summary>
    internal static string ProperName(BountyData data, string name)
        => data.Cultures.Values.SelectMany(c => c.Men.Concat(c.Women).Concat(c.Beasts)).Where(n => name.Contains(n, StringComparison.Ordinal)).OrderByDescending(n => n.Length).FirstOrDefault() ?? "";

    /// <summary>What is wrong with the wording of a sheet that was really posted.</summary>
    internal static IEnumerable<string> Leftovers(ServerContext context, Bounty sheet)
    {
        BountyData data = BountyData.For(context.Settings);
        string proper = ProperName(data, sheet.Name);
        if (proper.Length == 0) yield return "no proper name in " + sheet.Name;
        string place = sheet.Kind == "sea" ? "" : BountyDirectory.Of(context).PlaceName(sheet.Scene);
        if (sheet.Kind == "land")
        {
            if (data.NatureOf(sheet.Species) is not { } nature) yield return sheet.Species + " is no kind for a bounty";
            else
            {
                if (!nature.Epithets.Any(e => string.Format(e, proper) == sheet.Name)) yield return $"{sheet.Species} named {sheet.Name}";
                if (!nature.Reasons.Any(r => string.Format(r, sheet.Name, BountyDirectory.Of(context).StoryPlace(sheet.Scene)) == sheet.Story)) yield return $"{sheet.Species}: {sheet.Story}";
            }
        }
        foreach (string language in Others)
        {
            Translator to = Localizer.For(context.Settings, context.Data.Strings).Of(language);
            foreach (string text in new[] { sheet.Name, sheet.Species, sheet.Trait, sheet.Story, place }.Where(t => t.Length > 0))
                foreach (string fault in English(to, language, text, [proper, .. language == "zh" ? [] : PlacesIn(data, context, text)])) yield return fault;
        }
    }

    /// <summary>Places many languages spell alike ("Gibraltar"): no leftover except in Chinese.</summary>
    private static string[] PlacesIn(BountyData data, ServerContext context, string text)
        => GameplayData.For(context.Settings).Ports.Select(p => p.Place).Concat(data.StoryPlaces.Values).Concat(["Gibraltar", "Ryukyu", "Hades"])
            .Where(p => p.Length > 0 && text.Contains(p, StringComparison.Ordinal)).ToArray();

    [Fact]
    public void Proper_names_carry_no_epithet_of_their_own()
    {
        BountyData data = BountyData.For(Context.Settings);
        HashSet<string> epithets = BountyTexts.Natures.Values.SelectMany(n => n.Epithets).Concat(BountyTexts.Women)
            .SelectMany(e => Word.Matches(e).Select(m => m.Value.ToLowerInvariant())).ToHashSet();
        epithets.UnionWith(["young", "younger", "elder", "black", "white", "big", "little", "bey", "reis", "kara", "kyra", "mzee", "sir", "captain"]);
        foreach ((string culture, BountyCulture names) in data.Cultures)
        {
            Assert.True(names.Men.Count >= 6 && names.Women.Count >= 3 && names.Beasts.Count >= 6, culture);
            foreach (string name in names.Men.Concat(names.Women).Concat(names.Beasts))
                Assert.True(!name.Split(' ', '-').Any(w => epithets.Contains(w.ToLowerInvariant())), $"{culture}: {name}");
        }
    }

    [Fact]
    public void Every_epithet_and_story_reads_in_every_language()
    {
        var faults = new List<string>();
        IEnumerable<string> epithets = BountyTexts.Natures.Values.SelectMany(n => n.Epithets).Concat(BountyTexts.Women).Distinct();
        IEnumerable<string> stories = BountyTexts.Natures.Values.SelectMany(n => n.Reasons).Concat(BountyTexts.PirateReasons).Distinct();
        foreach (string language in Others)
        {
            Translator to = Localizer.For(Context.Settings, Context.Data.Strings).Of(language);
            foreach (string epithet in epithets)
            {
                string name = string.Format(epithet, "Zzyx Qworp");
                if (to.Translate(name) == name || !to.Translate(name).Contains("Zzyx Qworp")) faults.Add($"{language}: {epithet}");
                faults.AddRange(English(to, language, name, "Zzyx Qworp"));
                // the epithet is translated inside a story as well
                string story = to.Translate(string.Format(BountyTexts.PirateReasons[0], name, "Qworport"));
                if (!story.Contains(to.Translate(name))) faults.Add($"{language}: {name} in a story: {story}");
            }
            foreach (string kind in BountyData.For(Context.Settings).Kinds.Values.SelectMany(k => k)) faults.AddRange(English(to, language, kind));
            foreach (string story in stories)
            {
                string text = string.Format(story, "Zzyx", "Qworport");
                if (to.Translate(text) == text) faults.Add($"{language}: {story}");
                faults.AddRange(English(to, language, text, "Zzyx", "Qworport"));
            }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults.Distinct()));
    }

    /// <summary>Taming, event and other special variants, and single named monsters, are no targets; every listed kind exists.</summary>
    [Client070InstallFact]
    public void Kinds_are_ordinary_wild_ones()
    {
        BountyData data = BountyData.For(Context.Settings);
        Assert.Equal(BountyTexts.Natures.Keys.Order(), data.Kinds.Keys.Order());
        List<string> kinds = data.Kinds.Values.SelectMany(k => k).ToList();
        Assert.Equal(kinds.Count, kinds.Distinct().Count());
        Assert.DoesNotContain(kinds, k => k.Contains("Tamable") || k.Contains("Event"));
        var spawns = BountyDirectory.Of(Context).Grounds.SelectMany(g => g.Spawns).ToList();
        Assert.All(spawns, m => Assert.NotNull(data.NatureOf(m.Name)));
        Assert.Empty(kinds.Except(spawns.Select(m => m.Name)));
    }
}
