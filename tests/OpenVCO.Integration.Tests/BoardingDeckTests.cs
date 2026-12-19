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
/// of deck scene 1016014 against the NPC ship's captain and sailors; every ending (captain defeated either way, mast
/// destroyed, hooks cut, interrupted) settles once and brings him back to the sea copy and spot he left; the parent battle
/// survives meanwhile; logout and a lost parent strand nobody; quest 760 counts deck captains, not sunk ships; refusals cost
/// nothing and a miss is its own outcome.
/// </summary>
[Collection("server")]
public sealed class BoardingDeckTests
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
            int parent = OnServer(_ => session.Copy);
            long money = OnServer(_ => session.Money);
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
            // looks: the own sailors are stock 0.70 people in the Sailor Uniform, hat and scimitar; the pirates carry arms
            OnServer(_ =>
            {
                foreach (MonsterDefinition s in mine.Sailors)
                {
                    PropertyBag look = Decks.LookOf(s)!;
                    _output.WriteLine($"own sailor model {s.Model}: " + string.Join(", ", look.Select(p => p.Key + "=" + p.Value)));
                    Assert.Contains(s.Model, new[] { 3001001, 3001002 });
                    if (OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath) == OpenVCO.Formats.ClientVersion.V070)
                    {
                        Assert.True(Convert.ToInt32(look["BodyType"]) > 0, "no Sailor Uniform");
                        Assert.True(Convert.ToInt32(look["Hat"]) > 0, "no Sailor Hat");
                        Assert.True(Convert.ToInt32(look["RightHand"]) > 0, "no Sailor Scimitar");
                    }
                }
                Assert.NotNull(Decks.LookOf(theirs.Captain!));
                Assert.All(theirs.Sailors, s => Assert.NotNull(Decks.LookOf(s)));
                _output.WriteLine($"captain {theirs.Captain!.Name} L{theirs.Captain.Level} HP {theirs.Captain.Hp} AT {theirs.Captain.Attack} DF {theirs.Captain.Defence}; "
                    + $"their sailors {string.Join(" ", theirs.Sailors.Select(s => $"{s.Hp}/{s.Attack}"))}; ours {string.Join(" ", mine.Sailors.Select(s => $"{s.Hp}/{s.Attack}"))}; "
                    + $"masts {mine.MastHp}/{theirs.MastHp}; hooks {encounter.Hooks.Length}x{encounter.HookMax}");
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
    public async Task Mast_destroyed_leaves_the_ship_dismasted_without_reward_or_captain_credit()
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            (GameClient client, ClientSession session) = await CaptainAsync("itdeckmast", openSea: false);
            using GameClient _ = client;
            OnServer(_ => session.Character.Quests.Add(new QuestProgress { Id = 760 }));
            SeaNpcState pirate = await PirateAsync(client, session, rank: 1, id: 987_102);
            long money = OnServer(_ => session.Money);
            DeckEncounter encounter = await BoardAsync(client, session);
            DeckSide mine = Mine(encounter, session), theirs = Theirs(encounter, session);
            OnServer(context =>
            {
                theirs.MastHp = 1;
                // the enemy crew stands still: the test is the order, not the brawl
                foreach (MonsterDefinition s in theirs.Sailors) context.World.Monster(s, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
                if (theirs.Captain is { } c) context.World.Monster(c, encounter.Deck.Id).StunnedUntil = long.MaxValue / 4;
            });
            client.Command("SailorAi 1");
            await Pump(client, 400);
            Assert.Equal(1, mine.Order);
            Assert.Equal(1, mine.OrderChanges);
            Assert.True(await EndedAsync(client, encounter, TimeSpan.FromSeconds(60)), $"the mast stands (blows {mine.MastBlows}, attacks {mine.Attacks})");
            Assert.Equal(BoardingOutcome.MastDestroyed, encounter.Outcome);
            Assert.True(mine.MastBlows > 0 && mine.TargetSelections > 0);
            // a stale order after the end is ignored
            client.Command("SailorAi 0");
            await Pump(client, 300);
            Assert.Equal(1, mine.Order);
            Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
            AssertRestored(session, mine.Return);
            OnServer(_ =>
            {
                // the mast is her rigging: no sails, she cannot flee; not sunk, not taken, nothing paid yet
                Assert.False(pirate.Dead, "a dismasted ship sank on the deck's account");
                Assert.Equal(0, pirate.Sail);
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
            long money = OnServer(_ => session.Money);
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
    public async Task Cutting_sound_hooks_or_felling_a_sound_mast_takes_half_a_minute_or_more()
    {
        int exit = OnServer(context => { int e = context.Data.Rules.Boarding.ExitSeconds; context.Data.Rules.Boarding.ExitSeconds = 1; return e; });
        try
        {
            foreach ((string account, int order, int id) in new[] { ("itdeckpacehook", 2, 987_108), ("itdeckpacemast", 1, 987_109) })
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
                _output.WriteLine($"order {order}: {encounter.Outcome} after {seconds:F0} s (hooks {encounter.Hooks.Length}x{encounter.HookMax}, mast {theirs.MastMax}, "
                    + $"reps {mine.Sailors.Count} at {mine.AttackPercent} %, blows {mine.HookBlows + mine.MastBlows})");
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
    public async Task A_captain_beaten_on_deck_loses_his_ship_at_sea_not_his_life()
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
            Assert.True(await BackAtSeaAsync(client, session, encounter), "not back at sea");
            OnServer(_ =>
            {
                Assert.True(session.SeaSunk, "the beaten captain kept his ship");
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
}
