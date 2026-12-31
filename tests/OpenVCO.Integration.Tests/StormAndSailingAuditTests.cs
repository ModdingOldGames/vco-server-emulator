using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Audit 2026-12-12 (docs/audit-discoveries-sea.md): storms on the high seas (gather ahead, catch, batter hull and sail,
/// blow over), the sail-durability knee of the speed model, telescope grades, and ship manoeuvres to goals inside the
/// turning circle (no endless orbit).
/// </summary>
[Collection("server")]
public sealed class StormAndSailingAuditTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public StormAndSailingAuditTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private async Task<(GameClient Client, List<string> Log)> JoinAsync(string account, ProtocolVersion version = ProtocolVersion.Beta121)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = version });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return (client, log);
    }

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

    private static bool Heard(List<string> log, string fragment)
    {
        lock (log) return log.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(3f, 1f, 150)]     // nearly dead ahead but inside the steerage circle
    [InlineData(10f, 2f, 150)]
    [InlineData(-6f, -4f, 150)]   // behind on the port quarter
    [InlineData(0f, -10f, 150)]   // dead astern
    [InlineData(2f, 0.5f, 600)]   // world-map rate of turn
    public void A_goal_inside_the_turning_circle_is_reached_without_orbiting(float tx, float tz, int rate)
    {
        var settings = new ManeuverSettings { CruiseSpeed = 8f, TurnRate = rate };
        List<ManeuverLeg> legs = ShipManeuver.Plan(0f, 0f, 0, new[] { (tx, tz) }, settings)!;
        float seconds = legs.Sum(l => l.Seconds);
        double swing = legs.Sum(l => Math.Abs(l.Turn) * l.Seconds / 10.0);
        _output.WriteLine($"({tx}, {tz}) rate {rate}: {legs.Count} legs, {seconds:F1} s, swing {swing:F0} deg");
        Assert.Equal(tx, legs[^1].ToX, 2);
        Assert.Equal(tz, legs[^1].ToZ, 2);
        Assert.True(swing < 400, $"the bow swung {swing:F0} degrees: she circled the goal");
        Assert.True(seconds < 40f, $"{seconds:F1} s to a goal {MathF.Sqrt(tx * tx + tz * tz):F1} away");
        // no give-up straight leg at the end (the planner's last resort)
        Assert.False(legs[^1].Turn == 0 && legs[^1].Length > 5f);
    }

    [Fact]
    public void Sail_damage_slows_the_ship_only_below_two_thirds()
    {
        var rules = new ShipRules();
        float Speed(int sail) => CombatRules.ShipSpeed(rules, 10f, rules.ReferencePropulsion, 1f, sail, 300, 30, 30, 0, 100, 1f);
        Assert.Equal(Speed(300), Speed(200), 3);     // 67 %: full speed
        Assert.True(Speed(150) < Speed(200));        // 50 %: slower
        Assert.True(Speed(0) < Speed(150));
        Assert.True(Speed(0) >= rules.MinimumSpeed);
    }

    [Fact]
    public async Task Telescopes_grade_the_search_by_their_name()
    {
        (GameClient client, _) = await JoinAsync("telescopeaudit");
        using (client)
        {
            ClientSession session = Session(client);
            OnServer(() =>
            {
                Assert.Equal(1, session.TelescopeLevel("IDName00004798"));
                Assert.Equal(9, session.TelescopeLevel("IDName00004806"));
                Assert.Equal(0, session.TelescopeLevel("IDName00000001"));
                return 0;
            });
        }
    }

    [Theory]
    // Maneuverability: half the Voyage tick of a battle or merchant ship, the whole adventure tick of an adventure ship
    // (owner 2026-12-23, docs/design/quest-gaps.md); the starter keeps 5
    [InlineData(0, 0, 50, 5)]
    [InlineData(1, 0, 103, 51)]
    [InlineData(1, 2, 309, 309)]
    [InlineData(3, 0, 371, 185)]
    [InlineData(3, 1, 371, 185)]
    [InlineData(3, 2, 1113, 1113)]
    [InlineData(6, 0, 771, 385)]
    [InlineData(10, 0, 1250, 625)]
    [InlineData(10, 2, 3751, 3751)]
    public void High_sea_training_tracks_hull_and_keeps_captain_and_ship_separate(int tier, int kind, int voyage, int move)
    {
        var ship = new ShipDefinition { Tier = tier, Kind = kind };
        var rules = new SkillRules();
        Assert.Equal((voyage, move), rules.SailingTick(ship));
        Assert.Equal((50, 5), rules.SailingTick(null));
    }

    [ClientInstallFact]
    public async Task Provisioned_high_seas_train_voyage_even_at_anchor_and_the_active_ship_only_under_way()
    {
        (GameClient client, _) = await JoinAsync("itseaexp", ProtocolVersion.V070);
        using (client)
        {
            var scripts = new List<string>();
            client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
            var session = Session(client);
            client.Say("/ship 1000001");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1000001 && client.World.Self.MoveCount > 0, Wait));
            var rules = Context.Data.Rules.Skills;
            int seconds = rules.VoyageExperienceSeconds;
            int stormMove = 0;
            OnServer(() =>
            {
                var ship = session.ActiveShip;
                var other = new OwnedShip();
                session.Character.Fleet!.Add(other);
                const string voyage = "SKILL_NAVIGATE";
                int Exp() => session.Character.SkillExperience.GetValueOrDefault(voyage);
                void Tick(int count)
                {
                    for (int i = 1; i <= count; i++) session.TickSecond(i);
                }

                // No XP between running out and the next daily food check. Also resets any
                // elapsed fraction of a period before the test takes the world lock.
                session.Bags[ViewId.ShipArticle].Clear();
                Tick(seconds);
                Assert.Equal(0, Exp());
                Assert.Equal(0, ship.ExpMove);
                Assert.True(session.GiveItem(ClientSession.ProvisionItem, 30));
                Assert.Equal(0, session.Mover!.SpeedNow);
                Tick(seconds - 1);
                Assert.Equal(0, ship.ExpMove);
                Tick(1);
                // at anchor the captain trains Voyage, the ship's helm idles (owner 2026-12-23)
                Assert.Equal(0, ship.ExpMove);
                // a tenth of the wiki rate for the 2007 pace: one tick no longer raises Voyage (docs/ship-experience.md)
                Assert.Equal(1, session.SkillLevel(voyage));
                Assert.Equal(rules.VoyageExperience, Exp());
                int before = Exp();

                session.Bags[ViewId.ShipArticle].Clear();
                Assert.True(SeaWorld.Of(Context).CatchInStorm(session));
                Tick(seconds);
                Assert.Equal(before, Exp());
                session.Mover.MoveTo(session.Mover.DestinationX + 500, session.Mover.DestinationZ);
                Tick(seconds);
                // what a storm teaches is paid when the ship is out of it: it depends on the Sea Mermaid (owner 2026-12-29)
                Assert.Equal(before, Exp());
                Assert.True(session.EndStorm());
                int factor = session.StormRule.VoyageExperienceFactor;
                Assert.Equal(before + factor * rules.VoyageExperience, Exp());
                Assert.Equal(factor * rules.ManeuverExperience, ship.ExpMove);
                stormMove = factor * rules.ManeuverExperience;
                Assert.Equal(0, other.ExpMove);
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => Heard(scripts, $"+{rules.VoyageExperience} xp")
                && Heard(scripts, $"+{stormMove} xp"), Wait));
            Assert.False(Heard(scripts, "Maneuverability EXP"));
            Assert.False(Heard(scripts, "Voyage EXP"));
        }
    }

    [ClientInstallFact]
    public async Task A_level_of_Military_Equipment_mends_hull_and_sails_but_no_armour_and_no_wreck()
    {
        (GameClient client, List<string> log) = await JoinAsync("itmend", ProtocolVersion.V070);
        using (client)
        {
            const string mended = "hull and sails are whole again";
            var session = Session(client);
            SkillRules rules = Context.Data.Rules.Skills;
            void Damage(int hull, int sail) { session.SetShipHull(hull); session.SetShipSail(sail); }
            void Level(ShipAttribute attribute, int level) => session.GainShipExperience(attribute, rules.ExperienceToNext(level));
            OnServer(() =>
            {
                session.Character.ShipArmour = new ItemStack { Name = "IDName00004052", Photo = Context.Data.PhotoOf("IDName00004052"), Amount = 1, Wear = 40 };
                Damage(100, 90);
                // the other attributes mend nothing
                Level(ShipAttribute.Load, 1);
                Level(ShipAttribute.Move, 1);
                Assert.Equal((2, 2), (session.ActiveShip.LevelLoad, session.ActiveShip.LevelMove));
                Assert.Equal((100, 90), (session.ShipHull, session.ShipSail));
                // experience without a level mends nothing
                session.GainShipExperience(ShipAttribute.Fight, 1);
                Assert.Equal((100, 90), (session.ShipHull, session.ShipSail));
                return 0;
            });
            Assert.False(Heard(log, mended));
            OnServer(() =>
            {
                Level(ShipAttribute.Fight, 1);
                Assert.Equal(2, session.ActiveShip.LevelFight);
                Assert.Equal((session.ShipHullMax, session.FleetSailMax), (session.ShipHull, session.ShipSail));
                Assert.Equal(40, session.Character.ShipArmour!.Wear);
                // once: the next damage stays until the next level
                Damage(100, 90);
                session.GainShipExperience(ShipAttribute.Fight, 1);
                Assert.Equal((100, 90), (session.ShipHull, session.ShipSail));
                // a wreck is the shipyard's work
                Damage(1, 90);
                Level(ShipAttribute.Fight, 2);
                Assert.Equal(3, session.ActiveShip.LevelFight);
                Assert.Equal((1, 90), (session.ShipHull, session.ShipSail));
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => Heard(log, mended), Wait));
        }
    }

    [ClientInstallFact]
    public async Task Ship_experience_carries_over_updates_the_fleet_view_and_stops_at_the_tier_cap()
    {
        (GameClient client, _) = await JoinAsync("itshipxp", ProtocolVersion.V070);
        using (client)
        {
            var scripts = new List<string>();
            client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
            var session = Session(client);
            OnServer(() =>
            {
                var ship = session.ActiveShip;
                session.GainSkillExperience("SKILL_SPEECHCRAFT", 600);
                session.GainSkillExperience("SKILL_SEABATTLE", 660);
                session.GainShipExperience(ShipAttribute.Move, 405);
                session.GainShipExperience(ShipAttribute.Move, 5);
                session.TickSecond(1);
                Assert.Equal((2, 80), (ship.LevelLoad, ship.ExpLoad));
                Assert.Equal((2, 128), (ship.LevelFight, ship.ExpFight)); // 80 % of 660
                Assert.Equal((2, 10), (ship.LevelMove, ship.ExpMove));
                return 0;
            });
            int Value(string key) => client.World.Views.TryGetValue(ViewId.Ship, out var view)
                && view.Items.TryGetValue(1, out var item) && item.TryGetValue(key, out var value) ? Convert.ToInt32(value) : -1;
            Assert.True(await client.PumpUntilAsync(() => Value("ExpMove") == 10 && Heard(scripts, "+5 xp"), Wait));
            Assert.Equal(80, Value("ExpLoad"));
            Assert.Equal(128, Value("ExpFight"));
            Assert.Equal(2, Value("LevelMove"));
            Assert.Equal(Context.Data.Rules.Skills.ExperienceToNext(2), Value("ExpMaxLoad"));
            Assert.True(Heard(scripts, "+480 xp"));
            Assert.True(Heard(scripts, "+528 xp"));
            Assert.True(Heard(scripts, "uplevel3"));
            OnServer(() =>
            {
                session.GainShipExperience(ShipAttribute.Load, int.MaxValue);
                session.GainShipExperience(ShipAttribute.Load, 42);
                session.TickSecond(2);
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => Value("LevelLoad") == session.ShipAttributeCap, Wait));
            Assert.Equal(0, Value("ExpLoad"));
            Assert.Equal(0, Value("ExpMaxLoad"));
            Assert.False(Heard(scripts, $"+{int.MaxValue} xp"));
            Assert.False(Heard(scripts, "+42 xp"));
        }
    }

    [ClientInstallFact]
    public async Task A_storm_catches_the_ship_batters_hull_and_sail_and_blows_over()
    {
        (GameClient client, List<string> log) = await JoinAsync("stormaudit");
        using (client)
        {
            ClientSession session = Session(client);
            client.Say("/ship 1000001");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1000001 && client.World.Self.MoveCount > 0, Wait), "not on the world map");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            (int hull0, int sail0) = OnServer(() => (session.ShipHull, session.ShipSail));

            client.Say("/storm now");
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "caught in a storm"), Wait), "not caught");
            Assert.True(OnServer(() => session.InStorm));
            Assert.Equal(session.StormRule.Scene, client.World.SceneId);
            int wait = OnServer(() => session.StormRule.LoadGraceSeconds + session.StormRule.TickSeconds);
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.ShipHull < hull0 || session.ShipSail < sail0), TimeSpan.FromSeconds(wait + 4)),
                "the storm did no damage");

            client.Say("/storm off");
            Assert.True(await client.PumpUntilAsync(() => !OnServer(() => session.InStorm), Wait), "the storm did not end");
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "storm off"), Wait), "no end message");
        }
    }

    [ClientInstallFact]
    public async Task An_identifier_offers_and_pays_the_authentication_of_discovery_records()
    {
        (GameClient client, List<string> log) = await JoinAsync("authaudit");
        using (client)
        {
            ClientSession session = Session(client);
            client.Say("/go 1024001");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in Athens");
            // Pascal, the findings authenticator of Athens (generated npcs.json 29108, at 90.2, -48.9); since rc10 the Adventurer
            // Alliance Master no longer authenticates (ClientSession.IsIdentifier)
            client.Say("/tp 89 -48");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            var finding = OnServer(() => DiscoveryBook.For(session.Context.Settings).ById[5000001]);
            Assert.True(OnServer(() =>
            {
                session.Character.AuthenticatedDiscoveries = [];
                session.Character.Discoveries.Add(finding.Id);
                return session.GiveItem(finding.Item, 1);
            }));
            int money0 = OnServer(() => session.Money);

            client.Interact(29108);
            Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == ClientSession.AuthenticateDiscoveriesOption) == true, Wait),
                "the identifier does not offer the authentication");
            client.ChooseOption(29108, ClientSession.AuthenticateDiscoveriesOption);
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "1 discovery record(s) authenticated"), Wait), "no authentication message with the record count");
            Assert.Equal(money0 + 1155, OnServer(() => session.Money));
        }
    }

    [ClientInstallFact]
    public async Task Leaving_the_world_map_in_a_storm_brings_the_coast_its_own_weather()
    {
        (GameClient client, _) = await JoinAsync("stormcoast");
        using (client)
        {
            ClientSession session = Session(client);
            client.Say("/ship 1000001");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1000001 && client.World.Self.MoveCount > 0, Wait), "not on the world map");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            client.Say("/storm now");
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.InStorm) && client.World.SceneText("WeatherType") == "5", Wait), "no storm sky");
            int fair = OnServer(() => session.Context.Settings.World.Weather);

            // Sicily Beach (1508002), where the 2026-12-12 storm run came out washed white
            client.Say("/go 1508002");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1508002, Wait), "did not reach Sicily Beach");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(1500));
            Assert.Equal(fair.ToString(System.Globalization.CultureInfo.InvariantCulture), client.World.SceneText("WeatherType"));
            Assert.False(OnServer(() => session.InStorm));
        }
    }
}
