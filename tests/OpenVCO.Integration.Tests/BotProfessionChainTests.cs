using System.Text.Json;
using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Sessions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A player bot plays the Profession Mentor's chain (0.70 "The Birth of New Hero" 740 to "Slay Pirates" 766) as a player
/// does: chooses its route, takes lessons, hunts on land and at sea, buys the articles at the shops (another port by sea),
/// hires sailors, pays in a deposit and hands each step in. Two shortcuts, both logged: 746 asks for Jute a novice cannot
/// grow (a content gap, reported), so the test hands the plants over; and a sea-battle step (sinking ships: 757, 760, 763,
/// 766 and the sea side quests) is credited by the test once the bot has sunk one of its ships, since sinking twenty with
/// a starter ship (two guns a side, Sea Battle 1) takes hours. 757 and 766 (level 8 and 15 ships) must see a real sinking;
/// 760's captains and 763's Steel Tooth / Golden Eye ships (level 25 and 35) are beyond a novice and are credited after
/// 24 game minutes of trying. 761's level-15 wolf packs out-class a novice's gear (about one kill in fifteen game minutes):
/// the rest is credited once the bot has killed three of them or tried for 36 game minutes, and 762's Wolf Hide (their
/// drop) is handed over after 24 game minutes.
/// <para>
/// The whole chain is six to eight hours of game time. It is played in segments (<see cref="Segments"/>), one test class
/// each so the shards run them side by side: a segment after the first starts from the character the bot itself had when
/// it finished the step before (a saved record in tests/OpenVCO.Integration.Tests/Fixtures/profession-chain/before-N.json:
/// levels, skills, ship, bags, silver, position and the open step), and plays on to its last step. The game clock runs
/// <see cref="Speed"/> times faster than real time (server, headless client and bot share it), and every timer of the test
/// counts game time, so a segment sees the same game as at real time.
/// </para>
/// <para>
/// OPENVCO_CHAIN_FULL=1 runs <see cref="BotProfessionChainTests"/>: the whole chain in one go (13 minutes), which also
/// writes the segment records anew (after a content change that makes them stale); with OPENVCO_CHAIN_FROM=n (a segment
/// start) it starts from that segment's record. OPENVCO_CHAIN_WRITE=1 makes a segment
/// write the record of the segment after it. OPENVCO_CHAIN_LOG=path appends the log to a file.
/// </para>
/// </summary>
public abstract class BotProfessionChainSegment
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    protected BotProfessionChainSegment(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    /// <summary>The first step of each segment (each ends at the step before the next one, the last at 766).</summary>
    public static readonly int[] Segments = [ClientSession.ProfessionQuestId, 745, 746, 752, 753, 757, 761, 764];

    /// <summary>Game seconds per real second while a segment plays (OPENVCO_CHAIN_SPEED overrides it, to try another).</summary>
    public static readonly double Speed = double.TryParse(Environment.GetEnvironmentVariable("OPENVCO_CHAIN_SPEED"), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out double speed) && speed >= 1 ? speed : 30;

    /// <summary>Real time a segment may take before it is stopped and failed (none has needed half of it).</summary>
    public static readonly TimeSpan HardLimit = TimeSpan.FromMinutes(12);

    public static string SnapshotPath(int step) => Path.Combine(TestEnvironment.RepositoryRoot, "tests", "OpenVCO.Integration.Tests", "Fixtures", "profession-chain", $"before-{step}.json");

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private readonly List<string> _lines = new();

    /// <summary>761 "Genoa is seeking help 1": the level-15 wolf packs (see the land shortcut in the test).</summary>
    private const int WolfStep = 761, HideStep = 762, WolvesKilled = 3;

    /// <summary>Wolf Hide, 762's article.</summary>
    private const string WolfHide = "IDName00000970";

    // game time the test lets the bot try before it credits a step (what four and six real minutes were at speed 6)
    private static readonly TimeSpan BeyondTrying = TimeSpan.FromMinutes(24), WolvesTrying = TimeSpan.FromMinutes(36), HideTrying = TimeSpan.FromMinutes(24);

    // a step that never ends (the bot stuck on one need) fails the segment after this much game time: no step has taken
    // more than about 130 game minutes
    private static readonly TimeSpan StallLimit = TimeSpan.FromMinutes(150);

    private void Say(string line)
    {
        string text = $"{GameClock.Now:HH:mm:ss.f} {line}";
        lock (_lines) _lines.Add(text);
        try { _output.WriteLine(text); } catch (InvalidOperationException) { }
        if (Environment.GetEnvironmentVariable("OPENVCO_CHAIN_LOG") is { Length: > 0 } path)
            lock (_lines) File.AppendAllText(path, text + Environment.NewLine);
    }

    private ClientSession? Session(string name)
    {
        lock (_fixture.Server!.Context.World.Sync) return _fixture.Server.Context.World.FindPlayer(name);
    }

    private const int First = ClientSession.ProfessionQuestId, Last = 766;

    /// <summary>A step that asks for ships sunk (its targets are ships).</summary>
    private static bool SeaKill(QuestDefinition q)
        => q.Kind == QuestKind.Kill && q.Targets.Select(t => t.Name).DefaultIfEmpty(q.TargetName).All(name => name.Contains(" Ship"));

    private static bool Writing => Environment.GetEnvironmentVariable("OPENVCO_CHAIN_WRITE") == "1";

    /// <summary>Saves the character as the start of the segment that begins at <paramref name="next"/>.</summary>
    private void WriteSnapshot(ClientSession s, int next)
    {
        s.Save();
        string path = SnapshotPath(next);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(s.Character, EmulatorSettings.Json));
        Say($"wrote {Path.GetFileName(path)} (scene {s.Character.Scene}, open {string.Join(",", s.Character.Quests.Select(q => q.Id))})");
    }

    /// <summary>The bot plays the steps <paramref name="from"/> to <paramref name="to"/>; with <paramref name="snapshots"/>
    /// it writes the record of every segment start it passes.</summary>
    protected async Task PlayAsync(int from, int to, bool snapshots = false)
    {
        var server = _fixture.Server!;
        Persona persona = PersonaCatalog.Adventurer();
        foreach (string key in persona.Weights.Keys.ToList())
            if (key is not ("Quest" or "Grind" or "Defend" or "Rest")) persona.Weights[key] = 0;
        bool whole = to - from > 10;
        persona = persona.Clone(whole ? "Mentora" : "Mentora" + from);
        string prefix = whole ? "ovbotpc" : "ovbotpc" + from;
        string account = BotRunner.AccountName(prefix, 1);
        server.Settings.Bots.CharacterNames[account] = persona.CharacterName;
        QuestBook book = QuestBook.For(server.Context.Settings);
        if (from > First)
        {
            string path = SnapshotPath(from);
            Assert.True(File.Exists(path), $"{path} is missing: run the chain with OPENVCO_CHAIN_FULL=1 to write the segment records");
            CharacterRecord record = JsonSerializer.Deserialize<CharacterRecord>(File.ReadAllText(path), EmulatorSettings.Json)!;
            record.Name = persona.CharacterName;
            Assert.True(record.CompletedQuests.Any(q => q.Id == from - 1), $"{Path.GetFileName(path)} has not done {from - 1}");
            lock (server.Context.World.Sync)
            {
                List<CharacterRecord> characters = server.Context.Accounts.Characters(account);
                characters.Clear();
                characters.Add(record);
                server.Context.Accounts.Save();
            }
            Say($"starting at {from} from {Path.GetFileName(path)}: open {string.Join(",", record.Quests.Select(q => q.Id))}, silver {record.Money}");
        }
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = prefix, Seed = 766 + (from - First), ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ => PersonaBrain.Create(persona));
        runner.Log += Say;
        // real time: nothing can hold a shard longer than this
        TimeSpan hardLimit = whole ? TimeSpan.FromMinutes(90) : HardLimit;
        using var stop = new CancellationTokenSource(hardLimit + TimeSpan.FromMinutes(1));
        Task running = runner.RunAsync(1, stop.Token);
        using IDisposable faster = GameClock.Faster(Speed);
        var done = new HashSet<int>();
        DateTime nextState = GameClock.UtcNow;
        bool plantsGiven = false;
        bool opened = from == First;
        var seaSince = new Dictionary<int, DateTime>();
        var sankFor = new HashSet<int>();
        DateTime? hideSince = null, wolvesSince = null;
        bool hideGiven = false;
        DateTime deadline = DateTime.UtcNow + hardLimit;
        DateTime lastStep = GameClock.UtcNow;
        string stalled = "";
        var written = new HashSet<int>();
        while (!done.Contains(to) && !running.IsCompleted)
        {
            if (DateTime.UtcNow > deadline)
            {
                stalled = $"segment {from}-{to} not done within {hardLimit.TotalMinutes:0} real minutes (done: {string.Join(",", done.OrderBy(i => i))})";
                Say(stalled);
                break;
            }
            if (GameClock.UtcNow - lastStep > StallLimit)
            {
                stalled = $"no chain step done for {StallLimit.TotalMinutes:0} game minutes (done: {string.Join(",", done.OrderBy(i => i))})";
                Say(stalled);
                break;
            }
            await Task.Delay(100);
            ClientSession? s = Session(persona.CharacterName);
            if (s == null) continue;
            DateTime now = GameClock.UtcNow;
            // the saved step of a segment record is open when the bot logs in; one saved just before the follow-up came
            // (NewTask follow-ups wait for their step) gets it here
            if (!opened)
                lock (server.Context.World.Sync)
                {
                    opened = true;
                    if (!s.QuestCompleted(from) && s.Character.Quests.All(q => q.Id != from))
                    {
                        s.StartQuest(book.Find(from)!);
                        Say($"{from} started by the test");
                    }
                }
            if (now >= nextState)
            {
                nextState = now.AddSeconds(30 * 6);
                if (runner.Bots.Count > 0 && runner.Bots[0].Context is { } bc)
                    Say($"bot: at ({bc.Position.X:0},{bc.Position.Z:0}) travel {bc.Nav.TravelStatus} {bc.Nav.LastFailure} broadsides {bc.Stats.Broadsides} hits {bc.Stats.SeaTargetsHit} hull {bc.See.ShipHullRatio:P0}");
                lock (server.Context.World.Sync)
                    Say($"state: scene {s.Scene}{(s.AtSea ? " at sea" : "")}, open {string.Join(",", s.Character.Quests.Select(q => q.Id))}, silver {s.Money}, bank {s.Character.Bank}, sailors {s.Character.Sailors}, hold {s.ShipLoad}/{s.ShipLoadMax}"
                        + $" (aboard: {string.Join(" ", new[] { ViewId.ShipEquip, ViewId.ShipArticle, ViewId.Cargo }.SelectMany(view => s.Character.Bags?.GetValueOrDefault(view)?.Values ?? Enumerable.Empty<ItemStack>()).Concat(s.Character.Items?.Values ?? Enumerable.Empty<ItemStack>()).Where(i => ItemCatalog.Weight(i.Name) * i.Amount >= 5).Select(i => $"{i.Amount} {i.Name}"))})"
                        + string.Concat(s.Character.Quests.Select(p => (p, q: book.Find(p.Id))).Where(x => x.q != null).Select(x =>
                            $"; {x.p.Id}: kills {x.p.Count}{(x.p.Counts is { Count: > 0 } c ? " (" + string.Join(" ", c.Select(k => $"{k.Key} {k.Value}")) + ")" : "")}"
                            + string.Concat(x.q!.Requires.Select(i => $", {i.Name} {s.Owned(i.Name)}/{i.Amount}")))));
            }
            // 746 "Collect Special Plants" asks for Jute, a level-3 crop (Botany Study 3: Planting 13) that a novice cannot grow
            // and nobody sells or drops: a content gap of the chain (reported), so the test hands the plants over
            lock (server.Context.World.Sync)
                if (!plantsGiven && s.Character.Quests.Any(q => q.Id == 746))
                {
                    plantsGiven = s.GiveItem("IDName00000247", 4) && s.GiveItem("IDName00000245", 4);
                    Say("746: 4 Jute and 4 Linen given by the test");
                }
            // sea-battle steps: credited once the bot has sunk one of the ships (see the summary)
            lock (server.Context.World.Sync)
                foreach (QuestProgress open in s.Character.Quests.ToList())
                {
                    if (book.Find(open.Id) is not { } q || !SeaKill(q)) continue;
                    seaSince.TryAdd(q.Id, now);
                    bool sank = open.Count > 0 || (open.Counts?.Values.Sum() ?? 0) > 0;
                    bool beyond = q.Id is 760 or 763;
                    if (!sank && !(beyond && now - seaSince[q.Id] > BeyondTrying)) continue;
                    if (sank) sankFor.Add(q.Id);
                    foreach (QuestItem target in q.Targets.DefaultIfEmpty(new QuestItem { Name = q.TargetName, Amount = q.Count }))
                        for (int k = 0; k < Math.Max(1, target.Amount); k++) s.OnSeaNpcSunk(target.Name);
                    s.OnNpcTalked(q.ReturnTo);
                    Say($"{q.Id} {q.Name}: {(sank ? "the bot sank one of its ships" : "no ship sunk (beyond a novice)")}; the rest credited by the test"
                        + (s.QuestCompleted(q.Id) ? "" : " - NOT handed in"));
                }
            // 761: Genoa's suburb wolves (level 15) come in packs that out-class a novice's gear; the bot hunts them but rests
            // and flees between kills (about one kill in fifteen game minutes): credited once it has killed three of them or tried a while
            lock (server.Context.World.Sync)
                if (s.Character.Quests.FirstOrDefault(p => p.Id == WolfStep) is { } wolves && book.Find(WolfStep) is { } wq
                    && ((wolves.Counts?.Values.Sum() ?? 0) >= WolvesKilled || now - (wolvesSince ??= now) > WolvesTrying))
                {
                    int killed = wolves.Counts?.Values.Sum() ?? 0;
                    foreach (QuestItem target in wq.Targets)
                        for (int k = wolves.Counts?.GetValueOrDefault(target.Name) ?? 0; k < target.Amount; k++) s.OnSeaNpcSunk(target.Name);
                    s.OnNpcTalked(wq.ReturnTo);
                    Say($"{WolfStep} {wq.Name}: the bot killed {killed} of them; the rest credited by the test" + (s.QuestCompleted(WolfStep) ? "" : " - NOT handed in"));
                }
            // 762 asks for a Wolf Hide, a drop of the same packs (30%, the Wolf Lord 60%): handed over after a while of trying
            lock (server.Context.World.Sync)
                if (!hideGiven && s.Character.Quests.Any(p => p.Id == HideStep))
                {
                    hideSince ??= now;
                    if (now - hideSince > HideTrying && s.Owned(WolfHide) == 0)
                    {
                        hideGiven = s.GiveItem(WolfHide, 1);
                        Say($"{HideStep}: a Wolf Hide given by the test");
                    }
                }
            List<int> completed;
            lock (server.Context.World.Sync) completed = s.Character.CompletedQuests.Select(q => q.Id).Where(id => id is >= First and <= Last).ToList();
            foreach (int id in completed.Where(done.Add).Where(id => id >= from)) lock (server.Context.World.Sync)
            {
                lastStep = now;
                Say($"== chain step {id} done: vocation {s.Properties.Int("WorkLevel")}, total level {s.Properties.Int("Level")}, silver {s.Money}, sea battle {s.SkillLevel("SKILL_SEABATTLE")}");
            }
            // the record a later segment starts from: written once the step before it is done and its own step is open
            if (snapshots || Writing)
                lock (server.Context.World.Sync)
                    foreach (int next in Segments.Where(n => n > from && n <= to + 1 && n <= Last && !written.Contains(n) && done.Contains(n - 1)))
                        if (s.Character.Quests.Any(q => q.Id == next) || now - lastStep > TimeSpan.FromMinutes(1))
                        {
                            written.Add(next);
                            WriteSnapshot(s, next);
                        }
        }
        stop.Cancel();
        // the bot loop ends at its next tick once cancelled: never wait on it for ever
        try { await running.WaitAsync(TimeSpan.FromMinutes(2)); }
        catch (OperationCanceledException) { }
        catch (TimeoutException) { Assert.Fail("the bot did not stop within two minutes of the cancel"); }
        Assert.True(stalled.Length == 0, stalled);
        Say("completed: " + string.Join(",", done.OrderBy(i => i)) + (runner.Bots.Count > 0 ? " / " + runner.Bots[0].Stats : ""));
        for (int id = from; id <= to; id++) Assert.True(done.Contains(id), $"step {id} not completed (done: {string.Join(",", done.OrderBy(i => i))})");
        foreach (int id in new[] { 757, 766 }.Where(id => id >= from && id <= to))
            Assert.True(sankFor.Contains(id), $"{id}: the bot sank none of its ships");
    }
}

