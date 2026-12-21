using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>How a simulated duel ended.</summary>
public enum SeaDuelOutcome
{
    /// <summary>The pirate went down (hull or crew).</summary>
    Sank,
    /// <summary>The pirate turned tail below its flee threshold (the captain holds the waters).</summary>
    DroveOff,
    /// <summary>The captain's ship was sunk.</summary>
    Lost,
    /// <summary>Boarders beat the captain's last healthy sailor.</summary>
    Captured,
    /// <summary>Time ran out.</summary>
    Draw,
}

/// <param name="Experience">Sea Battle experience the captain earned: every hit's hull and sail damage up to what the pirate had
/// left (ClientSession.ApplySeaNpcDamage) and the sinking (GrantSeaSpoils), both scaled by the pirate's HitExperiencePercent.</param>
public readonly record struct SeaDuelResult(SeaDuelOutcome Outcome, int Seconds, int HullLeft, int SailorsLeft, int Boardings, int PirateHullLeft,
    long Experience = 0)
{
    public bool Won => Outcome is SeaDuelOutcome.Sank or SeaDuelOutcome.DroveOff;
}

/// <summary>The captain's side of a simulated duel.</summary>
public sealed class SeaDuelCaptain
{
    public int Hull { get; set; } = 400;
    public int Sailors { get; set; } = 30;
    public int CannonsPerSide { get; set; } = 2;
    public int SeaBattleLevel { get; set; } = 1;
    public int CannonFightLevel { get; set; }
    public CannonDefinition? Cannon { get; set; }
    public AmmunitionDefinition? Ammunition { get; set; }

    /// <summary>A captain on a ship of a ships.json class (warship line; tier 0 = the starter ship) with standard guns of his
    /// grade (Cannon Fight level = max(1, tier)) and round shot.</summary>
    public static SeaDuelCaptain OnClass(SeaData sea, ShipClass ship, int seaBattleLevel)
    {
        int grade = Math.Max(1, ship.Tier);
        return new SeaDuelCaptain
        {
            Hull = ship.Hull,
            Sailors = ship.Sailors,
            CannonsPerSide = Math.Max(1, ship.Cannons / 2),
            SeaBattleLevel = seaBattleLevel,
            CannonFightLevel = ship.Tier == 0 ? 0 : grade,
            Cannon = sea.Cannons.Where(c => c.Grade == grade && c.FireAngle >= 90f && c.ReloadSeconds >= 5f).OrderBy(c => c.Range).FirstOrDefault()
                ?? sea.DefaultCannon,
            Ammunition = sea.DefaultAmmunition,
        };
    }
}

