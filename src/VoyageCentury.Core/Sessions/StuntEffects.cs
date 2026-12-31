using System.Globalization;
using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// What every level of a special skill (US_*) does on this server, in words, from the same rules and constants the mechanics
/// use (Soldier96 rc6 SKILL-03 follow-up, docs/research/bbo-wiki-crossref-skills.md). The 0.70 hover texts (Suspend.ini) give
/// the stunts' purpose but no numbers ("1 level improvement will enhance the skill's effect"); the Skill Tutor, the skills
/// window, the Command window, the shortcut bar and the Captain's Handbook show these lines beside them. The server sends
/// them with the stunt table (usEffect), so a rule change shows in every tooltip without a client release.
/// </summary>
public static class StuntEffects
{
    /// <summary>The rule sets the effect lines read.</summary>
    public sealed record Inputs(GameRules Game, ShipRules Ship, EncounterRules Encounters, int SuccessPercentPerLevel);

    /// <summary>One special skill: SP cost, cooldown (0 = passive), highest level, and the effect of each level (index 0 = level 1).</summary>
    public sealed record Info(string Key, string Skill, int SpCost, int CooldownSeconds, int MaxLevel, IReadOnlyList<string> Levels);

    public static Info? For(string key, Inputs rules)
    {
        UniqueSkillDefinition? definition = ClientSession.UniqueSkills.FirstOrDefault(d => d.Key == key);
        if (definition == null) return null;
        int max = ClientSession.StuntLevelCap(rules.Game.Skills, key);
        var levels = new List<string>();
        for (int level = 1; level <= max; level++) levels.Add(Effect(key, level, rules));
        return new Info(key, definition.Skill, definition.SpCost, definition.CooldownSeconds, max, levels);
    }

    public static IEnumerable<Info> All(Inputs rules)
        => ClientSession.UniqueSkills.Select(d => For(d.Key, rules)).OfType<Info>();

    /// <summary>A number as the tooltips write it (invariant culture: "4.8", not the server machine's "4,8").</summary>
    private static string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static int Wait(string key, int level) => ClientSession.UniqueSkills.First(d => d.Key == key).CooldownAt(level);

