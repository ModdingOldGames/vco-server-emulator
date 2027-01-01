using System.Reflection;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Storms on the world map and the storm scene (docs/audit-discoveries-sea.md 5a): seen by everybody, warned of, entered with the
/// party, survived at anchor, left for the same place on the chart, also after a logout; no experience farm; sailed round by bots.
/// </summary>
[Collection("server")]
public sealed class StormSceneTests
{
    private const int Atlantic = 1000001;
    // open water west of Morocco, outside the quiet regions
    private const float SeaX = 520f, SeaZ = -40f;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public StormSceneTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private SeaWorld Sea => SeaWorld.Of(Context);

    private T OnServer<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private async Task<(GameClient Client, ClientSession Session, List<string> Log)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() => (session = OnServer(() => Context.World.Sessions.FirstOrDefault(s => s.Name == Name(account) && s.InWorld))) != null, Wait));
        return (client, session!, log);
    }

    private static bool Heard(List<string> log, string text)
    {
        lock (log) return log.Any(line => line.Contains(text, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>On the world map, with no storm but those a test raises.</summary>
    private async Task ToSeaAsync(GameClient client, ClientSession session, float x = SeaX, float z = SeaZ)
    {
        client.Say("/ship " + Atlantic);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Atlantic && client.World.Self.MoveCount > 0, Wait), "not on the world map");
        OnServer(() =>
        {
            foreach (ChartStorm storm in Sea.StormsOnMap(Atlantic)) Sea.RemoveStorm(storm);
            session.TeleportTo(x, z);
            return 0;
        });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
    }

    [ClientInstallFact]
    public async Task A_ship_that_sails_into_a_storm_is_warned_then_taken_into_the_storm_scene_and_back_to_her_place()
    {
        (GameClient client, ClientSession session, List<string> log) = await JoinAsync("stormsail");
        using (client)
        {
            await ToSeaAsync(client, session);
            ChartStorm storm = OnServer(() => Sea.RaiseStorm(Atlantic, SeaX + 12f, SeaZ, SeaX + 12f, SeaZ + 100f, SeaWorld.Now)!);
            Assert.True(await client.PumpUntilAsync(() => client.World.Entities.TryGetValue(storm.Id, out var cloud) && cloud.Model == Sea.StormRules.CloudModel, Wait), "no cloud on the chart");
            client.MoveTo(SeaX + 40f, SeaZ);
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "Dark clouds and lightning gather to the east"), Wait), "no warning");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Sea.StormHost, TimeSpan.FromSeconds(20)), "not taken into the storm");
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "Drop anchor") && client.World.SceneText("WeatherType") == "5", Wait), "no advice or no storm sky");
            Assert.False(OnServer(() => session.PkOpenHere));

            // too early for the Leave button, then out by it
            client.Command("LeaveGroup");
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "The storm holds your ship"), Wait), "the Leave button did not wait");
            Assert.True(OnServer(() => session.InStorm));
            float[] back = OnServer(() => session.Character.SeaBattleReturn!.ToArray());
            Assert.True(OnServer(() => Sea.LeaveStorm(session, "out")));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Atlantic, Wait), "not back on the chart");
            (float x, float z) = OnServer(() => session.Mover!.Now());
            Assert.InRange(MathF.Abs(x - back[1]) + MathF.Abs(z - back[2]), 0f, 3f);

            // the same storm does not take her again at once
            client.MoveTo(SeaX + 14f, SeaZ);
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
            Assert.Equal(Atlantic, client.World.SceneId);
        }
    }

    [ClientInstallFact]
    public async Task At_anchor_a_storm_never_sinks_a_starter_ship_and_under_sail_it_can()
    {
        (GameClient client, ClientSession session, List<string> log) = await JoinAsync("stormanchor");
        using (client)
        {
            await ToSeaAsync(client, session);
            Assert.True(OnServer(() => Sea.CatchInStorm(session)));
            OnServer(() =>
            {
                StormRules rules = session.StormRule;
                session.SetShipHull(session.ShipHullMax);
                // sound ship, whole stay under sail: battered, afloat
                for (int i = 0; i < rules.EscapeSailSeconds / rules.TickSeconds; i++) session.BatterInStorm(anchored: false);
                Assert.False(session.SeaSunk);
                Assert.InRange(session.ShipHull, 1, session.ShipHullMax * 6 / 10);
                int wounded = session.Character.SailorsWounded;
                for (int i = 0; i < 500; i++) session.BatterInStorm(anchored: true);
                Assert.False(session.SeaSunk);
                Assert.Equal(1, session.ShipHull);
                Assert.Equal(wounded, session.Character.SailorsWounded);
                session.BatterInStorm(anchored: false);
                Assert.True(session.SeaSunk);
                return 0;
            });
            // sunk in the storm: brought home like after a battle, no way back into the storm is left
            client.Command("GoHome Dead");
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "brought back to the last port"), Wait), "no respawn");
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => !session.InStorm && session.Character.SeaBattleReturn == null), Wait));
        }
    }

    [ClientInstallFact]
    public async Task A_logout_in_the_storm_costs_nothing_more_and_the_captain_wakes_in_his_last_port()
    {
        (GameClient client, ClientSession session, _) = await JoinAsync("stormrelog");
        int hull, port;
        using (client)
        {
            await ToSeaAsync(client, session);
            Assert.True(OnServer(() => Sea.CatchInStorm(session)));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Sea.StormHost, Wait));
            OnServer(() => { session.BatterInStorm(anchored: false); return 0; });
            (hull, port) = OnServer(() => (session.ShipHull, session.Character.LastPort));
        }
        await Task.Delay(1500);
        (GameClient again, ClientSession returned, _) = await JoinAsync("stormrelog");
        using (again)
        {
            // the rule of every sea scene (ClientSession.Position): a logout at sea ends in the last port
            Assert.Equal(port / 1000, again.World.SceneId / 1000);
            Assert.Equal(hull, OnServer(() => returned.ShipHull));
            Assert.False(OnServer(() => returned.InStorm));
        }
    }

    [ClientInstallFact]
    public async Task A_party_goes_in_together_and_each_ship_comes_back_to_her_own_place()
    {
        (GameClient a, ClientSession first, _) = await JoinAsync("stormpartya");
        (GameClient b, ClientSession second, _) = await JoinAsync("stormpartyb");
        (GameClient c, ClientSession far, _) = await JoinAsync("stormpartyc");
        using (a) using (b) using (c)
        {
            await ToSeaAsync(a, first);
            await ToSeaAsync(b, second, SeaX + 10f, SeaZ);
            await ToSeaAsync(c, far, SeaX - 90f, SeaZ);
            OnServer(() =>
            {
                var team = new Team(8830, first);
                foreach (ClientSession mate in new[] { second, far }) if (!team.Members.Contains(mate)) team.Members.Add(mate);
                foreach (ClientSession session in new[] { first, second, far }) SetTeam(session, team);
                return Sea.CatchInStorm(first);
            });
            Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == Sea.StormHost, Wait), "the mate near by stayed behind");
            Assert.Equal(OnServer(() => first.Copy), OnServer(() => second.Copy));
            Assert.False(OnServer(() => far.InStorm));
            // one of them drops off the line: the other's storm goes on
            b.Dispose();
            await a.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1.5));
            Assert.True(OnServer(() => first.InStorm));
            OnServer(() => { SetTeam(first, null); SetTeam(far, null); return Sea.LeaveStorm(first, "out"); });
            Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == Atlantic, Wait));
        }
    }

    [ClientInstallFact]
    public async Task Pirates_met_at_the_same_moment_are_settled_first()
    {
        (GameClient client, ClientSession session, _) = await JoinAsync("stormpirates");
        using (client)
        {
            await ToSeaAsync(client, session);
            Assert.True(OnServer(() => Sea.BeginEncounter(session) != null && Sea.PendingFor(session) != null), "no pirates");
            Assert.False(OnServer(() => Sea.CatchInStorm(session)));
            Assert.Equal(Atlantic, OnServer(() => session.Scene));
        }
    }

    /// <summary>The Sea Mermaid keeps the storm off, and with it what it pays for its danger (owner 2026-12-29). She counts for the whole
    /// storm: up before it and down at once, or put up only at its end, is all the same.</summary>
    [ClientInstallTheory]
    [InlineData("stormbare", false, false)]
    [InlineData("stormdown", true, false)]
    [InlineData("stormlate", false, true)]
    public async Task A_storm_behind_the_Sea_Mermaid_brings_no_extra_experience(string account, bool before, bool late)
    {
        (GameClient client, ClientSession session, List<string> log) = await JoinAsync(account);
        using (client)
        {
            await ToSeaAsync(client, session);
            client.Say("/give DJ006717 1");
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.Items.Values.Any(i => i.Name == "DJ006717")), Wait), "no mermaid");
            int slot = OnServer(() => session.Items.First(i => i.Value.Name == "DJ006717").Key);
            async Task Click()
            {
                bool up = OnServer(() => session.MermaidGuards);
                if (up) client.UseItem(VoyageCentury.Core.Protocol.Packets.SeaPackets.ShipEquipmentView, OnServer(() => session.CellOf(ClientSession.MermaidSlot)));
                else client.UseItem(ViewId.BagItems, slot);
                Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.MermaidGuards) != up, Wait), "a click does nothing");
            }
            if (before) await Click();
            Assert.True(OnServer(() => Sea.CatchInStorm(session)));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Sea.StormHost && client.World.Self.MoveCount > 0, Wait), "not in the storm");
            if (before) await Click();
            (float x, float z) = OnServer(() => session.Mover!.Now());
            client.MoveTo(x + 300f, z);
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.Mover!.SpeedNow > 0f), Wait), "she does not sail");
            MethodInfo lesson = typeof(ClientSession).GetMethod("GainVoyageExperience", BindingFlags.Instance | BindingFlags.NonPublic)!;
            OnServer(() => { for (int i = 0; i < 3 * Context.Data.Rules.Skills.VoyageExperienceSeconds; i++) lesson.Invoke(session, null); return 0; });
            if (late) { await Click(); await Click(); }
            Assert.True(OnServer(() => Sea.LeaveStorm(session, "out")));
            await client.PumpUntilAsync(() => client.World.SceneId == Atlantic, Wait);
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
            bool bare = !before && !late;
            Assert.Equal(bare, Heard(log, "The storm taught your crew something"));
            Assert.Equal(bare ? 1 : 0, OnServer(() => session.Character.Deeds?.GetValueOrDefault("storm") ?? 0));
            Assert.Equal(!bare, Heard(log, "keeps this storm off your ship"));
        }
    }

    [ClientInstallFact]
    public async Task Extra_voyage_experience_runs_out_and_says_so()
    {
        (GameClient client, ClientSession session, List<string> log) = await JoinAsync("stormlesson");
        using (client)
        {
            await ToSeaAsync(client, session);
            OnServer(() =>
            {
                StormRules rules = session.StormRule;
                Assert.Equal(0, Sea.StormLessonWait(session, SeaWorld.Now));
                Sea.SpendStormLesson(session, rules.ExperienceSeconds, SeaWorld.Now);
                Assert.InRange(Sea.StormLessonWait(session, SeaWorld.Now), rules.ExperienceWindowSeconds - 5, rules.ExperienceWindowSeconds);
                Assert.Equal(0, Sea.StormLessonWait(session, SeaWorld.Now + rules.ExperienceWindowSeconds * 1000L + 1));
                // no more an hour than the storms before: one in 35 minutes on average, two minutes each
                Assert.True(3600f / rules.ExperienceWindowSeconds * rules.ExperienceSeconds <= 3600f / (35 * 60) * 120);
                return Sea.CatchInStorm(session);
            });
            Assert.True(await client.PumpUntilAsync(() => Heard(log, "No more extra voyage experience from storms for 40 minutes"), Wait), "not told");
        }
    }

    [ClientInstallFact]
    public void Storms_keep_off_ports_and_the_first_voyages_and_are_met_about_once_an_hour()
    {
        OnServer(() =>
        {
            foreach (int map in new[] { Atlantic, 1000003 })
            {
                foreach (ChartStorm old in Sea.StormsOnMap(map)) Sea.RemoveStorm(old);
                List<(float X, float Z, float Radius)> closed = Sea.StormFreeWaters(map);
                List<(float AX, float AZ, float BX, float BZ)> lanes = Sea.SeaLanes(map);
                float reach = Sea.StormRules.Radius, sailed = 0f;
                int met = 0, seen = 0;
                for (int round = 0; round < 600; round++)
                {
                    Sea.EnsureStorms(map, SeaWorld.Now);
                    List<ChartStorm> storms = Sea.StormsOnMap(map).ToList();
                    Assert.Equal(Sea.StormRules.PerMap, storms.Count);
                    foreach (ChartStorm storm in storms)
                    {
                        (float x, float z) = storm.At;
                        foreach ((float cx, float cz, float radius) in closed)
                        {
                            Assert.True(Dist(x, z, cx, cz) >= radius - 0.1f, $"storm at ({x:0}, {z:0}) in closed water ({cx:0}, {cz:0})");
                            Assert.True(Dist(storm.Mover.DestinationX, storm.Mover.DestinationZ, cx, cz) >= radius - 0.1f);
                        }
                        // middle of its life, against every lane sailed blindly in a straight line
                        float mx = (x + storm.Mover.DestinationX) / 2, mz = (z + storm.Mover.DestinationZ) / 2;
                        met += lanes.Count(lane => ToLane(mx, mz, lane) <= reach);
                        seen += lanes.Count(lane => ToLane(mx, mz, lane) <= 40f);
                    }
                    sailed += lanes.Sum(lane => Dist(lane.AX, lane.AZ, lane.BX, lane.BZ));
                    foreach (ChartStorm storm in storms) Sea.RemoveStorm(storm);
                }
                float hours = sailed / 1.59f / 3600f;
                _output.WriteLine($"map {map}: {met / hours:0.00} storms met and {seen / hours:0.0} passed within 40 units per hour of blind sailing");
                Assert.InRange(met / hours, 0.35f, 1.6f);
            }
            // the first voyages
            Assert.Contains(Sea.StormFreeWaters(Atlantic), area => Dist(area.X, area.Z, -228, -279) < 5 && area.Radius >= 100);
            return 0;
        });
    }

    [ClientInstallFact]
    public async Task A_navigator_sails_round_a_storm()
    {
        (GameClient client, ClientSession session, _) = await JoinAsync("stormpilot");
        using (client)
        {
            await ToSeaAsync(client, session);
            ChartStorm storm = OnServer(() => Sea.RaiseStorm(Atlantic, SeaX + 20f, SeaZ, SeaX + 20f, SeaZ + 100f, SeaWorld.Now)!);
            Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(storm.Id), Wait));
            WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
                OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));
            var see = new BotPerception(client, atlas, () => GameClient.Now);
            Assert.DoesNotContain(see.SeaNpcs, ship => ship.Id == storm.Id);
            var nav = new Navigator(client, see, TestEnvironment.ClientPath, line => _output.WriteLine(line));
            nav.GoTo(SeaX + 45f, SeaZ, 2f);
            float nearest = float.MaxValue;
            NavStatus status = NavStatus.Moving;
            Assert.True(await client.PumpUntilAsync(() =>
            {
                status = nav.Update();
                if (client.World.SceneId != Atlantic) return true;
                nearest = Math.Min(nearest, OnServer(() => Dist(session.Mover!.Now().X, session.Mover.Now().Z, storm.At.X, storm.At.Z)));
                return status is NavStatus.Arrived or NavStatus.Failed;
            }, TimeSpan.FromSeconds(60)), "never arrived");
            _output.WriteLine($"nearest {nearest:0.0}");
            Assert.Equal(Atlantic, client.World.SceneId);
            Assert.Equal(NavStatus.Arrived, status);
            Assert.InRange(nearest, 6f, 25f);
        }
    }

    /// <summary>To a port mark the server steers the ship, not the navigator's own waypoints (seen in the game 2026-12-25: Auto
    /// Navigate sailed straight into a storm).</summary>
    [ClientInstallFact]
    public async Task Auto_navigate_to_a_port_sails_round_a_storm_ahead()
    {
        (GameClient client, ClientSession session, _) = await JoinAsync("stormvoyage");
        using (client)
        {
            await ToSeaAsync(client, session);
            WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
                OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));
            var see = new BotPerception(client, atlas, () => GameClient.Now);
            using var pilot = new VoyagePilot(client, see, new Navigator(client, see, TestEnvironment.ClientPath, line => _output.WriteLine(line)), line => _output.WriteLine(line));
            Assert.True(pilot.Start(PortDirectory.Build(atlas).Single(port => port.Name == "Dakar")), pilot.Reason);
            Assert.True(await client.PumpUntilAsync(() => { pilot.Update(); return OnServer(() => session.Mover!.SpeedNow > 0f); }, Wait), "never set sail");
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
            ChartStorm storm = OnServer(() =>
            {
                foreach (ChartStorm other in Sea.StormsOnMap(Atlantic)) Sea.RemoveStorm(other);
                (float x, float z) = session.Mover!.Now();
                float dx = session.Mover.DestinationX - x, dz = session.Mover.DestinationZ - z, length = MathF.Sqrt(dx * dx + dz * dz);
                (x, z) = (x + dx / length * 20f, z + dz / length * 20f);
                return Sea.RaiseStorm(Atlantic, x, z, x + dz / length * 100f, z - dx / length * 100f, SeaWorld.Now)!;
            });
            float nearest = float.MaxValue;
            bool past = await client.PumpUntilAsync(() =>
            {
                pilot.Update();
                if (client.World.SceneId != Atlantic) return true;
                float distance = OnServer(() => Dist(session.Mover!.Now().X, session.Mover.Now().Z, storm.At.X, storm.At.Z));
                nearest = Math.Min(nearest, distance);
                return nearest < 16f && distance > nearest + 10f;
            }, TimeSpan.FromSeconds(120));
            _output.WriteLine($"nearest {nearest:0.0}, {pilot.State} {pilot.Reason}");
            Assert.Equal(Atlantic, client.World.SceneId);
            Assert.True(past, "never got past the storm");
            Assert.Equal(VoyageState.Sailing, pilot.State);
            Assert.True(nearest > 5.5f, $"passed at {nearest:0.0}");
        }
    }

    private static void SetTeam(ClientSession session, Team? team) => typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!.SetValue(session, team);

    private static float Dist(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private static float ToLane(float x, float z, (float AX, float AZ, float BX, float BZ) lane)
    {
        float dx = lane.BX - lane.AX, dz = lane.BZ - lane.AZ;
        float t = Math.Clamp(((x - lane.AX) * dx + (z - lane.AZ) * dz) / MathF.Max(1f, dx * dx + dz * dz), 0f, 1f);
        return Dist(x, z, lane.AX + dx * t, lane.AZ + dz * t);
    }
}
