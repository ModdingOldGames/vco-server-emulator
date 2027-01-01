using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The profession outfits of the dungeon bosses (data/game/outfit-drops.json).</summary>
[Collection("server")]
public sealed class OutfitDropTests(ServerFixture fixture)
{
    private GameplayData Gameplay => GameplayData.For(fixture.Server!.Settings);

    /// <summary>The two that stand in several places since the monsters have BBO's numbers. The owner does not want loot lowered in return
    /// (coordinator 2027-01-01), so the chance stays; every other one stands once, and more places or a higher chance need a new decision.</summary>
    private static readonly Dictionary<(int Scene, string Monster), (int Places, int ChancePercent)> Several = new()
    {
        [(1508018, "Vampire Bat")] = (6, 2),
        [(1505999, "Pirate King")] = (7, 5),
    };

    private static List<MonsterDefinition> Standing(GameData data, OutfitDrop drop)
    {
        List<MonsterDefinition> there = data.Monsters.Values.Where(m => m.Scene == drop.Scene && m.Name == drop.Monster).ToList();
        if (!Several.TryGetValue((drop.Scene, drop.Monster), out (int Places, int ChancePercent) known)) Assert.Single(there);
        else Assert.Equal(known, (there.Count, drop.ChancePercent));
        return there;
    }

    [Client070InstallFact]
    public void Every_piece_exists_for_a_boss_that_stands_there()
    {
        GameData data = fixture.Server!.Context.Data;
        List<OutfitDrop> outfits = Gameplay.Outfits.Where(drop => ItemCatalog.NeedSex(drop.Items[0]) != null).ToList();
        Assert.Equal(4, outfits.Count);
        foreach (OutfitDrop drop in outfits)
        {
            Assert.All(Standing(data, drop), boss => Assert.Same(drop, Gameplay.OutfitsOf(boss)));
            Assert.InRange(drop.ChancePercent, 1, 5);   // far under the weapons there (20-30 %): the quests of Verne stay the main way
            foreach (string piece in drop.Items)
            {
                Assert.NotNull(ItemCatalog.NeedSex(piece));
                Assert.DoesNotContain("(Superior)", data.NameOf(piece));   // those are Verne's
                Assert.True(ItemCatalog.Number(piece, "AddDF") > 0, piece + " has no stats");
            }
            Assert.Equal(5, drop.For(female: false).Count);
            Assert.Equal(5, drop.For(female: true).Count);
            // a bot finds its own profession's piece only, and without a profession none
            foreach (int route in new[] { 1, 2, 3, 4, 5 }) Assert.Equal(route, ProfessionOutfits.RouteOf(Assert.Single(drop.For(true, route))));
            Assert.Empty(drop.For(false, 0));
        }
    }

    /// <summary>The off-hand blades two pirates leave: for everybody, and seldom.</summary>
    [Client070InstallFact]
    public void The_pirates_blades_exist_for_a_monster_that_stands_there()
    {
        GameData data = fixture.Server!.Context.Data;
        List<OutfitDrop> blades = Gameplay.Outfits.Where(drop => ItemCatalog.NeedSex(drop.Items[0]) == null).ToList();
        Assert.Equal(3, blades.Count);
        foreach (OutfitDrop drop in blades)
        {
            List<MonsterDefinition> pirates = Standing(data, drop);
            Assert.All(pirates, pirate => Assert.Same(drop, Gameplay.OutfitsOf(pirate)));
            Assert.InRange(drop.ChancePercent, 1, 5);
            Assert.All(drop.Items, blade => Assert.True(ClientSession.OneHandedBlade(blade), blade));
            Assert.All(drop.Items, blade => Assert.InRange(ItemCatalog.Number(blade, "NeedSkillLevel"), 1, pirates.Min(pirate => pirate.Level)));
            foreach (bool female in new[] { false, true }) Assert.Equal(drop.Items, drop.For(female, 0));
        }
    }

    [Client070InstallFact]
    public async Task A_kill_gives_a_piece_of_the_finders_sex_at_the_rate()
    {
        ServerContext context = fixture.Server!.Context;
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "outfitdrops", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("outfitdrops");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (context.World.Sync) session = context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals("outfitdrops", StringComparison.OrdinalIgnoreCase));
            return session != null && client.World.Self.MoveCount > 0;
        }, TimeSpan.FromSeconds(10)), "not in the world");
        lock (context.World.Sync)
        {
            ClientSession s = session!;
            int face = s.Character.Face, body = s.Character.Body;
            try
            {
                foreach (bool female in new[] { false, true })
                {
                    (s.Character.Face, s.Character.Body) = female ? (2, 2) : (1, 1);
                    Assert.Equal(female, s.IsFemale);
                    OutfitDrop drop = Gameplay.Outfits.Single(o => o.Monster == "Dragon Lizard");
                    MonsterDefinition boss = context.Data.Monsters.Values.Single(m => m.Scene == drop.Scene && m.Name == drop.Monster);
                    var found = Enumerable.Range(0, 20_000).SelectMany(_ => s.RollLoot(boss)).Select(l => l.Item).Where(drop.Items.Contains).ToList();
                    Assert.InRange(found.Count, 850, 1150);   // 5 % of 20,000, six standard deviations either way are 185
                    Assert.Equal(drop.For(female).Order(), found.Distinct().Order());
                }
            }
            finally { (s.Character.Face, s.Character.Body) = (face, body); }
        }
    }
}
