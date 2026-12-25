using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The guild orders for Crinum Lily, 74803 (99) and 75601 (80, and 80 of its seeds): no shop sells either, so a captain has to
/// pick the wild lily of the Semarang Suburb, sow its seeds there and harvest. The way is open, the time is bearable, and the
/// Codex says where.
/// </summary>
[Collection("server")]
public sealed class LilyOrderTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private const string Lily = "IDName00000272", LilySeed = "IDName00004439", HighHoe = "IDName00003405";
    private const int Suburb = 1051999;

    private World World => fixture.Server!.Context.World;
    private GameplayData Gameplay => GameplayData.For(fixture.Server!.Settings);
    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Single(s => s.Name == name));
    }

    /// <summary>Planting level that picks a level 8 plant.</summary>
    private int PickLevel => 1 + (Crops070.ByCrop(Lily)!.Level - 1) * Gameplay.Gathering.LevelsPerMaterialLevel;

    [Client070InstallFact]
    public async Task A_planter_picks_sows_and_harvests_the_lily_in_the_semarang_suburb()
    {
        const string name = "Itlily";
        CropKind kind = Crops070.ByCrop(Lily)!;
        Assert.Equal(LilySeed, kind.Seed);
        ResourceNode field = Gameplay.Nodes.First(n => n.Scene == Suburb && n.Skill == Crops070.Skill);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        client.SystemMessageReceived += m => output.WriteLine(m.Text);
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/go " + Suburb);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Suburb && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
        On(name, s =>
        {
            s.GrantSkill(Crops070.Skill, PickLevel - 1);
            s.Character.UniqueSkills.RemoveAll(u => u.Key == Crops070.BotanyStudy);
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = Crops070.BotanyStudy, Level = Crops070.StuntFor(kind.Level) });
            s.Bags[ViewId.Equipped][1] = new ItemStack { Name = HighHoe, Amount = 1 };
            return 0;
        });
        // the stunt is open long before the plant can be picked
        Assert.True(Crops070.SkillFor(kind.Level) < PickLevel);

        async Task<bool> Pick()
        {
            GatherSpot spot = On(name, s =>
            {
                WildPlants wild = WildPlants.Of(fixture.Server!.Context);
                wild.RegrowAll();
                return wild.Current(s.GatherSpots.First(p => p.Node.Scene == Suburb && WildPlants.IsWildPlant(p) && p.Model == kind.Model));
            });
            client.Say("/heal");
            client.Say(FormattableString.Invariant($"/tp {spot.X} {spot.Z}"));
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(spot.Id) != null, Wait), "the lily is not shown");
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
            client.Interact(spot.Id);
            return await client.PumpUntilAsync(() => client.World.Find(spot.Id) == null, TimeSpan.FromSeconds(5));
        }

        Assert.False(await Pick(), "picked one level too early");
        On(name, s => { s.GrantSkill(Crops070.Skill, PickLevel); return 0; });
        Assert.True(await Pick(), "the lily was not picked");
        Assert.Equal(1, On(name, s => s.Owned(LilySeed)));

        // sow it in the same fields and harvest
        client.Say(FormattableString.Invariant($"/tp {field.X} {field.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        int lilies = On(name, s => s.Owned(Lily));
        client.UseItem(ViewId.BagItems, On(name, s => s.Items.First(i => i.Value.Name == LilySeed).Key));
        Assert.True(await client.PumpUntilAsync(() => FarmDirectory.Of(fixture.Server!.Context).OwnedBy(name).Count == 1, Wait), "the seed was not sown");
        PlantedCrop crop = FarmDirectory.Of(fixture.Server!.Context).OwnedBy(name).Single();
        lock (World.Sync) crop.SownAt -= FarmDirectory.GrowSeconds * 1000L;
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        client.Interact(crop.Id);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.SpoilsView)?.Items.Count == 2, Wait), "no harvest");
        foreach (int slot in client.World.View(ClientSession.SpoilsView)!.Items.Keys.ToList()) client.ClickItem(ClientSession.SpoilsView, slot);
        Assert.True(await client.PumpUntilAsync(() => On(name, s => s.Owned(Lily)) > lilies && On(name, s => s.Owned(LilySeed)) == 1, Wait), "no lilies and seed from the harvest");
    }

    /// <summary>Minutes one planter needs, with nobody else at the plants: a picked wild lily is back after 3-6 minutes, half the picks
    /// also give a lily, every seed is sown at once and gives 1-2 lilies and its seed back after 20 minutes.</summary>
    [ClientInstallTheory]
    [InlineData(74803)]
    [InlineData(75601)]
    public void The_lilies_of_an_order_can_be_grown_in_a_bearable_time(int id)
    {
        QuestDefinition order = Book.Find(id)!;
        Assert.False(Book.IsHidden(id));
        int crops = order.Requires.First(r => r.Name == Lily).Amount, seeds = order.Requires.Where(r => r.Name == LilySeed).Sum(r => r.Amount);
        int plants = ClientSession.BuildGatherSpots(Gameplay, fixture.Server!.Context.Data.Scenes)
            .Count(p => p.Node.Scene == Suburb && WildPlants.IsWildPlant(p) && p.Model == Crops070.ByCrop(Lily)!.Model);
        Assert.Equal(3, plants);
        double regrow = (WildPlants.RespawnMinSeconds + WildPlants.RespawnMaxSeconds) / 120.0, grow = FarmDirectory.GrowSeconds / 60.0;
        double yield = (ClientSession.HarvestCropsMin + ClientSession.HarvestCropsMax) / 2.0, picked = 0, sown = 0, got = 0, minutes = 0;
        var fields = new Queue<(double Ripe, double Seeds)>();
        while (got < crops || picked < seeds)
        {
            minutes++;
            double found = plants / regrow;
            picked += found;
            got += found * WildPlants.CropChancePercent / 100.0;
            double free = found;
            while (fields.TryPeek(out var bed) && bed.Ripe <= minutes) { fields.Dequeue(); got += bed.Seeds * yield; free += bed.Seeds; }
            fields.Enqueue((minutes + grow, free));
            sown += free;
            Assert.True(minutes < 60 * 24, "never done");
        }
        output.WriteLine($"{id}: {crops} lilies, {seeds} seeds, {plants} wild plants: {minutes / 60:F1} hours, {picked:F0} picked, {sown:F0} sown; Planting {PickLevel}, level gate {order.MinLevel}");
        Assert.True(minutes <= 3 * 60, $"{minutes / 60:F1} hours");
    }

    [Client070InstallFact]
    public void The_codex_says_where_the_lily_grows()
    {
        CodexBook book = CodexBook.Wait(fixture.Server!.Context, TimeSpan.FromSeconds(60));
        foreach (string item in new[] { Lily, LilySeed })
        {
            CodexPage page = book.Page("item", item)!;
            Assert.Contains(page.Blocks, b => b.Text.Contains("Planting") && b.Text.Contains("Semarang Suburb"));
        }
        // and the order's page leads there
        foreach (int id in new[] { 74803, 75601 })
            Assert.Contains(book.Page("quest", id.ToString())!.Blocks, b => b.Text.Contains(CodexBook.Link("item", Lily, ItemNameOf(Lily))));
    }

    private string ItemNameOf(string key) => fixture.Server!.Context.Data.NameOf(key);
}
