using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ship armour wears by the hull damage that reaches the ship (player report 2026-12-25 "the ship armor needs durability
/// decrease when its hit or shot"; Fandom Ship Armor "proportional to damage received"): broadsides, rams, mines and fire,
/// from players and NPC ships alike, never from a boarding party. Warned at 25 % and 10 %, it breaks apart and is lost at 0
/// (owner's decision 2026-12-25); armour from before the rule starts full, and a fitted armour at 0 never vanishes at login.
/// </summary>
[Collection("server")]
public sealed class ShipArmourWearTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string PlainArmour = "IDName00004052";
    private const string ReinforcedArmour = "IDName00004060";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _log = new();

    public ShipArmourWearTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private SeaWorld Sea => SeaWorld.Of(Context);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        _log[client] = log;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(string account)
    {
        string name = Name(account);
        for (int tries = 0; ; tries++)
        {
            ClientSession? session = OnServer(() => Context.World.Sessions.FirstOrDefault(s => s.Name == name && s.InWorld));
            if (session != null) return session;
            if (tries > 40) throw new InvalidOperationException($"no session for {name}");
            Thread.Sleep(50);
        }
    }

    private T OnServer<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private int Count(GameClient client, string fragment)
    {
        lock (_log[client]) return _log[client].Count(text => text.Contains(fragment, StringComparison.Ordinal));
    }

    /// <summary>The session of a client that was closed has left the world (it saved on the way out).</summary>
    private async Task GoneAsync(string account)
    {
        string name = Name(account);
        for (int tries = 0; tries < 100 && OnServer(() => Context.World.Sessions.Any(s => s.Name == name)); tries++) await Task.Delay(50);
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    private SeaNpcState SpawnPirate(ClientSession session, int id)
    {
        (float x, float z) = session.Mover!.Now();
        NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, session.Scene, atSea: true);
        (float px, float pz) = (x + 60f, z);
        for (int k = 0; k < 32; k++)
        {
            double angle = Math.PI * 2 * k / 32;
            float cx = x + (float)Math.Sin(angle) * 60f, cz = z + (float)Math.Cos(angle) * 60f;
            if (grid == null || grid.IsWalkable(cx, cz))
            {
                (px, pz) = (cx, cz);
                break;
            }
        }
        SeaNpcDefinition definition = SeaContent.Pirate(Sea.Combat, id, session.Scene, "Test", 1, "Raiding", px, pz);
        definition.RespawnSeconds = 0;
        definition.Transient = true;
        return Sea.Spawn(definition);
    }

    /// <summary>Fits a fresh copy straight into cell 1 (fitting itself is a port action, ShipFittingTests).</summary>
    private static ItemStack Fit(ClientSession s, string name, int wear = 0)
    {
        var armour = new ItemStack { Name = name, Amount = 1, Wear = wear };
        s.Character.ShipArmour = armour;
        s.Character.ShipArmourWearVersion = 1;
        return armour;
    }

    private static int? ClientDurability(GameClient client)
        => client.World.Views.TryGetValue(SeaPackets.ShipEquipmentView, out var view) && view.Items.TryGetValue(ClientSession.ArmourSlot, out var item)
            && item.TryGetValue("DFG", out object? dfg) ? Convert.ToInt32(dfg) : null;

    [ClientInstallFact]
    public async Task Every_blow_that_reaches_the_ship_wears_the_armour_by_a_share_of_its_hull_damage()
    {
        using GameClient captain = await JoinAsync("armourwear");
        using GameClient foe = await JoinAsync("armourfoe");
        await ShipAsync(captain, 1024003);
        await ShipAsync(foe, 1024003);
        ClientSession s = Session("armourwear"), enemy = Session("armourfoe");
        SeaNpcState pirate = OnServer(() => SpawnPirate(s, 958_301));
        int percent = OnServer(() => ShipCatalog.Load(Context.Settings).Rules.ArmourWearPercentOfHull);
        Assert.Equal(20, percent);
        // the share of every blow so far; the fraction of a point carries over to the next blow
        int taken = 0;
        int Points(int hull) => (taken += hull) * percent / 100;
        try
        {
            int max = OnServer(() =>
            {
                ItemStack armour = Fit(s, PlainArmour);
                s.SetShipHull(s.ShipHullMax);
                return ClientSession.MaxDurability(armour);
            });
            // an NPC's ram
            int lost = OnServer(() =>
            {
                s.TakeSeaNpcBlow(pirate, 100, 0, 0, "test ram");
                return s.Character.ShipArmour!.Wear;
            });
            Assert.Equal(20, lost);
            Assert.Equal(20, Points(100));
            // a boarding party does not touch the plates
            Assert.Equal(lost, OnServer(() =>
            {
                s.SetSailors(20, 0);
                s.TakeSeaNpcBlow(pirate, 0, 0, 1, "test boarding", boarding: true);
                return s.Character.ShipArmour!.Wear;
            }));
            // an NPC's mine
            int mineHull = OnServer(() => s.MineTaken(60));
            lost = Points(mineHull);
            Assert.Equal(lost, OnServer(() =>
            {
                s.TakeMine(new SeaMine { Damage = 60, NpcOwner = pirate });
                return s.Character.ShipArmour!.Wear;
            }));
            // another captain's broadside (and his ram, mine or fire: the same TakeShipDamage)
            lost = Points(40);
            Assert.Equal(lost, OnServer(() =>
            {
                s.TakeShipDamage(enemy, 1, 4, 2, 40, 0, 0, 0f, 0f);
                return s.Character.ShipArmour!.Wear;
            }));
            // his boarding party does not
            Assert.Equal(lost, OnServer(() =>
            {
                s.TakeShipDamage(enemy, 0, 0, 1, 0, 0, 1, 0f, 0f, wearsArmour: false);
                return s.Character.ShipArmour!.Wear;
            }));
            // the Ship Property cell shows the new durability at once
            Assert.True(await captain.PumpUntilAsync(() => ClientDurability(captain) == max - lost, Wait),
                $"cell 1 shows {ClientDurability(captain)}, not {max - lost}");
            _output.WriteLine($"ram 100, mine {mineHull}, broadside 40: {taken} hull taken, {lost} points, {max - lost}/{max} left");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(pirate.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task Armour_warns_at_a_quarter_and_a_tenth_then_breaks_apart_once_and_is_lost()
    {
        using GameClient captain = await JoinAsync("armourbreak");
        await ShipAsync(captain, 1024003);
        ClientSession s = Session("armourbreak");
        SeaNpcState pirate = OnServer(() => SpawnPirate(s, 958_302));
        try
        {
            int max = OnServer(() =>
            {
                ItemStack armour = Fit(s, PlainArmour);
                s.SetShipHull(s.ShipHullMax);
                return ClientSession.MaxDurability(armour);
            });
            // just above 25 %: one blow crosses it, the next one crosses 10 %
            OnServer(() =>
            {
                s.Character.ShipArmour!.Wear = max - max / 4 - 1;
                s.TakeSeaNpcBlow(pirate, 10, 0, 0, "test ram");
                return 0;
            });
            Assert.True(await captain.PumpUntilAsync(() => Count(captain, "is down to 25 % durability") == 1, Wait), "no warning at 25 %");
            OnServer(() =>
            {
                s.Character.ShipArmour!.Wear = max - max / 10 - 1;
                s.TakeSeaNpcBlow(pirate, 10, 0, 0, "test ram");
                return 0;
            });
            Assert.True(await captain.PumpUntilAsync(() => Count(captain, "is down to 10 % durability") == 1, Wait), "no warning at 10 %");
            Assert.True(OnServer(() => s.ArmourHullReduction) > 0, "a worn but whole armour stopped protecting");

            // several blows land in the same moment: the armour breaks apart once
            int bag = OnServer(() => s.Items.Values.Count(i => i.Name == PlainArmour) + s.Bags[ViewId.ShipEquip].Values.Count(i => i.Name == PlainArmour));
            OnServer(() =>
            {
                s.Character.ShipArmour!.Wear = max - 2;
                for (int blow = 0; blow < 3; blow++) s.TakeSeaNpcBlow(pirate, 30, 0, 0, "test ram");
                return 0;
            });
            Assert.Null(OnServer(() => s.Character.ShipArmour));
            Assert.Equal((0, 0, 0), OnServer(() => (s.ArmourHullReduction, s.ArmourSailReduction, s.ArmourRamReduction)));
            Assert.Equal(bag, OnServer(() => s.Items.Values.Count(i => i.Name == PlainArmour) + s.Bags[ViewId.ShipEquip].Values.Count(i => i.Name == PlainArmour)));
            Assert.True(await captain.PumpUntilAsync(() => Count(captain, "has broken apart under the blows and is lost") == 1, Wait), "no break message");
            await Pump(captain, 600);
            Assert.Equal(1, Count(captain, "has broken apart under the blows and is lost"));
            Assert.Null(ClientDurability(captain));
            Assert.False(captain.World.Views[SeaPackets.ShipEquipmentView].Items.ContainsKey(ClientSession.ArmourSlot), "cell 1 still shows the armour");

            // the blow that breaks it also sinks the ship: both happen, once
            OnServer(() =>
            {
                Fit(s, PlainArmour, max - 1);
                s.TakeSeaNpcBlow(pirate, s.ShipHull + 1, 0, 0, "test ram");
                return 0;
            });
            Assert.Null(OnServer(() => s.Character.ShipArmour));
            Assert.True(OnServer(() => s.SeaSunk), "the ship did not go down");
            Assert.True(await captain.PumpUntilAsync(() => Count(captain, "has broken apart under the blows and is lost") == 2, Wait), "no break message at the sinking");
        }
        finally
        {
            OnServer(() => { Sea.Despawn(pirate.Definition.Id); return 0; });
        }
    }

    [ClientInstallFact]
    public async Task A_broken_armour_stays_lost_after_logout_and_old_armour_starts_full()
    {
        int max;
        using (GameClient captain = await JoinAsync("armourlogout"))
        {
            await ShipAsync(captain, 1024003);
            ClientSession s = Session("armourlogout");
            SeaNpcState pirate = OnServer(() => SpawnPirate(s, 958_303));
            max = OnServer(() => ClientSession.MaxDurability(Fit(s, PlainArmour)));
            OnServer(() =>
            {
                s.Character.ShipArmour!.Wear = max - 1;
                s.TakeSeaNpcBlow(pirate, 10, 0, 0, "test ram");
                Sea.Despawn(pirate.Definition.Id);
                return 0;
            });
        }
        // logged out the moment it broke: it is still gone
        await GoneAsync("armourlogout");
        using (GameClient again = await JoinAsync("armourlogout"))
        {
            ClientSession s = Session("armourlogout");
            Assert.Null(OnServer(() => s.Character.ShipArmour));
        }

        // a save from before the rule: the fitted and the carried armour start full, once
        using (GameClient old = await JoinAsync("armourold"))
        {
            ClientSession s = Session("armourold");
            OnServer(() =>
            {
                Fit(s, PlainArmour, max);
                s.Character.ShipArmourWearVersion = 0;
                s.Character.Warehouse[90] = new ItemStack { Name = ReinforcedArmour, Amount = 1, Wear = 4000 };
                return 0;
            });
        }
        await GoneAsync("armourold");
        using (GameClient old = await JoinAsync("armourold"))
        {
            ClientSession s = Session("armourold");
            Assert.Equal((max, 1, 0), OnServer(() => (ClientSession.Durability(s.Character.ShipArmour!), s.Character.ShipArmourWearVersion,
                s.Character.Warehouse[90].Wear)));
            // later a fitted armour found at 0 (any path) keeps its last point and a warning, never vanishes
            OnServer(() => { s.Character.ShipArmour!.Wear = max; return 0; });
        }
        await GoneAsync("armourold");
        using (GameClient later = await JoinAsync("armourold"))
        {
            ClientSession s = Session("armourold");
            await ShipAsync(later, 1024003);
            Assert.Equal(1, OnServer(() => ClientSession.Durability(s.Character.ShipArmour!)));
            Assert.True(await later.PumpUntilAsync(() => Count(later, "is about to break apart") >= 1, Wait), "no warning for the armour at 0");
        }
    }

    /// <summary>The worst fights (a boss ship, a quest fleet, three pirates, a long PvP battle with combat repairs) take at most
    /// a third of a set; a blow that passes both warning marks tells both.</summary>
    [ClientInstallFact]
    public async Task No_single_fight_destroys_a_whole_set_and_both_warnings_show()
    {
        using GameClient captain = await JoinAsync("armourboss");
        await ShipAsync(captain, 1024003);
        ClientSession s = Session("armourboss");
        int max = OnServer(() => ClientSession.MaxDurability(Fit(s, ReinforcedArmour)));
        // five hulls' worth of damage in one fight (a tier-5 hull is 7,660): a fifth of it would be 7,660 points, more than the set
        int left = OnServer(() =>
        {
            for (int blow = 0; blow < 50; blow++) s.WearArmour(766);
            return ClientSession.Durability(s.Character.ShipArmour!);
        });
        _output.WriteLine($"after the worst fight: {left}/{max}");
        Assert.Equal(max - max * 33 / 100, left);

        // a new fight (the battle gap passed): one blow worth a fifth of the set passes both marks, and both are told
        OnServer(() =>
        {
            s.Character.ShipArmour!.Wear = max - max * 26 / 100;
            s.ForgetArmourBattle();
            s.WearArmour(max);
            return 0;
        });
        Assert.True(await captain.PumpUntilAsync(() => Count(captain, "is down to 25 % durability") == 1 && Count(captain, "is down to 10 % durability") == 1, Wait),
            "one of the two warnings was skipped");
    }

    [ClientInstallFact]
    public async Task The_shipyard_mends_the_armour_with_the_hull_for_at_most_half_its_price()
    {
        using GameClient captain = await JoinAsync("armouryard");
        ClientSession s = Session("armouryard");
        int max = OnServer(() => ClientSession.MaxDurability(Fit(s, PlainArmour)));
        Assert.Equal(1385, max);
        // the level-1 plates cost 1,300 new: a full repair is 650 silver, not 2 x 1,385
        Assert.Equal((650, max, 1300), OnServer(() =>
        {
            s.Character.ShipArmour!.Wear = max;
            return (s.ShipArmourRepairCost, s.ShipArmWear, ShipFittingTables.Armour(PlainArmour)!.Price);
        }));
        // level 5 plates (245,000 new): 2 silver a point, well under the cap
        Assert.Equal(2000, OnServer(() => { Fit(s, ReinforcedArmour, 1000); return s.ShipArmourRepairCost; }));
        // the yard mends it with the hull (free for the starter ship, FreeServiceTier)
        OnServer(() => { s.SetShipHull(s.ShipHullMax - 10); s.RepairShipHull(); return 0; });
        Assert.Equal(0, OnServer(() => s.Character.ShipArmour!.Wear));
        await Pump(captain);
    }

    /// <summary>The pacing table for the coordinator (docs/values/sea.csv rows ArmourWear*): battles a set lasts against
    /// pirates of its own rank, by the share-of-damage rule and by the old one-point-a-ball rule, and what it costs to mend.
    /// One battle = sinking one pirate of that rank with an equal broadside (the captain takes as many volleys as he fires).</summary>
    [ClientInstallFact]
    public void A_set_lasts_many_battles_at_its_level_and_mending_it_is_a_modest_cost()
    {
        FleetRules rules = ShipCatalog.Load(Context.Settings).Rules;
        foreach (int level in new[] { 1, 5, 10 })
        {
            ShipArmourRow row = ShipFittingTables.Armours.First(a => a.Family == 0 && a.Level == level);
            SeaNpcDefinition pirate = SeaContent.Pirate(Sea.Combat, 958_399, 1024003, "Test", level, "Raiding", 0f, 0f);
            CannonDefinition cannon = Sea.CannonOf(pirate);
            AmmunitionDefinition ball = Sea.Data.FindAmmunition(pirate.Ammunition) ?? Sea.Data.DefaultAmmunition;
            double hits = Math.Max(1, pirate.Cannons) * pirate.HitPercent / 100.0;
            double raw = hits * cannon.Attack * ball.Hull;
            double taken = Math.Max(hits, raw - row.Hull);
            double volleys = pirate.Hull / Math.Max(1.0, raw);
            double shareWear = volleys * taken * rules.ArmourWearPercentOfHull / 100.0;
            double ballWear = volleys * hits;
            double battles = row.Durability / shareWear;
            double perPoint = Math.Min(rules.RepairPricePerPoint, (double)row.Price * rules.ArmourRepairPricePercent / 100.0 / row.Durability);
            _output.WriteLine(FormattableString.Invariant(
                $"Lv {level} vs {pirate.Name} (hull {pirate.Hull}): {volleys:F1} volleys, {taken * volleys:F0} hull taken; share rule {battles:F0} battles, one-a-ball {row.Durability / ballWear:F0}; repair a battle {shareWear * perPoint:F0}, full {row.Durability * perPoint:F0}, new {row.Price}"));
            Assert.InRange(battles, 10, 60);
            Assert.True(row.Durability * perPoint <= row.Price / 2.0 + 1, $"a full repair of level {level} costs more than half a new set");
        }
    }
}
