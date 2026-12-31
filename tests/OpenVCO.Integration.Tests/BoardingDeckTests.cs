using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The boarding deck fight (BoardingDirectory, docs/research/boarding.md): a grapple that holds moves the captain onto a copy
/// of deck scene 1016014 against the NPC ship's captain and sailors; every ending (captain defeated either way, wheel
/// smashed, hooks cut, interrupted) settles once and brings him back to the sea copy and spot he left; the parent battle
/// survives meanwhile; logout and a lost parent strand nobody; quest 760 counts deck captains, not sunk ships; refusals cost
/// nothing and a miss is its own outcome.
/// </summary>
[Collection("server")]
public sealed partial class BoardingDeckTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Hook = "IDName00003584";
    private const string StrongHook = "IDName00003585";
    private const int Deck = 1016014;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    public BoardingDeckTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private BoardingDirectory Decks => BoardingDirectory.Of(Context);

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        lock (Context.World.Sync) return action(Context);
    }

    private void OnServer(Action<ServerContext> action)
    {
        lock (Context.World.Sync) action(Context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private void Dump(GameClient client)
    {
        lock (_messages[client]) _output.WriteLine(string.Join(" | ", _messages[client].TakeLast(14)));
    }

    private static string Cap(string account) => account[..1].ToUpperInvariant() + account[1..];

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var messages = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        await client.JoinAsync(Cap(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        return client;
    }

    /// <summary>A captain afloat with US_HOOK 1, a hook, 30 healthy sailors; in a private open-sea battle copy (aged past
    /// its ten seconds) or the shared sea of 1024003.</summary>
    private async Task<(GameClient Client, ClientSession Session)> CaptainAsync(string account, bool openSea)
    {
        GameClient client = await JoinAsync(account);
        OnServer(_ =>
        {
            ClientSession s = Session(Cap(account));
            s.Character.ShipHook = Hook;
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_HOOK", Level = 1 });
            s.Character.LastPort = 1024001;
        });
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not at sea");
        await Pump(client, 300);
        ClientSession session = Session(Cap(account));
        if (openSea)
        {
            int host = OnServer(context =>
            {
                SeaWorld sea = SeaWorld.Of(context);
                OpenSeaBattle battle = sea.OpenSeaBattleFor(session);
                Assert.True(sea.EnterOpenSeaBattle(session, battle));
                // a mature battle: its copy opened well over ten seconds ago (HANDOVER 2.2 race)
                InstanceDirectory.Of(context).Age(battle.Copy, 5);
                return battle.Scene;
            });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == host && client.World.Self.MoveCount > 0, Wait), "not in the open-sea battle");
            await Pump(client, 300);
        }
        OnServer(_ =>
        {
            session.SetSailors(Math.Min(30, session.FleetSailorsMax), 0);
            session.SetSp(session.MaxSp);
        });
        return (client, session);
    }

    /// <summary>A Crete pirate of the rank (1 Peg Leg, 2 Iron Hand) hove to 15 units off, in the captain's copy, selected.</summary>
    private async Task<SeaNpcState> PirateAsync(GameClient client, ClientSession session, int rank, int id, float off = 15f)
    {
        SeaNpcState ship = OnServer(context =>
        {
            SeaWorld sea = SeaWorld.Of(context);
            (float x, float z) = session.Mover!.Now();
            SeaNpcDefinition d = SeaContent.Pirate(sea.Combat, id, session.Scene, "Crete", rank, "Raiding", x + off, z);
            d.Copy = session.Copy;
            d.Ai = "";
            d.RespawnSeconds = 0;
            d.Boards = false;
            d.FleePercent = 0;
            SeaNpcState spawned = sea.Spawn(d);
            spawned.Target = null;
            spawned.HeldUntil = GameClock.TickCount64 + 120_000;
            return spawned;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(ship.Definition.Id) != null, Wait), "the pirate is not seen");
        client.Interact(ship.Definition.Id);
        await Pump(client, 400);
        OnServer(_ => session.SetSp(session.MaxSp));
        return ship;
    }

    private int HookRow(ClientSession session) => OnServer(_ => session.Character.UniqueSkills.FindIndex(u => u.Key == "US_HOOK"));

    /// <summary>Throws the hooks and waits until the captain stands on the deck.</summary>
    private async Task<DeckEncounter> BoardAsync(GameClient client, ClientSession session)
    {
        client.UseSkill(HookRow(session));
        bool onDeck = await client.PumpUntilAsync(() => client.World.SceneId == Deck && OnServer(_ => session.Scene == Deck), TimeSpan.FromSeconds(15));
        Dump(client);
        Assert.True(onDeck, "not on the boarding deck");
        await Pump(client, 600);
        return OnServer(_ => Decks.EncounterOf(session))!;
    }

    private async Task<bool> EndedAsync(GameClient client, DeckEncounter encounter, TimeSpan within)
        => await client.PumpUntilAsync(() => OnServer(_ => encounter.Ended), within);

    private async Task<bool> BackAtSeaAsync(GameClient client, ClientSession session, DeckEncounter encounter)
        => await client.PumpUntilAsync(() => OnServer(_ => encounter.Finished && session.Scene != Deck && session.InWorld), TimeSpan.FromSeconds(20))
           && await client.PumpUntilAsync(() => client.World.SceneId != Deck, Wait);

    private static DeckSide Mine(DeckEncounter e, ClientSession s) => e.Sides.First(side => side.Player == s);

    private static DeckSide Theirs(DeckEncounter e, ClientSession s) => e.Sides.First(side => side.Player != s);

    private void AssertRestored(ClientSession session, SeaSpot spot)
    {
        OnServer(_ =>
        {
            Assert.Equal(spot.Scene, session.Scene);
            Assert.Equal(spot.Copy, session.Copy);
            (float x, float z) = session.Mover!.Now();
            _output.WriteLine($"saved {spot.X:F2},{spot.Z:F2} back {x:F2},{z:F2}");
            Assert.InRange(x, spot.X - 0.1f, spot.X + 0.1f);
            Assert.InRange(z, spot.Z - 0.1f, spot.Z + 0.1f);
        });
    }

    private void AssertCleaned(DeckEncounter encounter)
    {
        OnServer(context =>
        {
            Decks.FlushCleanup();
            Assert.Null(InstanceDirectory.Of(context).Copy(encounter.Deck.Id));
            foreach (DeckSide side in encounter.Sides)
                foreach (MonsterDefinition actor in side.Sailors.Concat(side.Captain is { } c ? [c] : []))
                    Assert.False(context.Data.Monsters.ContainsKey(actor.Id), $"deck actor {actor.Id} left behind");
        });
    }

    [ClientInstallFact]
    public async Task Captain_defeated_on_deck_takes_the_ship_once_credits_quest_760_and_restores_the_sea_spot()
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            (GameClient client, ClientSession session) = await CaptainAsync("itdeckcaptain", openSea: true);
            using GameClient _ = client;
            OnServer(_ => session.Character.Quests.Add(new QuestProgress { Id = 760 }));
            SeaNpcState pirate = await PirateAsync(client, session, rank: 1, id: 987_101);
            // a Board step (QuestKind.Board, owner 2026-12-23): the Agia Eleni's, aimed at this pirate for the test
            QuestDefinition? board = OnServer(context => QuestBook.For(context.Settings).Find(990104));
            string boardTarget = board?.TargetName ?? "";
            if (board != null)
                OnServer(_ =>
                {
                    board.TargetName = pirate.Definition.Name;
                    session.Character.Quests.Add(new QuestProgress { Id = board.Id });
                });
            int parent = OnServer(_ => session.Copy);
            long money = OnServer(context => { session.Character.HasEveryAchievement(context); return session.Money; });
            int sunk = OnServer(_ => session.Character.ShipsSunk);
            int sp = OnServer(_ => session.Sp);

            DeckEncounter encounter = await BoardAsync(client, session);
            Assert.True(OnServer(_ => session.Sp) < sp, "the attached throw cost no SP");
            DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
            Assert.Equal(parent, mine.Return.Copy);
            Assert.NotNull(theirs.Captain);
            Assert.Equal("Crete Peg Leg Ship Captain", theirs.Captain!.Name);
            Assert.InRange(theirs.Sailors.Count, 1, 5);
            Assert.InRange(mine.Sailors.Count, 1, 5);
            Assert.True(OnServer(_ => pirate.HeldUntil > GameClock.TickCount64), "the pirate is not held");
            // looks (BBO deck snapshots): the own sailors are 0.70 people models 3201053/79/80/81/82/84, the pirates 3201053, the
            // Peg Leg captain 3201018; everybody holds a weapon of the BBO deck kit
            OnServer(_ =>
            {
                BoardingRules rules = Decks.Rules;
                int[] kit = rules.SailorWeapons.Select(w => w.Model).ToArray();
                foreach (MonsterDefinition s in mine.Sailors)
                {
                    PropertyBag look = Decks.LookOf(s)!;
                    _output.WriteLine($"own sailor model {s.Model}: " + string.Join(", ", look.Select(p => p.Key + "=" + p.Value)));
                    Assert.Contains(s.Model, rules.PlayerSailorModels);
                    Assert.Contains(Convert.ToInt32(look["RightHand"]), kit);
                }
                Assert.Equal(3201018, theirs.Captain!.Model);
                Assert.Equal(rules.CaptainWeapon.Model, Convert.ToInt32(Decks.LookOf(theirs.Captain!)!["RightHand"]));
                Assert.All(theirs.Sailors, s => Assert.Equal(3201053, s.Model));
                Assert.All(theirs.Sailors, s => Assert.Contains(Convert.ToInt32(Decks.LookOf(s)!["RightHand"]), kit));
                // BBO's crew rule (7 boardings): 3 HP a healthy sailor aboard, half the captain's attack, his defence, hit, dodge
                (int at, int df, int hit, int dodge) = session.DeckFightStats;
                Assert.All(mine.Sailors, s => Assert.Equal(3 * mine.CrewAtStart, s.Hp));
                Assert.All(mine.Sailors, s => Assert.Equal((Math.Max(1, at / 2 * session.BoardingAttackPercent / 100), df * (200 - session.BoardingTakenPercent) / 100),
                    (s.Attack, s.Defence)));
                Assert.All(theirs.Sailors, s => Assert.Equal((3 * theirs.CrewAtStart, Math.Max(1, theirs.Captain.Attack / 2), theirs.Captain.Defence, theirs.Captain.Hit),
                    (s.Hp, s.Attack, s.Defence, s.Hit)));
                _output.WriteLine($"captain {theirs.Captain!.Name} L{theirs.Captain.Level} HP {theirs.Captain.Hp} AT {theirs.Captain.Attack} DF {theirs.Captain.Defence}; "
                    + $"their sailors {string.Join(" ", theirs.Sailors.Select(s => $"{s.Hp}/{s.Attack}"))}; ours {string.Join(" ", mine.Sailors.Select(s => $"{s.Hp}/{s.Attack}"))}; "
                    + $"wheels {mine.WheelHp}/{theirs.WheelHp}; hooks {encounter.Hooks.Length}x{encounter.HookMax}");
            });
            // the deck actors are seen in this copy only
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(theirs.Captain.Id) != null, Wait), "the enemy captain is not seen");
            // the parent battle copy outlives ten empty seconds while the fight refers to it
            await Pump(client, 11_500);
            Assert.NotNull(OnServer(context => InstanceDirectory.Of(context).Copy(parent)));
            Assert.False(encounter.Ended, "the fight ended on its own");

            // the captain cuts down the enemy captain (weakened for the test) with his own blows
            OnServer(context =>
            {
                MonsterState state = context.World.Monster(theirs.Captain, encounter.Deck.Id);
                state.Hp = 1;
                (float x, float z) = (state.X, state.Z);
                session.TeleportTo(x + 1f, z);
                session.StartAutoAttack(theirs.Captain);
            });
            Assert.True(await EndedAsync(client, encounter, TimeSpan.FromSeconds(20)), "the captain did not fall");
            Assert.Equal(BoardingOutcome.CaptainDefeated, encounter.Outcome);
            Assert.Equal(mine.Index, encounter.Winner);
            // quest 760 is a 0.70 quest (the beta 1.21 book has none): its deck credit is checked where it exists
            bool book = OnServer(context => QuestBook.For(context.Settings).Find(760) != null);
            QuestProgress quest = OnServer(_ => session.Character.Quests.First(q => q.Id == 760));
            if (book)
            {
                Assert.Equal(1, quest.Count);
                Assert.Equal(1, quest.Counts?.GetValueOrDefault("Crete Peg Leg Ship Captain"));
            }
            // the Board step counts the ship taken on deck, once
            if (board != null)
            {
                Assert.Equal(1, OnServer(_ => session.Character.Quests.First(q => q.Id == board.Id).Count));
                OnServer(_ => board.TargetName = boardTarget);
            }

            Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
            AssertRestored(session, mine.Return);
            Assert.True(OnServer(_ => pirate.Dead), "the beaten ship was not taken");
            Assert.Equal(sunk + 1, OnServer(_ => session.Character.ShipsSunk));
            // one settlement: the ship's silver once (no second payment from the old crew rounds)
            Assert.Equal(money + pirate.Definition.Gold, OnServer(_ => session.Money));
            // the sinking did not count a second captain
            if (book) Assert.Equal(1, OnServer(_ => session.Character.Quests.First(q => q.Id == 760).Count));
            AssertCleaned(encounter);
            Dump(client);
        }
        finally
        {
            OnServer(context => context.Data.Rules.Boarding.ExitSeconds = exit);
        }
    }

    [ClientInstallFact]
    public async Task Wheel_smashed_leaves_the_ship_crippled_without_reward_or_captain_credit()
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            (GameClient client, ClientSession session) = await CaptainAsync("itdeckmast", openSea: false);
            using GameClient _ = client;
            OnServer(_ => session.Character.Quests.Add(new QuestProgress { Id = 760 }));
            SeaNpcState pirate = await PirateAsync(client, session, rank: 1, id: 987_102);
            long money = OnServer(context => { session.Character.HasEveryAchievement(context); return session.Money; });
            DeckEncounter encounter = await BoardAsync(client, session);
            DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
            // BBO: the steering wheel's points are the ship's hull (deck-169 snapshots: 2,088/2,090 and 400/400), not her sails
            Assert.Equal(OnServer(_ => (pirate.Hull, pirate.Definition.Hull)), (theirs.WheelHp, theirs.WheelMax));
            Assert.Equal(OnServer(_ => (session.ShipHull, session.ShipHullMax)), (mine.WheelHp, mine.WheelMax));
            OnServer(context =>
            {
                theirs.WheelHp = 1;
                // what is left of his own wheel is his hull after the fight
                mine.WheelHp = mine.WheelMax - 5;
                // the enemy crew stands still: the test is the order, not the brawl
                foreach (MonsterDefinition s in theirs.Sailors) context.World.Monster(s, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
                if (theirs.Captain is { } c) context.World.Monster(c, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
            });
            client.Command("SailorAi 1");
            await Pump(client, 400);
            Assert.Equal(1, mine.Order);
            Assert.Equal(1, mine.OrderChanges);
            Assert.True(await EndedAsync(client, encounter, TimeSpan.FromSeconds(60)), $"the wheel stands (blows {mine.WheelBlows}, attacks {mine.Attacks})");
            Assert.Equal(BoardingOutcome.WheelDestroyed, encounter.Outcome);
            Assert.True(mine.WheelBlows > 0 && mine.TargetSelections > 0);
            // a stale order after the end is ignored
            client.Command("SailorAi 0");
            await Pump(client, 300);
            Assert.Equal(1, mine.Order);
            Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
            AssertRestored(session, mine.Return);
            OnServer(_ =>
            {
                // the wheel smashed: her hull at 1 and no sails, she cannot flee; not sunk, not taken, nothing paid yet (as the
                // mast hacked down before)
                Assert.False(pirate.Dead, "a crippled ship sank on the deck's account");
                Assert.Equal(1, pirate.Hull);
                Assert.Equal(0, pirate.Sail);
                Assert.Equal(mine.WheelMax - 5, session.ShipHull);
                Assert.Equal(money, session.Money);
                Assert.Equal(0, session.Character.Quests.First(q => q.Id == 760).Count);
            });
            OnServer(context => SeaWorld.Of(context).Despawn(pirate.Definition.Id));
            AssertCleaned(encounter);
        }
        finally
        {
            OnServer(context => context.Data.Rules.Boarding.ExitSeconds = exit);
        }
    }

    [ClientInstallFact]
    public async Task Hooks_cut_frees_both_ships_without_reward()
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            (GameClient client, ClientSession session) = await CaptainAsync("itdeckhooks", openSea: true);
            using GameClient _ = client;
            SeaNpcState pirate = await PirateAsync(client, session, rank: 2, id: 987_103);
            long money = OnServer(context => { session.Character.HasEveryAchievement(context); return session.Money; });
            DeckEncounter encounter = await BoardAsync(client, session);
            DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
            Assert.Equal("Crete Iron Hand Ship Captain", theirs.Captain!.Name);
            OnServer(context =>
            {
                for (int i = 0; i < encounter.Hooks.Length; i++) encounter.Hooks[i] = 1;
                foreach (MonsterDefinition s in theirs.Sailors) context.World.Monster(s, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
                if (theirs.Captain is { } c) context.World.Monster(c, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
            });
            client.Command("SailorAi 2");
            Assert.True(await EndedAsync(client, encounter, TimeSpan.FromSeconds(60)), $"the hooks hold (blows {mine.HookBlows})");
            Assert.Equal(BoardingOutcome.HooksCut, encounter.Outcome);
            Assert.Equal(-1, encounter.Winner);
            Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
            AssertRestored(session, mine.Return);
            OnServer(_ =>
            {
                Assert.False(pirate.Dead, "a cut hook sank the ship");
                Assert.True(pirate.HeldUntil < GameClock.TickCount64 + 1000, "the pirate is still held");
                Assert.Equal(money, session.Money);
                Assert.False(session.SeaSunk);
            });
            AssertCleaned(encounter);
            OnServer(context => SeaWorld.Of(context).Despawn(pirate.Definition.Id));
        }
        finally
        {
            OnServer(context => context.Data.Rules.Boarding.ExitSeconds = exit);
        }
    }

    /// <summary>Slow pacing: a fight left to the crews (no forced numbers) takes tens of seconds, not a few.</summary>
    [ClientInstallFact]
    public async Task Cutting_sound_hooks_or_smashing_a_sound_wheel_takes_half_a_minute_or_more()
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            foreach ((string account, int order, int id) in new[] { ("itdeckpacehook", 2, 987_108), ("itdeckpacewheel", 1, 987_109) })
            {
                (GameClient client, ClientSession session) = await CaptainAsync(account, openSea: false);
                using GameClient _ = client;
                SeaNpcState pirate = await PirateAsync(client, session, rank: 1, id: id);
                DeckEncounter encounter = await BoardAsync(client, session);
                DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
                // the enemy keeps still (their crew would otherwise thin ours): the pace of the work itself
                OnServer(context =>
                {
                    foreach (MonsterDefinition s in theirs.Sailors) context.World.Monster(s, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
                    context.World.Monster(theirs.Captain!, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
                });
                var clock = System.Diagnostics.Stopwatch.StartNew();
                client.Command("SailorAi " + order);
                bool ended = await EndedAsync(client, encounter, TimeSpan.FromSeconds(200));
                double seconds = clock.Elapsed.TotalSeconds;
                _output.WriteLine($"order {order}: {encounter.Outcome} after {seconds:F0} s (hooks {encounter.Hooks.Length}x{encounter.HookMax}, wheel {theirs.WheelMax}, "
                    + $"reps {mine.Sailors.Count} at {mine.AttackPercent} %, blows {mine.HookBlows + mine.WheelBlows})");
                Assert.True(ended, $"order {order} never finished");
                Assert.InRange(seconds, 25, 150);
                await BackAtSeaAsync(client, session, encounter);
                OnServer(context => SeaWorld.Of(context).Despawn(pirate.Definition.Id));
            }
        }
        finally
        {
            OnServer(context => context.Data.Rules.Boarding.ExitSeconds = exit);
        }
    }

    [ClientInstallFact]
    public async Task A_captain_beaten_on_deck_has_his_ship_sunk_and_goes_to_port_not_back_to_sea()
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            (GameClient client, ClientSession session) = await CaptainAsync("itdecklose", openSea: false);
            using GameClient _ = client;
            SeaNpcState pirate = await PirateAsync(client, session, rank: 1, id: 987_104);
            DeckEncounter encounter = await BoardAsync(client, session);
            DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
            OnServer(context =>
            {
                session.SetHp(1);
                MonsterState captain = context.World.Monster(theirs.Captain!, encounter.Deck.Id);
                (float x, float z) = session.Mover!.Now();
                captain.X = x + 1f;
                captain.Z = z;
                context.World.Provoke(theirs.Captain!, session);
            });
            Assert.True(await EndedAsync(client, encounter, TimeSpan.FromSeconds(40)), "the captain was not beaten");
            Assert.Equal(BoardingOutcome.CaptainDefeated, encounter.Outcome);
            Assert.Equal(mine.Index, encounter.Loser);
            SeaSpot spot = mine.Return;
            // a lost boarding counts as the ship sunk (owner decision 2026-12-21): the sinking's settlement and its return to
            // port, straight from the deck, never back to the sea spot and never "taken"
            Assert.True(await BackAtSeaAsync(client, session, encounter), "still on the deck");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "brought back to the last port"), TimeSpan.FromSeconds(10)), "not taken to port");
            Assert.True(Heard(client, "your ship goes down"), "no sinking told");
            Assert.False(Heard(client, "takes your ship"), "the old capture is still told");
            OnServer(context =>
            {
                Assert.NotEqual(spot.Scene, session.Scene);
                Assert.Equal(1024, session.Scene / 1000);
                Assert.False(session.SeaSunk, "still on the wreck");
                Assert.Equal(Math.Clamp(SeaWorld.Of(context).Data.Rules.SunkDurability, 0, session.ShipHullMax), session.ShipHull);
                Assert.True(session.Hp > 0, "a land death on top of the sea loss");
                Assert.False(pirate.Dead);
            });
            AssertCleaned(encounter);
            OnServer(context => SeaWorld.Of(context).Despawn(pirate.Definition.Id));
        }
        finally
        {
            OnServer(context => context.Data.Rules.Boarding.ExitSeconds = exit);
        }
    }

    [ClientInstallFact]
    public async Task Logout_on_deck_interrupts_and_the_next_login_is_in_port()
    {
        (GameClient client, ClientSession session) = await CaptainAsync("itdecklogout", openSea: true);
        SeaNpcState pirate = await PirateAsync(client, session, rank: 1, id: 987_105);
        DeckEncounter encounter = await BoardAsync(client, session);
        client.Dispose();
        Assert.True(await WaitAsync(() => OnServer(_ => encounter.Finished), TimeSpan.FromSeconds(10)), "the fight outlived the captain");
        Assert.Equal(BoardingOutcome.Interrupted, encounter.Outcome);
        OnServer(_ => Assert.False(pirate.Dead));
        await WaitAsync(() => OnServer(context => context.World.FindPlayer("Itdecklogout") == null), TimeSpan.FromSeconds(5));
        AssertCleaned(encounter);

        using GameClient again = await JoinAsync("itdecklogout");
        int scene = again.World.SceneId;
        _output.WriteLine($"login scene {scene}");
        Assert.NotEqual(Deck, scene);
        Assert.False(OnServer(context => context.Data.Scenes.IsSea(scene)), "logged in at sea");
        OnServer(context => SeaWorld.Of(context).Despawn(pirate.Definition.Id));
    }

    [ClientInstallFact]
    public async Task A_lost_parent_copy_sends_the_captain_back_to_the_high_seas()
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            (GameClient client, ClientSession session) = await CaptainAsync("itdeckorphan", openSea: true);
            using GameClient _ = client;
            (int Map, float X, float Z) exitSpot = OnServer(context => SeaWorld.Of(context).OpenSeaExitOf(session)!.Value);
            SeaNpcState pirate = await PirateAsync(client, session, rank: 1, id: 987_106);
            DeckEncounter encounter = await BoardAsync(client, session);
            OnServer(context =>
            {
                InstanceDirectory.Of(context).Close(InstanceDirectory.Of(context).Copy(Mine(encounter, session).Return.Copy)!, "");
                Decks.End(encounter, BoardingOutcome.HooksCut, -1, -1, "test: the lines part.");
            });
            Assert.True(await BackAtSeaAsync(client, session, encounter), "stranded on the deck");
            OnServer(_ =>
            {
                Assert.Equal(exitSpot.Map, session.Scene);
                Assert.Equal(0, session.Copy);
            });
            AssertCleaned(encounter);
        }
        finally
        {
            OnServer(context => context.Data.Rules.Boarding.ExitSeconds = exit);
        }
    }

    [ClientInstallFact]
    public async Task Refused_throws_cost_nothing_and_a_miss_is_its_own_outcome()
    {
        (GameClient client, ClientSession session) = await CaptainAsync("itdeckrefuse", openSea: false);
        using GameClient _ = client;
        SeaNpcState pirate = await PirateAsync(client, session, rank: 1, id: 987_107);
        int row = HookRow(session);

        async Task Refused(string why, Action<ClientSession> setup, Action<ClientSession> undo, string heard)
        {
            OnServer(_ => { setup(session); });
            int sp = OnServer(_ => session.Sp);
            client.UseSkill(row);
            bool told = await client.PumpUntilAsync(() => Heard(client, heard), TimeSpan.FromSeconds(3));
            Dump(client);
            Assert.True(told, $"{why}: no refusal heard");
            OnServer(_ =>
            {
                Assert.Equal(sp, session.Sp);
                Assert.Null(Decks.EncounterOf(session));
                Assert.NotEqual(Deck, session.Scene);
                undo(session);
                session.SetSp(session.MaxSp);
            });
        }

        await Refused("no hook", s => s.Character.ShipHook = "", s => s.Character.ShipHook = Hook, "grappling hook");
        await Refused("over-tier hook", s => s.Character.ShipHook = StrongHook, s => s.Character.ShipHook = Hook, "needs the Grappling stunt");
        await Refused("99 SP", s => s.SetSp(99), _ => { }, "SP");
        await Refused("no healthy sailors", s => s.SetSailors(0, s.Character.SailorsWounded), s => s.SetSailors(30, 0), "no healthy sailors");
        await Refused("out of reach", s =>
        {
            (float x, float z) = pirate.Position;
            s.TeleportTo(x + 60f, z);
        }, s =>
        {
            (float x, float z) = pirate.Position;
            s.TeleportTo(x + 15f, z);
        }, "cannot reach");

        // a resisted throw: spent (SP and cooldown) but nothing hauled, worn or boarded, and told as GrappleMiss
        OnServer(context =>
        {
            context.Data.Buffs.ByKey["TEST_NETTED"] = new BuffDefinition { Key = "TEST_NETTED", Seconds = 60, Effects = { ["GrappleSuccessPercent"] = -100 } };
            Assert.True(session.ApplyBuff("TEST_NETTED", 60, "test"));
            session.SetSp(session.MaxSp);
        });
        int before = OnServer(_ => session.Sp);
        client.UseSkill(row);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "slip off"), TimeSpan.FromSeconds(3)), "no miss told");
        await Pump(client, 3500);
        OnServer(_ =>
        {
            Assert.True(session.Sp < before, "a miss is an attempt: the stunt is spent");
            Assert.Null(Decks.EncounterOf(session));
            Assert.NotEqual(Deck, session.Scene);
            session.RemoveBuff("TEST_NETTED");
        });
        OnServer(context => SeaWorld.Of(context).Despawn(pirate.Definition.Id));
    }

    [Client070InstallFact]
    public async Task Quest_760_counts_deck_captains_only_never_sunk_ships()
    {
        using GameClient client = await JoinAsync("itdeckquest");
        OnServer(context =>
        {
            ClientSession s = Session("Itdeckquest");
            s.Character.Quests.Add(new QuestProgress { Id = 760 });
            // ship sinks of both Crete ranks and another faction's captain: none of them counts
            s.OnSeaNpcSunk("Crete Peg Leg Raiding Ship");
            s.OnSeaNpcSunk("Crete Iron Hand Armed Ship");
            s.OnSeaNpcSunk("Crete Peg Leg Ship");
            QuestProgress q = s.Character.Quests.First(p => p.Id == 760);
            Assert.Equal(0, q.Count);
            // the deck credit by the captains' names (seacombat.json Ranks NameKey IDName00005019 / 5020)
            SeaCombatData combat = SeaWorld.Of(context).Combat;
            SeaNpcDefinition peg = SeaContent.Pirate(combat, 1, 1024003, "Crete", 1, "Raiding", 0, 0);
            SeaNpcDefinition iron = SeaContent.Pirate(combat, 2, 1024003, "Crete", 2, "Armed", 0, 0);
            SeaNpcDefinition other = SeaContent.Pirate(combat, 3, 1024003, "Genoa", 1, "Raiding", 0, 0);
            Assert.Equal("Crete Peg Leg Ship Captain", Decks.CaptainName(peg));
            Assert.Equal("Crete Iron Hand Ship Captain", Decks.CaptainName(iron));
            s.OnShipCaptainDefeated(Decks.CaptainName(other));
            Assert.Equal(0, q.Count);
            s.OnShipCaptainDefeated(Decks.CaptainName(peg));
            s.OnShipCaptainDefeated(Decks.CaptainName(peg));
            Assert.Equal(1, q.Count);
            s.OnShipCaptainDefeated(Decks.CaptainName(iron));
            Assert.Equal(2, q.Count);
        });
    }

    [Client070InstallFact]
    public async Task Quest_759_checks_the_fitted_hook_and_leaves_it_on_the_ship()
    {
        using GameClient client = await JoinAsync("itdeck759");
        OnServer(context =>
        {
            ClientSession s = Session("Itdeck759");
            QuestDefinition quest = QuestBook.For(context.Settings).Find(759)!;
            Assert.Equal(Hook, quest.Item);
            var progress = new QuestProgress { Id = 759 };
            s.Character.Quests.Add(progress);
            s.Character.ShipHook = Hook;
            var carried = typeof(ClientSession).GetMethod("Carried", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            Assert.Equal(1, (int)carried.Invoke(s, [quest, progress])!);
            typeof(ClientSession).GetMethod("CompleteQuest", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(s, [quest, progress]);
            Assert.True(s.QuestCompleted(759));
            Assert.Equal(Hook, s.Character.ShipHook);
        });
    }

    private static async Task<bool> WaitAsync(Func<bool> done, TimeSpan within)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < within)
        {
            if (done()) return true;
            await Task.Delay(100);
        }
        return done();
    }

    /// <summary>Holds every deck actor where it stands (no blows): the support tests measure HP exactly.</summary>
    private void Freeze(DeckEncounter encounter)
        => OnServer(context =>
        {
            foreach (DeckSide side in encounter.Sides)
                foreach (MonsterDefinition actor in side.Sailors.Concat(side.Captain is { } c ? [c] : []))
                {
                    MonsterState state = context.World.Monster(actor, encounter.Deck.Id);
                    state.StunnedUntil = long.MaxValue / 4;
                    state.Target = null;
                }
        });

    private int TeachStunt(ClientSession s, string key)
        => OnServer(_ =>
        {
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "WORK_USKILL_" + key, Level = 1 });
            s.SendSkillState();
            s.SetSp(s.MaxSp);
            return s.Character.UniqueSkills.Count - 1;
        });

    private int Hp(DeckEncounter encounter, MonsterDefinition actor) => OnServer(context => context.World.Monster(actor, encounter.Deck.Id).Hp);

    private void SetHp(DeckEncounter encounter, MonsterDefinition actor, int hp) => OnServer(context => { context.World.Monster(actor, encounter.Deck.Id).Hp = hp; });

    private void StandBy(ClientSession session, DeckEncounter encounter, MonsterDefinition actor)
        => OnServer(context => { MonsterState s = context.World.Monster(actor, encounter.Deck.Id); session.TeleportTo(s.X + 0.5f, s.Z); });

    [ClientInstallFact]
    public async Task Own_deck_sailors_are_friendly_targets_for_heals_and_buffs_never_the_enemy()
    {
        (GameClient client, ClientSession session) = await CaptainAsync("itdeckmedic", openSea: true);
        using GameClient _ = client;
        await PirateAsync(client, session, rank: 1, id: 987_131);
        DeckEncounter encounter = await BoardAsync(client, session);
        Freeze(encounter);
        DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
        Assert.True(mine.Sailors.Count >= 2, "too few own sailors for the area test");
        MonsterDefinition own = mine.Sailors[0], other = mine.Sailors[1], enemy = theirs.Sailors[0];
        OnServer(_ =>
        {
            Assert.True(session.GiveItem("DJ007091", 10));
            session.Character.WorkRoute = 5; // the cabinets are an Armed Businessman's
            session.GrantSkill("SKILL_LEECHCRAFT", 80);
            session.RefreshStats();
        });

        // the client sees the friendly arrow over an own sailor and the attack cursor over the enemy's
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(own.Id) != null && client.World.Find(enemy.Id) != null, Wait), "deck actors not seen");
        Assert.Equal(BoardingDirectory.FriendlySelectState, client.World.Find(own.Id)!.Int("SelectState"));
        Assert.Equal(ClientSession.HostileSelectState, client.World.Find(enemy.Id)!.Int("SelectState"));

        // a click on an own sailor selects him, it never attacks; the captain cannot hit him either
        StandBy(session, encounter, own);
        client.Interact(own.Id);
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => session.SelectedSailor?.Id == own.Id), Wait), "the sailor was not selected");
        Assert.Equal(0, OnServer(_ => session.AutoAttackTarget));
        OnServer(_ => session.StartAutoAttack(own));
        Assert.Equal(0, OnServer(_ => session.AutoAttackTarget));

        // Quick Heal on the selected sailor: his HP comes back, a cabinet is spent
        SetHp(encounter, own, own.Hp / 4);
        int cabinets = OnServer(_ => session.Owned("DJ007091"));
        int quick = TeachStunt(session, "KSZL");
        client.UseSkill(quick);
        Assert.True(await client.PumpUntilAsync(() => Hp(encounter, own) > own.Hp / 4, Wait), "Quick Heal did not reach the sailor");
        Assert.Equal(cabinets - 1, OnServer(_ => session.Owned("DJ007091")));

        // First Aid: the heal-over-time buff on the sailor ticks his HP up and its row reaches the deck
        SetHp(encounter, own, own.Hp / 4);
        int aid = TeachStunt(session, "JIJIU");
        client.Interact(own.Id);
        await Pump(client, 300);
        client.UseSkill(aid);
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => Decks.SailorHasBuff(own, "BF2037")), Wait), "no First Aid buff on the sailor");
        int start = Hp(encounter, own);
        Assert.True(await client.PumpUntilAsync(() => Hp(encounter, own) > start, TimeSpan.FromSeconds(5)), "First Aid did not tick");

        // Group Healing and Shield reach the own sailors around the captain, never the enemy's
        OnServer(context =>
        {
            MonsterState a = context.World.Monster(own, encounter.Deck.Id), b = context.World.Monster(other, encounter.Deck.Id), e = context.World.Monster(enemy, encounter.Deck.Id);
            b.X = a.X + 1f; b.Z = a.Z;
            e.X = a.X; e.Z = a.Z + 1f;
            a.Hp = own.Hp / 4; b.Hp = other.Hp / 4; e.Hp = enemy.Hp / 4;
        });
        int enemyHp = Hp(encounter, enemy), otherHp = Hp(encounter, other);
        int group = TeachStunt(session, "QTZL");
        client.UseSkill(group);
        Assert.True(await client.PumpUntilAsync(() => Hp(encounter, other) > otherHp, Wait), "Group Healing missed the sailor next to the captain");
        Assert.Equal(enemyHp, Hp(encounter, enemy));
        int guard = TeachStunt(session, "SH");
        client.UseSkill(guard);
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => Decks.SailorHasBuff(own, "BF2034") && Decks.SailorHasBuff(other, "BF2034")), Wait), "no Shield on the sailors");
        Assert.False(OnServer(_ => Decks.SailorHasBuff(enemy, "BF2034")), "the enemy sailor got the Shield");

        // the enemy's sailor is no patient: the cast is refused and costs nothing
        int sp = OnServer(_ => { session.SetSp(session.MaxSp); return session.Sp; });
        cabinets = OnServer(_ => session.Owned("DJ007091"));
        // (Purify: the heals cast above are cooling down)
        TeachStunt(session, "SP");
        OnServer(_ => session.UseWorkStuntOnSailor("WORK_USKILL_SP", enemy));
        await Pump(client, 300);
        Assert.Equal(enemyHp, Hp(encounter, enemy));
        Assert.Equal(sp, OnServer(_ => session.Sp));
        Assert.Equal(cabinets, OnServer(_ => session.Owned("DJ007091")));
        Assert.True(Heard(client, "your own sailors"), "no refusal for the enemy patient");

        // a bot captain's heal (DeckBotHeal) patches a sailor below half with a cabinet
        SetHp(encounter, other, other.Hp / 4);
        OnServer(_ => Assert.True(session.DeckBotHeal(other), "no deck heal by the bot path"));
        Assert.True(Hp(encounter, other) > other.Hp / 4);

        // the fight ends: every buff on the deck ends with it
        OnServer(_ => Decks.End(encounter, BoardingOutcome.Aborted, -1, -1, "test"));
        Assert.False(OnServer(_ => Decks.SailorHasBuff(own, "BF2034") || Decks.SailorHasBuff(own, "BF2037")), "a sailor buff outlived the fight");
        Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
    }

    [ClientInstallFact]
    public async Task Healing_deck_sailors_brings_their_men_home_casualties_follow_the_hp_share()
    {
        (GameClient client, ClientSession session) = await CaptainAsync("itdeckwounds", openSea: true);
        using GameClient _ = client;
        await PirateAsync(client, session, rank: 1, id: 987_132);
        DeckEncounter encounter = await BoardAsync(client, session);
        Freeze(encounter);
        DeckSide mine = Mine(encounter, session);
        MonsterDefinition hurt = mine.Sailors[0];
        int share = mine.Shares[0];
        Assert.True(share >= 2, $"share {share} too small to halve");
        OnServer(_ => Assert.Equal((0, 0), Decks.Casualties(encounter, mine)));
        // half his HP gone: half his men come home wounded, nobody dead
        SetHp(encounter, hurt, hurt.Hp / 2);
        (int lost, int killed) = OnServer(_ => Decks.Casualties(encounter, mine));
        Assert.InRange(lost, share / 2 - 1, share / 2 + 1);
        Assert.Equal(0, killed);
        // healed back to full: no loss at all
        OnServer(_ => Decks.HealSailor(hurt, hurt.Hp));
        Assert.Equal((0, 0), OnServer(_ => Decks.Casualties(encounter, mine)));
        // end with one sailor hurt to a quarter: the ship comes home with exactly that share wounded
        SetHp(encounter, hurt, hurt.Hp / 4);
        (lost, killed) = OnServer(_ => Decks.Casualties(encounter, mine));
        (int sailors, int wounded) = OnServer(_ => (session.Character.Sailors, session.Character.SailorsWounded));
        OnServer(_ => Decks.End(encounter, BoardingOutcome.Aborted, -1, -1, "test"));
        Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
        _output.WriteLine($"share {share}, lost {lost}, killed {killed}; sailors {sailors} -> {OnServer(_ => session.Character.Sailors)}");
        Assert.True(lost > 0);
        Assert.Equal(sailors - lost, OnServer(_ => session.Character.Sailors));
        Assert.Equal(wounded + lost - killed, OnServer(_ => session.Character.SailorsWounded));
    }

    /// <summary>The newest crew panel (SeaEvent BoardingCrew) a client got: "ended" and the rows id,side,kind,hp,maxHp,sp,maxSp,photo.</summary>
    private static (int Ended, List<int[]> Units)? LastCrew(List<string> scripts)
    {
        string? text;
        lock (scripts) text = scripts.LastOrDefault(s => s.StartsWith("SeaEvent BoardingCrew ", StringComparison.Ordinal));
        if (text == null) return null;
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (int.Parse(words[3]), words.Skip(4).Select(w => w.Split(',').Select(int.Parse).ToArray()).ToList());
    }

    private static int[]? CrewRow(List<string> scripts, int id) => LastCrew(scripts)?.Units.FirstOrDefault(u => u[0] == id);

    [ClientInstallFact]
    public async Task Crew_panel_lists_both_crews_follows_damage_and_death_and_its_portraits_pick_targets()
    {
        (GameClient client, ClientSession session) = await CaptainAsync("itdeckcrew", openSea: true);
        using GameClient _ = client;
        var scripts = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await PirateAsync(client, session, rank: 1, id: 987_133);
        DeckEncounter encounter = await BoardAsync(client, session);
        Freeze(encounter);
        int copy = encounter.Deck.Id;
        DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
        Assert.True(mine.Sailors.Count >= 2 && theirs.Sailors.Count >= 2, "too few sailors for the panel test");
        Assert.True(await client.PumpUntilAsync(() => LastCrew(scripts) != null, Wait), "no crew panel");

        // own side first (the captain, his sailors in order), then the enemy (the captain, his sailors), all with their HP
        List<int[]> crew = LastCrew(scripts)!.Value.Units;
        _output.WriteLine(string.Join(" ", crew.Select(u => string.Join(",", u))));
        Assert.Equal(2 + mine.Sailors.Count + theirs.Sailors.Count, crew.Count);
        int[] me = crew[0];
        Assert.Equal((OnServer(_ => session.ObjectId), 0, BoardingDirectory.CrewPlayer), (me[0], me[1], me[2]));
        // HP and SP as they were when the panel was sent (SP regenerates meanwhile), the maxima and his face portrait
        Assert.Equal(OnServer(_ => (session.MaxHp, session.MaxSp, session.Character.Face)), (me[4], me[6], me[7]));
        Assert.InRange(me[3], 1, me[4]);
        Assert.InRange(me[5], 0, me[6]);
        for (int i = 0; i < mine.Sailors.Count; i++)
        {
            int[] row = crew[1 + i];
            MonsterDefinition sailor = mine.Sailors[i];
            Assert.Equal((sailor.Id, 0, BoardingDirectory.CrewSailor, Hp(encounter, sailor), sailor.Hp), (row[0], row[1], row[2], row[3], row[4]));
            // the people model's own 0.70 portrait icon (interface/icon/32010xx)
            Assert.Equal(MonsterPortraits.Of(sailor.Model), row[7]);
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(sailor.Id)?.Int("Photo") == row[7], Wait), "the sailor's target frame photo is not his portrait");
        }
        int[] captain = crew[1 + mine.Sailors.Count];
        Assert.Equal((theirs.Captain!.Id, 1, BoardingDirectory.CrewCaptain), (captain[0], captain[1], captain[2]));
        Assert.Equal(MonsterPortraits.Of(theirs.Captain.Model), captain[7]);
        for (int i = 0; i < theirs.Sailors.Count; i++)
        {
            int[] row = crew[2 + mine.Sailors.Count + i];
            Assert.Equal((theirs.Sailors[i].Id, 1, BoardingDirectory.CrewSailor), (row[0], row[1], row[2]));
            Assert.Equal(MonsterPortraits.Of(theirs.Sailors[i].Model), row[7]);
        }

        // a blow and a fall reach the panel; the fallen sailor stays in it with 0 HP
        MonsterDefinition foe = theirs.Sailors[0], other = theirs.Sailors[1];
        SetHp(encounter, foe, foe.Hp / 2);
        Assert.True(await client.PumpUntilAsync(() => CrewRow(scripts, foe.Id)?[3] == foe.Hp / 2, Wait), "the panel missed the blow");
        OnServer(context =>
        {
            MonsterState state = context.World.Monster(foe, copy);
            state.Hp = 0;
            state.Dead = true;
            Decks.ActorDown(foe, copy, null);
        });
        Assert.True(await client.PumpUntilAsync(() => CrewRow(scripts, foe.Id)?[3] == 0, Wait), "the panel missed the fall");
        Assert.Equal(crew.Count, LastCrew(scripts)!.Value.Units.Count);

        // portrait clicks: an own sailor's selects him, an enemy's (or a fallen one's) never does, the captain's own
        // selects himself; an enemy is attacked with a click as on the deck
        MonsterDefinition own = mine.Sailors[0];
        client.Command("TeamTarget " + own.Id);
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => session.SelectedSailor?.Id == own.Id), Wait), "the sailor portrait did not select him");
        Assert.Equal(0, OnServer(_ => session.AutoAttackTarget));
        client.Command("TeamTarget " + other.Id);
        await Pump(client, 400);
        Assert.NotEqual(other.Id, OnServer(_ => session.SelectedPlayerId));
        Assert.Equal(0, OnServer(_ => session.AutoAttackTarget));
        Assert.True(Heard(client, "own standing sailors"), "no refusal for the enemy portrait");
        client.Command("TeamTarget " + OnServer(_ => session.ObjectId));
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => session.SelectedPlayerId == 0 && session.SelectedSailor == null), Wait), "the own portrait did not select the captain");
        client.Interact(other.Id);
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => session.AutoAttackTarget == other.Id), Wait), "the enemy was not attacked");
        OnServer(_ => session.StopAutoAttack());

        // Group Healing reaches every own sailor round the captain and never the enemy standing among them
        OnServer(context =>
        {
            Assert.True(session.GiveItem("DJ007091", 5));
            session.Character.WorkRoute = 5;
            session.GrantSkill("SKILL_LEECHCRAFT", 80);
            session.RefreshStats();
            (float x, float z) = session.Mover!.Now();
            for (int i = 0; i < mine.Sailors.Count; i++)
            {
                MonsterState s = context.World.Monster(mine.Sailors[i], copy);
                s.X = x + 1f; s.Z = z + 0.5f * i - 1f;
                s.Hp = mine.Sailors[i].Hp / 4;
            }
            MonsterState e = context.World.Monster(other, copy);
            e.X = x - 1f; e.Z = z;
            e.Hp = other.Hp / 4;
        });
        int enemyHp = Hp(encounter, other);
        int group = TeachStunt(session, "QTZL");
        client.UseSkill(group);
        Assert.True(await client.PumpUntilAsync(() => mine.Sailors.All(s => Hp(encounter, s) > s.Hp / 4), Wait), "Group Healing missed an own sailor");
        Assert.Equal(enemyHp, Hp(encounter, other));
        Assert.True(await client.PumpUntilAsync(() => mine.Sailors.All(s => CrewRow(scripts, s.Id)?[3] == Hp(encounter, s)), Wait), "the panel missed the heal");
        // the enemy's row follows his own HP (the heal never reached him)
        Assert.True(await client.PumpUntilAsync(() => CrewRow(scripts, other.Id)?[3] == Hp(encounter, other), Wait), "the enemy's row does not follow his HP");

        // the end of the fight closes the panel
        OnServer(_ => Decks.End(encounter, BoardingOutcome.Aborted, -1, -1, "test"));
        Assert.True(await client.PumpUntilAsync(() => LastCrew(scripts)?.Ended == 1, Wait), "no ended crew panel");
        Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
    }
}