/// <summary>The whole chain in one go (OPENVCO_CHAIN_FULL=1): writes the segment records too.</summary>
[Collection("server")]
public sealed class BotProfessionChainTests : BotProfessionChainSegment
{
    public BotProfessionChainTests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ChainFullFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_chain_from_740_to_766()
        => PlayAsync(int.TryParse(Environment.GetEnvironmentVariable("OPENVCO_CHAIN_FROM"), out int from) && Segments.Contains(from) ? from : 740, 766, snapshots: true);
}

/// <summary>Runs only with OPENVCO_CHAIN_FULL=1 (and the client install).</summary>
public sealed class ChainFullFactAttribute : FactAttribute
{
    public ChainFullFactAttribute()
    {
        if (TestEnvironment.ClientPath == null)
            Skip = "Original client install not found (set VCO_CLIENT_PATH to the folder that holds resource/)";
        else if (Environment.GetEnvironmentVariable("OPENVCO_CHAIN_FULL") != "1")
            Skip = "The whole chain in one go: set OPENVCO_CHAIN_FULL=1 (the segment tests BotProfessionChain7xxTests play it by default)";
    }
}

[Collection("server")]
public sealed class BotProfessionChain740Tests : BotProfessionChainSegment
{
    public BotProfessionChain740Tests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_chain_from_740_to_744() => PlayAsync(740, 744);
}

