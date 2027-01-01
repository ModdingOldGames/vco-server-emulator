using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Localization;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Player report 2026-12-24: the king's sentence came out half English and with its numbers in the wrong places in Turkish,
/// because the server glued it from pieces. A message built at run time must be one whole sentence per case, so each language
/// can put the numbers and names where they belong. Every sample here is a message as the server sends it.
/// </summary>
[Collection("server")]
public sealed class WholeSentenceTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly string[] LanguagesToCheck = ["de", "tr", "es", "fr", "zh"];
    private static readonly Regex English = new(@"\b(the|and|you|your|with|coins|silver|needs|have|of|or|more|is|are|to|at)\b", RegexOptions.IgnoreCase);

    private Translator Of(string language)
    {
        var context = fixture.Server!.Context;
        return Localizer.For(fixture.Server.Settings, context.Data.Strings).Of(language);
    }

    public static readonly string[] Samples =
    [
        "You are a Baronet with 48456 reputation and 50 amity with Greece.",
        "The title of Baron asks for 64800 reputation, 52 amity with Greece and a fee of 259,200 silver coins.",
        "The title of Baron asks for 64800 reputation and a fee of 259,200 silver coins.",
        "Titles of nobility are granted by the rulers of the nations, not by this office. Your amity with Greece decides.",
        "Apply to Aiolia, King of Athens in Athens.",
        "Apply to Prince Toulson in Istanbul.",
        "You do not hold this title.",
        "Arena cup prize: 12 arena points and 5,000 silver coins.",
        "Arena cup prize: 12 arena points.",
        "You were knocked out by Crab. A teammate has 20 seconds to revive you. Click Teleport Back beside the minimap to go back to your last port.",
        "You were knocked out by Crab. Click Teleport Back beside the minimap to go back to your last port.",
        "You finish in place 2! Your prize: 3,000 silver coins.",
        "You finish in place 2! Your prize: 3,000 silver coins and a Pearl.",
        "You finish in place 9! No prize this time.",
        "You serve the guild Sharks as President. It has 4 of 30 members.",
        "Sharks is a level 2 guild with a fund of 5,000 silver and 300 commercialization. Level 3 needs 900 commercialization.",
        "Sharks is a level 10 guild with a fund of 5,000 silver and 300 commercialization. The guild is at the top level.",
        "Commercialization tasks (metals or timbers of one level) raise it.",
        "Founding a guild needs a skill of Level 30, 100,000 silver coins and a team of 5 supporters led by you. You can also apply to an existing guild.",
        "A supporter belongs to no guild. A bot whose guild has only bots in it may sign as well. Bots without a guild join yours at once.",
        "Founding a guild needs 5 supporters. Bring them in your team as its leader.",
        "You need 5 supporters in your team, you have 3.",
        "You need 5 supporters in your team, you have 3. Bound to another guild: Sharks.",
        "Founding a guild needs a skill of Level 30, 100,000 silver coins. You can also apply to an existing guild.",
        "In the Public Chat channel you can write once every 30 seconds. Please wait 12 more seconds to speak.",
        "In the Public Chat channel you can write once every 30 seconds. Please wait 1 more second to speak.",
        "Click something in your bag to store it here. Click something in the warehouse to take it back. It holds 40 articles within 500 loads in total.",
        "Your account storage: every character of your account can open it at any banker or warehouse keeper. Click something in your bag to store it here, click something in the box to take it back. It holds 40 stacks, with no weight limit.",
        "Your account storage: every character of your account can open it at any banker or warehouse keeper. Click something in your bag to store it here, click something in the box to take it back. It holds 40 stacks within 9,000 loads.",
        "Sinking a ship of the Spain fleet raises your notoriety to 45: you are wanted as a pirate.",
        "Sinking a ship of the Spain fleet raises your notoriety to 45.", "You return the fire of a ship of Spain.",
        "You open fire on a ship of Spain. That costs amity and can bring you to prison.",
        "4 x Falconet mounted: 2 larboard, 2 starboard. 3 did not fit and stay where they were.",
        "Not enough provisions to set sail: your 20 sailors need at least 40 provisions aboard, you have 12. A Docker sells provisions.",
        "Your PK switch is on. PK is allowed here. Notoriety 5, player kills 1, deaths 2, reward on your head 0.",
        "Your PK switch is off. PK is forbidden here. Notoriety 5, player kills 1, deaths 2, reward on your head 0. You are wanted as a pirate. You are in prison, minutes left online: 5. Your low level protects you from other players.",
        "There are able sailors here looking for work. Shall I sign some on? The Dawn has 12 of 20 sailors aboard, 3 of them wounded.",
        "There are able sailors here looking for work. Shall I sign some on? The Dawn has 12 of 20 sailors aboard.",
        "Your flagship is the Dawn, a Sloop of level 2. Hull 300/400, 4 gun ports a side, room for 20 sailors. You own 1 of 3 ships.",
        "Bring me at least 3 pieces of one kind and I put them together to a level 1 map. With 6 pieces or more it may be a level 2 map, with 9 level 3, with 12 level 4. I take at most 15 pieces. My price grows with the pieces: 900 silver for 3, 9,000 silver for 15.",
        "You enter the Black Reef: pirate waters (Sea Battle 40+, a team of 3 recommended). The Black Corsair is here.",
        "You enter the Black Reef: pirate waters (Sea Battle 40+).",
    ];

    [ClientInstallFact]
    public void Messages_built_at_run_time_are_whole_sentences_in_every_language()
    {
        var bad = new List<string>();
        foreach (string language in LanguagesToCheck)
        {
            Translator text = Of(language);
            foreach (string english in Samples)
            {
                bool any = text.TryTranslate(english, out string done);
                output.WriteLine($"{language}: {(any ? done : "-- " + english)}");
                string plain = done.Replace("PK", "").Replace("Black Reef", "").Replace("Black Corsair", "").Replace("Dawn", "").Replace("Sharks", "");
                bool numbers = Regex.Matches(english, @"\d[\d,]*").Select(m => m.Value.Trim(',')).Order().SequenceEqual(Regex.Matches(done, @"\d[\d,]*").Select(m => m.Value.Trim(',')).Order());
                if (!any || English.IsMatch(plain) || !numbers) bad.Add($"{language}: {(any ? done : "(none) " + english)}");
            }
        }
        Assert.True(bad.Count == 0, bad.Count + " half translated:\n" + string.Join("\n", bad));
    }

    /// <summary>The title box and the ruler show every noble title, nation, ruler and city in the player's language.</summary>
    [ClientInstallFact]
    public void Titles_nations_and_courts_are_known_in_every_language()
    {
        NobilityRules rules = fixture.Server!.Context.Data.Rules.Nobility;
        var names = Enumerable.Range(1, rules.MaxRank).SelectMany(rules.TitlesOfRank)
            .Concat(rules.Courts.SelectMany(court => new[] { court.Name, court.City, court.Nation }))
            .Concat(SkillTitles.Skills.SelectMany(SkillTitles.Of)).Distinct().ToList();
        var bad = LanguagesToCheck.SelectMany(language => names.Where(name => !Of(language).TryTranslate(name, out _)).Select(name => language + ": " + name)).ToList();
        Assert.True(bad.Count == 0, bad.Count + " unknown:\n" + string.Join("\n", bad));
    }
}
