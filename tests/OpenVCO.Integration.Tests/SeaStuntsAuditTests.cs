using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The sea stunts audit (docs/research/sea-stunts-audit.md, 2026-12-17): the active sea route stunts that spent their SP and
/// did nothing (Long Shot, Fusillade, Cannon Attack Technique, Maneuverability, Powerful Cast, Protective Netting, Iron Wall,
/// Emergency Solution, Reserving Cannon Hit), Commander's resistance, the route tree fixes, Combat repairing's sails,
/// Pursuit's automatic chase and the boarding window an NPC's grappling hooks open for Urgent Repair.
/// </summary>
[Collection("server")]
public sealed class SeaStuntsAuditTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SeaStuntsAuditTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private SeaWorld Sea => SeaWorld.Of(Context);

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private void OnServer(Action action)
    {
        lock (World.Sync) action();
    }

    private async Task<(GameClient Client, ClientSession Session, List<string> Log)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (World.Sync) session = World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, Wait), "no session");
        return (client, session!, log);
    }

    private static bool Heard(List<string> log, string fragment)
    {
        lock (log) return log.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    private static void Learn(ClientSession s, string key, int level)
    {
        s.Character.UniqueSkills.RemoveAll(e => e.Key == key);
        s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
    }

    private static void Use(ClientSession s, string key)
    {
        s.ApplyBuff("BF0927", 600);
        s.RefreshStats();
        s.SetSp(s.MaxSp);
        s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == key));
    }

    private SeaNpcState SpawnPirate(ClientSession session, int id, float distance)
    {
        (float x, float z) = session.Mover!.Now();
        NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, session.Scene, atSea: true);
        (float px, float pz) = (x + distance, z);
        for (int k = 0; k < 32; k++)
        {
            double a = Math.PI * 2 * k / 32;
            float cx = x + (float)Math.Sin(a) * distance, cz = z + (float)Math.Cos(a) * distance;
            if (grid == null || grid.IsWalkable(cx, cz))
            {
                (px, pz) = (cx, cz);
                break;
            }
        }
        SeaNpcDefinition definition = SeaContent.Pirate(Sea.Combat, id, session.Scene, "Test", 1, "Smuggling", px, pz);
        definition.RespawnSeconds = 0;
        definition.Transient = true;
        definition.Ai = "Station";
        definition.Hull = 5000;
        definition.Sailors = 200;
        SeaNpcState ship = Sea.Spawn(definition);
        ship.Hull = definition.Hull;
        ship.Sailors = definition.Sailors;
        return ship;
    }

    [Client070InstallFact]
    public void Route_tree_fixes_buffs_durations_level_lines_and_requirements()
    {
        Assert.Equal("BF2003", WorkStuntCatalog.Find("WORK_USKILL_SS")!.Buff);
        Assert.Equal(15, WorkStuntCatalog.Find("WORK_USKILL_TB")!.DurationSeconds);
        Assert.Equal(20, WorkStuntCatalog.Find("WORK_USKILL_WGSJ")!.ValueAt(2));
        Assert.Contains(("WORK_USKILL_SSQH", 5), WorkStuntCatalog.Node(5, "WORK_USKILL_QMQH")!.Requires);
        Assert.Contains(WorkStuntCatalog.Node(1, "WORK_USKILL_MZJ")!.Requires, r => r.Key == "WORK_USKILL_QHJB");
        Assert.DoesNotContain(WorkStuntCatalog.Node(5, "WORK_USKILL_CTQH")!.Requires, r => r.Key == "WORK_USKILL_CTQH");
        foreach (string key in new[] { "WORK_USKILL_PS", "WORK_USKILL_SJJQ", "WORK_USKILL_JD", "WORK_USKILL_QLTZ", "WORK_USKILL_FHW", "WORK_USKILL_TB" })
            Assert.False(string.IsNullOrEmpty(WorkStuntCatalog.Find(key)!.Buff), key + " has no buff icon");
    }

    [Client070InstallFact]
    public async Task Active_sea_route_stunts_give_their_tree_numbers()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("seaauditbuffs");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        OnServer(() =>
        {
            CannonDefinition? cannon = Sea.Data.Cannons.FirstOrDefault();
            float range = cannon != null ? s.CannonRange(cannon) : 0;
            Learn(s, "WORK_USKILL_PS", 1);
            Use(s, "WORK_USKILL_PS");
            Assert.Equal(25, s.BuffEffect(ClientSession.CannonRangeStat));
            if (cannon != null) Assert.Equal(range + 25f, s.CannonRange(cannon));

            Learn(s, "WORK_USKILL_SS", 1);
            Use(s, "WORK_USKILL_SS");
            Assert.True(s.HasBuff("BF2003"));
            Assert.False(s.HasBuff("BF0030"), "Fusillade cast the article buff");
            Assert.Equal(-10, s.BuffEffect("CannonReloadPercent"));

            Learn(s, "WORK_USKILL_SJJQ", 3);
            Use(s, "WORK_USKILL_SJJQ");
            Assert.Equal(60, s.BuffEffect(ClientSession.AccidentStat));
            AmmunitionDefinition canister = Sea.Data.FindAmmunition("IDName00000335")!;
            Assert.Equal(Math.Min(100, canister.AccidentPercent + 60), s.AccidentChance(canister));

            int dodge = s.BuffEffect("ShipDodgePercent");
            Learn(s, "WORK_USKILL_JD", 1);
            Use(s, "WORK_USKILL_JD");
            Assert.Equal(dodge + 10, s.BuffEffect("ShipDodgePercent"));

            Learn(s, "WORK_USKILL_TB", 3);
            int ram = s.RamTaken(1000), mine = s.MineTaken(1000);
            Use(s, "WORK_USKILL_TB");
            Assert.Equal(dodge + 10 + 45, s.BuffEffect("ShipDodgePercent"));
            Assert.Equal(0, s.BuffEffect("DamagePercent"));
            Assert.InRange(s.BuffSecondsLeft("BF2007"), 1, 15);
            Assert.Equal(ram - 450, s.RamTaken(1000));
            Assert.Equal(mine - 450, s.MineTaken(1000));

            Learn(s, "WORK_USKILL_QLTZ", 2);
            Learn(s, "WORK_USKILL_FHW", 3);
            Assert.Equal(40, s.GrappleSuccessPercent(60));
            Use(s, "WORK_USKILL_QLTZ");
            Use(s, "WORK_USKILL_FHW");
            Assert.Equal(20, s.GrappleReachPercent);
            Assert.Equal(60, s.GrappleSuccessPercent(60));
            Assert.Equal(60, s.GrappleResist);
            Assert.Equal(0, s.BuffEffect("ATPercent"));
        });
        _output.WriteLine(string.Join(" | ", log.TakeLast(12)));
    }

    [Client070InstallFact]
    public async Task Emergency_solution_clears_the_accidents_and_reserving_cannon_hit_doubles_one_broadside()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("seaauditclear");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        OnServer(() =>
        {
            Assert.True(s.ApplyBuff(SeaAccident.Ignite, 30, "test"));
            Assert.True(s.ApplyBuff(SeaAccident.Leak, 30, "test"));
            Learn(s, "WORK_USKILL_YJCL", 3);
            Use(s, "WORK_USKILL_YJCL");
            Assert.True(s.HasBuff(SeaAccident.Ignite), "cleared at once (0.70: after 3 s at level 3)");
        });
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => !s.HasBuff(SeaAccident.Ignite) && !s.HasBuff(SeaAccident.Leak)), TimeSpan.FromSeconds(6)),
            "Emergency Solution left the accidents");
        // the notice is a packet of its own: it can reach the client a pump after the buffs are gone on the server (rc8 flake)
        Assert.True(await client.PumpUntilAsync(() => Heard(log, "accident(s) on your ship dealt with"), TimeSpan.FromSeconds(2)));
        OnServer(() =>
        {
            Assert.Equal(100, s.ReservedVolleyPercent);
            Learn(s, "WORK_USKILL_XLPJ", 2);
            Use(s, "WORK_USKILL_XLPJ");
            Assert.Equal(300, s.ReservedVolleyPercent);
            Assert.Equal(300, s.SpendReservedVolley());
            Assert.Equal(100, s.SpendReservedVolley());
        });
    }

    [Client070InstallFact]
    public async Task Commander_combat_repairing_and_pursuit_follow_the_0_70_texts()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("seauditchase");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        SeaNpcState pirate = OnServer(() => SpawnPirate(s, 957_301, 90f));
        try
        {
            OnServer(() =>
            {
                Learn(s, "WORK_USKILL_ZHG", 3);
                Use(s, "WORK_USKILL_ZHG");
                Assert.Equal(60, s.BuffEffect("SeaDebuffResistPercent") - (int)s.RouteValue("WORK_USKILL_SGZS"));

                s.GrantSkill("SKILL_SHIPBUILDING", 60);
                Learn(s, "US_SHIPBUILDING3", 10);
                s.SetShipHull(s.ShipHullMax / 2);
                s.SetShipSail(s.FleetSailMax / 2);
                Use(s, "US_SHIPBUILDING3");
            });
            int halfSail = OnServer(() => s.FleetSailMax / 2);
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => s.ShipSail) > halfSail, TimeSpan.FromSeconds(5)), "Combat repairing left the sails");

            (float before, float aimed) = OnServer(() =>
            {
                s.GrantSkill("SKILL_NAVIGATE", 10);
                Learn(s, "US_CHASE", 1);
                s.SeaTarget = pirate.Definition.Id;
                (float x, float z) = s.Mover!.Now();
                float d = MathF.Sqrt((x - pirate.X) * (x - pirate.X) + (z - pirate.Z) * (z - pirate.Z));
                Use(s, "US_CHASE");
                Assert.Equal(ClientSession.SeaStancePursuit, s.SeaStance);
                Assert.NotNull(s.PursuitAim);
                (float ax, float az) = s.PursuitAim!.Value;
                return (d, MathF.Sqrt((ax - pirate.X) * (ax - pirate.X) + (az - pirate.Z) * (az - pirate.Z)));
            });
            _output.WriteLine($"pursuit from {before:F0} units, aim {aimed:F0} units off the target");
            Assert.True(aimed < ClientSession.PursuitCloseTo, "the chase did not steer for the target");
            Assert.True(await client.PumpUntilAsync(() => OnServer(() =>
            {
                (float x, float z) = s.Mover!.Now();
                return MathF.Sqrt((x - pirate.X) * (x - pirate.X) + (z - pirate.Z) * (z - pirate.Z)) < before - 5f;
            }), TimeSpan.FromSeconds(8)), "the ship did not close on the target");
        }
        finally
        {
            OnServer(() => Sea.Despawn(pirate.Definition.Id));
        }
    }

    [ClientInstallFact]
    public async Task An_npc_raiders_hooks_open_the_boarding_fight_for_urgent_repair()
    {
        (GameClient client, ClientSession session, List<string> log) = await JoinAsync("seauditboard");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        client.Say("/encounter raiding");
        Assert.True(await client.PumpUntilAsync(() => Heard(log, "Pirates!"), Wait), "no ambush");
        client.Command(SeaWorld.PirateAnswerCommand + " 0");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => Sea.EncounterShipsOf(session).Count()) == 1, Wait), "no pirate ship");
        SeaNpcState ship = OnServer(() => Sea.EncounterShipsOf(session).First());
        bool openAtHooks = false;
        bool hooked = await client.PumpUntilAsync(() =>
        {
            OnServer(() =>
            {
                if (session.Character.Sailors > 1) session.SetSailors(1, session.Character.SailorsWounded);
                if (session.ShipHull > session.ShipHullMax / 3) session.SetShipHull(session.ShipHullMax / 3);
            });
            if (!Heard(log, "throws grappling hooks")) return false;
            openAtHooks = OnServer(() => session.InBoardingFight);
            return true;
        }, TimeSpan.FromSeconds(90));
        OnServer(() =>
        {
            if (hooked)
            {
                session.GrantSkill("SKILL_SHIPBUILDING", 60);
                Learn(session, "US_SHIPBUILDING4", 1);
                int hull = session.ShipHull;
                Use(session, "US_SHIPBUILDING4");
            }
            Sea.Despawn(ship.Definition.Id);
        });
        Assert.True(hooked, "the raider never threw its hooks");
        Assert.True(openAtHooks, "the boarding fight did not start when the NPC's hooks flew");
        Assert.False(Heard(log, "can only be used in a boarding fight"), "Urgent Repair was refused against the NPC pirate");
    }
}
