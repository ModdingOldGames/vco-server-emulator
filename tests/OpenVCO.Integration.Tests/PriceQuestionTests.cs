using System.Globalization;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Answers the question whether the player pays (ClientSession.AskToPay).</summary>
internal static class PriceQuestion
{
    /// <summary>Text and answers of a price question, or null for another message.</summary>
    public static (string Text, string Yes, string No)? Of(ScriptMessage message)
    {
        if (!message.Text.StartsWith("ShowQBox ", StringComparison.Ordinal)) return null;
        string[] parts = message.Text[9..].Split(ScriptText.FieldSeparator);
        return parts.Length > 2 && parts[1].StartsWith(ClientSession.PayAnswerCommand, StringComparison.Ordinal) ? (parts[0], parts[1], parts[2]) : null;
    }

    /// <summary>Does what costs silver, waits for the question and says yes. Returns the question.</summary>
    public static async Task<string> PayAsync(this GameClient client, Action order)
    {
        (string Text, string Yes, string No)? asked = null;
        void Read(ScriptMessage message) => asked ??= Of(message);
        client.ScriptReceived += Read;
        try
        {
            order();
            Assert.True(await client.PumpUntilAsync(() => asked != null, TimeSpan.FromSeconds(10)), "the price was not asked");
        }
        finally
        {
            client.ScriptReceived -= Read;
        }
        client.Command(asked!.Value.Yes);
        return asked.Value.Text;
    }

    /// <summary>Talks to the person who waits for a task and, when its sum is asked about, hands it in as after a yes. For tests
    /// that stand nowhere near him: that he must be near is QuestPriceTests'.</summary>
    public static void HandInAndPay(this ClientSession session, QuestDefinition quest)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        System.Reflection.FieldInfo question = typeof(ClientSession).GetField("_payment", hidden)!;
        question.SetValue(session, null);
        session.OnNpcTalked(quest.ReturnTo);
        if (quest.Fee < ClientSession.AskSilverFrom || question.GetValue(session) == null) return;
        question.SetValue(session, null);
        typeof(ClientSession).GetMethod("HandInQuest", hidden)!.Invoke(session, [quest, session.Character.Quests.First(q => q.Id == quest.Id), null, true]);
    }
}

