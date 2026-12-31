using System.Reflection;
using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The switches of the Control Panel, page Game Functions: team invitations, trade requests, the automatic counter-attack.</summary>
[Collection("server")]
public sealed class PanelSwitchTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private World World => fixture.Server!.Context.World;

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        lock (World.Sync) return (client, World.Sessions.Single(s => s.Name == account));
    }

    private static PlayerAutopilot Pilot(GameClient client) => new(client, WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))), TestEnvironment.ClientPath);

    [ClientInstallFact]
    public async Task The_players_choice_reaches_the_server_and_refuses_or_admits_others()
    {
        var (client, me) = await JoinAsync("panelswitch");
        var (other, asker) = await JoinAsync("panelasker");
        using var one = client;
        using var two = other;
        using PlayerAutopilot pilot = Pilot(client);
        bool allow = false;
        pilot.Helpers.Allows = () => (allow, allow);
        bool Tick(bool until) { pilot.Tick(); return until; }

        Assert.True(await client.PumpUntilAsync(() => Tick(!me.TeamEnabled && !me.ExchangeEnabled), Wait), "still open to requests");
        lock (World.Sync) TeamDirectory.Invite(asker, me.Name);
        lock (World.Sync) Assert.Null(me.TeamInviter);
        // it stays so, however often the helper looks
        await client.PumpUntilAsync(() => Tick(false), TimeSpan.FromSeconds(7));
        Assert.False(me.TeamEnabled || me.ExchangeEnabled);

        allow = true;
        Assert.True(await client.PumpUntilAsync(() => Tick(me.TeamEnabled && me.ExchangeEnabled), Wait), "still closed");
        lock (World.Sync) TeamDirectory.Invite(asker, me.Name);
        lock (World.Sync) Assert.Same(asker, me.TeamInviter);

        Assert.False(me.RetortEnabled);
        pilot.Profile.PassiveAttack = true;
        Assert.True(await client.PumpUntilAsync(() => Tick(me.RetortEnabled), Wait), "no counter-attack");
    }

    [ClientInstallFact]
    public async Task An_idle_captain_strikes_back_and_a_busy_one_does_not()
    {
        var (client, me) = await JoinAsync("panelretort");
        using var one = client;
        NpcDefinition npc = fixture.Server!.Context.Data.Npcs.Values.First(n => n.Scene == 1024001);
        client.Say(FormattableString.Invariant($"/devstate scene=1024001 pos={npc.X},{npc.Z}"));
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001, Wait));
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        lock (World.Sync)
        {
            var (standX, standZ) = me.Mover!.Now();
            var foe = new MonsterDefinition { Id = 990031, X = standX + 1f, Z = standZ, Scene = me.Scene, Name = "Test Elk", Hp = 100000, Attack = 1, Hit = 5000 };
            var guard = new MonsterDefinition { Id = 990032, X = standX + 1f, Z = standZ, Scene = me.Scene, Name = "Test Guard", Hp = 100000, Attack = 1, Hit = 5000, Guard = true };
            int Struck(MonsterDefinition by)
            {
                var (x, z) = me.Mover!.Now();
                me.TakeMonsterHit(by, new MonsterState { X = x + 1f, Z = z, Hp = 100000 });
                int target = me.AutoAttackTarget;
                me.StopAutoAttack();
                return target;
            }

            Assert.True(me.StandsIdle, "not idle after the arrival");
            Assert.Equal(0, Struck(foe));
            me.SwitchRetort();
            Assert.Equal(foe.Id, Struck(foe));
            Assert.Equal(0, Struck(guard));

            me.TalkingTo = npc.Id;
            Assert.Equal(0, Struck(foe));
            me.TalkingTo = 0;

            var spot = typeof(ClientSession).GetField("_autoGather", BindingFlags.NonPublic | BindingFlags.Instance)!;
            spot.SetValue(me, me.GatherSpots[0]);
            Assert.Equal(0, Struck(foe));
            spot.SetValue(me, null);
            Assert.Equal(foe.Id, Struck(foe));

            var (px, pz) = me.Mover!.Now();
            me.MoveTo(px + 6f, pz);
            Assert.False(me.StandsIdle);
            Assert.Equal(0, Struck(foe));
            me.SwitchRetort();
        }
    }
}
