using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Early-game pace (2026-12-18 report "completing the first quests makes you insta level 14"; AGENTS.md: a slow 2007 start).
/// A fresh captain plays every tutorial quest in order through the session's own quest code (prologue, Novice Task, Newbie Guide
/// Quest 614-617, then the 0.70 Profession Quest chain "The Birth of New Hero" 740-764); the vocation level after each part is
/// reported and capped. Quest rewards only: kills, gathering and trade add their own EXP in play.
/// Guards: the Newbie Guide steps pay no journal placeholder (they paid 400,000 Profession EXP each), and no weapon a quest of
/// the first twenty levels hands out beats the 2007 IGG shop ladder for its skill level (BBO's Lv 1 quest sword has attack 26).
/// </summary>
[Collection("server")]
public sealed class NovicePaceTests
{
    private static readonly MethodInfo ReceiveIntoBag = typeof(ClientSession).GetMethod("ReceiveIntoBag", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public NovicePaceTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    /// <summary>
    /// The parts of the tutorial: the first quest of each chain, the last step that still counts, and the highest vocation level
    /// allowed after it. Measured 2026-12-18 (quest rewards only): 4, 6, 8, 13, 21; before the Newbie Guide fix 4, 6, 19, 20, 24.
    /// The vocation curve (rules.json, 50 EXP to level 2, then 50·(L-1)³) is steep at the start: 1,000 Voyage EXP of the
    /// prologue letter already makes level 4, so the low levels say little; what matters is that nothing jumps.
    /// 2026-12-21: the curve is now the one the BBO server sends (round(L³ x 389/13), docs/research/bbo-deep/land.md), about 0.6
    /// of the old above level 7; the generator scales the tutorial's Profession EXP to it (ContentGen RescaleTutorialVocation070,
    /// owner decision: the same quests reach the same levels), so the caps stay.
    /// </summary>
    private static readonly (string Part, int First, int Last, int MaxLevel)[] Parts =
    [
        ("prologue", 24100, 24101, 4),
        ("Novice Task", 1000, 1006, 6),
        // 616 (5 Seafood, the same as 750) is retired and 617 waits for the voyages (quest-order-reborn.json)
        ("Newbie Guide Quest", 614, 615, 9),
        // 0.70 NewTask.idres pays each of these steps exactly the next level's EXP (50, 400, 1,350, 3,200, 6,250, 10,800 ...):
        // the 0.70 chain is meant to carry a new captain up one vocation level a step [high]
        ("The Birth of New Hero 740-749", 740, 749, 13),
        ("Profession Quest 750-764", 750, 764, 21),
        // the two repeatable hunts that close the chain (rc10: 756 no longer stops it, so they are played through to 766)
        ("Profession Quest 765-766", 765, 766, 21),
    ];

    [Client070InstallFact]
    public async Task A_fresh_captain_doing_every_tutorial_quest_levels_slowly()
    {
        var server = _fixture.Server!;
        ServerContext context = server.Context;
        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "novicepace", Password = "pw" });
        await client.JoinAsync("NovicePace");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        QuestBook book = QuestBook.For(context.Settings);
        var report = new List<string>();
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("NovicePace")!;
            Assert.Equal(1, s.VocationLevel);
            foreach ((string part, int first, int last, int maxLevel) in Parts)
            {
                var played = new List<int>();
                for (QuestDefinition? q = book.Find(first); q != null; q = q.Id == last ? null : book.Find(q.Next))
                {
                    Assert.True(Play(context, s, q), $"{part}: quest {q.Id} {q.Name} did not complete");
                    played.Add(q.Id);
                    // the step beside the chain (docs/design/tutorial-companies.md) pays its share here too
                    if (book.StepAfter(q.Id) is { } beside && !book.IsHidden(beside.Id))
                    {
                        Assert.True(Play(context, s, beside), $"{part}: step {beside.Id} {beside.Name} did not complete");
                        played.Add(beside.Id);
                    }
                    if (played.Count > 40) break;
                }
                Assert.Contains(last, played);
                report.Add($"{part}: {played.Count} quests, vocation level {s.VocationLevel} ({s.Character.VocationExp:N0} EXP)");
                Say(report[^1]);
                Assert.True(s.VocationLevel <= maxLevel, $"after {part} the captain is vocation level {s.VocationLevel} (cap {maxLevel}): " + string.Join("; ", report));
            }
        }
        client.Dispose();
    }

    private static bool Play(ServerContext context, ClientSession s, QuestDefinition quest)
    {
        CharacterRecord c = s.Character;
        if (s.QuestCompleted(quest.Id)) return true;
        if (!s.QuestActive(quest.Id))
        {
            foreach (int pre in quest.Prerequisites)
                if (!s.QuestCompleted(pre)) c.CompletedQuests.Add(new QuestProgress { Id = pre, Date = "2007-01-01" });
            if (quest.Giver != 0) s.AcceptQuest(quest.Giver, quest); else s.StartQuest(quest);
        }
        if (!s.QuestActive(quest.Id)) s.StartQuest(quest);
        if (!s.QuestActive(quest.Id)) return false;
        // 740 "The Birth of New Hero": choose a profession first (Ctrl+S)
        if (quest.Id == ClientSession.ProfessionQuestId && c.WorkRoute <= 0) c.WorkRoute = 1;
        void Give(string item, int amount)
        {
            if (amount <= 0 || (bool)ReceiveIntoBag.Invoke(s, [item, context.Data.PhotoOf(item), amount, "(novice pace)", null])!) return;
            // goods past the starter ship's Loading Capacity (751: 1,000 Provision; SHIP-10 refuses them): stow them straight
            // on the ship's Article page, this test measures the experience, not the hold
            Dictionary<int, ItemStack> page = s.Bags[ViewId.ShipArticle];
            page[Enumerable.Range(1, ViewId.BagBaseSlots).First(slot => !page.ContainsKey(slot))] = new ItemStack { Name = item, Amount = amount };
        }
        switch (quest.Kind)
        {
            case QuestKind.Expedition: // home is home, however the run ended
                s.ExpeditionEnded(quest.Expedition, ClientSession.RunEarly, GameClock.UnixSeconds + 1);
                break;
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
                // the articles a Kill step asks to bring along (742 Crab Pincers, 745 wool)
                foreach (QuestItem item in quest.Requires) Give(item.Name, Math.Max(1, item.Amount) - s.Owned(item.Name));
                break;
            case QuestKind.Bring:
                if (quest.Requires.Count > 0) foreach (QuestItem item in quest.Requires) Give(item.Name, Math.Max(1, item.Amount) - s.Owned(item.Name));
                else Give(quest.Item, quest.Count - s.Owned(quest.Item));
                break;
            case QuestKind.Deliver:
                foreach (QuestItem item in quest.GiveItems) Give(item.Name, Math.Max(1, item.Amount) - s.Owned(item.Name));
                break;
            case QuestKind.Visit:
                s.OnSceneVisited(quest.Scene);
                break;
            case QuestKind.Earn:
                s.SetMoney(Math.Max(s.Money, quest.Count + Math.Max(quest.Fee, 0)));
                break;
            case QuestKind.Skill:
                if (quest.Skill.StartsWith("US_", StringComparison.Ordinal))
                {
                    if (c.UniqueSkills.FirstOrDefault(u => u.Key == quest.Skill) is { } unique) unique.Level = Math.Max(unique.Level, quest.Count);
                    else c.UniqueSkills.Add(new UniqueSkillEntry { Key = quest.Skill, Level = quest.Count });
                }
                else if (s.SkillLevel(quest.Skill) < quest.Count) Research070Helpers.SetSkill(context, s, quest.Skill, quest.Count);
                break;
            case QuestKind.Rank:
                c.Rank = Math.Max(c.Rank, quest.Count);
                break;
            case QuestKind.Deposit:
                if (c.Bank < quest.Count)
                {
                    s.SetMoney(Math.Max(s.Money, quest.Count));
                    s.Deposit(quest.Count - c.Bank);
                }
                break;
            case QuestKind.Learn:
                for (int i = 0; i < quest.Count; i++) s.OnLessonTaken(quest.TargetName.Length > 0 ? quest.TargetName : "SKILL_MINING");
                break;
        }
        if (quest.Fee > 0 && s.Money < quest.Fee) s.SetMoney(quest.Fee);
        if (quest.Sailors > 0) c.Sailors = Math.Max(c.Sailors, Math.Min(quest.Sailors, s.FleetSailorsMax));
        s.OnNpcTalked(quest.ReturnTo);
        if ((quest.TalkAt != 0 || quest.Kind == QuestKind.Expedition) && c.Quests.FirstOrDefault(q => q.Id == quest.Id) is { } open)
            typeof(ClientSession).GetMethod("HandInQuest", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s, [quest, open, null, false]);
        return s.QuestCompleted(quest.Id);
    }

    /// <summary>
    /// 741 "Skill Master" (NewTask-1-741-N: "Learn a skill from the Skill Tutor", then report to the Profession Mentor) is not
    /// done by talking: it waits for a lesson at a Skill Tutor taken after accepting. The other steps of 740-766 that were a
    /// plain talk follow their 0.70 text too: 748 Bare-handed Fighting (a starting skill here), 759 a Grappling Hook, 764
    /// Ordinary letter paper.
    /// </summary>
    [Client070InstallFact]
    public async Task Skill_master_waits_for_a_lesson_at_the_skill_tutor()
    {
        var server = _fixture.Server!;
        QuestBook book = QuestBook.For(server.Settings);
        QuestDefinition master = book.Find(741)!;
        Assert.Equal(QuestKind.Learn, master.Kind);
        Assert.Equal(1, master.Count);
        Assert.Equal(QuestKind.Skill, book.Find(748)!.Kind);
        Assert.Equal("SKILL_HAND", book.Find(748)!.Skill);
        Assert.Equal((QuestKind.Bring, "IDName00003584"), (book.Find(759)!.Kind, book.Find(759)!.Item));
        Assert.Equal((QuestKind.Bring, "IDName00004391"), (book.Find(764)!.Kind, book.Find(764)!.Item));
        foreach (int id in new[] { 741, 748, 759, 764 })
            Assert.False(book.IsHidden(id), $"{id} hidden: {(book.IsHidden(id) ? book.Hidden[id] : "")}");

        ServerContext context = server.Context;
        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "skillmaster", Password = "pw" });
        await client.JoinAsync("SkillMaster");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("SkillMaster")!;
            if (!s.QuestCompleted(740)) s.Character.CompletedQuests.Add(new QuestProgress { Id = 740, Date = "2007-01-01" });
            if (!s.QuestActive(741)) s.StartQuest(master);
            Assert.True(s.QuestActive(741));
            s.OnNpcTalked(master.ReturnTo);
            Assert.False(s.QuestCompleted(741), "741 handed in without a lesson");
            s.OnLessonTaken("SKILL_MINING");
            s.OnNpcTalked(master.ReturnTo);
            Assert.True(s.QuestCompleted(741), "741 not handed in after a lesson");
        }
        client.Dispose();
    }

    /// <summary>
    /// The Profession Mentor chain 740-766 can be played to its end (rc10): 756 "The King's Reward 1" asks for Ship Armour, which
    /// the Athens Port Shipyard Boss sells again (Level 1 Ship Armour, 1,300 silver: WikiHouse ShipItem/Armour 2007 [high]; the IGG
    /// city page lists armour at the Athens, Alexandria and Beirut shipyards [high]), and every step asks what its 0.70 text names:
    /// 742 5 Crab Pincers besides the turtle, 745 5 Fine Wool and 10 Wool, 747 an Inferior Sewing Kit, 751 50 sailors aboard,
    /// 753 Wheat with the mutton, 755 a deposit at the bank (carrying silver is not enough), 756 400 Cannon Balls.
    /// </summary>
    [Client070InstallFact]
    public async Task The_profession_mentor_chain_is_offered_to_its_end_and_asks_its_070_articles()
    {
        var server = _fixture.Server!;
        ServerContext context = server.Context;
        QuestBook book = QuestBook.For(server.Settings);
        Assert.Empty(Enumerable.Range(740, 27).Where(book.IsHidden).Select(id => $"{id} {book.Hidden[id]}"));
        QuestDefinition Q(int id) => book.Find(id)!;
        string[] Articles(int id) => Q(id).Requires.Select(i => $"{i.Name}*{Math.Max(1, i.Amount)}").ToArray();
        Assert.Equal((QuestKind.Kill, "Turtle"), (Q(742).Kind, Q(742).TargetName));
        Assert.Equal(["IDName00004658*5"], Articles(742));
        Assert.Equal(["IDName00000250*5", "IDName00000248*10"], Articles(745));
        Assert.Contains("IDName00003703*1", Articles(747));
        Assert.Equal((QuestKind.Bring, "IDName00004590", 1000, 50), (Q(751).Kind, Q(751).Item, Q(751).Count, Q(751).Sailors));
        Assert.Equal(["IDName00003413*5", "IDName00003423*5"], Articles(753));
        Assert.Equal((QuestKind.Deposit, 1, 0), (Q(755).Kind, Q(755).Count, Q(755).Fee));
        Assert.Equal(["IDName00000333*400", "IDName00004052*1"], Articles(756));
        // the Athens Port shipyard sells the Level 1 Ship Armour at its 2007 price
        NpcDefinition yard = context.Data.Npcs.Values.Single(n => n.Scene == 1024002 && n.Name == "Shipyard Boss");
        Assert.Contains(yard.Shop!.Values, shelf => shelf.Contains("IDName00004052"));
        Assert.Equal(1300, context.Data.PriceOf("IDName00004052"));
        Say("756 at the shipyard: " + string.Join(", ", Q(756).Requires.Select(i => $"{i.Amount} x {context.Data.NameOf(i.Name)} at {context.Data.ShopPriceOf(i.Name)}"))
            + $" = {Q(756).Requires.Sum(i => (long)i.Amount * context.Data.ShopPriceOf(i.Name)):N0} silver; the chain pays {Enumerable.Range(740, 16).Sum(id => (long)Q(id).Gold):N0} silver through 755");

        var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "kingsreward", Password = "pw" });
        await client.JoinAsync("KingsReward");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (context.World.Sync)
        {
            ClientSession s = context.World.FindPlayer("KingsReward")!;
            void Start(int id)
            {
                foreach (int pre in Q(id).Prerequisites)
                    if (!s.QuestCompleted(pre)) s.Character.CompletedQuests.Add(new QuestProgress { Id = pre, Date = "2007-01-01" });
                if (!s.QuestActive(id)) s.StartQuest(Q(id));
                Assert.True(s.QuestActive(id), $"{id} not started");
            }
            // 742: the turtle alone is not enough
            Start(742);
            MonsterDefinition turtle = context.Data.Monsters.Values.Where(m => m.Name == "Turtle").OrderBy(m => m.Id).First();
            s.OnMonsterKilled(turtle.Id);
            s.OnNpcTalked(Q(742).ReturnTo);
            Assert.False(s.QuestCompleted(742), "742 handed in without the Crab Pincers");
            // 755: silver carried is not a deposit
            Start(755);
            s.SetMoney(10_000);
            s.OnNpcTalked(Q(755).ReturnTo);
            Assert.False(s.QuestCompleted(755), "755 handed in without a deposit");
            s.Deposit(1);
            s.OnNpcTalked(Q(755).ReturnTo);
            Assert.True(s.QuestCompleted(755), "755 not handed in after a deposit of 1 silver");
            // 751: the provisions without the sailors are not enough
            Start(751);
            s.Character.Sailors = 0;
            if (!(bool)ReceiveIntoBag.Invoke(s, ["IDName00004590", context.Data.PhotoOf("IDName00004590"), 1000, "(test)", null])!)
            {
                Dictionary<int, ItemStack> page = s.Bags[ViewId.ShipArticle];
                page[Enumerable.Range(1, ViewId.BagBaseSlots).First(slot => !page.ContainsKey(slot))] = new ItemStack { Name = "IDName00004590", Amount = 1000 };
            }
            s.OnNpcTalked(Q(751).ReturnTo);
            Assert.False(s.QuestCompleted(751), "751 handed in without sailors");
            s.Character.Sailors = Math.Min(50, s.FleetSailorsMax);
            s.OnNpcTalked(Q(751).ReturnTo);
            Assert.True(s.QuestCompleted(751), $"751 not handed in with {s.Character.Sailors} sailors aboard");
            // 756: what the shipyard sells goes onto the ship (balls into the magazine, the armour fitted) and counts there
            Start(756);
            s.OnNpcTalked(Q(756).ReturnTo);
            Assert.False(s.QuestCompleted(756), "756 handed in with nothing bought");
            int balls = s.Character.Ammunition!.GetValueOrDefault("IDName00000333");
            s.AddAmmunition("IDName00000333", Math.Max(0, 400 - balls));
            s.Character.ShipArmour = new ItemStack { Name = "IDName00004052", Photo = context.Data.PhotoOf("IDName00004052"), Amount = 1 };
            s.OnNpcTalked(Q(756).ReturnTo);
            Assert.True(s.QuestCompleted(756), "756 not handed in with 400 balls in the magazine and the armour fitted");
            Assert.Equal(Math.Max(400, balls), s.Character.Ammunition!.GetValueOrDefault("IDName00000333"));
            Assert.Equal("IDName00004052", s.Character.ShipArmour?.Name);
            // 759: the Grappling Hook the shipyard fits to the ship counts too
            Start(759);
            s.Character.ShipHook = "IDName00003584";
            s.OnNpcTalked(Q(759).ReturnTo);
            Assert.True(s.QuestCompleted(759), "759 not handed in with the Grappling Hook fitted");
            Assert.Equal("IDName00003584", s.Character.ShipHook);
            // a captain past the 1-20 window on the way still gets the next step once, but not 766 again
            for (int i = 0; i < 200 && s.VocationLevel <= 20; i++) s.GainVocationExperience(1_000_000, announce: false);
            Assert.True(s.VocationLevel > 20, $"vocation {s.VocationLevel}");
            foreach (int pre in Q(764).Prerequisites) if (!s.QuestCompleted(pre)) s.Character.CompletedQuests.Add(new QuestProgress { Id = pre, Date = "2007-01-01" });
            Assert.True(s.QuestAvailable(Q(764)), $"764 cut off at profession level {s.ProfessionLevel}");
            foreach (int id in new[] { 764, 765, 766 }) if (!s.QuestCompleted(id)) s.Character.CompletedQuests.Add(new QuestProgress { Id = id, Date = "2007-01-01" });
            Assert.False(s.QuestAvailable(Q(766)), "766 repeated past profession level 20");
        }
        client.Dispose();
    }

    /// <summary>
    /// Shipyard cannons and cannon balls carry their 0.70-era prices instead of the catalogue's 10-silver fallback (rc10):
    /// VCO Almanac 1.09 (2008) Werkzeuge list, the shipyard cannons 50 / 400 / 1,500 / 3,500 / 6,800 / 12,000 / 18,000 / 25,000 /
    /// 35,000 / 45,000 silver by level [high]; Cannon Balls 3 (WikiHouse ShipItem 2007 [high]), the special balls 10 and the
    /// Quality ones 20 (IGG "ship equipment" page, 2009 [medium-high]).
    /// </summary>
    [Client070InstallFact]
    public void Shipyard_cannons_and_balls_carry_their_2007_prices()
    {
        GameData data = _fixture.Server!.Context.Data;
        Assert.Equal(50, data.PriceOf("IDName00000579"));      // Cannon
        Assert.Equal(400, data.PriceOf("IDName00000588"));     // Light Cannon
        Assert.Equal(45000, data.PriceOf("IDName00000617"));   // Dictator Cannon
        Assert.Equal(3, data.PriceOf("IDName00000333"));       // Cannon Balls
        Assert.Equal(10, data.PriceOf("IDName00000334"));      // Armor Piercing Ball
        Assert.Equal(20, data.PriceOf("IDName00000337"));      // Quality Armor Piercing Ball
        var unpriced = ItemCatalog.Names.Where(key => ItemCatalog.Text(key, "GoodsType") is "Cannon" or "Ammunition" && !data.Items.Goods.ContainsKey(key)).ToList();
        Assert.True(unpriced.Count == 0, "cannons or balls without a price: " + string.Join(", ", unpriced));
    }

    // The Newbie Guide steps 614-616 have no NewTask.idres reward line; the journal pass's placeholder (20,000 Profession EXP a
    // level of a level-20 guess = 400,000 each) is gone, and no step of the four pays more than the chain's sourced 617.
    [Client070InstallFact]
    public void The_newbie_guide_quests_pay_no_placeholder()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        QuestDefinition sourced = book.Find(617)!;
        foreach (int id in new[] { 614, 615, 616 })
        {
            QuestDefinition q = book.Find(id)!;
            long exp = q.Experience + q.SkillRewards.Values.Sum(v => (long)v);
            Assert.InRange(exp, 1, sourced.Experience);
            Assert.True(q.Gold <= sourced.Gold, $"{id} pays {q.Gold} silver");
            Assert.DoesNotContain("rewards [low]", q.Source);
        }
    }

    // A NewTask step whose "-N" line names another step as done ("Pirates'BuddiesComplete") follows it: "Catch the Lord First"
    // and its 1,000,000 silver bounty come after the level-34 "Pirates' Buddies", once, not as a vocation-20 daily report.
    [Client070InstallFact]
    public void NewTask_steps_follow_the_step_their_070_line_names()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        foreach ((int id, int before) in new[] { (809, 808), (816, 815), (819, 818), (838, 837), (852, 851) })
        {
            QuestDefinition q = book.Find(id)!, pre = book.Find(before)!;
            Assert.Contains(before, q.Prerequisites);
            Assert.True(q.MinLevel >= pre.MinLevel, $"{id} offered at {q.MinLevel}, before {before} at {pre.MinLevel}");
            Assert.Equal(0, q.CooldownHours);
        }
        Assert.True(book.Find(819)!.MinLevel >= 34);
    }

    // The tutorial chain pays at most what 0.70 NewTask.idres says: the total EXP of The Birth of New Hero (740-766) is at most the
    // 0.70 sum (2,162,050 Profession + Eloquence EXP), so no later reward table can inflate it unnoticed. Since 2026-12-21 the
    // generator pays the Profession part as the same share of a level on the BBO vocation curve (about 0.6-0.7 of the 0.70
    // amounts here, RescaleTutorialVocation070), so the sum is lower; the levels it reaches are checked above.
    [Client070InstallFact]
    public void The_profession_quest_chain_keeps_its_070_total()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        long total = 0;
        for (int id = 740; id <= 766; id++)
        {
            QuestDefinition q = book.Find(id)!;
            total += q.Experience + q.SkillRewards.Values.Sum(v => (long)v);
        }
        Assert.InRange(total, 1_000_000, 2_162_050);
    }

    /// <summary>
    /// 2007 IGG shop ladder (vc.igg.com Equipment.php, Wayback 2007-10-11, reference_equipment_tables.csv): the strongest article
    /// a skill level may wear. Level 1: Officer Command Sword / Falchion attack 8, Officer Gun 15; level 11: Ensign Command
    /// Sword / Falchion 15, Ensign Gun 20.
    /// </summary>
    private static int PeriodAttackCap(string goodsType, int needLevel)
    {
        bool gun = goodsType == "Gun";
        return needLevel < 11 ? (gun ? 15 : 8) : needLevel < 21 ? (gun ? 20 : 15) : int.MaxValue;
    }

    [Client070InstallFact]
    public void No_early_quest_reward_weapon_beats_the_2007_shop_ladder()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        var strong = new List<string>();
        foreach (QuestDefinition q in book.Quests.Where(q => q.MaxLevel is > 0 and <= 20 || q.MinLevel <= 20 && q.Category.Contains("Novice", StringComparison.OrdinalIgnoreCase)
                     || q.Category.Contains("Newbie", StringComparison.OrdinalIgnoreCase) || q.Category == "Prologue"))
            foreach (QuestItem item in q.RewardItems)
            {
                if (ItemCatalog.Text(item.Name, "WearProp") != "RightHand" || ItemCatalog.Number(item.Name, "AddAT") <= 0) continue;
                int at = ItemCatalog.Number(item.Name, "AddAT"), need = ItemCatalog.Number(item.Name, "NeedSkillLevel");
                string type = ItemCatalog.Text(item.Name, "GoodsType");
                if (at > PeriodAttackCap(type, need)) strong.Add($"{q.Id} {item.Name} {type} need {need} attack {at}");
            }
        Assert.True(strong.Count == 0, "early quest weapons above the 2007 shop ladder: " + string.Join("; ", strong));
        // nor any weapon of the catalog a low skill level may wear (shops, drops, crafting, gifts); what only the expeditions give has a ladder
        // of its own (better than anything made or sold at its level, no better than the best made ten levels higher: OverlandRewardTests, OverlandPrizeTests)
        Assert.True(ItemCatalog.Names.Count(n => ItemCatalog.Text(n, "WearProp") == "RightHand" && ItemCatalog.Number(n, "AddAT") > 0) > 100, "the weapon catalog is not loaded");
        var catalog = ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "WearProp") == "RightHand" && ItemCatalog.Number(n, "AddAT") > 0 && !OverlandFinds.Given(n))
            .Where(n => ItemCatalog.Number(n, "AddAT") > PeriodAttackCap(ItemCatalog.Text(n, "GoodsType"), ItemCatalog.Number(n, "NeedSkillLevel")))
            .Select(n => $"{n} {ItemCatalog.Text(n, "GoodsType")} need {ItemCatalog.Number(n, "NeedSkillLevel")} attack {ItemCatalog.Number(n, "AddAT")}").ToList();
        Assert.True(catalog.Count == 0, "low-level weapons above the 2007 shop ladder: " + string.Join("; ", catalog));
        // the newbie weapons themselves (740 and 747, choose one): blacksmith level (rc8 tester report "Verne's newbie weapon is
        // too powerful"; Generator.NoviceWeapons070)
        Assert.Equal(4, ItemCatalog.Number("ZZB005085", "AddAT"));
        Assert.Equal(5, ItemCatalog.Number("ZZB005001", "AddAT"));
        Assert.Equal(7, ItemCatalog.Number("ZZB005169", "AddAT"));
    }

    /// <summary>
    /// No weapon a tutorial quest hands out is better than what the Blacksmiths sell for the same skill level: attack, hit and HP
    /// each at most the best Blacksmith article of the same skill at or below its skill level (Athens: Cutlass 4, Infantry
    /// Falchion 5, Short Gun 7 at level 1; Knight Cutlass 7, Kukri 8, Flintlock 10 at level 11).
    /// </summary>
    [Client070InstallFact]
    public void Newbie_quest_weapons_are_no_better_than_the_blacksmiths()
    {
        var server = _fixture.Server!;
        QuestBook book = QuestBook.For(server.Settings);
        bool Weapon(string n) => ItemCatalog.Text(n, "WearProp") == "RightHand" && ItemCatalog.Number(n, "AddAT") > 0;
        var smith = server.Context.Data.Npcs.Values.Where(n => n.Name == "Blacksmith" && n.Shop != null)
            .SelectMany(n => n.Shop!.Values.SelectMany(page => page)).Where(Weapon).Distinct().ToList();
        Assert.NotEmpty(smith);
        var rewards = book.Quests.Where(q => q.MaxLevel is > 0 and <= 20 || q.Category.Contains("Novice", StringComparison.OrdinalIgnoreCase)
                || q.Category.Contains("Newbie", StringComparison.OrdinalIgnoreCase) || q.Category == "Prologue")
            .SelectMany(q => q.RewardItems.Select(i => i.Name)).Where(Weapon).Distinct().ToList();
        Assert.Contains("ZZB005085", rewards);
        var better = new List<string>();
        foreach (string w in rewards)
        {
            string skill = ItemCatalog.Text(w, "NeedSkill");
            int need = ItemCatalog.Number(w, "NeedSkillLevel");
            var peers = smith.Where(s => ItemCatalog.Text(s, "NeedSkill") == skill && ItemCatalog.Number(s, "NeedSkillLevel") <= need).ToList();
            if (peers.Count == 0) continue;
            foreach (string stat in new[] { "AddAT", "AddHitRatio", "AddMaxHP" })
                if (ItemCatalog.Number(w, stat) > peers.Max(s => ItemCatalog.Number(s, stat)))
                    better.Add($"{w} {stat} {ItemCatalog.Number(w, stat)} > blacksmith {peers.Max(s => ItemCatalog.Number(s, stat))}");
        }
        Assert.True(better.Count == 0, "tutorial reward weapons above the Blacksmith's: " + string.Join("; ", better));
    }
}
