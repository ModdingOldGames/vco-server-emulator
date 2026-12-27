using System.Globalization;
using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sea mines after the BBO 203 static RE (docs/research/bbo-sea-combat-rea.md): the aimed placement ("SetupTorpedo" -&gt;
/// "scShowBombArea reach" -&gt; "csPutDownBomb x z", reach exclusive at the boundary), one charge from the mine cell a mine,
/// the fuse of timed mines, the trigger radius of contact mines apart from the blast radius, the mine families' 0.70
/// tooltip fields; and the two broadsides' independent reload clocks and magazines.
/// </summary>
[Collection("server")]
public sealed class SeaMineTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public SeaMineTests(ServerFixture fixture, ITestOutputHelper output)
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
        client.ScriptReceived += message => { lock (log) log.Add(message.Text); };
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

    private static int Count(List<string> log, string fragment)
    {
        lock (log) return log.Count(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    /// <summary>A station-keeping test pirate at a point (no AI, no boarding, no flight).</summary>
    private SeaNpcState PirateAt(ClientSession session, int id, float x, float z)
    {
        SeaNpcDefinition definition = SeaContent.Pirate(Sea.Combat, id, session.Scene, "Test", 1, "Smuggling", x, z);
        definition.RespawnSeconds = 0;
        definition.Transient = true;
        definition.Ai = "";
        definition.Boards = false;
        definition.FleePercent = 0;
        definition.Hull = 5000;
        definition.Sailors = 200;
        SeaNpcState ship = Sea.Spawn(definition);
        ship.Hull = definition.Hull;
        ship.Sailors = definition.Sailors;
        ship.Target = null;
        return ship;
    }

    private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    [Fact]
    public void Mine_reach_is_exclusive_at_the_boundary()
    {
        // BBO 203 DPutSeaBomb: inside when dx² + dz² < reach² - (60, 80) is exactly 100 away
        Assert.False(ClientSession.MineInReach(60f, 80f, 100f));
        Assert.False(ClientSession.MineInReach(100f, 0f, 100f));
        Assert.True(ClientSession.MineInReach(60f, 79.9f, 100f));
        Assert.True(ClientSession.MineInReach(0f, 0f, 100f));
        Assert.False(ClientSession.MineInReach(-100.01f, 0f, 100f));
    }

    [Client070InstallFact]
    public void Mine_families_carry_the_070_tooltip_fields()
    {
        MineDefinition time = SeaWeapons.Mine("IDName00004807")!, contact = SeaWeapons.Mine("IDName00004817")!;
        MineDefinition sticky = SeaWeapons.Mine("IDName00004827")!, half = SeaWeapons.Mine("IDName00004837")!, cross = SeaWeapons.Mine("IDName00004847")!;
        Assert.Equal(("Time", 20, false, 0f), (time.Series, time.FuseSeconds, time.Contact, time.TriggerRadius));
        Assert.True(contact.Contact);
        Assert.Equal(contact.Radius * SeaWeapons.TriggerPercent / 100f, contact.TriggerRadius, 3);
        Assert.True(contact.TriggerRadius < contact.Radius, "the trigger is the blast radius");
        Assert.Equal(sticky.Radius * SeaWeapons.AdherePercent / 100f, sticky.AdhereRange, 3);
        Assert.True(half.Contact);
        Assert.True(half.ShowRange > 0f);
        Assert.Equal(0f, contact.ShowRange);
        Assert.Equal(time.Radius, cross.Radius, 3); // no wider than the others (decision 2026-12-26)
        Dictionary<string, Dictionary<string, object>> props = SeaWeapons.ItemProps();
        Assert.Equal(20L, props[time.Key]["DetonateTime"]);
        Assert.Equal((long)time.Damage, props[time.Key]["BlastHarm"]);
        Assert.Equal((long)Math.Round(time.Radius), props[time.Key]["BlastRadius"]);
        Assert.False(props[time.Key].ContainsKey("TriggerRange"));
        Assert.Equal((long)Math.Round(contact.TriggerRadius), props[contact.Key]["TriggerRange"]);
        Assert.False(props[contact.Key].ContainsKey("DetonateTime"));
        Assert.True(props[sticky.Key].ContainsKey("AdhereRange"));
        Assert.True(props[half.Key].ContainsKey("ShowRange"));
    }

    /// <summary>The whole loop through the protocol: SetupTorpedo -&gt; scShowBombArea reach; a point out of reach is refused and
    /// costs nothing; one in reach lays the mine there and takes one charge from the mine cell; a right-click on the mine cell
    /// at sea aims again.</summary>
    [Client070InstallFact]
    public async Task Aimed_mine_placement_goes_through_SetupTorpedo_and_csPutDownBomb()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("minesaim");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        MineDefinition contact = SeaWeapons.Mine("IDName00004817")!;
        (float x, float z) = OnServer(() =>
        {
            (float px, float pz) = s.Mover!.Now();
            s.MoveTo(px, pz);
            s.Character.ShipMine = new ItemStack { Name = contact.Key, Amount = 3 };
            return s.Mover.Now();
        });
        float reach = OnServer(() => s.MineReach);
        string aim = "scShowBombArea " + F(reach);

        client.Command("SetupTorpedo");
        Assert.True(await client.PumpUntilAsync(() => Count(log, aim) == 1, Wait), "no aiming prompt (scShowBombArea)");

        client.Command($"csPutDownBomb {F(x + reach + 5f)} {F(z)}");
        Assert.True(await client.PumpUntilAsync(() => Count(log, "Too far") == 1, Wait), "a point out of reach was not refused");
        Assert.Equal(3, OnServer(() => s.Character.ShipMine!.Amount));
        Assert.Empty(OnServer(() => Sea.MinesIn(s.Scene).Where(m => m.Owner == s).ToList()));

        client.Command($"csPutDownBomb {F(x - 30f)} {F(z)}");
        Assert.True(await client.PumpUntilAsync(() => Count(log, "SeaEvent MineLaid") >= 1, Wait), "the mine was not laid");
        SeaMine laid = OnServer(() => Sea.MinesIn(s.Scene).Single(m => m.Owner == s));
        Assert.Equal(x - 30f, laid.X, 1);
        Assert.Equal(z, laid.Z, 1);
        Assert.Equal(contact.TriggerRadius, laid.TriggerRadius, 3);
        Assert.Equal(2, OnServer(() => s.Character.ShipMine!.Amount));

        // the next one waits for the lay interval; the right-click on the mine cell still asks for the point
        OnServer(() => typeof(ClientSession).GetField("_mineReadyAt", Hidden)!.SetValue(s, 0L));
        client.UseItem(SeaPackets.ShipEquipmentView, ClientSession.MineSlot);
        Assert.True(await client.PumpUntilAsync(() => Count(log, aim) == 2, Wait), "the mine cell did not start the aiming");
        OnServer(() => { foreach (SeaMine m in Sea.MinesIn(s.Scene).Where(m => m.Owner == s).ToList()) Sea.Explode(m); });
    }

    /// <summary>The ship decides who lays mines: a battle ship is told why not and keeps its charge; a merchant ship of the mine's
    /// level lays it, and one of a lower level does not.</summary>
    [Client070InstallFact]
    public async Task A_merchant_ship_lays_mines_of_its_level_and_a_battle_ship_none()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("minesship");
        using GameClient _ = client;
        const string levelOne = "IDName00004817", levelTwo = "IDName00004818";
        Assert.Equal((1, 2), (SeaWeapons.Mine(levelOne)!.Level, SeaWeapons.Mine(levelTwo)!.Level));
        await ShipAsync(client, 1024003);
        async Task<bool> LaysAsync(int model, string mine)
        {
            int laid = Count(log, "SeaEvent MineLaid"), refused = Count(log, "merchant ship");
            (float x, float z) = OnServer(() =>
            {
                s.ActiveShip.Model = model;
                s.Character.ShipMine = new ItemStack { Name = mine, Amount = 3 };
                typeof(ClientSession).GetField("_mineReadyAt", Hidden)!.SetValue(s, 0L);
                (float px, float pz) = s.Mover!.Now();
                s.MoveTo(px, pz);
                return s.Mover.Now();
            });
            client.Command($"csPutDownBomb {F(x - 30f)} {F(z)}");
            Assert.True(await client.PumpUntilAsync(() => Count(log, "SeaEvent MineLaid") > laid || Count(log, "merchant ship") > refused, Wait), "neither laid nor refused");
            bool done = Count(log, "SeaEvent MineLaid") > laid;
            Assert.Equal(done ? 2 : 3, OnServer(() => s.Character.ShipMine!.Amount));
            OnServer(() => { foreach (SeaMine m in Sea.MinesIn(s.Scene).Where(m => m.Owner == s).ToList()) Sea.Explode(m); });
            return done;
        }
        const int battle = 2011032, merchant = 2011017, merchantTwo = 2011018;
        Assert.False(await LaysAsync(battle, levelOne));
        Assert.True(await LaysAsync(merchant, levelOne));
        Assert.False(await LaysAsync(merchant, levelTwo));
        Assert.True(await LaysAsync(merchantTwo, levelTwo));
    }

    /// <summary>A contact mine goes off when a ship crosses its trigger radius, not its blast radius; the blast then hits every
    /// hostile ship inside the blast radius (one that never came near the trigger too) and nothing beyond it.</summary>
    [Client070InstallFact]
    public async Task Contact_mine_triggers_at_its_trigger_radius_and_blasts_its_blast_radius()
    {
        (GameClient client, ClientSession s, List<string> log) = await JoinAsync("minestrig");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        MineDefinition contact = SeaWeapons.Mine("IDName00004817")!;
        const float blast = 30f;
        var ships = new List<SeaNpcState>();
        try
        {
            SeaMine mine = OnServer(() =>
            {
                (float x, float z) = s.Mover!.Now();
                float mx = x - 70f, mz = z;
                SeaMine laid = Sea.LayMine(s.Scene, mx, mz, contact, 100, blast, s, null);
                Assert.True(laid.TriggerRadius < 20f, $"trigger {laid.TriggerRadius}");
                ships.Add(PirateAt(s, 958_001, mx, mz + 20f));   // inside the blast, outside the trigger
                ships.Add(PirateAt(s, 958_002, mx, mz - 25f));   // inside the blast, outside the trigger
                ships.Add(PirateAt(s, 958_003, mx - 45f, mz));   // outside the blast
                return laid;
            });
            await Pump(client, 3000); // armed after 2 s
            Assert.Contains(OnServer(() => Sea.MinesIn(s.Scene).ToList()), m => m.Id == mine.Id);
            Assert.All(ships, ship => Assert.Equal(5000, ship.Hull));

            OnServer(() => ships[0].PlaceAt(mine.X + mine.TriggerRadius * 0.5f, mine.Z, 0));
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => ships[0].Hull) < 5000, Wait), "the contact mine did not go off");
            await Pump(client, 300);
            Assert.Equal(4900, OnServer(() => ships[0].Hull));
            Assert.Equal(4900, OnServer(() => ships[1].Hull));
            Assert.Equal(5000, OnServer(() => ships[2].Hull));
            Assert.DoesNotContain(OnServer(() => Sea.MinesIn(s.Scene).ToList()), m => m.Id == mine.Id);
            Assert.True(Count(log, "SeaEvent MineBlast") >= 1, "no MineBlast event");
        }
        finally
        {
            OnServer(() => { foreach (SeaNpcState ship in ships) Sea.Despawn(ship.Definition.Id); });
        }
    }

    /// <summary>A timed mine ignores a ship sitting on it until its fuse (DetonateTime) burns down, then hits for its damage
    /// (Enhanced Water Mines applied when laid).</summary>
    [Client070InstallFact]
    public async Task Timed_mine_waits_for_its_fuse()
    {
        (GameClient client, ClientSession s, List<string> _log) = await JoinAsync("minesfuse");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        MineDefinition time = SeaWeapons.Mine("IDName00004807")!;
        SeaNpcState? target = null;
        try
        {
            SeaMine mine = OnServer(() =>
            {
                (float x, float z) = s.Mover!.Now();
                target = PirateAt(s, 958_011, x - 70f, z);
                return Sea.LayMine(s.Scene, x - 70f, z, time, s.MineDamage(time), s.MineRadius(time), s, null);
            });
            Assert.Equal(0f, mine.TriggerRadius);
            Assert.True(mine.ExplodeAt - mine.ArmAt >= (time.FuseSeconds - SeaWeapons.ArmSeconds) * 1000L - 50, "the fuse is not DetonateTime");
            await Pump(client, 3000);
            Assert.Equal(5000, OnServer(() => target!.Hull));
            OnServer(() => mine.ExplodeAt = GameClock.TickCount64);
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => target!.Hull) < 5000, Wait), "the timed mine never went off");
            Assert.Equal(5000 - time.Damage, OnServer(() => target!.Hull));
        }
        finally
        {
            if (target != null) OnServer(() => Sea.Despawn(target.Definition.Id));
        }
    }

    /// <summary>Each broadside keeps its own reload clock and magazine (BBO 203 dlgAutoPlay +0x8f0 / +0x8f8 pairs, 0.70 the same
    /// S/NumCannonL|R, AmmoIndexL|R): a port volley leaves the starboard guns ready and their shot untouched.</summary>
    [Client070InstallFact]
    public async Task Broadsides_reload_and_spend_ammunition_independently()
    {
        (GameClient client, ClientSession s, List<string> _log) = await JoinAsync("minesides");
        using GameClient _ = client;
        client.Say("/exp SKILL_HAND 6000000");
        await Pump(client, 600);
        await ShipAsync(client, 1024003);
        MethodInfo bearing = typeof(ClientSession).GetMethod("RelativeBearing", BindingFlags.NonPublic | BindingFlags.Static)!;
        AmmunitionDefinition plain = Sea.Data.DefaultAmmunition;
        AmmunitionDefinition other = Sea.Data.Ammunition.First(a => a.Name != plain.Name);
        var ships = new List<SeaNpcState>();
        try
        {
            SeaNpcState OnBeam(double beam, int id)
            {
                (float x, float z) = s.Mover!.Now();
                int heading = s.Mover.HeadingNow();
                float a = Enumerable.Range(0, 360).Select(d => (float)(d * Math.PI / 180))
                    .OrderBy(r => Math.Abs((double)bearing.Invoke(null, [heading, MathF.Sin(r), MathF.Cos(r)])! - beam * 10)).First();
                SeaNpcState ship = PirateAt(s, id, x + MathF.Sin(a) * 25f, z + MathF.Cos(a) * 25f);
                ship.Target = s;
                ships.Add(ship);
                return ship;
            }
            (int leftBefore, int rightBefore) = (0, 0);
            long[] clock = OnServer(() =>
            {
                (float px, float pz) = s.Mover!.Now();
                s.MoveTo(px, pz);
                s.SetShipCannons(4, 4);
                s.AddAmmunition(plain.Name, 100);
                s.AddAmmunition(other.Name, 100);
                s.Character.AmmunitionLeft = plain.Name;
                s.Character.AmmunitionRight = other.Name;
                (leftBefore, rightBefore) = (s.Character.Ammunition![plain.Name], s.Character.Ammunition[other.Name]);
                s.SetAutoBattery(true);
                OnBeam(-90, 958_021);
                var ready = (long[])typeof(ClientSession).GetField("_seaReadyAt", Hidden)!.GetValue(s)!;
                ready[0] = ready[1] = 0;
                s.TickAutoBatteries();
                return ready;
            });
            (int left, int right) = OnServer(() => (s.Character.Ammunition![plain.Name], s.Character.Ammunition[other.Name]));
            _output.WriteLine($"after port: clocks {clock[0]} / {clock[1]}, shot {left} / {right}");
            Assert.True(clock[0] > SeaWorld.Now, "the port battery did not fire");
            Assert.Equal(0, clock[1]);
            Assert.True(left < leftBefore, "the port volley spent no port shot");
            Assert.Equal(rightBefore, right);

            // the starboard battery fires while the port one still reloads, from its own magazine
            long portReady = clock[0];
            OnServer(() => { OnBeam(90, 958_022); s.TickAutoBatteries(); });
            Assert.True(clock[1] > SeaWorld.Now, "the starboard battery did not fire while the port one reloaded");
            Assert.Equal(portReady, clock[0]);
            Assert.True(OnServer(() => s.Character.Ammunition![other.Name]) < rightBefore, "the starboard volley spent no starboard shot");
            Assert.Equal(left, OnServer(() => s.Character.Ammunition![plain.Name]));
        }
        finally
        {
            OnServer(() => { s.SetAutoBattery(false); foreach (SeaNpcState ship in ships) Sea.Despawn(ship.Definition.Id); });
        }
    }
}
