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

    /// <summary>Sea Battle experience of a won fight (hits and sinking) per rank (index 0 = rank 1) for the warship level that
    /// meets the rank without cargo, made unsinkable so that it wins every fight, on the ladder before its hull and sails came down to BBO's (seacombat.json of 2026-12-20; mean of the
    /// Smuggling, Raiding and Armed ships; docs/research/pirate-ship-hp.md "Fight length and experience").</summary>
    private static readonly int[] ExperienceBefore = [3014, 6267, 11264, 16253, 22627, 28655, 38079, 51088, 67324, 88002, 111085, 126753, 145833];

    [Fact]
    public void Experience_per_fight_stays_where_it_was_when_the_ladder_follows_BBO()
    {
        _output.WriteLine("| Rank | Kind | Hull / sails | Captain | Won % | Seconds (won) | EXP per won fight | Same captain, unsinkable: seconds | Same captain, unsinkable: EXP |");
        _output.WriteLine("|---|---|---|---|---|---|---|---|---|");
        var means = new List<int>();
        foreach (PirateRank r in _combat.Ranks.OrderBy(r => r.Rank))
        {
            double sum = 0;
            // the warship level that meets this rank without cargo (rank = level + 1)
            int tier = Math.Clamp(r.Rank - _combat.Encounters.NoCargoRankAboveShipTier, 0, 9);
            foreach (string kind in new[] { "Smuggling", "Raiding", "Armed" })
            {
                SeaNpcDefinition pirate = Pirate(r.Rank, kind);
                (int won, double seconds, double experience) = Fights(r.Rank, kind, tier, 300 + r.Rank);
                (int topWon, double topSeconds, double topExperience) = Fights(r.Rank, kind, tier, 400 + r.Rank, unsinkable: true);
                Assert.True(topWon > 0, $"rank {r.Rank} {kind}: the unsinkable captain never won");
                sum += topExperience;
                _output.WriteLine($"| {r.Rank} {r.Name} | {kind} | {pirate.Hull:N0} / {pirate.Sail:N0} | warship {tier} | {won} | {seconds:F0} | {experience:N0} | {topSeconds:F0} | {topExperience:N0} |");
            }
            means.Add((int)Math.Round(sum / 3));
        }
        _output.WriteLine("EXP per won fight by rank: [" + string.Join(", ", means) + "]");
        Assert.Equal(_combat.Ranks.Count, ExperienceBefore.Length);
        for (int i = 0; i < means.Count; i++)
        {
            double ratio = means[i] / (double)ExperienceBefore[i];
            _output.WriteLine($"rank {i + 1}: {ratio:P0} of before");
            Assert.True(ratio is >= 0.85 and <= 1.15, $"rank {i + 1}: {means[i]} EXP per won fight, {ExperienceBefore[i]} before ({ratio:P0})");
        }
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