/// <summary>
/// The balance model of sea encounters (docs/sea-combat.md "Balance"): a captain and one NPC ship exchange broadsides at
/// their reload times, both batteries bearing (the AI and the auto fire both turn broadside on), with the server's own
/// formulas (CombatRules.SeaHits / Volley, ship rules, flee threshold, the raiders' boarding rule and crew fight, armed
/// ships' rams). Positions, arcs and steering are left out, so it is the even-handed case of a real fight. Seeded: the
/// same Random gives the same fight.
/// </summary>
public static class SeaBattleSim
{
    /// <param name="deckSeconds">With the boarding deck on (BoardingRules.Enabled): the seconds a boarding holds both ships out of
    /// the gun fight (BoardingRules.SimDeckSeconds); the crews' losses keep the calculated rounds as a stand-in for the deck.</param>
    /// <param name="experiencePerDamage">GameRules Skills.SeaBattleExperiencePerDamage (rules.json; 5 by default).</param>
    public static SeaDuelResult Duel(SeaData sea, SeaCombatData combat, SeaDuelCaptain me, SeaNpcDefinition pirate, Random random, int maxSeconds = 1200,
        int deckSeconds = 0, int experiencePerDamage = 5)
    {
        ShipRules rules = sea.Rules;
        SeaAiRules ai = combat.Ai;
        CannonDefinition myCannon = me.Cannon ?? sea.DefaultCannon;
        AmmunitionDefinition myBall = me.Ammunition ?? sea.DefaultAmmunition;
        CannonDefinition theirCannon = sea.FindCannon(pirate.Cannon) ?? sea.DefaultCannon;
        AmmunitionDefinition theirBall = sea.FindAmmunition(pirate.Ammunition) ?? sea.DefaultAmmunition;
        int hull = me.Hull, sailors = me.Sailors, hullMax = Math.Max(1, me.Hull);
        int theirHull = pirate.Hull, theirSailors = pirate.Sailors, theirSail = pirate.Sail;
        long experience = 0;
        int hitExperience = Math.Max(0, pirate.HitExperiencePercent);
        long Sunk() => experience + (long)pirate.Hull * Math.Max(0, combat.SinkExperiencePercentOfHull) / 100 * Math.Max(0, pirate.ExperiencePercent) / 100
            * hitExperience / 100;
        int flee = pirate.FleePercent >= 0 ? pirate.FleePercent : pirate.Boss ? 0 : ai.FleeHullPercent;
        int myReload = (int)Math.Ceiling(Math.Max(0.5f, myCannon.ReloadSeconds));
        int theirReload = (int)Math.Ceiling(Math.Max(1f, theirCannon.ReloadSeconds));
        int myNext = 2, theirNext = 3, boardNext = 0, ramNext = 0, boardings = 0;
        int hitChance = CombatRules.SeaHitPercent(rules, me.CannonFightLevel, 0);
        for (int t = 0; t <= maxSeconds; t++)
        {
            if (t >= myNext && (sailors > 0 || !rules.GunsNeedHealthyCrew))
            {
                myNext = t + myReload;
                int hits = CombatRules.SeaHits(me.CannonsPerSide, hitChance, random);
                VolleyDamage damage = CombatRules.Volley(hits, myCannon.Attack, myBall, pirate.ArmourHull, pirate.ArmourSail, 100, random);
                if (hits > 0)
                {
                    int counted = Math.Min(damage.Hull, Math.Max(0, theirHull)) + Math.Min(damage.Sail, Math.Max(0, theirSail));
                    experience += (long)counted * experiencePerDamage * hitExperience / 100;
                    theirHull -= damage.Hull;
                    theirSail = Math.Max(0, theirSail - damage.Sail);
                    theirSailors = Math.Max(0, theirSailors - damage.Sailors);
                }
                if (theirHull <= 0 || theirSailors <= 0) return new SeaDuelResult(SeaDuelOutcome.Sank, t, hull, sailors, boardings, Math.Max(0, theirHull), Sunk());
                if (flee > 0 && theirHull * 100 < pirate.Hull * flee) return new SeaDuelResult(SeaDuelOutcome.DroveOff, t, hull, sailors, boardings, theirHull, experience);
            }
            if (t >= theirNext)
            {
                theirNext = t + theirReload;
                int hits = CombatRules.SeaHits(Math.Max(1, pirate.Cannons), pirate.HitPercent, random);
                VolleyDamage damage = CombatRules.Volley(hits, theirCannon.Attack, theirBall, 0, 0, 100, random);
                if (hits > 0)
                {
                    hull -= damage.Hull;
                    sailors = Math.Max(0, sailors - damage.Sailors);
                }
                if (hull <= 0) return new SeaDuelResult(SeaDuelOutcome.Lost, t, 0, sailors, boardings, theirHull, experience);
            }
            if (pirate.Rams && t >= ramNext && t >= 10)
            {
                ramNext = t + Math.Max(1, ai.RamSeconds);
                int ram = Math.Max(5, (int)Math.Round(ai.RamHullPerLevel * Math.Max(1, pirate.Level) * (1f + (pirate.Speed > 0 ? pirate.Speed : 9f) / 10f)));
                hull -= ram;
                sailors = Math.Max(0, sailors - Math.Max(1, ram / 25));
                theirHull -= Math.Max(1, ram / 10);
                if (hull <= 0) return new SeaDuelResult(SeaDuelOutcome.Lost, t, 0, sailors, boardings, theirHull, experience);
            }
            if (pirate.Boards && t >= boardNext && theirSailors > 0
                && theirSailors * 100L >= (long)Math.Max(1, sailors) * Math.Max(100, ai.BoardCrewAdvantagePercent)
                && (t >= ai.BoardAfterSeconds || hull * 100L < (long)hullMax * ai.BoardTargetHullPercent))
            {
                boardNext = t + Math.Max(1, ai.BoardSeconds);
                boardings++;
                (int lostMine, int lostTheirs) = SeaWorld.BoardingFight(theirSailors, sailors, pirate.Rank, me.SeaBattleLevel, ai.BoardingRounds, random);
                sailors -= lostMine;
                theirSailors -= lostTheirs;
                if (sailors <= 0) return new SeaDuelResult(SeaDuelOutcome.Captured, t + deckSeconds, hull, 0, boardings, theirHull, experience);
                // a beaten crew settles as a sinking (BoardingDirectory: the prize of a beaten ship is the sinking's)
                if (theirSailors <= 0) return new SeaDuelResult(SeaDuelOutcome.Sank, t + deckSeconds, hull, sailors, boardings, theirHull, Sunk());
                // both ships lie alongside while the crews fight on deck: no gun fires meanwhile
                if (deckSeconds > 0)
                {
                    t += deckSeconds;
                    myNext = Math.Max(myNext, t + 1);
                    theirNext = Math.Max(theirNext, t + 1);
                    boardNext = Math.Max(boardNext, t + Math.Max(1, ai.BoardSeconds));
                }
            }
        }
        return new SeaDuelResult(SeaDuelOutcome.Draw, maxSeconds, hull, sailors, boardings, theirHull, experience);
    }

    /// <summary>Wins (sank or drove off) out of n seeded duels.</summary>
    public static int Wins(SeaData sea, SeaCombatData combat, SeaDuelCaptain me, Func<SeaNpcDefinition> pirate, int seed, int duels)
    {
        var random = new Random(seed);
        int wins = 0;
        for (int i = 0; i < duels; i++)
        {
            if (Duel(sea, combat, me, pirate(), random).Won) wins++;
        }
        return wins;
    }
}
