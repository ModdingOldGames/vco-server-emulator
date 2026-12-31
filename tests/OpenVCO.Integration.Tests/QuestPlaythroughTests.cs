using System.Reflection;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A scripted playthrough of every offered quest (QuestBook less quest-hidden.csv) through a logged-in player's own quest code:
/// prerequisites (and the chain step before it) marked done, level and skill gates met, the quest taken from its giver (AcceptQuest; StartQuest for
/// follow-ups and guide tasks), its objective done the way ClientSession counts it (OnMonsterKilled for land monsters,
/// OnSeaNpcSunk for ships, the articles put in the bag, OnSceneVisited, the money, skill, level or rank reached), then
/// handed in by talking to its return NPC (OnNpcTalked). A quest passes when it lands in CompletedQuests and pays its silver.
/// Skipped and reported: an event window that is closed today, alliance escorts (MoveRequired), discoveries. Reports pass /
/// fail per category; fails on any failure. docs/research/bbo-wiki-crossref-quests.md section 8.
/// </summary>
[Collection("server")]
public sealed class QuestPlaythroughTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public QuestPlaythroughTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    private static readonly MethodInfo ReceiveIntoBag = typeof(ClientSession).GetMethod("ReceiveIntoBag", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [ClientInstallFact]
    [Trait("Category", "Slow")]
    public async Task Every_offered_quest_plays_through_the_session()
    {
        var server = _fixture.Server!;
        ServerContext context = server.Context;
        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "playthrough", Password = "pw" });
        await client.JoinAsync("Playthrough");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");

        QuestBook book = QuestBook.For(context.Settings);
        var results = new List<(QuestDefinition Quest, string Outcome)>();
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("Playthrough")!;
            foreach (QuestDefinition quest in book.Quests.Where(q => !book.IsHidden(q.Id)).OrderBy(q => q.Id))
            {
                string outcome;
                try { outcome = Play(context, s, quest); }
                catch (Exception e) { outcome = "fail: " + e.GetType().Name + " " + e.Message; }
                results.Add((quest, outcome));
            }
        }
        client.Dispose();

        foreach (var category in results.GroupBy(r => r.Quest.Category).OrderBy(g => g.Key))
            Say($"{category.Key}: {category.Count()} played, {category.Count(r => r.Outcome == "pass")} pass, "
                + $"{category.Count(r => r.Outcome.StartsWith("fail", StringComparison.Ordinal))} fail, {category.Count(r => r.Outcome.StartsWith("skip", StringComparison.Ordinal))} skipped");
        foreach (var r in results.Where(r => r.Outcome != "pass").OrderBy(r => r.Quest.Category).ThenBy(r => r.Quest.Id))
            Say($"  {r.Quest.Id} [{r.Quest.Category}] {r.Quest.Name} ({r.Quest.Kind}): {r.Outcome}");
        var failed = results.Where(r => r.Outcome.StartsWith("fail", StringComparison.Ordinal)).ToList();
        Say($"{results.Count} quests played: {results.Count(r => r.Outcome == "pass")} pass, {failed.Count} fail, {results.Count(r => r.Outcome.StartsWith("skip", StringComparison.Ordinal))} skipped");
        Assert.True(failed.Count == 0, $"{failed.Count} quest(s) fail the playthrough: " + string.Join("; ", failed.Take(30).Select(r => $"{r.Quest.Id} {r.Outcome}")));
    }

    private static bool Unstackable(ClientSession s, string item)
        => (bool)(typeof(ClientSession).GetMethod("Unstackable", BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, [typeof(string)])?.Invoke(s, [item]) ?? false);

    private string Play(ServerContext context, ClientSession s, QuestDefinition quest)
    {
        if (quest.MoveRequired > 0) return "skip: alliance escort";
        if (quest.Company.Length > 0) return "skip: played by CompanyStoryTests";
        if (quest.Kind is QuestKind.Hear or QuestKind.Join or QuestKind.Expedition) return "skip: played by TutorialStepsTests";
        if (quest.Kind == QuestKind.Discovery) return "skip: discovery";
        if (quest.Event.Length > 0 && !s.EventActive(quest.Event) && context.Data.Events.Find(quest.Event) == null) return "skip: event window closed";
        CharacterRecord c = s.Character;
        c.Quests.Clear();
        c.CompletedQuests.Clear();
        // an empty bag, article bag and hold for each quest (rewards and leftovers of the last one gone)
        // gear keeps to the Equipment page (ReceiveGear): clear it too, or rewarded weapons fill it quest by quest
        foreach (int view in new[] { OpenVCO.Protocol.ViewId.BagArticle, OpenVCO.Protocol.ViewId.BagItems, OpenVCO.Protocol.ViewId.BagEquip, OpenVCO.Protocol.ViewId.ShipArticle, OpenVCO.Protocol.ViewId.Cargo })
            c.Bags?.GetValueOrDefault(view)?.Clear();
        (typeof(ClientSession).GetProperty("Items", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(s) as Dictionary<int, ItemStack>)?.Clear();
        // the steps before it: its prerequisites, one alternative, the chain step it follows (QuestBook.StepReached)
        foreach (int pre in quest.Prerequisites.Concat(quest.PrerequisiteAny.Take(1)).Concat(QuestBook.For(context.Settings).Predecessors[quest.Id].Take(1)))
            c.CompletedQuests.Add(new QuestProgress { Id = pre, Date = "2007-01-01" });
        Research070Helpers.SetVocation(context, s, Math.Max(1, quest.MinLevel));
        foreach ((string key, int level) in quest.MinSkills.Concat(quest.MinAnySkill.Take(1)))
            if (!key.StartsWith("US_", StringComparison.Ordinal)) Research070Helpers.SetSkill(context, s, key, level);
            else if (c.UniqueSkills.FirstOrDefault(u => u.Key == key) is { } unique) unique.Level = Math.Max(unique.Level, level);
            else c.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
        if (quest.MinWeapon > 0) Research070Helpers.SetSkill(context, s, "SKILL_FALCHION", quest.MinWeapon);
        c.WorkRoute = Math.Max(1, c.WorkRoute);
        s.SetMoney(quest.ExactSilver > 0 ? quest.ExactSilver : Math.Max(quest.Fee, 0) + 1_000);
        // the bag holds ViewId.BagBaseSlots stacks; weapons and gear take a slot each (85702 asks 10 x three Kryss: 30 slots)
        int slots = quest.Kind != QuestKind.Bring ? 0 : (quest.Requires.Count > 0 ? quest.Requires.Select(i => (i.Name, Math.Max(1, i.Amount))) : [(quest.Item, quest.Count)])
            .Sum(n => Unstackable(s, n.Item1) ? n.Item2 : 1);
        // more than the bag holds at once (85702): handed in over several visits (ClientSession.OversizeQuest)
        if (slots > OpenVCO.Protocol.ViewId.BagBaseSlots && !s.OversizeQuest(quest)) return $"skip: needs {slots} bag slots at once (bag {OpenVCO.Protocol.ViewId.BagBaseSlots})";
        if (!s.QuestAvailable(quest))
            return quest.Event.Length > 0 ? "skip: event closed today" : "fail: not offered after its gates were met";
        if (quest.Giver != 0) s.AcceptQuest(quest.Giver, quest);
        else s.StartQuest(quest);
        if (!s.QuestActive(quest.Id)) return "fail: not accepted";
        if (quest.WaitDays > 0) c.Quests.First(p => p.Id == quest.Id).ReadyAt = 0; // its time is over (AresGateAndWaitTests)
        var given = new List<(string Item, int Amount)>();
        void Give(string item, int amount)
        {
            if (amount <= 0) return;
            if (!(bool)ReceiveIntoBag.Invoke(s, [item, context.Data.PhotoOf(item), amount, "(playthrough)", null])!) throw new InvalidOperationException("bag full for " + item);
            given.Add((item, amount));
        }
        // sailors aboard at hand-in (751: 50, at most what the ship holds)
        if (quest.Sailors > 0) c.Sailors = Math.Max(c.Sailors, Math.Min(quest.Sailors, s.FleetSailorsMax));
        switch (quest.Kind)
        {
            case QuestKind.Kill:
                var targets = quest.Targets.Count > 0 ? quest.Targets.Select(t => (t.Name, Math.Max(1, t.Amount))).ToList()
                    : [(context.Data.Monsters.TryGetValue(quest.Target, out MonsterDefinition? m) ? m.Name : quest.TargetName, quest.Count)];
                foreach ((string name, int count) in targets)
                {
                    MonsterDefinition? land = quest.Target != 0 && quest.Targets.Count == 0 ? context.Data.Monsters.GetValueOrDefault(quest.Target)
                        : context.Data.Monsters.Values.Where(mon => quest.Targets.Count > 0 ? QuestNames.CountsFor(quest, name, mon.Name) : QuestNames.Matches(name, mon.Name)).OrderBy(mon => mon.Id).FirstOrDefault();
                    for (int i = 0; i < count; i++)
                        if (land != null) s.OnMonsterKilled(land.Id); else s.OnSeaNpcSunk(name);
                }
                // articles to bring along besides the kills (742 Crab Pincers)
                foreach (QuestItem item in quest.Requires) Give(item.Name, Math.Max(1, item.Amount) - s.Owned(item.Name));
                break;
            case QuestKind.Deposit:
                s.SetMoney(Math.Max(s.Money, quest.Count));
                s.Deposit(quest.Count);
                break;
            case QuestKind.Bring when s.OversizeQuest(quest) || s.CarryingQuest(quest):
                return PlayInTrips(context, s, quest);
            case QuestKind.Bring:
                if (quest.Requires.Count > 0) foreach (QuestItem item in quest.Requires) Give(item.Name, Math.Max(1, item.Amount) - s.Owned(item.Name));
                else Give(quest.Item, quest.Count - s.Owned(quest.Item));
                break;
            case QuestKind.Visit:
                s.OnSceneVisited(quest.Scene);
                break;
            case QuestKind.Earn:
                s.SetMoney(quest.Gain ? s.Money + quest.Count : quest.Count + Math.Max(quest.Fee, 0));
                break;
            case QuestKind.Skill:
                // a stunt (758 Grappling, US_HOOK) is a unique skill
                if (!quest.Skill.StartsWith("US_", StringComparison.Ordinal)) Research070Helpers.SetSkill(context, s, quest.Skill, quest.Count);
                else if (c.UniqueSkills.FirstOrDefault(u => u.Key == quest.Skill) is { } stunt) stunt.Level = Math.Max(stunt.Level, quest.Count);
                else c.UniqueSkills.Add(new UniqueSkillEntry { Key = quest.Skill, Level = quest.Count });
                break;
            case QuestKind.Level:
                if (quest.Skill == "TOTAL") return "skip: total level";
                Research070Helpers.SetVocation(context, s, quest.Count);
                break;
            case QuestKind.Rank:
                c.Rank = quest.Count;
                break;
            case QuestKind.Board:
                // a deck fight won against the named ship (BoardingDirectory.End credits the boarder)
                for (int i = 0; i < Math.Max(1, quest.Count); i++) s.OnBoardingWon(quest.TargetName);
                break;
            case QuestKind.Dig:
            {
                // at the cross with its guardians already beaten (the guardians' fight is DigStepTests' and RebornChainTests')
                QuestProgress progress = c.Quests.First(p => p.Id == quest.Id);
                (progress.Counts ??= [])["guardians"] = 1;
                TreasureSpot spot = TreasureBook.For(context.Settings).Spots[quest.Spot];
                typeof(ClientSession).GetMethod("DigForQuest", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(s, [quest, progress, spot]);
                if (quest.Item.Length > 0) given.Add((quest.Item, 0));
                break;
            }
            case QuestKind.Learn:
                // a lesson at a Skill Tutor (ClientSession.LearnSkill / LearnUniqueSkill call OnLessonTaken)
                for (int i = 0; i < quest.Count; i++) s.OnLessonTaken(quest.TargetName.Length > 0 ? quest.TargetName : "SKILL_MINING");
                break;
        }
        long before = s.Money;
        s.HandInAndPay(quest);
        foreach ((string item, int amount) in given) if (s.Owned(item) > 0) s.TakeOwned(item, s.Owned(item), "(playthrough)");
        if (!s.QuestCompleted(quest.Id)) return $"fail: not handed in at NPC {quest.ReturnTo}";
        if (quest.Gold > 0 && s.Money < before + quest.Gold - Math.Max(quest.Fee, 0)) return $"fail: paid {s.Money - before} of {quest.Gold} silver";
        return "pass";
    }

    /// <summary>An oversize Bring quest: fill the bag, talk to the NPC, repeat until everything is handed in.</summary>
    private static string PlayInTrips(ServerContext context, ClientSession s, QuestDefinition quest)
    {
        // goods and provisions ride in the ship's hold, which never passes Loading Capacity (SHIP-10): a big order takes many
        // trips on a small ship; an order of unstackable articles past the bag's slots at least two
        List<QuestItem> wanted = quest.Requires.Count > 0 ? quest.Requires : [new QuestItem { Name = quest.Item, Amount = quest.Count }];
        var owed = wanted.ToDictionary(item => item.Name, item => Math.Max(1, item.Amount));
        bool slotBound = quest.Requires.Sum(item => Unstackable(s, item.Name) ? Math.Max(1, item.Amount) : 1) > OpenVCO.Protocol.ViewId.BagBaseSlots;
        long before = s.Money;
        int trips = 0;
        while (!s.QuestCompleted(quest.Id) && trips++ < 2000)
        {
            int taken = 0;
            foreach (QuestItem item in wanted)
            {
                // a trip's worth at once (the hold's room), then one by one to fill it up
                int room = Math.Max(1, (int)((s.ShipLoadMax - s.ShipLoad) / Math.Max(0.01f, ItemCatalog.Weight(item.Name))));
                int lot = Math.Min(owed[item.Name], room);
                while (lot > 0 && owed[item.Name] > 0)
                {
                    if ((bool)ReceiveIntoBag.Invoke(s, [item.Name, context.Data.PhotoOf(item.Name), lot, "(playthrough)", null])!) { owed[item.Name] -= lot; taken += lot; }
                    else lot = lot > 1 ? lot / 2 : 0;
                }
            }
            if (taken == 0 && owed.Values.Any(left => left > 0)) return $"fail: nothing more fits aboard after {trips - 1} trips";
            s.HandInAndPay(quest);
        }
        if (!s.QuestCompleted(quest.Id)) return $"fail: not handed in at NPC {quest.ReturnTo} after {trips - 1} trips";
        if (slotBound && trips < 2) return "fail: an oversize quest was handed in at once";
        if (quest.Gold > 0 && s.Money < before + quest.Gold - Math.Max(quest.Fee, 0)) return $"fail: paid {s.Money - before} of {quest.Gold} silver";
        return "pass";
    }
}
