using OpenVCO.Client;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The pirates' bribe box is resolved by the server on every path that is not one of its own buttons (docs/sea-combat.md
/// "Bribe"): paid or refused from the chat line (/bribe), no answer in time, battle joined, the captain got away, a scene
/// change. Each sends SeaEvent BribeClosed &lt;reason&gt; and an MBox with the outcome, which replaces the Yes/No question in
/// the client's single message box; answering through the box itself sends neither.
/// </summary>
[Collection("server")]
public sealed class BribeBoxTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BribeBoxTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private sealed class Captain : IDisposable
    {
        public required GameClient Client { get; init; }
        public List<string> Scripts { get; } = [];
        public List<string> Lines { get; } = [];
        public void Dispose() => Client.Dispose();
        public bool Has(string verb, string fragment) { lock (Scripts) return Scripts.Any(s => s.StartsWith(verb, StringComparison.Ordinal) && s.Contains(fragment, StringComparison.OrdinalIgnoreCase)); }
        public int Count(string verb) { lock (Scripts) return Scripts.Count(s => s.StartsWith(verb + " ", StringComparison.Ordinal) || s == verb); }
    }

    private async Task<Captain> AmbushedAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var captain = new Captain { Client = client };
        client.ScriptReceived += m => { lock (captain.Scripts) captain.Scripts.Add(m.Text); };
        client.SystemMessageReceived += m => { lock (captain.Lines) captain.Lines.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        client.Say("/ship 1024003");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024003 && client.World.Self.MoveCount > 0, Wait), "not at sea");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        lock (World.Sync) Session(client).SetMoney(100_000);
        client.Say("/encounter raiding");
        Assert.True(await client.PumpUntilAsync(() => captain.Has("ShowQBox", "PirateAnswer 1"), Wait), "no bribe box");
        return captain;
    }

    private ClientSession Session(GameClient client)
        => World.Sessions.First(s => s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase) && s.InWorld);

    private void Clear(ClientSession session)
    {
        lock (World.Sync) foreach (SeaNpcState ship in SeaWorld.Of(Context).EncounterShipsOf(session).ToList()) SeaWorld.Of(Context).Despawn(ship.Definition.Id);
    }

    [ClientInstallFact]
    public async Task Paying_from_the_chat_line_resolves_the_box()
    {
        using Captain captain = await AmbushedAsync("bribechat");
        long before;
        lock (World.Sync) before = Session(captain.Client).Money;
        captain.Client.Say("/bribe pay");
        Assert.True(await captain.Client.PumpUntilAsync(() => captain.Has("MBox", "paid"), Wait), "no MBox after /bribe pay");
        Assert.True(captain.Has("SeaEvent", "BribeClosed"), "no SeaEvent BribeClosed");
        lock (World.Sync)
        {
            Assert.True(Session(captain.Client).Money < before);
            Assert.Null(SeaWorld.Of(Context).PendingFor(Session(captain.Client)));
        }
    }

    [ClientInstallFact]
    public async Task Answering_through_the_box_sends_no_close()
    {
        using Captain captain = await AmbushedAsync("bribebox");
        captain.Client.Command(SeaWorld.PirateAnswerCommand + " 1");
        Assert.True(await captain.Client.PumpUntilAsync(() => captain.Has("SeaEvent", "Bribed"), Wait), "not bribed");
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(800));
        Assert.Equal(0, captain.Count("MBox"));
        Assert.False(captain.Has("SeaEvent", "BribeClosed"));
    }

    [ClientInstallFact]
    public async Task Refusing_from_the_chat_line_and_no_answer_both_start_the_fight_and_resolve_the_box()
    {
        using (Captain captain = await AmbushedAsync("bribefight"))
        {
            captain.Client.Say("/bribe refuse");
            Assert.True(await captain.Client.PumpUntilAsync(() => captain.Has("MBox", "refused"), Wait), "no MBox after /bribe refuse");
            Assert.True(await captain.Client.PumpUntilAsync(() => SeaWorld.Of(Context).EncounterShipsOf(Session(captain.Client)).Any(), Wait), "no fight");
            Clear(Session(captain.Client));
        }
        SeaWorld sea = SeaWorld.Of(Context);
        int seconds = sea.Combat.Encounters.AnswerSeconds;
        try
        {
            sea.Combat.Encounters.AnswerSeconds = 1;
            using Captain late = await AmbushedAsync("bribelate");
            Assert.True(await late.Client.PumpUntilAsync(() => late.Has("MBox", "no answer"), Wait), "no MBox after the deadline");
            Assert.True(late.Has("SeaEvent", "BribeClosed"));
            Clear(Session(late.Client));
        }
        finally
        {
            sea.Combat.Encounters.AnswerSeconds = seconds;
        }
    }

    [ClientInstallFact]
    public async Task Battle_joined_and_a_scene_change_resolve_the_box()
    {
        using (Captain captain = await AmbushedAsync("bribeshot"))
        {
            lock (World.Sync) Session(captain.Client).MarkAttacked();
            Assert.True(await captain.Client.PumpUntilAsync(() => captain.Has("MBox", "battle is joined"), Wait), "no MBox when attacked");
            Clear(Session(captain.Client));
        }
        SeaWorld sea = SeaWorld.Of(Context);
        float escape = sea.Combat.Encounters.EscapeDistance;
        try
        {
            using Captain runner = await AmbushedAsync("bribeflee");
            sea.Combat.Encounters.EscapeDistance = 5f;
            (float x, float z) = (runner.Client.World.Self.X, runner.Client.World.Self.Z);
            runner.Client.Say(FormattableString.Invariant($"/tp {x + 30:F1} {z:F1} hold"));
            Assert.True(await runner.Client.PumpUntilAsync(() => runner.Has("MBox", "slip away"), Wait), "no MBox after getting away");
            lock (World.Sync) Assert.Empty(sea.EncounterShipsOf(Session(runner.Client)));
        }
        finally
        {
            sea.Combat.Encounters.EscapeDistance = escape;
        }
        using (Captain captain = await AmbushedAsync("bribeleave"))
        {
            lock (World.Sync) Session(captain.Client).Travel(1026003);
            Assert.True(await captain.Client.PumpUntilAsync(() => captain.Client.World.SceneId == 1026003, Wait), "no scene change");
            Assert.True(await captain.Client.PumpUntilAsync(() => captain.Has("MBox", "lose sight"), Wait), "no MBox after the scene change");
            lock (World.Sync) Assert.Null(SeaWorld.Of(Context).PendingFor(Session(captain.Client)));
        }
    }
}
