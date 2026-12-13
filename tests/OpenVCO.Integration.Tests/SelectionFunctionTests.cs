using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The selection event 3DCO carries the function list of the selected object (docs/protocol.md "3DCO"): 6 Force Attack,
/// 7 exchange, 8 friends, 9 team. Without 6 the original 0.70 client keeps the At Sea Force Attack icon disabled and never
/// shows the Ctrl crosshair (AUDIT 103/107). The own guild properties exist from the start: the 0.70 Command window read a
/// missing ConsName as a garbage string pointer and crashed when its At Sea row was opened (AUDIT 102/107).
/// </summary>
[Collection("server")]
public sealed class SelectionFunctionTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly List<string> _said = new();

    public SelectionFunctionTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<(GameClient Client, List<ScriptMessage> Selections)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        var selections = new List<ScriptMessage>();
        client.SystemMessageReceived += m => { lock (_said) _said.Add(m.Text); };
        client.ScriptReceived += m => { if (m.Command == "3DCO") lock (selections) selections.Add(m); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return (client, selections);
    }

    private ClientSession Session(GameClient client)
    {
        lock (Context.World.Sync) return Context.World.Sessions.First(s => s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase) && s.InWorld);
    }

    private static async Task<ScriptMessage?> NextSelection(GameClient client, List<ScriptMessage> selections, int objectId)
    {
        ScriptMessage? found = null;
        await client.PumpUntilAsync(() =>
        {
            lock (selections) found = selections.LastOrDefault(m => m.SecondObjectId == objectId);
            return found != null;
        }, Wait);
        return found;
    }

    [ClientInstallFact]
    public async Task A_captain_without_a_guild_gets_empty_guild_properties()
    {
        (GameClient client, _) = await JoinAsync("selnoguild");
        using (client)
        {
            Assert.True(client.World.Self.Properties.TryGetValue("ConsName", out object? consName), "ConsName missing from the own properties");
            Assert.Equal("", consName);
            Assert.True(client.World.Self.Properties.ContainsKey("ConsFlag"));
        }
    }

    [ClientInstallFact]
    public async Task Selections_carry_the_function_list_force_attack_only_where_an_attack_is_allowed()
    {
        (GameClient captain, List<ScriptMessage> selections) = await JoinAsync("selcaptain");
        (GameClient other, _) = await JoinAsync("selother");
        using (captain)
        using (other)
        {
            // Land: another player in a town, nobody may attack -> exchange, friends, team.
            int otherId = Session(other).ObjectId;
            captain.Interact(otherId);
            ScriptMessage? land = await NextSelection(captain, selections, otherId);
            Assert.NotNull(land);
            Assert.Equal("3DCO 7 8 9", land!.Text);

            // A monster: Force Attack.
            Entity? monster = captain.World.Nearest(EntityCategory.Monster, GameClient.Now);
            if (monster != null)
            {
                captain.Interact(monster);
                ScriptMessage? hostile = await NextSelection(captain, selections, monster.Id);
                Assert.NotNull(hostile);
                Assert.Equal("3DCO 6", hostile!.Text);
            }

            // Sea: both at sea in Athens Offshore, PK switch on and past newcomer protection -> 6 7 8 9.
            foreach (GameClient c in new[] { captain, other })
            {
                c.Say("/ship 1024003");
                Assert.True(await c.PumpUntilAsync(() => c.World.SceneId == 1024003 && c.World.Self.MoveCount > 0, Wait), "not at sea");
                c.Say("/skill SKILL_HAND 25");
                c.Command("PKSwitch 1");
            }
            // An NPC pirate ship: Force Attack.
            SeaWorld sea = SeaWorld.Of(Context);
            ClientSession session = Session(captain);
            await captain.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(2100)); // one chat line per 2 s
            captain.Say("/encounter smuggling");
            Assert.True(await captain.PumpUntilAsync(() => { lock (_said) return _said.Any(t => t.StartsWith("Pirates!", StringComparison.Ordinal)); }, Wait), "no ambush");
            captain.Command(SeaWorld.PirateAnswerCommand + " 0");
            Assert.True(await captain.PumpUntilAsync(() => { lock (Context.World.Sync) return sea.EncounterShipsOf(session).Any(); }, Wait),
                "no pirate: " + string.Join(" | ", _said.TakeLast(6)));
            SeaNpcState ship;
            lock (Context.World.Sync) ship = sea.EncounterShipsOf(session).First();
            captain.Interact(ship.Definition.Id);
            ScriptMessage? pirate = await NextSelection(captain, selections, ship.Definition.Id);
            Assert.NotNull(pirate);
            Assert.Equal("3DCO 6", pirate!.Text);
            Assert.Equal(ProtocolConstants.SelfObjectId, pirate.ObjectId);
            lock (Context.World.Sync) sea.Despawn(ship.Definition.Id);
            await other.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
            lock (Context.World.Sync) Assert.True(Session(captain).MayAttackPlayer(Session(other), out string why), why);
            captain.Interact(otherId);
            ScriptMessage? pk = null;
            await captain.PumpUntilAsync(() => { lock (selections) pk = selections.LastOrDefault(m => m.SecondObjectId == otherId && m.Text.Contains('6')); return pk != null; }, Wait);
            Assert.NotNull(pk);
            Assert.Equal("3DCO 6 7 8 9", pk!.Text);

            _output.WriteLine($"player {land.Text}, pk {pk.Text}, pirate {pirate.Text}");
        }
    }
}
