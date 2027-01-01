using System.Reflection;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>What the words of a task promise is given: tickets, seeds, a letter, a pet in its whistle, and the effects of one hour behind
/// the "mystic gift".</summary>
[Collection("server")]
public sealed class QuestGiftTests(ServerFixture fixture)
{
    private const string Whistle = "IDName_call0010", Rosemary = "IDName00000259", Medicine = "BF0511";

    private static readonly Dictionary<int, string> Effects = new()
    {
        [401] = "BF1005", [402] = "BF1007", [403] = "BF1009", [404] = "BF1009", [405] = "BF1009", [406] = "BF1009",
        [415] = "BF1006", [417] = "BF1010", [418] = "BF1010", [419] = "BF1010", [420] = "BF1010",
    };

    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    [Fact]
    public void The_gifts_stand_in_the_tasks()
    {
        Assert.Equal(Effects.Keys.Order(), Book.Quests.Where(q => q.RewardBuff.Length > 0).Select(q => q.Id).Order());
        foreach ((int id, string key) in Effects)
        {
            QuestDefinition quest = Book.Find(id)!;
            Assert.Equal(key, quest.RewardBuff);
            Assert.False(quest.Repeatable || quest.CooldownHours > 0 || Book.IsHidden(id), $"{id}: once a captain");
            Assert.Contains("one hour", quest.Offer);
            Assert.False(fixture.Server!.Context.Data.Buffs.Find(key)!.RealTime, $"{key}: an hour of play");
        }
        Assert.Equal((41, 51), (Book.Find(401)!.MinLevel, Book.Find(415)!.MinLevel));
        foreach ((int id, string item, int amount) in new[] { (84, "propDJ3116", 1), (85, "propDJ3117", 1), (252, "IDName00004436", 100), (214, Whistle, 1) })
        {
            QuestItem given = Assert.Single(Book.Find(id)!.RewardItems);
            Assert.Equal((item, amount), (given.Name, given.Amount));
        }
        Assert.DoesNotContain(Book.Quests, q => !Book.IsHidden(q.Id) && q.Offer.Contains("mystic gift", StringComparison.OrdinalIgnoreCase));
    }

    private async Task WithCaptain(string name, Action<ClientSession> act)
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) act(context.World.FindPlayer(name)!);
    }

    private bool HandIn(ClientSession s, int id)
    {
        QuestProgress? open = s.Character.Quests.Find(q => q.Id == id);
        if (open == null) s.Character.Quests.Add(open = new QuestProgress { Id = id, Count = 1 });
        MethodInfo handIn = typeof(ClientSession).GetMethod("HandInQuest", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (bool)handIn.Invoke(s, [Book.Find(id)!, open, null, true])!;
    }

    [Client070InstallFact]
    public Task The_hour_counts_once_and_the_stronger_medicine_wins() => WithCaptain("gifthour", s =>
    {
        Assert.Contains("for one hour", s.QuestReward(Book.Find(403)!));
        Assert.True(HandIn(s, 403));
        Assert.Equal((30, 30, 0), (s.BuffEffect("AT"), s.BuffEffect("DF"), s.BuffEffect("Hit")));
        Assert.True(HandIn(s, 404));
        Assert.Equal((30, 1), (s.BuffEffect("AT"), s.BuffStacks("BF1009")));
        // the higher training takes the place of the lower one
        Assert.True(HandIn(s, 417));
        Assert.Equal((30, 15, false), (s.BuffEffect("AT"), s.BuffEffect("Hit"), s.HasBuff("BF1009")));
        // the medicine is stronger: it counts alone, whichever came first, and the training is there again when it ends
        Assert.True(s.ApplyBuff(Medicine, 60, "test"));
        Assert.Equal((60, 60, 15), (s.BuffEffect("AT"), s.BuffEffect("DF"), s.BuffEffect("Hit")));
        Assert.True(HandIn(s, 418));
        Assert.Equal((60, true), (s.BuffEffect("AT"), s.HasBuff(Medicine)));
        Assert.True(s.RemoveBuff(Medicine));
        Assert.Equal(30, s.BuffEffect("AT"));
        // done once is done
        Assert.All(new[] { 403, 404, 417, 418 }, id => Assert.False(s.QuestAvailable(Book.Find(id)!), $"{id} is offered again"));
    });

    /// <summary>401 and 415 are offered later than before: whoever has one open keeps it and gets the hour.</summary>
    [Client070InstallFact]
    public Task A_sea_task_taken_before_the_new_level_still_pays() => WithCaptain("giftsea", s =>
    {
        Assert.True(s.ProfessionLevel < 41);
        s.Character.Quests.Add(new QuestProgress { Id = 401 });
        s.Character.Quests.Add(new QuestProgress { Id = 415 });
        s.SendProgress();
        Assert.True(s.QuestActive(401) && s.QuestActive(415));
        Assert.True(HandIn(s, 401));
        Assert.Equal((10, 10), (s.BuffEffect("CannonDamagePercent"), s.BuffEffect("CannonDefencePercent")));
        Assert.True(HandIn(s, 415));
        Assert.Equal((15, 15), (s.BuffEffect("CannonDamagePercent"), s.BuffEffect("CannonDefencePercent")));
    });

    [Client070InstallFact]
    public Task The_hare_waits_in_its_whistle() => WithCaptain("gifthare", s =>
    {
        Assert.True(s.GiveItem(Rosemary, 100));
        // no room: the task stays open and nothing is taken
        var filled = new List<int>();
        for (int slot = 1; slot <= 200; slot++)
            if (s.Items.TryAdd(slot, new ItemStack { Name = "NEW_004", Amount = 1 })) filled.Add(slot);
        Assert.False(HandIn(s, 214));
        Assert.True(s.QuestActive(214));
        Assert.Equal((100, 0), (s.Owned(Rosemary), s.Owned(Whistle)));
        foreach (int slot in filled) s.Items.Remove(slot);

        Assert.True(HandIn(s, 214));
        Assert.Equal(0, s.Owned(Rosemary));
        (int at, ItemStack whistle) = Assert.Single(s.Items, item => item.Value.Name == Whistle);
        Assert.NotNull(whistle.Pet);
        // a full pet roster takes no whistle, and the whistle stays where it is
        s.Character.PetCapacity = 0;
        s.ManagePets("add", at.ToString(), []);
        Assert.Same(whistle, s.Items[at]);
        s.Character.PetCapacity = 10;
        s.ManagePets("add", at.ToString(), []);
        Assert.Contains(s.Character.PetRoster, item => item.Pet?.Id == whistle.Pet!.Id);
    });

    [Fact]
    public Task One_letter_comes_from_the_wolf_hunt() => WithCaptain("giftletter", s =>
    {
        Assert.True(HandIn(s, 591));
        Assert.Equal(1, s.Owned("propDJ3178") + s.Owned("propDJ3179"));
    });
}
