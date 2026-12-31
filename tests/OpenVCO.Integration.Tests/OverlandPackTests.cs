using System.Globalization;
using System.Reflection;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The pack animal on an expedition: the captain's own or a lent donkey (docs/design/packanimal.md 11).</summary>
public sealed partial class OverlandTests
{
    private const string PackPotion = "IDName00003637", PackFiller = "IDName00000276", PackFind = "OVR331", PackOwn = "OVR332";

    private static object? Call(ClientSession s, string method, params object[] with) => typeof(ClientSession).GetMethod(method, Any, with.Select(w => w.GetType()).ToArray())!.Invoke(s, with);

    private static List<string[]> Shown(Player p, List<string> scripts) => p.On(() => scripts.Where(t => t.StartsWith("scPackShow", StringComparison.Ordinal)).Select(t => t.Split('\b')).ToList());

    [ClientInstallFact]
    public async Task A_captain_without_an_animal_is_lent_a_donkey_that_stands_by_the_Packmaster_and_goes_home_with_him()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandpacka");
        var scripts = new List<string>();
        p.Client.ScriptReceived += m => { lock (server.Context.World.Sync) scripts.Add(m.Command + " " + m.Text); };
        await Begin(p, 5, "fight1");
        Assert.True(p.On(() => p.Session.Character.PackTrain is { Lent: true }), "nothing was lent");
        Assert.True(await p.Client.PumpUntilAsync(() => p.Heard.Any(h => h == "Pack Test lends you a donkey for the road. Your bag has a tab for what it carries."), Wait));
        Assert.True(await p.Client.PumpUntilAsync(() => Shown(p, scripts).Any(f => f.Length > 6 && f[6].Length > 0), Wait), "it does not stand at the stop: " + string.Join(" | ", scripts.Where(s => s.Contains("Pack"))));
        // it is seen with the simple packs, which give it no slots
        Assert.Equal(["OVR331", "OVR332", "OVR333"], Shown(p, scripts).Last(f => f.Length > 6)[3..6]);
        Assert.Equal(6, p.On(() => p.Session.PackFreeSlots));
        float[] at = [.. Shown(p, scripts).Last(f => f.Length > 6)[6].Split(',').Select(n => float.Parse(n, CultureInfo.InvariantCulture))];
        Assert.Equal(4, at.Length);
        float Off(float x, float z) => (float)Math.Sqrt((at[0] - x) * (at[0] - x) + (at[2] - z) * (at[2] - z));
        Assert.InRange(Off(2, -14), 1.5f, 2.5f);                                     // beside him
        Assert.True(Off(0, -14) > 2.5f, "it stands where people arrive");
        Assert.True(Off(2, -15.5f) > 1.5f, "it stands where one talks to him");      // he looks to -z
        Assert.True(Off(6, 9) > 15f && Off(0, 0) > 10f, "it stands in the fight");

        // the bag is open; a full bag's finds go on it, and with no room there either the Waymaster keeps them
        p.On(() =>
        {
            ClientSession s = p.Session;
            Assert.True(s.GiveItem(PackPotion, 3));
            int slot = s.Items.First(i => i.Value.Name == PackPotion).Key;
            Assert.True(s.PutOnAnimal(ViewId.BagItems, slot, 1, PackPotion));
            // a pack of his own on the lent donkey
            s.Character.PackTrain!.Worn[2] = new ItemStack { Name = PackOwn, Amount = 1 };
            Assert.Equal(10, s.PackFreeSlots + s.Character.PackTrain.Goods.Count);
            for (int i = 1; i <= s.BagCapacity; i++) s.Items.TryAdd(i, new ItemStack { Name = PackFiller, Wear = i });
            foreach (int view in new[] { ViewId.BagEquip }) for (int i = 1; i <= 200; i++) ((Dictionary<int, ItemStack>)Call(s, "OwnSlots", view)!).TryAdd(i, new ItemStack { Name = PackFiller, Wear = i });
            Call(s, "FindOverland", p.Live, PackFind, 1);
            Assert.True(s.Character.PackTrain!.Goods.Values.Any(i => i.Name == PackFind),
                "the find is not on the donkey");
            s.Character.PackTrain.LoadFinds = false;
            Call(s, "FindOverland", p.Live, PackFind, 1);
            Assert.Equal(1, s.Character.OverlandDone["test"].Kept[PackFind]);
        });

