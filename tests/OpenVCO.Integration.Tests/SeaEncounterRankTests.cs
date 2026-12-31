using System.Reflection;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Who attacks at sea (owner's decision 2026-12-25, docs/sea-combat.md section 4): one Raiding ship, never of a higher rank than
/// the captain's ship; and the ships tasks ask for that no longer attack are sighted instead and fight only when chased.
/// </summary>
[Collection("server")]
public sealed class SeaEncounterRankTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SeaEncounterRankTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;
    private SeaWorld Sea => SeaWorld.Of(Context);

    private T On<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private static async Task Pump(GameClient client, int ms) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    /// <summary>A starter ship in the offshore scene of a port of this region.</summary>
    private async Task<(GameClient Client, ClientSession Session, List<string> Scripts)> AfloatAsync(string account, string region)
    {
        SeaRegion waters = Sea.Combat.RegionOf(region)!;
        int scene = GameplayData.For(Context.Settings).Ports.First(p => p.Groups.Count > 0 && waters.Ports.Contains(p.Place, StringComparer.OrdinalIgnoreCase)
            && Sea.EncounterScene(p.Groups[0] * 1000 + 3)).Groups[0] * 1000 + 3;
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"not in scene {scene}");
        await Pump(client, 500);
        ClientSession session = On(() => Context.World.Sessions.First(s => s.Name.Equals(account, StringComparison.OrdinalIgnoreCase) && s.InWorld));
        Assert.Equal(region, On(() => Sea.RegionAt(session)?.Key));
        return (client, session, scripts);
    }

    private void Clear(ClientSession session) => On(() =>
    {
        if (Sea.PendingFor(session) != null) Sea.AnswerEncounter(session, pay: true);
        foreach (SeaNpcState ship in Sea.EncounterShipsOf(session).ToList()) Sea.Despawn(ship.Definition.Id);
        return 0;
    });

    [Theory]
    [InlineData(6, 0, 1)]
    [InlineData(6, 1, 1)]
    [InlineData(6, 2, 2)]
    [InlineData(3, 5, 3)]
    [InlineData(13, 9, 9)]
    public void The_rank_never_passes_the_ships_level(int rank, int tier, int expected)
        => Assert.Equal(expected, TradeRules.CapByShip(new EncounterRules(), rank, tier));

    [Fact]
    public void Attackers_come_alone_at_every_rank()
    {
        EncounterRules rules = SeaContent.Load(Context.Settings).Encounters;
        var random = new Random(4);
        for (int rank = 1; rank <= 13; rank++)
            for (int i = 0; i < 20; i++) Assert.Equal(1, TradeRules.Attackers(rules, rank, random));
        Assert.Equal(["Raiding"], rules.EncounterKinds);
        Assert.True(rules.RankCappedByShip);
    }

    [Fact]
    public void Every_raider_and_smuggler_a_task_asks_for_belongs_to_some_waters()
    {
        SeaCombatData combat = SeaContent.Load(Context.Settings);
        var afloat = (from region in combat.Regions
                      from rank in Enumerable.Range(region.MinRank, region.MaxRank - region.MinRank + 1)
                      from kind in combat.Encounters.QuestShipKinds
                      select $"{region.ShipPrefix} {combat.RankOf(rank).Name} {kind} Ship").ToList();
        var wanted = (from quest in QuestBook.For(Context.Settings).Quests
                      where quest.Kind == QuestKind.Kill
                      from name in quest.Targets.Count > 0 ? quest.Targets.Select(t => t.Name) : [quest.TargetName]
                      where name.EndsWith("Raiding Ship", StringComparison.Ordinal) || name.EndsWith("Smuggling Ship", StringComparison.Ordinal)
                      select (quest.Id, Name: name)).ToList();
        _output.WriteLine($"{wanted.Count} task targets");
        Assert.True(wanted.Count > 25, "the task targets were not found");
        Assert.Empty(wanted.Where(w => !afloat.Any(ship => QuestNames.Matches(w.Name, ship))));
    }

    [ClientInstallFact]
    public async Task A_small_ship_with_dear_goods_meets_one_raider_of_rank_one_off_Gibraltar()
    {
        (GameClient client, ClientSession session, _) = await AfloatAsync("rankcap", "Gibraltar");
        using GameClient _1 = client;
        string dear = On(() => Context.Data.Items.Goods.Keys.First(k => session.TradeGoods(k) && ItemCatalog.Number(k, "Level", 1) >= 5));
        try
        {
            On(() => session.Cargo[1] = new ItemStack { Name = dear, Amount = 3 });
            Assert.True(On(() => SeaWorld.CargoLevel(session)) >= 5);
            Assert.Equal(0, On(() => session.ShipTier));
            Assert.Equal(1, On(() => Sea.EncounterRankFor(session)));
            for (int i = 0; i < 20; i++)
            {
                PendingEncounter? pending = On(() => { Sea.Random = new Random(i); return Sea.BeginEncounter(session); });
                Assert.NotNull(pending);
                Assert.Equal((1, 1, "Raiding", false), (pending!.Rank, pending.Count, pending.Kind, pending.Quarry));
                // withdrawn without a fight for the next one
                On(() => { session.SetMoney(100_000); Sea.AnswerEncounter(session, pay: true); return 0; });
            }
        }
        finally { Clear(session); }
    }

    [ClientInstallTheory]
    [InlineData(817, "Gibraltar", 4, "Raiding")]
    [InlineData(990502, "Gibraltar", 4, "Raiding")]
    [InlineData(5090200, "Gibraltar", 4, "Raiding")]
    [InlineData(62204, "Crete", 2, "Raiding")]
    [InlineData(62404, "Crete", 1, "Smuggling")]
    [InlineData(63003, "Crete", 1, "Smuggling")]
    [InlineData(63202, "Crete", 1, "Smuggling")]
    [InlineData(814, "Corsica", 3, "Smuggling")]
    [InlineData(4040050, "Corsica", 3, "Smuggling")]
    public async Task A_tasks_ship_is_sighted_by_a_starter_ship_and_waits_for_his_word(int quest, string region, int rank, string kind)
    {
        (GameClient client, ClientSession session, List<string> scripts) = await AfloatAsync("quarry" + quest, region);
        using GameClient _1 = client;
        try
        {
            Assert.Null(On(() => Sea.QuestShipFor(session)));
            // as a character file of an earlier release holds it: the task, nothing about ships
            On(() => { session.Character.Quests.Add(new QuestProgress { Id = quest }); return 0; });
            Assert.Equal((rank, kind), On(() => Sea.QuestShipFor(session)));
            Assert.Equal(1, On(() => Sea.EncounterRankFor(session)));

            // let go: no fight
            PendingEncounter? sighted = On(() => Sea.SightQuestShip(session));
            Assert.True(sighted is { Quarry: true, Count: 1, Bribe: 0 });
            Assert.Equal((1, rank), (sighted!.Rank, sighted.NamedRank)); // a starter ship: the lowest rank under the task's name
            Assert.True(await client.PumpUntilAsync(() => { lock (scripts) return scripts.Any(s => s.StartsWith("ShowQBox", StringComparison.Ordinal) && s.Contains("PirateAnswer 0")); }, Wait), "no question");
            client.Command(SeaWorld.PirateAnswerCommand + " 1");
            Assert.True(await client.PumpUntilAsync(() => On(() => Sea.PendingFor(session)) == null, Wait), "she was not let go");
            Assert.Empty(On(() => Sea.EncounterShipsOf(session).ToList()));

            // give chase: that ship alone
            Assert.NotNull(On(() => Sea.SightQuestShip(session)));
            client.Command(SeaWorld.PirateAnswerCommand + " 0");
            Assert.True(await client.PumpUntilAsync(() => On(() => Sea.EncounterShipsOf(session).Any()), Wait), "no fight");
            SeaNpcState ship = Assert.Single(On(() => Sea.EncounterShipsOf(session).ToList()));
            QuestDefinition task = QuestBook.For(Context.Settings).Quests.First(q => q.Id == quest);
            AssertStrengthAndName(ship.Definition, task, region, rank, strength: 1, kind);

            // sunk ships count, and a finished task asks for none
            On(() => { for (int i = 0; i < task.Count; i++) session.OnSeaNpcSunk(ship.Definition.Name); return 0; });
            Assert.Null(On(() => Sea.QuestShipFor(session)));
        }
        finally { Clear(session); }
    }

    /// <summary>The name and look of the task's rank; everything that fights, pays and drops from the rank that really comes.</summary>
    private void AssertStrengthAndName(SeaNpcDefinition ship, QuestDefinition task, string region, int named, int strength, string kind)
    {
        SeaCombatData combat = Sea.Combat;
        string prefix = combat.RegionOf(region)!.ShipPrefix;
        SeaNpcDefinition real = SeaContent.Pirate(combat, 1, ship.Scene, prefix, strength, kind, 0f, 0f);
        SeaNpcDefinition shown = SeaContent.Pirate(combat, 1, ship.Scene, prefix, named, kind, 0f, 0f);
        Assert.True(QuestNames.Matches(task.TargetName, ship.Name), ship.Name);
        Assert.Equal(shown.Name, ship.Name);
        Assert.Equal((real.Rank, real.Level, real.Hull, real.Sail, real.Sailors, real.Cannons, real.Cannon, real.Gold, real.Reputation, real.HitExperiencePercent, real.HitPercent, real.FleePercent),
            (ship.Rank, ship.Level, ship.Hull, ship.Sail, ship.Sailors, ship.Cannons, ship.Cannon, ship.Gold, ship.Reputation, ship.HitExperiencePercent, ship.HitPercent, ship.FleePercent));
        // dressed as the rank she is named after
        shown.Id = ship.Id;
        On(() => { (float x, float z) = (ship.X, ship.Z); Sea.Dress(shown, SeaShipLooks.Pirate, prefix, ship.Scene, x, z); return 0; });
        Assert.Equal((shown.Model, shown.Color, shown.SailCloth, shown.Flag), (ship.Model, ship.Color, ship.SailCloth, ship.Flag));
    }

    [Theory]
    [InlineData(4, 0, 1)]
    [InlineData(4, 1, 1)]
    [InlineData(4, 3, 3)]
    [InlineData(4, 5, 4)] // never stronger than the task's own rank
    [InlineData(1, 6, 1)]
    public void A_tasks_ship_is_as_strong_as_the_captains_ship_and_never_stronger_than_her_name(int rank, int tier, int expected)
        => Assert.Equal(expected, TradeRules.QuestShipRank(new EncounterRules(), rank, tier));

    /// <summary>The task as an rc12 character file holds it (Id and Count, nothing about ships), half done, read back from a save.</summary>
    [ClientInstallTheory]
    [InlineData(817, 4, "Raiding", "Gibraltar")]
    [InlineData(990502, 2, "Raiding", "Gibraltar")]
    [InlineData(5090200, 1, "Raiding", "Gibraltar")]
    [InlineData(814, 7, "Smuggling", "Corsica")]
    public async Task A_task_open_in_an_rc12_save_is_finished_against_a_ship_of_the_captains_rank(int quest, int done, string kind, string region)
    {
        string account = "rcquarry" + quest;
        (GameClient first, _, _) = await AfloatAsync(account, region);
        first.Dispose();
        Assert.True(await UntilAsync(() => On(() => !Context.World.Sessions.Any(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase)))), "still in the world");
        string path = TestFolders.New("rcquarry", ".json");
        await File.WriteAllTextAsync(path, $$$"""{"{{{account}}}":{"Characters":[{"Name":"{{{account}}}","Quests":[{"Id":{{{quest}}},"Count":{{{done}}}}]}]}}""");
        List<QuestProgress> saved = Assert.Single(new AccountRepository(new JsonAccountBackend(path)).AllCharacters()).Quests!;
        On(() => { Context.Accounts.FindCharacter(account)!.Quests = saved; return 0; });

        (GameClient client, ClientSession session, _) = await AfloatAsync(account, region);
        using GameClient _1 = client;
        try
        {
            QuestDefinition task = QuestBook.For(Context.Settings).Quests.First(q => q.Id == quest);
            QuestProgress Progress() => session.Character.Quests!.First(q => q.Id == quest);
            Assert.Equal(done, On(() => Progress().Count));
            int named = On(() => Sea.QuestShipFor(session))!.Value.Rank;
            for (int left = task.Count - done; left > 0; left--)
            {
                Assert.NotNull(On(() => Sea.SightQuestShip(session)));
                client.Command(SeaWorld.PirateAnswerCommand + " 0");
                Assert.True(await client.PumpUntilAsync(() => On(() => Sea.EncounterShipsOf(session).Any()), Wait), "no fight");
                SeaNpcState ship = Assert.Single(On(() => Sea.EncounterShipsOf(session).ToList()));
                AssertStrengthAndName(ship.Definition, task, region, named, strength: 1, kind);
                On(() => { session.OnSeaNpcSunk(ship.Definition.Name); Sea.Despawn(ship.Definition.Id); return 0; });
            }
            Assert.Equal(task.Count, On(() => Progress().Count));
            Assert.Null(On(() => Sea.QuestShipFor(session)));
        }
        finally { Clear(session); }
    }

    /// <summary>The first task of the Black Pennant asks for one Peg Leg raider off Corsica; the battlefield there has armed ships only. With
    /// the worst dice she is sighted after ten minutes under way on the world map; before, never.</summary>
    [ClientInstallFact]
    public async Task A_tasks_ship_is_sighted_after_ten_minutes_whatever_the_dice_say()
    {
        (GameClient client, ClientSession session, _) = await AfloatAsync("quarrysure", "Corsica");
        using GameClient _1 = client;
        MethodInfo roll = typeof(SeaWorld).GetMethod("RollQuestShip", BindingFlags.Instance | BindingFlags.NonPublic)!;
        EncounterRules rules = Sea.Combat.Encounters;
        int sure = rules.QuestShipSureSeconds;
        try
        {
            On(() =>
            {
                session.Character.Quests.Add(new QuestProgress { Id = 9630101 });
                Random dice = Sea.Random;
                float chart = Context.Settings.World.WorldMapCoordinateSpeed(session.ShipSpeed);
                long leg = (long)(100_000 / chart); // 100 units on the world map
                _output.WriteLine($"a starter ship makes {session.ShipSpeed:F1} units a second offshore, {chart:F2} on the world map: by the dice alone {100 / rules.QuestShipChancePercentPer100Units * 100 / chart / 60:F0} minutes on average there, {100 / rules.QuestShipChancePercentPer100Units * 100 / session.ShipSpeed / 60:F0} offshore");
                try
                {
                    Sea.Random = new NeverLucky();
                    long now = 1_000_000_000;
                    int? Minutes()
                    {
                        long start = now;
                        for (int i = 0; i < 200; i++, now += leg)
                            if ((bool)roll.Invoke(Sea, [session, now])!) return (int)((now - start) / 60_000);
                        return null;
                    }
                    rules.QuestShipSureSeconds = 0;
                    Assert.Null(Minutes());
                    rules.QuestShipSureSeconds = sure;
                    Assert.InRange(Minutes() ?? 999, 9, 12);
                    Assert.Contains("Corsica Peg Leg Raiding Ship", Sea.PendingFor(session)!.Group);
                }
                finally { Sea.Random = dice; rules.QuestShipSureSeconds = sure; }
                return 0;
            });
        }
        finally { Clear(session); }
    }

    private sealed class NeverLucky : Random
    {
        public override double NextDouble() => 0.999999;
    }

    private static async Task<bool> UntilAsync(Func<bool> done)
    {
        for (int i = 0; i < 100 && !done(); i++) await Task.Delay(100);
        return done();
    }

    [ClientInstallFact]
    public async Task No_answer_lets_a_tasks_ship_go_and_the_ordinary_attack_keeps_its_place()
    {
        (GameClient client, ClientSession session, _) = await AfloatAsync("quarrylate", "Gibraltar");
        using GameClient _1 = client;
        int seconds = Sea.Combat.Encounters.AnswerSeconds;
        try
        {
            On(() => { session.Character.Quests.Add(new QuestProgress { Id = 817 }); Sea.Combat.Encounters.AnswerSeconds = 1; return 0; });
            Assert.NotNull(On(() => Sea.SightQuestShip(session)));
            Assert.True(await client.PumpUntilAsync(() => On(() => Sea.PendingFor(session)) == null, Wait), "the sighting did not lapse");
            await Pump(client, 500);
            Assert.Empty(On(() => Sea.EncounterShipsOf(session).ToList()));
            // the sighting took nothing from the ordinary dice, and what attacks is still the small raider
            Assert.True(On(() => Sea.MayAmbush(session)));
            PendingEncounter? attack = On(() => Sea.BeginEncounter(session));
            Assert.True(attack is { Quarry: false, Rank: 1, Kind: "Raiding" });
        }
        finally
        {
            On(() => { Sea.Combat.Encounters.AnswerSeconds = seconds; return 0; });
            Clear(session);
        }
    }

    [ClientInstallFact]
    public async Task Where_the_usual_raider_counts_for_the_task_no_other_is_sighted()
    {
        (GameClient client, ClientSession session, _) = await AfloatAsync("quarryusual", "Crete");
        using GameClient _1 = client;
        On(() => { session.Character.Quests.Add(new QuestProgress { Id = 62202 }); return 0; });
        Assert.Null(On(() => Sea.QuestShipFor(session)));
    }

    /// <summary>A company's task sends a captain out with an empty hold, which raiders seldom trouble: its ship is sighted, to sink or
    /// to board, also when she is the usual raider, and fights no harder than he can.</summary>
    [ClientInstallTheory]
    [InlineData(9611001, "Cape")]
    [InlineData(9630101, "Corsica")]
    [InlineData(9630201, "Corsica")]
    [InlineData(9630402, "Corsica")]
    [InlineData(9631502, "Corsica")]
    public async Task The_ship_of_a_companys_task_is_sighted(int quest, string region)
    {
        (GameClient client, ClientSession session, _) = await AfloatAsync("company" + quest, region);
        using GameClient _1 = client;
        On(() => { session.Character.Quests.Add(new QuestProgress { Id = quest }); return 0; });
        Assert.Equal("Raiding", On(() => Sea.QuestShipFor(session))?.Kind);
        Assert.Equal(1, On(() => Sea.SightQuestShip(session))?.Rank);
        Clear(session);
    }

    [Fact]
    public void Every_open_sea_ship_of_the_companies_is_in_that_test()
    {
        int[] tested = GetType().GetMethod(nameof(The_ship_of_a_companys_task_is_sighted))!.GetCustomAttributes(typeof(InlineDataAttribute), false)
            .Select(a => (int)((InlineDataAttribute)a).GetData(null!).Single()[0]).Order().ToArray();
        Assert.Equal(QuestBook.For(Context.Settings).Quests.Where(q => q.Company.Length > 0 && q.Kind is QuestKind.Kill or QuestKind.Board && q.Company.Length > 0
            && (q.TargetName.EndsWith(" Ship") || q.Targets.Any(t => t.Name.EndsWith(" Ship")))).Select(q => q.Id).Order(), tested);
    }
}
