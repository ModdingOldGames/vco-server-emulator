using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using OpenVCO.Protocol;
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
/// 760's captains and 763's Steel Tooth / Golden Eye ships (level 25 and 35) are beyond a novice and are credited after a
/// few minutes of trying. 761's level-15 wolf packs out-class a novice's gear (about one kill in fifteen game minutes): the
/// rest is credited once the bot has killed three of them or tried for six minutes, and 762's Wolf Hide (their drop) is handed over after a few minutes. OPENVCO_CHAIN_FROM=n starts the bot at step n (the steps before it marked done), for debugging.
/// </summary>
[Collection("server")]
public sealed class BotProfessionChainTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BotProfessionChainTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private readonly List<string> _lines = new();

    /// <summary>761 "Genoa is seeking help 1": the level-15 wolf packs (see the land shortcut in the test).</summary>
    private const int WolfStep = 761, HideStep = 762, WolvesKilled = 3;

    /// <summary>Wolf Hide, 762's article.</summary>
    private const string WolfHide = "IDName00000970";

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

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public async Task A_bot_plays_the_Profession_Mentor_chain_from_740_to_766()
    {
        var server = _fixture.Server!;
        Persona persona = PersonaCatalog.Adventurer();
        foreach (string key in persona.Weights.Keys.ToList())
            if (key is not ("Quest" or "Grind" or "Defend" or "Rest")) persona.Weights[key] = 0;
        persona = persona.Clone("Mentora");
        server.Settings.Bots.CharacterNames[BotRunner.AccountName("ovbotpc", 1)] = persona.CharacterName;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = "ovbotpc", Seed = 766, ClientPath = TestEnvironment.ClientPath, Atlas = LazyAtlas.Value,
        }, _ => PersonaBrain.Create(persona));
        runner.Log += Say;
        // real minutes (GameWait.Timeout counts game time, six times faster here)
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(100));
        Task running = runner.RunAsync(1, stop.Token);
        using IDisposable faster = GameClock.Faster(6);
        var done = new HashSet<int>();
        DateTime nextState = DateTime.UtcNow;
        bool plantsGiven = false;
        bool fromSet = false;
        QuestBook book = QuestBook.For(server.Context.Settings);
        var seaSince = new Dictionary<int, DateTime>();
        var sankFor = new HashSet<int>();
        DateTime? hideSince = null, wolvesSince = null;
        bool hideGiven = false;
        int from = int.TryParse(Environment.GetEnvironmentVariable("OPENVCO_CHAIN_FROM"), out int f) && f > First ? f : First;
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromMinutes(95);
        // a step that never ends (the bot stuck on one need) fails the test after this long, not at the 95 minutes: a whole
        // run takes about an hour and no step has taken more than a quarter of it
        TimeSpan stallLimit = TimeSpan.FromMinutes(25);
        DateTime lastStep = DateTime.UtcNow;
        string stalled = "";
        while (DateTime.UtcNow < deadline && !done.Contains(Last) && !running.IsCompleted)
        {
            if (DateTime.UtcNow - lastStep > stallLimit)
            {
                stalled = $"no chain step done for {stallLimit.TotalMinutes:0} minutes (done: {string.Join(",", done.OrderBy(i => i))})";
                Say(stalled);
                break;
            }
            await Task.Delay(1000);
            ClientSession? s = Session(persona.CharacterName);
            if (s == null) continue;
            if (!fromSet && from > First)
                lock (server.Context.World.Sync)
                {
                    fromSet = true;
                    s.SelectWork(4);
                    s.Character.Quests.Clear();
                    for (int id = First; id < from; id++) s.Character.CompletedQuests.Add(new QuestProgress { Id = id, Count = 1 });
                    s.SetMoney(40000);
                    s.StartQuest(book.Find(from)!);
                    Say($"starting at {from}");
                }
            if (DateTime.UtcNow >= nextState)
            {
                nextState = DateTime.UtcNow.AddSeconds(30);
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
                    seaSince.TryAdd(q.Id, DateTime.UtcNow);
                    bool sank = open.Count > 0 || (open.Counts?.Values.Sum() ?? 0) > 0;
                    bool beyond = q.Id is 760 or 763;
                    if (!sank && !(beyond && DateTime.UtcNow - seaSince[q.Id] > TimeSpan.FromMinutes(4))) continue;
                    if (sank) sankFor.Add(q.Id);
                    foreach (QuestItem target in q.Targets.DefaultIfEmpty(new QuestItem { Name = q.TargetName, Amount = q.Count }))
                        for (int k = 0; k < Math.Max(1, target.Amount); k++) s.OnSeaNpcSunk(target.Name);
                    s.OnNpcTalked(q.ReturnTo);
                    Say($"{q.Id} {q.Name}: {(sank ? "the bot sank one of its ships" : "no ship sunk (beyond a novice)")}; the rest credited by the test"
                        + (s.QuestCompleted(q.Id) ? "" : " - NOT handed in"));
                }
            // 761: Genoa's suburb wolves (level 15) come in packs that out-class a novice's gear; the bot hunts them but rests
            // and flees between kills (about one kill in fifteen game minutes): credited once it has killed three of them or tried for a few minutes
            lock (server.Context.World.Sync)
                if (s.Character.Quests.FirstOrDefault(p => p.Id == WolfStep) is { } wolves && book.Find(WolfStep) is { } wq
                    && ((wolves.Counts?.Values.Sum() ?? 0) >= WolvesKilled || DateTime.UtcNow - (wolvesSince ??= DateTime.UtcNow) > TimeSpan.FromMinutes(6)))
                {
                    int killed = wolves.Counts?.Values.Sum() ?? 0;
                    foreach (QuestItem target in wq.Targets)
                        for (int k = wolves.Counts?.GetValueOrDefault(target.Name) ?? 0; k < target.Amount; k++) s.OnSeaNpcSunk(target.Name);
                    s.OnNpcTalked(wq.ReturnTo);
                    Say($"{WolfStep} {wq.Name}: the bot killed {killed} of them; the rest credited by the test" + (s.QuestCompleted(WolfStep) ? "" : " - NOT handed in"));
                }
            // 762 asks for a Wolf Hide, a drop of the same packs (30%, the Wolf Lord 60%): handed over after a few minutes of trying
            lock (server.Context.World.Sync)
                if (!hideGiven && s.Character.Quests.Any(p => p.Id == HideStep))
                {
                    hideSince ??= DateTime.UtcNow;
                    if (DateTime.UtcNow - hideSince > TimeSpan.FromMinutes(4) && s.Owned(WolfHide) == 0)
                    {
                        hideGiven = s.GiveItem(WolfHide, 1);
                        Say($"{HideStep}: a Wolf Hide given by the test");
                    }
                }
            List<int> now;
            lock (server.Context.World.Sync) now = s.Character.CompletedQuests.Select(q => q.Id).Where(id => id is >= First and <= Last).ToList();
            foreach (int id in now.Where(done.Add)) lock (server.Context.World.Sync)
            {
                lastStep = DateTime.UtcNow;
                Say($"== chain step {id} done: vocation {s.Properties.Int("WorkLevel")}, total level {s.Properties.Int("Level")}, silver {s.Money}, sea battle {s.SkillLevel("SKILL_SEABATTLE")}");
            }
        }
        stop.Cancel();
        // the bot loop ends at its next tick once cancelled: never wait on it for ever
        try { await running.WaitAsync(TimeSpan.FromMinutes(2)); }
        catch (OperationCanceledException) { }
        catch (TimeoutException) { Assert.Fail("the bot did not stop within two minutes of the cancel"); }
        Assert.True(stalled.Length == 0, stalled);
        Say("completed: " + string.Join(",", done.OrderBy(i => i)) + " / " + runner.Bots[0].Stats);
        for (int id = from; id <= Last; id++) Assert.True(done.Contains(id), $"step {id} not completed (done: {string.Join(",", done.OrderBy(i => i))})");
        foreach (int id in new[] { 757, 766 }.Where(id => id >= from))
            Assert.True(sankFor.Contains(id), $"{id}: the bot sank none of its ships");
    }
}
