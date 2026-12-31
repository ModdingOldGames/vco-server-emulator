using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The gaps of the 0.70 research import, closed (docs/content-sources.md "0.70 research import"): ship tiers 11-12, the
/// cannon hit cap, the weekend siege window, the Roman Arena, the Glory Arena slots, the Oslo Fleet Contention, the Mayan
/// 3F prisoner rescue, the 2008-2009 events and the floor bosses' storm / sleep counters on the server.
/// </summary>
[Collection("server")]
public sealed class Gaps070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public Gaps070Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret",
            ClientVersion = OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath) == OpenVCO.Formats.ClientVersion.V070 ? ProtocolVersion.V070 : ProtocolVersion.Beta121,
        });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private ClientSession Session(GameClient client) => Find(client.Options.Account)!;

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Session(client));
    }

    private void OnServer(GameClient client, Action<ClientSession> action)
    {
        lock (World.Sync) action(Session(client));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment, int seconds = 10)
        => await client.PumpUntilAsync(() => { lock (_notices[client]) return _notices[client].Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase)); }, TimeSpan.FromSeconds(seconds));

    private void Forget(GameClient client)
    {
        lock (_notices[client]) _notices[client].Clear();
    }

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }

    // ---------------------------------------------------------------- 1. ship tiers 11-12

    [Client070InstallFact]
    public async Task Ships_of_tiers_11_and_12_are_sold_and_rebuilt_at_the_New_World_shipyards()
    {
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        // 2011070, the Caraoelle Sailboat, is an NPC hull only (SoldierSeaTests)
        Assert.False(yard.Find(2011070)!.Sold, "the Caraoelle Sailboat is sold again");
        for (int model = 2011061; model <= 2011069; model++)
        {
            ShipDefinition ship = yard.Find(model) ?? throw new Xunit.Sdk.XunitException($"ship {model} missing");
            Assert.True(ship.Sold, $"{model} not sold");
            Assert.InRange(ship.Tier, 11, 12);
            Assert.True(ship.Hull > yard.Find(ship.Kind, 10)!.Hull, $"{model} hull {ship.Hull} not above tier 10");
            _output.WriteLine($"{model} {ship.Label} tier {ship.Tier} class {ship.Kind}: hull {ship.Hull}, sail {ship.Sail}, crew {ship.Sailors}, cannons {ship.Cannons}, Voyage {ship.Voyage}, profession {ship.Profession}, {ship.Price}");
        }
        // CM0418 is the 0.70 namelist's merchant Guardian Multi Mast Vessel: BBO rebuild-tooltip totals (bbo-wiki-crossref-ships.md).
        Assert.Equal((300, 54, 115), (yard.Find(2011068)!.Sailors, yard.Find(2011068)!.Cannons, yard.Find(2011068)!.Voyage));
        Assert.Equal((850, 48), (yard.Find(2011069)!.Sailors, yard.Find(2011069)!.Cannons));
        Assert.Contains("San Francisco", yard.FindRebuild(11)!.Cities);
        Assert.Equal(2, yard.FindRebuild(12)!.Items.Count);
        ShipyardPort francisco = GameplayData.For(_fixture.Server!.Settings).Shipyards.Single(p => p.Place == "San Francisco");
        Assert.Contains(2011061, francisco.Ships);
        Assert.Contains(2011069, francisco.Ships);

        using GameClient client = await JoinAsync("tier12cap");
        (bool guardian, string why, bool officer) = OnServer(client, s =>
        {
            foreach (string skill in new[] { "SKILL_NAVIGATE", "SKILL_SEABATTLE" }) Research070Helpers.SetSkill(Context, s, skill, 120);
            s.Character.WorkRoute = 1;
            bool g = s.MayCommand(yard.Find(2011065)!, out string refusal);
            return (g, refusal, s.MayCommand(yard.Find(2011064)!, out _));
        });
        Assert.False(guardian);
        Assert.Contains("flagship", why);
        Assert.True(officer);
    }

    // ---------------------------------------------------------------- 2. cannon hit cap, sieges, arenas, fleet contention

    [ClientInstallFact]
    public void The_cannon_accuracy_rating_stops_at_the_0_70_cap_of_250()
    {
        var rules = new ShipRules();
        Assert.Equal(250, Context.Data.Research070.Patches.CannonHitCap);
        Assert.Equal(250, CombatRules.CannonAccuracy(rules, 120, 0, 100, 250));
        Assert.Equal(rules.BaseHitPercent + rules.HitPercentPerCannonFightLevel * 10, CombatRules.CannonAccuracy(rules, 10, 0, 0, 250));
        // A rating above 100 buys margin against a dodging ship: 250 - 100 dodge still hits every time, 150 - 100 half.
        Assert.Equal(100, CombatRules.CannonHitPercent(250, 100));
        Assert.Equal(50, CombatRules.CannonHitPercent(150, 100));
    }

    [ClientInstallFact]
    public void Colony_sieges_are_fought_in_the_weekend_window()
    {
        ColonyDirectory colonies = ColonyDirectory.Of(Context);
        long Unix(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();
        var tuesday = new DateTime(2026, 12, 1, 15, 0, 0);
        Assert.Equal((Unix(new DateTime(2026, 12, 5, 20, 0, 0)), Unix(new DateTime(2026, 12, 5, 22, 0, 0))), colonies.SiegeWindow(tuesday));
        var saturdayEvening = new DateTime(2026, 12, 5, 21, 0, 0);
        Assert.Equal((Unix(saturdayEvening), Unix(new DateTime(2026, 12, 5, 22, 0, 0))), colonies.SiegeWindow(saturdayEvening));
        var sundayNight = new DateTime(2026, 12, 6, 23, 0, 0);
        Assert.Equal(Unix(new DateTime(2026, 12, 12, 20, 0, 0)), colonies.SiegeWindow(sundayNight).Starts);
    }

    [Client070InstallFact]
    public async Task The_Roman_Arena_is_a_penalty_free_free_for_all_whose_best_fighter_becomes_European_War_God()
    {
        ArenaDirectory arenas = ArenaDirectory.Of(Context);
        Assert.True(arenas.RomanWindow(new DateTime(2026, 12, 4, 20, 30, 0)));   // Friday
        Assert.False(arenas.RomanWindow(new DateTime(2026, 12, 3, 20, 30, 0)));  // Thursday
        Assert.False(arenas.RomanWindow(new DateTime(2026, 12, 5, 22, 0, 0)));   // Saturday, closed at 22:00
        // Glory Arena team cups: twice a week (Wednesday and Saturday 20:00 [server]).
        Assert.Equal(new DateTimeOffset(new DateTime(2026, 12, 2, 20, 0, 0)).ToUnixTimeSeconds(), arenas.NextGloryCup(new DateTime(2026, 11, 30, 10, 0, 0)));
        Assert.Equal(new DateTimeOffset(new DateTime(2026, 12, 5, 20, 0, 0)).ToUnixTimeSeconds(), arenas.NextGloryCup(new DateTime(2026, 12, 3, 10, 0, 0)));

        using GameClient a = await JoinAsync("romana");
        using GameClient b = await JoinAsync("romanb");
        try
        {
            lock (World.Sync) arenas.OpenRoman(true);
            Assert.Equal("", OnServer(a, s => arenas.EnterRoman(s)));
            Assert.Equal("", OnServer(b, s => arenas.EnterRoman(s)));
            Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == ArenaDirectory.LandArena, Wait), "a not in the arena");
            Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == ArenaDirectory.LandArena, Wait), "b not in the arena");
            await a.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
            (int kills, int hp, int maxHp, bool still, int notoriety) = OnServer(a, s =>
            {
                ClientSession victim = Session(b);
                Assert.True(s.MayAttackPlayer(victim, out string reason), reason);
                victim.TakePlayerHit(s, 1_000_000);
                return (arenas.RomanRanking().First(r => r.Name == "romana").Kills, victim.Hp, victim.MaxHp, arenas.InRoman(victim), s.Notoriety);
            });
            Assert.Equal(1, kills);
            Assert.Equal(maxHp, hp);
            Assert.True(still, "the victim left the arena");
            Assert.Equal(0, notoriety);
            string closed;
            lock (World.Sync) closed = arenas.CloseRoman();
            Assert.Contains("romana is the European War God", closed);
            Assert.Contains("European War God", OnServer(a, s => s.Character.Titles));
            Assert.True(await a.PumpUntilAsync(() => a.World.SceneId != ArenaDirectory.LandArena, Wait), "not sent home");
        }
        finally
        {
            lock (World.Sync) arenas.CloseRoman();
        }
    }

    [ClientInstallFact]
    public void The_Oslo_Fleet_Contention_scores_Devil_and_Hades_bases_and_pays_glory_and_fund()
    {
        Systems070Directory systems = Systems070Directory.Of(Context);
        FleetBattleDirectory contention = FleetBattleDirectory.Of(Context);
        lock (World.Sync)
        {
            FleetGroup red = systems.Fleet("ContRed") ?? systems.Open("ContRed", "contreda");
            FleetGroup blue = systems.Fleet("ContBlue") ?? systems.Open("ContBlue", "contblueb");
            (long redGlory, long redFund, long blueGlory) = (red.Glory, red.Fund, blue.Glory);
            Assert.Contains("started", contention.Start(true));
            FleetBattleDirectory.Battle battle = contention.Current!;
            Assert.Equal(20, battle.Bases.Count);
            Assert.Equal(4, battle.Bases.Count(b => b.Hades));
            battle.Fleets.Add("ContRed");
            battle.Fleets.Add("ContBlue");
            battle.Bases.First(b => b.Hades).Holder = "ContRed";
            battle.Bases.First(b => !b.Hades).Holder = "ContBlue";
            contention.Score();
            contention.Score();
            Assert.Equal(10, battle.Scores["ContRed"]);
            Assert.Equal(2, battle.Scores["ContBlue"]);
            Assert.Contains("ContRed wins", contention.Stop());
            Assert.Equal(redGlory + 10, red.Glory);
            Assert.Equal(redFund + Context.Data.Research070.Fleets.WinnerFund, red.Fund);
            Assert.Equal(blueGlory + 2, blue.Glory);
            Assert.Null(contention.Current);
        }
    }

    // ---------------------------------------------------------------- Mayan 3F prisoner rescue

    [Client070InstallFact]
    public async Task The_Mayan_3F_rescue_runs_clockwise_and_frees_the_king_and_the_bonus_bosses()
    {
        int seconds = World.ExecutionSeconds;
        World.ExecutionSeconds = 3;
        try
        {
            using GameClient client = await JoinAsync("mayarescue");
            await GoAsync(client, World.MayanRescueFloor);
            Assert.True(await HearAsync(client, "executioners raise their axes"), "no rescue start");
            int copy = OnServer(client, s => s.Copy);
            List<MonsterDefinition> order;
            lock (World.Sync)
            {
                World.RescueState rescue = World.Rescue(copy)!;
                order = rescue.Order;
                Assert.Equal(4, order.Count);
                // The first two executioners fall in time, the other two do not.
                World.Monster(order[0], copy).Dead = true;
                World.Monster(order[1], copy).Dead = true;
            }
            Assert.True(await HearAsync(client, "2 of 4 prisoners saved", 30), "rescue did not finish");
            lock (World.Sync)
            {
                World.RescueState rescue = World.Rescue(copy)!;
                Assert.True(rescue.Done);
                Assert.Equal(2, rescue.Rescued);
                var risen = Context.Data.Monsters.Values.Where(m => m.Scene == World.MayanRescueFloor && m.SummonedBy == World.RescueSummonKey).ToList();
                Assert.Equal(3, risen.Count);
                Assert.Equal(2, risen.Count(m => !World.Monster(m, copy).Dead));
                Assert.False(World.Monster(risen.Single(m => m.Boss.Length > 0), copy).Dead);
            }
            Assert.True(Context.Data.Npcs.Values.Count(n => n.Scene == World.MayanRescueFloor && n.Name == "Prisoner") == 4, "prisoners missing");
        }
        finally
        {
            World.ExecutionSeconds = seconds;
        }
    }

    // ---------------------------------------------------------------- 3. events

    [ClientInstallFact]
    public async Task The_2008_2009_events_run_their_NPCs_monsters_and_turn_ins_and_a_GM_can_force_them()
    {
        GameEventCatalog catalog = Context.Data.Events;
        Assert.Equal(7, catalog.Events.Count);
        EventDirectory events = EventDirectory.Of(Context);
        using GameClient client = await JoinAsync("eventtester");
        try
        {
            // Christmas: Anna's elk hunt (research secH #4: 10,000,000 silver + 20,000 reputation + the sock pocket and the wand).
            GameEventDefinition christmas = catalog.Find("christmas")!;
            lock (World.Sync) events.Force("christmas", true);
            NpcDefinition anna = Context.Data.Npcs.Values.Single(n => n.Event == "christmas" && n.Name == "Anna");
            Assert.True(events.Visible(anna));
            lock (World.Sync)
                foreach (EventMonster elk in christmas.Monsters)
                    Assert.False(World.Monster(Context.Data.Monsters[elk.Id]).Dead, $"{elk.Name} not out");
            int turnIn = christmas.TurnIns.FindIndex(t => t.Npc == "christmas-anna");
            Assert.Contains("0 of 6", OnServer(client, s => s.TurnIn(christmas, turnIn)));
            (long before, int reputation) = OnServer(client, s => ((long)s.Money, s.Character.Reputation));
            string reward = OnServer(client, s =>
            {
                foreach (EventMonster elk in christmas.Monsters) s.Character.EventProgress[$"kill:christmas:{elk.Key}"] = GameClock.Now.ToString("yyyy");
                return s.TurnIn(christmas, turnIn);
            });
            Assert.Contains("10,000,000 silver", reward);
            Assert.Equal(before + 10_000_000, OnServer(client, s => (long)s.Money));
            Assert.Equal(reputation + 20_000, OnServer(client, s => s.Character.Reputation));
            Assert.True(OnServer(client, s => s.OwnedAnywhereOf("DJ007136") == 1 && s.OwnedAnywhereOf("ZB005019") == 1), "christmas articles missing");
            Assert.Contains("this year", OnServer(client, s => s.TurnIn(christmas, turnIn)));
            lock (World.Sync) events.Force("christmas", false);
            Assert.False(events.Visible(anna));
            lock (World.Sync) Assert.True(World.Monster(Context.Data.Monsters[christmas.Monsters[0].Id]).Dead, "elk still out after the event");

            // The Olympic escort: Athens -> Beijing (research secH #6).
            GameEventDefinition olympics = catalog.Find("olympics")!;
            lock (World.Sync) events.Force("olympics", true);
            Assert.Contains("You receive", OnServer(client, s => s.TurnIn(olympics, 0)));
            Assert.Equal(1, OnServer(client, s => s.OwnedAnywhereOf("PropDJ3198")));
            Assert.Contains("500,000 silver", OnServer(client, s => s.TurnIn(olympics, 1)));
            Assert.Equal((0, 1), OnServer(client, s => (s.OwnedAnywhereOf("PropDJ3198"), s.OwnedAnywhereOf("DJ007104"))));
            Assert.Contains("tomorrow", OnServer(client, s => s.TurnIn(olympics, 0)));

            // The regatta: start at the Race Starter, the checkpoints are still ahead.
            GameEventDefinition regatta = catalog.Find("regatta")!;
            lock (World.Sync) events.Force("regatta", true);
            NpcDefinition starter = Context.Data.Npcs.Values.Single(n => n.Event == "regatta");
            Assert.True(OnServer(client, s => s.HandleEventOption(starter.Id, EventOptions.RaceStart)));
            Assert.NotNull(events.RaceOf("eventtester"));
            Assert.True(OnServer(client, s => s.HandleEventOption(starter.Id, EventOptions.RaceFinish)));
            Assert.Equal(0, events.RaceOf("eventtester")!.Passed);

            // Out of season nothing shows; the calendar decides again after "clear".
            lock (World.Sync) events.Calendar();
            Assert.Equal(GameClock.Now.Month == 12, events.Active("christmas"));
        }
        finally
        {
            lock (World.Sync) events.Calendar();
        }
    }

    // ---------------------------------------------------------------- 4. the storm's counters on the server

    [Client070InstallFact]
    public async Task The_Mayan_storm_misses_players_outside_its_circle_and_breaks_up_under_a_stun()
    {
        using GameClient client = await JoinAsync("stormtest");
        await GoAsync(client, 1602101);
        MonsterDefinition mage = Context.Data.Monsters.Values.Single(m => m.Boss == "maya-1f");
        BossRule rule = Context.Data.Research070.Boss("maya-1f")!;
        int copy = OnServer(client, s => s.Copy);
        // Out of the circle: the storm passes, the HP stays.
        int hp = OnServer(client, s =>
        {
            MonsterState state = World.Monster(mage, copy);
            // Between the storm's radius (12 m) and the boss's reach (14 m): still its target, out of the storm; no blows for a minute.
            s.TeleportTo(state.X + rule.AoeRadius + 1, state.Z);
            state.Target = s;
            state.NextAttackAt = GameClock.TickCount64 + 60_000;
            // Held in place: since 4aad9fc a monster closes to melee contact before it swings, which walked the boss into
            // storm range of its target before the warning (the storm is centred where the boss stands then).
            state.HeldUntil = GameClock.TickCount64 + 60_000;
            state.NextAoeAt = GameClock.TickCount64;
            state.AoeCastAt = 0;
            return s.Hp;
        });
        Assert.True(await HearAsync(client, "gathers power"), "no warning");
        Assert.True(await HearAsync(client, "unleashes a storm"), "no storm");
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        Assert.Equal(hp, OnServer(client, s => s.Hp));
        // A stun during the warning breaks the storm up.
        Forget(client);
        OnServer(client, s =>
        {
            MonsterState state = World.Monster(mage, copy);
            state.AoeUntil = 0;
            state.Target = s;
            state.NextAttackAt = GameClock.TickCount64 + 60_000;
            state.NextAoeAt = GameClock.TickCount64;
        });
        Assert.True(await HearAsync(client, "gathers power"), "no second warning");
        OnServer(client, s => { World.Monster(mage, copy).StunnedUntil = GameClock.TickCount64 + 5000; });
        Assert.True(await HearAsync(client, "storm breaks up"), "stun did not interrupt");

        // Sleep: Immune resists it, damage wakes the sleeper.
        (bool immune, bool slept, bool woke) = OnServer(client, s =>
        {
            Assert.True(s.ApplyBuff("BF0878", 30, "test"));
            bool resisted = !s.BossSleep(mage, 40);
            s.RemoveBuff("BF0878");
            bool asleep = s.BossSleep(mage, 40) && s.Asleep;
            s.SetHp(s.MaxHp);
            s.TakeBossDamage(mage, 1);
            return (resisted, asleep, !s.Asleep);
        });
        Assert.True(immune, "Immune did not resist the sleep");
        Assert.True(slept, "no sleep");
        Assert.True(woke, "damage did not wake the sleeper");
        OnServer(client, s =>
        {
            MonsterState state = World.Monster(mage, copy);
            state.Target = null;
            state.HeldUntil = 0;
        });
    }
}
