using System.Text.Json;
using System.Text.Json.Nodes;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Achievements (docs/design/achievements.md): the list, the pay, the counters, old saves and the notice.</summary>
[Collection("server")]
public sealed class AchievementTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private ServerContext Context => fixture.Server!.Context;
    private AchievementBook Book => AchievementBook.For(Context.Settings);
    private GameRules Rules => Context.Data.Rules;

    private async Task<GameClient> Join(string name)
    {
        var c = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        await c.JoinAsync(name);
        Assert.True(await c.PumpUntilAsync(() => c.World.Self.MoveCount > 0 && c.World.Views.Count > 0, Wait));
        return c;
    }

    private void Run(GameClient c, Action<ClientSession> action)
    {
        lock (Context.World.Sync) action(Context.World.Sessions.Single(s => s.Name == c.Options.Account));
    }

    // ---- the list ---------------------------------------------------------------------------------------------------------

    [ClientInstallFact]
    public void Every_line_of_the_list_can_be_counted()
    {
        Assert.Equal(205, Book.StepCount);
        Assert.Equal(Book.Achievements.Count, Book.Achievements.Select(line => line.Id).Distinct().Count());
        Assert.Equal(AchievementBook.CurrentVersion, Book.Achievements.Max(line => line.Since));
        foreach (AchievementDefinition line in Book.Achievements)
        {
            Assert.True(Context.Achievements.Knows(line.Measure), $"{line.Id}: nothing counts \"{line.Measure}\"");
            Assert.True(Book.CategoryOf(line) != null, $"{line.Id} has no category");
            Assert.NotEmpty(line.Steps);
            for (int i = 1; i < line.Steps.Count; i++)
                Assert.True(line.Steps[i].Goal > line.Steps[i - 1].Goal && line.Steps[i].Level >= line.Steps[i - 1].Level, $"{line.Id} step {i + 1} is no step up");
            foreach (AchievementStep step in line.Steps)
            {
                Assert.InRange(step.Level, 1, Rules.Vocation.MaxLevel);
                Assert.True(line.TextOf(step).Length > 0, $"{line.Id} does not say what to do for {step.Goal}");
            }
        }
        // a counter nobody raises would be a goal nobody reaches: each deed's name stands in the server's code
        string code = string.Join('\n', Directory.EnumerateFiles(Path.Combine(TestEnvironment.RepositoryRoot, "src", "VoyageCentury.Core"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
        foreach (string measure in Book.Achievements.Select(line => line.Measure).Where(AchievementMeasures.Counted))
        {
            string key = measure[(measure.IndexOf(':') + 1)..];
            string? family = new[] { "clear:", "run:", "chest:" }.FirstOrDefault(start => key.StartsWith(start, StringComparison.Ordinal));
            Assert.Contains($"\"{family ?? key}\"", code);
        }
    }

    [ClientInstallFact]
    public void Every_goal_can_be_reached()
    {
        EmulatorSettings settings = Context.Settings;
        long Highest(string measure) => Book.Achievements.Where(line => line.Measure == measure).SelectMany(line => line.Steps).Max(step => step.Goal);
        void Enough(string measure, long there) { output.WriteLine($"{measure}: goal {Highest(measure)}, there are {there}"); Assert.True(there >= Highest(measure), $"{measure}: goal {Highest(measure)}, there are only {there}"); }

        // places a captain gets to: the target of a way, or a scene with people in it
        var reachable = SceneLinks.Load(settings).Links.Select(link => link.TargetScene).Concat(Context.Data.Npcs.Values.Select(npc => npc.Scene))
            .Where(Context.Data.Scenes.Exists).Distinct().ToList();
        foreach (string kind in new[] { "city", "suburb", "island", "tavern" })
            Enough("places:" + kind, Context.Achievements.Of(Seen(reachable), "places:" + kind));

        var monsters = Context.Data.Monsters.Values.Where(m => m.Bounty == null && !m.Guard).ToList();
        Enough("set:species", monsters.Select(m => m.Name).Distinct().Count());
        Enough("deed:strongest", monsters.Max(m => m.Level));
        Enough("set:pets", PetCatalog.For(settings).Species.Count);
        Enough("drawings", RecipeDrawings().Count);
        TreasureBook treasures = TreasureBook.For(settings);
        Enough("set:treasures", treasures.ByKey.Count);
        GameplayData gameplay = GameplayData.For(settings);
        Enough("set:goods", gameplay.Ports.SelectMany(port => port.Produces.Keys).Distinct().Count());
        Enough("set:markets", gameplay.Ports.Select(port => port.Place).Distinct().Count());
        DiscoveryBook finds = DiscoveryBook.For(settings);
        var placed = finds.Spots.Where(find => find.Scene != 0 || find.Route == "city").ToList();
        Enough("finds", placed.Count);
        Enough("finds:proven", placed.Count);
        Enough("finds:grade", placed.Max(find => find.Grade));
        var all = new CharacterRecord { Discoveries = new SortedSet<int>(placed.Select(find => find.Id)) };
        Enough("finds:kinds", Context.Achievements.Of(all, "finds:kinds"));
        Enough("finds:regions", Context.Achievements.Of(all, "finds:regions"));
        QuestBook quests = QuestBook.For(settings);
        Enough("tasks", quests.Quests.Count);
        Enough("companies:tasks", quests.Quests.Count(quest => quest.Company.Length > 0));
        Enough("companies:rank", CompanyBook.For(settings).Companies.Max(company => company.Ranks.Count));
        Enough("noble", Rules.Nobility.MaxRank);
        ShipCatalogData yard = ShipCatalog.Load(settings);
        Enough("ships:tier", yard.Ships.Max(ship => ship.Tier));
        foreach (string key in new[] { "mallorca", "crete", "madagascar", "tajmahal", "mausoleum", "hurricane", "maya" })
        {
            InstanceDefinition instance = InstanceDirectory.Of(Context).Data.Instances.Single(i => i.Key == key);
            MonsterDefinition? leader = InstanceDirectory.Of(Context).LastLeader(instance);
            output.WriteLine($"{key}: {leader?.Name} (level {leader?.Level}) in {leader?.Scene}");
            Assert.True(leader != null, $"{key} has no leader");
        }
    }

    private static CharacterRecord Seen(IEnumerable<int> scenes)
    {
        var record = new CharacterRecord();
        foreach (int scene in scenes) AchievementMeasures.Meet(record, AchievementMeasures.Places, scene.ToString());
        return record;
    }

    private Dictionary<string, string> RecipeDrawings() => RecipeBook.For(Context.Settings).DrawingBases;

    // ---- the pay ----------------------------------------------------------------------------------------------------------

    [ClientInstallTheory]
    [InlineData(5, 19, 200, 47, 500)]
    [InlineData(10, 150, 800, 370, 2_000)]
    [InlineData(20, 2_400, 3_000, 6_000, 7_500)]
    [InlineData(40, 19_000, 12_000, 48_000, 30_000)]
    [InlineData(60, 65_000, 28_000, 160_000, 70_000)]
    [InlineData(80, 150_000, 60_000, 380_000, 150_000)]
    [InlineData(100, 300_000, 110_000, 750_000, 275_000)]
    [InlineData(120, 500_000, 130_000, 1_300_000, 325_000)]
    public void A_step_pays_by_its_level(int level, long experience, long silver, long bigExperience, long bigSilver)
    {
        AchievementRules pay = Rules.Achievements;
        Assert.Equal((experience, silver), (pay.Experience(Rules.Vocation, level, false), pay.SilverOf(level, false)));
        Assert.Equal((bigExperience, bigSilver), (pay.Experience(Rules.Vocation, level, true), pay.SilverOf(level, true)));
        // never more than a tenth of the captain's own next level, and nothing at the top
        Assert.Equal(Math.Max(1, Rules.Vocation.ToNext(12) / 10), pay.Braked(Rules.Vocation, 10_000_000, 12));
        Assert.Equal(0, pay.Braked(Rules.Vocation, experience, Rules.Vocation.MaxLevel));
    }

    /// <summary>The owner's rule "no fast XP": from level 40 on, everything up to a level is under 4 % of the way there.</summary>
    [ClientInstallFact]
    public void All_achievements_together_are_a_small_part_of_the_way()
    {
        for (int level = 20; level <= 120; level += 10)
        {
            long sum = Book.Achievements.SelectMany(line => line.Steps).Where(step => step.Level <= level).Sum(step => Rules.Achievements.Experience(Rules.Vocation, step.Level, step.Big));
            double share = 100.0 * sum / Rules.Vocation.TotalAt(level);
            output.WriteLine($"to level {level}: {sum:N0} experience, {share:0.0} %");
            Assert.True(share < (level < 40 ? 7 : 4), $"to level {level} the achievements give {share:0.0} %");
        }
    }

    /// <summary>What a new captain starts with (the port of arrival as a finding, friendly nations) is no deed of his.</summary>
    [ClientInstallFact]
    public void A_new_captain_has_achieved_nothing_yet()
    {
        using GameClient c = Join("Itachnew").GetAwaiter().GetResult();
        Run(c, s =>
        {
            int before = s.Money;
            s.CheckAchievements();
            // the test world gives new captains more silver than the game does, so the purse does not count here
            Assert.Empty(s.Character.Achieved.Keys.Where(key => !key.StartsWith("trade.purse", StringComparison.Ordinal)));
            Assert.True(s.Money - before <= 200);
        });
    }

    [ClientInstallFact]
    public async Task A_step_is_paid_at_once_and_only_once()
    {
        using GameClient c = await Join("Itachpaid");
        var told = new List<string>();
        c.SystemMessageReceived += message => { lock (told) told.Add(message.Text); };
        Run(c, s =>
        {
            s.CheckAchievements(); // what a new captain has reached by being there
            s.SetVocationLevel(30);
            s.SetMoney(50_000); // the pay does not fill the purse to the next goal of its own
            s.CheckAchievements();
            foreach (AchievedStep done in s.Character.Achieved.Values) done.New = false;
            int money = s.Money;
            long experience = s.Character.VocationExp;
            s.Character.ShipsSunk = 10; // Down Below I (level 5) and II (level 10)
            s.CheckAchievements();
            Assert.Equal(money + 200 + 800, s.Money);
            Assert.Equal(experience + 19 + 150, s.Character.VocationExp);
            Assert.True(s.Character.Achieved["sea.sunk.1"].New && s.Character.Achieved["sea.sunk.2"].New);
            Assert.False(s.Character.Achieved.ContainsKey("sea.sunk.3"));
            s.CheckAchievements();
            Assert.Equal(money + 1_000, s.Money);
            // the same after the save went to disk and back
            CharacterRecord again = JsonSerializer.Deserialize<CharacterRecord>(JsonSerializer.Serialize(s.Character, EmulatorSettings.Json), EmulatorSettings.Json)!;
            Assert.Equal(AchievementBook.CurrentVersion, again.AchievementsVersion);
            Assert.Empty(Book.Reached(again, Context.Achievements));
        });
        Assert.True(await c.PumpUntilAsync(() => { lock (told) return told.Any(t => t.StartsWith("Achievement: Down Below II.", StringComparison.Ordinal)); }, Wait));
        Run(c, s => Assert.DoesNotContain(s.Character.Achieved.Values, done => done.New));
    }

    [ClientInstallFact]
    public async Task A_deed_far_above_the_captain_pays_a_tenth_of_his_own_level()
    {
        using GameClient c = await Join("Itachbrake");
        Run(c, s =>
        {
            s.SetVocationLevel(12);
            s.SetMoney(50_000); // no goal of the purse is crossed by the pay itself
            s.CheckAchievements();
            long before = s.Character.VocationExp;
            s.DeedBest("strongest", 30); // a step of level 30, worth 8,100
            s.CheckAchievements();
            Assert.Equal(Rules.Vocation.ToNext(12) / 10, s.Character.VocationExp - before);
            s.SetVocationLevel(120);
            s.CheckAchievements();
            long top = s.Character.VocationExp;
            int money = s.Money;
            s.DeedBest("strongest", 60);
            s.CheckAchievements();
            Assert.Equal(top, s.Character.VocationExp);
            Assert.Equal(money + 28_000, s.Money);
        });
    }

    // ---- the notice -------------------------------------------------------------------------------------------------------

    [ClientInstallFact]
    public async Task The_notice_waits_for_the_end_of_a_fight_and_joins_several()
    {
        using GameClient c = await Join("Itachnotice");
        var told = new List<string>();
        c.SystemMessageReceived += message => { lock (told) if (message.Text.StartsWith("Achievement:", StringComparison.Ordinal)) told.Add(message.Text); };
        var notices = Notices(c);
        c.Command("VoyageLog refresh"); // as the client does once its HUD stands
        await c.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        lock (told) told.Clear();
        notices.Clear();
        Run(c, s =>
        {
            s.MarkInCombat();
            s.Deed("letter");
            s.Deed("craft", 10);
        });
        await c.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        lock (told) Assert.Empty(told);
        Run(c, s => Assert.True(s.Character.Achieved["friends.letter.1"].New && s.Character.Achieved["crafts.made.1"].New)); // paid already
        Assert.True(await c.PumpUntilAsync(() => notices.Count > 0, TimeSpan.FromSeconds(20)));
        JsonElement notice = Assert.Single(notices);
        Assert.Equal(2, notice.GetProperty("Count").GetInt32());
        Assert.Equal(2, notice.GetProperty("Rows").GetArrayLength());
        lock (told) Assert.Equal(2, told.Count);
    }

    private static List<JsonElement> Notices(GameClient c, string kind = "Achieved")
    {
        var pages = new List<JsonElement>();
        var payload = new System.Text.StringBuilder();
        c.ScriptReceived += message =>
        {
            var command = ScriptCommand.Parse(message.Text);
            if (command.Verb != "VoyageLog" || command.Words[0] != kind) return;
            if (command.Words[1] == "0") payload.Clear();
            payload.Append(command.Words[3]);
            if (payload.Length == int.Parse(command.Words[2])) pages.Add(JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(payload.ToString())));
        };
        return pages;
    }

    [ClientInstallFact]
    public void A_beast_seen_in_passing_is_no_rare_one_until_it_is_authenticated()
    {
        DiscoveryDefinition beast = DiscoveryBook.For(Context.Settings).Spots.First(find => find.Category == "animal" && find.Route == "land" && find.Grade == 8);
        var record = new CharacterRecord { Discoveries = [beast.Id], AuthenticatedDiscoveries = [] };
        Assert.Equal(0, Context.Achievements.Of(record, "finds:grade"));
        record.AuthenticatedDiscoveries.Add(beast.Id);
        Assert.Equal(8, Context.Achievements.Of(record, "finds:grade"));
    }

    // ---- the page ---------------------------------------------------------------------------------------------------------

    [ClientInstallFact]
    public async Task The_page_shows_totals_the_closest_steps_and_keeps_the_odd_ones_secret()
    {
        using GameClient c = await Join("Itachpage");
        List<JsonElement> pages = Notices(c, "Achievements"), deeds = Notices(c, "Deeds");
        Run(c, s => { s.Character.ShipsSunk = 9; s.Deed("pipe"); s.CheckAchievements(); });
        c.Command("VoyageLog achievements");
        c.Command("VoyageLog deeds sea");
        c.Command("VoyageLog deeds odd");
        c.Command("VoyageLog deeds nothing");
        Assert.True(await c.PumpUntilAsync(() => pages.Count == 1 && deeds.Count == 2, Wait));
        Assert.Equal(205, pages[0].GetProperty("Total").GetInt32());
        Assert.Equal(15, pages[0].GetProperty("Categories").GetArrayLength());
        Assert.Contains(pages[0].GetProperty("Rows").EnumerateArray(), row => row.GetProperty("Id").GetString() == "sea.sunk" && row.GetProperty("Have").GetInt32() == 9);
        var sunk = deeds[0].GetProperty("Rows").EnumerateArray().Where(row => row.GetProperty("Id").GetString() == "sea.sunk").ToList();
        Assert.Equal(["Sink a ship", "Sink 10 ships"], sunk.Select(row => row.GetProperty("Text").GetString())); // the one done and the next, no more
        Assert.True(sunk[0].GetProperty("Done").GetBoolean() && !sunk[1].GetProperty("Done").GetBoolean());
        // the highest rank beaten is no count: the page says "Best rank 0 of 3"
        Assert.Equal(("", "rank"), (sunk[1].GetProperty("Best").GetString(),
            deeds[0].GetProperty("Rows").EnumerateArray().First(row => row.GetProperty("Id").GetString() == "sea.rank").GetProperty("Best").GetString()));
        foreach (JsonElement row in deeds[1].GetProperty("Rows").EnumerateArray())
            Assert.Equal(row.GetProperty("Id").GetString() == "odd.pipe" ? "Smoke a pipe in peace for five minutes" : "?", row.GetProperty("Text").GetString());
    }

    /// <summary>"Best" is a word of the protocol: translated, the client's "Best rank 0 of 3" fell apart ("Best rütbe 0 of 3").</summary>
    [Fact]
    public void The_kind_of_a_best_is_sent_as_it_is_in_every_language()
    {
        var turkish = new OpenVCO.Formats.I18n.Translator("tr");
        turkish.AddTable(new Dictionary<string, string> { ["rank"] = "rütbe", ["Sink a ship"] = "Bir gemi batırın" });
        JsonNode row = JsonNode.Parse(VoyageCentury.Core.Localization.LocalizedText.Json("""{"Rows":[{"Text":"Sink a ship","Best":"rank"}]}""", turkish))!["Rows"]![0]!;
        Assert.Equal(("Bir gemi batırın", "rank"), ((string?)row["Text"], (string?)row["Best"]));
    }

    // ---- old saves --------------------------------------------------------------------------------------------------------

    /// <summary>A save from before the system has no field of it: the counters start with what it proves.</summary>
    private static CharacterRecord FromBefore(CharacterRecord record)
    {
        JsonObject json = JsonNode.Parse(JsonSerializer.Serialize(record, EmulatorSettings.Json))!.AsObject();
        foreach (string field in new[] { "AchievementsVersion", "Deeds", "DeedSets", "Achieved", "OldDeedsExp", "OldDeedsSilver", "SailedFrom" })
        {
            string key = json.Select(pair => pair.Key).Single(name => name.Equals(field, StringComparison.OrdinalIgnoreCase));
            json.Remove(key);
        }
        CharacterRecord old = json.Deserialize<CharacterRecord>(EmulatorSettings.Json)!;
        Assert.Equal(0, old.AchievementsVersion);
        return old;
    }

    [ClientInstallFact]
    public void An_old_save_is_credited_once_for_what_it_proves()
    {
        CharacterRecord empty = FromBefore(new CharacterRecord { Name = "Empty", VocationExp = 0 });
        Assert.Equal(0, Book.CreditOld(empty, Context.Achievements, Rules).Steps);

        var record = new CharacterRecord { Name = "Veteran", ShipsSunk = 60, ArenaWins = 1, Money = 5_000, Bank = 6_000, VocationExp = Rules.Vocation.TotalAt(40), LastPort = 1011002, Scene = 1024004 };
        record.ExplorationCounts["0:wildlife"] = 2_500;
        record.ExplorationCounts["1:wildlife"] = 100;
        record.ExplorationCounts["1:SKILL_LUMBER"] = 60;
        record.PetRoster.Add(new ItemStack { Name = "whistle", Pet = new PetRecord { Kind = "wolf", Level = 21 } });
        CharacterRecord old = FromBefore(record);
        (int steps, long silver, long experience) = Book.CreditOld(old, Context.Achievements, Rules);
        output.WriteLine($"{steps} steps, {silver:N0} silver, {experience:N0} experience: {string.Join(", ", old.Achieved.Keys)}");
        Assert.Equal(2_600, old.Deeds["kill"]);
        Assert.Equal(60, old.Deeds["wood"]);
        foreach (string id in new[] { "sea.sunk.3", "land.kills.3", "land.arena.1", "gathering.wood.1", "journey.vocation.3", "trade.purse.1", "collections.pets.1", "collections.petlevel.1" })
            Assert.True(old.Achieved[id].Old, id);
        Assert.False(old.Achieved.ContainsKey("sea.sunk.4"));
        Assert.Equal(["1011001", "1024001", "1024004"], old.DeedSets[AchievementMeasures.Places]);
        Assert.Equal(steps, old.Achieved.Count);
        Assert.True(silver > 0 && experience > 0);
        Assert.Equal(0, Book.CreditOld(old, Context.Achievements, Rules).Steps);
        // what the credit does not know stays as it was
        Assert.Equal((60, 5_000, 6_000), (old.ShipsSunk, old.Money, old.Bank));
    }

    [ClientInstallFact]
    public async Task An_old_captain_gets_one_message_and_at_most_half_a_level()
    {
        const string name = "Itachold";
        using (GameClient c = await Join(name))
            Run(c, s =>
            {
                // a low vocation with great deeds: the ceiling holds
                s.SetVocationLevel(20);
                s.SetMoney(50_000);
                s.Character.ShipsSunk = 3_000;
                s.Character.AchievementsVersion = 0;
                s.Character.Achieved.Clear();
                s.Character.Deeds.Clear();
                s.Character.DeedSets.Clear();
            });
        await Task.Delay(500);
        long before = 0;
        int money = 0;
        lock (Context.World.Sync)
        {
            CharacterRecord record = Context.Accounts.FindCharacter(name)!;
            record.AchievementsVersion = 0; // the logout's tick may have looked at it
            record.Achieved.Clear();
            before = record.VocationExp;
            money = record.Money;
        }
        using GameClient again = await Join(name);
        var notices = Notices(again);
        await again.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.Empty(notices); // nobody to show it to yet
        again.Command("VoyageLog refresh");
        Assert.True(await again.PumpUntilAsync(() => notices.Count > 0, Wait));
        Assert.True(Assert.Single(notices).GetProperty("Old").GetBoolean());
        Run(again, s =>
        {
            Assert.Equal(before + Rules.Vocation.ToNext(20) / 2, s.Character.VocationExp);
            Assert.Equal(20, s.VocationLevel);
            Assert.True(s.Money > money);
            Assert.All(s.Character.Achieved.Values, done => Assert.True(done.Old));
            Assert.Equal(s.Money - money, s.Character.OldDeedsSilver);
            int now = s.Money;
            s.CheckAchievements();
            Assert.Equal(now, s.Money);
        });
    }

    // ---- counting ---------------------------------------------------------------------------------------------------------

    [ClientInstallFact]
    public async Task Places_and_voyages_are_counted()
    {
        using GameClient c = await Join("Itachplaces");
        Run(c, s =>
        {
            s.Character.DeedSets.Clear();
            s.Character.Deeds.Clear();
            s.Travel(1024002);
            s.Travel(1024003);
            s.Travel(1024002);
            Assert.Equal(0, s.Character.Deeds.GetValueOrDefault("voyage")); // out and back is no voyage
            s.Travel(1024003);
            s.Travel(1000001);
            s.Travel(1022003);
            s.Travel(1022002);
            s.Travel(1022001);
            s.Travel(1022004);
            Assert.Equal(1, s.Character.Deeds["voyage"]);
            Assert.Equal(["1022001", "1022004"], s.Character.DeedSets[AchievementMeasures.Places]);
        });
    }

    /// <summary>The deeds themselves, not the counters: a kill, a letter and a seat done the way a player does them.</summary>
    [ClientInstallFact]
    public async Task What_a_captain_really_does_is_counted()
    {
        using GameClient c = await Join("Itachdeeds");
        MonsterDefinition crab = Context.Data.Monsters.Values.First(m => m.Scene == 1024002 && m.Name == "Crab");
        Run(c, s =>
        {
            s.Travel(1024002);
            Assert.True(s.GiveItem(LetterPaper.Name, 1));
            s.SendLetter(ViewId.BagItems, s.Items.First(p => p.Value.Name == LetterPaper.Name).Key, s.Name, "Dear me");
            Assert.Equal(1, s.Character.Deeds["letter"]);
            var seat = SeatBoard.Of(Context).Seats(s.Scene)[0];
            s.TeleportTo(seat.X, seat.Z);
            Assert.Null(s.SitOnSeat(0));
            Assert.Equal(["1024002:0"], s.Character.DeedSets["seats"]);
        });
        long before = 0;
        Run(c, s =>
        {
            before = s.Character.Deeds.GetValueOrDefault("kill");
            MonsterState state = Context.World.Monster(crab, s.Copy);
            state.Hp = 1;
            s.TeleportTo(state.X, state.Z);
            s.StartAutoAttack(crab);
        });
        Assert.True(await c.PumpUntilAsync(() => Context.World.Monster(crab, 0).Dead, TimeSpan.FromSeconds(30)), "the crab lives");
        Run(c, s => Assert.Equal(before + 1, s.Character.Deeds["kill"]));
    }

    /// <summary>What the captain's own animals show is counted; the donkey lent for an expedition is not his.</summary>
    [ClientInstallFact]
    public void Pack_animals_are_counted_for_their_owner()
    {
        PackAnimalCatalog stable = PackAnimalCatalog.For(Context.Settings);
        var wood = new ItemStack { Name = "IDName00003836", Amount = 20 };
        var lent = new CharacterRecord { Name = "Borrower", PackTrain = new PackTrain { Lent = true, Name = "Borrower", Goods = { [1] = wood } } };
        AchievementMeasures.MeetPack(lent, stable);
        Assert.Empty(lent.Deeds);
        Assert.Empty(lent.DeedSets);

        PackPiece saddle = stable.Packs.First(piece => piece.Grade == PackPiece.FoundGrade), sewn = stable.Packs.First(piece => piece.Grade != PackPiece.FoundGrade);
        var record = new CharacterRecord { Name = "Owner", PackTrain = new PackTrain { Owned = ["donkey", "mule"], Active = "mule", Name = "owner", Goods = { [1] = wood }, Worn = { [saddle.Place] = new ItemStack { Name = saddle.Key, Amount = 1 } } } };
        CharacterRecord old = FromBefore(record);
        Book.CreditOld(old, Context.Achievements, Rules);
        Assert.Equal(["donkey", "mule"], old.DeedSets["packanimals"]);
        Assert.Equal([saddle.Key], old.DeedSets["packdrover"]);
        Assert.Equal((long)Math.Floor(PackAnimalCatalog.Load(record.PackTrain)), old.Deeds.GetValueOrDefault("packload"));
        Assert.True(old.Deeds["packload"] > 0);
        Assert.True(old.Achieved["pack.animals.1"].Old && old.Achieved["odd.namesake.1"].Old);
        // the best stays when the goods come off
        old.PackTrain!.Goods.Clear();
        long best = old.Deeds["packload"];
        AchievementMeasures.MeetPack(old, stable);
        Assert.Equal(best, old.Deeds["packload"]);

        AchievementMeasures.Sewn(old, stable, sewn.Key);
        AchievementMeasures.Sewn(old, stable, wood.Name);
        Assert.Equal(1, old.Deeds["packsewn"]);
    }
}
