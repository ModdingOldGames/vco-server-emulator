using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Taking points back at the Skill Tutor (docs/design/skill-reset.md): special skills, profession points, promoted skills.
/// It is free, gives back what was paid and never more, and leaves nothing behind of what was erased.
/// </summary>
[Collection("server")]
public sealed class SkillResetTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public SkillResetTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private sealed record Pupil(GameClient Client, List<string> Scripts) : IDisposable
    {
        public ClientSession Session { get; set; } = null!;
        public void Dispose() => Client.Dispose();
    }

    private async Task<Pupil> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var pupil = new Pupil(client, []);
        client.ScriptReceived += m => { lock (pupil.Scripts) pupil.Scripts.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        On(() =>
        {
            pupil.Session = World.Sessions.Last(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            Stand(pupil.Session);
            pupil.Session.SetMoney(100_000_000);
        });
        return pupil;
    }

    private void On(Action action)
    {
        lock (World.Sync) action();
    }

    /// <summary>Beside the Athens City skill tutor, who teaches every level while nobody is talked to.</summary>
    private static void Stand(ClientSession s, float away = 2f)
    {
        NpcDefinition tutor = s.Context.Data.Npcs[100];
        if (s.Scene != tutor.Scene) s.EnterScene(tutor.Scene, new System.Numerics.Vector3(tutor.X + away, tutor.Y, tutor.Z));
        s.TeleportTo(tutor.X + away, tutor.Z);
    }

    private static UniqueSkillEntry? Entry(ClientSession s, string key) => s.Character.UniqueSkills.FirstOrDefault(e => e.Key == key);

    private static void Learn(ClientSession s, string key, int level)
    {
        while (s.UniqueSkillLevel(key) < level)
        {
            int before = s.UniqueSkillLevel(key);
            s.TutorCommand(3, key);
            Assert.Equal(before + 1, s.UniqueSkillLevel(key));
        }
    }

    /// <summary>All the silver a character could ever turn his lessons and promotions into, whatever the price list does:
    /// the purse and what he paid (without a record: the old price, 300 x N).</summary>
    private static long Worth(ClientSession s) => s.Money + s.Character.PromotionFees
        + s.Character.UniqueSkills.Where(e => ClientSession.StuntSkill(e.Key).Length > 0)
            .Sum(e => e.Paid ?? s.Context.Data.Rules.Skills.OldStuntPrice * (long)e.Level * (e.Level + 1) / 2);

    [ClientInstallFact]
    public async Task Erasing_is_free_gives_the_tuition_back_and_leaves_nothing_behind()
    {
        using Pupil p = await JoinAsync("reseterase");
        On(() =>
        {
            ClientSession s = p.Session;
            s.GrantSkill("SKILL_SWORD", 31);
            s.GrantSkill("SKILL_HAND", 31);
            int points = s.SkillPoints("SKILL_SWORD"), money = s.Money;
            float load = Convert.ToSingle(s.Properties["LoadMax"]);
            Learn(s, "US_SWORD1", 3);
            Learn(s, "US_SWORD3", 2);
            Learn(s, "US_HAND1", 2);
            Assert.Equal(money - 23_100 - 2 * 2_900, s.Money);
            Assert.True(Convert.ToSingle(s.Properties["LoadMax"]) > load);
            Assert.Contains(s.Character.Shortcuts.Values, c => c.Name == "US_SWORD3");
            s.Character.SeaShortcuts![40] = new ShortcutEntry { Kind = ClientSession.SkillShortcutKind, Name = "US_SWORD3" };
            s.Character.AutoSkills[1] = "US_SWORD3";
            s.SetSp(s.MaxSp);
            s.StartCombatState("IsUSSword3", 60);

            // one special skill
            s.TutorCommand(6, "US_SWORD3");
            Assert.Equal(money - 23_100 - 2_900, s.Money);
            Assert.Equal(0, s.UniqueSkillLevel("US_SWORD3"));
            Assert.Equal(points - 3, s.SkillPoints("SKILL_SWORD"));
            Assert.DoesNotContain(s.Character.Shortcuts.Values.Concat(s.Character.SeaShortcuts.Values), c => c.Name == "US_SWORD3");
            Assert.Empty(s.Character.AutoSkills);
            Assert.Equal(0, s.Properties.Int("IsUSSword3"));
            // learned again it is on the bar again
            Learn(s, "US_SWORD3", 1);
            Assert.Contains(s.Character.Shortcuts.Values, c => c.Name == "US_SWORD3");

            // all of one skill, then all there are
            s.TutorCommand(6, "SKILL_SWORD");
            Assert.Equal(points, s.SkillPoints("SKILL_SWORD"));
            Assert.Equal(2, s.UniqueSkillLevel("US_HAND1"));
            s.TutorCommand(6, ClientSession.ResetAll);
            Assert.Equal(0, s.UniqueSkillLevel("US_HAND1"));
            Assert.Equal(money, s.Money);
            Assert.Equal(load, Convert.ToSingle(s.Properties["LoadMax"]));
            s.TutorCommand(6, ClientSession.ResetAll);
            Assert.Equal(money, s.Money);
        });
    }

    [ClientInstallFact]
    public async Task The_study_that_came_with_a_gathering_skill_stays_and_free_levels_pay_nothing()
    {
        using Pupil p = await JoinAsync("resetstudy");
        On(() =>
        {
            ClientSession s = p.Session;
            s.GrantSkill("SKILL_MINING", 31);
            int money = s.Money, points = s.SkillPoints("SKILL_MINING");
            s.TutorCommand(6, "US_MINING2");
            Assert.Equal(1, s.UniqueSkillLevel("US_MINING2"));
            Assert.Equal(money, s.Money);
            Learn(s, "US_MINING2", 3);
            Learn(s, "US_MINING1", 1);
            s.TutorCommand(6, "SKILL_MINING");
            Assert.Equal(1, s.UniqueSkillLevel("US_MINING2"));
            Assert.Equal(0, s.UniqueSkillLevel("US_MINING1"));
            Assert.Equal((money, points), (s.Money, s.SkillPoints("SKILL_MINING")));

            // levels a GM gave: the paid part comes back, the rest is free and pays nothing, in silver or in credit
            s.GrantSkill("SKILL_AXE", 60);
            Learn(s, "US_AXE1", 2);
            s.GmStunt("US_AXE1", 10);
            s.GmStunt("US_AXE2", 10);
            s.TutorCommand(6, ClientSession.ResetAll);
            Assert.Equal(money, s.Money);
            Assert.Equal(0, s.Character.TuitionCredit);
        });
    }

    [ClientInstallFact]
    public async Task Levels_bought_under_older_prices_return_their_old_price_and_can_be_learned_again_for_nothing()
    {
        using Pupil p = await JoinAsync("resetold");
        On(() =>
        {
            ClientSession s = p.Session;
            s.GrantSkill("SKILL_SWORD", 60);
            // as an older save holds it: no record of the price
            s.Character.UniqueSkills.Add(JsonSerializer.Deserialize<UniqueSkillEntry>("""{"Key":"US_SWORD1","Level":10}""")!);
            Assert.Null(Entry(s, "US_SWORD1")!.Paid);
            const int paid = 200 + 300 * (2 + 3 + 4 + 5 + 6 + 7 + 8 + 9 + 10);
            s.SetMoney(0);
            s.TutorCommand(6, "US_SWORD1");
            Assert.Equal(paid, s.Money);
            long list = Enumerable.Range(1, 10).Sum(level => (long)s.Context.Data.Rules.Skills.StuntPrice(level));
            Assert.Equal(list - paid, s.Character.TuitionCredit);
            // the same ten levels, or others, cost what they had cost, and again and again
            for (int round = 0; round < 3; round++)
            {
                Learn(s, round == 1 ? "US_SWORD3" : "US_SWORD1", 10);
                Assert.Equal((0, 0L), (s.Money, s.Character.TuitionCredit));
                s.TutorCommand(6, ClientSession.ResetAll);
                Assert.Equal((paid, list - paid), (s.Money, s.Character.TuitionCredit));
            }
        });
    }

    [ClientInstallFact]
    public async Task Profession_points_come_back_by_pool_for_free_and_the_profession_stays()
    {
        using Pupil p = await JoinAsync("resetwork");
        On(() =>
        {
            ClientSession s = p.Session;
            s.SelectWork(5);
            Research070Helpers.SetVocation(s.Context, s, 120);
            int land = s.WorkPoints("Land"), sea = s.WorkPoints("Sea"), make = s.WorkPoints("Make"), money = s.Money, sp = s.MaxSp;
            Assert.True(land > 5 && sea > 5 && make > 0, $"{land} {sea} {make}");
            Assert.StartsWith("You learn", s.RaiseWorkStunts([("WORK_USKILL_RQ", 5), ("WORK_USKILL_HL", 1), ("WORK_USKILL_YLS", 5), ("WORK_MAKE_METAL", 1)]));
            Assert.Equal((land - 6, sea - 5, make - 1), (s.WorkPoints("Land"), s.WorkPoints("Sea"), s.WorkPoints("Make")));
            s.SetSp(s.MaxSp);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "WORK_USKILL_HL"));
            Assert.True(s.HasBuff("BF2038"));

            s.TutorCommand(7, "Land");
            Assert.Equal((land, sea - 5, make - 1), (s.WorkPoints("Land"), s.WorkPoints("Sea"), s.WorkPoints("Make")));
            Assert.False(s.HasBuff("BF2038"));
            Assert.Equal(sp, s.MaxSp);
            Assert.Equal(land, s.Properties.Int("LandPoints"));
            Assert.StartsWith("You learn", s.RaiseWorkStunts([("WORK_USKILL_RQ", 5)]));
            s.TutorCommand(7, ClientSession.ResetAll);
            Assert.Equal((land, sea, make), (s.WorkPoints("Land"), s.WorkPoints("Sea"), s.WorkPoints("Make")));
            Assert.Equal((5, money, 0L), (s.Character.WorkRoute, s.Money, s.Character.TuitionCredit));
        });
    }

    [Fact]
    public void No_profession_special_skill_asks_for_one_of_another_pool()
    {
        // taking one pool back can never leave a skill of another without its foundation
        Assert.NotEmpty(WorkStuntCatalog.Nodes);
        foreach (WorkStuntNode node in WorkStuntCatalog.Nodes.Values)
            foreach ((string need, int _) in node.Requires)
                Assert.True(WorkStuntCatalog.Find(need)!.Pool == WorkStuntCatalog.Find(node.Key)!.Pool, $"{node.Key} needs {need}");
    }

    [ClientInstallFact]
    public async Task Demoting_frees_a_place_and_returns_its_fee()
    {
        using Pupil p = await JoinAsync("resetdemote");
        On(() =>
        {
            ClientSession s = p.Session;
            s.GrantSkill("SKILL_NAVIGATE", 31);
            s.Character.AdvancedSkills.Add("SKILL_NAVIGATE");
            string[] skills = ["SKILL_SWORD", "SKILL_AXE", "SKILL_SHOT", "SKILL_FALCHION", "SKILL_HAND", "SKILL_SEABATTLE"];
            foreach (string skill in skills) s.GrantSkill(skill, 31);
            int money = s.Money, fee = s.Context.Data.Rules.Skills.PaidPromotionFee;
            foreach (string skill in skills) s.TutorCommand(2, skill);
            Assert.Equal(7, s.Character.AdvancedSkills.Count);
            Assert.Equal(money - fee, s.Money);
            s.GrantSkill("SKILL_SWORD", 57);
            s.Character.SkillExperience["SKILL_SWORD"] = 1234;
            Learn(s, "US_SWORD1", 2);

            // Voyage stays: it would be promoted again at the next login
            s.TutorCommand(5, "SKILL_NAVIGATE");
            Assert.Contains("SKILL_NAVIGATE", s.Character.AdvancedSkills);

            s.TutorCommand(5, "SKILL_SWORD");
            Assert.Equal((31, 0, 0), (s.SkillLevel("SKILL_SWORD"), s.UniqueSkillLevel("US_SWORD1"), s.Character.SkillExperience.GetValueOrDefault("SKILL_SWORD")));
            Assert.Equal(money, s.Money);
            s.TutorCommand(5, "SKILL_AXE"); // a place that was free
            Assert.Equal(money, s.Money);
            s.TutorCommand(2, "SKILL_AXE");
            s.TutorCommand(2, "SKILL_SWORD");
            Assert.Equal(money - fee, s.Money);

            // a promotion whose fee is not on record gives no silver: the next one is free instead
            s.Character.PromotionFees = 0;
            s.TutorCommand(5, "SKILL_SHOT");
            Assert.Equal((money - fee, 1), (s.Money, s.Character.PromotionCredit));
            s.TutorCommand(2, "SKILL_SHOT");
            Assert.Equal((money - fee, 0, 0L), (s.Money, s.Character.PromotionCredit, s.Character.PromotionFees));
        });
    }

    [ClientInstallFact]
    public async Task No_order_of_learning_erasing_demoting_and_promoting_makes_silver()
    {
        using Pupil p = await JoinAsync("resetloop");
        On(() =>
        {
            ClientSession s = p.Session;
            s.GrantSkill("SKILL_NAVIGATE", 60);
            s.Character.AdvancedSkills.Add("SKILL_NAVIGATE");
            string[] skills = ["SKILL_SWORD", "SKILL_AXE", "SKILL_SHOT", "SKILL_FALCHION", "SKILL_HAND", "SKILL_SEABATTLE", "SKILL_MINING", "SKILL_LUMBER"];
            foreach (string skill in skills) s.GrantSkill(skill, 60);
            foreach (string skill in skills.Take(5)) s.Character.AdvancedSkills.Add(skill);
            string[] stunts = ClientSession.UniqueSkills.Where(d => skills.Contains(d.Skill)).Select(d => d.Key).ToArray();
            // some levels from before prices were recorded, some from a GM
            foreach (string key in stunts.Where((_, i) => i % 3 == 0)) if (s.UniqueSkillLevel(key) == 0) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = 4 });
            foreach (string key in stunts.Where((_, i) => i % 5 == 1)) s.GmStunt(key, 3);
            var random = new Random(2026);
            List<int> prices = s.Context.Data.Rules.Skills.StuntPrices;
            long most = Worth(s);
            int resets = 0;
            try
            {
                for (int step = 0; step < 6000; step++)
                {
                    string skill = skills[random.Next(skills.Length)], stunt = stunts[random.Next(stunts.Length)];
                    if (s.SkillLevel(skill) < 60) s.GrantSkill(skill, 60);
                    int count = s.Character.UniqueSkills.Sum(e => e.Level) + s.Character.AdvancedSkills.Count;
                    switch (random.Next(12))
                    {
                        case < 6: s.TutorCommand(3, stunt); break;
                        case 6: s.TutorCommand(6, stunt); break;
                        case 7: s.TutorCommand(6, skill); break;
                        case 8: s.TutorCommand(5, skill); break;
                        case 9 or 10: s.TutorCommand(2, skill); break;
                        default:
                            if (step % 40 == 0) s.TutorCommand(6, ClientSession.ResetAll);
                            else if (step % 7 == 0) s.Context.Data.Rules.Skills.StuntPrices = [random.Next(100, 900), random.Next(300, 5000), random.Next(900, 30000)]; // the list may change
                            break;
                    }
                    if (s.Character.UniqueSkills.Sum(e => e.Level) + s.Character.AdvancedSkills.Count < count) resets++;
                    long worth = Worth(s);
                    Assert.True(worth <= most, $"step {step}: {most} -> {worth}");
                    // whatever was given up along the way stays given up
                    most = worth;
                    Assert.True(s.Character.TuitionCredit >= 0 && s.Character.PromotionFees >= 0 && s.Character.PromotionCredit >= 0);
                }
            }
            finally { s.Context.Data.Rules.Skills.StuntPrices = prices; }
            Assert.True(resets > 300, "resets: " + resets);
        });
    }

    [ClientInstallFact]
    public async Task Not_in_a_fight_not_at_a_distance_and_not_with_gear_that_needs_the_skill()
    {
        using Pupil p = await JoinAsync("resetrefuse");
        On(() =>
        {
            ClientSession s = p.Session;
            s.GrantSkill("SKILL_SWORD", 60);
            s.Character.AdvancedSkills.Add("SKILL_SWORD");
            Learn(s, "US_SWORD1", 1);
            s.SelectWork(1);
            Research070Helpers.SetVocation(s.Context, s, 60);
            Assert.StartsWith("You learn", s.RaiseWorkStunts([("WORK_MAKE_METAL", 1)]));
            string Now() => JsonSerializer.Serialize((s.Character.UniqueSkills, s.Character.AdvancedSkills, s.Money), new JsonSerializerOptions { IncludeFields = true });
            void All()
            {
                s.TutorCommand(5, "SKILL_SWORD");
                s.TutorCommand(6, ClientSession.ResetAll);
                s.TutorCommand(7, ClientSession.ResetAll);
            }
            string before = Now();
            Stand(s, ClientSession.TutorReach + 15);
            All();
            Assert.Equal(before, Now());
            Stand(s);
            s.MarkInCombat();
            All();
            Assert.Equal(before, Now());
            typeof(ClientSession).GetField("_combatUntil", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(s, 0L);

            // a sword for level 60 in the hand
            string blade = ItemCatalog.Names.Where(name => ItemCatalog.Find(name) is { } item && item.TryGetValue("NeedSkill", out object? need) && need as string == "SKILL_SWORD")
                .First(name => ItemCatalog.Number(name, "NeedSkillLevel") is > 31 and <= 60);
            Dictionary<int, ItemStack> worn = s.Character.Bags![ViewId.Equipped];
            worn[60] = new ItemStack { Name = blade, Amount = 1 };
            s.TutorCommand(5, "SKILL_SWORD");
            Assert.Equal(before, Now());
            worn.Remove(60);
            All();
            Assert.Equal((31, 0, 0), (s.SkillLevel("SKILL_SWORD"), s.UniqueSkillLevel("US_SWORD1"), s.WorkPointsSpent("Make")));
        });
    }

    [ClientInstallFact]
    public async Task The_tutor_says_what_a_reset_takes_and_the_result_survives_a_relog()
    {
        using (Pupil p = await JoinAsync("resetrelog"))
        {
            On(() =>
            {
                p.Session.GrantSkill("SKILL_SWORD", 60);
                p.Session.Character.AdvancedSkills.Add("SKILL_SWORD");
                Learn(p.Session, "US_SWORD1", 2);
                p.Session.OpenSkillTutor();
            });
            ScriptCommand? list = null;
            Assert.True(await p.Client.PumpUntilAsync(() =>
            {
                lock (p.Scripts) list = p.Scripts.Select(ScriptCommand.Parse).LastOrDefault(c => c.Verb == "laReset");
                return list != null && list.Words.Contains("US_SWORD1") && list.Words[Array.IndexOf(list.Words, "US_SWORD1") + 2] == "2";
            }, Wait), "no laReset");
            int at = Array.IndexOf(list!.Words, "US_SWORD1");
            Assert.Equal(["S", "US_SWORD1", "SKILL_SWORD", "2", "0", "2900", "0"], list.Words[(at - 1)..(at + 6)]);
            at = Array.IndexOf(list.Words, "D");
            Assert.Equal(["D", "SKILL_SWORD", "", "60", "31", "0", "0"], list.Words[at..(at + 7)]);
            p.Client.Command("Skill 5 SKILL_SWORD");
            Assert.True(await p.Client.PumpUntilAsync(() => { lock (World.Sync) return p.Session.SkillLevel("SKILL_SWORD") == 31; }, Wait), "not demoted");
        }
        await Task.Delay(500);
        using var again = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "resetrelog", Password = "secret" });
        await again.JoinAsync("resetrelog");
        Assert.True(await again.PumpUntilAsync(() => again.World.Self.MoveCount > 0, Wait), "not back");
        On(() =>
        {
            ClientSession s = World.Sessions.Last(x => x.InWorld && x.Name.Equals("resetrelog", StringComparison.OrdinalIgnoreCase));
            Assert.Equal((31, 0, 100_000_000), (s.SkillLevel("SKILL_SWORD"), s.UniqueSkillLevel("US_SWORD1"), s.Money));
            Assert.DoesNotContain("SKILL_SWORD", s.Character.AdvancedSkills);
        });
    }
}
