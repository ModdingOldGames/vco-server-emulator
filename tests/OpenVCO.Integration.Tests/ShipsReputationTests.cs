using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ships and noble titles as in 0.70 (docs/audit-ships-reputation.md): the shipyard sells the beginner ship only, a rebuild
/// asks for the attribute of the new ship's class (Structure for merchant ships, Maneuverability for adventure ships,
/// Military Equipment for warships), docked ships stay in the port where they were left, and the King of Athens grants the
/// title with the 0.70 messages, checked against the amity with Greece.
/// </summary>
[Collection("server")]
public sealed class ShipsReputationTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Athens = 1024001;
    private const int Genoa = 1018001;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    public ShipsReputationTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var messages = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        return client;
    }

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment)
        => await client.PumpUntilAsync(() => Heard(client, fragment), Wait);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    [Fact]
    public void A_rebuild_asks_for_the_attribute_of_the_new_ships_class()
    {
        var owned = new OwnedShip { LevelLoad = 3, LevelMove = 5, LevelFight = 7 };
        Assert.Equal((3, "Structure"), ClientSession.RebuildAttribute(owned, 1));
        Assert.Equal((5, "Maneuverability"), ClientSession.RebuildAttribute(owned, 2));
        Assert.Equal((7, "Military Equipment"), ClientSession.RebuildAttribute(owned, 0));
    }

    [Fact]
    public void The_shipyard_rules_follow_0_70()
    {
        ShipCatalogData yard = ShipCatalog.Load(_fixture.Server!.Settings);
        // UITEXT40 / 2007 FAQ: the shipyard sells the beginner ship; better ships come from rebuilds
        Assert.Equal([0], yard.Rules.SoldTiers);
        Assert.Contains("Tortue", yard.FindRebuild(7)!.Cities);
        Assert.Contains("Tortue", yard.FindRebuild(10)!.Cities);
        NobilityRules rules = GameRules.Load(_fixture.Server.Settings).Nobility;
        // 0.70 namelist.idres: the Japanese and Korean title ladders
        Assert.Equal("Samurai", rules.Title(1, "Japanese"));
        Assert.Equal("Shogun", rules.Title(11, "Japanese"));
    }

    [ClientInstallFact]
    public async Task The_shipyard_sells_only_the_beginner_ship()
    {
        using GameClient captain = await JoinAsync("itshipsold");
        await GoAsync(captain, Genoa);
        List<int> tiers = OnServer(_ => Session("Itshipsold").ShipsSoldHere().Select(ship => ship.Tier).Distinct().ToList());
        Assert.Equal([0], tiers);
    }

    [ClientInstallFact]
    public async Task A_docked_ship_stays_in_the_port_where_she_was_left()
    {
        using GameClient captain = await JoinAsync("itshipdock");
        await GoAsync(captain, Athens);
        OnServer(_ =>
        {
            ClientSession session = Session("Itshipdock");
            session.EnsureFleet();
            session.Character.Fleet!.Add(new OwnedShip { Model = session.Character.Fleet[0].Model, Name = "Spare" });
            session.OpenDock();
            // dock row 2 = the spare ship (row 1 is the flagship); she becomes the flagship and the old one stays in Athens
            session.ChangeShip(2);
            return 0;
        });
        Assert.True(await HearAsync(captain, "is now your flagship"), "the spare ship did not come out of the dock");
        Assert.Equal("Athens", OnServer(_ => Session("Itshipdock").Character.Fleet![0].Port));

        await GoAsync(captain, Genoa);
        OnServer(_ =>
        {
            ClientSession session = Session("Itshipdock");
            session.OpenDock();
            session.ChangeShip(2);
            return 0;
        });
        Assert.True(await HearAsync(captain, "is located at Athens"), "a ship left in Athens came out of the dock in Genoa");
        Assert.Equal(1, OnServer(_ => Session("Itshipdock").Character.ActiveShip));
    }

    [ClientInstallFact]
    public async Task The_king_of_Athens_grants_the_title_with_the_0_70_messages()
    {
        using GameClient noble = await JoinAsync("itnobletitle");
        await GoAsync(noble, Athens);
        NobilityRules rules = GameRules.Load(_fixture.Server!.Settings).Nobility;
        const int aiolia = 29133;
        OnServer(_ =>
        {
            ClientSession session = Session("Itnobletitle");
            session.Character.Rank = 0;
            session.Character.Reputation = (int)rules.Reputation(1);
            // plenty of amity with the Ottomans is no help at the court of Greece
            session.Character.NationAmity["Greece"] = rules.Amity(1) - 1;
            session.Character.NationAmity["Ottoman Empire"] = 100;
            session.SetMoney(rules.Fee(1));
            session.ApplyForNobility(aiolia);
            return 0;
        });
        Assert.True(await HearAsync(noble, "Your amity with Greece is too low"), "the court of Greece did not check the amity with Greece");
        Assert.Equal(0, OnServer(_ => Session("Itnobletitle").Character.Rank));
        OnServer(_ =>
        {
            ClientSession session = Session("Itnobletitle");
            session.Character.NationAmity["Greece"] = rules.Amity(1);
            session.SetMoney(0);
            session.ApplyForNobility(aiolia);
            return 0;
        });
        Assert.True(await HearAsync(noble, "enough money to pay for the title application"), "no 0.70 fee refusal");
        OnServer(_ =>
        {
            ClientSession session = Session("Itnobletitle");
            session.SetMoney(rules.Fee(1));
            session.ApplyForNobility(aiolia);
            return 0;
        });
        Assert.True(await HearAsync(noble, "Congratulations on your new Title"), "no 0.70 title message");
        Assert.Equal(1, OnServer(_ => Session("Itnobletitle").Character.Rank));
        Assert.Contains(rules.Title(1), OnServer(_ => Session("Itnobletitle").Character.Titles.ToList()));
    }
}
