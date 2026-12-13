using System.Numerics;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Colony arrival (audit 107/108: the camera sat in a hut roof in Unity, in a wall in the original 0.70): a colony visit puts
/// the player on open walkable ground with headroom (<see cref="ClientSession.OpenArrival"/>, OpenVCO.Formats OpenGroundMap).
/// </summary>
[Collection("server")]
public sealed class ColonyArrivalTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public ColonyArrivalTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    [Client070InstallFact]
    public void Every_colony_scene_has_an_open_arrival_with_headroom()
    {
        ColonyRules rules = ColonyDirectory.Of(Context).Rules;
        int checkedScenes = 0;
        foreach (int scene in rules.Styles.SelectMany(style => style.Scenes).Distinct().Order())
        {
            OpenGroundMap? map = OpenGroundCache.Get(Context.Settings.ResourcePath, scene);
            if (map == null) continue;
            Vector3 old = Context.Data.Scenes.SpawnPoint(scene);
            (int ox, int oz) = map.Cell(old.X, old.Z);
            Vector3? open = map.Find(old.X, old.Z);
            Assert.True(open != null, $"scene {scene}: no open arrival");
            (int cx, int cz) = map.Cell(open!.Value.X, open.Value.Z);
            _output.WriteLine($"{scene}: old ({old.X:F1},{old.Z:F1}) overhead 6 m {map.Overhead(ox, oz, 6f):F1} -> ({open.Value.X:F1},{open.Value.Z:F1}) "
                + $"overhead 6 m {map.Overhead(cx, cz, 6f):F1}, 3 m {map.Overhead(cx, cz, 3f):F1}, {Vector2.Distance(new(old.X, old.Z), new(open.Value.X, open.Value.Z)):F1} m away");
            Assert.True(map.OpenAround(cx, cz, 2f), $"scene {scene}: arrival not on open ground");
            Assert.True(map.Overhead(cx, cz, 3f) <= 2.5f, $"scene {scene}: geometry over the arrival");
            checkedScenes++;
        }
        Assert.True(checkedScenes >= 12, $"only {checkedScenes} colony scenes with a walk patch");
    }

    [Client070InstallFact]
    public async Task A_colony_visit_arrives_on_open_ground()
    {
        GuildRules guildRules = Context.Data.Rules.Guild;
        (int level, int fee, bool supporters) = (guildRules.FounderSkillLevel, guildRules.CreationFee, guildRules.RequireSupporters);
        ColonyDirectory colonies = ColonyDirectory.Of(Context);
        try
        {
            guildRules.FounderSkillLevel = 1;
            guildRules.CreationFee = 1000;
            guildRules.RequireSupporters = false;
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itcolarrive", Password = "secret" });
            await client.JoinAsync("itcolarrive");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
            World world = Context.World;
            ClientSession Session() => world.Sessions.First(s => s.Name.Equals("itcolarrive", StringComparison.OrdinalIgnoreCase));
            lock (world.Sync)
            {
                Session().SetMoney(500_000);
                GuildDirectory.OfferCreation(Session(), 0);
            }
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
            client.Command("CreateCons ItArrivers 3 Test\u0003guild");
            Assert.True(await client.PumpUntilAsync(() => GuildDirectory.Find(Context, "ItArrivers") != null, TimeSpan.FromSeconds(10)), "guild not founded");
            ColonyRecord colony;
            lock (world.Sync)
            {
                GuildDirectory.Find(Context, "ItArrivers")!.Level = 5;
                Session().Character.CompletedQuests.Add(new VoyageCentury.Core.Persistence.QuestProgress { Id = colonies.Rules.Quest });
                Assert.True(Session().GiveItem(colonies.Rules.Cornerstone, 1));
                Assert.Contains("is founded", colonies.Found(Session(), 1, 0, "Arrival Haven"));
                colony = colonies.Find("Arrival Haven")!;
                Assert.Equal("", colonies.Visit(Session(), colony));
            }
            int scene = colonies.SceneOf(colony);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene, TimeSpan.FromSeconds(10)), "not in the colony");
            OpenGroundMap map = OpenGroundCache.Get(Context.Settings.ResourcePath, scene)!;
            (float x, float z) = OnServer(s => s.Mover!.Now());
            (int cx, int cz) = map.Cell(x, z);
            _output.WriteLine($"colony {scene}: arrival ({x:F1},{z:F1}) overhead {map.Overhead(cx, cz, 6f):F1}");
            Assert.True(map.OpenAround(cx, cz, 2f), "arrival not on open ground");
            Assert.True(map.Overhead(cx, cz, 3f) <= 2.5f, "arrival under a roof");
            Vector3 old = Context.Data.Scenes.SpawnPoint(scene);
            (int ox, int oz) = map.Cell(old.X, old.Z);
            Assert.True(map.Overhead(ox, oz, 3f) > 2.5f || (ox, oz) == (cx, cz), "the old spawn point was already open");

            T OnServer<T>(Func<ClientSession, T> f) { lock (world.Sync) return f(Session()); }
        }
        finally
        {
            (guildRules.FounderSkillLevel, guildRules.CreationFee, guildRules.RequireSupporters) = (level, fee, supporters);
        }
    }
}
