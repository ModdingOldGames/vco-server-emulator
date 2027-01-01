using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

public sealed partial class PartySummonTests
{
    /// <summary>The Medic never drank a recovery potion: in five fights of up to 19 minutes against the Guardian Beast he ran dry with twenty in his
    /// bag (coordinator 2026-12-31). He drinks in a fight when his SP no longer pays for his healing, and only then; the captain's are not touched.</summary>
    [ClientInstallFact]
    public async Task A_medic_drinks_when_his_sp_no_longer_pays_for_the_healing()
    {
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 1; p.MaxFullBots = 1; p.InitialAgeDaysMax = 0; p.FollowSummonSeconds = 4; });
        await using var lifetime = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        AllOffline(server);
        PopulationBot bot = population.Bots.First();
        bot.Persona = "grinder";
        Pin(server, bot, 1024001, 8, 16);
        using GameClient player = await JoinAsync(server, "medicpotion", "Medicpotion");
        ClientSession leader = Locked(server, () => server.Context.World.FindPlayer("Medicpotion")!);
        player.InviteToTeam(bot.Name);
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Team?.Members.Any(m => m.Name == bot.Name) == true), TimeSpan.FromSeconds(60), player));
        ClientSession medic = Locked(server, () => leader.Team!.Members.Single(m => m.Name == bot.Name));
        const string cabinet = "DJ007092";
        void Give(ClientSession s, string item, int amount)
            => typeof(ClientSession).GetMethod("ReceiveIntoBag", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)!.Invoke(s, [item, server.Context.Data.PhotoOf(item), amount, "(test)", null]);
        int Left(ClientSession s) => Locked(server, () => s.Owned(QuestAudit.GoodRecovery));
        // a fight goes on, or not, for some seconds
        async Task Pass(int seconds, bool fight)
        {
            for (int i = 0; i < seconds * 2; i++)
            {
                if (fight) Locked(server, () => { medic.MarkInCombat(); return 0; });
                await WaitAsync(() => false, TimeSpan.FromMilliseconds(500), player);
            }
        }
        Locked(server, () =>
        {
            medic.Character.WorkRoute = 0;
            medic.Character.UniqueSkills.Clear();
            InstanceBalanceTests.EquipFighter(medic, 5, "SKILL_SWORD", 80, 70);
            InstanceBalanceTests.EquipFighter(leader, 1, "SKILL_SWORD", 80, 70);
            TeamDirectory.SetRole(leader, medic.Name, "Medic");
            Give(medic, QuestAudit.GoodRecovery, 3);
            Give(medic, cabinet, 10);
            Give(leader, QuestAudit.GoodRecovery, 3);
            return 0;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => medic.Character.UniqueSkills.Any(u => u.Key == "WORK_USKILL_KSZL")), TimeSpan.FromSeconds(20), player), "he learned no healing");
        Locked(server, () => { foreach (ClientSession s in new[] { leader, medic }) { s.SetHp(s.MaxHp); s.SetSp(s.MaxSp); } return 0; });

        await Pass(4, fight: true);
        Assert.Equal(3, Left(medic)); // full: nothing to drink for

        Assert.True(await WaitAsync(() => Locked(server, () => !medic.InCombat), TimeSpan.FromSeconds(30), player));
        Locked(server, () => { medic.SetSp(0); return 0; });
        await Pass(3, fight: false);
        Assert.Equal(3, Left(medic)); // no fight: resting does it

        Locked(server, () => { medic.SetSp(0); return 0; });
        await Pass(4, fight: true);
        Assert.Equal(2, Left(medic)); // one, and no second while it works
        Assert.True(Locked(server, () => medic.Sp) > 0, "the potion gave him nothing");
        Assert.Equal(3, Left(leader));

        // without a potion he goes on as before: he heals as long as his SP lasts
        int cabinets = Locked(server, () =>
        {
            foreach (int slot in medic.Items.Where(i => i.Value.Name == QuestAudit.GoodRecovery).Select(i => i.Key).ToList()) medic.Items.Remove(slot);
            medic.SetSp(medic.MaxSp);
            leader.SetHp(leader.MaxHp / 3);
            return medic.Owned(cabinet);
        });
        await Pass(5, fight: true);
        Assert.Equal(0, Left(medic));
        Assert.True(Locked(server, () => medic.Owned(cabinet)) < cabinets, "he did not heal");
    }

    /// <summary>
    /// Round 8, 2026-12-31: a Medic with a gun healed twice at the start of a fight and then spent all his SP on special shots. Through a long fight
    /// he casts his healing again and again (with small recovery potions, as the bots of the world carry); in another part, or without a cabinet,
    /// he keeps nothing back.
    /// </summary>
    [ClientInstallFact]
    public async Task A_medic_with_a_gun_heals_again_and_again_through_a_long_fight()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        const string cabinet = "DJ007092", potion = "IDName00003649";
        const int seconds = 150, scene = 1040999;
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 1; p.MaxFullBots = 1; p.InitialAgeDaysMax = 0; p.FollowSummonSeconds = 4; });
        await using var lifetime = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        AllOffline(server);
        PopulationBot bot = population.Bots.First();
        bot.Persona = "grinder";
        Pin(server, bot, 1024001, 8, 16);
        using GameClient player = await JoinAsync(server, "medicgun", "Medicgun");
        World world = server.Context.World;
        ClientSession leader = Locked(server, () => world.FindPlayer("Medicgun")!);
        player.InviteToTeam(bot.Name);
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Team?.Members.Any(m => m.Name == bot.Name) == true), TimeSpan.FromSeconds(60), player));
        ClientSession medic = Locked(server, () => leader.Team!.Members.Single(m => m.Name == bot.Name));
        void Give(ClientSession s, string item, int amount) => typeof(ClientSession).GetMethod("ReceiveIntoBag", hidden)!.Invoke(s, [item, server.Context.Data.PhotoOf(item), amount, "(test)", null]);
        int Kept() => (int)(typeof(ClientSession).GetField("_healReserve", hidden)?.GetValue(medic) ?? -1);
        DateTime ReadyAt(string skill) => ((Dictionary<string, DateTime>)typeof(ClientSession).GetField("_skillReady", hidden)!.GetValue(medic)!).GetValueOrDefault(skill);
        Locked(server, () =>
        {
            medic.Character.WorkRoute = 0;
            medic.Character.UniqueSkills.Clear();
            InstanceBalanceTests.EquipFighter(medic, 5, "SKILL_SHOT", 70, 60);
            InstanceBalanceTests.EquipFighter(leader, 1, "SKILL_SWORD", 70, 60);
            medic.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_SHOT3", Level = 1 });
            TeamDirectory.SetRole(leader, medic.Name, "Medic");
            Give(medic, potion, 20);
            Give(medic, cabinet, 60);
            return 0;
        });
        Assert.True(await WaitAsync(() => Locked(server, () => medic.Character.UniqueSkills.Any(u => u.Key == "WORK_USKILL_JIJIU")), TimeSpan.FromSeconds(20), player), "he learned no healing");
        MonsterDefinition foe = server.Context.Data.Monsters.InScene(scene).Where(m => m.Name == "King Kong").OrderBy(m => m.Id).First();
        Locked(server, () => { leader.Travel(scene); return 0; });
        Assert.True(await WaitAsync(() => Locked(server, () => leader.InWorld && leader.Scene == scene && medic.Scene == scene), TimeSpan.FromSeconds(60), player), "the Medic did not follow");
        Locked(server, () =>
        {
            foreach (ClientSession s in new[] { leader, medic }) { s.SetHp(s.MaxHp); s.SetSp(s.MaxSp); s.TeleportTo(foe.X + 1.5f, foe.Z); }
            leader.StartAutoAttack(foe);
            return 0;
        });
        string[] healings = ["WORK_USKILL_JIJIU", "WORK_USKILL_KSZL", "WORK_USKILL_QTZL"];
        Dictionary<string, DateTime> last = healings.Append("US_SHOT3").ToDictionary(k => k, _ => default(DateTime));
        List<int> healed = [], shot = [];
        long begun = GameClock.TickCount64;
        while (GameClock.TickCount64 - begun < 1000L * seconds)
        {
            await WaitAsync(() => false, TimeSpan.FromMilliseconds(300), player);
            Locked(server, () =>
            {
                int at = (int)((GameClock.TickCount64 - begun) / 1000);
                foreach (string key in last.Keys.ToList())
                    if (ReadyAt(key) is var ready && ready != last[key]) { last[key] = ready; (key == "US_SHOT3" ? shot : healed).Add(at); }
                // nobody falls and nobody wins: the captain is always hurt, the Medic never
                leader.SetHp(leader.MaxHp * 6 / 10);
                medic.SetHp(medic.MaxHp);
                world.Monster(foe, leader.Copy).Hp = foe.Hp;
                if (leader.AutoAttackTarget == 0) leader.StartAutoAttack(foe);
                return 0;
            });
        }
        Say($"healed at {string.Join(" ", healed)} s; special shots at {string.Join(" ", shot)} s; SP {medic.Sp}/{medic.MaxSp}, kept {Kept()}, {medic.Owned(cabinet)} cabinets and {medic.Owned(potion)} potions left");
        Assert.True(healed.Count >= 4, $"he healed {healed.Count} times in {seconds} s");
        for (int third = 0; third < 3; third++) Assert.Contains(healed, at => at >= third * seconds / 3 && at < (third + 1) * seconds / 3);
        Assert.Equal(100, Locked(server, Kept)); // First Aid

        // another part, or nothing to heal with: he keeps nothing back
        Locked(server, () => { TeamDirectory.SetRole(leader, medic.Name, "Guard"); return 0; });
        Assert.True(await WaitAsync(() => Locked(server, () => Kept() == 0), TimeSpan.FromSeconds(5), player), "a Guard keeps SP back");
        Locked(server, () => { TeamDirectory.SetRole(leader, medic.Name, "Medic"); return 0; });
        Assert.True(await WaitAsync(() => Locked(server, () => Kept() == 100), TimeSpan.FromSeconds(5), player), "a Medic again, he keeps nothing");
        Locked(server, () => { foreach (int slot in medic.Items.Where(i => i.Value.Name.StartsWith("DJ00709", StringComparison.Ordinal)).Select(i => i.Key).ToList()) medic.Items.Remove(slot); return 0; });
        Assert.True(await WaitAsync(() => Locked(server, () => Kept() == 0), TimeSpan.FromSeconds(5), player), "without a cabinet he keeps SP back");
    }

    /// <summary>
    /// A Medic started a hard fight with three to ten small Medicine Cabinets, two or three minutes' worth (coordinator 2026-12-31). Near a merchant he
    /// fills up to fifty of the best kind he may use, from fewer than twenty-five, for at most half his silver, else a cheaper kind; never so
    /// many that he cannot run, and he throws nothing away. Far from one he says how many he has, and with few left he says so once.
    /// </summary>
    [ClientInstallFact]
    public async Task A_medic_fills_up_his_cabinets_in_town()
    {
        const string small = "DJ007091", middle = "DJ007092", big = "DJ007093", ballast = QuestAudit.GoodRecovery;
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 1; p.MaxFullBots = 1; p.InitialAgeDaysMax = 0; p.FollowSummonSeconds = 4; });
        await using var lifetime = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        AllOffline(server);
        PopulationBot bot = population.Bots.First();
        bot.Persona = "grinder";
        Pin(server, bot, 1024001, 8, 16);
        using GameClient player = await JoinAsync(server, "medicshop", "Medicshop");
        var told = new List<string>();
        player.SystemMessageReceived += message => { lock (told) told.Add(player.Notice(message.Text)); };
        int Heard(string words) { lock (told) return told.Count(t => t.Contains(bot.Name, StringComparison.Ordinal) && t.Contains(words, StringComparison.Ordinal)); }
        ClientSession leader = Locked(server, () => server.Context.World.FindPlayer("Medicshop")!);
        player.InviteToTeam(bot.Name);
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Team?.Members.Any(m => m.Name == bot.Name) == true), TimeSpan.FromSeconds(60), player));
        ClientSession medic = Locked(server, () => leader.Team!.Members.Single(m => m.Name == bot.Name));
        // a new captain does not begin in Athens: he goes there, and his companion comes along
        Locked(server, () => { leader.Travel(1024001); return 0; });
        Assert.True(await WaitAsync(() => Locked(server, () => new[] { leader, medic }.All(s => s.InWorld && s.Scene == 1024001 && s.Mover != null)), TimeSpan.FromSeconds(40), player), "they are not both in Athens");
        GameData data = server.Context.Data;
        List<NpcDefinition> people = data.Npcs.Values.Where(n => n.Scene == 1024001 && n.Event.Length == 0 && n.Hidden.Length == 0).ToList();
        List<NpcDefinition> merchants = people.Where(n => n.Shop?.Values.Any(s => s.Contains(small)) == true).ToList();
        NpcDefinition merchant = merchants[0];
        float Away(NpcDefinition n) => merchants.Min(m => QuestAudit.Far(n.X, n.Z, m.X, m.Z));
        NpcDefinition far = people.MaxBy(Away)!;
        Assert.True(Away(far) > ClientSession.CabinetMerchantReach + 20, "nobody stands far enough from the merchant");
        void Give(string item, int amount)
        {
            if (amount > 0) typeof(ClientSession).GetMethod("ReceiveIntoBag", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)!.Invoke(medic, [item, data.PhotoOf(item), amount, "(test)", null]);
        }
        float Load(string name) => Convert.ToSingle(medic.Properties[name]);
        int fits = 0; // small and middle ones weigh the same: how many he could take along and still run, before he bought
        // the part anew each time; what he carries then, and what it cost him
        async Task<(int Small, int Middle, int Big, long Spent)> Visit(NpcDefinition place, int level, int money, int have = 0, string role = "Medic", int room = -1, bool bare = false)
        {
            Locked(server, () => { TeamDirectory.SetRole(leader, medic.Name, "Guard"); return 0; });
            await WaitAsync(() => false, TimeSpan.FromSeconds(2), player);
            Locked(server, () =>
            {
                medic.Character.WorkRoute = 0;
                medic.Character.UniqueSkills.Clear();
                InstanceBalanceTests.EquipFighter(medic, 5, "SKILL_SWORD", level, Math.Min(level, 70));
                if (bare) { medic.Character.Bags![ViewId.Equipped] = []; medic.RefreshStats(); }
                medic.Items.Clear(); // what a bot has in its bag weighs too
                Give(small, have);
                medic.RefreshLoad();
                if (room >= 0)
                {
                    float unit = ItemCatalog.CarriedWeight(ballast);
                    Assert.True(unit > 0);
                    Give(ballast, (int)((Load("LoadMax") * data.Rules.Character.RunLoadPercent / 100f - Load("Load") - room * ItemCatalog.CarriedWeight(small)) / unit));
                    medic.RefreshLoad();
                }
                fits = (int)MathF.Floor((Load("LoadMax") * data.Rules.Character.RunLoadPercent / 100f - Load("Load")) / ItemCatalog.CarriedWeight(middle));
                medic.Character.Money = money;
                medic.Character.AchievementsVersion = 0; // the sudden levels would pay him their achievements, 209,000 silver
                // both sound, or he heals with what he has just bought
                foreach (ClientSession s in new[] { leader, medic }) { s.SetHp(s.MaxHp); s.TeleportTo(place.X + 1f, place.Z + 1f); }
                lock (told) told.Clear();
                TeamDirectory.SetRole(leader, medic.Name, role);
                return 0;
            });
            await WaitAsync(() => false, TimeSpan.FromSeconds(8), player);
            Assert.Equal((1024001, 1024001), Locked(server, () => (leader.Scene, medic.Scene)));
            var now = Locked(server, () => (medic.Owned(small), medic.Owned(middle), medic.Owned(big), (long)money - medic.Character.Money));
            string state = Locked(server, () => medic.Mover!.Now() is var (x, z) ? $"load {Load("Load")} of {Load("LoadMax")}, {QuestAudit.Far(x, z, merchant.X, merchant.Z):0} m from the merchant, health {medic.Hp}, profession {medic.Character.WorkRoute} level {medic.VocationLevel}, part {leader.Team?.Role(medic)}" : "");
            Say($"{role} level {level}, {money} silver, {have} small before, at {place.Name}: {now.Item1} small, {now.Item2} middle, {now.Item3} big, spent {now.Item4}; {state}");
            return now;
        }
        const string few = "is running out of Medicine Cabinets", count = "Medicine Cabinets of";
        // every visit is made, then all that was wrong is said at once
        var wrong = new List<string>();
        void Check<TValue>(TValue expected, TValue got, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            if (!EqualityComparer<TValue>.Default.Equals(expected, got)) wrong.Add($"line {line}: expected {expected}, got {got}");
        }

        Assert.Equal(ItemCatalog.CarriedWeight(small), ItemCatalog.CarriedWeight(middle));
        Assert.Equal(ItemCatalog.CarriedWeight(small), ItemCatalog.CarriedWeight(big));
        // without his gear he can carry all fifty; in the armour of level 70 fewer
        Check((0, 50, 0, 50L * data.ShopPriceOf(middle)), await Visit(merchant, 80, 200_000, bare: true));
        Check((0, 0), (Heard(few), Heard(count)));
        var bought = await Visit(merchant, 80, 200_000);
        int armed = Math.Min(50, fits);
        Assert.InRange(armed, 26, 50);
        Check((0, armed, 0, (long)armed * data.ShopPriceOf(middle)), bought);
        bought = await Visit(merchant, 110, 200_000);
        Check((0, 0, Math.Min(50, fits), (long)Math.Min(50, fits) * data.ShopPriceOf(big)), bought);
        bought = await Visit(merchant, 30, 200_000); // the better ones ask for level 51
        Check((Math.Min(50, fits), 0, 0, (long)Math.Min(50, fits) * data.ShopPriceOf(small)), bought);
        // half his silver does not pay that many middle ones: small ones; half of very little pays a few, once and not again
        Check((armed, 0, 0, (long)armed * data.ShopPriceOf(small)), await Visit(merchant, 80, 2 * armed * data.ShopPriceOf(middle) - 2));
        Check((5, 0, 0, 5L * data.ShopPriceOf(small)), await Visit(merchant, 80, 10 * data.ShopPriceOf(small)));
        Check((1, 0), (Heard(few), Heard(count)));
        // twenty-five are enough, twenty-four are filled up
        Check((25, 0, 0, 0L), await Visit(merchant, 80, 200_000, have: 25));
        bought = await Visit(merchant, 80, 200_000, have: 24);
        Check((24, Math.Min(26, fits), 0, (long)Math.Min(26, fits) * data.ShopPriceOf(middle)), bought);
        Assert.True(bought.Middle > 0);
        // his load: he takes what lets him still run, and keeps all he has
        (int, int Middle, int, long) heavy = await Visit(merchant, 80, 200_000, room: 7);
        Check(true, heavy.Middle is >= 6 and <= 8);
        Assert.False(Locked(server, () => medic.Overloaded), "he can no longer run");
        Assert.True(Locked(server, () => medic.Owned(ballast)) > 0, "he threw something away");
        // far from the merchant he says how many he has; another part buys nothing
        Check((12, 0, 0, 0L), await Visit(far, 80, 200_000, have: 12));
        Check((0, 1), (Heard(few), Heard(count)));
        Check((3, 0, 0, 0L), await Visit(merchant, 80, 200_000, have: 3, role: "Guard"));
        Check((0, 0), (Heard(few), Heard(count)));
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>Round 8, 2026-12-31: a Royal Military Officer set to Medic did nothing, without a word. He says that he cannot heal, once; so does an
    /// Armed Businessman without a cabinet; one who can heal and one with another part say nothing.</summary>
    [ClientInstallFact]
    public async Task A_medic_who_cannot_heal_says_so()
    {
        (EmbeddedServer server, _) = await StartAsync(p => { p.Size = 1; p.MaxFullBots = 1; p.InitialAgeDaysMax = 0; p.FollowSummonSeconds = 4; });
        await using var lifetime = server;
        BotPopulation population = server.Population!;
        Assert.True(await WaitAsync(() => population.Host != null, TimeSpan.FromSeconds(60)));
        AllOffline(server);
        PopulationBot bot = population.Bots.First();
        bot.Persona = "grinder";
        Pin(server, bot, 1024001, 8, 16);
        using GameClient player = await JoinAsync(server, "medicword", "Medicword");
        var told = new List<string>();
        player.SystemMessageReceived += message => { lock (told) told.Add(player.Notice(message.Text)); };
        int Heard(string words) { lock (told) return told.Count(t => t.Contains(bot.Name, StringComparison.Ordinal) && t.Contains(words, StringComparison.Ordinal)); }
        ClientSession leader = Locked(server, () => server.Context.World.FindPlayer("Medicword")!);
        player.InviteToTeam(bot.Name);
        Assert.True(await WaitAsync(() => Locked(server, () => leader.Team?.Members.Any(m => m.Name == bot.Name) == true), TimeSpan.FromSeconds(60), player));
        ClientSession medic = Locked(server, () => leader.Team!.Members.Single(m => m.Name == bot.Name));
        const string profession = "is no Armed Businessman and cannot heal", none = "has no Medicine Cabinet and cannot heal";
        // the part anew each time, as a click on it in the party window does
        async Task Set(string role, int route, int cabinets)
        {
            Locked(server, () =>
            {
                medic.Character.WorkRoute = route;
                medic.Character.Money = 0; // he buys none himself
                foreach (int slot in medic.Items.Where(i => i.Value.Name.StartsWith("DJ00709", StringComparison.Ordinal)).Select(i => i.Key).ToList()) medic.Items.Remove(slot);
                if (cabinets > 0) typeof(ClientSession).GetMethod("ReceiveIntoBag", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)!
                    .Invoke(medic, ["DJ007091", server.Context.Data.PhotoOf("DJ007091"), cabinets, "(test)", null]);
                lock (told) told.Clear();
                TeamDirectory.SetRole(leader, medic.Name, role);
                return 0;
            });
            await WaitAsync(() => false, TimeSpan.FromSeconds(5), player);
        }

        await Set("Medic", 1, 0);
        Assert.Equal((1, 0), (Heard(profession), Heard(none)));
        await Set("Guard", 1, 0);
        Assert.Equal((0, 0), (Heard(profession), Heard(none)));
        await Set("Medic", 5, 0);
        Assert.Equal((0, 1), (Heard(profession), Heard(none)));
        await Set("Medic", 5, 3);
        Assert.Equal((0, 0), (Heard(profession), Heard(none)));
    }
}
