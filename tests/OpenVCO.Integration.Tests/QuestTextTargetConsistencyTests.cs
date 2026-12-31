using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A quest's text and its objective name the same monsters. The title rule of the generator (Generator.Quests AresTask) once
/// made "Eliminate Wild Wolves" (Istanbul, 62604) a hunt of 6 Reindeer, the strongest monster of the Istanbul Suburb, while the
/// 0.70 journal (task.ini 6260401) asks for two Wild Wolves. Two checks over every quest:
/// 1. a Kill quest names no monster in its title, offer, journal, done line or 0.70 journal step that it does not count;
/// 2. a monster the text tells you to kill ("kill 5 Jackals", "sink 10 ... Ships") is one the quest counts, with the count the
///    text gives (Bring quests excepted: "kill a few hares and bring three bundles of hair").
/// The 0.70 journal step of an Ares Warrior Alliance or Merchant Guild city task is task.ini &lt;id&gt;01.
/// </summary>
[Collection("server")]
public sealed class QuestTextTargetConsistencyTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public QuestTextTargetConsistencyTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    /// <summary>Monsters a quest's text names without asking for them (the story around the objective), by quest.</summary>
    private static readonly Dictionary<int, string[]> Incidental = new()
    {
        [205] = ["Wild Wolf"],              // the Wolf Lord leads the wild wolves
        [62201] = ["Wild Wolf"],            // "gangs of wild wolves ... and a Wolf Lord among them. Go and kill it."
        [630] = ["Tomb Raider Leader"],     // kill him at the gate first, for the key to the Pyramid
        [61001] = ["Tomb Raider Leader"],   // the key and the letter go to the scholar in Dakar
        [63501] = ["Tomb Raider Leader"],
        [675] = ["King Sea Serpent"],       // "you have seen the King Sea Serpent"
        [742] = ["Crab"],                   // crab pincers brought along (Requires)
        [801] = ["Tomb Raider Leader"],     // the offer says who carries the Pyramid's key, as in 630
        [60701] = ["Tomb Raider Leader"],
        [696] = ["Giant"],                  // the Giant Ship, his lair
        [868] = ["Hilton Lace"],            // his ship is boarded (Board, "Hilton Laces" at sea)
        [878] = ["Phantom", "Tomb Raider Leader"], // the explorers' diaries; the key
        [1077] = ["Anubis"],                // the way into the Pyramid; 1079 tells the fight afterwards
        [1079] = ["Anubis", "Tomb Raider Leader"],                // NewTask 100-1079 asks for the three mummies only
        [65601] = ["Shogun"],               // the Shogun's house
        [65602] = ["Shogun"],
        [1064] = ["Grave Robber"],          // the offer's word for the Tomb Raiders; also the name of the six in Tripoli's cave (story-monsters.json)
        [9620901] = ["Jailer"],             // "the jailer's table": the man himself, whom the target calls Goree Warden
        [90150] = ["Pirate King"],          // Harold VII is the pirates' king
        [5340250] = ["Gorilla"],            // King Kong leads the gorillas
    };

    /// <summary>Words too general to be a monster in quest prose.</summary>
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase) { "Pirate", "Barbarian", "Guard", "Soldier" };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8,
        ["nine"] = 9, ["ten"] = 10, ["twenty"] = 20,
    };

    private static readonly Regex KillVerb = new(@"\b(kill|slay|eliminate|exterminate|hunt|defeat|destroy|sink|beat down|wipe out)\b([^.!?;]{0,80})", RegexOptions.IgnoreCase);

    private static string Stem(string word)
        => word.EndsWith("ies", StringComparison.Ordinal) && word.Length > 4 ? word[..^3] + "y"
            : word.EndsWith("ves", StringComparison.Ordinal) ? word[..^3] + "f"
            : word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;

    private static string Norm(string text)
        => string.Join(' ', Regex.Split(text.ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length > 0).Select(Stem));

    private sealed class Names(IEnumerable<string> monsters)
    {
        private readonly List<(string Name, string Key)> _all = monsters.Where(n => !Generic.Contains(n))
            .Select(n => (n, Norm(n))).Where(n => n.Item2.Length >= 3).DistinctBy(n => n.Item2)
            .OrderByDescending(n => n.Item2.Length).ToList();

        /// <summary>The monsters a text names, longest name first ("Wolf Lord" is not also a "Wolf"), with the number before each.</summary>
        public List<(string Name, int? Count)> In(string text)
        {
            // each name once, at its first place; longer names first, so "Wolf Lord" is not also a "Wolf"
            string t = " " + Norm(text) + " ";
            var found = new List<(int At, string Name, int Length)>();
            foreach ((string name, string key) in _all)
            {
                int at = t.IndexOf(" " + key + " ", StringComparison.Ordinal);
                if (at < 0) continue;
                found.Add((at, name, key.Length));
                t = t.Replace(" " + key + " ", " " + new string('#', key.Length) + " ", StringComparison.Ordinal);
            }
            found.Sort((a, b) => a.At.CompareTo(b.At));
            static int? Number(string word) => int.TryParse(word, out int n) ? n : NumberWords.TryGetValue(word, out int m) ? m : null;
            string Before(int at) => t[..at].Trim().Split(' ')[^1];
            string After(int at, int length) => t[(at + length + 2)..].Trim().Split(' ')[0];
            // "kill 5 Jackals" gives the number before the name, "kill Cannibal Warriors 12, Cannibal Champions 15" after it:
            // the first name of the text tells which
            bool after = found.Count > 0 && Number(Before(found[0].At)) == null && Number(After(found[0].At, found[0].Length)) != null;
            return found.Select(f => (f.Name, after ? Number(After(f.At, f.Length)) : Number(Before(f.At)))).ToList();
        }
    }

    private static bool Covers(string target, string named)
    {
        if (QuestNames.Matches(target, named) || QuestNames.Matches(named, target)) return true;
        string a = " " + Norm(target) + " ", b = " " + Norm(named) + " ";
        return a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal);
    }

    private static List<(string Name, int Amount)> Targets(QuestDefinition q)
        => q.Kind != QuestKind.Kill ? [] : q.Targets.Count > 0 ? q.Targets.Select(t => (t.Name, Math.Max(1, t.Amount))).ToList() : [(q.TargetName, q.Count)];

    [Client070InstallFact]
    public void Quest_text_and_kill_objective_name_the_same_monsters()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        ClientText client = ClientText.For(context.Settings.ResourcePath);
        var names = new Names(context.Data.Monsters.Values.Where(m => m.Hp > 0).Select(m => m.Name).Distinct());
        var wrong = new List<string>();
        int kills = 0, asks = 0;
        foreach (QuestDefinition q in book.Quests)
        {
            var texts = new List<(string Where, string Text)> { ("title", q.Name), ("offer", q.Offer), ("journal", q.Journal), ("done", q.Done) };
            // the first line of a task of several steps belongs to its first step
            if (q.Id is >= 60000 and < 80000 && !book.Quests.Any(s => s.StepOf == q.Id) && client.Resolve($"task:{q.Id}01") is { Length: > 0 } step) texts.Add(("0.70 journal", step));
            var targets = Targets(q);
            Incidental.TryGetValue(q.Id, out string[]? aside);
            bool Aside(string name) => aside?.Any(a => Covers(a, name)) == true;
            if (q.Kind == QuestKind.Kill)
            {
                kills++;
                foreach ((string where, string text) in texts)
                    foreach ((string name, _) in names.In(text).Where(n => !Aside(n.Name) && !targets.Any(t => Covers(t.Name, n.Name))))
                        wrong.Add($"{q.Id} '{q.Name}' counts {string.Join(", ", targets.Select(t => $"{t.Amount} {t.Name}"))}, its {where} names {name}");
            }
            // a discovery's title names the creatures found ("Defeat the Giants-The finding of ..."), not a kill objective
            if (q.Kind == QuestKind.Discovery) continue;
            foreach ((string where, string text) in texts.Where(t => t.Where != "done"))
                foreach (Match m in KillVerb.Matches(text))
                    foreach ((string name, int? count) in names.In(m.Groups[2].Value).Where(n => !Aside(n.Name)))
                    {
                        asks++;
                        if (q.Kind == QuestKind.Bring) continue;
                        var hit = targets.FirstOrDefault(t => Covers(t.Name, name));
                        if (hit.Name == null) wrong.Add($"{q.Id} '{q.Name}' ({q.Kind}): its {where} asks to kill {name}");
                        else if (count is { } n && n != hit.Amount && n > 1)
                            wrong.Add($"{q.Id} '{q.Name}': its {where} asks for {n} {name}, the objective counts {hit.Amount}");
                    }
        }
        _output.WriteLine($"{kills} kill quests, {asks} kill requests in quest texts, {wrong.Count} mismatches");
        foreach (string line in wrong) _output.WriteLine("  " + line);
        Assert.True(wrong.Count == 0, $"{wrong.Count} quest(s) whose text and objective disagree: " + string.Join("; ", wrong.Take(20)));
    }

    /// <summary>The wolf tasks of the bug report: two Wild Wolves, which spawn where the offer sends you, at the chain's level.</summary>
    [Client070InstallFact]
    public void Wild_wolf_tasks_ask_for_wild_wolves_that_spawn_where_the_offer_says()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        (int Quest, int[] Scenes)[] tasks = [(62604, [1507001, 1502001]), (63204, [1033999, 1506001]), (62408, [1033999])];
        foreach ((int id, int[] scenes) in tasks)
        {
            QuestDefinition q = book.Find(id)!;
            Assert.Equal((QuestKind.Kill, "Wild Wolf", 2), (q.Kind, q.TargetName, q.Count));
            foreach (int scene in scenes)
                Assert.Contains(context.Data.Monsters.Values, m => m.Scene == scene && QuestNames.Matches("Wild Wolf", m.Name) && m.Level <= 20);
        }
        Assert.Contains("Lemnos", book.Find(62604)!.Offer, StringComparison.Ordinal);
        Assert.Contains("Tripoli", book.Find(63204)!.Offer, StringComparison.Ordinal);
    }

    /// <summary>Quests whose text says "escort" without asking for one: the story around the objective.</summary>
    private static readonly int[] EscortInStory =
    [
        1074,   // Hard-won Goods: Sandy's men escorted the goods; the player kills the bears
        84802,  // Royal Escort (Bombay Labour): 10 armours for the royal guard
    ];

    /// <summary>
    /// Reborn has no escort quests (owner decision 2026-12-21, data/game/research-070/quest-rewrites-reborn.json): no quest
    /// asks for an escort or a convoy, and Aden's 0.70 "Escort Merchant Ships" (64402) sinks the raiders of the Aden-Quanzhou
    /// lane, ships the sea fields, at both ends of the lane.
    /// </summary>
    [Client070InstallFact]
    public void No_quest_asks_for_an_escort()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        var escort = new Regex(@"\b(escort\w*|convoy\w*)\b", RegexOptions.IgnoreCase);
        var asking = book.Quests.Where(q => !EscortInStory.Contains(q.Id) && escort.IsMatch(string.Join(" | ", q.Name, q.Offer, q.Journal, q.Done)))
            .Select(q => $"{q.Id} '{q.Name}'").ToList();
        Assert.True(asking.Count == 0, "quests that still ask for an escort: " + string.Join("; ", asking));

        QuestDefinition lane = book.Find(64402)!;
        Assert.Equal(QuestKind.Kill, lane.Kind);
        Assert.Equal(["Aden Bay Falcon Raiding Ship", "South Sea Falcon Raiding Ship"], lane.Targets.Select(t => t.Name));
        Assert.Equal(lane.Targets.Sum(t => t.Amount), lane.Count);
        var sea = QuestCompletability.SeaShipNames(context.Settings).ToList();
        Assert.All(lane.Targets, t => Assert.Contains(sea, s => QuestNames.Matches(t.Name, s)));
        Assert.Contains("Quanzhou", lane.Offer, StringComparison.Ordinal);
        Assert.DoesNotContain(QuestCompletability.Check(context.Settings, context.Data, book).Problems, p => p.Quest == 64402);
    }

    /// <summary>
    /// Oslo 60103 asks for 5 Frenzied Bears on Mallorca: Mallorca Inland fields five (owner decision 2026-12-21, Generator
    /// QuestTargetSpawns070; it had one on a 10 min timer), on open ground, on the 5 min timer of the mini-boss quest targets.
    /// </summary>
    [Client070InstallFact]
    public void Frenzied_bear_task_finds_five_bears_on_mallorca()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestDefinition q = QuestBook.For(context.Settings).Find(60103)!;
        Assert.Equal((QuestKind.Kill, "Frenzied Bear", 5), (q.Kind, q.TargetName, q.Count));
        var bears = context.Data.Monsters.Values.Where(m => m.Scene == 1508011 && QuestNames.Matches("Frenzied Bear", m.Name)).ToList();
        Assert.True(bears.Count >= q.Count, $"{bears.Count} Frenzied Bears in Mallorca Inland, the task asks for {q.Count}");
        Assert.All(bears, b => Assert.InRange(b.RespawnSeconds, 1, 300));
        Assert.All(bears, b => Assert.Equal(32, b.Level));
    }
}
