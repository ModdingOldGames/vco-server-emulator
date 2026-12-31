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
    private static readonly HashSet<int> GreatSwords = [4000819, 4003043, 4003044, 4003045, 4003046, 4003047, 4003048, 4002539];
    private static readonly HashSet<int> GreatFalchions = [4003023, 4003024, 4003025, 4003026, 4003027, 4003028, 4002538];

    private static readonly HashSet<int> HandAxes = [4000050, 4003054, 4003055, 4003056, 4001280, 4001300, 4001310, 4002413, 4002414, 4900003, 4900047, 4900054, 4900060, 4900062];

    /// <summary>The model the client draws: our own of item-looks.json first, without its colour, else the 0.70 model.</summary>
    private int Shown(string name)
        => ItemLooks.Load(Context.Settings).TryGetValue(name, out ItemLook? look) && look.Model > 0 ? look.Model : ItemCatalog.Number(name, "WearModel");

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
                7 => !HandAxes.Contains(Shown(name)),
                _ => ItemCatalog.Number(name, "LongGun") == 1,
            };
            if (ClientSession.TwoHanded(name) != both) wrong.Add(Context.Data.NameOf(name) + " (" + name + ")");
        }
        Assert.True(wrong.Count == 0, "wrong hands: " + string.Join(", ", wrong));
        Assert.All(ItemCatalog.Names.Where(ClientSession.TwoHanded), n => Assert.InRange(Kind(n), 5, 8));
        Assert.True(ItemCatalog.Names.Count(n => Kind(n) is 5 or 6 && ClientSession.TwoHanded(n)) >= 11);
        // stand-ins of the Panheaded, Fighter and Overlord axes, but long models of our own
        Assert.All(new[] { "IDName_XZB000039", "IDName_XZB000041", "IDName_XZB000042", "IDName_XZB000044", "IDName_XZB000045", "OVR13506", "OVR13906", "OVR14202", "OVR14302" },
            n => Assert.True(ClientSession.TwoHanded(n), n));
        // one look is held one way
        var mixed = ItemCatalog.Names.Where(n => Kind(n) == 7).GroupBy(Shown).Where(g => g.Select(ClientSession.TwoHanded).Distinct().Count() > 1).Select(g => g.Key);
        Assert.Empty(mixed);
        Assert.Equal(46, ItemCatalog.Names.Count(n => Kind(n) == 7 && ClientSession.OneHanded(n))); // owner 2026-12-29
    }

    public static TheoryData<int, int> EveryPair()
    {
        var pairs = new TheoryData<int, int>();
        foreach (int main in new[] { 5, 6, 7, 8 }) foreach (int off in new[] { 5, 6, 7, 8 }) pairs.Add(main, off);
        return pairs;
    }

    [ClientInstallTheory]
    [MemberData(nameof(EveryPair))]
    public async Task Any_one_handed_weapon_goes_beside_any_other_and_both_give_their_stats(int mainKind, int offKind)
    {
        string account = $"dualwear{mainKind}{offKind}";
        using GameClient client = await JoinAsync(account);
        lock (World.Sync)
        {
            string main = Weapon(mainKind, false), off = Weapon(offKind, false);
            ClientSession s = Ready(account, main, null);
            Dress(s);
            int Item(string property) => ItemCatalog.Number(off, property);
            (int hp, int at, int hit, int stance) = (s.MaxHp, s.Properties.Int("AT"), s.Properties.Int("HitRatio"), s.CurrentActionSet());
            Assert.Equal(0, s.CurrentOffHandActionSet());
            Wear(s, off);
            Assert.Equal((main, off), (s.Bags[ViewId.Equipped][1].Name, s.Bags[ViewId.Equipped][ViewId.OffHandSlot].Name));
            Assert.Equal((at, hit), (s.Properties.Int("AT"), s.Properties.Int("HitRatio"))); // each weapon's attack and hit are its own blows'
            Assert.Equal(hp + Item("AddMaxHP"), s.MaxHp);
            Assert.Equal(stance, s.CurrentActionSet());
            int left = offKind switch { 5 => 4, 6 => 2, 7 => 8, _ => 5 };
            Assert.Equal((left, left), (s.CurrentOffHandActionSet(), s.Properties.Int("OffHandActionSet")));
            // the left hand strikes with its own weapon, whatever the right one holds
            int attack = s.OffHandAttack(), hits = s.OffHandHit();
            Assert.True(s.SwapHands());
            Assert.Equal((off, main), (s.Bags[ViewId.Equipped][1].Name, s.Bags[ViewId.Equipped][ViewId.OffHandSlot].Name));
            Assert.Equal((attack, hits), (s.Properties.Int("AT"), s.Properties.Int("HitRatio")));
            Assert.Equal(hp + Item("AddMaxHP"), s.MaxHp);
            Assert.True(s.SwapHands());
            Assert.True(s.MoveGear(ViewId.Equipped, ViewId.OffHandSlot));
            Assert.Equal((hp, at, 0), (s.MaxHp, s.Properties.Int("AT"), s.Properties.Int("OffHandActionSet")));
        }
    }

    [ClientInstallFact]
    public async Task The_player_chooses_the_hand_and_nothing_gets_lost()
    {
        using GameClient client = await JoinAsync("dualhand");
        lock (World.Sync)
        {
            ClientSession s = Ready("dualhand", Sword, null);
            Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped], bag = s.Bags[ViewId.BagEquip];
            string falchion = Weapon(6, false), pistol = Weapon(8, false), axe = Weapon(7, true);
            int Total() => worn.Count + bag.Count + s.Items.Count;
            bag[1] = new ItemStack { Name = falchion, Amount = 1 };
            bag[2] = new ItemStack { Name = pistol, Amount = 1 };
            bag[3] = new ItemStack { Name = axe, Amount = 1 };
            int all = Total();
            Assert.True(s.WearInHand(ViewId.BagEquip, 1, ViewId.OffHandSlot, falchion));
            Assert.Equal((Sword, falchion), (worn[1].Name, worn[ViewId.OffHandSlot].Name));
            Assert.True(s.WearInHand(ViewId.BagEquip, 2, ViewId.OffHandSlot, pistol)); // the other one goes back to the bag
            Assert.Equal((Sword, pistol), (worn[1].Name, worn[ViewId.OffHandSlot].Name));
            Assert.Contains(Carried(s), i => i.Name == falchion);
            int at = bag.First(p => p.Value.Name == falchion).Key;
            Assert.True(s.WearInHand(ViewId.BagEquip, at, 1, falchion)); // the right hand, though the left one is full
            Assert.Equal((falchion, pistol), (worn[1].Name, worn[ViewId.OffHandSlot].Name));
            s.WearInHand(ViewId.BagEquip, bag.First(p => p.Value.Name == axe).Key, ViewId.OffHandSlot, axe); // needs both hands: refused
            Assert.Equal((falchion, pistol), (worn[1].Name, worn[ViewId.OffHandSlot].Name));
            Assert.Equal(all, Total());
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
            Wear(s, blade); // both hands full: a right-click changes the main hand's, the pistol stays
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
            Assert.Equal(Sword, worn[1].Name);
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
    [InlineData(9, 10, false)]
    [InlineData(10, 9, false)]
    [InlineData(10, 10, true)]
    public async Task Below_level_10_in_either_skill_the_second_weapon_takes_the_weapon_hand(int sword, int shot, bool held)
    {
        string account = "duallow" + sword + shot;
        using GameClient client = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Ready(account, Sword, null);
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", sword);
            Research070Helpers.SetSkill(Context, s, "SKILL_SHOT", shot);
            string pistol = Weapon(8, false, 9);
            Wear(s, pistol);
            Assert.Equal(held ? Sword : pistol, s.Bags[ViewId.Equipped][1].Name);
            Assert.Equal(held, s.Bags[ViewId.Equipped].ContainsKey(ViewId.OffHandSlot));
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
    public async Task Each_blow_wears_its_own_weapon_and_trains_both_and_a_broken_pistol_stays_silent()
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
                Assert.True(Exp("SKILL_SHOT") > shot, "the shot trained nothing");
                Assert.InRange(Exp("SKILL_SWORD") - sword - (Exp("SKILL_SHOT") - shot), 0, 1); // half and half, an odd point to the main hand
                Assert.Equal((0, 1), (worn[1].Wear, worn[ViewId.OffHandSlot].Wear));
                (sword, shot) = (Exp("SKILL_SWORD"), Exp("SKILL_SHOT"));
                Seconds(2);
                s.Attack(beast);
                Assert.True(Exp("SKILL_SWORD") > sword, "the sword trained nothing");
                Assert.InRange(Exp("SKILL_SWORD") - sword - (Exp("SKILL_SHOT") - shot), 0, 1);
                Assert.Equal((1, 1), (worn[1].Wear, worn[ViewId.OffHandSlot].Wear));
                // broken: the price stays, the shot does not
                worn[ViewId.OffHandSlot].Wear = 100_000;
                Seconds(20);
                int blows = s.Properties.Int("OffHandBlow");
                s.Attack(beast);
                Assert.Equal(blows, s.Properties.Int("OffHandBlow"));
                Assert.NotNull(s.OffHandWeapon);
                (sword, shot) = (Exp("SKILL_SWORD"), Exp("SKILL_SHOT"));
                Seconds(2);
                s.Attack(beast);
                Assert.True(Exp("SKILL_SWORD") > sword && Exp("SKILL_SHOT") == shot, "a broken weapon learns nothing");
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

    // ---------------------------------------------------------------- off-hand blades

    private const string Dirk = "OVR811", Hanger = "OVR812";

    [ClientInstallFact]
    public void Great_swords_long_blades_and_every_axe_are_heavy()
    {
        Assert.Equal(115, Context.Data.Rules.Combat.HeavyWeaponPercent); // owner 2026-12-29
        foreach (string name in ItemCatalog.Names.Where(n => Kind(n) is >= 5 and <= 8))
            Assert.Equal(Kind(name) == 7 || (Kind(name) != 8 && ClientSession.TwoHanded(name)), ClientSession.Heavy(name));
    }

    [ClientInstallTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_heavy_weapon_strikes_harder_with_its_own_blows_only(bool main)
    {
        string account = "dualheavy" + (main ? "a" : "b");
        using GameClient client = await JoinAsync(account);
        CombatRuleSet rules = Context.Data.Rules.Combat;
        int before = rules.HeavyWeaponPercent;
        try
        {
            lock (World.Sync)
            {
                string axe = Weapon(7, false);
                ClientSession s = Ready(account, main ? axe : Sword, null);
                Wear(s, main ? Sword : axe);
                Assert.NotNull(s.OffHandWeapon);
                MethodInfo blow = typeof(ClientSession).GetMethod("BlowDamage", BindingFlags.Instance | BindingFlags.NonPublic)!;
                FieldInfo left = typeof(ClientSession).GetField("_offHandBlow", BindingFlags.Instance | BindingFlags.NonPublic)!;
                double Damage(int percent, bool off)
                {
                    rules.HeavyWeaponPercent = percent;
                    left.SetValue(s, off);
                    try { return Enumerable.Range(0, 4000).Average(_ => (int)blow.Invoke(s, [10, 1000, false])!); }
                    finally { left.SetValue(s, false); }
                }
                Assert.InRange(Damage(115, !main) / Damage(100, !main), 1.12, 1.18); // the axe's hand
                Assert.InRange(Damage(115, main) / Damage(100, main), 0.98, 1.02); // the sword's
            }
        }
        finally { rules.HeavyWeaponPercent = before; }
    }

    [ClientInstallFact]
    public async Task The_short_blades_are_weapons_like_any_other()
    {
        using GameClient client = await JoinAsync("dualblade");
        lock (World.Sync)
        {
            ClientSession s = Ready("dualblade", Sword, null);
            foreach (string skill in new[] { "SKILL_SWORD", "SKILL_FALCHION" }) Research070Helpers.SetSkill(Context, s, skill, 41);
            Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped];
            Wear(s, Hanger);
            Assert.Equal((Sword, Hanger), (worn[1].Name, worn[ViewId.OffHandSlot].Name));
            Assert.True(s.MoveGear(ViewId.Equipped, 1)); // the other one comes off: the short blade is the weapon now
            Assert.Equal(Hanger, worn[1].Name);
            Assert.False(worn.ContainsKey(ViewId.OffHandSlot));
            Assert.Equal("SKILL_FALCHION", s.FightingSkill());
            Assert.True(s.MoveGear(ViewId.Equipped, 1));
            Assert.Empty(worn);
            Wear(s, Dirk); // into an empty hand
            Assert.Equal(Dirk, worn[1].Name);
        }
    }

    [ClientInstallFact]
    public async Task The_axe_skills_work_from_either_hand_and_only_the_blow_costs_a_swing()
    {
        using GameClient client = await JoinAsync("dualaxe");
        MonsterDefinition beast = null!;
        try
        {
            lock (World.Sync)
            {
                string axe = Weapon(7, false);
                ClientSession s = Ready("dualaxe", axe, null);
                Assert.Equal(ClientSession.HandAxeStance, s.CurrentActionSet());
                (beast, MonsterState state) = Beast(s, 899_200_021);
                s.CombatTarget = beast.Id;
                s.Character.UniqueSkills.Clear();
                foreach (string key in new[] { "US_AXE1", "US_AXE3", "US_AXE4" }) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = 3 });
                foreach (bool left in new[] { false, true })
                {
                    if (left)
                    {
                        Wear(s, Sword);
                        Assert.True(s.SwapHands());
                        Assert.Equal((Sword, axe), (s.Bags[ViewId.Equipped][1].Name, s.Bags[ViewId.Equipped][ViewId.OffHandSlot].Name));
                    }
                    for (int row = 0; row < 3; row++)
                    {
                        Seconds(200);
                        Place(s, state, 1);
                        s.SetSp(s.MaxSp);
                        (int sp, int hp) = (s.Sp, state.Hp);
                        s.UseUniqueSkill(row);
                        Assert.True(s.Sp < sp, $"{s.Character.UniqueSkills[row].Key}, {(left ? "left" : "right")} hand");
                        if (row != 1) Assert.True(state.Hp < hp || row == 0, "no blow");
                    }
                }
            }
        }
        finally { Drop(beast); }
    }

    [ClientInstallTheory]
    [InlineData(41, 1, Dirk, true)]    // two swords ask for Swordsmanship only
    [InlineData(41, 41, Hanger, true)]
    [InlineData(9, 41, Hanger, false)]
    public async Task The_skills_of_both_weapons_open_the_pair(int sword, int falchion, string off, bool held)
    {
        string account = "bladelow" + sword + falchion;
        using GameClient client = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Ready(account, Sword, null);
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", sword);
            Research070Helpers.SetSkill(Context, s, "SKILL_FALCHION", falchion);
            Wear(s, off);
            Assert.Equal(held, s.Bags[ViewId.Equipped].ContainsKey(ViewId.OffHandSlot));
            Assert.Equal(held ? Sword : off, s.Bags[ViewId.Equipped][1].Name); // without the skills it changes places with the main weapon
        }
    }

    [ClientInstallFact]
    public async Task The_off_hand_blade_strikes_after_every_third_blow_and_takes_its_time()
    {
        using GameClient client = await JoinAsync("bladeblow");
        CombatRuleSet rules = Context.Data.Rules.Combat;
        MonsterDefinition beast = null!;
        try
        {
            lock (World.Sync)
            {
                ClientSession s = Ready("bladeblow", Sword, Hanger);
                s.Character.UniqueSkills.Clear();
                (beast, MonsterState state) = Beast(s, 899_200_011);
                beast.KillExp = 1_000_000;
                Seconds(5);
                string order = "";
                for (int i = 0; i < 200 && order.Length < 12; i++)
                {
                    int blows = s.Properties.Int("OffHandBlow"), hp = state.Hp;
                    s.Attack(beast);
                    long wait = (long)typeof(ClientSession).GetField("_nextAttackAt", Inner)!.GetValue(s)! - GameClock.TickCount64;
                    if (s.Properties.Int("OffHandBlow") > blows) { order += "o"; Assert.InRange(wait, rules.OffHandBladeMilliseconds - 100, rules.OffHandBladeMilliseconds); }
                    else if (state.Hp < hp) order += "m";
                    GameClock.Advance(TimeSpan.FromMilliseconds(Math.Max(1, wait)));
                }
                Assert.Equal("mmmommmommmo", order);
                Assert.True(s.Character.SkillExperience.GetValueOrDefault("SKILL_FALCHION") > 0, "its blows trained nothing");
                // broken it stays silent
                s.Bags[ViewId.Equipped][ViewId.OffHandSlot].Wear = 100_000;
                int last = s.Properties.Int("OffHandBlow");
                for (int i = 0; i < 8; i++) { s.Attack(beast); Seconds(2); }
                Assert.Equal(last, s.Properties.Int("OffHandBlow"));
            }
        }
        finally { Drop(beast); }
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