[Collection("server")]
public sealed class BotProfessionChain745Tests : BotProfessionChainSegment
{
    public BotProfessionChain745Tests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_step_745() => PlayAsync(745, 745);
}

[Collection("server")]
public sealed class BotProfessionChain746Tests : BotProfessionChainSegment
{
    public BotProfessionChain746Tests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_chain_from_746_to_751() => PlayAsync(746, 751);
}

[Collection("server")]
public sealed class BotProfessionChain752Tests : BotProfessionChainSegment
{
    public BotProfessionChain752Tests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_step_752() => PlayAsync(752, 752);
}

[Collection("server")]
public sealed class BotProfessionChain753Tests : BotProfessionChainSegment
{
    public BotProfessionChain753Tests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_chain_from_753_to_756() => PlayAsync(753, 756);
}

[Collection("server")]
public sealed class BotProfessionChain757Tests : BotProfessionChainSegment
{
    public BotProfessionChain757Tests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_chain_from_757_to_760() => PlayAsync(757, 760);
}

[Collection("server")]
public sealed class BotProfessionChain761Tests : BotProfessionChainSegment
{
    public BotProfessionChain761Tests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_chain_from_761_to_763() => PlayAsync(761, 763);
}

[Collection("server")]
public sealed class BotProfessionChain764Tests : BotProfessionChainSegment
{
    public BotProfessionChain764Tests(ServerFixture fixture, ITestOutputHelper output) : base(fixture, output) { }

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public Task A_bot_plays_the_Profession_Mentor_chain_from_764_to_766() => PlayAsync(764, 766);
}
