using OpenVCO.Client;
using OpenVCO.Client.World;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The discovery flow end to end: a land creature recorded by its first kill and a geography (finding_nature) spot
/// explored at sea both reach the client as the 0.70 "Found finding_&lt;category&gt; &lt;section&gt;" script line (HUD notice,
/// dlgFinding card), a task_finding row (logbook Discoveries tab), the logbook item and Voyage experience.</summary>
[Collection("server")]
public sealed class DiscoveryFlowTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();
    private readonly Dictionary<GameClient, List<string>> _scripts = new();

    public DiscoveryFlowTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var messages = new List<string>();
        var scripts = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message.Text); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        _scripts[client] = scripts;
        return client;
    }

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private bool Scripted(GameClient client, string line)
    {
        List<string> list = _scripts[client];
        lock (list) return list.Any(text => text.Trim() == line);
    }

    private static bool Logged(GameClient client, string key)
        => client.World.Table("task_finding")?.Rows.Any(row => Convert.ToString(row[0]) == key) == true;

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await Pump(client);
    }

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    [ClientInstallFact]
    public async Task Killing_a_bellwether_records_the_creature_with_the_found_notice_and_a_logbook_row()
    {
        using GameClient hunter = await JoinAsync("itcreature");
        DiscoveryBook book = DiscoveryBook.For(_fixture.Server!.Settings);
        DiscoveryDefinition bellwether = book.Creatures["Bellwether"];
        Assert.Equal(("finding_animal", 1, "IDName00002174"), (bellwether.Catalogue, bellwether.Section, bellwether.Key));
        hunter.Say("/exp SKILL_HAND 3000000");
        // Istanbul Suburb: the Bellwether herd (research region "Athens / Beirut / Istanbul / Alexandria Suburbs")
        await GoAsync(hunter, 1026999);
        DateTime deadline = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < deadline && !Scripted(hunter, "Found finding_animal 1"))
        {
            Entity? sheep = hunter.World.Monsters.Where(m => m.Name == "Bellwether" && m.Int("Dead") == 0).OrderBy(m => m.Id).FirstOrDefault();
            if (sheep == null)
            {
                await hunter.PumpUntilAsync(() => hunter.World.Monsters.Any(m => m.Name == "Bellwether" && m.Int("Dead") == 0), TimeSpan.FromSeconds(5));
                continue;
            }
            await TeleportAsync(hunter, sheep.X + 1f, sheep.Z);
            bool Gone() => hunter.World.Find(sheep.Id) is not { } e || e.Int("Dead") != 0;
            for (int swing = 0; swing < 20 && !Gone(); swing++)
            {
                hunter.Attack(sheep.Id);
                await hunter.PumpUntilAsync(Gone, TimeSpan.FromMilliseconds(800));
            }
            await hunter.PumpUntilAsync(() => Scripted(hunter, "Found finding_animal 1"), TimeSpan.FromSeconds(2));
        }
        Assert.True(Scripted(hunter, "Found finding_animal 1"), "no Found notice for the Bellwether");
        Assert.True(Heard(hunter, "Discovery! Bellwether"), "no discovery message");
        Assert.True(await hunter.PumpUntilAsync(() => Logged(hunter, bellwether.Key), Wait), "no task_finding row");
        Assert.True(OnServer(context => context.World.FindPlayer("Itcreature")!.Character.Discoveries.Contains(bellwether.Id)));

        // a second kill records nothing new
        int founds;
        lock (_scripts[hunter]) founds = _scripts[hunter].Count(text => text.StartsWith("Found ", StringComparison.Ordinal));
        Assert.Equal(1, founds);
        _output.WriteLine($"Bellwether recorded: {bellwether.Id} {bellwether.Catalogue} [{bellwether.Section}]");
    }

    [ClientInstallFact]
    public async Task Exploring_a_geography_point_at_sea_sends_the_found_notice_and_a_logbook_row()
    {
        using GameClient explorer = await JoinAsync("itgeography");
        DiscoveryBook book = DiscoveryBook.For(_fixture.Server!.Settings);
        DiscoveryDefinition spot = book.Spots.Where(s => s.Category == "nature" && s.Grade == 1 && s.Scene / 1000 == 1000).OrderBy(s => s.Id).First();
        string found = $"Found {spot.Catalogue} {spot.Section}";
        await GoAsync(explorer, spot.Scene, ship: true);
        await TeleportAsync(explorer, spot.X, spot.Z);
        DateTime deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline && !Scripted(explorer, found))
        {
            explorer.Command("Explore 20");
            await explorer.PumpUntilAsync(() => Scripted(explorer, found), TimeSpan.FromMilliseconds(6500));
        }
        Assert.True(Scripted(explorer, found), $"no '{found}' notice for {spot.Name}");
        Assert.True(Heard(explorer, "Discovery! " + spot.Name), "no discovery message");
        Assert.True(await explorer.PumpUntilAsync(() => Logged(explorer, spot.Key), Wait), "no task_finding row");
        Assert.True(OnServer(context => context.World.FindPlayer("Itgeography")!.Character.Discoveries.Contains(spot.Id)));

        // the logbook rows come back after a new login
        explorer.Disconnect();
        using GameClient again = await JoinAsync("itgeography");
        Assert.True(await again.PumpUntilAsync(() => Logged(again, spot.Key), Wait), "task_finding not sent at login");
        _output.WriteLine($"{spot.Name}: {found}");
    }
}
