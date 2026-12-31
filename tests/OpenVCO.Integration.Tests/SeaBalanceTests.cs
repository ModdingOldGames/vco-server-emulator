using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sea-combat balance (docs/sea-combat.md "Balance"): seeded duels of the balance model (SeaBattleSim, the server's own
/// formulas) between a captain and the pirates an encounter gives him, and the firing-arc rule per cannon type.
/// </summary>
public sealed class SeaBalanceTests
{
    private readonly ITestOutputHelper _output;
    private readonly EmulatorSettings _settings;
    private readonly SeaData _sea;
    private readonly SeaCombatData _combat;
    private readonly ShipCatalogData _ships;

    public SeaBalanceTests(ITestOutputHelper output)
    {
        _output = output;
        string root = TestEnvironment.RepositoryRoot;
        _settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        _settings.Admin.AllAccountsAreAdmins = true; // GM / QA commands drive the test
        if (TestEnvironment.ClientPath != null) _settings.ClientPath = TestEnvironment.ClientPath;
        _sea = SeaNpcs.Load(_settings);
        _combat = SeaContent.Load(_settings);
        _ships = ShipCatalog.Load(_settings);
    }

    private ShipClass Warship(int tier) => _ships.FindClass(0, tier) ?? throw new InvalidOperationException($"no warship class of tier {tier}");

    private SeaNpcDefinition Pirate(int rank, string kind) => SeaContent.Pirate(_combat, 1, 0, "Crete", rank, kind, 0f, 0f);

    private int WinPercent(SeaDuelCaptain captain, int rank, string kind, int seed, int duels = 200)
        => 100 * SeaBattleSim.Wins(_sea, _combat, captain, () => Pirate(rank, kind), seed, duels) / duels;

    /// <summary>SEA-07: the first sea tasks count sunk ships, so rank 1 fights to the end; higher ranks still run.</summary>
    [Fact]
    public void Peg_Leg_pirates_never_run_and_a_light_armed_ship_sinks_them()
    {
        SeaDuelCaptain starter = SeaDuelCaptain.OnClass(_sea, Warship(0), seaBattleLevel: 1);
        SeaDuelCaptain rebuilt = SeaDuelCaptain.OnClass(_sea, Warship(1), seaBattleLevel: 1);
        int Sunk(SeaDuelCaptain me, string kind)
        {
            var random = new Random(5);
            return Enumerable.Range(0, 200).Count(_ => SeaBattleSim.Duel(_sea, _combat, me, Pirate(1, kind), random).Outcome == SeaDuelOutcome.Sank) / 2;
        }
        foreach (string kind in new[] { "Smuggling", "Raiding", "Armed" })
        {
            Assert.Equal(0, Pirate(1, kind).FleePercent);
            Assert.Equal(-1, Pirate(2, kind).FleePercent);
            Assert.True(Sunk(rebuilt, kind) >= 95, $"a Light Armed Ship does not sink the Peg Leg {kind} Ship");
        }
        Assert.True(Sunk(starter, "Smuggling") >= 90 && Sunk(starter, "Raiding") >= 90, "the starter ship cannot sink smugglers and raiders");
    }

    [Fact]
    public void A_fresh_captain_on_the_starter_ship_wins_early_encounters()
    {
        SeaDuelCaptain fresh = SeaDuelCaptain.OnClass(_sea, Warship(0), seaBattleLevel: 1);
        // One seeded fight that a new captain wins outright.
        SeaDuelResult first = SeaBattleSim.Duel(_sea, _combat, fresh, Pirate(1, "Raiding"), new Random(2007));
        _output.WriteLine($"seed 2007: {first}");
        Assert.True(first.Won, $"the starter ship lost its first encounter: {first}");
        foreach (string kind in new[] { "Smuggling", "Raiding" })
        {
            int wins = WinPercent(fresh, 1, kind, 7);
            _output.WriteLine($"starter ship vs Peg Leg {kind}: {wins} % won");
            Assert.True(wins >= 70, $"a new captain wins only {wins} % against a Peg Leg {kind} Ship");
        }
    }

    [Fact]
    public void Difficulty_rises_with_rank_and_each_ship_level_handles_the_rank_it_meets()
    {
        SeaDuelCaptain fresh = SeaDuelCaptain.OnClass(_sea, Warship(0), seaBattleLevel: 1);
        int previous = 101;
        for (int rank = 1; rank <= 4; rank++)
        {
            int wins = WinPercent(fresh, rank, "Raiding", 11);
            _output.WriteLine($"starter ship vs rank {rank} raider: {wins} %");
            Assert.True(wins <= previous, $"rank {rank} is easier than rank {rank - 1} for the starter ship");
            previous = wins;
        }
        Assert.True(previous < 20, "a rank-4 raider should be out of a starter ship's reach");

        // Without cargo an encounter is at most one rank above the ship's level (NoCargoRankAboveShipTier): every warship
        // level should hold its own against that rank.
        for (int tier = 0; tier <= 9; tier++)
        {
            int rank = Math.Min(_combat.Ranks.Count, tier + _combat.Encounters.NoCargoRankAboveShipTier);
            SeaDuelCaptain captain = SeaDuelCaptain.OnClass(_sea, Warship(tier), seaBattleLevel: Math.Max(1, tier * 10));
            int raiding = WinPercent(captain, rank, "Raiding", 100 + tier, 100);
            int smuggling = WinPercent(captain, rank, "Smuggling", 200 + tier, 100);
            _output.WriteLine($"warship level {tier} vs rank {rank}: raider {raiding} %, smuggler {smuggling} %");
            Assert.True(raiding >= 50, $"a level-{tier} warship wins only {raiding} % against the rank-{rank} raider it meets");
            Assert.True(smuggling >= 50, $"a level-{tier} warship wins only {smuggling} % against the rank-{rank} smuggler it meets");
        }
    }

    /// <summary>Seeded fights of a rank and kind against a warship of a level (Sea Battle level = 10 x the ship level): the share
    /// won, and the mean length and Sea Battle experience (hits and sinking) of the won fights.</summary>
    /// <param name="unsinkable">The captain's hull made too large to lose: every fight is won, so its experience is the ship's.</param>
    private (int Won, double Seconds, double Experience) Fights(int rank, string kind, int tier, int seed, int duels = 100, bool unsinkable = false)
    {
        SeaDuelCaptain captain = SeaDuelCaptain.OnClass(_sea, Warship(tier), seaBattleLevel: Math.Max(1, tier * 10));
        if (unsinkable) captain.Hull = 10_000_000;
        int perDamage = new GameRules().Skills.SeaBattleExperiencePerDamage;
        var random = new Random(seed);
        int won = 0;
        long seconds = 0, experience = 0;
        for (int i = 0; i < duels; i++)
        {
            SeaDuelResult result = SeaBattleSim.Duel(_sea, _combat, captain, Pirate(rank, kind), random, experiencePerDamage: perDamage);
            if (!result.Won) continue;
            won++;
            seconds += result.Seconds;
            experience += result.Experience;
        }
        return (100 * won / duels, won == 0 ? 0 : (double)seconds / won, won == 0 ? 0 : (double)experience / won);
    }

    /// <summary>One ram: a blow worth her 100 SP on a ship of the level, never the whole fight; and no ram, however big the rammer,
    /// takes more than half of a captain's whole hull.</summary>
    [Fact]
    public void A_ram_is_a_strong_blow_but_sinks_no_whole_ship()
    {
        foreach (ShipClass own in _ships.Classes.Where(c => c.Hull > 0))
        {
            Assert.InRange(CombatRules.RamHull(22f, own.Hull), 1, own.Hull / 5);
            for (int level = 1; level <= 130; level++)
                Assert.InRange(CombatRules.RamOnCaptain(CombatRules.NpcRamHull(13f, 20_000, level), own.Hull), 1, own.Hull / 2);
        }
        // the raiders measured on BBO at ranks 1-3 strike by the plain rule; a big hull of a high rank is held back by her level
        Assert.Equal(CombatRules.RamHull(9f, 1001), CombatRules.NpcRamHull(9f, 1001, 25));
        Assert.True(CombatRules.NpcRamHull(11f, 7085, 75) < CombatRules.RamHull(11f, 7085) / 2);
    }

    /// <summary>Sea Battle experience per minute of fighting per rank (index 0 = rank 1): the warship level that meets the rank
    /// without cargo, made unsinkable so that every fight runs to its end, mean of the Smuggling, Raiding and Armed ships (each
    /// the experience of its won fights over their seconds), on the ladder before its hull and sails came down to BBO's
    /// (seacombat.json of 2026-12-20, before 4a6e693; docs/research/pirate-ship-hp.md "Experience per minute").</summary>
    private static readonly int[] ExperiencePerMinuteBefore = [1979, 6906, 14057, 23733, 36096, 51938, 72530, 101614, 134603, 179878, 180821, 176996, 174813];

    [Fact]
    public void Experience_per_minute_of_fighting_stays_where_it_was_when_the_ladder_follows_BBO()
    {
        _output.WriteLine("| Rank | Kind | Hull / sails | Captain | Won % | Seconds (won) | EXP per won fight | Unsinkable: seconds | Unsinkable: EXP | Unsinkable: EXP / min |");
        _output.WriteLine("|---|---|---|---|---|---|---|---|---|---|");
        var perMinute = new List<int>();
        var perFight = new List<int>();
        foreach (PirateRank r in _combat.Ranks.OrderBy(r => r.Rank))
        {
            double minuteSum = 0, fightSum = 0;
            // the warship level that meets this rank without cargo (rank = level + 1)
            int tier = Math.Clamp(r.Rank - _combat.Encounters.NoCargoRankAboveShipTier, 0, 9);
            foreach (string kind in new[] { "Smuggling", "Raiding", "Armed" })
            {
                SeaNpcDefinition pirate = Pirate(r.Rank, kind);
                (int won, double seconds, double experience) = Fights(r.Rank, kind, tier, 300 + r.Rank);
                (int topWon, double topSeconds, double topExperience) = Fights(r.Rank, kind, tier, 400 + r.Rank, unsinkable: true);
                Assert.True(topWon > 0, $"rank {r.Rank} {kind}: the unsinkable captain never won");
                double minute = topExperience * 60 / Math.Max(1, topSeconds);
                minuteSum += minute;
                fightSum += topExperience;
                _output.WriteLine($"| {r.Rank} {r.Name} | {kind} | {pirate.Hull:N0} / {pirate.Sail:N0} | warship {tier} | {won} | {seconds:F0} | {experience:N0} | {topSeconds:F1} | {topExperience:N0} | {minute:N0} |");
            }
            perMinute.Add((int)Math.Round(minuteSum / 3));
            perFight.Add((int)Math.Round(fightSum / 3));
        }
        _output.WriteLine("EXP per minute of fighting by rank: [" + string.Join(", ", perMinute) + "]");
        _output.WriteLine("EXP per won fight by rank: [" + string.Join(", ", perFight) + "]");
        Assert.Equal(_combat.Ranks.Count, ExperiencePerMinuteBefore.Length);
        var failures = new List<string>();
        for (int i = 0; i < perMinute.Count; i++)
        {
            double ratio = perMinute[i] / (double)ExperiencePerMinuteBefore[i];
            _output.WriteLine($"rank {i + 1}: {perMinute[i]:N0} EXP / min, {ratio:P0} of before");
            if (ratio is < 0.85 or > 1.15) failures.Add($"rank {i + 1}: {perMinute[i]} EXP per minute of fighting, {ExperiencePerMinuteBefore[i]} before ({ratio:P0})");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact]
    public void Raiders_board_only_after_the_guns_and_with_more_men()
    {
        SeaDuelCaptain fresh = SeaDuelCaptain.OnClass(_sea, Warship(0), seaBattleLevel: 1);
        var random = new Random(5);
        for (int i = 0; i < 100; i++)
        {
            SeaDuelResult result = SeaBattleSim.Duel(_sea, _combat, fresh, Pirate(1, "Raiding"), random);
            Assert.NotEqual(SeaDuelOutcome.Captured, result.Outcome);
        }
        // A crew a third larger boards, but not in the first seconds of the fight.
        SeaNpcDefinition crowded = Pirate(1, "Raiding");
        crowded.Sailors = 60;
        crowded.Hull = 100_000;
        SeaDuelResult boarded = SeaBattleSim.Duel(_sea, _combat, fresh, crowded, new Random(9));
        _output.WriteLine($"crowded raider: {boarded}");
        Assert.True(boarded.Boardings > 0, "a raider with twice the crew never boarded");
        Assert.True(boarded.Seconds >= _combat.Ai.BoardAfterSeconds || boarded.Outcome == SeaDuelOutcome.Lost,
            $"boarded after {boarded.Seconds} s (rule: {_combat.Ai.BoardAfterSeconds} s)");
        // with the boarding deck the same fight holds the guns silent for the deck's minute: never shorter
        SeaDuelResult onDeck = SeaBattleSim.Duel(_sea, _combat, fresh, crowded, new Random(9), deckSeconds: new BoardingRules().SimDeckSeconds);
        _output.WriteLine($"crowded raider, deck fights: {onDeck}");
        Assert.True(onDeck.Boardings > 0);
        Assert.True(onDeck.Seconds >= boarded.Seconds, "the deck fight shortened the battle");
    }

    [Fact]
    public void Firing_arcs_follow_the_cannon_type()
    {
        // Research sec2 (17173 ship/05): standard and rapid-fire 90, howitzer 60, buckshot 160 degrees (whole arc, on the beam);
        // the crafted long-range Cannon series (model 2500004; WikiHouse "Remote Cannon") 45.
        // Boss-only cannons (seacombat.json Cannons) are not in that table; a SeaWorld started earlier in this test process
        // adds them to the shared SeaNpcs data, so they are left out here.
        var bossOnly = _combat.Cannons.Select(c => c.Name).ToHashSet();
        foreach (CannonDefinition cannon in _sea.Cannons.Where(c => c.Grade <= 10 && !bossOnly.Contains(c.Name)))
        {
            float expected = (cannon.Model % 10) switch { 5 => 60f, 3 => 160f, 4 => 45f, _ => 90f };
            Assert.True(cannon.FireAngle == expected, $"{cannon.Name} (model {cannon.Model}) has a {cannon.FireAngle} degree arc, research says {expected}");
        }
        // Square abeam to starboard (+90 degrees) bears; 44 degrees off the beam bears with a 90-degree cannon, 50 does not.
        Assert.True(CombatRules.InFiringArc(900, 1, 90f, 0f));
        Assert.True(CombatRules.InFiringArc(900 + 440, 1, 90f, 0f));
        Assert.False(CombatRules.InFiringArc(900 + 500, 1, 90f, 3f));
        Assert.True(CombatRules.InFiringArc(-900 - 440, 0, 90f, 0f));
        // The client's auto fire fires between 45 and 135 degrees off the bow: the same window as a 90-degree cannon.
        for (int bow = 46; bow <= 134; bow++) Assert.True(CombatRules.InFiringArc(bow * 10, 1, 90f, 0f), $"{bow} degrees off the bow");
        // Howitzers are narrower, buckshot wider.
        Assert.False(CombatRules.InFiringArc(900 + 400, 1, 60f, 3f));
        Assert.True(CombatRules.InFiringArc(900 + 750, 1, 160f, 0f));
        Assert.False(CombatRules.InFiringArc(-900, 1, 160f, 3f));
    }
}
