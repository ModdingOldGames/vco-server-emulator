using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Client.World;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Auto fire and the nations (coordinator 2027-01-01): a merchant taken by hand made Spain hostile, then the auto fire went for a
/// Spanish cruiser by itself and the captain got 120 minutes of prison. It never starts a fight with a peaceful or a nation's ship
/// now, whatever the amity; it returns the fire of one that has struck him, with a warning once a battle; a ship attacked by
/// hand and every raider are fired on as before.
/// </summary>
[Collection("server")]
public sealed class AutoFireFleetTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int West = 1000001, Shore = 1024003;
    private const string Warning = "You return the fire of a ship of Spain.";
    private const string OpenFire = "You open fire on a ship of Spain. That costs amity and can bring you to prison.";
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<string> _heard = [];

    private ServerContext Context => fixture.Server!.Context;

    private SeaWorld Sea => SeaWorld.Of(Context);

    private T OnServer<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string account, int scene)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        client.SystemMessageReceived += message => { lock (_heard) _heard.Add(message.Text); };
        string name = account[..1].ToUpperInvariant() + account[1..];
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/exp SKILL_HAND 6000000");
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        ClientSession session = OnServer(() => Context.World.Sessions.Last(s => s.InWorld && s.Name == name));
        // stand still: a sailing ship's beams turn away from the test ships
        OnServer(() => { (float x, float z) = session.Mover!.Now(); session.MoveTo(x, z); return 0; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        return (client, session);
    }

    private int Warnings(string line = Warning)
    {
        lock (_heard) return _heard.Count(text => text == line);
    }

    /// <summary>A ship without orders 25 m off the beam (-90 port, 90 starboard); call it under the lock.</summary>
    private SeaNpcState OnBeam(ClientSession s, double beam, int id, Action<SeaNpcDefinition>? shape = null)
    {
        (float x, float z) = s.Mover!.Now();
        double a = (s.Mover.HeadingNow() / 10.0 + beam) * Math.PI / 180;
        SeaNpcDefinition d = SeaContent.Pirate(Sea.Combat, id, s.Scene, "Test", 1, "Raiding", x + (float)Math.Sin(a) * 25f, z + (float)Math.Cos(a) * 25f);
        d.Copy = s.Copy;
        d.Ai = "";
        d.RespawnSeconds = 0;
        d.Boards = false;
        d.FleePercent = 0;
        shape?.Invoke(d);
        SeaNpcState ship = Sea.Spawn(d);
        ship.Target = null;
        return ship;
    }

    private static void Fleet(SeaNpcDefinition d, string role, bool cruiser)
    {
        d.Traffic = "test";
        d.TrafficRole = role;
        d.Nation = "Spain";
        d.CityFleet = d.TrafficHostile = cruiser;
        d.Hull = 100_000;
    }

    /// <summary>One turn of the auto fire with loaded guns: which batteries fired (port, starboard); call it under the lock.</summary>
    private static (bool Port, bool Starboard) Turn(ClientSession s)
    {
        long[] ready = (long[])typeof(ClientSession).GetField("_seaReadyAt", Hidden)!.GetValue(s)!;
        ready[0] = ready[1] = 0;
        s.TickAutoBatteries();
        return (ready[0] > 0, ready[1] > 0);
    }

    [ClientInstallFact]
    public async Task Auto_fire_spares_a_hostile_cruiser_beside_a_raider_until_she_strikes()
    {
        (GameClient client, ClientSession session) = await JoinAsync("autofleetone", Shore);
        using GameClient _ = client;
        var ids = new List<int>();
        try
        {
            (SeaNpcState cruiser, SeaNpcState raider) = OnServer(() =>
            {
                session.Character.Notoriety = 0;
                session.Character.NationAmity["Spain"] = -5;
                var ships = (OnBeam(session, -90, 993_000, d => Fleet(d, SeaWorld.RolePatrol, cruiser: true)), OnBeam(session, 90, 993_001));
                ids.AddRange([993_000, 993_001]);
                session.SetAutoBattery(true);
                return ships;
            });
            OnServer(() =>
            {
                Assert.True(session.HostileToMe(cruiser.Definition), "the cruiser is not hostile: the test proves nothing");
                Assert.Equal((false, true), Turn(session));
                // hunting him, turning towards him and running out her guns is no attack yet
                cruiser.Target = session;
                Assert.Equal((false, true), Turn(session));
                cruiser.Target = null;
                return 0;
            });
            Entity? seen = null;
            Assert.True(await client.PumpUntilAsync(() => (seen = client.World.Find(993_000)) != null && seen.Properties.ContainsKey("GunsHold"), Wait), "no sign for the client");
            Assert.Equal((1, 1), (seen!.Int("GunsHold"), seen.Int("Notoriety")));
            Assert.Equal(0, client.World.Find(993_001)!.Int("GunsHold", -1));
            Assert.Equal(0, Warnings());

            // her first volley, hit or miss: his guns answer, the warning comes once
            OnServer(() =>
            {
                session.TakeSeaVolley(cruiser);
                Assert.Equal((true, true), Turn(session));
                Assert.Equal((true, true), Turn(session));
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => seen.Int("GunsHold") == 0 && Warnings() > 0, Wait), "the client was not told");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            Assert.Equal(1, Warnings());
        }
        finally
        {
            OnServer(() => { foreach (int id in ids) Sea.Despawn(id); session.SetAutoBattery(false); session.Character.NationAmity.Clear(); session.Character.Notoriety = 0; return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Auto_fire_leaves_a_merchant_alone_until_he_is_attacked_by_hand()
    {
        (GameClient client, ClientSession session) = await JoinAsync("autofleettwo", Shore);
        using GameClient _ = client;
        try
        {
            OnServer(() =>
            {
                SeaNpcState merchant = OnBeam(session, -90, 993_010, d => Fleet(d, SeaWorld.RoleTrade, cruiser: false));
                session.SetAutoBattery(true);
                Assert.Equal((false, false), Turn(session));
                Assert.True(session.OnSeaObjectClicked(merchant.Definition.Id));
                Assert.True(Turn(session).Port, "the ship he attacked himself is not fired on");
                // also when his target is another ship or none by now
                session.SetAutoBattery(false);
                Assert.Equal(0, session.SeaAutoFireTarget);
                Assert.True(session.IsAutoFireEnemy(merchant), "the ship he attacked himself was forgotten");
                return 0;
            });
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            Assert.Equal((0, 1), (Warnings(), Warnings(OpenFire)));
        }
        finally
        {
            OnServer(() => { Sea.Despawn(993_010); session.SetAutoBattery(false); session.Character.NationAmity.Clear(); session.Character.Notoriety = 0; return 0; });
        }
    }

    private static void Clean(ClientSession s, int amity = 20, int notoriety = 0)
    {
        s.Character.NationAmity.Clear();
        s.Character.NationAmity["Spain"] = amity;
        s.Character.Notoriety = notoriety;
        s.LeaveSeaCombat(); // a new battle
    }

    private static (int Amity, int Notoriety) Standing(ClientSession s) => (s.NationAmity("Spain"), s.Notoriety);

    /// <summary>Owner 2027-01-01: no prison for sinking a nation's ship that attacked first. Whoever began counts.</summary>
    [ClientInstallFact]
    public async Task Sinking_a_cruiser_that_struck_first_costs_nothing_and_whoever_begins_pays()
    {
        (GameClient client, ClientSession session) = await JoinAsync("autofleetfour", Shore);
        using GameClient _ = client;
        int id = 993_020;
        try
        {
            OnServer(() =>
            {
                SeaNpcState Cruiser() => OnBeam(session, -90, ++id, d => Fleet(d, SeaWorld.RolePatrol, cruiser: true));
                void Sink(SeaNpcState ship)
                {
                    session.DamageSeaNpc(ship, 1);
                    session.DamageSeaNpc(ship, ship.Hull + 1);
                    Assert.True(ship.Dead);
                }

                // she strikes first, by a volley or a ram: nothing is lost, also when he then clicks her; old guilt stays as it was
                foreach ((int amity, int notoriety) in new[] { (20, 0), (-5, 1) })
                    foreach (bool ram in new[] { false, true })
                    {
                        Clean(session, amity, notoriety);
                        SeaNpcState ship = Cruiser();
                        if (ram) session.TakeSeaNpcBlow(ship, 1, 0, 0, "test ram");
                        else session.TakeSeaVolley(ship);
                        Assert.True(session.OnSeaObjectClicked(ship.Definition.Id));
                        Sink(ship);
                        Assert.Equal((amity, notoriety), Standing(session));
                    }

                // he begins: by a click, or by any hostile act such as Greek fire (Provoke), and she answers
                foreach (bool click in new[] { true, false })
                {
                    Clean(session);
                    SeaNpcState ship = Cruiser();
                    if (click) Assert.True(session.OnSeaObjectClicked(ship.Definition.Id));
                    else Sea.Provoke(ship, session);
                    session.TakeSeaVolley(ship);
                    Assert.False(session.SelfDefence(ship));
                    Sink(ship);
                    Assert.True(Standing(session) is { Amity: < 0, Notoriety: 2 }, $"he began (click {click}) and pays {Standing(session)}");
                }

                // another ship of her nation that joins the fight he began is no free prey; in the next battle she is
                Clean(session);
                Assert.True(session.OnSeaObjectClicked(Cruiser().Definition.Id));
                SeaNpcState second = Cruiser();
                session.TakeSeaVolley(second);
                Assert.False(session.SelfDefence(second));
                session.LeaveSeaCombat();
                Assert.True(session.SelfDefence(second));
                return 0;
            });
        }
        finally
        {
            OnServer(() => { while (id > 993_020) Sea.Despawn(id--); session.Character.NationAmity.Clear(); session.Character.Notoriety = 0; return 0; });
        }
    }

    [ClientInstallFact]
    public async Task A_team_shares_who_began()
    {
        (GameClient one, ClientSession captain) = await JoinAsync("autofleetfive", Shore);
        using GameClient _ = one;
        (GameClient two, ClientSession mate) = await JoinAsync("autofleetsix", Shore);
        using GameClient __ = two;
        int id = 993_050;
        try
        {
            OnServer(() =>
            {
                TeamDirectory.Invite(captain, mate.Name);
                TeamDirectory.Answer(mate, true);
                Assert.True(captain.Team != null && captain.Team == mate.Team, "no team");
                // she strikes the one: the other defends him, also by hand
                Clean(captain);
                Clean(mate);
                SeaNpcState ship = OnBeam(captain, -90, ++id, d => Fleet(d, SeaWorld.RolePatrol, cruiser: true));
                captain.TakeSeaVolley(ship);
                Assert.True(mate.OnSeaObjectClicked(ship.Definition.Id));
                mate.DamageSeaNpc(ship, ship.Hull + 1);
                Assert.Equal(((20, 0), (20, 0)), (Standing(captain), Standing(mate)));
                // the one begins, she strikes the other: no defence, also once the first has left the team
                Clean(captain);
                Clean(mate);
                ship = OnBeam(captain, -90, ++id, d => Fleet(d, SeaWorld.RolePatrol, cruiser: true));
                Assert.True(captain.OnSeaObjectClicked(ship.Definition.Id));
                mate.TakeSeaNpcBlow(ship, 1, 0, 0, "test ram");
                Assert.False(mate.SelfDefence(ship));
                TeamDirectory.Leave(captain);
                Assert.False(mate.SelfDefence(ship));
                return 0;
            });
        }
        finally
        {
            OnServer(() =>
            {
                while (id > 993_050) Sea.Despawn(id--);
                foreach (ClientSession s in new[] { captain, mate }) { if (s.Team != null) TeamDirectory.Leave(s); s.Character.NationAmity.Clear(); s.Character.Notoriety = 0; }
                return 0;
            });
        }
    }

    /// <summary>The prison itself: after self-defence he stays free on the high seas and in a port of her nation; when he began, the
    /// nation's guards take him there for the amity he lost.</summary>
    [ClientInstallFact]
    public async Task Self_defence_brings_no_prison_at_sea_or_in_her_ports()
    {
        (GameClient client, ClientSession session) = await JoinAsync("autofleetseven", Shore);
        using GameClient _ = client;
        int id = 993_080;
        try
        {
            foreach (bool began in new[] { false, true })
            {
                client.Say($"/ship {Shore}");
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Shore, Wait), "not offshore");
                await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
                OnServer(() =>
                {
                    Clean(session);
                    session.Character.NationAmity["Greece"] = 20;
                    SeaNpcState ship = OnBeam(session, -90, ++id, d => { Fleet(d, SeaWorld.RolePatrol, cruiser: true); d.Nation = "Greece"; });
                    if (began) Assert.True(session.OnSeaObjectClicked(ship.Definition.Id));
                    session.TakeSeaVolley(ship);
                    session.DamageSeaNpc(ship, ship.Hull + 1);
                    Assert.Equal(began ? 2 : 0, session.Notoriety);
                    if (began) session.Character.Notoriety = 0; // the amity alone: notoriety is for TownGuardsTests
                    return 0;
                });
                client.Say($"/ship {West}");
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == West, Wait), "not on the high seas");
                await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
                Assert.False(OnServer(() => session.Imprisoned), "arrested on the open sea");
                client.Say("/go 1024001");
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId is 1024001 or 1024005, Wait), "not in Athens");
                await client.PumpUntilAsync(() => client.World.SceneId == 1024005, TimeSpan.FromSeconds(4));
                Assert.Equal(began, OnServer(() => session.Imprisoned));
                output.WriteLine($"he began {began}: scene {client.World.SceneId}");
            }
            client.Say("/release");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(800));
        }
        finally
        {
            OnServer(() =>
            {
                while (id > 993_080) Sea.Despawn(id--);
                session.Character.NationAmity.Clear();
                session.Character.Notoriety = 0;
                session.Character.PrisonUntil = session.Character.PrisonSecondsLeft = 0;
                return 0;
            });
        }
    }

    /// <summary>The real way: a patrol of the world map closes in, or is attacked by hand.</summary>
    [ClientInstallFact]
    public async Task A_patrol_of_the_world_map_is_fired_on_after_her_first_blow_or_his_own_attack()
    {
        (GameClient client, ClientSession session) = await JoinAsync("autofleetthree", West);
        using GameClient _ = client;
        MarketPort athens = GameplayData.For(Context.Settings).Ports.First(p => p.Place == "Athens");
        try
        {
            foreach (bool byHand in new[] { false, true })
            {
                client.Say(FormattableString.Invariant($"/ship {West}"));
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == West, Wait), "not on the world map");
                await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
                client.Say(FormattableString.Invariant($"/tp {athens.X + 6f} {athens.Z - 18f}"));
                await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(800));
                OnServer(() =>
                {
                    Sea.TrafficHourOverride = 12;
                    session.Character.Notoriety = 0;
                    session.Character.NationAmity["Greece"] = -5;
                    SeaNpcState patrol = Sea.LaunchTraffic(Sea.TrafficRules.Classes.First(c => c.Key == "patrol"), West, [session.Mover!.Now()], "Athens")!;
                    Assert.True(session.HostileToMe(patrol.Definition) && session.HoldsFire(patrol));
                    Assert.True(Sea.Engage(patrol, session, byHand));
                    SeaNpcState copy = Sea.EncounterShipsOf(session).Single();
                    Assert.Same(session, copy.Target);
                    Assert.Equal(byHand, session.IsAutoFireEnemy(copy));
                    session.TakeSeaNpcBlow(copy, 1, 0, 0, "test ram");
                    Assert.True(session.IsAutoFireEnemy(copy));
                    output.WriteLine($"by hand {byHand}: {copy.Definition.Name} of {copy.Definition.Nation}");
                    Sea.LeaveOpenSeaBattle(session, clear: true);
                    return 0;
                });
            }
        }
        finally
        {
            OnServer(() => { Sea.TrafficHourOverride = null; session.Character.NationAmity.Clear(); session.Character.Notoriety = 0; return 0; });
        }
    }
}
