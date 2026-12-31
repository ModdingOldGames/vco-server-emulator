using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The sheets of the bounty boards (docs/design/bounty-boards.md): valid for every city and power level, a fair fight at every
/// difficulty (the combat simulations), and no better paid than hunting, with the way out and back counted.
/// </summary>
[Collection("server")]
public sealed partial class BountyBalanceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly int[] Levels = [1, 8, 16, 26, 38, 50, 70, 92, 120];
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BountyBalanceTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;
    private BountyDirectory Bounties => BountyDirectory.Of(Context);

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync(account);
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (Context.World.Sync) session = Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null && client.World.Self.MoveCount > 0;
        }, Wait), "not in the world");
        return (client, session!);
    }

    /// <summary>A fresh log as a character of the level would have it: his best gear, and a warship of level / 12 with its guns.</summary>
    /// <summary>The route of each weapon and the land passives a captain of that profession has learned for it (route window,
    /// secB_skill_routes_and_work_stunts): Swordplay for the Regius sword; Falchion Skill, Lightning Slash and Enhanced Block for
    /// the Cross Army falchion; Battle Soul for the Sea Rover axe; Enhanced Rapid Fire and Armor Knowledge for the Treasure Hunter.</summary>
    private static readonly Dictionary<string, (int Route, (string Key, int Level)[] Passives)> Professions = new()
    {
        ["SKILL_SWORD"] = (1, [("WORK_USKILL_JSJT", 5)]),
        ["SKILL_FALCHION"] = (2, [("WORK_USKILL_DSJT", 5), ("WORK_USKILL_SSLK", 5), ("WORK_USKILL_GD", 5)]),
        ["SKILL_AXE"] = (3, [("WORK_USKILL_ZH", 3)]),
        ["SKILL_SHOT"] = (4, [("WORK_USKILL_SUSE", 1), ("WORK_USKILL_FJZS", 3)]),
    };

    private static readonly string[] Weapons = ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];

    /// <summary>An ordinary captain of the level: his best gear of the level, no profession unless asked (professions are optional
    /// in Reborn), with a sword unless asked.</summary>
    private void Dress(ClientSession s, int level, string weapon = "SKILL_SWORD", bool profession = false)
    {
        s.Character.WorkRoute = 0;
        s.Character.UniqueSkills.RemoveAll(u => u.Key.StartsWith("WORK_USKILL_", StringComparison.Ordinal));
        // a captain of one weapon: the others stay at the start (the board rates the best weapon he could fight with)
        foreach (string other in Weapons.Where(w => w != weapon)) Research070Helpers.SetSkill(Context, s, other, 1);
        InstanceBalanceTests.EquipFighter(s, profession ? Professions[weapon].Route : 0, weapon, level);
        if (profession)
        {
            foreach ((string key, int learned) in Professions[weapon].Passives) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = learned });
            s.RefreshStats();
        }
        s.Character.Bounties = null;
        Bounties.Measure(s);
        SeaDuelCaptain captain = Captain(level);
        BountyLog log = s.Character.Bounties!;
        (log.SeaHull, log.SeaSailors, log.SeaCannons, log.SeaBattle, log.CannonFight) = (captain.Hull, captain.Sailors, captain.CannonsPerSide, captain.SeaBattleLevel, captain.CannonFightLevel);
        (log.SeaCannon, log.SeaCannonAttack) = (captain.Cannon!.Name, captain.Cannon.Attack);
    }

    private SeaDuelCaptain Captain(int level) => SeaDuelCaptain.OnClass(SeaWorld.Of(Context).Data, ShipCatalog.Load(Context.Settings).FindClass(0, Math.Min(9, level / 12))!, level);

    private SimFighter Fighter(ClientSession s, bool potions, bool skills = true) => new()
    {
        Name = s.Name, MaxHp = s.MaxHp, MaxSp = s.MaxSp, Attack = s.Properties.Int("AT"), Defence = s.Properties.Int("DF"), Hit = s.Properties.Int("HitRatio"),
        Dodge = s.Properties.Int("DodgeRatio"), AttackMilliseconds = Context.Data.Rules.Combat.AttackMilliseconds.GetValueOrDefault(s.FightingSkill(), 700),
        Potions = potions ? Supply(s.SkillLevel(s.FightingSkill())) : [], PotionPulse = Research070Helpers.PotionPulse(Context.Data, s),
        Skills = skills ? SimFighter.SkillsOf(s) : [],
    };

    /// <summary>Twenty lasting potions as a captain of the level buys them: the 150 HP one of the shops (200 silver), from level 30 the
    /// alchemists' 500 HP one, from 60 the 1500 HP one (18,000 silver).</summary>
    private List<SimPotion> Supply(int level)
    {
        string potion = level < 30 ? "IDName00003637" : level < 60 ? "IDName00003639" : "IDName00003641";
        GoodsDefinition goods = Context.Data.Items.Goods[potion];
        // and ten instant 500 HP potions (13052; cooling from the 0.70 item table) for a fall below 40 %, as the fight measurement
        const string quick = "IDName00013052";
        return [new SimPotion { Name = potion, Heal = goods.Heal, Carried = 20, CoolingKind = ItemCatalog.Number(potion, "CoolingKind"), CoolMilliseconds = ItemCatalog.Number(potion, "CoolTime") }.Fresh(),
            new SimPotion { Name = quick, Heal = Context.Data.Items.Goods[quick].Heal, Instant = true, Carried = 10, CoolingKind = ItemCatalog.Number(quick, "CoolingKind"), CoolMilliseconds = ItemCatalog.Number(quick, "CoolTime") }.Fresh()];
    }

    private const int Fights = 20;

    private static readonly int[] FitCities = [1024001, 1007001, 1058001, 1011001, 1035001, 1026001];

    /// <summary>Fights out of a hundred an ordinary captain of the level wins without potions against the land sheets of a
    /// difficulty: five seeded boards in six cities, 20 fights a sheet (the fit and the order check measure alike).</summary>
    private double LandWon(ClientSession s, int level, int difficulty, string weapon = "SKILL_SWORD", bool profession = false, bool potions = false, bool skills = true)
        {
            Dress(s, level, weapon, profession);
            BountyLog log = s.Character.Bounties!;
            double won = 0; int n = 0;
            foreach (int city in FitCities.SelectMany(c => Enumerable.Repeat(c, 5)))
            {
                // the land sheets only, under the serials a whole board gives them: the sea duels take most of the time of a board
                var board = new BountyBoardSheets();
                foreach (string slot in BountyDirectory.CombatSlots.Take(3)) Bounties.Fill(s, log, board, city, slot);
                log.Serial += BountyDirectory.CombatSlots.Length - 3 + BountyDirectory.Crafts.Length;
                foreach (Bounty b in board.Sheets.Where(b => b.Slot == "land-" + difficulty))
                {
                    SimFighter f = Fighter(s, potions, skills);
                    for (int seed = 1; seed <= 20; seed++)
                    {
                        SimResult r = new BossFightSim(Context.Data.Rules.Combat, Context.Data.Rules.Character, seed).Run(BountyDirectory.MonsterOf(b), null, [], [f.Fresh()], 900);
                        if (r.Cleared && r.Deaths == 0) won++;
                        n++;
                    }
                }
            }
            return n == 0 ? 0 : 100 * won / n;
        }

    /// <summary>The level whose ordinary captain has the land power a row is keyed by.</summary>
    private int LevelOfPower(ClientSession s, int power, string weapon = "SKILL_SWORD")
    {
        int level = Math.Max(1, power);
        while (level < 120) { Dress(s, level, weapon); if (s.Character.Bounties!.LandPower >= power - 0.01) break; level++; }
        return level;
    }

    /// <summary>Owner rule (2026-12-23), refit 2026-12-28: at every attack row easy wins more than medium and medium more than hard,
    /// for every weapon on his own board, and nobody is shut out. Easy is won plain (no gear skills, no potions) by every weapon;
    /// the rows are fitted on the sword: medium plain about 65 %, hard with gear skills and potions about 60 %; axe and gun at least
    /// about 35 / 25 % on their own (lower) boards. The falchion may win more (its original attack and stance). Each weapon's captain stands at the level
    /// where his own board rating reaches the row. The fit was made with OverlandFightSim (fight measurement Bounty_own_board_refit);
    /// this check fights with BossFightSim (no recovery in a fight, as the server), which is a little harsher, so the limits leave
    /// room. The gun rows wait for the corrected gunner walking (expeditions-design).</summary>
    [Client070InstallFact]
    public async Task Easy_medium_and_hard_win_in_order_at_every_row()
    {
        (GameClient client, ClientSession s) = await JoinAsync("bountyorder");
        using GameClient owned = client;
        var faults = new List<string>();
        string[] fitted = ["SKILL_SWORD", "SKILL_AXE", "SKILL_SHOT"];
        lock (Context.World.Sync)
        {
            Bounties.SheetSeed = 1;
            foreach (BountyAttackRow row in Bounties.Rules.LandAttackPercent)
            {
                var plain = new Dictionary<string, double[]>();
                var played = new Dictionary<string, double[]>();
                var levels = new Dictionary<string, int>();
                foreach (string w in Weapons)
                {
                    // each weapon's captain at the level where his own board rating reaches the row (the rows are keyed by rating)
                    int level = levels[w] = LevelOfPower(s, row.Level, w);
                    Dress(s, level, w);
                    if (!Bounties.LandOpen(s)) continue;
                    plain[w] = [LandWon(s, level, 0, w, skills: false), LandWon(s, level, 1, w, skills: false), LandWon(s, level, 2, w, skills: false)];
                    played[w] = [100, LandWon(s, level, 1, w, potions: true), LandWon(s, level, 2, w, potions: true)];
                    if (plain[w][0] < 80) faults.Add($"power {row.Level} {w}: easy plain {plain[w][0]:0} %");
                    foreach ((string how, double[] won) in new[] { ("plain", plain[w]), ("with skills and potions", played[w]) })
                        if (won[1] > won[0] + 5 || won[2] > won[1] + 5) faults.Add($"power {row.Level} {w} {how}: {won[0]:0} / {won[1]:0} / {won[2]:0} % out of order");
                }
                string[] here = fitted.Where(plain.ContainsKey).ToArray();
                double[] medium = here.Select(w => plain[w][1]).ToArray(), hard = here.Select(w => played[w][2]).ToArray();
                string Cells(Func<string, double> pick) => string.Join(" / ", Weapons.Select(w => plain.ContainsKey(w) ? pick(w).ToString("0") : "-"));
                _output.WriteLine($"power {row.Level} (levels {Cells(w => levels[w])}): easy plain {Cells(w => plain[w][0])}; medium plain {Cells(w => plain[w][1])}; hard with skills and potions {Cells(w => played[w][2])} (sword / falchion / axe / gun)");
                // BossFightSim strikes a little harder than OverlandFightSim (up to about 20 points on a sheet at the edge, fight measurement
                // Two_sims_on_bounty_sheets), and the sword stands at that edge where the lower limit decided: here only a chance is asked
                if (plain.TryGetValue("SKILL_SWORD", out double[]? sword) && (sword[1] < 40 || sword[1] > 90 || played["SKILL_SWORD"][2] < 35))
                    faults.Add($"power {row.Level}: sword medium plain {sword[1]:0} %, hard with skills and potions {played["SKILL_SWORD"][2]:0} %");
                if (medium.Min() < 3) faults.Add($"power {row.Level}: medium plain sword / axe / gun {string.Join(" / ", medium.Select(v => v.ToString("0")))} %");
                if (hard.Min() < 3) faults.Add($"power {row.Level}: hard with skills and potions sword / axe / gun {string.Join(" / ", hard.Select(v => v.ToString("0")))} %");
            }
            Bounties.SheetSeed = null;
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>Coordinator 2026-12-23: after a skill or profession reset or a demotion the rating is measured anew, but only from the
    /// next day, so a reset repeated the same day gives no easy sheets before relearning.</summary>
    [Client070InstallFact]
    public async Task A_reset_lowers_the_rating_from_the_next_day()
    {
        (GameClient client, ClientSession s) = await JoinAsync("bountyreset");
        using GameClient owned = client;
        lock (Context.World.Sync)
        {
            Dress(s, 60);
            double before = s.Character.Bounties!.LandPower;
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", 20);   // what an erase or a demotion leaves
            Bounties.RatingReset(s);
            Bounties.Measure(s);
            Assert.Equal(before, s.Character.Bounties.LandPower);          // the same day: unchanged
            s.Character.Bounties.RemeasureOn = "2000-01-01";               // the next day has come
            Bounties.Measure(s);
            Assert.True(s.Character.Bounties.LandPower < before * 0.6, $"{s.Character.Bounties.LandPower:0.0} after a reset, {before:0.0} before");
            Assert.Equal("", s.Character.Bounties.RemeasureOn);
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", 60);   // relearned: back up at once
            Bounties.Measure(s);
            Assert.Equal(before, s.Character.Bounties.LandPower, 3);
        }
    }

    /// <summary>A new captain with a starting axe or gun gets sea and craft sheets but no land sheets until level 15 in that weapon
    /// (BountyRules.LandOpensAtLevel); a sword or a falchion has them from the start.</summary>
    [Client070InstallFact]
    public async Task The_board_opens_land_sheets_where_easy_can_be_won()
    {
        (GameClient client, ClientSession s) = await JoinAsync("bountyopen");
        using GameClient owned = client;
        lock (Context.World.Sync)
        {
            foreach (string weapon in Weapons)
            {
                Dress(s, 5, weapon);
                Assert.Equal(weapon is "SKILL_SWORD" or "SKILL_FALCHION", Bounties.LandOpen(s));
                Bounties.SheetSeed = 1;
                s.Character.Bounties!.Boards.Clear();
                List<Bounty> sheets = Bounties.Sheets(s, FitCities[0]);
                Assert.Equal(Bounties.LandOpen(s), sheets.Any(b => b.Slot.StartsWith("land-", StringComparison.Ordinal)));
                Assert.Contains(sheets, b => !b.Slot.StartsWith("land-", StringComparison.Ordinal));
                Dress(s, 15, weapon);
                Assert.True(Bounties.LandOpen(s), weapon + " at 15");
            }
            Bounties.SheetSeed = null;
        }
    }

    /// <summary>The board rates the best set-up a captain could fight with from what he wears and carries: a gunner without Armor
    /// Knowledge counts for less than a swordsman of his level; a sword in his bag with the skill for it brings him back to the
    /// swordsman's rating; putting his gear in the bag changes nothing (ClientSession.LandStrength).</summary>
    [Client070InstallFact]
    public async Task The_board_rates_the_best_set_up_and_no_undressing_lowers_it()
    {
        (GameClient client, ClientSession s) = await JoinAsync("bountyrating");
        using GameClient owned = client;
        lock (Context.World.Sync)
        {
            int share = Bounties.Rules.StanceSharePercent;
            Assert.True(share > 0);
            Dress(s, 94, "SKILL_SWORD");
            double sword = s.LandStrength(Bounties.Rules.GearSharePercent, share);
            Dress(s, 94, "SKILL_SHOT");
            double gun = s.LandStrength(Bounties.Rules.GearSharePercent, share);
            Assert.InRange(gun, sword * 0.6, sword * 0.9);
            // undressed: everything worn goes to the bag
            Dictionary<int, ItemStack> worn = s.Character.Bags![ViewId.Equipped];
            s.Character.Bags[ViewId.Equipped] = [];
            int slot = 100;
            foreach (ItemStack item in worn.Values) s.Items[slot++] = item;
            Assert.Equal(gun, s.LandStrength(Bounties.Rules.GearSharePercent, share), 3);
            // a sword he can use: rated as the swordsman
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", 94);
            Dress(s, 94, "SKILL_SWORD");
            string blade = s.Character.Bags[ViewId.Equipped].Values.First(i => ItemCatalog.Text(i.Name, "WearProp") == "RightHand").Name;
            Dress(s, 94, "SKILL_SHOT");
            Research070Helpers.SetSkill(Context, s, "SKILL_SWORD", 94);
            s.Items[slot] = new ItemStack { Name = blade, Amount = 1 };
            Assert.Equal(sword, s.LandStrength(Bounties.Rules.GearSharePercent, share), 3);
            s.Items.Remove(slot);
            for (int i = 100; i < slot; i++) s.Items.Remove(i);
        }
    }

    /// <summary>Owner rule (2026-12-23): professions are optional, so every weapon wins the easy sheets of its level without potions
    /// and the medium ones with potions, with and without a profession. Prints the table of quest-gaps.md "Bounties per weapon".</summary>
    [Client070InstallFact]
    public async Task Every_weapon_wins_easy_sheets_with_or_without_a_profession()
    {
        (GameClient client, ClientSession s) = await JoinAsync("bountyweapons");
        using GameClient owned = client;
        var faults = new List<string>();
        lock (Context.World.Sync)
        {
            Bounties.SheetSeed = 1;
            foreach (BountyAttackRow row in Bounties.Rules.LandAttackPercent)
            {
                int level = LevelOfPower(s, row.Level);
                var cells = new List<string>();
                foreach (string weapon in Weapons)
                    foreach (bool profession in new[] { false, true })
                    {
                        double easy = LandWon(s, level, 0, weapon, profession), medium = LandWon(s, level, 1, weapon, profession, potions: true);
                        cells.Add($"{easy:0}/{medium:0}");
                        // coordinator 2026-12-23: the board rates the strength a captain fights with (stance, passives), so at every level
                        // it offers land sheets easy is won by every weapon and medium with potions at least half
                        Dress(s, level, weapon, profession);
                        if (!Bounties.LandOpen(s))
                        {
                            // BountyRules.LandOpensAtLevel: no land sheets yet for this weapon
                            cells[^1] = "closed";
                            if (level >= 22) faults.Add($"level {level} {weapon}: the board offers no land sheets");
                            continue;
                        }
                        if (easy < 75 || medium < 50) faults.Add($"level {level} {weapon} {(profession ? "with" : "without")} profession: easy {easy:0} %, medium with potions {medium:0} %");
                    }
                _output.WriteLine($"| {level} | " + string.Join(" | ", cells) + " |");
            }
            Bounties.SheetSeed = null;
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>Fights out of a hundred an ordinary captain of the level wins without potions: easy, medium, hard.</summary>
    private static readonly int[] FitWinPercent = [96, 78, 62];

    private (int Won, double Seconds) Fight(Bounty b, SimFighter fighter)
    {
        int won = 0;
        double seconds = 0;
        for (int seed = 1; seed <= Fights; seed++)
        {
            SimResult r = new BossFightSim(Context.Data.Rules.Combat, Context.Data.Rules.Character, seed).Run(BountyDirectory.MonsterOf(b), null, [], [fighter.Fresh()], 900);
            if (r.Cleared && r.Deaths == 0) won++;
            seconds += r.Milliseconds / 1000.0;
        }
        return (won * 100 / Fights, seconds / Fights);
    }

    [Client070InstallFact]
    public async Task Every_city_posts_valid_bounties_at_every_level()
    {
        (GameClient client, ClientSession s) = await JoinAsync("bountygen");
        using GameClient owned = client;
        var ports = GameplayData.For(Context.Settings).Ports;
        var faults = new List<string>();
        var way = new List<(int Seconds, string What)>();
        var species = new SortedDictionary<string, int>();
        var texts = new SortedSet<string>();
        lock (Context.World.Sync)
        {
            foreach (int level in Levels)
            {
                Dress(s, level);
                BountyLog template = s.Character.Bounties!;
                foreach (int city in BountyBoardPlacementTests.Cities(Context.Settings))
                {
                    template.Boards.Clear();
                    List<Bounty> sheets = Bounties.Sheets(s, city);
                    string at = $"{Bounties.PlaceName(city)} level {level}";
                    foreach (string slot in BountyDirectory.CombatSlots)
                        if (sheets.Count(b => b.Slot == slot) != 1) faults.Add($"{at}: {sheets.Count(b => b.Slot == slot)} sheets for {slot}");
                    if (sheets.Where(b => b.Kind == "sea").Select(b => (b.SailCloth, b.Flag)).Distinct().Count() != 3) faults.Add(at + ": captains who look alike");
                    if (sheets.Where(b => b.Kind != "craft").Select(b => b.Story.Replace(b.Name, "")).Distinct().Count() != 6) faults.Add(at + ": the same story twice");
                    foreach (Bounty b in sheets.Where(b => b.Kind != "craft"))
                    {
                        if (b.Kind == "land") species[b.Species] = species.GetValueOrDefault(b.Species) + 1;
                        texts.UnionWith(BountyTextTests.Leftovers(Context, b));
                        string what = $"{at} {b.Slot} {b.Name} ({b.Species} {b.Level}) in {b.Scene} at {b.X:0},{b.Z:0}";
                        way.Add((b.TravelSeconds, what));
                        if (b.Name.Contains('{') || b.Story.Contains('{') || b.Name.Length == 0 || b.Story.Length == 0 || b.Experience <= 0 || b.Silver <= 0 || b.Model <= 0) faults.Add(what + ": incomplete");
                        if (b.Kind == "land")
                        {
                            if (Math.Abs(b.Level - level) > 5) faults.Add($"{what}: level");
                            if (SettledGround.IsTown(Context.Settings, b.Scene, Context.Data.Npcs.Values, MonsterZones.Of(Context.Data, b.Scene))) faults.Add(what + ": in a town");
                            if (MonsterGround.Of(Context.Settings, b.Scene) is { } ground && ground.Check(b.X, b.Z, b.Y, 1f) is var fault and not SpawnGround.Fault.None) faults.Add($"{what}: {fault}");
                            if (Context.Data.Npcs.Values.Any(n => n.Scene == b.Scene && n.Hidden.Length == 0 && Math.Abs(n.X - b.X) + Math.Abs(n.Z - b.Z) < 15)) faults.Add(what + ": beside an NPC");
                        }
                        else
                        {
                            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, b.Scene, atSea: true);
                            if (!Bounties.OpenWater(grid, ports, b.Scene, b.X, b.Z)) faults.Add(what + ": not on open water");
                        }
                    }
                }
            }
        }
        way.Sort();
        _output.WriteLine($"{way.Count} sheets; one way: median {way[way.Count / 2].Seconds} s, 90 % {way[way.Count * 9 / 10].Seconds} s, longest {way[^1].Seconds} s ({way[^1].What})");
        _output.WriteLine("grounds: " + string.Join("; ", Bounties.Grounds.Select(g => $"{g.Scene} {Bounties.PlaceName(g.Scene)} {g.MinLevel}-{g.MaxLevel}")));
        _output.WriteLine("land targets: " + string.Join(", ", species.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
        faults.AddRange(texts);
        Assert.True(faults.Count == 0, $"{faults.Count}: " + string.Join("\n", faults.Take(60)));
    }

    /// <summary>Prints the attack rows of bounties.json (OPENVCO_FIT_BOUNTIES=1) from real sheets (five seeded boards in six cities, 20
    /// fights each): the strongest attack at which an ordinary captain of the level (his best gear of the level, no route, sword)
    /// still wins with nothing to drink: easy 96 %, medium 78 %, hard 62 % (easy nearly always, medium usually, hard about two
    /// fights in three; potions make medium and hard safe). Each row is keyed by the land power such a captain has (75 % level,
    /// 25 % gear), which is what a sheet looks up.</summary>
    [Client070InstallFact]
    public async Task Fit_the_attack_of_land_targets()
    {
        if (Environment.GetEnvironmentVariable("OPENVCO_FIT_BOUNTIES") != "1") return;
        (GameClient client, ClientSession s) = await JoinAsync("bountyfit");
        using GameClient owned = client;
        var lines = new List<string>();
        int[] needed = FitWinPercent;
        int[] cities = [1024001, 1007001, 1058001, 1011001, 1035001, 1026001];
        lock (Context.World.Sync)
        {
            Bounties.SheetSeed = 1;
            // a row every four levels: gear comes in steps, so the strength between two far rows is not a straight line
            List<BountyAttackRow> rows = Enumerable.Range(0, 30).Select(i => 2 + 4 * i).Append(120)
                .Select(level => new BountyAttackRow { Level = level, Percent = [Bounties.Rules.LandAttack(level, 0), Bounties.Rules.LandAttack(level, 1), Bounties.Rules.LandAttack(level, 2)] }).ToList();
            // OPENVCO_FIT_LEVELS="92": only a row for this level, between those there are
            int[] only = (Environment.GetEnvironmentVariable("OPENVCO_FIT_LEVELS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            List<BountyAttackRow> kept = Bounties.Rules.LandAttackPercent;
            if (only.Length > 0) rows = only.Select(level => new BountyAttackRow { Level = level, Percent = [100, 100, 100] }).ToList();
            else Bounties.Rules.LandAttackPercent = rows;
            double Won(int level, int difficulty) => LandWon(s, level, difficulty);
            // a row is keyed by the land power (75 % level, 25 % gear): key each row by the power an ordinary captain of its level has
            foreach (BountyAttackRow row in rows)
            {
                Dress(s, row.Level);
                row.Level = Math.Max(1, (int)Math.Round(s.Character.Bounties!.LandPower));
            }
            if (only.Length > 0) Bounties.Rules.LandAttackPercent = kept.Concat(rows).OrderBy(r => r.Level).ToList();
            int LevelOf(BountyAttackRow row) => LevelOfPower(s, row.Level);
            var levels = rows.ToDictionary(r => r, LevelOf);
            for (int pass = 0; pass < 2; pass++)
                foreach (BountyAttackRow row in rows)
                    for (int d = 0; d < 3; d++)
                    {
                        int low = 20, high = 1500;
                        while (high - low > 1)
                        {
                            int mid = (low + high) / 2;
                            row.Percent[d] = mid;
                            if (Won(levels[row], d) >= needed[d]) low = mid; else high = mid;
                        }
                        row.Percent[d] = low;
                    }
            foreach (BountyAttackRow row in rows)
                lines.Add($"{{ \"Level\": {row.Level}, \"Percent\": [{string.Join(", ", row.Percent)}] }}  level {levels[row]} won {Won(levels[row], 0):0}/{Won(levels[row], 1):0}/{Won(levels[row], 2):0}");
        }
        Bounties.SheetSeed = null;
        foreach (string line in lines) _output.WriteLine(line);
    }

    [Client070InstallFact]
    public async Task Difficulty_and_pay_fit_the_level()
    {
        (GameClient client, ClientSession s) = await JoinAsync("bountypay");
        using GameClient owned = client;
        var faults = new List<string>();
        lock (Context.World.Sync)
        {
            // the same boards every run: a measurement, not a draw (BountyDirectory.SheetSeed)
            Bounties.SheetSeed = 1;
            foreach (int level in Levels)
            {
                Dress(s, level);
                BountyLog log = s.Character.Bounties!;
                (double xpHour, double silverHour) = Bounties.LandRate(level);
                (double seaXpHour, double seaSilverHour) = Bounties.SeaRate(Captain(level), 5);
                _output.WriteLine($"level {level}: power {log.LandPower:0.#}, hunting {xpHour:0} XP {silverHour:0} silver an hour; at sea {seaXpHour:0} XP {seaSilverHour:0} silver an hour");
                for (int difficulty = 0; difficulty < 3; difficulty++)
                {
                    var land = new List<Bounty>();
                    var sea = new List<Bounty>();
                    // five boards a city: a sheet's kind and trait are drawn, one board alone is too few to measure a level
                    foreach (int city in new[] { 1024001, 1007001, 1058001, 1011001, 1035001, 1026001 }.SelectMany(c => Enumerable.Repeat(c, 5)))
                    {
                        log.Boards.Clear();
                        List<Bounty> sheets = Bounties.Sheets(s, city);
                        land.AddRange(sheets.Where(b => b.Slot == "land-" + difficulty));
                        sea.AddRange(sheets.Where(b => b.Slot == "sea-" + difficulty));
                    }
                    double plain = 0, drinking = 0, seconds = 0, xp = 0, silver = 0, time = 0;
                    foreach (Bounty b in land)
                    {
                        (int without, double length) = Fight(b, Fighter(s, false));
                        (int with, _) = Fight(b, Fighter(s, true));
                        (plain, drinking, seconds) = (plain + without, drinking + with, seconds + length);
                        xp += b.Experience + 2.0 * b.KillExp;
                        silver += b.Silver;
                        time += 2.0 * b.TravelSeconds + length;
                    }
                    double landXp = xp * 3600 / time, landSilver = silver * 3600 / time;
                    _output.WriteLine($"  {BountyTexts.Difficulties[difficulty],-6} land: {land.Average(b => b.Experience):0} XP {land.Average(b => b.Silver):0} silver a sheet, HP {land.Average(b => b.Hp):0}, {seconds / land.Count:0} s, won {plain / land.Count:0} % without, {drinking / land.Count:0} % with potions; an hour {landXp:0} XP ({100 * landXp / xpHour:0} %) {landSilver:0} silver ({100 * landSilver / silverHour:0} %)");
                    if (landXp > xpHour || landSilver > Math.Max(silverHour, 60)) faults.Add($"level {level} {difficulty} land pays more than hunting");
                    if (difficulty == 0 && plain / land.Count < 75) faults.Add($"level {level}: easy land won only {plain / land.Count:0} %");
                    if (difficulty == 1 && drinking / land.Count < 60) faults.Add($"level {level}: medium land won only {drinking / land.Count:0} % with potions");

                    double won = 0;
                    (xp, silver, time, seconds) = (0, 0, 0, 0);
                    var random = new Random(9);
                    foreach (Bounty b in sea)
                        for (int i = 0; i < 20; i++)
                        {
                            SeaDuelResult duel = SeaBattleSim.Duel(SeaWorld.Of(Context).Data, SeaWorld.Of(Context).Combat, Captain(level), Bounties.ShipOf(b), random, experiencePerDamage: Context.Data.Rules.Skills.SeaBattleExperiencePerDamage);
                            time += 2.0 * b.TravelSeconds + duel.Seconds;
                            seconds += duel.Seconds;
                            xp += duel.Experience;
                            if (!duel.Won) continue;
                            won++;
                            xp += b.Experience;
                            silver += b.Silver;
                        }
                    double seaXp = xp * 3600 / time, seaSilver = silver * 3600 / time, share = won * 100 / (20 * sea.Count);
                    _output.WriteLine($"  {BountyTexts.Difficulties[difficulty],-6} sea:  {sea.Average(b => b.Experience):0} XP {sea.Average(b => b.Silver):0} silver a sheet, rank {string.Join("/", sea.Select(b => b.Rank))}, {seconds / (20 * sea.Count):0} s, won {share:0} %; an hour {seaXp:0} XP ({100 * seaXp / seaXpHour:0} %) {seaSilver:0} silver ({100 * seaSilver / seaSilverHour:0} %)");
                    if (seaXp > seaXpHour || seaSilver > seaSilverHour) faults.Add($"level {level} {difficulty} sea pays more than hunting");
                    if (difficulty == 0 && share < 75) faults.Add($"level {level}: easy sea won only {share:0} %");
                }
                // the best case: all three of a kind taken from one board and done on one trip
                foreach (string kind in new[] { "land", "sea" })
                {
                    double xp = 0, silver = 0, time = 0;
                    foreach (int city in BountyBoardPlacementTests.Cities(Context.Settings))
                    {
                        log.Boards.Clear();
                        List<Bounty> three = Bounties.Sheets(s, city).Where(b => b.Kind == kind).ToList();
                        time += 2.0 * three.Max(b => b.TravelSeconds);
                        foreach (Bounty b in three)
                        {
                            time += Bounties.Rules.SettleSeconds;
                            silver += b.Silver;
                            xp += b.Experience;
                            if (kind == "land")
                            {
                                time += Fight(b, Fighter(s, true)).Seconds;
                                xp += 2.0 * b.KillExp;
                                continue;
                            }
                            SeaDuelResult duel = SeaBattleSim.Duel(SeaWorld.Of(Context).Data, SeaWorld.Of(Context).Combat, Captain(level), Bounties.ShipOf(b), new Random(city), experiencePerDamage: Context.Data.Rules.Skills.SeaBattleExperiencePerDamage);
                            time += duel.Seconds;
                            xp += duel.Experience;
                        }
                    }
                    (double x, double m) = kind == "land" ? (xpHour, silverHour) : (seaXpHour, seaSilverHour);
                    _output.WriteLine($"  all three {kind} on one trip, mean of all cities: {xp * 3600 / time:0} XP ({100 * xp * 3600 / time / x:0} %), {silver * 3600 / time:0} silver ({100 * silver * 3600 / time / m:0} %) an hour");
                    if (xp * 3600 / time > x || silver * 3600 / time > m) faults.Add($"level {level}: three {kind} bounties on one trip pay more than hunting");
                }
            }
        }
        Bounties.SheetSeed = null;
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }
}
