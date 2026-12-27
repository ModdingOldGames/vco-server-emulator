using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Two weapons (docs/design/dual-wielding.md): the off-hand cell, what it gives and does not give, the shot, the skills of
/// both weapons, training, wear and saves.</summary>
[Collection("server")]
public sealed class DualWieldTests
{
    private const string Sword = "IDName00000347";   // Cutlass
    private const BindingFlags Inner = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly HashSet<int> GreatSwords = [4001430, 4003045, 4003046, 4002412];
    private static readonly HashSet<int> GreatFalchions = [4003025, 4003026, 4002538, 4002539, 4002540];

    private readonly ServerFixture _fixture;

    public DualWieldTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private static int Kind(string name) => ItemCatalog.Number(name, "Kind");

    private static string Weapon(int kind, bool twoHanded, int level = 40)
        => ItemCatalog.Names.Where(n => Kind(n) == kind && ClientSession.TwoHanded(n) == twoHanded && ItemCatalog.Text(n, "NeedSkill").Length > 0 && ItemCatalog.Number(n, "NeedSkillLevel") <= level
                && ItemCatalog.Number(n, "NeedRank") == 0 && ItemCatalog.Number(n, "AddAT") > 0)
            .OrderByDescending(n => ItemCatalog.Number(n, "AddAT")).ThenBy(n => n, StringComparer.Ordinal).First();

    [ClientInstallFact]
    public void Every_weapon_that_needs_both_hands_is_marked()
    {
        var wrong = new List<string>();
        foreach (string name in ItemCatalog.Names.Where(n => Kind(n) is >= 5 and <= 8))
        {
            int model = ItemCatalog.Number(name, "WearModel");
            bool both = Kind(name) switch
            {
                5 => GreatSwords.Contains(model),
                6 => GreatFalchions.Contains(model),
                7 => true,
                _ => ItemCatalog.Number(name, "LongGun") == 1,
            };
            if (ClientSession.TwoHanded(name) != both) wrong.Add(Context.Data.NameOf(name) + " (" + name + ")");
        }
        Assert.True(wrong.Count == 0, "wrong hands: " + string.Join(", ", wrong));
        Assert.All(ItemCatalog.Names.Where(ClientSession.TwoHanded), n => Assert.InRange(Kind(n), 5, 8));
        Assert.True(ItemCatalog.Names.Count(n => Kind(n) is 5 or 6 && ClientSession.TwoHanded(n)) >= 12);
    }

    [ClientInstallFact]
    public async Task A_pistol_beside_a_blade_goes_to_the_off_hand_and_gives_no_stats()
    {
        using GameClient client = await JoinAsync("dualwear");
        lock (World.Sync)
        {
            ClientSession s = Ready("dualwear", Sword, null);
            string pistol = Weapon(8, false);
            Dress(s); // clothes add dodge
            int hp = s.MaxHp, at = s.Properties.Int("AT"), hit = s.Properties.Int("HitRatio"), dodge = s.Properties.Int("DodgeRatio");
            int armour = s.Properties.Int("DF");
            Wear(s, pistol);
            Assert.Equal(pistol, s.Bags[ViewId.Equipped][ViewId.OffHandSlot].Name);
            Assert.Equal(Sword, s.Bags[ViewId.Equipped][1].Name);
            Assert.Equal((at, hit, dodge), (s.Properties.Int("AT"), s.Properties.Int("HitRatio"), s.Properties.Int("DodgeRatio")));
            Assert.True(s.MaxHp >= hp);
            Assert.InRange(s.Properties.Int("DF"), armour * 90 / 100 - 1, armour * 90 / 100 + 1);
            Assert.Equal("SKILL_SWORD", s.FightingSkill());
            Assert.Equal(4, s.CurrentActionSet());
            Assert.Equal(ItemCatalog.Number(pistol, s.IsFemale ? "WearModelF" : "WearModel"), s.Properties.Int("LeftHand"));
            Assert.Equal(ItemCatalog.Number(Sword, s.IsFemale ? "WearModelF" : "WearModel"), s.Properties.Int("RightHand"));
        }
    }

