using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sea-combat fixes from the Unity playthrough (OPENVCO_PLAN.md, docs/sea-combat.md "Crew, arcs and pacing"): wounded
/// sailors recover, an empty deck is not a sinking, the respawn goes to the last port, who-escaped wording, the place name
/// of a battle, instance entry before the first shot, the Protecting Flag, encounter ranks for a starter ship, and the
/// structured SeaEvent lines.
/// </summary>
[Collection("server")]
public sealed class SeaCombatFixTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _log = new();

    public SeaCombatFixTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private SeaWorld Sea => SeaWorld.Of(Context);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        client.ScriptReceived += message =>
        {
            if (message.Text.StartsWith("SeaEvent ", StringComparison.Ordinal)) lock (log) log.Add(message.Text);
        };
        _log[client] = log;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(GameClient client)
    {
        string name = Name(client.Options.Account);
        for (int tries = 0; ; tries++)
        {
            ClientSession? session = OnServer(() => World.Sessions.FirstOrDefault(s => s.Name == name && s.InWorld));
            if (session != null) return session;
            if (tries > 40) throw new InvalidOperationException($"no session for {name}");
            Thread.Sleep(50);
        }
    }

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private List<string> Log(GameClient client)
    {
        lock (_log[client]) return _log[client].ToList();
    }

    private bool Heard(GameClient client, string fragment) => Log(client).Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    private SeaNpcState SpawnPirate(ClientSession session, int id, float distance, string kind = "Raiding", bool transient = true)
    {
        (float x, float z) = session.Mover!.Now();
        NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, session.Scene, atSea: true);
        (float px, float pz) = (x + distance, z);
        for (int k = 0; k < 32; k++)
        {
            double angle = Math.PI * 2 * k / 32;
            float cx = x + (float)Math.Sin(angle) * distance, cz = z + (float)Math.Cos(angle) * distance;
            if (grid == null || grid.IsWalkable(cx, cz))
            {
                (px, pz) = (cx, cz);
                break;
            }
        }
        SeaNpcDefinition definition = SeaContent.Pirate(Sea.Combat, id, session.Scene, "Test", 1, kind, px, pz);
        definition.RespawnSeconds = 0;
        definition.Transient = transient;
        return Sea.Spawn(definition);
    }

    [ClientInstallFact]
    public async Task Wounded_sailors_recover_ashore_and_at_sea_but_not_under_fire()
    {
        using GameClient client = await JoinAsync("crewheal");
        ClientSession session = Session(client);
        long now = GameClock.UnixSeconds;
        int period = Sea.Data.Rules.CrewRecoverySeconds;
        (int healthy, int wounded) = OnServer(() =>
        {
            session.SetSailors(5, 20);
            session.Character.CrewRestAt = now - period * 10L;
            session.RecoverCrew(now);
            return (session.Character.Sailors, session.Character.SailorsWounded);
        });
        _output.WriteLine($"ashore after 10 periods: {healthy} healthy, {wounded} wounded");
        Assert.Equal(0, wounded);
        Assert.Equal(25, healthy);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "fit for duty again"), Wait), "no recovery message");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "SeaEvent Crew 25 0"), Wait), "no SeaEvent Crew line");

        await ShipAsync(client, 1024003);
        int atSea = OnServer(() =>
        {
            session.SetSailors(10, 10);
            session.Character.CrewRestAt = now - period * 2L;
            return session.RecoverCrew(now);
        });
        Assert.Equal(2 * Math.Max(1, session.FleetSailorsMax * Sea.Data.Rules.CrewRecoveryPercentAtSea / 100), atSea);
        int underFire = OnServer(() =>
        {
            session.MarkAttacked();
            session.Character.CrewRestAt = now - period * 4L;
            return session.RecoverCrew(now);
        });
        Assert.Equal(0, underFire);
    }

    [ClientInstallFact]
    public async Task An_empty_deck_is_not_a_sinking_but_boarders_who_beat_the_crew_sink_the_ship()
    {
        using GameClient client = await JoinAsync("crewzero");
        await ShipAsync(client, 1024003);
        ClientSession session = Session(client);
        SeaNpcState pirate = OnServer(() => SpawnPirate(session, 958_101, 60f));
        try
        {
            (bool sunk, int hull) = OnServer(() =>
            {
                session.SetShipHull(session.ShipHullMax);
                session.SetSailors(0, session.FleetSailorsMax);
                session.TakeSeaNpcBlow(pirate, 10, 0, 3, "test ram");
                return (session.SeaSunk, session.ShipHull);
            });
            Assert.False(sunk, "a ram on a ship with hull left but no healthy crew sank her");
            Assert.Equal(session.ShipHullMax - 10, hull);
            bool taken = OnServer(() =>
            {
                session.SetSailors(2, session.FleetSailorsMax - 2);
                session.TakeSeaNpcBlow(pirate, 0, 0, 2, "test boarding", boarding: true);
                return session.SeaSunk;
            });
            Assert.True(taken, "boarders who beat the last sailor did not sink the ship");
            // a lost boarding counts as a sinking (owner decision 2026-12-21), no longer a capture
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "your ship goes down"), Wait), "no sinking message");
            Assert.False(Heard(client, "takes your ship"), "the old capture is still told");
            // LoseShip sends the notice, then the SeaEvent script: the second packet may be read in a later pump.
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "SeaEvent Lost 1"), Wait), "no SeaEvent Lost (boarded)");
            client.Command("GoHome Dead");
            // Back in port with a working crew.
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "brought back to the last port"), TimeSpan.FromSeconds(12)), "no respawn");
            Assert.True(OnServer(() => session.Character.Sailors) >= 1, "came back without a healthy sailor");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(pirate.Definition.Id); return 0; });
        }
    }

    // Live 0.70 audit: a raider alongside a ship whose sailors were all wounded never boarded (Board needed a defender) and
    // shelled it for minutes; with nobody to fight them off the boarding is lost: the ship sinks and the captain goes to port.
    [ClientInstallFact]
    public async Task Raiders_sink_a_ship_whose_whole_crew_is_wounded_and_her_captain_goes_to_port()
    {
        using GameClient client = await JoinAsync("crewgone");
        await ShipAsync(client, 1024003);
        ClientSession session = Session(client);
        SeaNpcState pirate = OnServer(() => SpawnPirate(session, 958_103, 6f, transient: false));
        try
        {
            OnServer(() =>
            {
                session.SetShipHull(session.ShipHullMax);
                session.SetSailors(0, session.FleetSailorsMax);
                pirate.Definition.Ai = "Hunter";
                pirate.Definition.FleePercent = 0;
                pirate.Target = session;
                pirate.FightingSince = GameClock.TickCount64 - 120_000;
                pirate.AggroUntil = GameClock.TickCount64 + 120_000;
                pirate.Mode = SeaNpcMode.Chase;
                return 0;
            });
            bool boarded = await client.PumpUntilAsync(() => Heard(client, "None of your sailors is fit"), TimeSpan.FromSeconds(20));
            _output.WriteLine(OnServer(() => $"pirate boards={pirate.Definition.Boards} target={pirate.Target?.Name} mode={pirate.Mode} dead={pirate.Dead} sailors={pirate.Sailors} pos={pirate.Position} me={session.Mover!.Now()}"));
            Assert.True(boarded, "the raider never boarded the empty deck");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "your ship goes down"), Wait), "the ship was not sunk");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "SeaEvent Boarded"), Wait), "no SeaEvent Boarded line");
            // no Return to Homeland click: a lost boarding takes the captain back to port by itself
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "brought back to the last port"), TimeSpan.FromSeconds(12)), "not taken to port");
            Assert.False(OnServer(() => session.SeaSunk), "still on the wreck");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(pirate.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task A_raider_at_broadside_stand_off_closes_in_and_boards_instead_of_shelling_the_ship_to_the_bottom()
    {
        // Unity runs (AUDIT 104/107): the raider kept the 60 %-of-range stand-off and sank the ship without ever boarding.
        using GameClient client = await JoinAsync("raidclose");
        await ShipAsync(client, 1024003);
        ClientSession session = Session(client);
        float range = OnServer(() => Sea.CannonOf(SeaContent.Pirate(Sea.Combat, 958_104, session.Scene, "Test", 1, "Raiding", 0, 0)).Range);
        SeaNpcState pirate = OnServer(() => SpawnPirate(session, 958_104, range * 0.8f, transient: false));
        try
        {
            OnServer(() =>
            {
                // at the broadside stand-off she lies across the line of sight (spawned, her stern pointed at the captain and
                // half a turn at 6 degrees a second took the time meant for closing in)
                (float px, float pz) = pirate.Position;
                (float mx, float mz) = session.Mover!.Now();
                pirate.PlaceAt(px, pz, ShipManeuver.Tenths(Math.Atan2(mx - px, mz - pz) + Math.PI / 2));
                session.SetShipHull(session.ShipHullMax);
                pirate.Definition.Ai = "Hunter";
                pirate.Definition.FleePercent = 0;
                pirate.Target = session;
                pirate.FightingSince = GameClock.TickCount64 - 120_000;
                pirate.AggroUntil = GameClock.TickCount64 + 120_000;
                pirate.Mode = SeaNpcMode.Chase;
                return 0;
            });
            bool boarded = await client.PumpUntilAsync(() => Heard(client, "board your ship"), TimeSpan.FromSeconds(40));
            _output.WriteLine(OnServer(() => $"range {range:F1} pirate pos={pirate.Position} me={session.Mover!.Now()} hull {session.ShipHull}/{session.ShipHullMax}"));
            Assert.True(boarded, "the raider never closed in to board");
            Assert.True(OnServer(() => session.ShipHull) > 0, "sunk before the boarding");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(pirate.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Teleport_Back_after_a_sinking_returns_to_port_at_once()
    {
        // 0.70 "Teleport Back" (shown while the own object is Dead) sends GoHome: the sunk captain respawns in the last port
        // at once, with the sinking rules (hull, crew).
        using GameClient client = await JoinAsync("teleportback");
        ClientSession session = Session(client);
        int home = OnServer(() => session.Scene);
        await ShipAsync(client, 1024003);
        SeaNpcState pirate = OnServer(() => SpawnPirate(session, 958_102, 60f));
        try
        {
            bool sunk = OnServer(() =>
            {
                session.SetShipHull(5);
                session.TakeSeaNpcBlow(pirate, 50, 0, 0, "test broadside");
                return session.SeaSunk;
            });
            Assert.True(sunk, "the ship did not sink");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Dead") == 1, Wait), "own object not Dead (no Teleport Back)");
            var started = GameClock.UtcNow;
            client.Command("GoHome");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "brought back to the last port"), TimeSpan.FromSeconds(3)), "GoHome did not bring the captain back");
            Assert.True(GameClock.UtcNow - started < TimeSpan.FromSeconds(3.5), "the respawn waited for the 4 s timer");
            _output.WriteLine($"back after {(GameClock.UtcNow - started).TotalMilliseconds:0} ms");
            Assert.False(OnServer(() => session.SeaSunk));
            Assert.Equal(home, OnServer(() => session.Scene));
            Assert.True(OnServer(() => session.Character.Sailors) >= 1, "came back without a healthy sailor");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(pirate.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Devstate_applies_scene_position_time_weather_money_and_level_in_one_step()
    {
        using GameClient client = await JoinAsync("devstate");
        ClientSession session = Session(client);
        client.Say("/devstate scene=1024999 pos=100,21.6 hour=17 weather=4 money=123456 level=10");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.Scene) == 1024999, Wait), "not moved to Athens Suburb");
        (float x, float z) = OnServer(() => session.Mover!.Now());
        Assert.True(MathF.Abs(x - 100f) < 3f && MathF.Abs(z - 21.6f) < 3f, $"position {x:0.#},{z:0.#}");
        Assert.Equal(123456, OnServer(() => session.Money));
        Assert.Equal(17, OnServer(() => session.HourOverride));
        Assert.Equal(4, OnServer(() => session.WeatherOverride));
        Assert.True(OnServer(() => session.SkillLevel(session.FightingSkill())) >= 10, "fighting skill below 10");
        Assert.False(OnServer(() => session.AtSea));

        client.Say("/devstate scene=1024003 pos=700,600 sea=1 repair=1");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.Scene == 1024003 && session.AtSea), Wait), "not at sea in Athens Offshore");
        Assert.Equal(OnServer(() => session.ShipHullMax), OnServer(() => session.ShipHull));
    }

    [ClientInstallFact]
    public async Task Melee_requires_contact_and_fallen_player_waits_for_the_last_port_button()
    {
        using var c = await JoinAsync("landdefeat");
        var s = Session(c);
        c.Say("/go 1024001");
        Assert.True(await c.PumpUntilAsync(() => c.World.SceneId == 1024001, Wait));
        lock (World.Sync)
        {
            s.Character.LastPort = 1024002;
            s.SetReputation(1000);
            var (x, z) = s.Mover!.Now();
            var foe = new MonsterDefinition { Id = 990012, Scene = s.Scene, Name = "Test Elk", Attack = 10000, Hit = 5000 };
            var state = new MonsterState { X = x + 8, Z = z, Hp = 100 };
            for (int i = 0; i < 10; i++) s.TakeMonsterHit(foe, state);
            Assert.Equal(s.MaxHp, s.Hp);
            state.X = x;
            for (int i = 0; i < 10 && s.Hp > 0; i++) s.TakeMonsterHit(foe, state);
            Assert.Equal(0, s.Hp);
            Assert.Equal(970, s.Character.Reputation);
            s.MoveTo(x + 5, z);
            Assert.Equal((x, z), s.Mover.Now());
        }
        Assert.True(await c.PumpUntilAsync(() => c.World.Self.Int("Dead") == 1, Wait));
        Assert.Equal(0, c.World.Self.Int("HP"));
        c.Command("AskSit");
        await Pump(c, 1200);
        Assert.Equal(1024001, c.World.SceneId);
        Assert.False(OnServer(() => s.Resting));
        c.Command("GoHome Dead");
        Assert.True(await c.PumpUntilAsync(() => c.World.SceneId == 1024002 && c.World.Self.Int("HP") > 0, Wait));
        Assert.Equal(0, c.World.Self.Int("Dead"));
        Assert.Equal(s.MaxHp, s.Hp);
        Assert.Equal(970, s.Character.Reputation);
    }

    [ClientInstallFact]
    public async Task Gm_hull_zero_at_sea_sinks_the_ship()
    {
        using GameClient client = await JoinAsync("gmhull");
        ClientSession session = Session(client);
        await ShipAsync(client, 1024003);
        client.Say("/hull 40");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.ShipHull) == 40, Wait), "/hull 40 did not set the hull");
        client.Say("/hull 0");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Your ship was sunk by the storm"), Wait), "/hull 0 did not sink the ship");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Dead") == 1, Wait), "own object not Dead");
        await Pump(client, 4800);
        Assert.True(OnServer(() => session.SeaSunk));
        Assert.Equal(0, Convert.ToInt32(client.World.View(ViewId.Ship)!.Items[1]["S/HP"]));
        client.Command("GoHome Dead");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "brought back to the last port"), Wait), "no respawn");
        Assert.Equal(1, OnServer(() => session.ShipHull));
        Assert.Equal(1, Convert.ToInt32(client.World.View(ViewId.Ship)!.Items[1]["S/HP"]));
    }

    [ClientInstallFact]
    public async Task A_lost_world_map_fight_brings_the_captain_back_to_the_port_he_sailed_from()
    {
        using GameClient client = await JoinAsync("respawnport");
        ClientSession session = Session(client);
        int home = OnServer(() => session.Scene);
        _output.WriteLine($"starts in {home}");
        OnServer(() => { session.Character.LastPort = 0; return 0; });
        await ShipAsync(client, 1000001);
        Assert.Equal(home, OnServer(() => session.Character.LastPort));

        // A Crete battlefield ring ship engages: the fight moves to an open-sea battle copy far from home (SEA-03, c31b9d9:
        // a fight begun on the High Seas gets its own copy of the 0.70 open-sea scene 1900001, no longer the nearest offshore scene).
        SeaNpcState ring = OnServer(() =>
        {
            Sea.EnsureWorldSpawns(1000001);
            // the ring ships sail inside the battlefield copies now (SeaWorld.Battlefields): one is put on the map for the test
            return Sea.PlaceWorldShip("crete-rings", 0);
        });
        try
        {
            client.Say(FormattableString.Invariant($"/tp {ring.HomeX + 4f} {ring.HomeZ}"));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Sea.OpenSeaHost, TimeSpan.FromSeconds(15)),
                $"the battlefield ship never engaged (scene {client.World.SceneId})");
            int battle = client.World.SceneId;
            Assert.NotEqual(0, OnServer(() => session.Copy));
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "fought on the open sea"), Wait), "no battle line");
            string line = Log(client).First(text => text.Contains("fought on the open sea", StringComparison.Ordinal));
            _output.WriteLine(line);
            Assert.DoesNotContain("waters off", line);
            Assert.DoesNotContain("Offshore", line);
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "SeaEvent Engaged " + battle), Wait), "no SeaEvent Engaged");

            SeaNpcState copy = OnServer(() => Sea.EncounterShipsOf(session).Single());
            OnServer(() => { session.TakeSeaNpcBlow(copy, session.ShipHull + 1, 0, 0, "test broadside"); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Dead") == 1, Wait));
            client.Command("GoHome Dead");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId != battle, Wait), "no respawn after the loss");
            await Pump(client, 500);
            _output.WriteLine($"respawned in {client.World.SceneId} (sailed from {home}, fought in {battle})");
            Assert.Equal(home, client.World.SceneId);
            Assert.True(Heard(client, "SeaEvent Respawn " + home), "no SeaEvent Respawn");
        }
        finally
        {
            // The ring ship would otherwise respawn on top of the next Crete marker test.
            OnServer(() => { Sea.Despawn(ring.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task A_fleeing_pirate_escapes_and_a_chasing_one_is_outrun()
    {
        using GameClient client = await JoinAsync("outrun");
        await ShipAsync(client, 1024003);
        ClientSession session = Session(client);
        (SeaNpcState runner, SeaNpcState chaser) = OnServer(() =>
        {
            SeaNpcState a = SpawnPirate(session, 958_201, 40f);
            SeaNpcState b = SpawnPirate(session, 958_202, 40f);
            foreach (SeaNpcState ship in new[] { a, b })
            {
                ship.Definition.Ai = "Hunter";
                ship.Owner = session;
                ship.Target = session;
            }
            a.Mode = SeaNpcMode.Flee;
            b.Mode = SeaNpcMode.Chase;
            (float x, float z) = session.Mover!.Now();
            float far = Sea.Combat.Encounters.EscapeDistance + 50f;
            a.PlaceAt(x + far, z, 0);
            b.PlaceAt(x - far, z, 0);
            return (a, b);
        });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, $"The {runner.Definition.Name} escapes") && Heard(client, "You have outrun the"), Wait),
            string.Join(" | ", Log(client)));
        Assert.Contains(Log(client), text => text.StartsWith("SeaEvent Escaped", StringComparison.Ordinal));
        Assert.Contains(Log(client), text => text.StartsWith("SeaEvent Outran", StringComparison.Ordinal));
        Assert.True(runner.Gone && chaser.Gone);
    }

    [ClientInstallFact]
    public async Task Instance_entry_is_announced_before_its_ships_open_fire()
    {
        using GameClient client = await JoinAsync("instorder");
        ClientSession session = Session(client);
        SeaInstanceState crete = Sea.Instances.First(i => i.Definition.Key == "crete-pirates");
        bool enforce = OnServer(() => Context.Settings.SeaCombat.EnforceInstanceLevels);
        OnServer(() => { Context.Settings.SeaCombat.EnforceInstanceLevels = false; return 0; });
        try
        {
            await ShipAsync(client, crete.Definition.Scene);
            client.Say(FormattableString.Invariant($"/tp {crete.X} {crete.Z}"));
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "turns toward you"), TimeSpan.FromSeconds(20)),
                "no instance ship went for the captain: " + string.Join(" | ", Log(client)));
        }
        finally
        {
            OnServer(() => { Context.Settings.SeaCombat.EnforceInstanceLevels = enforce; return 0; });
        }
        List<string> log = Log(client);
        int enter = log.FindIndex(text => text.StartsWith("You enter", StringComparison.Ordinal) || text.Contains("these pirate waters need", StringComparison.Ordinal));
        int aggro = log.FindIndex(text => text.Contains("turns toward you", StringComparison.Ordinal));
        _output.WriteLine($"enter at {enter}, first aggro at {aggro}");
        Assert.True(enter >= 0, "no entry line");
        Assert.True(aggro < 0 || enter < aggro, "a ship attacked before the entry line");
        Assert.Contains(log, text => text.StartsWith("SeaEvent Instance", StringComparison.Ordinal));
    }

    [ClientInstallFact]
    public async Task A_Protecting_Flag_keeps_pirates_off()
    {
        using GameClient client = await JoinAsync("seaflag");
        ClientSession session = Session(client);
        await ShipAsync(client, 1024003);
        string flag = Sea.Combat.ProtectingFlags.Keys.First();
        int index = OnServer(() =>
        {
            session.GiveItem(flag, 1);
            return session.Items.First(item => item.Value.Name == flag).Key;
        });
        Assert.True(OnServer(() => session.UseItem(index)));
        Assert.True(OnServer(() => session.SeaProtected), "the flag did not protect");
        Assert.False(OnServer(() => Sea.MayAmbush(session)), "encounters still roll under a Protecting Flag");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "SeaEvent Protect"), Wait), "no SeaEvent Protect");

        SeaNpcState hunter = OnServer(() =>
        {
            SeaNpcState ship = SpawnPirate(session, 958_301, 40f, transient: false);
            ship.Definition.Ai = "Hunter";
            ship.Definition.AggroRadius = 200f;
            ship.Mode = SeaNpcMode.Patrol;
            return ship;
        });
        try
        {
            await Pump(client, 2500);
            Assert.Null(OnServer(() => hunter.Target));
            OnServer(() => { session.Character.SeaProtectUntil = 1; session.SeaUpkeep(); return 0; });
            Assert.True(OnServer(() => Sea.MayAmbush(session)));
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => hunter.Target) == session, Wait), "the hunter ignored the captain after the flag came down");
            Assert.True(Heard(client, "Protecting Flag is lowered"));
        }
        finally
        {
            OnServer(() => { Sea.Despawn(hunter.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Pirates_leave_a_captain_with_notoriety_alone()
    {
        // 0.70 Suspend.ini Other_000010503: "when Notoriety is greater than 0, you will be attacked by Guards NPC or Fleets of
        // Maritime Cities; when Notoriety is 0, you will be attacked by Pirates NPC" (Crete pirates included)
        using GameClient client = await JoinAsync("seanotor");
        ClientSession session = Session(client);
        await ShipAsync(client, 1024003);
        OnServer(() => { session.Character.Notoriety = 1; return 0; });
        SeaNpcState hunter = OnServer(() =>
        {
            SeaNpcState ship = SpawnPirate(session, 958_302, 40f, transient: false);
            ship.Definition.Ai = "Hunter";
            ship.Definition.AggroRadius = 200f;
            ship.Mode = SeaNpcMode.Patrol;
            return ship;
        });
        try
        {
            await Pump(client, 2500);
            Assert.Null(OnServer(() => hunter.Target));
            OnServer(() => { session.Character.Notoriety = 0; return 0; });
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => hunter.Target) == session, Wait), "the pirate ignored a captain with notoriety 0");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(hunter.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Without_cargo_a_starter_ship_meets_single_rank_one_pirates()
    {
        using GameClient client = await JoinAsync("starterenc");
        ClientSession session = Session(client);
        await ShipAsync(client, 1024003);
        client.Say("/exp 99999999");
        await Pump(client, 300);
        (int rank, int seaBattle, int tier) = OnServer(() => (Sea.EncounterRankFor(session), session.SkillLevel("SKILL_SEABATTLE"), session.ShipTier));
        _output.WriteLine($"sea battle {seaBattle}, ship level {tier}: encounter rank {rank}");
        Assert.Equal(0, tier);
        Assert.Equal(1, rank);
        bool events = OnServer(() => Context.Settings.SeaCombat.Events);
        PendingEncounter? pending = OnServer(() =>
        {
            Sea.Random = new Random(3);
            return Sea.BeginEncounter(session);
        });
        try
        {
            if (pending != null)
            {
                Assert.Equal(1, pending.Count);
                Assert.Equal(1, pending.Rank);
                if (events) Assert.True(await client.PumpUntilAsync(() => Heard(client, "SeaEvent Ambush 1 1"), Wait), "no SeaEvent Ambush");
            }
            else Assert.True(Heard(client, "turns away"));
        }
        finally
        {
            OnServer(() =>
            {
                if (Sea.PendingFor(session) != null) Sea.AnswerEncounter(session, pay: false);
                foreach (SeaNpcState ship in Sea.EncounterShipsOf(session).ToList()) Sea.Despawn(ship.Definition.Id);
                return 0;
            });
        }
    }

    [ClientInstallFact]
    public async Task The_gun_arc_is_announced_and_matches_the_cannon()
    {
        using GameClient client = await JoinAsync("gunarc");
        ClientSession session = Session(client);
        await ShipAsync(client, 1024003);
        CannonDefinition cannon = OnServer(() => session.ShipCannon);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "SeaEvent Arc"), Wait), "no SeaEvent Arc");
        string arc = Log(client).First(text => text.StartsWith("SeaEvent Arc", StringComparison.Ordinal));
        _output.WriteLine(arc);
        Assert.StartsWith(FormattableString.Invariant($"SeaEvent Arc {cannon.FireAngle:F1} {cannon.Range:F1}"), arc);
    }
}
