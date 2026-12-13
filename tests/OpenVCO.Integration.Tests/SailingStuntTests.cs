using OpenVCO.Client;
using OpenVCO.Client.World;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The Navigation stances (Alert US_ATTACK, Pursuit US_CHASE, Full speed US_SPEEDUP) as the 0.70 client draws them: the
/// property MarineStrategy (1 / 2 / 3, 0 = none) on the own ship and on the ship other players see. GameProj.dll reads it
/// in DSeaRole / DSeaPlayer / DSeaNPC and puts resource\models\jiebei / zhuiji / quansu.drm on the hull with a sound
/// (docs/special-skills.md "Sea stances").
/// </summary>
[Collection("server")]
public sealed class SailingStuntTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public SailingStuntTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (World.Sync) session = World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, Wait), "no session");
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not offshore");
        return (client, session!);
    }

    private static int Strategy(Entity? e) => e != null && e.Properties.TryGetValue("MarineStrategy", out object? v) && v != null ? Convert.ToInt32(v) : -1;

    private static void Learn(ClientSession s, string key, int level)
    {
        s.Character.UniqueSkills.RemoveAll(e => e.Key == key);
        s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
    }

    private static void Use(ClientSession s, string key)
    {
        s.SetSp(s.MaxSp);
        s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == key));
    }

    [Client070InstallFact]
    public async Task Sea_stances_set_MarineStrategy_on_the_own_ship_and_for_the_players_who_see_it()
    {
        (GameClient captain, ClientSession s) = await JoinAsync("stancecaptain");
        using GameClient _ = captain;
        (GameClient watcher, ClientSession w) = await JoinAsync("stancewatcher");
        using GameClient __ = watcher;
        int shipId;
        lock (World.Sync)
        {
            // both ships arrive at the same offshore entry point, in sight of each other
            shipId = s.ObjectId;
            s.GrantSkill("SKILL_NAVIGATE", 30);
            Learn(s, "US_ATTACK", 2);
            Learn(s, "US_CHASE", 2);
            Learn(s, "US_SPEEDUP", 2);
            // Speed Acceleration 4: Full speed at any sail, so the test does not depend on the ship's sail
            Learn(s, "WORK_USKILL_QHQS", 4);
        }
        Assert.True(await watcher.PumpUntilAsync(() => watcher.World.Find(shipId) != null, Wait), "the watcher does not see the captain's ship");
        Assert.Equal(0, Strategy(watcher.World.Find(shipId)));

        lock (World.Sync) Use(s, "US_SPEEDUP");
        Assert.True(await captain.PumpUntilAsync(() => Strategy(captain.World.Self) == ClientSession.SeaStanceFullSpeed, Wait), "own ship: no Full speed stance");
        Assert.True(await watcher.PumpUntilAsync(() => Strategy(watcher.World.Find(shipId)) == ClientSession.SeaStanceFullSpeed, Wait), "watcher: no Full speed stance");

        // Alert replaces Full speed (Suspend.ini: "otherwise the former state will be replaced")
        lock (World.Sync) Use(s, "US_ATTACK");
        Assert.True(await captain.PumpUntilAsync(() => Strategy(captain.World.Self) == ClientSession.SeaStanceGuard, Wait), "own ship: no Alert stance");
        Assert.True(await watcher.PumpUntilAsync(() => Strategy(watcher.World.Find(shipId)) == ClientSession.SeaStanceGuard, Wait), "watcher: no Alert stance");

        // A newcomer gets the stance with the ship's appearance
        (GameClient late, ClientSession _) = await JoinAsync("stancelate");
        using GameClient ___ = late;
        Assert.True(await late.PumpUntilAsync(() => Strategy(late.World.Find(shipId)) == ClientSession.SeaStanceGuard, Wait), "newcomer: no Alert stance on the ship");

        lock (World.Sync) s.ClearSeaStance();
        Assert.True(await captain.PumpUntilAsync(() => Strategy(captain.World.Self) == 0, Wait), "own ship: stance not cleared");
        Assert.True(await watcher.PumpUntilAsync(() => Strategy(watcher.World.Find(shipId)) == 0, Wait), "watcher: stance not cleared");
    }
}
