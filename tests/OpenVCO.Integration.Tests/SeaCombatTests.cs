using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// NPC sea combat (docs/sea-combat.md): a hunter sails at a player's ship and fires, random encounters on the high seas
/// (seeded dice), the sea instances' fleets and bosses, and a boss's loot. Encounters are off on the shared test server
/// (ServerFixture) and switched on only inside the encounter test.
/// </summary>
[Collection("server")]
public sealed class SeaCombatTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public SeaCombatTests(ServerFixture fixture, ITestOutputHelper output)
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
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        // The 0.70 login can let the client see the world before the server lists the session (the flaky boss test read
        // World.Sessions unlocked while it changed): wait for the session under the world lock.
        Assert.True(await client.PumpUntilAsync(() => FindSession(client) != null, Wait), "no server session");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession? FindSession(GameClient client)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name == Name(client.Options.Account));
    }

    private ClientSession Session(GameClient client) => FindSession(client) ?? throw new InvalidOperationException("no session for " + client.Options.Account);

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    /// <summary>A water point at about the given distance from (x, z) in clear line of sight, or null.</summary>
    private static (float X, float Z)? WaterAt(NavGrid? grid, float x, float z, float distance)
    {
        for (int k = 0; k < 32; k++)
        {
            double angle = Math.PI * 2 * k / 32;
            float px = x + (float)Math.Sin(angle) * distance, pz = z + (float)Math.Cos(angle) * distance;
            if (grid == null || (grid.IsWalkable(px, pz) && grid.LineOfSight(x, z, px, pz))) return (px, pz);
        }
        return null;
    }

    [ClientInstallFact]
    public async Task Npc_pirate_sails_toward_a_player_ship_within_aggro_and_fires()
    {
        using GameClient client = await JoinAsync("seaaione");
        await ShipAsync(client, 1011003);
        ClientSession session = Session(client);
        SeaNpcState pirate = OnServer(() =>
        {
            (float x, float z) = session.Mover!.Now();
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, 1011003, atSea: true);
            (float px, float pz) = WaterAt(grid, x, z, 200f) ?? throw new InvalidOperationException("no open water around the ship");
            SeaNpcDefinition definition = SeaContent.Pirate(Sea.Combat, 958_001, 1011003, "Test", 1, "Raiding", px, pz);
            definition.Ai = "Hunter";
            definition.AggroRadius = 260f;
            definition.FleePercent = 0;
            definition.RespawnSeconds = 0;
            definition.Boards = false;
            return Sea.Spawn(definition);
        });
        try
        {
            float start = OnServer(() => Distance(pirate, session));
            _output.WriteLine($"pirate {pirate.Definition.Name} spawned {start:F0} units away");
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => pirate.VolleysFired > 0), TimeSpan.FromSeconds(40)),
                $"the pirate never fired (mode {pirate.Mode}, legs {pirate.Legs}, distance {OnServer(() => Distance(pirate, session)):F0})");
            float now = OnServer(() => Distance(pirate, session));
            _output.WriteLine($"fired after closing to {now:F0} units ({pirate.Legs} legs, mode {pirate.Mode})");
            Assert.True(pirate.Legs > 0, "the pirate never sailed");
            Assert.True(now < start - 10f, $"the pirate did not close in ({start:F0} -> {now:F0})");
            Assert.Same(session, pirate.Target);
            // The client saw it sail (a 0x27 with a destination) and heard it turn on him.
            Entity seen = client.World.Entities[pirate.Definition.Id];
            Assert.True(seen.MoveCount > 1, "the client never saw the pirate move");
            Assert.True(Heard(client, "turns toward you"), "no aggro notice");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(pirate.Definition.Id); return 0; });
        }
    }

    /// <summary>A straight leg of open water on a world map that keeps 120 units from every scene link.</summary>
    private (float FromX, float FromZ, float ToX, float ToZ) OpenOceanLeg(int scene, float length)
    {
        NavGrid grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, scene, atSea: true) ?? throw new InvalidOperationException("no sea mask");
        var links = SceneLinks.Load(Context.Settings).InScene(scene).Select(link => (link.X, link.Z)).ToList();
        bool clear(float x, float z) => grid.IsWalkable(x, z) && links.All(l => MathF.Sqrt((l.X - x) * (l.X - x) + (l.Z - z) * (l.Z - z)) > 120f);
        for (float z = -800f; z <= 800f; z += 40f)
            for (float x = -800f; x <= 800f; x += 40f)
            {
                if (!clear(x, z)) continue;
                for (int k = 0; k < 8; k++)
                {
                    double angle = Math.PI * 2 * k / 8;
                    float ex = x + (float)Math.Sin(angle) * length, ez = z + (float)Math.Cos(angle) * length;
                    if (!clear(ex, ez) || !grid.LineOfSight(x, z, ex, ez)) continue;
                    bool away = true;
                    for (int s = 1; s < 10 && away; s++) away = clear(x + (ex - x) * s / 10f, z + (ez - z) * s / 10f);
                    if (away) return (x, z, ex, ez);
                }
            }
        throw new InvalidOperationException("no open-ocean leg");
    }

    private static float Distance(SeaNpcState ship, ClientSession session)
    {
        (float x, float z) = ship.Position;
        (float sx, float sz) = session.Mover!.Now();
        return MathF.Sqrt((x - sx) * (x - sx) + (z - sz) * (z - sz));
    }

    [ClientInstallFact]
    public async Task Encounter_triggers_on_the_world_map_after_travel_and_moves_the_battle_offshore()
    {
        using GameClient client = await JoinAsync("seaenc");
        await ShipAsync(client, 1000001);
        ClientSession session = Session(client);
        EncounterRules rules = Sea.Combat.Encounters;
        OnServer(() =>
        {
            Context.Settings.SeaCombat.Encounters = true;
            Sea.Random = new Random(2007);
            Sea.Data.Rules.Wind.Enabled = false; // the travel time below is the ship's rated speed, not a contrary wind's
            rules.ChancePercentPer100Units = 1000;
            rules.WithoutCargoPercent = 100;
            rules.CooldownSeconds = 0;
            rules.AnswerSeconds = 60;
            return 0;
        });
        try
        {
            // Open ocean away from port safe zones. Sailing over a mark alone no longer sends the ship into port.
            (float fx, float fz, float tx, float tz) = OnServer(() => OpenOceanLeg(1000001, 180f));
            client.Say(FormattableString.Invariant($"/tp {fx} {fz}"));
            await Pump(client, 600);
            client.MoveTo(tx, tz);
            // Encounters roll once per 100 coordinates. Use the actual calibrated world-map
            // speed rather than assuming a starter ship covers that distance in 30 seconds.
            var travel = TimeSpan.FromSeconds(10 + 110 / OnServer(() => session.ShipSpeed));
            Assert.True(await client.PumpUntilUnderWayAsync(() => OnServer(() => Sea.PendingFor(session) != null), travel),
                $"no encounter after sailing (chance {OnServer(() => Sea.EncounterChance(session)):F0} %, region {OnServer(() => Sea.RegionAt(session)?.Name)}, "
                + $"at {OnServer(() => session.Mover!.Now())}, scene {session.Scene}, encounters {Sea.EncounterCount})");
            PendingEncounter pending = OnServer(() => Sea.PendingFor(session)!);
            _output.WriteLine($"encounter: {pending.Group}, rank {pending.Rank}, {pending.Count} ship(s), bribe {pending.Bribe}");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "Pirates!"), Wait), "the captain was not told");

            client.Command(SeaWorld.PirateAnswerCommand + " 0");
            // SEA-03 (Soldier96 rc8): on the High Seas the battle moves into an open-sea copy of its own
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Sea.OpenSeaHost, Wait),
                $"the battle did not move to the open sea (scene {client.World.SceneId})");
            int scene = client.World.SceneId;
            int copyId = OnServer(() => session.Copy);
            Assert.NotEqual(0, copyId);
            List<SeaNpcState> pirates = OnServer(() => Sea.EncounterShipsOf(session).ToList());
            Assert.Equal(pending.Count, pirates.Count);
            Assert.All(pirates, ship =>
            {
                Assert.Equal(scene, ship.Definition.Scene);
                Assert.Equal(copyId, ship.Definition.Copy);
                Assert.Same(session, ship.Target);
                Assert.True(ship.Definition.Transient);
            });
            Assert.True(await client.PumpUntilAsync(() => pirates.All(p => client.World.Entities.ContainsKey(p.Definition.Id)), Wait),
                "the client does not see the encounter ships");
        }
        finally
        {
            OnServer(() =>
            {
                Sea.Data.Rules.Wind.Enabled = true;
                Context.Settings.SeaCombat.Encounters = false;
                foreach (SeaNpcState ship in Sea.EncounterShipsOf(session).ToList()) Sea.Despawn(ship.Definition.Id);
                return 0;
            });
        }
    }

    [ClientInstallFact]
    public async Task Battlefield_ship_on_the_world_map_engages_and_the_battle_moves_offshore()
    {
        using GameClient client = await JoinAsync("seafield");
        await ShipAsync(client, 1000001);
        ClientSession session = Session(client);
        // Crete Battlefield rings (research sec2: Tristan's guide / 17173 2007-03-14) hold armed ships that hunt within reach.
        SeaNpcState ring = OnServer(() =>
        {
            Sea.EnsureWorldSpawns(1000001);
            // the ring ships sail inside the battlefield copies now (SeaWorld.Battlefields): one is put on the map for the test
            return Sea.PlaceWorldShip("crete-rings", 0);
        });
        try
        {
            Assert.Contains(OnServer(() => Sea.All.Where(s => s.Definition.Scene == 1000001).ToList()), s => s.Definition.Boss && s.Definition.LuredByCargo);
            Assert.True(await client.PumpUntilAsync(() =>
                client.World.Find(ring.Definition.Id)?.Int("S/SailTex") == ring.Definition.SailCloth, Wait),
                "the world-map pirate did not show its sails");
            (float hx, float hz) = (ring.HomeX, ring.HomeZ);
            _output.WriteLine($"{ring.Definition.Name} (rank {ring.Definition.Rank}) at ({hx:F0}, {hz:F0})");
            client.Say(FormattableString.Invariant($"/tp {hx + 4f} {hz}"));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Sea.OpenSeaHost, TimeSpan.FromSeconds(15)),
                $"the battlefield ship never engaged (scene {client.World.SceneId}, mode {ring.Mode}, engaged {ring.Engaged})");
            SeaNpcState copy = OnServer(() => Sea.EncounterShipsOf(session).Single());
            Assert.Equal(ring.Definition.Id, copy.Definition.OriginId);
            Assert.Equal(ring.Definition.Name, copy.Definition.Name);
            Assert.True(ring.Engaged && ring.Gone, "the world-map ship stayed on the map");
            Assert.True(await client.PumpUntilAsync(() =>
                client.World.Find(copy.Definition.Id)?.Int("S/SailTex") == ring.Definition.SailCloth, Wait),
                "the pirate's offshore copy did not show its sails");
            // Sinking the copy keeps the map ship away until its respawn.
            OnServer(() => { session.DamageSeaNpc(copy, copy.Hull + 1); return 0; });
            Assert.True(copy.Dead);
            Assert.True(ring.Engaged);
        }
        finally
        {
            // The ring ship would otherwise respawn on top of the next Crete marker test.
            OnServer(() => { Sea.Despawn(ring.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public void Every_sea_instance_has_fleets_elites_and_a_boss_on_water()
    {
        SeaCombatData combat = Sea.Combat;
        Assert.True(combat.Instances.Count >= 6, "fewer than six sea instances");
        Assert.Equal(combat.Instances.Count, Sea.Instances.Count);
        foreach (SeaInstanceState instance in Sea.Instances)
        {
            SeaInstance definition = instance.Definition;
            List<SeaNpcState> ships = OnServer(() => Sea.All.Where(s => s.Definition.Instance == definition.Key).ToList());
            _output.WriteLine($"{definition.Name} in {definition.Scene} at ({instance.X:F0}, {instance.Z:F0}): {ships.Count} ships");
            Assert.Equal(definition.Fleets.Sum(f => f.Count) + 1, ships.Count);
            Assert.Single(ships, s => s.Definition.Boss);
            Assert.Contains(ships, s => s.Definition.Elite);
            SeaNpcState boss = ships.Single(s => s.Definition.Boss);
            Assert.Equal(definition.Boss!.Name, boss.Definition.Name);
            Assert.True(combat.Loot.ContainsKey(boss.Definition.Loot), $"{boss.Definition.Name} has no loot table");
            float nearestLink = SceneLinks.Load(Context.Settings).InScene(definition.Scene)
                .Min(link => MathF.Sqrt((link.X - instance.X) * (link.X - instance.X) + (link.Z - instance.Z) * (link.Z - instance.Z)));
            Assert.InRange(nearestLink, definition.Radius + 40f, definition.Radius + 400f);
            Assert.All(ships, s => Assert.True(s.Definition.Sails && s.Definition.Aggressive));
            OnServer(() => { Sea.EnsureAfloat(definition.Scene); return 0; });
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, definition.Scene, atSea: true);
            if (grid != null)
                Assert.All(ships, s => Assert.True(grid.IsWalkable(s.HomeX, s.HomeZ), $"{s.Definition.Name} starts on land"));
            // Pirate waters lie away from the scene's ways in and out.
            foreach (SceneLink link in SceneLinks.Load(Context.Settings).InScene(definition.Scene))
                Assert.True(MathF.Sqrt((link.X - instance.X) * (link.X - instance.X) + (link.Z - instance.Z) * (link.Z - instance.Z)) > definition.Radius * 0.5f,
                    $"{definition.Name} sits on the link '{link.Name}'");
        }
    }

    [ClientInstallFact]
    public async Task Sinking_a_boss_pays_its_loot_and_sea_battle_experience()
    {
        using GameClient client = await JoinAsync("seaboss");
        ClientSession session = Session(client);
        SeaInstanceState crete = Sea.Instances.First(i => i.Definition.Key == "crete-pirates");
        (int money, long experience, int gold, bool sunk) = OnServer(() =>
        {
            SeaNpcState boss = Sea.All.First(s => s.Definition.Id == crete.BossId);
            Sea.Random = new Random(11);
            int before = session.Money;
            long xp = Experience(session);
            int goldBefore = Count(session, "IDName00003507");
            session.DamageSeaNpc(boss, boss.Hull + 10);
            return (session.Money - before, Experience(session) - xp, Count(session, "IDName00003507") - goldBefore, boss.Dead);
        });
        SeaNpcState sunkBoss = OnServer(() => Sea.All.First(s => s.Definition.Id == crete.BossId));
        _output.WriteLine($"boss {sunkBoss.Definition.Name}: +{money} silver, +{experience} sea battle xp, +{gold} gold");
        Assert.True(sunk, "the boss did not sink");
        Assert.Equal(sunkBoss.Definition.Gold, money);
        Assert.True(gold >= 2, "the boss's treasure (gold, 100 %) was not salvaged");
        Assert.True(experience > 0, "no Sea Battle experience for the sinking");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "You receive "), Wait), "no salvage message");
        Assert.True(Heard(client, "has sunk the"), "no boss announcement");

        // A salvaged boss cannon is fitted in port with the shipyard's checks (a new captain lacks Cannon Fight 5).
        OnServer(() =>
        {
            Sea.Combat.Loot["test-cannon"] = [new SeaLootDrop { Item = "IDName00000580", Amount = 1, ChancePercent = 100 }];
            SeaNpcDefinition definition = SeaContent.Pirate(Sea.Combat, 958_002, 1024003, "Test", 1, "Raiding", 0f, 0f);
            definition.Loot = "test-cannon";
            definition.RespawnSeconds = 0;
            definition.Transient = true;
            SeaNpcState ship = Sea.Spawn(definition);
            session.DamageSeaNpc(ship, ship.Hull + 1);
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "BOSS Class One"), Wait), "no boss cannon salvaged");
        OnServer(() =>
        {
            int index = session.Items.First(item => item.Value.Name == "IDName00000580").Key;
            Assert.True(session.FitShipArm(ViewId.BagItems, index));
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Cannon Fight Level 5") || Heard(client, "only be fitted in port"), Wait),
            "fitting the salvaged cannon gave no answer");
    }

    private static long Experience(ClientSession session)
        => session.SkillLevel("SKILL_SEABATTLE") * 1_000_000_000L + session.Character.SkillExperience.GetValueOrDefault("SKILL_SEABATTLE");

    private static int Count(ClientSession session, string item) => session.Bags.Values.SelectMany(bag => bag.Values).Where(i => i.Name == item).Sum(i => i.Amount);
}
