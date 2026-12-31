using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

public sealed partial class BountyBalanceTests
{
    private static int _realFoe = 899_400_000; // shared by the tests of a run: the world remembers which of them is dead
    private List<string>? _trace;

    /// <summary>The last fight of a road as the server really fights it: the clock runs in steps, the enemy walks and strikes by the world's own
    /// tick, the captain shoots by his own automatic attack and drinks real potions. After so many of a hundred
    /// shots he walks off when the enemy is beside him and turns again (docs/design/expeditions.md 5).</summary>
    private (double Won, double Seconds, double Shots, string Seen) RealFights(ClientSession s, Action dress, MonsterDefinition enemy, string potion, int stepsBack, float distance, float room, int fights, double aim, bool skills, OverlandFightSim.Tally seen)
    {
        const BindingFlags inner = BindingFlags.Instance | BindingFlags.NonPublic;
        MethodInfo tick = typeof(World).GetMethod("TickMonsters", inner)!;
        FieldInfo pool = typeof(ClientSession).GetField("_healPool", inner)!;
        FieldInfo next = typeof(ClientSession).GetField("_nextAttackAt", inner)!;
        World world = Context.World;
        MethodInfo press = typeof(ClientSession).GetMethod("UseItemSkillRow", inner)!;
        // his gear's skills as he presses them: a guarding one when he is struck and below 70 %, the others with a blow that lands
        void Press(bool struck)
        {
            if (!skills || s.Hp <= 0 || struck && s.Hp * 100L >= s.MaxHp * (long)ClientSession.ItemSkillGuardPercent) return;
            List<BuffDefinition> worn = s.ActiveItemSkills();
            for (int i = 0; i < worn.Count; i++)
                if (ClientSession.GuardingSkill(worn[i]) == struck && s.ItemSkillCooldownLeft(worn[i].Key) == 0 && s.Sp >= worn[i].SpCost) press.Invoke(s, [i]);
        }
        (float homeX, float homeZ) = s.Mover!.Now();
        var walk = MonsterGround.Of(Context.Settings, s.Scene)?.Grid;
        bool Open(float x, float z, float toX, float toZ) => walk == null || walk.IsWalkable(toX, toZ) && walk.LineOfSight(x, z, toX, toZ);
        (float X, float Z) Best(float x, float z, float far, Func<float, float, double> score)
            => Enumerable.Range(0, 24).Select(i => (X: x + far * MathF.Cos(i * MathF.PI / 12), Z: z + far * MathF.Sin(i * MathF.PI / 12))).Where(p => Open(x, z, p.X, p.Z)).OrderByDescending(p => score(p.X, p.Z)).FirstOrDefault((x, z));
        var random = new Random(7);
        int won = 0;
        double seconds = 0, shots = 0, away = 0, drunk = 0, landed = 0;
        (int Level, int MaxHp)? first = null;
        (int Level, int MaxHp) last = default;
        for (int fight = 0; fight < fights; fight++)
        {
            // as many again only where the result lies close to what is aimed at
            if (fight == fights - 1 && fights == 50 && Math.Abs(100.0 * won / fight - aim) <= 10) fights = 100;
            enemy.Id = ++_realFoe; // a new one each time: the world remembers who is dead
            enemy.Scene = s.Scene;
            enemy.OnlyCopy = s.Copy;
            // a captain who fell stays down until somebody helps him up, and one who lies there can not fall again: he would win every fight
            s.PickedUp(100);
            s.StopAutoAttack();
            // what he used in the last fight has run out and is ready again
            GameClock.Advance(TimeSpan.FromSeconds(125));
            s.TickSecond(1);
            dress();
            if (Convert.ToInt32(s.Properties["Dead"]) != 0) throw new InvalidOperationException("he still lies there");
            s.StopAutoAttack();
            s.TeleportTo(homeX, homeZ);
            (enemy.X, enemy.Z) = Best(homeX, homeZ, distance, (x, z) => 0);
            Context.Data.Monsters[enemy.Id] = enemy;
            MonsterState state = world.Monster(enemy, s.Copy);
            (state.X, state.Z, state.Hp, state.Target) = (enemy.X, enemy.Z, enemy.Hp, s);
            state.NextAttackAt = GameClock.TickCount64 + 1500;
            s.Items.Clear();
            if (potion.Length > 0) s.Items[0] = new ItemStack { Name = potion, Amount = 20 };
            pool.SetValue(s, 0);
            next.SetValue(s, 0L);
            s.SetHp(s.MaxHp);
            s.SetSp(s.MaxSp);
            bool opened = false;
            s.StartAutoAttack(enemy);
            if ((long)next.GetValue(s)! != 0) { opened = true; seen.Swings++; }
            if (state.Hp < enemy.Hp) { seen.Hits++; seen.Dealt += enemy.Hp - Math.Max(0, state.Hp); Press(struck: false); }
            last = (s.SkillLevel(s.FightingSkill()), s.MaxHp);
            first ??= last;
            int at = 0, struck = 0, hpBefore = s.Hp, near = 0, least = s.Hp;
            long blows = state.NextAttackAt;
            long lastShot = opened ? (long)next.GetValue(s)! : 0, walks = 0, asked = 0;
            for (; at < 900_000 && s.Hp > 0 && !state.Dead; at += 250)
            {
                GameClock.Advance(TimeSpan.FromMilliseconds(250));
                long now = GameClock.TickCount64;
                if (at % 1000 == 0)
                {
                    s.TickSecond(at / 1000);
                    seen.Healed += s.Hp - hpBefore;
                    int healed = s.Hp;
                    tick.Invoke(world, null);
                    if (s.Hp < healed) { landed++; seen.Landed++; seen.Taken += healed - s.Hp; Press(struck: true); }
                    if (state.NextAttackAt > blows) { blows = state.NextAttackAt; struck++; seen.Blows++; }
                    if (s.Hp <= 0) break;
                }
                hpBefore = s.Hp;
                least = Math.Min(least, s.Hp);
                if (potion.Length > 0 && s.Hp * 100L < s.MaxHp * 80L && (int)Convert.ToInt64(pool.GetValue(s)) <= 0) s.UseItem(0);
                (float x, float z) = s.Mover!.Now();
                float apart = MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z));
                if (apart <= 2.5f) near += 250;
                if (fight == 0 && _trace != null && at % 1000 == 0) _trace.Add($"  {at / 1000} s: apart {apart:0.0}, hp {s.Hp}/{s.MaxHp}, enemy {state.Hp}/{enemy.Hp}, target {(state.Target == s ? "he" : state.Target == null ? "nobody" : "other")}, walking {state.WalkingUntil - now}, held {state.HeldUntil - now}, stunned {state.StunnedUntil - now}, next blow {state.NextAttackAt - now}, reaches {world.Reaches(enemy, state, s)}, AT {enemy.Attack}, hit {CombatRules.MonsterHit(Context.Data.Rules.Combat, enemy)}, his AT {s.Properties.Int("AT")} HT {s.Properties.Int("HitRatio")} DF {s.Properties.Int("DF")} sp {s.Sp} dodge {s.Properties.Int("DodgeRatio")}, potions {(s.Items.TryGetValue(0, out ItemStack? left) ? left.Amount : 0)}");
                if (now >= walks && apart < 4.5f && (long)next.GetValue(s)! is long loaded && loaded > now && loaded != asked && random.Next(100) < (int)(stepsBack + 0 * (asked = loaded)))
                {
                    (float X, float Z) to = Best(x, z, 7, (px, pz) => Math.Sqrt((px - state.X) * (px - state.X) + (pz - state.Z) * (pz - state.Z)) - Math.Max(0, Math.Sqrt((px - homeX) * (px - homeX) + (pz - homeZ) * (pz - homeZ)) - room) * 3);
                    s.StopAutoAttack();
                    s.MoveTo(to.X, to.Z);
                    walks = now + 1500;
                    away++;
                }
                if (now < walks) continue;
                int whole = state.Hp;
                if (s.AutoAttackTarget == 0) s.StartAutoAttack(enemy); else s.TickAutoAttack();
                long shot = (long)next.GetValue(s)!;
                if (shot != lastShot) { lastShot = shot; shots++; seen.Swings++; }
                if (state.Hp < whole) { seen.Hits++; seen.Dealt += whole - Math.Max(0, state.Hp); Press(struck: false); }
            }
            if (fight == 0) _trace?.Add($"  end {at / 1000} s: {struck} blows, {near / 1000.0:0.0} s beside him, least hp {least}, {(state.Dead ? "won" : "lost")}");
            drunk += potion.Length == 0 ? 0 : 20 - s.Items.Values.Where(i => i.Name == potion).Sum(i => i.Amount);
            if (state.Dead) won++;
            seconds += at / 1000.0;
            if (opened) shots++;
            seen.Seconds += at / 1000.0;
            if (at < 2000) throw new InvalidOperationException($"the fight was over after {at} ms");
            Context.Data.Monsters.Remove(enemy.Id);
        }
        s.PickedUp(100);
        s.StopAutoAttack();
        s.TeleportTo(homeX, homeZ);
        return (100.0 * won / fights, seconds / fights, shots / fights,
            $"{fights};{won};{away / fights:0.0};{drunk / fights:0.0};{landed / fights:0.0};{first!.Value.Level}>{last.Level};{first.Value.MaxHp}>{last.MaxHp}");
    }

    /// <summary>What the Waymaster calls hard (docs/design/expeditions.md 5): the long road for a gunner alone at the country's level, not for a
    /// swordsman; no road with two companions; and every road without potions and gear.</summary>
    [Client070InstallFact]
    public async Task The_Waymaster_warns_whom_the_road_would_beat()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandwarned");
        using GameClient owned = client;
        OverlandBook book = OverlandBook.For(Context.Settings);
        lock (Context.World.Sync)
            foreach (int level in new[] { 48, 75, 100 })
            {
                var trip = new OverlandTrip { Key = "x", Level = level, Stops = [new() { Key = "end", Kind = "last", Fights = new() { ["f"] = new() { Foes = [new() { Name = "x", Boss = true }] } } }] };
                double Danger(string weapon, int stops, int party, bool potions = true)
                {
                    Dress(s, level, weapon);
                    s.Items.Clear();
                    if (potions) s.Items[0] = new ItemStack { Name = Supply(level)[0].Name, Amount = 20 };
                    double danger = 100 * OverlandDirectory.RoadDanger(Context, book, trip, stops, s, party);
                    _output.WriteLine($"level {level} {weapon} {stops} stops, party of {party}, potions {potions}: {danger:0}");
                    return danger;
                }
                int hard = book.Rules.HardFrom;
                Assert.True(Danger("SKILL_SHOT", 15, 1) >= hard);
                Assert.True(Danger("SKILL_SHOT", 15, 3) < hard);
                Assert.True(Danger("SKILL_SWORD", 5, 1) < hard);
                Assert.True(Danger("SKILL_SWORD", 15, 1) < Danger("SKILL_SHOT", 15, 1));
                Assert.True(Danger("SKILL_SWORD", 15, 1) < Danger("SKILL_SWORD", 15, 1, potions: false));
            }
    }

    /// <summary>An enemy with a gun shoots at a captain he can not strike; one without comes nearer first, and no shot goes through his range.</summary>
    [Client070InstallFact]
    public async Task An_enemy_with_a_gun_shoots_at_whom_he_can_not_strike()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandshot");
        using GameClient owned = client;
        MethodInfo tick = typeof(World).GetMethod("TickMonsters", BindingFlags.Instance | BindingFlags.NonPublic)!;
        lock (Context.World.Sync)
        {
            Dress(s, 48, "SKILL_SWORD");
            (float x, float z) = s.Mover!.Now();
            var walk = MonsterGround.Of(Context.Settings, s.Scene)?.Grid;
            (float X, float Z) At(float far) => Enumerable.Range(0, 24).Select(i => (X: x + far * MathF.Cos(i * MathF.PI / 12), Z: z + far * MathF.Sin(i * MathF.PI / 12)))
                .First(p => walk == null || walk.IsWalkable(p.X, p.Z) && walk.LineOfSight(p.X, p.Z, x, z));
            int Struck(bool gun, float far)
            {
                MonsterDefinition enemy = Last(OverlandBook.For(Context.Settings), 48, 2, gun);
                (enemy.Id, enemy.Scene, enemy.OnlyCopy) = (++_realFoe, s.Scene, s.Copy);
                (enemy.X, enemy.Z) = At(far);
                Context.Data.Monsters[enemy.Id] = enemy;
                MonsterState state = Context.World.Monster(enemy, s.Copy);
                int struck = 0;
                for (int i = 0; i < 20; i++)
                {
                    GameClock.Advance(TimeSpan.FromSeconds(3));
                    s.SetHp(s.MaxHp);
                    (state.X, state.Z, state.Target, state.NextAttackAt, state.WalkingUntil) = (enemy.X, enemy.Z, s, 0, 0);
                    tick.Invoke(Context.World, null);
                    if (s.Hp < s.MaxHp) struck++;
                }
                Context.World.ForgetMonster(enemy.Id);
                Context.Data.Monsters.Remove(enemy.Id);
                return struck;
            }
            Assert.True(Struck(gun: true, far: 8) > 5);
            Assert.Equal(0, Struck(gun: false, far: 8));
            Assert.Equal(0, Struck(gun: true, far: 13));
        }
    }

    /// <summary>OPENVCO_ROAD_REAL=file writes what a gunner and a swordsman win in real fights beside the simulation.</summary>
    [Client070InstallFact]
    public async Task Real_last_fights_of_a_gunner_alone()
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_REAL") is not { Length: > 0 } file) return;
        (GameClient client, ClientSession s) = await JoinAsync("overlandgunner");
        using GameClient owned = client;
        _trace = [];
        var rows = new List<string> { "weapon;level;stops;way;distance;won;seconds;swings;simulated;fights;won fights;stepped away;potions drunk;blows landed;level first>last;hit points first>last;real seconds;saves;real: hit %, damage a hit, swings/min, enemy blows/min, his hit %, damage a blow, healed/min;simulated: the same" };
        OverlandBook book = OverlandBook.For(Context.Settings);
        // the standing gunner and one blade first, then the axe, then the gunner who steps back; then who never presses his gear's skills; the levels between last
        int[] main = [10, 48, 100], between = [25, 75];
        var order = new List<(string Weapon, int Level, int Length, int Back, bool Skills)>();
        foreach (int level in new[] { 10, 48 }) order.AddRange([("SKILL_SHOT", level, 0, 0, true), ("SKILL_SWORD", level, 0, 0, true)]);
        // the cliff: the long road at level 75 with and without the gear's skills
        order.AddRange([("SKILL_SWORD", 75, 2, 0, false), ("SKILL_SWORD", 75, 2, 0, true), ("SKILL_AXE", 75, 2, 0, false), ("SKILL_AXE", 75, 2, 0, true), ("SKILL_SHOT", 75, 2, 50, true)]);
        order.AddRange([("SKILL_SHOT", 100, 0, 0, true), ("SKILL_SWORD", 100, 0, 0, true)]);
        foreach (int length in new[] { 1, 2 })
            foreach (int level in main) order.AddRange([("SKILL_SHOT", level, length, 0, true), ("SKILL_SWORD", level, length, 0, true)]);
        foreach (int length in new[] { 0, 1, 2 }) order.AddRange(main.Select(level => ("SKILL_AXE", level, length, 0, true)));
        foreach (int back in new[] { 50, 100 })
            foreach (int length in new[] { 0, 1, 2 }) order.AddRange(main.Select(level => ("SKILL_SHOT", level, length, back, true)));
        order.AddRange([("SKILL_SHOT", 10, 0, 0, false), ("SKILL_SHOT", 48, 0, 0, false), ("SKILL_SWORD", 75, 1, 0, true), ("SKILL_SWORD", 75, 1, 0, false), ("SKILL_AXE", 75, 1, 0, true), ("SKILL_AXE", 75, 1, 0, false)]);
        foreach (int length in new[] { 0, 1, 2 })
            foreach (int level in between) order.AddRange([("SKILL_SHOT", level, length, 0, true), ("SKILL_SWORD", level, length, 0, true), ("SKILL_AXE", level, length, 0, true), ("SKILL_SHOT", level, length, 50, true)]);
        // the levels above 100 and the enemies with a gun ("*") alone
        if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_ROWS") == "guns")
        {
            order = [("SKILL_AXE", 108, 2, 0, true), ("SKILL_AXE", 104, 2, 0, true), ("SKILL_AXE", 100, 2, 0, true), ("SKILL_AXE", 100, 1, 0, true)];
            foreach (int level in new[] { 12, 48, 75, 100, 112 }) order.AddRange([("SKILL_SHOT*", level, 2, 100, true), ("SKILL_SHOT*", level, 2, 50, true)]);
            order.AddRange([("SKILL_AXE", 112, 2, 0, true), ("SKILL_AXE", 102, 2, 0, true), ("SKILL_SHOT*", 102, 2, 50, true), ("SKILL_SHOT*", 48, 2, 75, true), ("SKILL_SHOT*", 48, 2, 0, true), ("SKILL_SWORD*", 100, 2, 0, true), ("SKILL_AXE*", 100, 2, 0, true), ("SKILL_SWORD*", 75, 2, 0, true), ("SKILL_AXE*", 75, 2, 0, true)]);
        }
        // the shots fitted again: those that were too strong in real fights, and levels that had only been simulated
        if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_ROWS") == "shots")
            order = [.. new[] { 112, 102, 48, 100, 84, 72, 64, 92, 108, 118 }.Select(level => ("SKILL_SHOT*", level, 2, 50, true)), ("SKILL_SHOT*", 48, 2, 100, true), ("SKILL_SHOT*", 12, 2, 100, true)];
        // a quick look after a change of the fighting: is the simulation still right?
        if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_ROWS") == "few")
            order = [("SKILL_SWORD", 75, 2, 0, true), ("SKILL_AXE", 75, 2, 0, true), ("SKILL_SHOT", 75, 2, 50, true), ("SKILL_AXE", 104, 2, 0, true), ("SKILL_FALCHION", 75, 2, 0, true), ("SKILL_FALCHION", 48, 2, 0, true)];
        // where the simulation could go wrong unseen: the harder last fight ("!"), and enemies who strike so hard that every second fight is lost ("~")
        bool sharp = Environment.GetEnvironmentVariable("OPENVCO_ROAD_ROWS") == "sharp";
        if (sharp)
            order = [("SKILL_SWORD!", 75, 2, 0, true), ("SKILL_AXE!", 48, 2, 0, true), ("SKILL_SHOT!", 75, 2, 50, true), ("SKILL_FALCHION~", 48, 2, 0, true), ("SKILL_AXE~", 75, 2, 0, true), ("SKILL_SHOT~", 104, 2, 50, true)];
        // rows the simulation was never fitted to, to prove it: other levels, stepping back after every shot, and one more axe
        if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_ROWS") == "held")
        {
            sharp = true;
            order = [("SKILL_SHOT~", 48, 2, 50, true), ("SKILL_SHOT~", 75, 2, 25, true), ("SKILL_SHOT!", 92, 2, 75, true), ("SKILL_SHOT~", 92, 2, 50, true), ("SKILL_AXE~", 92, 2, 0, true)];
        }
        Dictionary<string, double> harder = [];
        MonsterDefinition Enemy(string weapon, int level, int length)
        {
            MonsterDefinition enemy = Last(book, level, length, gun: weapon.EndsWith('*'), hard: weapon.EndsWith('!'));
            enemy.Attack = (int)(enemy.Attack * harder.GetValueOrDefault(weapon + level, 1));
            return enemy;
        }
        // The simulations come before the first fight: every kill leaves a task that waits for the world's lock, and they would
        // take all threads of the pool from the simulation.
        order = [.. order.Distinct()];
        var simulated = new List<(double Won, OverlandFightSim.Tally Seen)>();
        var fighters = new List<(SimFighter Man, MonsterDefinition Enemy)>();
        lock (Context.World.Sync)
            foreach ((string weapon, int level, int length, int _, bool skills) in order)
            {
                Dress(s, level, weapon.TrimEnd('*', '!', '~'));
                SimFighter f = OnTheRoad(s, true);
                if (!skills) f.Skills.Clear();
                // the enemies of an earlier run, to hold a corrected simulation against the fights that were really fought then
                if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_ATTACK")?.Split(',') is { } attacks && fighters.Count < attacks.Length && double.TryParse(attacks[fighters.Count], System.Globalization.CultureInfo.InvariantCulture, out double given) && given > 0)
                    harder[weapon + level] = (given + 0.5) / Enemy(weapon, level, length).Attack;
                else if (weapon.EndsWith('~'))
                {
                    double low = 0.3, high = 8;
                    while (high / low > 1.01)
                    {
                        harder[weapon + level] = Math.Sqrt(low * high);
                        if (new OverlandFightSim(Context.Data.Rules.Combat).Run([f], Enemy(weapon, level, length), order.First(o => o.Weapon == weapon && o.Level == level).Back, 6, 1000).Won > 50) low = harder[weapon + level]; else high = harder[weapon + level];
                    }
                }
                fighters.Add((f, Enemy(weapon, level, length)));
            }
        for (int i = 0; i < order.Count; i++)
        {
            var simulation = new OverlandFightSim(Context.Data.Rules.Combat);
            simulated.Add((simulation.Run([fighters[i].Man], fighters[i].Enemy, order[i].Back, 6, 1000).Won, simulation.Seen));
        }
        // what the Waymaster's estimate says (the part of his hit points a fight costs) beside how many the simulation wins: where do the words belong?
        if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_DRY") == "danger")
        {
            List<string> pairs = ["weapon;level;enemy attack %;danger %;won %"];
            foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" })
                foreach (int level in new[] { 12, 48, 75, 104 })
                {
                    SimFighter f;
                    Func<MonsterDefinition, double> costs;
                    lock (Context.World.Sync)
                    {
                        Dress(s, level, weapon);
                        f = OnTheRoad(s, true);
                        s.Items.Clear();
                        s.Items[0] = new ItemStack { Name = Supply(level)[0].Name, Amount = 20 };
                        costs = OverlandDirectory.Costs(Context, s, 1);
                    }
                    foreach (int more in new[] { 100, 115, 130, 145, 160, 170 })
                    {
                        MonsterDefinition enemy = Last(book, level, 2);
                        enemy.Attack = enemy.Attack * more / 100;
                        pairs.Add(FormattableString.Invariant($"{weapon[6..]};{level};{more};{100 * costs(enemy):0};{new OverlandFightSim(Context.Data.Rules.Combat).Run([f], enemy, 50, 6, 400).Won:0}"));
                    }
                }
            File.WriteAllLines(file, pairs);
            return;
        }
        // only the reckoning, without a real fight: to see what a change of the simulation does
        if (Environment.GetEnvironmentVariable("OPENVCO_ROAD_DRY") == "1")
        {
            File.WriteAllLines(file, order.Select((o, i) => FormattableString.Invariant($"{o.Weapon} {o.Level} {o.Back}: won {simulated[i].Won:0}, enemy blows a minute {60 * simulated[i].Seen.Blows / simulated[i].Seen.Seconds:0.0}, enemy attack {fighters[i].Enemy.Attack}, factor {harder.GetValueOrDefault(o.Weapon + o.Level, 1):0.000}")));
            return;
        }
        lock (Context.World.Sync)
        {
            FieldInfo closed = typeof(ClientSession).GetField("_closed", BindingFlags.Instance | BindingFlags.NonPublic)!;
            closed.SetValue(s, true);
            // the clock runs minutes in a moment: no write to the disk for each of them
            TimeSpan saves = Context.Accounts.MinSaveInterval;
            Context.Accounts.MinSaveInterval = TimeSpan.FromDays(20);
            var whole = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                for (int i = 0; i < order.Count; i++)
                {
                    if (whole.Elapsed > TimeSpan.FromMinutes(6.5)) break; // the rest is missing in the file, not guessed
                    (string weapon, int level, int length, int back, bool skills) = order[i];
                    Dress(s, level, weapon.TrimEnd('*', '!', '~'));
                    _trace.Add($"{weapon} {level} {length} steps {back} skills {skills}");
                    TimeSpan began = whole.Elapsed;
                    var real = new OverlandFightSim.Tally();
                    double aim = new[] { 90, 75, weapon.StartsWith("SKILL_AXE") ? 50 : weapon == "SKILL_SHOT*" && back == 100 ? 85 : 60 }[length];
                    (double won, double seconds, double shots, string seen) = RealFights(s, () => Dress(s, level, weapon.TrimEnd('*', '!', '~')), Enemy(weapon, level, length), Supply(level)[0].Name, back, 6, 11, sharp ? 400 : 50, aim, skills, real);
                    static string Rates(OverlandFightSim.Tally t) => FormattableString.Invariant($"{100 * t.Hits / Math.Max(1, t.Swings):0} {t.Dealt / Math.Max(1, t.Hits):0} {60 * t.Swings / t.Seconds:0.0} {60 * t.Blows / t.Seconds:0.0} {100 * t.Landed / Math.Max(1, t.Blows):0} {t.Taken / Math.Max(1, t.Landed):0} {60 * t.Healed / t.Seconds:0}");
                    rows.Add($"{weapon[6..]};{level};{book.Rules.Lengths[length].Stops};steps {back}{(skills ? "" : " no skills")};6;{won:0};{seconds:0};{shots:0.0};{simulated[i].Won:0};{seen};{(whole.Elapsed - began).TotalSeconds:0.0};0;{Rates(real)};{Rates(simulated[i].Seen)}");
                    File.WriteAllLines(file, rows);
                    File.WriteAllLines(file + ".trace", _trace);
                }
            }
            finally { closed.SetValue(s, false); Context.Accounts.MinSaveInterval = saves; File.WriteAllLines(file, rows); }
        }
    }

    /// <summary>What the Packmaster says about the harder last fight comes from the captain's own weapon, gear and bag: bought gear alone loses it nearly
    /// always, a captain far above the country does not, and the reckoning keeps nobody waiting.</summary>
    [Client070InstallFact]
    public async Task The_harder_last_fight_is_told_by_what_the_captain_wears()
    {
        (GameClient client, ClientSession s) = await JoinAsync("overlandtold");
        using GameClient owned = client;
        OverlandBook book = OverlandBook.For(Context.Settings);
        lock (Context.World.Sync)
        {
            var end = new OverlandStop { Key = "end", Kind = "last", Fights = new() { ["f"] = new() { Foes = [new() { Name = "x", Boss = true }] } } };
            var trip = new OverlandTrip { Key = "x", Level = 48, Stops = [end] };
            string Told(int level, string weapon, bool hard, out double won)
            {
                Dress(s, level, weapon);
                s.Items.Clear();
                s.Items[0] = new ItemStack { Name = Supply(level)[0].Name, Amount = 20 };
                return OverlandDirectory.LastFightWords(won = OverlandDirectory.LastFightWon(Context, book, trip, end, 15, s, hard), 1);
            }
            foreach (string weapon in new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE" })
            {
                Assert.Contains("nearly always lose", Told(48, weapon, true, out _));
                Assert.Contains("win it more often", Told(48, weapon, false, out double usual));
                Assert.True(usual > 80, $"{weapon}: {usual}");
                Assert.Contains("win it more often", Told(75, weapon, true, out _));
            }
            SimFighter own = OnTheRoad(s, true), of = OverlandFightSim.Of(Context, s);
            Assert.Equal((own.MaxHp, own.Attack, own.Defence, own.Hit, own.Dodge, own.AttackMilliseconds, own.PotionPulse, own.Role, own.Skills.Count), (of.MaxHp, of.Attack, of.Defence, of.Hit, of.Dodge, of.AttackMilliseconds, of.PotionPulse, of.Role, of.Skills.Count));
            Assert.Equal((own.Potions[0].Name, own.Potions[0].Heal, own.Potions[0].CoolMilliseconds, 20), (of.Potions[0].Name, of.Potions[0].Heal, of.Potions[0].CoolMilliseconds, of.Potions[0].Carried));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Told(48, "SKILL_SHOT", true, out _);
            Assert.True(watch.ElapsedMilliseconds < 400, $"{watch.ElapsedMilliseconds} ms");
        }
    }
}
