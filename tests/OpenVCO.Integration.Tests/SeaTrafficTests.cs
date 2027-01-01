using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ambient NPC sea traffic on the world maps (SeaWorld.Traffic, ClientSession.SeaTraffic, docs/sea-combat.md 4d): the classes
/// and names, day traffic and night smugglers, lanes on water, who the navy hunts, and what attacking and sinking a nation's
/// ship does (amity, notoriety, the pirates' amity, cargo) and the guards of a port of a nation one made an enemy of.
/// </summary>
[Collection("server")]
public sealed class SeaTrafficTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int West = 1000001;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SeaTrafficTests(ServerFixture fixture, ITestOutputHelper output)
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
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => FindSession(client) != null, Wait), "no server session");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession? FindSession(GameClient client)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name == Name(client.Options.Account));
    }

    private ClientSession Session(GameClient client) => FindSession(client) ?? throw new InvalidOperationException("no session");

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    private MarketPort Port(string place) => GameplayData.For(Context.Settings).Ports.First(p => p.Place == place);

    private SeaTrafficClass Class(string key) => Sea.TrafficRules.Classes.First(c => c.Key == key);

    [Fact]
    public void Traffic_classes_carry_the_client_names_and_sail_by_day_or_night()
    {
        SeaTrafficRules rules = SeaContent.Load(Context.Settings).Traffic;
        Assert.True(rules.Enabled);
        Assert.Equal(["trade", "convoy", "patrol", "escort", "smuggler", "caribbean", "caribbean-patrol"], rules.Classes.Select(c => c.Key));
        foreach (SeaTrafficTier tier in rules.Classes.SelectMany(c => c.Tiers))
        {
            string client = Context.Data.NameOf(tier.NameKey).Trim();
            _output.WriteLine($"{tier.NameKey} {client} rank {tier.Rank}");
            Assert.Equal(string.Join(' ', tier.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)), string.Join(' ', client.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        }
        // zt2: the gem trading ships are three tiers, the long-range convoys two; the smugglers only at night (IGG aid=101)
        Assert.Equal([3, 4, 5], Class("trade").Tiers.Select(t => t.Rank));
        Assert.Equal(2, Class("convoy").Tiers.Count);
        Assert.Equal(0, Class("smuggler").CountDay);
        Assert.True(Class("smuggler").CountNight > 0);
        Assert.Equal(2920003, Class("smuggler").SailCloth);
        // patrols are fewer at night (zt2-1), city fleets earn notoriety (0.70 Suspend.ini), merchants do not
        Assert.True(Class("patrol").CountNight < Class("patrol").CountDay);
        // WORLD-03 (2026-12-18): the High Seas carry more traffic between the cities; every class still fits under the per-map cap
        Assert.True(Class("trade").CountDay >= 14 && Class("trade").CountNight >= 6, "trade traffic too thin");
        Assert.True(rules.Classes.Sum(c => c.CountDay) >= 30, "day traffic too thin");
        Assert.True(rules.Classes.Sum(c => c.CountDay) <= rules.MaxPerMap && rules.Classes.Sum(c => c.CountNight) <= rules.MaxPerMap);
        Assert.True(Class("patrol").CityFleet && Class("escort").CityFleet && !Class("trade").CityFleet && !Class("convoy").CityFleet);
        // every lane end and smuggler base exists, the national ports have a nation
        var places = GameplayData.For(Context.Settings).Ports.Select(p => p.Place).ToHashSet();
        Assert.All(rules.Nations.Keys, place => Assert.Contains(place, places));
        Assert.All(Class("convoy").Lanes.SelectMany(l => l), place => Assert.Contains(place, places));
        Assert.Equal("Greece", rules.Nations["Athens"]);
        Assert.Equal("Ottoman Empire", rules.Nations["Istanbul"]);
    }

    [ClientInstallFact]
    public async Task Day_traffic_and_night_smugglers_sail_lanes_on_water_near_Athens()
    {
        using GameClient client = await JoinAsync("trafficathens");
        await ShipAsync(client, West);
        MarketPort athens = Port("Athens");
        client.Say(FormattableString.Invariant($"/tp {athens.X + 6f} {athens.Z - 18f}"));
        await Pump(client, 800);
        ClientSession session = Session(client);
        NavGrid grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, West, atSea: true)!;
        Assert.NotNull(grid);
        try
        {
            // the server clock may be at night already: noon, and the night's smugglers leave first
            OnServer(() => { Sea.TrafficHourOverride = 12; return Sea.SweepTrafficAtDawn(West); });
            int launched = OnServer(() => Sea.TopUpTraffic(West, [session], SeaWorld.Now, force: true));
            List<SeaNpcState> day = OnServer(() => Sea.TrafficOn(West));
            _output.WriteLine($"day: {launched} launched; " + string.Join("; ", day.Select(s => $"{s.Definition.Name} ({s.Definition.Nation}) -> {s.Definition.Destination} at ({s.X:F0}, {s.Z:F0})")));
            Assert.Contains(day, s => s.Definition.TrafficRole == SeaWorld.RoleTrade);
            Assert.Contains(day, s => s.Definition.TrafficRole == SeaWorld.RolePatrol);
            Assert.DoesNotContain(day, s => s.Definition.TrafficRole == SeaWorld.RoleSmuggler);
            Assert.True(day.Count <= Sea.TrafficRules.MaxPerMap);
            // origins near the captain: Aegean ports (Athens, Istanbul, Alexander, Beirut) send most of them
            Assert.Contains(day, s => s.Definition.Nation is "Greece" or "Ottoman Empire");
            Assert.All(day, s => Assert.True(grid.IsWalkable(s.X, s.Z), $"{s.Definition.Name} starts on land at ({s.X:F0}, {s.Z:F0})"));
            // the client sees them sailing
            Assert.True(await client.PumpUntilAsync(() => day.Any(s => client.World.Entities.ContainsKey(s.Definition.Id)), Wait), "no traffic shown");
            await Pump(client, 4000);
            List<(string Name, float X, float Z)> later = OnServer(() => day.Where(s => !s.Gone).Select(s => (s.Definition.Name, s.X, s.Z)).ToList());
            Assert.All(later, s => Assert.True(grid.IsWalkable(s.X, s.Z), $"{s.Name} sailed onto land at ({s.X:F0}, {s.Z:F0})"));
            Assert.Contains(day, s => s.Legs > 0);

            Assert.True(await client.PumpUntilAsync(() => day.Any(s =>
                client.World.Entities.TryGetValue(s.Definition.Id, out var entity) && entity.IsMoving(GameClient.Now)), Wait),
                "no moving traffic shown");
            var moving = day.Where(s => client.World.Entities.TryGetValue(s.Definition.Id, out var entity)
                && entity.IsMoving(GameClient.Now)).ToList();
            Assert.NotEmpty(moving);
            Assert.All(moving, ship =>
            {
                SeaNpcDefinition def = ship.Definition;
                float cruise = Sea.Combat.RankOf(def.Rank).Speed * Sea.Combat.KindOf(def.Kind).SpeedPercent / 100f
                    * Math.Max(10, Class(def.Traffic).SpeedPercent) / 100f;
                float expected = WorldMapSpeed.ToCoordinateSpeed(cruise * Context.Settings.World.WorldMapPlayerSpeedPercent / 100f);
                var entity = client.World.Entities[def.Id];
                _output.WriteLine($"{def.Name}: {entity.Speed:F2} map units/s, turn {entity.Turn}");
                Assert.InRange(entity.Speed, expected - 0.01f, expected + 0.01f);
                Assert.Equal(0, entity.Turn);
                Assert.Equal(def.SailCloth, entity.Int("S/SailTex"));
                Assert.Equal((Sea.Looks.Nations[def.Nation].Flag, def.Color), (entity.Int("S/Flag"), entity.Int("S/Color")));
            });

            // every lane leg stays on water: sample each leg of every ship's path
            foreach (SeaNpcState ship in day.Take(12))
            {
                List<(float X, float Z)> lane = OnServer(() => Sea.TrafficLane(ship.Definition.Id));
                if (lane.Count < 2) continue;   // gone or at its last point
                (float x0, float z0) = lane[0];
                foreach ((float x1, float z1) in lane.Skip(1))
                {
                    float length = MathF.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
                    int steps = Math.Max(1, (int)(length / 1.5f));
                    int dry = 0;
                    for (int i = 0; i <= steps; i++)
                    {
                        float t = i / (float)steps;
                        if (!grid.IsWalkable(x0 + (x1 - x0) * t, z0 + (z1 - z0) * t)) dry++;
                    }
                    Assert.True(dry == 0, $"{ship.Definition.Name}: leg ({x0:F0}, {z0:F0}) -> ({x1:F0}, {z1:F0}) crosses land at {dry} of {steps + 1} points");
                    (x0, z0) = (x1, z1);
                }
            }

            // night: the black-sailed smugglers come out of the pirate bases, and are gone at dawn
            OnServer(() => { Sea.TrafficHourOverride = 22; return 0; });
            OnServer(() => Sea.TopUpTraffic(West, [session], SeaWorld.Now, force: true));
            List<SeaNpcState> smugglers = OnServer(() => Sea.TrafficOn(West).Where(s => s.Definition.TrafficRole == SeaWorld.RoleSmuggler).ToList());
            _output.WriteLine("night: " + string.Join("; ", smugglers.Select(s => $"{s.Definition.Name} ({s.Definition.Nation}) -> {s.Definition.Destination}")));
            Assert.NotEmpty(smugglers);
            Assert.All(smugglers, s => Assert.EndsWith("Smuggling Ship", s.Definition.Name));
            Assert.All(smugglers, s => Assert.Contains(Sea.Looks.Rules, r => r.Role == SeaShipLooks.Pirate && r.Hulls.Contains(s.Definition.Model) && r.Sails.Contains(s.Definition.SailCloth)));
            Assert.True(await client.PumpUntilAsync(() => smugglers.Any(s =>
                client.World.Find(s.Definition.Id)?.Int("S/SailTex") == s.Definition.SailCloth), Wait),
                "no black-sailed smuggler shown");
            Assert.All(smugglers, s => Assert.NotEmpty(s.Definition.CargoGoods));
            Assert.Contains(smugglers, s => s.Definition.Name.StartsWith("Crete ", StringComparison.Ordinal));
            OnServer(() => { Sea.TrafficHourOverride = 8; return 0; });
            int swept = OnServer(() => Sea.SweepTrafficAtDawn(West));
            Assert.True(swept >= smugglers.Count(s => !s.Engaged), $"{swept} smugglers left at dawn");
            Assert.DoesNotContain(OnServer(() => Sea.TrafficOn(West)), s => s.Definition.TrafficRole == SeaWorld.RoleSmuggler);
        }
        finally
        {
            OnServer(() => { Sea.TrafficHourOverride = null; return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Patrols_hunt_only_notorious_captains_and_enemies_of_their_nation()
    {
        using GameClient client = await JoinAsync("trafficpatrol");
        await ShipAsync(client, West);
        ClientSession session = Session(client);
        MarketPort istanbul = Port("Istanbul");
        client.Say(FormattableString.Invariant($"/tp {istanbul.X + 10f} {istanbul.Z + 20f}"));
        await Pump(client, 800);
        try
        {
            OnServer(() => { Sea.TrafficHourOverride = 12; session.Character.Notoriety = 0; session.Character.NationAmity.Clear(); return 0; });
            SeaNpcState patrol = OnServer(() => Sea.LaunchTraffic(Class("patrol"), West, [session.Mover!.Now()], "Istanbul"))!;
            Assert.NotNull(patrol);
            Assert.Equal("Ottoman Empire", patrol.Definition.Nation);
            Assert.False(OnServer(() => SeaWorld.TrafficHostileTo(patrol.Definition, session)));
            // put the patrol beside the clean captain: it sails on
            OnServer(() => { (float x, float z) = session.Mover!.Now(); patrol.PlaceAt(x + 5f, z, 0); return 0; });
            await Pump(client, 2500);
            Assert.Equal(West, client.World.SceneId);
            Assert.False(patrol.Engaged);
            // an enemy of the Ottoman Empire (negative amity) is hunted: the battle moves offshore
            OnServer(() => { session.Character.NationAmity["Ottoman Empire"] = -3; (float x, float z) = session.Mover!.Now(); patrol.PlaceAt(x + 5f, z, 0); return 0; });
            Assert.True(OnServer(() => SeaWorld.TrafficHostileTo(patrol.Definition, session)));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId != West, TimeSpan.FromSeconds(15)), "the patrol never engaged the enemy of its nation");
            // the patrol, or another Ottoman ship of the flow that was nearer
            SeaNpcState fighter = OnServer(() => Sea.EncounterShipsOf(session).Single());
            _output.WriteLine($"engaged by {fighter.Definition.Name} of {fighter.Definition.Nation}");
            Assert.Equal("Ottoman Empire", fighter.Definition.Nation);
            Assert.True(fighter.Definition.TrafficHostile);
            Assert.True(await client.PumpUntilAsync(() =>
                client.World.Find(fighter.Definition.Id)?.Int("S/SailTex") == fighter.Definition.SailCloth, Wait),
                "the patrol's offshore copy did not show its sails");
            // notoriety alone is enough (0.70 Suspend.ini: notoriety > 0 is attacked by the fleets of the maritime cities)
            OnServer(() => { session.Character.NationAmity.Clear(); session.Character.Notoriety = 1; return 0; });
            Assert.True(OnServer(() => SeaWorld.TrafficHostileTo(patrol.Definition, session)));
        }
        finally
        {
            OnServer(() => { Sea.TrafficHourOverride = null; session.Character.Notoriety = 0; session.Character.NationAmity.Clear(); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Attacking_and_sinking_traffic_costs_amity_notoriety_and_pays_cargo()
    {
        using GameClient client = await JoinAsync("trafficraid");
        await ShipAsync(client, West);
        ClientSession session = Session(client);
        MarketPort athens = Port("Athens");
        client.Say(FormattableString.Invariant($"/tp {athens.X + 6f} {athens.Z - 18f}"));
        await Pump(client, 800);
        try
        {
            OnServer(() => { Sea.TrafficHourOverride = 12; session.Character.Notoriety = 0; session.Character.NationAmity.Clear(); return 0; });
            // a Greek trading ship: clicking it is no attack, the first broadside is
            SeaNpcState trader = OnServer(() => Sea.LaunchTraffic(Class("trade"), West, [session.Mover!.Now()], "Athens"))!;
            Assert.NotNull(trader);
            Assert.Equal("Greece", trader.Definition.Nation);
            Assert.EndsWith("Trading Ship", trader.Definition.Name);
            // its captain is a level 3-5 chief mate (woniu): a new captain on the starter ship can take it
            Assert.InRange(trader.Definition.Level, 3, 5);
            SeaData seaData = SeaNpcs.Load(Context.Settings);
            SeaDuelCaptain fresh = SeaDuelCaptain.OnClass(seaData, ShipCatalog.Load(Context.Settings).FindClass(0, 0)!, seaBattleLevel: 1);
            SeaNpcDefinition sample = trader.Definition.Clone();
            int wins = 100 * SeaBattleSim.Wins(seaData, SeaContent.Load(Context.Settings), fresh, () => sample.Clone(), 11, 100) / 100;
            _output.WriteLine($"starter ship vs {sample.Name} (level {sample.Level}, hull {sample.Hull}, {sample.Cannons} guns): {wins} % won");
            Assert.True(wins >= 70, $"a new captain wins only {wins} % against the {sample.Name}");
            Assert.True(OnServer(() => Sea.Engage(trader, session, byHand: true)));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId != West, Wait), "the battle did not move offshore");
            Assert.Equal(0, OnServer(() => session.NationAmity("Greece")));
            SeaNpcState copy = OnServer(() => Sea.EncounterShipsOf(session).Single());
            int importance = copy.Definition.Importance;
            OnServer(() => { session.DamageSeaNpc(copy, 1); return 0; });
            Assert.Equal(-importance, OnServer(() => session.NationAmity("Greece")));
            OnServer(() => { session.DamageSeaNpc(copy, 1); return 0; });
            Assert.Equal(-2 * importance, OnServer(() => session.NationAmity("Greece")));
            Assert.Equal(0, OnServer(() => session.Notoriety));   // a merchant is no city fleet
            int reputation = OnServer(() => session.Character.Reputation);
            int holds = OnServer(() => session.Cargo.Values.Sum(s => s.Amount));
            OnServer(() => { session.DamageSeaNpc(copy, copy.Hull + 1); return 0; });
            Assert.True(copy.Dead);
            // the sinking blow is a third attack; the kill sets amity to -1 at most (it is already lower); the pirates' amity rises by the importance
            Assert.Equal(-3 * importance, OnServer(() => session.NationAmity("Greece")));
            // a Greek ship credits the pirate force of its waters, the Crete Pirates (seacombat.json Traffic.PirateForces)
            Assert.Equal("Crete Pirates", OnServer(() => Sea.TrafficEnemyOf(copy.Definition)));
            Assert.Equal(importance, OnServer(() => session.NationAmity("Crete Pirates")));
            Assert.True(OnServer(() => session.Character.Reputation) >= reputation + importance);
            Assert.True(OnServer(() => session.Cargo.Values.Sum(s => s.Amount)) > holds, "no goods salvaged from the hold");
            // the map ship is gone for good (the flow sends others)
            Assert.True(OnServer(() => !Sea.All.Contains(trader)));

            // a patrol: attacking a city fleet gives the Pink mark, sinking it one more point
            OnServer(() => { session.Character.NationAmity.Clear(); return 0; });
            await ShipAsync(client, West);
            client.Say(FormattableString.Invariant($"/tp {athens.X + 6f} {athens.Z - 18f}"));
            await Pump(client, 800);
            SeaNpcState patrol = OnServer(() => Sea.LaunchTraffic(Class("patrol"), West, [session.Mover!.Now()], "Athens"))!;
            Assert.True(OnServer(() => Sea.Engage(patrol, session, byHand: true)));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId != West, Wait), "the patrol battle did not move offshore");
            SeaNpcState navy = OnServer(() => Sea.EncounterShipsOf(session).Single());
            OnServer(() => { session.DamageSeaNpc(navy, 1); return 0; });
            Assert.Equal(1, OnServer(() => session.Notoriety));
            OnServer(() => { session.DamageSeaNpc(navy, navy.Hull + 1); return 0; });
            Assert.Equal(2, OnServer(() => session.Notoriety));
            // two attacks of its importance each; the kill would set amity above -1 to -1, here it is lower already
            Assert.Equal(-2 * navy.Definition.Importance, OnServer(() => session.NationAmity("Greece")));
        }
        finally
        {
            OnServer(() => { Sea.TrafficHourOverride = null; session.Character.Notoriety = 0; session.Character.NationAmity.Clear(); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Guards_arrest_an_enemy_of_their_nation()
    {
        using GameClient client = await JoinAsync("trafficenemy");
        ClientSession session = Session(client);
        try
        {
            OnServer(() => { session.Character.Notoriety = 0; session.Character.NationAmity["Greece"] = -5; return 0; });
            Assert.Equal("Greece", OnServer(() => session.NationOfScene(1024001)));
            client.Say("/go 1024001");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024005, TimeSpan.FromSeconds(15)), $"not taken to prison (scene {client.World.SceneId})");
            Assert.True(OnServer(() => session.Imprisoned));
            Assert.Equal(0, OnServer(() => session.NationAmity("Greece")));
            client.Say("/release");
            await Pump(client, 800);
        }
        finally
        {
            OnServer(() => { session.Character.NationAmity.Clear(); session.Character.PrisonUntil = 0; session.Character.PrisonSecondsLeft = 0; return 0; });
        }
    }
}
