using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Every quest can be completed in the loaded world, or is hidden from offering (QuestCompletability, docs/research/
/// bbo-wiki-crossref-quests.md section 8); the hidden ones are frozen in data/game/quest-hidden.csv so a new failure breaks the build.
/// </summary>
[Collection("server")]
public sealed class QuestCompletabilityTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public QuestCompletabilityTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    [ClientInstallFact]
    public void Every_quest_is_completable_or_listed_as_hidden()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        QuestCompletability check = QuestCompletability.Check(context.Settings, context.Data, book);
        var failing = check.Problems.GroupBy(p => p.Quest).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var category in book.Quests.GroupBy(q => q.Category).OrderBy(g => g.Key))
            Say($"{category.Key}: {category.Count()} quests, {category.Count(q => failing.ContainsKey(q.Id))} not completable");
        foreach (QuestProblem p in check.Problems.OrderBy(p => p.Category).ThenBy(p => p.Quest))
            Say($"  {p.Quest} [{p.Category}] {p.Name}: {p.Reason}");
        string path = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "quest-hidden.csv");
        var listed = File.Exists(path)
            ? File.ReadLines(path).Skip(1).Select(l => l.Split(',')[0]).Where(s => int.TryParse(s, out _)).Select(int.Parse).ToHashSet()
            : [];
        var unlisted = failing.Keys.Where(id => !listed.Contains(id)).OrderBy(id => id).ToList();
        Say($"{book.Quests.Count} quests, {book.Quests.Count - failing.Count} completable, {failing.Count} hidden ({listed.Count} listed)");
        Assert.True(unlisted.Count == 0, $"{unlisted.Count} quest(s) cannot be completed and are not listed in quest-hidden.csv: "
            + string.Join("; ", unlisted.Take(30).Select(id => $"{id} {failing[id][0].Reason}")));
        // the hidden ones are not offered
        Assert.All(failing.Keys, id => Assert.True(book.IsHidden(id), $"quest {id} fails the check but is offered"));
        var stale = listed.Where(id => !failing.ContainsKey(id) && book.Find(id) != null).ToList();
        Assert.True(stale.Count == 0, "quest-hidden.csv lists quests that are completable now: " + string.Join(", ", stale));
    }

    /// <summary>
    /// What a company's task needs besides its skills stands in its journal: ship, telescope and Maneuverability for a find,
    /// the grappling hook for a boarding, a place that sells the goods, and more than one trip when a small hold (300; a level 1
    /// merchant carries 335) does not take them. A task of the main story asks for no find above grade 1.
    /// </summary>
    [ClientInstallFact]
    public void A_company_task_says_what_it_needs()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        DiscoveryBook finds = DiscoveryBook.For(context.Settings);
        var problems = new List<string>();
        var tasks = book.Quests.Where(q => q.Company.Length > 0).ToList();
        foreach (QuestDefinition q in tasks)
        {
            void Says(string words) { if (!q.Journal.Contains(words, StringComparison.OrdinalIgnoreCase)) problems.Add($"{q.Id} {q.Kind}: the journal does not say \"{words}\""); }
            if (q.Kind == QuestKind.Discovery)
            {
                int grade = finds.ById[q.DiscoveryId].Grade;
                bool side = q.Id / 100 % 100 >= 15;
                if (grade > (side ? 2 : 1)) problems.Add($"{q.Id}: a find of grade {grade}");
                if (grade < 2) continue;
                Says($"level {DiscoveryBook.RequiredShipTier(grade)}");
                Says("telescope");
                Says($"Maneuverability {DiscoveryBook.RequiredManoeuvrability(grade)}");
            }
            // the first boarding of a company; the captains of the Black Pennant know it from then on
            if (q.Kind == QuestKind.Board && (q.Company != "blackpennant" || q.Id == tasks.Where(t => t.Kind == QuestKind.Board && t.Company == q.Company).Min(t => t.Id)))
                Says("grappling hook");
            if (q.Kind is QuestKind.Sell or QuestKind.Bring && ItemCatalog.Text(q.Item, "GoodsType") == "Trade Goods")
            {
                var places = context.Data.Npcs.Values.Where(n => n.Hidden.Length == 0 && n.Shop?.Values.Any(page => page.Contains(q.Item)) == true)
                    .Select(n => context.Data.NameOf(context.Data.SceneNameKeyOf(n.Scene)).Split(' ')[0]).Distinct().ToList();
                if (!places.Any(place => q.Journal.Contains(place, StringComparison.Ordinal))) problems.Add($"{q.Id}: the journal names no place that sells the goods ({string.Join(", ", places)})");
                if (ItemCatalog.Weight(q.Item) * q.Count > 300) Says("trips");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>
    /// The check knew only the loot of land monsters: "Mystic Drawing" and "Return" at Beijing, which ask for drawings that sea
    /// bosses drop, counted as impossible. A quest whose article a ship that sails can drop is offered, one whose article has no
    /// source stays hidden. The two themselves are held back in quest-hidden.csv until the owner has decided.
    /// </summary>
    [ClientInstallFact]
    public void A_quest_for_a_boss_drop_is_offered_and_one_without_a_source_is_not()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        RecipeBook recipes = RecipeBook.For(context.Settings);
        const int Shift = 9_000_000;
        QuestDefinition Copy(int id)
        {
            var copy = System.Text.Json.JsonSerializer.Deserialize<QuestDefinition>(System.Text.Json.JsonSerializer.Serialize(book.Find(id)!))!;
            copy.Id = id + Shift;
            return copy;
        }
        // copies under other numbers: the list of hidden quests does not know them
        string[] reasons = ["cannot obtain", "held"];
        var hidden = File.ReadLines(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "quest-hidden.csv")).Skip(1)
            .Where(l => reasons.Any(r => l.Contains("," + r, StringComparison.Ordinal) || l.Contains(",\"" + r, StringComparison.Ordinal)))
            .Select(l => int.Parse(l.Split(',')[0])).ToList();
        // offered since the owner's yes of 2026-12-26, with the silver of the 2008 guide; once per character
        foreach ((int id, int silver) in new[] { (85802, 5_000_000), (85803, 25_000_000) })
        {
            Assert.DoesNotContain(id, hidden);
            Assert.False(book.IsHidden(id));
            Assert.Equal((silver, false, 0), (book.Find(id)!.Gold, book.Find(id)!.Repeatable, book.Find(id)!.CooldownHours));
        }
        QuestDefinition nowhere = Copy(85802);
        nowhere.Id = Shift + 1;
        nowhere.Requires = [new QuestItem { Name = "IDName_NoSource", Amount = 1 }];
        nowhere.Count = 1;
        QuestBook trial = QuestBook.Of(book.Quests.Concat(hidden.Select(Copy)).Append(nowhere));
        QuestCompletability check = QuestCompletability.Check(context.Settings, context.Data, trial);
        trial.Hide(check.Problems);
        foreach (int id in hidden) Say($"{id} {book.Find(id)!.Name}: {(trial.IsHidden(id + Shift) ? trial.Hidden[id + Shift] : "can be done")}");
        Assert.True(trial.IsHidden(nowhere.Id));
        Assert.Contains("cannot obtain", trial.Hidden[nowhere.Id]);
        // no other hidden quest can be done
        Assert.Empty(hidden.Where(id => !trial.IsHidden(id + Shift)));
        foreach ((string drawing, int rank) in new[] { ("IDName00004047", 9), ("IDName00004049", 10) })
        {
            Say($"{context.Data.NameOf(drawing)}: {check.SourceOf[drawing]}");
            Assert.StartsWith("sunk ship ", check.SourceOf[drawing]);
            // a sinking gives it (RecipeBook.RollSeaDrawing), about once in 112
            string boss = check.SourceOf[drawing]["sunk ship ".Length..];
            var random = new Random(1);
            int found = Enumerable.Range(0, 100_000).Count(_ => recipes.RollSeaDrawing(boss, rank, false, random) == drawing);
            Say($"  {boss}: {found} in 100,000 sinkings");
            Assert.InRange(found, 700, 1_100);
        }
    }

    /// <summary>
    /// The Mentor's "choose one" ship tasks 804, 814 and 842 (0.70 NewTask 7/13/29) were off the board because the board audit
    /// looked for their ship classes among the literal names of seacombat.json, while pirate names are composed at run time
    /// ("{prefix} {rank} {kind} Ship"): each is offered by Verne again, and a ship of its class is afloat where its text sends
    /// the captain (Crete rings, the Gibraltar night smugglers, the Cape rings).
    /// </summary>
    [ClientInstallFact]
    public void The_mentors_choose_one_ship_tasks_are_offered_and_their_ships_sail()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        SeaCombatData combat = SeaWorld.Of(context).Combat;
        foreach ((int id, string prefix, int rank, string kind) in new[] { (804, "Crete", 1, "Armed"), (814, "Gibraltar", 3, "Smuggling"), (842, "Cape of Good Hope", 6, "Armed") })
        {
            QuestDefinition quest = book.Find(id)!;
            Assert.NotEqual(0, quest.Giver);
            Assert.False(book.IsHidden(id), $"{id} is hidden");
            Assert.True(quest.RewardChoice && quest.RewardItems.Count > 1, $"{id} lost its choice of rewards");
            string ship = SeaContent.Pirate(combat, 1, 0, prefix, rank, kind, 0f, 0f).Name;
            Assert.True(QuestNames.Matches(quest.TargetName, ship), $"{id} wants '{quest.TargetName}', the sea has '{ship}'");
            Say($"{id} {quest.Name}: giver {quest.Giver}, level {quest.MinLevel}, target {quest.TargetName} = {ship}");
        }
        Assert.Contains(combat.Traffic.Classes, c => c.Role == SeaWorld.RoleSmuggler && c.Bases.Any(b => b.Prefix == "Gibraltar" && b.MinRank <= 3 && b.MaxRank >= 3));
    }

    /// <summary>
    /// The owner's rule for daily gear (2026-12-23): 814's weapon comes with the first hand-in only, later ones pay the same
    /// silver and EXP; the task page says so, and the novice pirate tasks advise guns over hooks.
    /// </summary>
    [ClientInstallFact]
    public async Task A_daily_task_gives_its_weapon_the_first_time_only_and_says_so()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        QuestDefinition quest = book.Find(814)!;
        Assert.True(quest.ItemsOnce, "814 hands out its weapon every day");
        Assert.True(book.Find(842)!.ItemsOnce, "842 hands out its weapon every day");
        Assert.Contains("guns", book.Find(766)!.Tip);
        Assert.Equal(("Peg Leg Ship", 10), (book.Find(1005)!.TargetName, book.Find(1005)!.Count));
        // the first fights against Peg Leg Armed Ships send the captain to the shipyard first (SEA-07)
        Assert.Contains("Light Armed Ship", book.Find(617)!.Tip);
        Assert.Contains("Light Armed Ship", book.Find(62406)!.Tip);
        // the sea tasks keep their 0.70 pay, but never more than one level at their gate (quest-reward-caps.csv)
        Assert.Equal(5_000_000, book.Find(415)!.Experience);
        Assert.True(book.Find(804)!.Experience <= context.Data.Rules.Vocation.ToNext(20), "804 lifts more than one level at its gate");
        Assert.True(book.Find(401)!.Experience <= context.Data.Rules.Skills.ExperienceToNext(40), "401 lifts more than one Sea Battle level");
        using var client = new OpenVCO.Client.GameClient(new OpenVCO.Client.GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itonceweapon", Password = "secret" });
        await client.JoinAsync("Itonceweapon");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        ClientSession s;
        lock (context.World.Sync) s = context.World.FindPlayer("Itonceweapon")!;
        var options = quest.RewardItems.Select(i => i.Name).ToList();
        int Weapons() { lock (context.World.Sync) return options.Sum(s.Owned); }
        void HandIn()
        {
            lock (context.World.Sync)
            {
                s.Character.Quests.RemoveAll(p => p.Id == quest.Id);
                s.Character.Quests.Add(new VoyageCentury.Core.Persistence.QuestProgress { Id = quest.Id, Count = quest.Count });
                s.OnNpcTalked(quest.ReturnTo);
            }
        }
        string first;
        lock (context.World.Sync) first = s.QuestReward(quest);
        Assert.Contains("(the first time only)", first);
        long money0; lock (context.World.Sync) money0 = s.Money;
        HandIn();
        Assert.Equal(1, Weapons());
        string again;
        lock (context.World.Sync) again = s.QuestReward(quest);
        Assert.DoesNotContain("one of:", again);
        long vocation1; lock (context.World.Sync) vocation1 = s.Character.VocationExp;
        HandIn();
        Assert.Equal(1, Weapons());
        lock (context.World.Sync)
        {
            Assert.Equal(money0 + 2L * quest.Gold, s.Money);
            Assert.True(s.Character.VocationExp >= vocation1 + quest.Experience || s.VocationLevel >= context.Data.Rules.Vocation.MaxLevel, "the second hand-in paid no EXP");
        }
        Say($"first: {first} | again: {again}");
    }

    /// <summary>
    /// The Labourers' Guild tasks (research-070/labour_quests_070.csv, docs/research/bbo-wiki-crossref-quests.md "Labour"): each
    /// pays the EXP of the skill that produces what it asks for, gates on that skill, and pays within its gate band.
    /// </summary>
    [ClientInstallFact]
    public void Labour_quests_pay_the_producing_skill_within_their_band()
    {
        ServerContext context = _fixture.Server!.Context;
        QuestBook book = QuestBook.For(context.Settings);
        RecipeBook recipes = RecipeBook.For(context.Settings);
        GameplayData gameplay = GameplayData.For(context.Settings);
        var labour = book.Quests.Where(q => q.Category == "Labour" && q.Id >= 80000).ToList();   // the guild's 8xxyy tasks, not the hand-made tutorials
        Assert.True(labour.Count >= 170, $"only {labour.Count} Labour quests");
        Assert.DoesNotContain(labour, q => q.Offer.Contains("The workshops need", StringComparison.Ordinal));
        HashSet<string> Producers(string item)
        {
            var skills = recipes.All.Where(r => r.Name == item).Select(r => r.Category).ToHashSet();
            skills.UnionWith(gameplay.Nodes.Where(n => n.Yields.Any(y => y.Item == item)).Select(n => n.Skill));
            if (OpenVCO.Bots.Knowledge.Crops070.IsCrop(item) || OpenVCO.Bots.Knowledge.Crops070.IsSeed(item)) skills.Add("SKILL_PLANTING");
            return skills;
        }
        // trade tasks whose sourced EXP is not a production skill: Las Palmas salt and sugar (IGG: Sewing EXP), Aden rice, Quanzhou tea
        int[] trade = [83702, 84401, 85301];
        var wrong = new List<string>();
        foreach (QuestDefinition q in labour.Where(q => q.Kind == QuestKind.Bring && !trade.Contains(q.Id)))
        {
            var items = q.Requires.Count > 0 ? q.Requires.Select(i => i.Name).ToList() : [q.Item];
            var producers = items.SelectMany(Producers).ToHashSet();
            if (producers.Count == 0 && q.Experience == 0) continue; // drawings asked for (Beijing): nothing made, no EXP paid
            if (!producers.Contains(q.Skill)) wrong.Add($"{q.Id} {q.Name}: pays {q.Skill}, made by {string.Join("/", producers)}");
            if (q.Skill.Length > 0 && !q.MinSkills.ContainsKey(q.Skill)) wrong.Add($"{q.Id} {q.Name}: no {q.Skill} gate");
        }
        Assert.True(wrong.Count == 0, "Labour quests paying the wrong skill: " + string.Join("; ", wrong));
        // every task pays something; silver within 1/20 .. 12x the median of its gate band (1-20, 21-40, 41-60, 61-80, 81+)
        int Gate(QuestDefinition q) => Math.Max(q.MinLevel, q.MinSkills.Values.Concat(q.MinAnySkill.Values).DefaultIfEmpty(0).Max());
        int Band(QuestDefinition q) => Math.Clamp((Math.Max(1, Gate(q)) - 1) / 20, 0, 4);
        Assert.DoesNotContain(labour, q => q.Gold <= 0 && q.Experience <= 0 && q.Reputation <= 0 && q.RewardItems.Count == 0 && q.RewardTitle.Length == 0);
        var median = labour.Where(q => q.Gold > 0).GroupBy(Band).ToDictionary(g => g.Key, g => g.Select(q => q.Gold).OrderBy(x => x).ElementAt(g.Count() / 2));
        foreach (var band in median.OrderBy(m => m.Key)) Say($"Labour gate band {band.Key * 20 + 1}+: median {band.Value:N0} silver");
        var off = labour.Where(q => q.Gold > 0 && (q.Gold > 12L * median[Band(q)] || q.Gold * 20L < median[Band(q)]))
            .Select(q => $"{q.Id} {q.Name} {q.Gold:N0} (band median {median[Band(q)]:N0})").ToList();
        Assert.True(off.Count == 0, "Labour rewards out of band: " + string.Join("; ", off));
        Assert.All(labour, q => Assert.True(q.Gold <= 25_000_000, $"{q.Id} pays {q.Gold:N0}, over the largest sourced Labour reward"));
    }
}
