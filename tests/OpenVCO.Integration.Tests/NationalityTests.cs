using OpenVCO.Client;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Changing the nation at a ruler (ClientSession.Nationality, docs/titles-reputation.md "Changing nation"): the warning
/// first, two yeses, what is lost and what stays, who is refused, and the way up again in the new country's ladder.</summary>
[Collection("server")]
public sealed class NationalityTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Edo = 29251, Crete = 958016, Athens = 29133;
    private GameData Data => fixture.Server!.Context.Data;
    private NobilityRules Rules => Data.Rules.Nobility;

    private sealed record Player(GameClient Client, ClientSession Session, List<NpcDialogueMessage> Pages, List<string> Heard);

    private T Locked<T>(Func<T> action) { lock (fixture.Server!.Context.World.Sync) return action(); }

    private async Task<Player> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        List<NpcDialogueMessage> pages = [];
        List<string> heard = [];
        client.DialogueOpened += pages.Add;
        client.SystemMessageReceived += message => heard.Add(message.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession session = Locked(() => fixture.Server!.Context.World.FindPlayer(account)!);
        return new Player(client, session, pages, heard);
    }

    private async Task<NpcDialogueMessage> Visit(Player p, int ruler)
    {
        NpcDefinition npc = Data.Npcs[ruler];
        if (Locked(() => p.Session.Scene) != npc.Scene)
        {
            p.Client.Say("/go " + npc.Scene);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == npc.Scene && p.Client.World.Self.MoveCount > 0, Wait), "scene " + npc.Scene);
        }
        p.Client.Say(FormattableString.Invariant($"/tp {npc.X + 1f} {npc.Z}"));
        Assert.True(await p.Client.PumpUntilAsync(() => Locked(() => p.Session.InTalkReach(npc.X, npc.Z)), Wait), "not beside the ruler");
        return await Next(p, () => Locked(() => { p.Session.Talk(npc); return 0; }));
    }

    private static async Task<NpcDialogueMessage> Next(Player p, Action act)
    {
        p.Pages.Clear();
        act();
        Assert.True(await p.Client.PumpUntilAsync(() => p.Pages.Count > 0, Wait), "no page");
        return p.Pages[^1];
    }

    private static Task<NpcDialogueMessage> Answer(Player p, int ruler, int option) => Next(p, () => p.Client.ChooseOption(ruler, (DialogueAction)option));

    private static List<int> Options(NpcDialogueMessage page) => page.Entries.Where(entry => entry.Type == DialogueEntry.Option).Select(entry => entry.Number).ToList();

    /// <summary>A Knight of Greece with a skill title, the noble title on his head, silver and amity to spare.</summary>
    private void Knight(Player p) => Locked(() =>
    {
        CharacterRecord record = p.Session.Character;
        record.Rank = 3;
        record.Titles = ["Merchant", "Warrior", "Hero", "Knight"];
        record.Title = "Knight";
        record.Reputation = 5000;
        record.NationAmity["Greece"] = 50;
        record.NationAmity["Japan"] = 30;
        record.NationAmity["Spain"] = 17;
        p.Session.SetMoney(40000);
        return 0;
    });

    [ClientInstallFact]
    public async Task A_captain_reads_what_it_costs_says_yes_twice_and_starts_again_in_the_new_country()
    {
        Player p = await JoinAsync("itnationchange");
        using GameClient client = p.Client;
        Knight(p);
        NpcDialogueMessage page = await Visit(p, Edo);
        Assert.Contains(page.Entries, entry => entry.Number == ClientSession.CitizenOption && entry.Text == "Become a citizen of Japan");

        page = await Answer(p, Edo, ClientSession.CitizenOption);
        // the numbers of this captain, and the first answer is no
        Assert.Contains(page.Entries, entry => entry.Text.Contains("(Knight)") && entry.Text.Contains("noble titles: 3") && entry.Text.Contains("amity with Greece: 50") && entry.Text.Contains("5,000 silver"));
        Assert.Equal([ClientSession.TalkMenuOption, ClientSession.CitizenConsiderOption], Options(page));
        page = await Answer(p, Edo, ClientSession.CitizenConsiderOption);
        Assert.Equal([ClientSession.TalkMenuOption, ClientSession.CitizenOption, ClientSession.CitizenConfirmOption], Options(page));
        Assert.Equal("Greece", Locked(() => p.Session.Nation));

        page = await Answer(p, Edo, ClientSession.CitizenConfirmOption);
        Assert.DoesNotContain(ClientSession.CitizenOption, Options(page));
        Locked(() =>
        {
            CharacterRecord record = p.Session.Character;
            Assert.Equal(("Japan", 0, ""), (record.Nation, record.Rank, record.Title));
            Assert.Equal(["Merchant"], record.Titles);
            Assert.Equal((0, 30, 17), (Nations.Of(record, "Greece"), Nations.Of(record, "Japan"), Nations.Of(record, "Spain")));
            Assert.Equal((5000L, 35000L), (record.Reputation, p.Session.MoneyWithoutAchievements()));
            Assert.Equal("Japan", (string)p.Session.Properties["CountryName"]);
            // as it is written to the save and read again
            CharacterRecord read = System.Text.Json.JsonSerializer.Deserialize<CharacterRecord>(System.Text.Json.JsonSerializer.Serialize(record))!;
            Assert.Equal("Japan", Nations.NationOf(read, Rules));
            Assert.False(Nations.EnsureTitles(read, Rules));
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Equals(client.World.Self.Properties.GetValueOrDefault("CountryName"), "Japan") && Equals(client.World.Self.Properties.GetValueOrDefault("Title"), ""), Wait), "the client still shows the old nation");

        // up again, in the names of the new country
        Locked(() => { p.Session.ApplyForNobility(Edo); return 0; });
        Assert.Equal((1, "Samurai"), Locked(() => (p.Session.Character.Rank, p.Session.Character.Titles[^1])));

        // and back: at an amity of 0 Athens takes him in again, but nothing of the old rank is there
        await Visit(p, Athens);
        await Answer(p, Athens, ClientSession.CitizenOption);
        await Answer(p, Athens, ClientSession.CitizenConsiderOption);
        await Answer(p, Athens, ClientSession.CitizenConfirmOption);
        Assert.Equal(("Greece", 0, 0), Locked(() => (p.Session.Nation, p.Session.Character.Rank, Nations.Of(p.Session.Character, "Japan"))));
        Assert.Equal(["Merchant"], Locked(() => p.Session.Character.Titles.ToArray()));
    }

    [ClientInstallFact]
    public async Task No_and_answers_nobody_was_asked_change_nothing()
    {
        Player p = await JoinAsync("itnationno");
        using GameClient client = p.Client;
        Knight(p);
        await Visit(p, Edo);
        // the last yes without the questions shows the warning
        Assert.Equal([ClientSession.TalkMenuOption, ClientSession.CitizenConsiderOption], Options(await Answer(p, Edo, ClientSession.CitizenConfirmOption)));
        Assert.Equal([ClientSession.TalkMenuOption, ClientSession.CitizenConsiderOption], Options(await Answer(p, Edo, ClientSession.CitizenConfirmOption)));
        await Answer(p, Edo, ClientSession.CitizenConsiderOption);
        // no; after it the questions start from the beginning
        Assert.Contains(ClientSession.CitizenOption, Options(await Answer(p, Edo, ClientSession.TalkMenuOption)));
        Assert.Equal([ClientSession.TalkMenuOption, ClientSession.CitizenConsiderOption], Options(await Answer(p, Edo, ClientSession.CitizenConfirmOption)));
        Assert.Equal(("Greece", 3, "Knight", 40000L), Locked(() => (p.Session.Nation, p.Session.Character.Rank, p.Session.Character.Title, p.Session.MoneyWithoutAchievements())));
    }

    [ClientInstallFact]
    public async Task Too_little_silver_amity_or_a_worn_title_weapon_is_refused()
    {
        Player p = await JoinAsync("itnationrefused");
        using GameClient client = p.Client;
        Knight(p);
        async Task Refused(int ruler)
        {
            await Visit(p, ruler);
            await Answer(p, ruler, ClientSession.CitizenOption);
            Assert.Equal([ClientSession.TalkMenuOption, ClientSession.CitizenConsiderOption], Options(await Answer(p, ruler, ClientSession.CitizenConsiderOption)));
            Assert.Equal([ClientSession.TalkMenuOption, ClientSession.CitizenConsiderOption], Options(await Answer(p, ruler, ClientSession.CitizenConfirmOption)));
            Assert.Equal(("Greece", 3), Locked(() => (p.Session.Nation, p.Session.Character.Rank)));
        }
        Locked(() => { p.Session.SetMoney(Rules.CitizenFee - 1); return 0; });
        await Refused(Edo);
        Locked(() => { p.Session.SetMoney(40000); p.Session.Character.NationAmity["Japan"] = -1; return 0; });
        await Refused(Edo);
        string titled = ItemCatalog.Names.First(name => ItemCatalog.Number(name, "NeedRank") is > 0 and <= 3);
        Locked(() => { p.Session.Character.NationAmity["Japan"] = 0; p.Session.Character.Bags![ViewId.Equipped][1] = new ItemStack { Name = titled, Amount = 1 }; return 0; });
        await Refused(Edo);
        // the pirates want a friend: more than 0 (0.70 handbook EB030802)
        Locked(() => { p.Session.Character.Bags![ViewId.Equipped].Remove(1); p.Session.Character.NationAmity["Crete Pirates"] = 0; return 0; });
        await Refused(Crete);
        Assert.Equal((CitizenRefusal.None, CitizenRefusal.Same), Locked(() =>
        {
            p.Session.Character.NationAmity["Crete Pirates"] = 1;
            return (Nations.MayJoin(p.Session.Character, "Crete Pirates", 40000, Rules), Nations.MayJoin(p.Session.Character, "Greece", 40000, Rules));
        }));
    }

    [ClientInstallFact]
    public void Leaving_is_no_pardon_and_a_skill_title_with_a_noble_name_stays()
    {
        string skill = SkillTitles.Skills.First(key => SkillTitles.Of(key).Contains("Doctor"));
        List<string> earned = SkillTitles.Of(skill).TakeWhile(title => title != "Doctor").Append("Doctor").ToList();
        var doctor = new CharacterRecord { Name = "doctor", Rank = 1, Titles = [.. earned, "Warrior"], Title = "Doctor" };
        Nations.EnsureStart(doctor, Rules);
        doctor.NationAmity["Greece"] = -40;
        Assert.Equal(["Warrior"], Nations.ChangeNation(doctor, "Ming Empire", Rules));
        Assert.Equal((-40, "Doctor", 0), (Nations.Of(doctor, "Greece"), doctor.Title, doctor.Rank));
        Assert.Equal(earned, doctor.Titles);
        // one who has it from the emperor only loses it
        var scholar = new CharacterRecord { Name = "scholar", Rank = 4, Titles = ["Scholar", "Academician", "Zhanshi", "Doctor"], Nation = "Ming Empire" };
        if (earned.Count > 1) Assert.Contains("Doctor", Nations.ChangeNation(scholar, "Greece", Rules));
    }

    [ClientInstallFact]
    public void Old_saves_are_greek_and_bots_come_from_many_countries_and_keep_theirs()
    {
        Assert.Equal("Greece", Nations.NationOf(new CharacterRecord(), Rules));
        var bots = Enumerable.Range(0, 400).Select(i => new CharacterRecord { Name = "Sailor" + i }).ToList();
        Assert.All(bots, bot => Assert.True(Nations.SettleBot(bot, "", Rules)));
        Assert.InRange(bots.Count(bot => bot.Nation == "Greece"), 60, 220);
        Assert.True(bots.Select(bot => bot.Nation).Distinct().Count() >= 8);
        Assert.DoesNotContain(bots, bot => bot.Nation == "Crete Pirates");
        Assert.False(Nations.SettleBot(bots[0], "Spain", Rules));
        var trader = new CharacterRecord { Name = "Trader" };
        Assert.True(Nations.SettleBot(trader, "Spain", Rules));
        Assert.Equal("Spain", trader.Nation);
    }

    [ClientInstallFact]
    public void The_warning_reads_in_every_language()
    {
        string[] lines =
        [
            "Become a citizen of Japan", "So you want to leave Greece and become a citizen of Japan? Read first what it costs you.", "What it costs you",
            "What you lose does not come back, not even if you return to Greece one day.", "Rank lost", "Titles lost", "Amity lost",
            "You keep your reputation (5000), your skill titles, skills, tasks, ships, guild and colony, and your amity with every other nation.",
            "You start again as a Commoner: every title of Japan asks for its reputation, amity and fee anew.", "Titles you lose: Warrior, Hero, Knight.",
            "You wear the Halberd, which asks for a noble title. Take it off first.", "too little amity", "too little silver", "not during a fight", "finish your trade first", "take off what needs your title",
            "Articles in your bag that ask for a noble title: 2. You can use them again once you hold that title in the new country.",
            "You lose your noble rank (Knight), noble titles: 3, amity with Greece: 50. The fee is 5,000 silver coins.",
            "No, I stay a citizen of Greece", "Yes, I want to belong to Japan", "Let me read it once more", "Yes, make me a citizen of Japan",
            "Are you sure? You leave Greece for Japan. Your rank (Knight) and your amity with Greece (50) are lost for good.",
            "You are now a citizen of Japan. Takahisa Tokugawa grants its titles, from the first one on.",
        ];
        foreach (string language in Languages.All.Select(l => l.Code).Where(code => code != "en"))
        {
            Translator text = Localizer.For(fixture.Server!.Settings, Data.Strings).Of(language);
            foreach (string line in lines)
            {
                string said = text.Translate(line);
                Assert.True(said != line && !said.Contains("Greece") && !said.Contains(" you", StringComparison.Ordinal), $"{language}: {line} -> {said}");
            }
        }
    }
}
