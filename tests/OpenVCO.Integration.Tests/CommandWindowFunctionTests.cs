using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The 0.70 Command window functions per selected object (docs/protocol.md "3DCO", fun.ini): the list follows what can
/// succeed (no Make Friends for a friend, no Make Team for a team mate or a player in another team, no Exchange with a stall
/// keeper, nothing for oneself), is re-sent when it changes, an NPC selection clears it, and the icon words Team / Friend act on the selection.
/// </summary>
[Collection("server")]
public sealed class CommandWindowFunctionTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly List<string> _said = new();

    public CommandWindowFunctionTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<(GameClient Client, List<ScriptMessage> Scripts)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        var scripts = new List<ScriptMessage>();
        client.SystemMessageReceived += m => { lock (_said) _said.Add(m.Text); };
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return (client, scripts);
    }

    private ClientSession Session(GameClient client)
    {
        lock (Context.World.Sync) return Context.World.Sessions.First(s => s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase) && s.InWorld);
    }

    private static async Task<bool> SelectionIs(GameClient client, List<ScriptMessage> scripts, int objectId, string text)
        => await client.PumpUntilAsync(() => { lock (scripts) return scripts.LastOrDefault(m => m.Command == "3DCO" && m.SecondObjectId == objectId)?.Text == text; }, Wait);

    private static string Last(List<ScriptMessage> scripts, int objectId)
    {
        lock (scripts) return scripts.LastOrDefault(m => m.Command == "3DCO" && m.SecondObjectId == objectId)?.Text ?? "(none)";
    }

    [Client070InstallFact]
    public async Task Friend_profile_reports_the_portrait_rank_and_profession_of_the_selected_captain()
    {
        string tag = Guid.NewGuid().ToString("N")[..4];
        var (viewer, scripts) = await JoinAsync("fva" + tag);
        using var a = viewer;
        var (friend, _) = await JoinAsync("fvb" + tag);
        using var b = friend;
        var captain = Session(b);
        lock (Context.World.Sync)
        {
            captain.Character.Title = "Unrelated achievement";
            captain.Character.WorkRoute = 1;
        }
        a.RequestPlayerInfo(captain.Name);
        ScriptCommand? info = null;
        Assert.True(await a.PumpUntilAsync(() =>
        {
            lock (scripts) info = scripts.Select(m => ScriptCommand.Parse(m.Text)).LastOrDefault(c => c.Verb == "UpdatePlayerInfo");
            return info != null;
        }, Wait));
        Assert.Equal(captain.Name, info!.Word(0));
        Assert.True(info.Int(1) > 0);
        Assert.Equal(captain.Portrait, info.Int(1));
        Assert.Equal("Commoner", info.Word(2));
        Assert.Equal(captain.TotalSkillLevel, info.Int(3));
        Assert.Equal("Greece", info.Word(4));
        Assert.Equal("Royal Military Officer", info.Word(5));
        Assert.Equal(captain.VocationLevel, info.Int(6));
    }

    [ClientInstallFact]
    public async Task Player_functions_follow_friends_and_teams_and_the_icon_words_act_on_the_selection()
    {
        string tag = Guid.NewGuid().ToString("N")[..4];
        (GameClient a, List<ScriptMessage> scriptsA) = await JoinAsync("cwa" + tag);
        (GameClient b, List<ScriptMessage> scriptsB) = await JoinAsync("cwb" + tag);
        using (a)
        using (b)
        {
            int bId = Session(b).ObjectId;
            a.Interact(bId);
            Assert.True(await SelectionIs(a, scriptsA, bId, "3DCO 7 8 9"), Last(scriptsA, bId));

            // Make Friends icon: the bare word "Friend" with the selection at 0x16; the list loses 8.
            a.Command("Friend", bId);
            Assert.True(await SelectionIs(a, scriptsA, bId, "3DCO 7 9"), "after Friend: " + Last(scriptsA, bId));
            lock (Context.World.Sync) Assert.Contains(Session(b).Name, Session(a).Character.Friends);

            // Make Team icon: the bare word "Team"; once B is in A's team the list loses 9.
            a.Command("Team", bId);
            Assert.True(await b.PumpUntilAsync(() => { lock (scriptsB) return scriptsB.Any(m => m.Text.Contains("Team 1")); }, Wait), "no team request for B");
            b.Command("Team 1");
            Assert.True(await SelectionIs(a, scriptsA, bId, "3DCO 7"), "after Team: " + Last(scriptsA, bId));

            // Nothing for oneself.
            lock (Context.World.Sync) Assert.DoesNotContain(SelectionFunction.Exchange, Session(a).SelectionFunctionsFor(Session(a)));

            // An NPC selection clears the functions. Not a guard: he keeps Force Attack (SendGuardSelection), and his patrol may
            // make him the nearest one.
            (float x, float z) = a.World.Self.PositionAt(GameClient.Now);
            Entity? npc = a.World.Npcs.Where(e => Context.Data.Npcs.ContainsKey(e.Id)).MinBy(e =>
            {
                (float ex, float ez) = e.PositionAt(GameClient.Now);
                return (ex - x) * (ex - x) + (ez - z) * (ez - z);
            });
            if (npc != null)
            {
                a.Interact(npc);
                Assert.True(await SelectionIs(a, scriptsA, npc.Id, "3DCO"), "NPC selection: " + Last(scriptsA, npc.Id));
            }

            // Icons for systems the server lacks answer instead of staying silent.
            a.Command("PickUp");
            Assert.True(await a.PumpUntilAsync(() => { lock (_said) return _said.Any(t => t.Contains("nothing here to pick up")); }, Wait), "PickUp silent");
            _output.WriteLine(string.Join(" | ", scriptsA.Where(m => m.Command == "3DCO").Select(m => m.SecondObjectId + ": " + m.Text)));
        }
    }
}