    [ClientInstallFact]
    public async Task What_goes_into_the_weapon_hand_decides_about_the_off_hand()
    {
        using GameClient client = await JoinAsync("dualswap");
        lock (World.Sync)
        {
            ClientSession s = Ready("dualswap", Sword, null);
            Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped];
            string pistol = Weapon(8, false), blade = Weapon(6, false);
            Wear(s, pistol);
            Wear(s, blade); // another blade: the pistol stays
            Assert.Equal((blade, pistol), (worn[1].Name, worn[ViewId.OffHandSlot].Name));
            foreach (int kind in new[] { 7, 8 }) // an axe, a long gun
            {
                string both = Weapon(kind, true);
                Wear(s, both);
                Assert.Equal(both, worn[1].Name);
                Assert.False(worn.ContainsKey(ViewId.OffHandSlot));
                Assert.Contains(Carried(s), i => i.Name == pistol);
                Wear(s, Sword);
                Wear(s, pistol);
                Assert.Equal(pistol, worn[ViewId.OffHandSlot].Name);
            }
            // no room for the pistol: the axe is refused and nothing moves
            string axe = Weapon(7, true);
            s.Bags[ViewId.BagEquip].Clear();
            s.Items.Clear();
            for (int slot = 1; slot <= ViewId.BagMaxSlots; slot++) { s.Items[slot] = new ItemStack { Name = "IDName00003397", Amount = 1 }; s.Bags[ViewId.BagEquip][slot] = new ItemStack { Name = axe, Amount = 1 }; }
            Assert.True(s.MoveGear(ViewId.BagEquip, 1));
            Assert.Equal((Sword, pistol), (worn[1].Name, worn[ViewId.OffHandSlot].Name));
            Assert.Equal(axe, s.Bags[ViewId.BagEquip][1].Name);
            // the blade comes off: the pistol changes hands
            s.Items.Clear(); s.Bags[ViewId.BagEquip].Clear();
            Assert.True(s.MoveGear(ViewId.Equipped, 1));
            Assert.Equal(pistol, worn[1].Name);
            Assert.False(worn.ContainsKey(ViewId.OffHandSlot));
            Assert.Equal("SKILL_SHOT", s.FightingSkill());
        }
    }

    [ClientInstallTheory]
    [InlineData(39, 40)]
    [InlineData(40, 39)]
    public async Task Below_level_40_in_either_skill_the_pistol_takes_the_weapon_hand(int sword, int shot)
    {
        string account = "duallow" + sword;
        using GameClient client = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Ready(account, Sword, null);
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", sword);
            Research070Helpers.SetSkill(Context, s, "SKILL_SHOT", shot);
            string pistol = Weapon(8, false, 20);
            Wear(s, pistol);
            Assert.Equal(pistol, s.Bags[ViewId.Equipped][1].Name);
            Assert.False(s.Bags[ViewId.Equipped].ContainsKey(ViewId.OffHandSlot));
        }
    }

    [ClientInstallFact]
    public async Task The_shot_fires_within_6_m_reloads_14_s_and_swapping_gives_no_free_one()
    {
        using GameClient client = await JoinAsync("dualshot");
        MonsterDefinition beast = null!;
        try
        {
            lock (World.Sync)
            {
                ClientSession s = Ready("dualshot", Sword, Weapon(8, false));
                (beast, MonsterState state) = Beast(s, 899_200_001);
                Seconds(15);
                Place(s, state, 8);
                s.StartAutoAttack(beast);
                Assert.Equal(beast.Hp, state.Hp); // 8 m: too far, he walks
                Place(s, state, 5);
                int blows = s.Properties.Int("OffHandBlow");
                s.StopAutoAttack(); s.StartAutoAttack(beast);
                Assert.True(state.Hp < beast.Hp, "no shot at 5 m");
                Assert.Equal(blows + 1, s.Properties.Int("OffHandBlow"));
                Assert.InRange(s.OffHandReloadLeft, 13_000, 14_000);
                Assert.Equal(0, state.StunnedUntil); // never a stun, which would cancel a boss's storm
                int left = state.Hp;
                Seconds(5);
                Place(s, state, 5);
                s.StopAutoAttack(); s.StartAutoAttack(beast);
                Assert.Equal(left, state.Hp); // not loaded yet
                // off and on again: the reload starts afresh
                Assert.True(s.MoveGear(ViewId.Equipped, ViewId.OffHandSlot));
                Assert.Equal(0, s.OffHandReloadLeft);
                Wear(s, Weapon(8, false));
                Assert.InRange(s.OffHandReloadLeft, 13_000, 14_000);
                s.LoadOffHand(); // as at the start of a duel or arena round
                Assert.Equal(0, s.OffHandReloadLeft);
            }
        }
        finally { Drop(beast); }
    }

    [ClientInstallFact]
    public async Task A_missed_shot_is_gone_and_takes_the_place_of_a_swing()
    {
        using GameClient client = await JoinAsync("dualmiss");
        CombatRuleSet rules = Context.Data.Rules.Combat;
        int floor = rules.HitFloorPercent;
        MonsterDefinition beast = null!;
        try
        {
            lock (World.Sync)
            {
                ClientSession s = Ready("dualmiss", Sword, Weapon(8, false));
                (beast, MonsterState state) = Beast(s, 899_200_002);
                beast.Dodge = 100_000;
                rules.HitFloorPercent = 0;
                Seconds(15);
                s.Attack(beast);
                Assert.Equal(beast.Hp, state.Hp);
                Assert.True(s.OffHandReloadLeft > 0);
                int blows = s.Properties.Int("OffHandBlow");
                beast.Dodge = 1;
                s.Attack(beast);
                Assert.Equal(beast.Hp, state.Hp); // the clock is shared
                Seconds(2);
                s.Attack(beast);
                Assert.True(state.Hp < beast.Hp, "the sword did not follow");
                Assert.Equal(blows, s.Properties.Int("OffHandBlow"));
            }
        }
        finally { rules.HitFloorPercent = floor; Drop(beast); }
    }

    [ClientInstallFact]
    public async Task Each_blow_trains_and_wears_its_own_weapon_and_a_broken_pistol_stays_silent()
    {
        using GameClient client = await JoinAsync("dualtrain");
        MonsterDefinition beast = null!;
        lock (World.Sync)
        {
            ClientSession s = Ready("dualtrain", Sword, Weapon(8, false));
            var yard = (dynamic)typeof(ClientSession).GetProperty("Yard", Inner | BindingFlags.Public)!.GetValue(s)!;
            (bool guns, double chance) = (yard.Rules.GunsWear, yard.Rules.WearChance);
            try
            {
                (yard.Rules.GunsWear, yard.Rules.WearChance) = (true, 1.0);
                (beast, _) = Beast(s, 899_200_003);
                beast.KillExp = 1_000_000;
                beast.Dodge = 1;
                beast.Hp = 100_000;
                World.Monster(beast, s.Copy).Hp = 100_000;
                Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped];
                long Exp(string skill) => s.SkillLevel(skill) * 1_000_000_000L + s.Character.SkillExperience.GetValueOrDefault(skill);
                Seconds(15);
                (long sword, long shot) = (Exp("SKILL_SWORD"), Exp("SKILL_SHOT"));
                s.Attack(beast);
                Assert.Equal(sword, Exp("SKILL_SWORD"));
                Assert.True(Exp("SKILL_SHOT") > shot, "the shot trained nothing");
                Assert.Equal((0, 1), (worn[1].Wear, worn[ViewId.OffHandSlot].Wear));
                shot = Exp("SKILL_SHOT");
                Seconds(2);
                s.Attack(beast);
                Assert.Equal(shot, Exp("SKILL_SHOT"));
                Assert.True(Exp("SKILL_SWORD") > sword, "the sword trained nothing");
                Assert.Equal((1, 1), (worn[1].Wear, worn[ViewId.OffHandSlot].Wear));
                // broken: the price stays, the shot does not
                worn[ViewId.OffHandSlot].Wear = 100_000;
                Seconds(20);
                int blows = s.Properties.Int("OffHandBlow");
                s.Attack(beast);
                Assert.Equal(blows, s.Properties.Int("OffHandBlow"));
                Assert.NotNull(s.OffHandWeapon);
            }
            finally
            {
                (yard.Rules.GunsWear, yard.Rules.WearChance) = (guns, chance);
                Drop(beast);
            }
        }
    }

    [ClientInstallFact]
    public async Task The_skills_of_both_weapons_work_and_the_pistols_reach_6_m()
    {
        using GameClient client = await JoinAsync("dualskill");
        MonsterDefinition beast = null!;
        try
        {
            lock (World.Sync)
            {
                ClientSession s = Ready("dualskill", Sword, Weapon(8, false));
                s.Character.UniqueSkills.Clear();
                foreach (string key in new[] { "US_SWORD1", "US_SHOT3", "US_SHOT4", "US_FALCHION1" }) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = 1 });
                (beast, MonsterState state) = Beast(s, 899_200_004);
                s.CombatTarget = beast.Id;
                bool Used(int row, float distance)
                {
                    Place(s, state, distance);
                    s.SetSp(s.MaxSp);
                    int sp = s.Sp;
                    s.UseUniqueSkill(row);
                    return s.Sp < sp;
                }
                Assert.True(Used(0, 1), "Stab");
                Assert.False(Used(1, 8), "Sniping from the off hand at 8 m");
                int before = state.Hp;
                Assert.True(Used(1, 5), "Sniping from the off hand at 5 m");
                Assert.True(state.Hp < before);
                Assert.InRange(s.OffHandReloadLeft, 13_000, 14_000); // it restarts the automatic shot's reload
                Assert.True(Used(2, 1), "Kiss of the Holy Gun");
                Assert.False(Used(3, 1), "a falchion skill without a falchion");
                // without the pistol its skills are refused
                Seconds(200);
                Assert.True(s.MoveGear(ViewId.Equipped, ViewId.OffHandSlot));
                Assert.False(Used(1, 1), "Sniping without a gun");
            }
        }
        finally { Drop(beast); }
    }

    [ClientInstallFact]
    public async Task Saves_survive_going_back_to_0_2_0_and_coming_again()
    {
        using GameClient client = await JoinAsync("dualsave");
        lock (World.Sync)
        {
            string pistol = Weapon(8, false);
            ClientSession s = Ready("dualsave", Sword, pistol);
            Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped];
            typeof(ClientSession).GetMethod("RehomeOffHand", Inner)!.Invoke(s, null);
            Assert.Equal(pistol, worn[ViewId.OffHandSlot].Name); // a load changes nothing
            // 0.2.0 knows 9 worn cells and moves what lies above them to a free one
            typeof(ClientSession).GetMethod("Compact", Inner)!.Invoke(s, [worn, 9, s.Bags[ViewId.BagEquip]]);
            Assert.False(worn.ContainsKey(ViewId.OffHandSlot));
            Assert.Contains(worn.Values.Concat(Carried(s)), i => i.Name == pistol);
            typeof(ClientSession).GetMethod("RehomeOffHand", Inner)!.Invoke(s, null);
            Assert.Equal(pistol, worn[ViewId.OffHandSlot].Name);
            Assert.Equal(1, worn.Values.Count(i => i.Name == pistol));
            // a pair that is none any more goes to the bag, a pistol alone to the weapon hand
            worn[1] = new ItemStack { Name = Weapon(7, true), Amount = 1 };
            typeof(ClientSession).GetMethod("RehomeOffHand", Inner)!.Invoke(s, null);
            Assert.False(worn.ContainsKey(ViewId.OffHandSlot));
            Assert.Contains(Carried(s), i => i.Name == pistol);
            worn.Clear();
            worn[ViewId.OffHandSlot] = new ItemStack { Name = pistol, Amount = 1 };
            typeof(ClientSession).GetMethod("RehomeOffHand", Inner)!.Invoke(s, null);
            Assert.Equal(pistol, worn[1].Name);
        }
    }

    [ClientInstallFact]
    public async Task Bots_records_wear_a_pair_by_the_same_rules()
    {
        using GameClient client = await JoinAsync("dualrecord");
        lock (World.Sync)
        {
            ClientSession s = Ready("dualrecord", Sword, null);
            CharacterRecord record = s.Character;
            var progress = new RecordProgress(Context.Data, true);
            string pistol = Weapon(8, false), axe = Weapon(7, true), blade = Weapon(6, false);
            int attack = progress.WeaponAttack(record);
            Assert.False(progress.WearOffHand(record, axe, null, out _));
            Assert.True(progress.WearOffHand(record, pistol, null, out string? removed));
            Assert.Null(removed);
            Assert.Equal((attack, "SKILL_SWORD"), (progress.WeaponAttack(record), progress.FightSkill(record)));
            Dictionary<int, ItemStack> worn = record.Bags![ViewId.Equipped];
            Assert.Equal([Sword], progress.Wear(record, blade));
            Assert.Equal((blade, pistol), (worn[1].Name, worn[ViewId.OffHandSlot].Name));
            Assert.Contains(pistol, progress.Wear(record, axe));
            Assert.False(worn.ContainsKey(ViewId.OffHandSlot));
        }
    }

    // ---------------------------------------------------------------- helpers

    private static void Seconds(double seconds) => GameClock.Advance(TimeSpan.FromSeconds(seconds));

    private static IEnumerable<ItemStack> Carried(ClientSession s) => s.Items.Values.Concat(s.Bags[ViewId.BagEquip].Values);

    /// <summary>Both skills 40 and every weapon skill, an empty bag, these weapons worn.</summary>
    private ClientSession Ready(string account, string main, string? off)
    {
        ClientSession s = World.Sessions.Single(x => x.Name == account);
        foreach (string skill in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT", "SKILL_LEECHCRAFT" }) 
        {
            if (!s.Character.AdvancedSkills.Contains(skill)) s.Character.AdvancedSkills.Add(skill); // past 31 they still learn
            Research070Helpers.SetSkill(Context, s, skill, 40);
        }
        s.Items.Clear();
        s.Bags[ViewId.BagEquip].Clear();
        s.Bags[ViewId.Equipped].Clear();
        s.Bags[ViewId.Equipped][1] = new ItemStack { Name = main, Amount = 1 };
        if (off != null) s.Bags[ViewId.Equipped][ViewId.OffHandSlot] = new ItemStack { Name = off, Amount = 1 };
        s.RefreshAppearance();
        s.RefreshStats();
        return s;
    }

    private static void Dress(ClientSession s)
    {
        string clothes = ItemCatalog.Names.Where(n => ItemCatalog.Text(n, "WearProp") == "BodyType").OrderByDescending(n => ItemCatalog.Number(n, "AddDF")).ThenBy(n => n, StringComparer.Ordinal).First();
        s.Bags[ViewId.Equipped][2] = new ItemStack { Name = clothes, Amount = 1 };
        s.RefreshStats();
    }

    private static void Wear(ClientSession s, string item)
    {
        ItemStack? have = s.Bags[ViewId.BagEquip].Values.FirstOrDefault(i => i.Name == item);
        int slot = have != null ? s.Bags[ViewId.BagEquip].First(p => p.Value == have).Key : Enumerable.Range(1, 18).First(i => !s.Bags[ViewId.BagEquip].ContainsKey(i));
        s.Bags[ViewId.BagEquip][slot] = have ?? new ItemStack { Name = item, Amount = 1 };
        Assert.True(s.MoveGear(ViewId.BagEquip, slot));
    }

    private (MonsterDefinition, MonsterState) Beast(ClientSession s, int id)
    {
        MonsterDefinition beast = LandSkillTests.MonsterBeside(Context, s, id);
        beast.Hp = 1_000_000;
        beast.Dodge = 1;
        MonsterState state = World.Monster(beast, s.Copy);
        state.Hp = beast.Hp;
        return (beast, state);
    }

    private static void Place(ClientSession s, MonsterState state, float distance)
    {
        (float x, float z) = s.Mover!.Now();
        (state.X, state.Z) = (x + distance, z);
    }

    private void Drop(MonsterDefinition? beast)
    {
        if (beast == null) return;
        lock (World.Sync) Context.Data.Monsters.Remove(beast.Id);
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }
}
