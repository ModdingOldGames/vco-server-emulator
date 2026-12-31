using System.Reflection;
using System.Runtime.CompilerServices;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The Attractive Finger Ring of the Valentine letters asks for Voyage 91 and Eloquence 91 (VCO Almanac 1.09, 2008; owner
/// 2026-12-28), old rings and new ones alike. One that is worn stays on. The badge and the necklace of the same quests ask nothing.
/// </summary>
[Collection("server")]
public sealed class ValentineRingTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Ring = "EspRes000453", Badge = "EspRes000451", Necklace = "EspRes000452";
    private const string Voyage = "SKILL_NAVIGATE", Eloquence = "SKILL_SPEECHCRAFT";

    private World World => fixture.Server!.Context.World;

    private async Task<(GameClient Client, List<string> Heard)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return (client, heard);
    }

    private T On<T>(string account, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Last(s => s.InWorld && s.Name == account));
    }

    private static bool Wears(ClientSession s, string item) => s.Bags[ViewId.Equipped].Values.Any(worn => worn.Name == item);

    /// <summary>Puts the article on from the bag, as a right-click does.</summary>
    private static bool PutOn(ClientSession s, string item)
    {
        var (view, slot) = new[] { ViewId.BagEquip, ViewId.BagItems, ViewId.BagArticle }
            .SelectMany(v => (v == ViewId.BagItems ? s.Items : s.Bags[v]).Where(p => p.Value.Name == item).Select(p => (v, p.Key))).First();
        s.MoveGear(view, slot);
        return Wears(s, item);
    }

    private static void Skills(ClientSession s, int voyage, int eloquence)
    {
        Research070Helpers.SetSkill(s.Context, s, Voyage, voyage);
        Research070Helpers.SetSkill(s.Context, s, Eloquence, eloquence);
        Assert.Equal((voyage, eloquence), (s.SkillLevel(Voyage), s.SkillLevel(Eloquence)));
    }

    [Fact]
    public void Only_the_ring_asks_for_a_level_and_bots_keep_to_it()
    {
        Assert.NotNull(fixture.Server);
        Assert.Equal([(Voyage, 91), (Eloquence, 91)], ItemCatalog.RequiredSkills(Ring));
        Assert.Empty(ItemCatalog.RequiredSkills(Badge));
        Assert.Empty(ItemCatalog.RequiredSkills(Necklace));
        Assert.Equal((15, 15, 600), (ItemCatalog.Number(Ring, "AddAT"), ItemCatalog.Number(Ring, "AddDF"), ItemCatalog.Number(Ring, "AddMaxHP")));
        Assert.Equal(22, ItemCatalog.Number(Badge, "AddDF"));
        Assert.Equal(330, ItemCatalog.Number(Necklace, "AddMaxHP"));

        // the bots' own check, which works on the saved character
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic;
        var simulator = (ActivitySimulator)RuntimeHelpers.GetUninitializedObject(typeof(ActivitySimulator));
        typeof(ActivitySimulator).GetField("_progress", any)!.SetValue(simulator, new RecordProgress(fixture.Server!.Context.Data, true));
        MethodInfo may = typeof(ActivitySimulator).GetMethod("MayWear", any)!;
        bool Bot(int voyage, int eloquence, string item)
        {
            var record = new CharacterRecord();
            foreach ((string key, int level) in new[] { (Voyage, voyage), (Eloquence, eloquence) })
            {
                int id = fixture.Server!.Context.Data.Creation.Skills.IndexOf(key);
                if (id >= 0) record.Skills.Add(new SkillEntry { Id = id, Level = level });
                else record.LearnedSkills[key] = level;
            }
            return (bool)may.Invoke(simulator, [record, item])!;
        }
        Assert.False(Bot(90, 91, Ring));
        Assert.False(Bot(91, 90, Ring));
        Assert.True(Bot(91, 91, Ring));
        Assert.True(Bot(1, 1, Badge));
    }

    [ClientInstallFact]
    public async Task It_is_refused_at_90_and_worn_at_91()
    {
        var (client, heard) = await JoinAsync("itvalring");
        using GameClient _ = client;
        async Task Says(string text) => Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Any(h => h.Contains(text)); }, Wait), "not said: " + text);
        Assert.True(On("itvalring", s => s.GiveItem(Ring, 1) && s.GiveItem(Badge, 1) && s.GiveItem(Necklace, 1)));
        Assert.False(On("itvalring", s => { Skills(s, 90, 91); return PutOn(s, Ring); }));
        await Says("you need Voyage Level 91");
        Assert.False(On("itvalring", s => { Skills(s, 91, 90); return PutOn(s, Ring); }));
        await Says("you need Eloquence Level 91");
        Assert.True(On("itvalring", s => { Skills(s, 91, 91); return PutOn(s, Ring); }));
        // the badge and the necklace go on at any level
        Assert.True(On("itvalring", s => { Skills(s, 1, 1); return PutOn(s, Badge) && PutOn(s, Necklace); }));
    }

    [ClientInstallFact]
    public async Task A_ring_worn_from_before_stays_on_after_a_load_until_it_is_taken_off()
    {
        var (client, _) = await JoinAsync("itvalworn");
        On("itvalworn", s =>
        {
            Skills(s, 1, 1);
            s.Bags[ViewId.Equipped][ClientSession.RingSlots[0]] = new ItemStack { Name = Ring, Photo = s.Context.Data.PhotoOf(Ring), Amount = 1 };
            s.Save();
            return 0;
        });
        client.Dispose();
        var until = GameClock.UtcNow + Wait;
        while (GameClock.UtcNow < until)
        {
            lock (World.Sync) if (World.Sessions.All(s => s.Name != "itvalworn")) break;
            await Task.Delay(100);
        }
        var (again, _) = await JoinAsync("itvalworn");
        using GameClient __ = again;
        Assert.True(On("itvalworn", s => Wears(s, Ring)), "the load took it off");
        int with = On("itvalworn", s => s.MaxHp);
        On("itvalworn", s => s.MoveGear(ViewId.Equipped, ClientSession.RingSlots[0]));
        Assert.False(On("itvalworn", s => Wears(s, Ring)));
        Assert.Equal(with - 600, On("itvalworn", s => s.MaxHp));
        Assert.False(On("itvalworn", s => PutOn(s, Ring)), "it went back on below the level");
    }

    [ClientInstallFact]
    public async Task The_reward_names_the_requirement_before_the_exchange_in_every_language()
    {
        QuestBook book = QuestBook.For(fixture.Server!.Context.Settings);
        var (client, _) = await JoinAsync("itvaltext");
        using GameClient __ = client;
        MethodInfo notes = typeof(ClientSession).GetMethod("TalkNotes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (string language in new[] { "en", "de", "fr", "es", "tr", "zh" })
        {
            client.SetLanguage(language);
            Assert.True(await client.PumpUntilAsync(() => On("itvaltext", s => s.Language == language), Wait), language);
            string[] names = On("itvaltext", s => new[] { Voyage, Eloquence }.Select(key => s.Tr(s.Context.Data.NameOf(key))).ToArray());
            foreach (int id in new[] { 597, 600 })
            {
                var (note, log) = On("itvaltext", s => (((List<string>)notes.Invoke(s, [book.Find(id)!])!).Single(n => n.Contains("91")), s.QuestReward(book.Find(id)!, own: true)));
                foreach (string text in new[] { note, log })
                {
                    Assert.Equal(3, text.Split("91").Length);
                    Assert.DoesNotContain("{", text);
                    Assert.All(names, name => Assert.Contains(name, text));
                    if (language != "en") Assert.DoesNotContain("needs", text);
                    if (language != "en") Assert.DoesNotContain("you need", text);
                }
            }
            foreach (int id in new[] { 595, 596, 598, 599 })
                Assert.DoesNotContain("91", On("itvaltext", s => s.QuestReward(book.Find(id)!, own: true)));
        }
        CodexBook codex = CodexBook.Wait(fixture.Server.Context, TimeSpan.FromSeconds(60));
        Assert.Contains(codex.Page("item", Ring).Blocks, b => (b.Text + b.Value).Contains("91") && (b.Text + b.Value).Contains("Eloquence"));
    }
}
