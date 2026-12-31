using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// rc10 owner decisions (2026-12-19): every land instance can be entered alone (no team needed; a team still shares one copy),
/// there is no daily entry limit, and a Leave button on every instance floor (the sea battlefield's HUD button, CanLeaveGroup /
/// LeaveGroup) takes the player back outside to the instance's portal, refused during combat. The floor bosses' Rare Gold
/// falls to a lone captain too since 2026-12-30, once in a copy's lifetime.
/// </summary>
[Collection("server")]
public sealed class InstanceSoloLeaveTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly Dictionary<GameClient, List<string>> _log = [];

    public InstanceSoloLeaveTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        client.ScriptReceived += message =>
        {
            if (message.Text.StartsWith("CanLeaveGroup", StringComparison.Ordinal)) lock (log) log.Add(message.Text);
        };
        _log[client] = log;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private string? Last(GameClient client, string prefix)
    {
        List<string> log = _log[client];
        lock (log) return log.LastOrDefault(line => line.StartsWith(prefix, StringComparison.Ordinal));
    }

    private bool Said(GameClient client, string text)
    {
        List<string> log = _log[client];
        lock (log) return log.Any(line => line.Contains(text, StringComparison.Ordinal));
    }

    private ClientSession Session(GameClient client)
        => Context.World.Sessions.Last(s => s.InWorld && s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase));

    [Client070InstallFact]
    public async Task Every_land_instance_opens_for_a_lone_player_without_a_daily_limit()
    {
        using GameClient a = await JoinAsync("itsoloentry");
        var instances = InstanceDirectory.Of(Context);
        ClientSession player;
        lock (Context.World.Sync) player = Session(a);
        foreach (InstanceDefinition definition in instances.Data.Instances)
        {
            if (definition.Skill.Length > 0)
            {
                a.Say($"/skill {definition.Skill} {definition.MinLevel}");
                Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return player.SkillLevel(definition.Skill) >= definition.MinLevel; }, Wait),
                    $"{definition.Skill} not raised");
            }
            Assert.False(definition.TeamRequired, definition.Key);
            Assert.Equal(0, definition.DailyEntries);
            lock (Context.World.Sync)
            {
                Assert.Null(player.Team);
                player.SetVocationLevel(Math.Max(1, definition.MinLevel));
                // four runs in a row: no team, no daily limit; the ticket (where there is one) is still used up each time
                for (int run = 0; run < 4; run++)
                {
                    if (definition.EntryItem.Length > 0) Assert.True(player.GiveItem(definition.EntryItem, 1));
                    Assert.True(instances.Admit(player, definition.Floors[0], definition.Key), $"{definition.Key} run {run + 1} refused alone");
                    if (definition.EntryItem.Length > 0 && definition.ConsumeEntryItem) Assert.Equal(0, player.OwnedAnywhereOf(definition.EntryItem));
                    foreach (InstanceCopy copy in instances.Copies.Where(c => c.Definition == definition && c.Owner == player.Name).ToList())
                        instances.Close(copy, "");
                }
                // without the ticket a ticketed instance is still refused, and the level window still holds
                if (definition.EntryItem.Length > 0) Assert.False(instances.Admit(player, definition.Floors[0], definition.Key), definition.Key + " without its ticket");
                if (definition.MaxLevel > 0)
                {
                    player.SetVocationLevel(definition.MaxLevel + 1);
                    Assert.False(instances.Admit(player, definition.Floors[0], definition.Key), definition.Key + " over its level window");
                }
            }
        }
    }

    [Client070InstallFact]
    public async Task The_Leave_button_takes_a_lone_player_out_to_the_portal_from_any_floor_but_not_in_combat()
    {
        using GameClient a = await JoinAsync("itsololeave");
        var instances = InstanceDirectory.Of(Context);
        InstanceDefinition crete = instances.Data.Find("crete")!;
        SceneLink portal = SceneLinks.Load(Context.Settings).Links.Single(l => l.Instance == "crete");
        ClientSession player;
        lock (Context.World.Sync)
        {
            player = Session(a);
            player.SetVocationLevel(20);
            Assert.True(instances.Admit(player, crete.Floors[0], crete.Key), "a lone player was refused");
            player.Travel(crete.Floors[0], new System.Numerics.Vector3(portal.TargetX, portal.TargetY, portal.TargetZ));
        }
        int copy = 0;
        try
        {
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return player.Copy != 0 && player.Scene == crete.Floors[0]; }, Wait), "not in a copy");
            Assert.True(await a.PumpUntilAsync(() => Last(a, "CanLeaveGroup") == "CanLeaveGroup 1", Wait), $"leave button: {Last(a, "CanLeaveGroup")}");
            lock (Context.World.Sync)
            {
                copy = player.Copy;
                // the deepest floor of the same copy (the way on is not the point here)
                player.Travel(crete.Floors[^1]);
            }
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return player.Scene == crete.Floors[^1] && player.Copy == copy; }, Wait), "not on the last floor");
            // in combat: greyed, and the click is refused with the reason
            lock (Context.World.Sync) player.MarkAttacked();
            Assert.True(await a.PumpUntilAsync(() => Last(a, "CanLeaveGroup") == "CanLeaveGroup -1", Wait), $"leave button not greyed: {Last(a, "CanLeaveGroup")}");
            a.Command("LeaveGroup");
            Assert.True(await a.PumpUntilAsync(() => Said(a, ClientSession.InstanceLeaveCombatText), Wait), "no combat refusal");
            lock (Context.World.Sync)
            {
                Assert.Equal(crete.Floors[^1], player.Scene);
                Assert.Equal(copy, player.Copy);
                player.ResetSceneState();
            }
            Assert.True(await a.PumpUntilAsync(() => Last(a, "CanLeaveGroup") == "CanLeaveGroup 1", Wait), $"leave button not back: {Last(a, "CanLeaveGroup")}");
            // out of combat: back outside at the portal, out of the copy
            a.Command("LeaveGroup");
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return player.Scene == crete.Entry && player.InWorld; }, Wait), "still inside");
            lock (Context.World.Sync) Assert.Equal(0, player.Copy);
            Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == crete.Entry && portal.DistanceTo(a.World.Self.X, a.World.Self.Z) < 6f, Wait),
                $"put out {portal.DistanceTo(a.World.Self.X, a.World.Self.Z):0} m from the portal");
            Assert.Equal("CanLeaveGroup 0", Last(a, "CanLeaveGroup"));
        }
        finally
        {
            lock (Context.World.Sync)
            {
                if (instances.Copy(copy) is { } open) instances.Age(open, crete.LifetimeMinutes + 10);
                instances.Tick();
            }
        }
    }

    [Client070InstallFact]
    public async Task A_lone_player_gets_one_roll_for_rare_gold_in_a_copys_lifetime()
    {
        using GameClient a = await JoinAsync("itsolonogold");
        var instances = InstanceDirectory.Of(Context);
        InstanceDefinition crete = instances.Data.Find("crete")!;
        string gold = Assert.Single(crete.FloorBossLoot).Item;
        using GameClient b = await JoinAsync("itsologoldmate");
        PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        PropertyInfo copyProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Copy))!;
        PropertyInfo sceneProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Scene))!;
        ClientSession player, mate;
        int home;
        lock (Context.World.Sync)
        {
            player = Session(a);
            mate = Session(b);
            home = mate.Scene;
            player.SetVocationLevel(20);
            Assert.True(instances.Admit(player, crete.Floors[0], crete.Key));
            player.Travel(crete.Floors[0]);
        }
        try
        {
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return player.Copy != 0; }, Wait), "not in a copy");
            lock (Context.World.Sync)
            {
                MonsterDefinition boss = instances.BossOf(crete.Floors[0])!;
                Dictionary<string, DateTime> at = player.Character.FloorBossLootAt;
                bool Gold(ClientSession who) => who.RollLoot(boss).Any(d => d.Item == gold);
                // a first floor boss each time: 20 % of 400
                Assert.InRange(Enumerable.Range(0, 400).Count(_ => { at.Clear(); return Gold(player); }), 30, 160);
                // the one roll is spent, whatever it gave; the save holds it, so a new copy or a new login changes nothing
                DateTime spent = at[crete.Key];
                Assert.Equal(0, Enumerable.Range(0, 400).Count(_ => Gold(player)));
                Assert.Equal(spent, at[crete.Key]);
                // another instance has its own time, and after a copy's lifetime the next visit counts
                Assert.False(at.ContainsKey("mallorca"));
                Assert.Contains(Enumerable.Range(0, 400), _ => { at[crete.Key] = GameClock.UtcNow.AddMinutes(-crete.LifetimeMinutes); return Gold(player); });
                // a companion fetched for the last blow makes no team, one who shared the visit does
                InstanceCopy copy = instances.Copy(player.Copy)!;
                var team = new Team(995, player);
                team.Members.Add(mate);
                teamProperty.SetValue(player, team);
                teamProperty.SetValue(mate, team);
                copyProperty.SetValue(mate, copy.Id);
                sceneProperty.SetValue(mate, player.Scene);
                copy.Present[player.Name] = 600;
                copy.Present[mate.Name] = 299;
                Assert.Single(instances.Companions(player, copy));
                Assert.Equal(0, Enumerable.Range(0, 400).Count(_ => Gold(player)));
                copy.Present[mate.Name] = 300;
                Assert.Equal(2, instances.Companions(player, copy).Count);
                Assert.InRange(Enumerable.Range(0, 400).Count(_ => Gold(player)), 30, 160);
                // one who stays outside does not count at all
                copyProperty.SetValue(mate, 0);
                Assert.Single(instances.Companions(player, copy));
            }
        }
        finally
        {
            lock (Context.World.Sync)
            {
                teamProperty.SetValue(player, null);
                teamProperty.SetValue(mate, null);
                copyProperty.SetValue(mate, 0);
                sceneProperty.SetValue(mate, home);
                player.Travel(crete.Entry);
            }
        }
    }
}
