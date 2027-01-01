using System.Reflection;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Exchanges that took 3,000,000 silver or more and had no article to give: offered to nobody, and a save that still
/// has one open loses nothing.</summary>
[Collection("server")]
public sealed class WithdrawnExchangeTests(ServerFixture fixture)
{
    private const string Mask = "EspRes000015", Flute = "IDName00004403";

    public static readonly int[] Exchanges = [93, 94, 107, 131, 144, .. Enumerable.Range(151, 8), .. Enumerable.Range(162, 11), 429, 430, 431, 432];

    /// <summary>The rule (hidden, takes silver, gives no article) also reads what the start hides for other reasons: it may close these and
    /// no other.</summary>
    [Fact]
    public void The_rule_closes_these_exchanges_and_no_other()
    {
        QuestBook book = QuestBook.For(fixture.Server!.Settings);
        Assert.NotEmpty(book.Hidden);
        Assert.Equal(Exchanges, book.Quests.Where(book.Withdrawn).Select(q => q.Id).Order().ToArray());
        // none is a step that another task waits for
        Assert.DoesNotContain(book.Quests, q => !book.IsHidden(q.Id) && (q.Prerequisites.Any(Exchanges.Contains) || q.PrerequisiteAny.Any(Exchanges.Contains)));
    }

    /// <summary>The holy water (108) follows the lobster specimen (106), for whoever never saw 107 and for whoever has done it.</summary>
    [Fact]
    public void The_fishing_contest_goes_on_without_the_specimen_maker()
    {
        QuestBook book = QuestBook.For(fixture.Server!.Settings);
        QuestDefinition water = book.Find(108)!;
        Assert.False(book.StepReached(water, id => id is >= 102 and <= 105));
        Assert.True(book.StepReached(water, id => id is >= 102 and <= 106));
        Assert.True(book.StepReached(water, id => id is >= 102 and <= 107));
        Assert.Equal((108, 0), (book.Find(106)!.Next, book.Find(107)!.Next));
    }

    /// <summary>213 promises 100 Rosemary Seeds and gives them.</summary>
    [Fact]
    public void The_promised_seeds_are_given()
    {
        QuestItem seeds = Assert.Single(QuestBook.For(fixture.Server!.Settings).Find(213)!.RewardItems);
        Assert.Equal(("IDName00004426", 100), (seeds.Name, seeds.Amount));
        Assert.True(ItemCatalog.Find(seeds.Name) != null);
    }

    [Fact]
    public void Nobody_is_offered_an_exchange_without_its_prize()
    {
        QuestBook book = QuestBook.For(fixture.Server!.Settings);
        Assert.All(Exchanges, id => Assert.True(book.IsHidden(id) && book.Withdrawn(book.Find(id)!), $"{id} is not withdrawn"));
        // the three whose purified jewel is an article of the game stay
        Assert.All(new[] { 159, 160, 161 }, id => Assert.False(book.IsHidden(id) || book.Withdrawn(book.Find(id)!), $"{id} is gone"));
    }

    /// <summary>The owner's list of 31 December: asked for by number at its own giver, as a client could, none of them is taken.</summary>
    [Fact]
    public async Task None_of_them_can_be_taken()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "notaken", Password = "secret" });
        await client.JoinAsync("notaken");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("notaken")!;
            QuestBook book = QuestBook.For(context.Settings);
            s.SetVocationLevel(60);
            s.SetMoney(90_000_000);
            foreach (int id in new[] { 93, 94, 107, 131, 144, 429, 430, 432 })
            {
                QuestDefinition quest = book.Find(id)!;
                Assert.DoesNotContain(s.OfferedBy(quest.Giver), offered => offered.Id == id);
                s.AcceptQuest(quest.Giver, quest);
                Assert.False(s.QuestActive(id) || s.QuestCompleted(id), $"{id} was taken");
            }
            Assert.Equal(90_000_000, s.Money);

            // the same way takes a task that is offered
            QuestDefinition open = book.Quests.First(q => q.Giver != 0 && q.GiveItems.Count == 0 && q.TravelTo == 0 && q.MoveRequired == 0 && q.Company.Length == 0 && s.QuestAvailable(q));
            s.AcceptQuest(open.Giver, open);
            Assert.True(s.QuestActive(open.Id), $"{open.Id} was not taken");
        }
    }

    [Fact]
    public async Task An_open_exchange_is_closed_and_takes_nothing()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "withdrawn", Password = "secret" });
        var heard = new List<string>();
        client.SystemMessageReceived += message => { lock (heard) heard.Add(message.Text); };
        await client.JoinAsync("withdrawn");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("withdrawn")!;
            QuestBook book = QuestBook.For(context.Settings);
            s.SetMoney(90_000_000);
            Assert.True(s.GiveItem(Mask, 2) && s.GiveItem(Flute, 2));
            void Untouched()
            {
                Assert.Equal((90_000_000, 2, 2), (s.Money, s.Owned(Mask), s.Owned(Flute)));
                Assert.All(Exchanges, id => Assert.False(s.QuestActive(id) || s.QuestCompleted(id), $"{id} is still open, or done"));
            }

            // as a save of an older version stands when its captain comes in
            foreach (int id in Exchanges) s.Character.Quests.Add(new QuestProgress { Id = id });
            s.Character.Quests.Add(new QuestProgress { Id = 160 });
            s.SendProgress();
            Untouched();
            Assert.True(s.QuestActive(160));

            // and at the hand-in, whatever way led there, also after a yes to the fee
            MethodInfo handIn = typeof(ClientSession).GetMethod("HandInQuest", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (int id in Exchanges)
            {
                var progress = new QuestProgress { Id = id, Count = 1 };
                s.Character.Quests.Add(progress);
                Assert.False((bool)handIn.Invoke(s, [book.Find(id)!, progress, null, true])!);
            }
            Untouched();
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (heard) return heard.Count(t => t.EndsWith("This exchange is no longer offered. You keep your silver and your articles.", StringComparison.Ordinal)) >= 2 * Exchanges.Length; }, TimeSpan.FromSeconds(10)), "not told");
    }
}