    /// <summary>The effect of one level in a short line ("" when the stunt has no level-dependent effect we know of).</summary>
    public static string Effect(string key, int level, Inputs rules)
    {
        CombatRuleSet combat = rules.Game.Combat;
        CharacterRules body = rules.Game.Character;
        ShipRules ship = rules.Ship;
        int debuff = Math.Min(90, combat.DebuffPercentPerLevel * level);
        int buff = combat.BuffPercentPerLevel * level;
        int passive = combat.PassiveChancePercentPerLevel * level;
        int stunt = combat.StuntSeconds;
        return key switch
        {
            // ---- sword, falchion, axe, gun
            "US_SWORD1" => $"one ordinary blow; the target's hit rate -{debuff}% for {stunt} s",
            "US_SWORD2" => $"{passive}% chance that a sword blow is a Critical Stab ({combat.CriticalDamagePercent}% damage)",
            "US_SWORD3" => $"attack +{combat.LaunchStabGain(level, false)}% for {stunt} s; attacks {combat.LaunchStabSlowPercent}% slower meanwhile (with Enhanced Launch Stab: attack +{combat.LaunchStabGain(level, true)}%, not slower)",
            "US_SWORD4" => $"{combat.SwordDanceHits} blows at once, each an ordinary attack",
            "US_FALCHION1" => $"one ordinary blow; the target's defence -{debuff}% for {stunt} s",
            "US_FALCHION2" => $"{passive}% chance of a second falchion blow at {combat.SecondHitPercent}% damage",
            "US_FALCHION3" => $"attacks {combat.FurySlashSpeedPercent}% faster, hit rating +{buff}, own defence -{debuff}% for {stunt} s",
            "US_FALCHION4" => $"for {stunt} s every blow taken is struck back at {combat.CounterDamagePercent}% damage (no experience)",
            "US_AXE1" => $"one ordinary blow; the target's dodge -{debuff}% for {stunt} s",
            "US_AXE2" => $"{passive}% chance to block a blow with an axe: it does {combat.BlockDamagePercent}% damage",
            "US_AXE3" => $"for {stunt} s the axe's defence penalty is gone{(level > 1 ? $" and defence +{combat.DefensiveStanceDefencePerLevel * (level - 1)}" : "")}; moving ends it",
            "US_AXE4" => $"one blow at {combat.RageOfGodPercent}% damage that ignores defence",
            "US_SHOT1" => $"one ordinary shot; the target cannot move for {Num(ClientSession.WoundingHoldFor(level, 0))} s",
            "US_SHOT2" => $"{passive}% chance of a second shot at {combat.SecondHitPercent}% damage",
            "US_SHOT3" => $"one aimed shot at {100 + combat.SnipingBonusPercentPerLevel * level}% damage",
            "US_SHOT4" => $"every shot hits for {combat.HolyGunSeconds} s (no Rapid Fire meanwhile); moving ends it",
            // ---- bare hands and the stamina / practice passives
            "US_HAND1" or "US_LUMBER1" or "US_MINING1" or "US_PLANTING1" => $"load +{body.LoadPerPracticeStuntLevel * level}",
            "US_HAND2" => $"defence +{combat.DefencePromotionPercentPerLevel * level}%",
            "US_HAND3" => $"HP recovery +{25 * level}%",
            "US_LUMBER3" or "US_MINING3" or "US_HALIEUTICS1" or "US_ALCHEMY1" or "US_SEWING1" or "US_FOUNDRY1" or "US_SHIPBUILDING1"
                => $"max SP +{body.SpPerSpiritStuntLevel * level}",
            // ---- gathering
            "US_LUMBER2" => $"logs up to level {level} can be felled",
            "US_MINING2" => $"ores up to level {level} can be mined",
            "US_PLANTING2" => $"crops up to level {level} can be planted",
            "US_PLANTING3" => $"harvests up to {1 + level} ripe plants within {Num(ClientSession.HarvestingRadius)} m at once",
            "US_HALIEUTICS2" => $"ship load +{20 * level}",
            "US_HALIEUTICS3" => $"{5 * level}% of casts do not wear the fishing net",
            // ---- crafting
            "US_ALCHEMY2" => $"alchemy success +{rules.SuccessPercentPerLevel * level}%",
            "US_SHIPBUILDING2" => $"ship building success +{rules.SuccessPercentPerLevel * level}%",
            "US_ALCHEMY3" => $"lasting potions on yourself work {10 * level}% more",
            "US_ALCHEMY4" => $"uses one alchemy poison: {ClientSession.PoisonTicks} blows of (5 + Alchemy level / 2) x {level} every {ClientSession.PoisonTickMilliseconds / 1000} s to every enemy within {Num(ClientSession.PoisonRadius)} m of the target",
            "US_SEWING2" => $"{5 * level}% of the wear on clothes and hats is spared",
            "US_FOUNDRY2" => $"{5 * level}% of the wear on weapons is spared",
            "US_SEWING3" => $"clothes and hats like new, again after {Wait(key, level)} s",
            "US_FOUNDRY3" => $"all weapons like new, again after {Wait(key, level)} s",
            "US_SEWING4" => "takes a worn outfit or hat apart into half its materials",
            "US_FOUNDRY4" => $"{20 + 5 * level}% chance to stun the target for 3 s",
            "US_SHIPBUILDING3" => $"the hull mends {Num(level * ClientSession.CombatRepairPermillePerLevel / 10.0)}% every 2 s for 20 s, under way",
            "US_SHIPBUILDING4" => $"in a boarding fight the hull mends {Num(ClientSession.UrgentRepairPermille(level) / 10.0)}% a second for {ClientSession.UrgentRepairSeconds} s",
            // ---- trade and medicine
            "US_TRADE" => $"goods up to level {level} can be bought",
            "US_NEGOTIATE" => $"pirates ask {Math.Min(rules.Encounters.MaxNegotiationPercent, rules.Encounters.NegotiationPercentPerLevel * level)}% less silver",
            "US_STALL" => $"your booth sells and buys {ClientSession.StallBaseLimit + level} kinds of articles",
            "US_HEAL" => $"lasting potions restore {body.PotionPerSecond + body.PotionPerHealingLevel * level} HP/SP a second",
            "US_TOXIC" => $"the Poison stunt strikes {ClientSession.PoisonTicksFor(level)} times; a cure wards off poison for {ClientSession.AntidoteWardSecondsPerLevel * level} s",
            "US_EXCITE" => $"Incitantia last {ClientSession.BloodRageSecondsPerLevel * level} s longer",
            // ---- sailing and sea battle
            "US_ATTACK" => $"for {30 + 5 * level} s: cannon damage {ship.GuardDamagePercent}%, hull damage taken {ship.GuardHullTakenPercent}%, slowest speed",
            "US_CHASE" => $"for {10 + 2 * level} s: speed x{Num(ship.PursuitSpeedFactor)} towards the target, hit rate -{ship.PursuitHitPenalty}, hull damage taken {ship.PursuitHullTakenPercent}%",
            "US_SPEEDUP" => $"for {10 + 2 * level} s: speed x{Num(ship.FullSpeedFactor)}, no cannon fire; only while the sails are below {ship.FullSpeedSailPercent}%",
            "US_CANNON" => $"cannon accuracy +{ship.HitPercentPerCannonFightLevel * level}; cannons up to grade {level}",
            "US_BUMP" => $"ram damage +{10 * (level - 1)}%; rams up to level {level}",
            "US_HOOK" => $"boarding strength +{10 * level}; grappling hooks up to level {level}",
            _ => "",
        };
    }
}
