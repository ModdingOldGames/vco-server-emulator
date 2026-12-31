using OpenVCO.Bots;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Crime and punishment after the combat/instances REA (docs/research/bbo-combat-instances-rea.md): Resipiscence turns a
/// pink name blue after three minutes standing still (0.70 Suspend.ini [Resipiscence1]), a prison term is served in online
/// time (BBO 203 help "online hours"), and a parry halves a landed blow (0.70 sheet tooltip Other_000010481).
/// </summary>
[Collection("server")]
public sealed class PvpJailRulesTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly Dictionary<GameClient, List<string>> _messages = new();

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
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

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    private ClientSession Session(string name) => OnServer(context => context.World.FindPlayer(name)!);

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    [ClientInstallFact]
    public async Task Resipiscence_turns_a_pink_name_blue_when_the_captain_keeps_still_and_a_move_or_attack_stops_it()
    {
        PvpRules pvp = OnServer(context => context.Data.Rules.Pvp);
        int seconds = pvp.ResipiscenceSeconds;
        float sight = pvp.GuardSight;
        Assert.Equal(180, seconds); // 0.70 Suspend.ini [Resipiscence1]: "in 3 minutes"
        using GameClient client = await JoinAsync("itrepent");
        try
        {
            pvp.ResipiscenceSeconds = 3;
            pvp.GuardSight = 0f; // a guard passing the arrival spot would arrest the captain while his name is red or pink
            // a blue name has nothing to repent, a red one cannot
            client.Command("Resipiscence");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "nothing to repent"), Wait));
            OnServer(_ => { Session("Itrepent").Character.Notoriety = pvp.RedNotoriety; return 0; });
            client.Command("Resipiscence");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "only turns a pink name blue"), Wait));

            // pink, still: blue after the time
            OnServer(_ => { Session("Itrepent").Character.Notoriety = pvp.PinkNotoriety; return 0; });
            client.Command("Resipiscence");
            Assert.True(await client.PumpUntilAsync(() => OnServer(_ => Session("Itrepent").Repenting), Wait), "Resipiscence did not start");
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "Resipiscence is complete"), TimeSpan.FromSeconds(15)), "no blue name after keeping still");
            Assert.Equal(0, OnServer(_ => Session("Itrepent").Notoriety));
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Notoriety") == 0, Wait));

            // a move stops it
            OnServer(_ => { Session("Itrepent").Character.Notoriety = pvp.PinkNotoriety; return 0; });
            client.Command("Resipiscence");
            Assert.True(await client.PumpUntilAsync(() => OnServer(_ => Session("Itrepent").Repenting), Wait));
            client.MoveTo(client.World.Self.X + 3f, client.World.Self.Z);
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "interrupted: you moved"), Wait), "a move did not stop Resipiscence");
            Assert.False(OnServer(_ => Session("Itrepent").Repenting));
            await Pump(client, 4000);
            Assert.Equal(pvp.PinkNotoriety, OnServer(_ => Session("Itrepent").Notoriety));

            // so does an attack
            await Pump(client, 1500);
            client.Command("Resipiscence");
            Assert.True(await client.PumpUntilAsync(() => OnServer(_ => Session("Itrepent").Repenting), Wait));
            OnServer(_ => { Session("Itrepent").MarkAttacked(); return 0; });
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "interrupted: you were attacked"), Wait), "an attack did not stop Resipiscence");
            Assert.Equal(pvp.PinkNotoriety, OnServer(_ => Session("Itrepent").Notoriety));
        }
        finally
        {
            pvp.ResipiscenceSeconds = seconds;
            pvp.GuardSight = sight;
            OnServer(_ => { Session("Itrepent").Character.Notoriety = 0; return 0; });
        }
    }

    [ClientInstallFact]
    public async Task A_prison_term_counts_only_time_online()
    {
        PvpRules pvp = OnServer(context => context.Data.Rules.Pvp);
        GameClient client = await JoinAsync("itinmate");
        try
        {
            OnServer(_ => { ClientSession s = Session("Itinmate"); s.Character.Notoriety = pvp.RedNotoriety; s.Arrest("The test guards seize you"); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == pvp.PrisonScene, Wait), "not taken to prison");
            // the term is a count of seconds, not a clock deadline
            Assert.Equal(0, OnServer(_ => Session("Itinmate").Character.PrisonUntil));
            Assert.InRange(OnServer(_ => Session("Itinmate").Character.PrisonSecondsLeft), PvpRules.PrisonMinutes(pvp, 1) * 60L - 5, PvpRules.PrisonMinutes(pvp, 1) * 60L);
            Assert.True(Heard(client, "Only time you spend online counts"));

            // six seconds left, then away for longer than that: still a prisoner on return
            OnServer(_ => { Session("Itinmate").Character.PrisonSecondsLeft = 6; Session("Itinmate").Save(); return 0; });
            client.Dispose();
            await Task.Delay(TimeSpan.FromSeconds(9));
            client = await JoinAsync("itinmate");
            Assert.True(OnServer(_ => Session("Itinmate").Imprisoned), "offline time was counted toward the term");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == pvp.PrisonScene, Wait), "not back in prison after the relog");
            // served online, the door opens
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == pvp.ReleaseScene, TimeSpan.FromSeconds(20)), "not released after the online term");
            Assert.False(OnServer(_ => Session("Itinmate").Imprisoned));
            Assert.True(Heard(client, "Your term is over"));
        }
        finally
        {
            OnServer(_ => { if (Session("Itinmate") is { } s) { s.Character.PrisonSecondsLeft = 0; s.Character.Notoriety = 0; } return 0; });
            client.Dispose();
        }
    }

    /// <summary>120 minutes x murders squared [2007], at most 480 [Reborn 2026-12-26]; 300 notoriety once gave 20 years.</summary>
    [Theory]
    [InlineData(1, 120)]
    [InlineData(2, 120)]
    [InlineData(3, 480)]
    [InlineData(300, 480)]
    public void A_prison_term_is_eight_hours_at_most(int notoriety, int minutes)
        => Assert.Equal(minutes, PvpRules.PrisonMinutes(PvpRules.Default, PvpRules.Murders(PvpRules.Default, notoriety)));

    [Fact]
    public void Without_a_cap_the_term_grows_with_the_square_of_the_murders()
    {
        var rules = new PvpRules { PrisonMinutesMax = 0 };
        Assert.Equal(1080, PvpRules.PrisonMinutes(rules, 3));
        Assert.True(PvpRules.PrisonMinutes(rules, 1_000_000) > 0, "an overflow");
    }

    [ClientInstallFact]
    public async Task A_longer_term_from_before_the_cap_comes_down_to_eight_hours()
    {
        using GameClient client = await JoinAsync("itlongterm");
        try
        {
            OnServer(_ => { Session("Itlongterm").Character.PrisonSecondsLeft = 643_687_200; return 0; });
            Assert.True(await client.PumpUntilAsync(() => OnServer(_ => Session("Itlongterm").Character.PrisonSecondsLeft <= 480 * 60), Wait), "the long term stayed");
            Assert.InRange(OnServer(_ => Session("Itlongterm").Character.PrisonSecondsLeft), 480 * 60 - 10, 480 * 60);
            Assert.True(OnServer(_ => Session("Itlongterm").Imprisoned));
        }
        finally
        {
            OnServer(_ => { Session("Itlongterm").Release("test pardon"); return 0; });
            await Pump(client, 500);
        }
    }

    [ClientInstallFact]
    public async Task A_legacy_prison_deadline_becomes_the_online_seconds_left()
    {
        using GameClient client = await JoinAsync("itoldinmate");
        try
        {
            OnServer(_ =>
            {
                ClientSession s = Session("Itoldinmate");
                s.Character.PrisonUntil = GameClock.UnixSeconds + 3600;
                s.Character.PrisonSecondsLeft = 0;
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => OnServer(_ => Session("Itoldinmate").Character.PrisonUntil == 0), Wait), "the deadline was not converted");
            Assert.InRange(OnServer(_ => Session("Itoldinmate").Character.PrisonSecondsLeft), 3590, 3600);
            Assert.True(OnServer(_ => Session("Itoldinmate").Imprisoned));
        }
        finally
        {
            OnServer(_ => { Session("Itoldinmate").Release("test pardon"); return 0; });
            await Pump(client, 500);
        }
    }

    [ClientInstallFact]
    public async Task A_parry_halves_a_landed_blow_at_the_parry_rating_and_no_rating_never_parries()
    {
        using GameClient client = await JoinAsync("itparry");
        const int Blows = 4000;
        var (none, someParried, someDamage, capped) = OnServer(context =>
        {
            ClientSession s = Session("Itparry");
            int noRating = Enumerable.Range(0, Blows).Count(_ => { s.DefendBlow(100, out bool p); return p; });
            Assert.True(s.ApplyBuff("BF2060", 300), "parry buff"); // God Slaying (Rank 4): parry rating 10
            int parried = 0, damage = 0;
            for (int i = 0; i < Blows; i++)
            {
                int taken = s.DefendBlow(100, out bool p);
                if (p) { parried++; damage = taken; }
                else Assert.Equal(100, taken);
            }
            int cap = context.Data.Rules.Combat.ParryCapPercent;
            context.Data.Rules.Combat.ParryCapPercent = 2;
            int cappedCount = Enumerable.Range(0, Blows).Count(_ => { s.DefendBlow(100, out bool p); return p; });
            context.Data.Rules.Combat.ParryCapPercent = cap;
            return (noRating, parried, damage, cappedCount);
        });
        Assert.Equal(0, none);
        Assert.InRange(someParried, Blows * 6 / 100, Blows * 14 / 100); // 10 %
        Assert.Equal(50, someDamage); // "take only half of the damage"
        Assert.InRange(capped, 0, Blows * 4 / 100); // capped at 2 %
    }

    private static readonly Lazy<OpenVCO.Bots.Knowledge.WorldAtlas> LazyAtlas = new(() => OpenVCO.Bots.Knowledge.WorldAtlas.Load(
        Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    [ClientInstallFact]
    public async Task A_bot_with_a_pink_name_stands_still_for_Resipiscence_and_turns_blue()
    {
        var server = fixture.Server!;
        PvpRules pvp = OnServer(context => context.Data.Rules.Pvp);
        int seconds = pvp.ResipiscenceSeconds;
        float sight = pvp.GuardSight;
        Persona persona = PersonaCatalog.Adventurer();
        foreach (string key in persona.Weights.Keys.ToList()) if (key is not ("Defend" or "Rest")) persona.Weights[key] = 0;
        persona = persona.Clone("Penitent");
        server.Settings.Bots.CharacterNames[BotRunner.AccountName("ovbotrep", 1)] = persona.CharacterName;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = "ovbotrep", Seed = 51, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ => PersonaBrain.Create(persona));
        var said = new List<string>();
        runner.Log += line => { lock (said) said.Add(line); };
        using var stop = GameWait.Timeout(TimeSpan.FromSeconds(90));
        Task running = runner.RunAsync(1, stop.Token);
        try
        {
            pvp.ResipiscenceSeconds = 5;
            pvp.GuardSight = 0f; // a guard on patrol by the arrival spot would arrest the bot on its way out of town
            Assert.True(await WaitAsync(() => OnServer(context => context.World.FindPlayer("Penitent") is { InWorld: true }), TimeSpan.FromSeconds(30)), "the bot never came in");
            await GameClock.Delay(2000);
            OnServer(context =>
            {
                ClientSession bot = context.World.FindPlayer("Penitent")!;
                bot.Character.Notoriety = pvp.PinkNotoriety;
                bot.SetProperty("Notoriety", pvp.PinkNotoriety, visibleToOthers: true);
                return 0;
            });
            Assert.True(await WaitAsync(() => OnServer(context => context.World.FindPlayer("Penitent")!.Repenting), TimeSpan.FromSeconds(20)),
                "the bot did not begin Resipiscence: " + OnServer(context => context.World.FindPlayer("Penitent") is { } bot
                    ? $"scene {bot.Scene}, notoriety {bot.Notoriety}, HP {bot.Hp}/{bot.MaxHp}, imprisoned {bot.Imprisoned}" : "gone") + "; the bot: " + string.Join(" | ", said.ToArray().TakeLast(8)));
            Assert.True(await WaitAsync(() => OnServer(context => context.World.FindPlayer("Penitent")!.Notoriety == 0), TimeSpan.FromSeconds(30)), "the bot's name did not turn blue");
        }
        finally
        {
            pvp.ResipiscenceSeconds = seconds;
            pvp.GuardSight = sight;
            stop.Cancel();
            try { await running; } catch (OperationCanceledException) { }
        }
    }

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            if (condition()) return true;
            await GameClock.Delay(250);
        }
        return condition();
    }
}
