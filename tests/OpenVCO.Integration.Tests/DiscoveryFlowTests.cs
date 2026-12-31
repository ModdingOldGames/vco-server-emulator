using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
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

    private async Task<GameClient> JoinAsync(string account, ProtocolVersion version = ProtocolVersion.Beta121)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = version,
        });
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

    private int GlintCount(GameClient client, DiscoveryDefinition spot)
    {
        List<string> list = _scripts[client];
        string prefix = $"DiscoveryGlint {spot.Scene} {spot.Id} ";
        lock (list) return list.Count(text => text.StartsWith(prefix, StringComparison.Ordinal));
    }

    private bool ExpeditionStarted(GameClient client)
    {
        List<string> list = _scripts[client];
        lock (list) return list.Any(text => text.StartsWith("DiscoveryExpedition ", StringComparison.Ordinal));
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
        DateTime deadline = GameClock.UtcNow.AddSeconds(90);
        while (GameClock.UtcNow < deadline && !Scripted(hunter, "Found finding_animal 1"))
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
        Assert.True(await explorer.PumpUntilAsync(() => GlintCount(explorer, spot) > 0, Wait), $"no glint for {spot.Name}");
        explorer.Command("Explore 5");
        Assert.True(await explorer.PumpUntilAsync(() => ExpeditionStarted(explorer), Wait), "no expedition animation");
        Assert.False(Logged(explorer, spot.Key));
        explorer.Command("Explore 5");
        Assert.True(await explorer.PumpUntilAsync(() => Heard(explorer, "still exploring"), Wait), "overlapping searches were not refused");
        await GoAsync(explorer, 1024002);
        Assert.True(Scripted(explorer, "DiscoveryExpeditionEnd"), "the expedition did not end when docking");
        Assert.False(Logged(explorer, spot.Key));
        await GoAsync(explorer, spot.Scene, ship: true);
        await TeleportAsync(explorer, spot.X, spot.Z);
        Assert.False(Logged(explorer, spot.Key));
        DateTime deadline = GameClock.UtcNow.AddSeconds(60);
        while (GameClock.UtcNow < deadline && !Scripted(explorer, found))
        {
            explorer.Command("Explore 20");
            await explorer.PumpUntilAsync(() => Scripted(explorer, found), TimeSpan.FromMilliseconds(6500));
        }
        Assert.True(Scripted(explorer, found), $"no '{found}' notice for {spot.Name}");
        Assert.True((Heard(explorer, "begun the search") || Heard(explorer, "searching the nearby waters"))
            && Heard(explorer, "sailors return with a discovery"), "no expedition progress");
        Assert.True(Heard(explorer, "Discovery! " + spot.Name), "no discovery message");
        Assert.True(await explorer.PumpUntilAsync(() => Logged(explorer, spot.Key), Wait), "no task_finding row");
        Assert.True(OnServer(context => context.World.FindPlayer("Itgeography")!.Character.Discoveries.Contains(spot.Id)));
        Assert.True(Scripted(explorer, $"DiscoveryGlintClear {spot.Id}"), "the discovery did not clear its glint");

        // The logbook comes back after login; the glint stays gone even with a fresh session's repeat timer.
        explorer.Disconnect();
        using GameClient again = await JoinAsync("itgeography");
        Assert.True(await again.PumpUntilAsync(() => Logged(again, spot.Key), Wait), "task_finding not sent at login");
        await GoAsync(again, spot.Scene, ship: true);
        await TeleportAsync(again, spot.X, spot.Z);
        Assert.False(await again.PumpUntilAsync(() => GlintCount(again, spot) > 0, TimeSpan.FromSeconds(4)), "a recorded discovery glinted again");
        _output.WriteLine($"{spot.Name}: {found}");
    }

    [Client070InstallFact]
    public async Task City_landmarks_are_sighted_on_approach_at_sea_and_searched_on_land()
    {
        using GameClient player = await JoinAsync("itcitysight", ProtocolVersion.V070);
        var book = DiscoveryBook.For(_fixture.Server!.Settings);
        var temple = book.ById[5000901];
        var session = OnServer(c => c.World.FindPlayer("Itcitysight")!);
        await GoAsync(player, temple.Scene);
        await TeleportAsync(player, 54.2f, -43.5f);
        player.Say("/talk 29127");
        await Pump(player, 1300);
        Assert.Equal(29127, OnServer(_ => session.TalkingTo));
        Assert.False(Logged(player, temple.Key));
        Assert.False(Scripted(player, "Found finding_relic 901"));

        // An outbound spawn is already beside the beacon. Sail away and return.
        Assert.True(OnServer(_ =>
        {
            session.ForceLand = false;
            session.EnterScene(1000001, new(-229.01f, 0, -264.43f));
            return session.OnOcean;
        }));
        await Pump(player, 1400);
        Assert.Equal(1000001, player.World.SceneId);
        Assert.False(Logged(player, temple.Key));
        await TeleportAsync(player, -229.01f, -257f);
        await Pump(player, 1100);
        Assert.False(Logged(player, temple.Key));
        player.MoveTo(-229.01f, -264.43f);
        Assert.True(await player.PumpUntilAsync(() => Scripted(player, "Found finding_relic 901") &&
            Logged(player, temple.Key) && Heard(player, "Go ashore"), Wait), "Missing Parthenon sighting on approach");
        Assert.Equal(1000001, player.World.SceneId);
        Assert.Equal(0, OnServer(_ => session.Owned(temple.Item)));

        await GoAsync(player, temple.Scene);
        await TeleportAsync(player, temple.X, temple.Z);
        player.Command("Explore 10");
        await Pump(player);
        Assert.Equal(1, OnServer(_ => session.Owned(temple.Item)));

        foreach (var (id, x, z) in new[] { (5000904, -320.2f, -325.24f), (5000909, 297.49f, -235.81f) })
        {
            var site = book.ById[id];
            await GoAsync(player, site.Scene);
            await TeleportAsync(player, site.X, site.Z);
            await Pump(player, 1100);
            Assert.False(Logged(player, site.Key));
            await GoAsync(player, 1000001, ship: true);
            await TeleportAsync(player, x, z);
            Assert.True(await player.PumpUntilAsync(() => Logged(player, site.Key), Wait), site.Name);
        }
        await TeleportAsync(player, -229.01f, -264.43f);
        await Pump(player, 1100);
        lock (_scripts[player]) Assert.Single(_scripts[player], s => s.Trim() == "Found finding_relic 901");

        var theatre = book.ById[5000902];
        await GoAsync(player, theatre.Scene);
        await TeleportAsync(player, theatre.X, theatre.Z);
        Assert.True(await player.PumpUntilAsync(() => Logged(player, theatre.Key), Wait));
    }

    [Client070InstallFact]
    public async Task A_short_sail_interrupts_exploration_and_sends_the_last_prompt_before_removing_the_scope()
    {
        using GameClient player = await JoinAsync("itrecall", ProtocolVersion.V070);
        var temple = DiscoveryBook.For(_fixture.Server!.Settings).ById[5000001];
        await GoAsync(player, temple.Scene, ship: true);
        await TeleportAsync(player, -229.01f, -264.43f);
        var events = new System.Collections.Concurrent.ConcurrentQueue<string>();
        player.SystemMessageReceived += m =>
        {
            if (m.Kind == SystemMessageKind.Prompt) events.Enqueue(m.Text);
        };
        player.ScriptReceived += m =>
        {
            if (m.Text.Trim() == "DiscoveryExpeditionEnd") events.Enqueue("end");
        };
        player.Command("Explore 10");
        Assert.True(await player.PumpUntilAsync(() => events.Any(m => m.Contains("Keep the ship still")), Wait));
        player.Stop();
        Assert.True(await player.PumpUntilAsync(() => events.Any(m => m.Contains("begun the search") ||
            m.Contains("searching the nearby waters")), Wait));
        Assert.DoesNotContain("end", events);

        // Only 1.65 units from the anchor. Even an immediate stop cannot undo the recall.
        player.MoveTo(-229.01f, -262.78f);
        player.Command("Explore 10");
        Assert.True(await player.PumpUntilAsync(() => events.Any(m => m.Contains("Stop your ship")), TimeSpan.FromSeconds(2)));
        player.Stop();
        var ordered = events.ToList();
        int at = ordered.FindIndex(m => m.Contains("Exploration interrupted"));
        Assert.True(at >= 0 && ordered.IndexOf("end") == at + 1);
        await Pump(player, 5500);
        Assert.Single(events, m => m == "end");
        Assert.False(Logged(player, temple.Key));
        Assert.False(Heard(player, "sailors return"));
    }

    [Client070InstallFact]
    public async Task Apollo_logbook_is_carried_on_the_ship_and_Pascal_pays_once()
    {
        using GameClient player = await JoinAsync("itapollo", ProtocolVersion.V070);
        var book = DiscoveryBook.For(_fixture.Server!.Settings);
        var temple = book.ById[5000001];
        var identifiers = OnServer(ctx => ctx.Data.Npcs.Values.Where(n => n.Extra.Any(o =>
            o.Option == ClientSession.AuthenticateDiscoveriesOption)).ToArray());
        Assert.Equal(32, identifiers.Length);
        var pascal = identifiers.Single(n => n.Name == "Pascal" && n.Scene == 1024001);
        await GoAsync(player, temple.Scene, ship: true);
        await TeleportAsync(player, -229.01f, -264.43f);
        DateTime deadline = GameClock.UtcNow.AddSeconds(65);
        while (!Logged(player, temple.Key) && GameClock.UtcNow < deadline)
        {
            player.Command("Explore 10");
            await player.PumpUntilAsync(() => Logged(player, temple.Key), TimeSpan.FromSeconds(7));
        }
        Assert.True(Logged(player, temple.Key));
        bool HasRecord(GameClient c) => c.World.View(ViewId.BagArticle)?.Items.Values
            .Any(item => Equals(item.GetValueOrDefault("Name"), temple.Item) && Convert.ToInt32(item["Photo"]) > 0) == true;
        bool Authenticated(GameClient c) => c.World.Table("task_finding")?.Rows.Any(row =>
            Convert.ToString(row[0]) == temple.Key && Convert.ToInt32(row[1]) == 1) == true;
        Assert.False(Authenticated(player));
        Assert.True(HasRecord(player));
        // AppraiseBehaviour reacts to the same instruction as the player.
        Assert.True(await player.PumpUntilAsync(() => Heard(player, "to an identifier") && Heard(player, "Findings Authentication"), Wait));
        // Older saves put the sea logbook in the character bag.
        OnServer(ctx =>
        {
            var owner = ctx.World.FindPlayer("Itapollo")!;
            var article = owner.Bags[ViewId.BagArticle];
            var slot = article.Single(p => p.Value.Name == temple.Item);
            owner.Items[Enumerable.Range(1, ViewId.BagBaseSlots).First(i => !owner.Items.ContainsKey(i))] = slot.Value;
            article.Remove(slot.Key);
            owner.Save();
            return true;
        });
        player.Disconnect();
        using GameClient again = await JoinAsync("itapollo", ProtocolVersion.V070);
        Assert.True(await again.PumpUntilAsync(() => HasRecord(again), Wait));
        await GoAsync(again, pascal.Scene);
        await TeleportAsync(again, pascal.X, pascal.Z);
        again.Interact(pascal.Id);
        const int option = ClientSession.AuthenticateDiscoveriesOption;
        Assert.True(await again.PumpUntilAsync(() => again.World.Dialogue?.Entries.Count(e => e.Number == option) == 1, Wait));
        var session = OnServer(ctx => ctx.World.FindPlayer("Itapollo")!);
        var before = OnServer(_ => (session.Money, session.Character.Reputation));
        again.ChooseOption(pascal.Id, option);
        Assert.True(await again.PumpUntilAsync(() => Heard(again, "authenticated:") && !HasRecord(again) && Authenticated(again), Wait));
        again.ChooseOption(pascal.Id, option);
        await Pump(again);
        Assert.Equal(1, book.ById[1000242].Grade); // Africa elephant in 4Gamer's March 2007 hand-in
        var reward = DiscoveryBook.AuthenticationWorth(temple);
        Assert.Equal((1155, 87), reward);
        Assert.Equal((1348, 89), DiscoveryBook.AuthenticationWorth(book.ById[1000242]));
        Assert.Equal(before.Money + reward.Silver, OnServer(_ => session.Money));
        Assert.Equal(before.Reputation + reward.Reputation, OnServer(_ => session.Character.Reputation));
        Assert.True(OnServer(_ => session.Character.AuthenticatedDiscoveries!.Contains(temple.Id)));
    }

    [Client070InstallFact]
    public async Task An_alliance_telescope_reward_unlocks_a_grade_two_glint_after_authentication_and_equipping()
    {
        const string telescope = "IDName00004798";
        using GameClient player = await JoinAsync("ittelescope", ProtocolVersion.V070);
        DiscoveryBook book = DiscoveryBook.For(_fixture.Server!.Settings);
        ClientSession session = OnServer(context => context.World.FindPlayer("Ittelescope")!);
        QuestDefinition quest = OnServer(context => QuestBook.For(context.Settings).Find(92602)!);
        NpcDefinition master = OnServer(context => context.Data.Npcs[quest.Giver]);
        DiscoveryDefinition rhodes = book.ById[quest.DiscoveryId];
        DiscoveryDefinition whale = book.ById[1000270];
        await GoAsync(player, master.Scene);
        await TeleportAsync(player, master.X, master.Z);
        OnServer(_ =>
        {
            Assert.Empty(quest.Prerequisites);
            session.AcceptQuest(master.Id, quest);
            session.Character.Discoveries.Add(rhodes.Id);
            session.OnNpcTalked(master.Id);
            return true;
        });
        Assert.Equal(0, OnServer(_ => session.Owned(telescope)));
        player.Say($"/give {rhodes.Item} 1");
        Assert.True(await player.PumpUntilAsync(() => OnServer(_ => session.Owned(rhodes.Item) == 1), Wait));
        // since rc10 only the findings authenticators (Pascal, the port authenticators) authenticate, not the alliance master
        NpcDefinition identifier = OnServer(context => context.Data.Npcs.Values.Where(ClientSession.IsIdentifier)
            .OrderBy(n => n.Scene == master.Scene ? 0 : 1).ThenBy(n => n.Name == "Pascal" ? 0 : 1).First());
        if (identifier.Scene != master.Scene) await GoAsync(player, identifier.Scene);
        await TeleportAsync(player, identifier.X, identifier.Z);
        player.Command("Authenticate");
        Assert.True(await player.PumpUntilAsync(() => OnServer(_ => session.Character.AuthenticatedDiscoveries?.Contains(rhodes.Id) == true), Wait));
        if (identifier.Scene != master.Scene) await GoAsync(player, master.Scene);
        await TeleportAsync(player, master.X, master.Z);
        player.Interact(master.Id);
        Assert.True(await player.PumpUntilAsync(() => OnServer(_ => session.Owned(telescope) == 1), Wait), "the alliance did not award a telescope");
        Assert.Equal(1, OnServer(_ => session.DiscoveryGrade));

        int telescopeSlot = OnServer(_ => session.Character.Bags![ViewId.BagEquip].Single(slot => slot.Value.Name == telescope).Key);
        // the starter ship is too small for it: refused, it stays in the bag
        string refusal = OnServer(_ => session.TelescopeRefusal(telescope))!;
        player.UseItem(ViewId.BagEquip, telescopeSlot);
        Assert.True(await player.PumpUntilAsync(() => Heard(player, refusal), Wait), "the telescope was not refused on the starter ship");
        Assert.DoesNotContain(OnServer(_ => session.Character.Bags![ViewId.Equipped].Values.Select(item => item.Name).ToList()), name => name == telescope);
        Assert.Equal(1, OnServer(_ => session.DiscoveryGrade));
        var (x, z) = OnServer(context =>
        {
            session.ActiveShip.Model = 2011034; // level 2 (Armed Patrol Ship)
            session.ActiveShip.LevelMove = 11;
            var grid = SceneNavigation.ForMovement(context.Settings.ResourcePath, whale.Scene, atSea: true)!;
            return ClientSession.Afloat(grid, whale.X, whale.Z)!.Value;
        });
        player.UseItem(ViewId.BagEquip, telescopeSlot);
        Assert.True(await player.PumpUntilAsync(() => OnServer(_ => session.Character.Bags![ViewId.Equipped].Values.Any(item => item.Name == telescope)), Wait), "not worn on a ship that is good enough");
        Assert.Equal(2, OnServer(_ => session.DiscoveryGrade));
        await GoAsync(player, whale.Scene, ship: true);
        await TeleportAsync(player, x, z);
        Assert.True(await player.PumpUntilAsync(() => GlintCount(player, whale) > 0, Wait), "no grade 2 glint with the equipped telescope");
        for (int attempt = 0; attempt < 4 && !Logged(player, whale.Key); attempt++)
        {
            player.Command("Explore 20");
            await player.PumpUntilAsync(() => Logged(player, whale.Key), TimeSpan.FromMilliseconds(6500));
        }
        Assert.True(Logged(player, whale.Key), "the grade 2 discovery never reached the logbook");
    }
    [Fact]
    public void Directory_prices_routes_olympia_water_and_alliance_rewards_are_consistent()
    {
        var settings = _fixture.Server!.Settings;
        var book = DiscoveryBook.For(settings);
        Assert.Equal(1388, book.ById.Count);
        Assert.Equal(28, book.Spots.Count(d => d.PilotTier));
        Assert.All(book.Spots.Where(d => d.Route != "art"), d =>
        {
            Assert.True(d.Silver > 0 && d.Reputation > 0 && d.PriceSource.Length > 0, d.Name);
            Assert.Equal(d.AtSea, book.ByScene[d.Scene].Contains(d));
        });
        var olympia = book.ById[5000013];
        Assert.Equal((1000001, -230.9f, -274.1f), (olympia.Scene, olympia.X, olympia.Z));
        var grid = SceneNavigation.ForMovement(settings.ResourcePath, olympia.Scene, atSea: true)!;
        var water = ClientSession.Afloat(grid, olympia.X, olympia.Z);
        Assert.NotNull(water);
        Assert.InRange(Math.Abs(water.Value.X - olympia.X) + Math.Abs(water.Value.Z - olympia.Z), 0, 20);
        Assert.All(book.Spots.Where(d => d.PilotTier), d =>
        {
            Assert.False(d.Accessible(2, false));
            Assert.True(d.Accessible(2, true));
        });
        var quests = QuestBook.For(settings).Quests.Where(q => q.Category == "Adventurer").ToList();
        Assert.Equal(196, quests.Count);
        Assert.Equal(7, quests.Count(q => q.RaiderTier > 0));
        Assert.Equal(7, quests.Count(q => q.Kind == QuestKind.Deliver && q.Target == 20058));
        Assert.Equal(4, quests.Count(q => q.RewardTitle.Length > 0));
        Assert.All(quests, q =>
        {
            Assert.Equal("SHIP_MOVE", q.Skill);
            Assert.True(q.MoveRequired > 0 && q.Giver != 0 && q.Kind != QuestKind.Visit, q.Name);
            Assert.All(q.Findings, id => Assert.Contains(id, book.ById.Keys));
        });
        var gradeTen = book.Spots.Where(d => d.Route == "sea" && d.Grade == 10).Select(d => d.Id);
        var raider = new ShipDefinition { Tier = 11, Kind = 2 };
        Assert.False(book.CanRefitRaider(raider, gradeTen.Take(99)));
        Assert.True(book.CanRefitRaider(raider, gradeTen.Take(100)));
        Assert.True(ExpeditionRules.Seconds(60, 10, 100) < ExpeditionRules.Seconds(60, 10, 16));
        Assert.Equal(ExplorationEvent.Rescue, ExpeditionRules.Incident(10, 1));
        Assert.True(ExpeditionRules.Chance(10, 0, false, true, false, false) > ExpeditionRules.Chance(10, 0, false, false, false, false));
    }

    [Fact]
    public async Task Alliance_checks_authenticated_sets_visits_shared_payment_and_ship_experience()
    {
        using var player = await JoinAsync("italliance", ProtocolVersion.V070);
        OnServer(ctx =>
        {
            var s = ctx.World.FindPlayer("Italliance")!;
            var quests = QuestBook.For(ctx.Settings);
            var milestone = quests.Find(92407)!;
            var alias = quests.Find(92607)!;
            Assert.False(s.QuestAvailable(milestone));
            s.ActiveShip.LevelMove = 8;
            Assert.True(s.QuestAvailable(milestone));
            s.AcceptQuest(milestone.Giver, milestone);
            Assert.False(s.QuestAvailable(alias));
            foreach (int id in milestone.Findings.Concat(milestone.Ports)) s.Character.Discoveries.Add(id);
            s.OnNpcTalked(milestone.Giver);
            Assert.True(s.QuestActive(milestone.Id));
            foreach (int id in milestone.Findings) s.Character.AuthenticatedDiscoveries!.Add(id);
            int level = s.ActiveShip.LevelMove;
            long exp = s.ActiveShip.ExpMove, silver = s.Money;
            s.OnNpcTalked(milestone.Giver);
            Assert.True(s.QuestCompleted(milestone.Id));
            Assert.Equal(silver + 50000, s.Money);
            Assert.True(s.ActiveShip.LevelMove > level || s.ActiveShip.ExpMove > exp);
            Assert.Equal(1, s.Owned("IDName00004379"));
            Assert.False(s.QuestAvailable(alias));
            Assert.True(s.QuestAvailable(quests.Find(92408)!));
            return true;
        });
    }

    [Fact]
    public async Task Alliance_poison_cure_needs_the_report_timer_and_all_ten_legs()
    {
        using var player = await JoinAsync("itohitte", ProtocolVersion.V070);
        OnServer(ctx =>
        {
            var s = ctx.World.FindPlayer("Itohitte")!;
            var q = QuestBook.For(ctx.Settings).Find(950601)!;
            s.ActiveShip.LevelMove = 35;
            s.AcceptQuest(q.Giver, q);
            var progress = s.Character.Quests.Single(p => p.Id == q.Id);
            s.OnNpcTalked(29500);
            Assert.Equal(0, progress.AllianceStep);
            s.Character.Discoveries.Add(3000007);
            foreach (int npc in new[] { 29500, 20550, 29500, 20552, 20552 }) s.OnNpcTalked(npc);
            Assert.Equal(4, progress.AllianceStep);
            s.Character.AuthenticatedDiscoveries!.Add(1000013);
            s.OnNpcTalked(20552);
            s.OnNpcTalked(20552);
            Assert.Equal(5, progress.AllianceStep);
            progress.At = 1;
            s.OnNpcTalked(20552);
            Assert.True(s.GiveItem("IDName00000977", 9));
            s.OnNpcTalked(20550);
            Assert.False(s.QuestCompleted(q.Id));
            Assert.True(s.GiveItem("IDName00000977", 1));
            s.OnNpcTalked(20550);
            Assert.True(s.QuestCompleted(q.Id));
            Assert.Equal(0, s.Owned("IDName00000977"));
            Assert.Contains("IDName00006749", s.Character.Titles);
            Assert.Equal(1, s.Owned("IDName00003662"));
            return true;
        });
    }

    [Fact]
    public async Task A_legacy_record_only_authenticates_the_pending_find_once()
    {
        using var player = await JoinAsync("itoldproof", ProtocolVersion.V070);
        var book = DiscoveryBook.For(_fixture.Server!.Settings);
        var d = book.Spots.First(d => d.Route == "sea" && !string.IsNullOrEmpty(d.PreviousItem));
        var pascal = OnServer(ctx => ctx.Data.Npcs.Values.First(n => n.Name == "Pascal" && n.Scene == 1024001));
        await GoAsync(player, pascal.Scene);
        await TeleportAsync(player, pascal.X, pascal.Z);
        OnServer(ctx =>
        {
            var s = ctx.World.FindPlayer("Itoldproof")!;
            s.Character.AuthenticatedDiscoveries = null;
            s.Character.Discoveries.Add(d.Id);
            Assert.True(s.GiveItem(d.PreviousItem!, 2));
            long before = s.Money;
            s.Authenticate(pascal.Id);
            s.Authenticate(pascal.Id);
            Assert.Equal(before + d.Silver, s.Money);
            Assert.Equal(1, s.Owned(d.PreviousItem!));
            Assert.Contains(d.Id, s.Character.AuthenticatedDiscoveries!);
            return true;
        });
    }
}