/// <summary>
/// The guard of Goree names his 100,000 silver and waits for a yes (coordinator 2026-12-30; before, whoever stepped into the
/// door had paid). The Honor Arena, a siege and a fleet ask in the same way: their own tests answer with PriceQuestion.PayAsync.
/// </summary>
[Collection("server")]
public sealed class PriceQuestionTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Dakar = 1038002, Goree = 1038020;
    private const string Paid = "You pay 100,000 silver coins to pass.";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private ServerContext Context => fixture.Server!.Context;
    private SceneLink Door => SceneLinks.Load(Context.Settings).Links.Single(l => l.Scene == Dakar && l.TargetScene == Goree);

    private sealed class Visitor(GameClient client, string name) : IDisposable
    {
        public GameClient Client { get; } = client;
        public string Name { get; } = name;
        public List<(string Text, string Yes, string No)> Asked { get; } = [];
        public List<string> Heard { get; } = [];
        public void Dispose() => Client.Dispose();
    }

    private T On<T>(Visitor v, Func<ClientSession, T> look)
    {
        lock (Context.World.Sync) return look(Context.World.FindPlayer(v.Name)!);
    }

    private int Silver(Visitor v) => On(v, s => (int)s.Money);

    private static Task Pump(Visitor v, int ms) => v.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private async Task<Visitor> JoinAsync(string name, int? silver)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        var visitor = new Visitor(client, name);
        client.ScriptReceived += m => { if (PriceQuestion.Of(m) is { } asked) visitor.Asked.Add(asked); };
        client.SystemMessageReceived += m => { visitor.Heard.Add(m.Text); output.WriteLine(m.Text); };
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        if (silver is not { } purse) return visitor;
        // the purse of a new captain earns him "Heavy Pockets" and 200 silver once: that comes before the counting
        On(visitor, s => { s.SetMoney(purse); return 0; });
        Assert.True(await client.PumpUntilAsync(() => visitor.Heard.Any(t => t.Contains("Heavy Pockets")), Wait), "no Heavy Pockets");
        On(visitor, s => { s.SetMoney(purse); return 0; });
        client.Say("/go " + Dakar);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Dakar && client.World.Self.MoveCount > 0, Wait), "not in Dakar");
        await Pump(visitor, 300);
        return visitor;
    }

    private async Task GoToDoorAsync(Visitor v, float away = 0f)
    {
        v.Client.Say(string.Create(CultureInfo.InvariantCulture, $"/tp {Door.X + away} {Door.Z}"));
        await Pump(v, 400);
    }

    private async Task AskAsync(Visitor v)
    {
        int before = v.Asked.Count;
        await GoToDoorAsync(v);
        v.Client.Interact(Door.Id);
        Assert.True(await v.Client.PumpUntilAsync(() => v.Asked.Count > before, Wait), "the guard did not ask");
        Assert.Equal(Dakar, v.Client.World.SceneId);
    }

    [Client070InstallFact]
    public async Task No_costs_nothing_and_a_double_yes_pays_once()
    {
        using Visitor v = await JoinAsync("goreeasks", 250_000);
        await AskAsync(v);
        Assert.Equal("The guard asks 100,000 silver coins to let you in. Do you pay?", v.Asked[0].Text);
        Assert.Equal(250_000, Silver(v));

        v.Client.Command(v.Asked[0].No);
        await Pump(v, 600);
        Assert.Equal((Dakar, 250_000, 1), (v.Client.World.SceneId, Silver(v), v.Asked.Count));

        // a click asks again at once; the box of before is worth nothing
        await AskAsync(v);
        v.Client.Command(v.Asked[0].Yes);
        await Pump(v, 600);
        Assert.Equal((Dakar, 250_000), (v.Client.World.SceneId, Silver(v)));

        v.Client.Command(v.Asked[1].Yes);
        v.Client.Command(v.Asked[1].Yes);
        Assert.True(await v.Client.PumpUntilAsync(() => v.Client.World.SceneId == Goree, Wait), "not let in");
        v.Client.Command(v.Asked[1].Yes);
        await Pump(v, 600);
        Assert.Equal((Goree, 2, 1), (v.Client.World.SceneId, v.Asked.Count, v.Heard.Count(t => t == Paid)));
        Assert.InRange(Silver(v), 150_000, 151_000); // a first visit may earn a little silver of its own
    }

    [Client070InstallFact]
    public async Task A_yes_from_afar_or_with_an_empty_purse_pays_nothing()
    {
        using Visitor v = await JoinAsync("goreeafar", 100_000);
        await AskAsync(v);
        await GoToDoorAsync(v, 30f);
        Assert.True(On(v, s => Door.DistanceTo(s.Mover!.Now().X, s.Mover.Now().Z)) > 15f, "still at the door");
        v.Client.Command(v.Asked[^1].Yes);
        Assert.True(await v.Client.PumpUntilAsync(() => v.Heard.Any(t => t.Contains("You have left the door")), Wait), "no word about the door");
        Assert.Equal((Dakar, 100_000), (v.Client.World.SceneId, Silver(v)));

        await AskAsync(v);
        On(v, s => { s.SetMoney(99_999); return 0; });
        v.Client.Command(v.Asked[^1].Yes);
        Assert.True(await v.Client.PumpUntilAsync(() => v.Heard.Contains("The guard asks 100,000 silver coins to let you in."), Wait), "the price was not named");
        Assert.Equal((Dakar, 99_999), (v.Client.World.SceneId, Silver(v)));

        // too little from the start: the line, no question
        int asked = v.Asked.Count;
        await Pump(v, 5500);
        v.Client.Interact(Door.Id);
        await Pump(v, 800);
        Assert.Equal((asked, Dakar, 99_999), (v.Asked.Count, v.Client.World.SceneId, Silver(v)));
    }

    [Client070InstallFact]
    public async Task Free_entry_is_not_asked_about()
    {
        using Visitor v = await JoinAsync("goreegratis", 250_000);
        On(v, s => { s.Character.Quests.Add(new QuestProgress { Id = 9620901 }); return 0; });
        await GoToDoorAsync(v);
        v.Client.Interact(Door.Id);
        Assert.True(await v.Client.PumpUntilAsync(() => v.Client.World.SceneId == Goree, Wait), "not let in");
        Assert.Equal((0, 0), (v.Asked.Count, v.Heard.Count(t => t == Paid)));
        Assert.InRange(Silver(v), 250_000, 251_000);
    }

    [Client070InstallFact]
    public async Task A_lost_connection_takes_no_silver()
    {
        string yes;
        using (Visitor v = await JoinAsync("goreelost", 250_000))
        {
            await AskAsync(v);
            yes = v.Asked[0].Yes;
        }
        await GameClock.Delay(1500);
        using Visitor back = await JoinAsync("goreelost", null);
        back.Client.Command(yes);
        await Pump(back, 800);
        Assert.Equal(250_000, Silver(back));
        Assert.NotEqual(Goree, back.Client.World.SceneId);
    }

    /// <summary>Quest links, Find NPC and the bots walk with the Navigator: at the question it stops with the guard's words.</summary>
    [Client070InstallFact]
    public async Task A_route_stops_at_the_question_and_pays_nothing()
    {
        using Visitor v = await JoinAsync("goreeroute", 250_000);
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
            OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));
        var see = new BotPerception(v.Client, atlas, () => GameClient.Now);
        var nav = new Navigator(v.Client, see, TestEnvironment.ClientPath, output.WriteLine);
        nav.TravelTo(Goree);
        long end = GameClock.TickCount64 + 90_000;
        while (nav.Travelling && GameClock.TickCount64 < end)
        {
            v.Client.Pump();
            nav.Update();
            await GameClock.Delay(100);
        }
        Assert.Equal(NavStatus.Failed, nav.TravelStatus);
        Assert.Contains("The guard asks 100,000 silver coins to let you in. Do you pay?", nav.LastFailure);
        await Pump(v, 1500);
        Assert.Equal((1, Dakar, 250_000), (v.Asked.Count, v.Client.World.SceneId, Silver(v)));

        // his own yes still counts
        v.Client.Command(v.Asked[0].Yes);
        Assert.True(await v.Client.PumpUntilAsync(() => v.Client.World.SceneId == Goree, Wait), "not let in");
        Assert.InRange(Silver(v), 150_000, 151_000);
        Assert.True(Navigator.IsDoorRefusal("The guard asks 100,000 silver coins to let you in."));
    }
}
