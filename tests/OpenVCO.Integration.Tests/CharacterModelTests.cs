using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Character packs (docs/models.md section 9): the server knows no pack; a character carries a pack id (CharModel, persisted
/// and public), set with /charmodel, and female bots draw one from the emulator.json allow-list.
/// </summary>
[Collection("server")]
public sealed class CharacterModelTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public CharacterModelTests(ServerFixture fixture) => _fixture = fixture;

    [Fact]
    public void Pack_ids_are_short_lowercase_words_and_only_women_draw_one()
    {
        Assert.True(CharacterModels.ValidId("sara"));
        Assert.True(CharacterModels.ValidId("pack_2-b"));
        Assert.False(CharacterModels.ValidId(""));
        Assert.False(CharacterModels.ValidId("Sara"));
        Assert.False(CharacterModels.ValidId("../x"));
        Assert.False(CharacterModels.ValidId(new string('a', 33)));
        Assert.True(PropertyTable.Has(CharacterModels.Property));

        var none = new CharacterModelSettings();
        var all = new CharacterModelSettings { Bots = ["alpha", "beta", "Bad Id"], BotShare = 1 };
        var random = new Random(5);
        Assert.Equal("", CharacterModels.ForBot(none, true, random));
        Assert.Equal("", CharacterModels.ForBot(all, false, random));
        var picks = Enumerable.Range(0, 200).Select(_ => CharacterModels.ForBot(all, true, random)).ToHashSet();
        Assert.Equal(new HashSet<string> { "alpha", "beta" }, picks);
        var half = new CharacterModelSettings { Bots = ["alpha"], BotShare = 0.5 };
        int worn = Enumerable.Range(0, 1000).Count(_ => CharacterModels.ForBot(half, true, random).Length > 0);
        Assert.InRange(worn, 400, 600);
    }

    [Theory]
    [InlineData(200, 180)]
    [InlineData(1000, 900)]
    [InlineData(204, 184)]
    public void Balanced_roster_includes_every_female_pack_and_original(int size, int women)
    {
        var settings = new CharacterModelSettings { Bots = Enumerable.Range(1, 43).Select(i => "model" + i).ToList() };
        var creation = new CreationData { Roles = [new() { Sex = 0 }, new() { Sex = 1 }] };
        Assert.Null(CharacterModels.BalancedLook(settings, creation, 0, 0));
        settings.BalancedFemalePercent = 90;
        settings.Bots.AddRange(["model1", "../invalid"]);
        var roster = Enumerable.Range(0, size).Select(i => CharacterModels.BalancedLook(settings, creation, i, 0)!.Value).ToArray();
        Assert.Equal(women, roster.Count(b => b.Role.Sex == 1));
        Assert.All(roster.Where(b => b.Role.Sex == 0), b => Assert.Empty(b.Model));
        var counts = roster.Where(b => b.Role.Sex == 1).GroupBy(b => b.Model).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(44, counts.Count);
        Assert.Contains("", counts.Keys);
        Assert.All(counts.Values, n => Assert.InRange(n, women / 44, (women + 43) / 44));
    }

    [ClientInstallFact]
    public async Task Charmodel_sets_the_public_property_and_original_clears_it()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itcharmodel", Password = "secret" });
        await client.ConnectAsync();
        await client.LoginAsync();
        await client.EnterWorldAsync(0);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession session;
        lock (_fixture.Server.Context.World.Sync)
            session = _fixture.Server.Context.World.Sessions.Last(s => s.InWorld && s.Account == "itcharmodel");
        Assert.Equal("", session.Properties[CharacterModels.Property]);

        client.Say("/charmodel Sara");
        Assert.True(await client.PumpUntilAsync(() => session.Character.CharModel == "sara", Wait), "model not set");
        Assert.Equal("sara", session.Properties[CharacterModels.Property]);

        client.Say("/charmodel ../evil");
        client.Say("/charmodel original");
        Assert.True(await client.PumpUntilAsync(() => session.Character.CharModel == "", Wait), "model not cleared");
        Assert.Equal("", session.Properties[CharacterModels.Property]);
    }

    [ClientInstallFact]
    public async Task Provisioned_women_bots_wear_allow_listed_packs()
    {
        CharacterModelSettings settings = _fixture.Server!.Context.Settings.CharacterModels;
        List<string> saved = settings.Bots;
        double share = settings.BotShare;
        settings.Bots = ["itpack"];
        settings.BotShare = 1;
        try
        {
            int women = 0;
            foreach (string account in new[] { "ovbotmodela", "ovbotmodelb", "ovbotmodelc", "ovbotmodeld", "ovbotmodele", "ovbotmodelf" })
            {
                using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server.ListPort, Account = account, Password = "secret" });
                await client.ConnectAsync();
                CharacterListMessage list = await client.LoginAsync();
                CharacterSlotInfo slot = list.Slots.First(s => s != null)!;
                var record = _fixture.Server.Context.Accounts.FindCharacter(slot.Name)!;
                bool female = CharacterSex.IsFemale(slot.Face, slot.Body);
                Assert.Equal(female ? "itpack" : "", record.CharModel);
                if (female) women++;
            }
            Assert.True(women > 0, "no woman among the provisioned bots");
        }
        finally
        {
            settings.Bots = saved;
            settings.BotShare = share;
        }
    }
}
