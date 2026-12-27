using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// An old quest page numbers its quests 1, 2, 3 ... and those numbers were taken for quest ids: 21 drawings and recipes sat on 19
/// quests that never gave them, and two captain's hats were mixed up (owner's yes 2026-12-26). They are where the sources say,
/// every one of them can still be had, an open task is handed in as before, and what a player has learned stays.
/// </summary>
[Collection("server")]
public sealed class QuestDrawingRewardTests(ServerFixture fixture)
{
    private const string FirstMateHat = "IDName00003807", DeputyCaptainHat = "IDName00003810", CaptainHat = "IDName00003813", RecoveryRecipe = "IDName00003652";

    // the reward that was wrong there, by quest
    private static readonly (int Quest, string Drawing)[] Wrong =
    [
        (20, "IDName00003642"), (116, "IDName00003644"), (165, "IDName00003646"), (162, RecoveryRecipe), (55, "IDName00003660"),
        (135, "IDName00003757"), (83, "IDName00003771"), (72, "IDName00003772"), (52, "IDName00003775"), (71, "IDName00003792"),
        (40, "IDName00003794"), (66, "IDName00003797"), (71, "IDName00003797"), (112, "IDName00003805"), (146, FirstMateHat),
        (162, "IDName00003809"), (152, CaptainHat), (180, "IDName00003817"), (182, "IDName00003817"), (183, "IDName00003818"), (185, "IDName00003820"),
    ];

    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    private static string[] Drawings(QuestDefinition quest, RecipeBook recipes)
        => quest.RewardItems.Select(item => item.Name).Where(name => recipes.TaughtBy(name).Any()).Order().ToArray();

    [Client070InstallFact]
    public void Drawings_are_given_by_the_quests_the_sources_name()
    {
        RecipeBook recipes = RecipeBook.For(fixture.Server!.Settings);
        Assert.Equal(21, Wrong.Length);
        foreach ((int quest, string drawing) in Wrong) Assert.DoesNotContain(Book.Find(quest)!.RewardItems, item => item.Name == drawing);
        Assert.Equal([FirstMateHat], Drawings(Book.Find(75103)!, recipes));
        Assert.Equal([CaptainHat], Drawings(Book.Find(75303)!, recipes));
        Assert.Equal([DeputyCaptainHat], Drawings(Book.Find(75401)!, recipes));
        Assert.Equal([RecoveryRecipe], Drawings(Book.Find(75703)!, recipes));
        Assert.True(Book.IsHidden(75703));

        // nothing became unobtainable
        QuestCompletability check = QuestCompletability.Check(fixture.Server.Settings, fixture.Server.Context.Data, Book);
        foreach (string drawing in Wrong.Select(w => w.Drawing).Append(DeputyCaptainHat).Distinct()) Assert.Contains(drawing, check.Obtainable);
    }

    [Client070InstallFact]
    public async Task An_open_task_is_handed_in_for_the_corrected_reward_and_what_was_learned_stays()
    {
        const string name = "Itrewards";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name.ToLowerInvariant(), Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server.Context;
        RecipeBook recipes = RecipeBook.For(context.Settings);
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer(name)!;
            // the drawing of the old, wrong reward: learned before
            Research070Helpers.SetSkill(context, s, "SKILL_SEWING", 91);
            Assert.True(s.GiveItem("IDName00003805", 1));
            (int slot, ItemStack paper) = s.Bags.Values.Append(s.Items).SelectMany(bag => bag).First(cell => cell.Value.Name == "IDName00003805");
            Assert.True(s.TryLearnDrawing(slot, paper));
            Assert.True(s.GiveItem(DeputyCaptainHat, 1));

            foreach ((int id, string reward) in new[] { (75103, FirstMateHat), (75303, CaptainHat), (75401, DeputyCaptainHat) })
            {
                QuestDefinition quest = Book.Find(id)!;
                int[] before = [s.Owned(FirstMateHat), s.Owned(CaptainHat), s.Owned(DeputyCaptainHat)];
                s.SetMoney(quest.Fee + 1000);
                foreach (var bag in s.Bags.Values.Append(s.Items))
                    foreach (int cell in bag.Where(c => quest.Requires.Any(r => r.Name == c.Value.Name)).Select(c => c.Key).ToList()) bag.Remove(cell);
                // taken before the change
                s.Character.Quests.Add(new QuestProgress { Id = id, Date = "2026-12-20", Terms = QuestProgress.CurrentTerms });
                foreach (QuestItem item in quest.Requires) Assert.True(s.GiveItem(item.Name, item.Amount), $"{id}: no room for {item.Name}");
                s.OnNpcTalked(quest.ReturnTo);
                Assert.True(s.QuestCompleted(id), $"{id} not handed in");
                string[] hats = [FirstMateHat, CaptainHat, DeputyCaptainHat];
                for (int i = 0; i < hats.Length; i++) Assert.Equal(before[i] + (hats[i] == reward ? 1 : 0), s.Owned(hats[i]));
            }
            // talks that gave a drawing by mistake: done as before, without it
            foreach (int id in new[] { 116, 180 })
            {
                s.Character.Quests.Add(new QuestProgress { Id = id, Date = "2026-12-20", Terms = QuestProgress.CurrentTerms });
                s.OnNpcTalked(Book.Find(id)!.ReturnTo);
                Assert.True(s.QuestCompleted(id), $"{id} not handed in");
            }
            Assert.Equal((0, 0), (s.Owned("IDName00003644"), s.Owned("IDName00003817")));
            Assert.All(recipes.TaughtBy("IDName00003805"), recipe => Assert.True(s.KnowsRecipe(recipe)));
        }
    }
}