        // beaten: the donkey goes home, nothing it carried is lost
        int ann = PersonOf(p, "a");
        await Choose(p, ann, await Talk(p, ann), "Let them.", () => p.Live.Fight.Length > 0);
        MonsterDefinition foe = p.Live.Foes[0];
        p.On(() => Call(p.Session, "KnockedOutBy", foe));
        Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => p.Run == null && p.Session.Scene == 1024001), Wait), "he still lies there");
        p.On(() =>
        {
            Assert.Null(p.Session.Character.PackTrain);
            CharacterRecord c = p.Session.Character;
            Assert.Equal(1, c.Items.Values.Concat(c.Bags!.Values.SelectMany(b => b.Values)).Concat(c.Warehouse.Values).Count(i => i.Name == PackFind));
            Assert.Equal(1, c.Items.Values.Concat(c.Bags!.Values.SelectMany(b => b.Values)).Concat(c.Warehouse.Values).Count(i => i.Name == PackOwn));
            Assert.Equal(3, c.Items.Values.Concat(c.Warehouse.Values).Where(i => i.Name == PackPotion).Sum(i => i.Amount) - PotionsBefore);
        });
    }

    private const int PotionsBefore = 5; // every new captain has five

    [ClientInstallFact]
    public async Task His_own_animal_comes_along_and_stays_his_and_a_lent_one_survives_a_new_login()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using (Player p = await JoinAsync(server, "overlandpackb"))
        {
            p.On(() => p.Session.Character.PackTrain = new PackTrain { Owned = ["mule"], Active = "mule", Goods = { [1] = new ItemStack { Name = PackPotion, Amount = 2 } } });
            await Begin(p, 5);
            Assert.False(p.Session.Character.PackTrain!.Lent);
            p.On(() => p.Session.OverlandEnds("early", travel: true));
            Assert.Equal(2, p.Session.Character.PackTrain!.Goods[1].Amount);
            p.On(() => p.Session.Character.PackTrain = null);
            Assert.True(await p.Client.PumpUntilAsync(() => p.On(() => p.Session.InWorld && p.Session.Scene == 1024001), Wait));
            await Begin(p, 5);
            p.On(() => p.Session.Character.PackTrain!.Goods[1] = new ItemStack { Name = PackPotion, Amount = 4 });
        }
        for (int i = 0; i < 100 && server.Context.World.FindPlayer("overlandpackb") != null; i++) await Task.Delay(50);
        using (Player again = await JoinAsync(server, "overlandpackb"))
        {
            Assert.NotNull(again.Run);
            Assert.True(again.Session.Character.PackTrain is { Lent: true }, "the lent donkey is gone though the run goes on");
            Assert.Equal(4, again.Session.Character.PackTrain!.Goods[1].Amount);
        }
        // the run can no longer go on when he comes back: the donkey goes home at the door
        for (int i = 0; i < 100 && server.Context.World.FindPlayer("overlandpackb") != null; i++) await Task.Delay(50);
        lock (server.Context.World.Sync) server.Context.Accounts.FindCharacter("overlandpackb")!.Overland!.Trip = "a road that is gone";
        using Player last = await JoinAsync(server, "overlandpackb");
        Assert.Null(last.Run);
        Assert.Null(last.Session.Character.PackTrain);
        Assert.Equal(PotionsBefore + 4, last.Session.Items.Values.Concat(last.Session.Character.Warehouse.Values).Where(i => i.Name == PackPotion).Sum(i => i.Amount));
    }

    [ClientInstallFact]
    public async Task The_first_road_lends_nothing()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandpackc");
        p.On(() => Call(p.Session, "PackSetsOut", new OverlandTrip { Free = true }));
        Assert.Null(p.Session.Character.PackTrain);
    }

    /// <summary>One of our own animals among the people of a stop: the client hears its number and what it carries.</summary>
    [ClientInstallFact]
    public async Task An_animal_of_ours_stands_there_with_its_load()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandpackd");
        const int Bare = 899001, Loaded = 899002, Wild = 899003;
        p.On(() =>
        {
            Call(p.Session, "SendNpc", new NpcDefinition { Id = Bare, Model = 4998191, Name = "Donkey" });
            Call(p.Session, "SendNpc", new NpcDefinition { Id = Wild, Model = OwnAnimals.FirstWild, Name = "Hyena" });
            Call(p.Session, "SendNpc", new NpcDefinition { Id = Loaded, Model = 4998192, Name = "Mule", PackLoad = 3 });
        });
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.Entities.ContainsKey(Loaded), Wait), "the mule is not shown");
        Assert.Equal((4998191, 0), (p.Client.World.Entities[Bare].Model, p.Client.World.Entities[Bare].Int("PackLoad")));
        Assert.Equal((4998192, 3), (p.Client.World.Entities[Loaded].Model, p.Client.World.Entities[Loaded].Int("PackLoad")));
        // the client and the bots take a wild one for prey, a pack animal never
        Assert.Equal(EntityCategory.Monster, p.Client.World.Entities[Wild].Category);
        Assert.Equal(EntityCategory.Npc, p.Client.World.Entities[Loaded].Category);
    }

    /// <summary>The long-tailed macaque has no blow, no wound and no death: he is there to be looked at. No enemy has his model, the check of the
    /// expeditions refuses it, and captain, pet and bots find nothing to strike where he stands.</summary>
    [ClientInstallFact]
    public async Task Nobody_can_strike_the_macaque()
    {
        const int Macaque = 4998903, Him = 899004;
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        Assert.DoesNotContain(server.Context.Data.Monsters.Values, m => OwnAnimals.CannotFight(m.Model));
        foreach ((int model, bool fights) in new[] { (Macaque, false), (4998194, false), (4998196, true), (4998197, true), (4998904, true), (4998905, true) })
        {
            var stop = new OverlandStop { Key = "x", Kind = "fight", Fights = { ["f"] = new OverlandFight { Foes = [new OverlandFoe { Name = "Foe", Model = model, Place = "foe1" }] } } };
            Assert.Equal(fights, !OverlandCheckup.Of(stop).Any(w => w.Contains("cannot fight")));
        }
        using Player p = await JoinAsync(server, "overlandmacaque");
        p.On(() =>
        {
            (float x, float z) = p.Session.Mover!.Now();
            Call(p.Session, "SendNpc", new NpcDefinition { Id = Him, Model = Macaque, Name = "Macaque", X = x + 1, Z = z });
        });
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.Entities.ContainsKey(Him), Wait), "the macaque is not shown");
        // what the client, its Tab key and the bots take for prey
        Assert.Equal(EntityCategory.Npc, p.Client.World.Entities[Him].Category);
        Assert.DoesNotContain(p.Client.World.Monsters, m => m.Id == Him);
        p.Client.Attack(Him);
        p.Client.ForceAttack(Him);
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        p.On(() =>
        {
            Assert.NotEqual(Him, p.Session.CombatTarget);
            Assert.False(server.Context.Data.Monsters.ContainsKey(Him));
            Assert.True(p.Session.Hp > 0);
        });
        Assert.Equal(0, p.Client.World.Entities[Him].Int("Dead"));
    }

    /// <summary>A bull's horns reach 1.4 m ahead of its middle: it halts farther off than others and strikes from there. How far anybody reaches stays.</summary>
    [ClientInstallFact]
    public async Task A_bull_halts_with_its_horns_before_the_captain_and_strikes_from_there()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandbull");
        World world = server.Context.World;
        MethodInfo tick = typeof(World).GetMethod("TickMonsters", BindingFlags.Instance | BindingFlags.NonPublic)!;
        const int Hyena = OwnAnimals.FirstWild, Bull = 4998196, Buffalo = 4998197;
        p.On(() =>
        {
            ClientSession s = p.Session;
            float melee = server.Context.Data.Rules.Combat.MeleeReach;
            (float x, float z) = s.Mover!.Now();
            var walk = MonsterGround.Of(server.Context.Settings, s.Scene)?.Grid;
            (float X, float Z) from = Enumerable.Range(0, 24).Select(i => (X: x + 6 * MathF.Cos(i * MathF.PI / 12), Z: z + 6 * MathF.Sin(i * MathF.PI / 12)))
                .First(q => walk == null || walk.IsWalkable(q.X, q.Z) && walk.LineOfSight(q.X, q.Z, x, z));
            foreach ((int model, float halt) in new[] { (Hyena, melee * 0.6f), (Bull, OwnAnimals.BullHalt), (Buffalo, OwnAnimals.BuffaloHalt) })
            {
                var foe = new MonsterDefinition { Id = 899_500_000 + model % 1000, Scene = s.Scene, OnlyCopy = s.Copy, Model = model, Name = "Foe", Level = 1, Hp = 100, Attack = 1, X = from.X, Z = from.Z };
                server.Context.Data.Monsters[foe.Id] = foe;
                MonsterState state = world.Monster(foe, s.Copy);
                (state.Target, state.NextAttackAt) = (s, long.MaxValue);
                for (int i = 0; i < 6; i++)
                {
                    state.WalkingUntil = 0;
                    tick.Invoke(world, null);
                }
                state.WalkingUntil = 0;
                float off = MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z));
                Assert.InRange(off, halt - 0.05f, halt + 0.05f);
                state.NextAttackAt = 0;
                tick.Invoke(world, null);
                Assert.True(state.NextAttackAt > 0, $"{model} does not strike from {off} m");
                world.ForgetMonster(foe.Id);
                server.Context.Data.Monsters.Remove(foe.Id);
            }
        });
        // one with a short reach of its own still halts within it
        Assert.InRange(World.HaltGap(new MonsterDefinition { Model = Bull, Reach = 1.5f }, new CombatRuleSet()), 1.2f, 1.45f);
    }
}
