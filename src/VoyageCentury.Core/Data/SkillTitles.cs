namespace VoyageCentury.Core.Data;

/// <summary>
/// The Skill Tutor's title ladder (Title tab): five titles per skill, one for each milestone of
/// <see cref="SkillRules.TitleFees"/> (skill Lv 11 / 31 / 51 / 71 / 91), applied for in order.
/// Names: the 0.70 client's title strings, namelist.idres IDName00006582-6750 (17 skills x 5, even ids) [client];
/// the order and levels from StrategyWiki "Voyage Century/Skills" (2009-11, IGG English) [high], which names the same
/// titles. Three slots of the 0.70 table hold no English string: tier 1 of Foundry / Alchemy / Sewing (the client has
/// them as IDName00004961-4963 "Blacksmith", "Alchemist", "Tailor"), Axe tier 4 ("Gladiator", IDName00005121) and Sword
/// tier 4, which only the wiki names ("Sword Master" [high]). Voyage tier 5 is "Navigator" in the 0.70 table
/// (IDName00006680); the wiki says "Great Navigator".
/// </summary>
public static class SkillTitles
{
    private static readonly Dictionary<string, string[]> Ladder = new()
    {
        ["SKILL_SEABATTLE"] = ["Challenger", "Guardian", "Chastener", "Exterminator", "Law Executor"],
        ["SKILL_HAND"] = ["Boxer", "Martial Performer", "Wrestler", "Martial Artist", "Martial Tao Master"],
        ["SKILL_SPEECHCRAFT"] = ["Merchant", "Profiteer", "Merchant Prince", "Tycoon", "Sea Trading King"],
        ["SKILL_NAVIGATE"] = ["Wanderer", "Discoverer", "Explorer", "Adventurer", "Navigator"],
        ["SKILL_FALCHION"] = ["Falchion Warrior", "Swift Falchion Warrior", "Falchion Man", "Falchion Master", "Heaven Falchion"],
        ["SKILL_SWORD"] = ["Sword Fighter", "Sword Scholar", "Swordsman", "Sword Master", "Sword Saint"],
        ["SKILL_AXE"] = ["Butcher", "Executioner", "Barbarian", "Gladiator", "Mad Warrior"],
        ["SKILL_SHOT"] = ["Musketeer", "Proficient Gunman", "First Class Gunman", "Sniper", "Accurate Shooter"],
        ["SKILL_LEECHCRAFT"] = ["Intern Paramedic", "Paramedic", "Doctor", "Doctor in Charge", "Sage"],
        ["SKILL_MINING"] = ["Miner", "Professional Miner", "Mining Specialist", "Mining Master", "Mining Great Master"],
        ["SKILL_LUMBER"] = ["Logger", "Professional Logger", "Felling Specialist", "Felling Master", "Felling Great Master"],
        ["SKILL_HALIEUTICS"] = ["Fisherman", "Professional Fisherman", "Capture Specialist", "Capture Master", "Capture Great Master"],
        ["SKILL_PLANTING"] = ["Farmer", "Professional Farmer", "Planting Specialist", "Planting Master", "Planting Great Master"],
        ["SKILL_FOUNDRY"] = ["Blacksmith", "Professional Blacksmith", "Forging Specialist", "Forging Master", "Forging Great Master"],
        ["SKILL_ALCHEMY"] = ["Alchemist", "Professional Alchemist", "Alchemy Specialist", "Alchemy Master", "Alchemy Great Master"],
        ["SKILL_SHIPBUILDING"] = ["Shipbuilder", "Professional Shipbuilder", "Shipbuilding Specialist", "Shipbuilding Master", "Shipbuilding Great Master"],
        ["SKILL_SEWING"] = ["Tailor", "Professional Tailor", "Sewing Specialist", "Sewing Master", "Sewing Great Master"],
    };

    /// <summary>The skills that have titles, in the tutor's order.</summary>
    public static IEnumerable<string> Skills => Ladder.Keys;

    /// <summary>The titles of a skill from the lowest milestone up (empty for a skill without titles).</summary>
    public static IReadOnlyList<string> Of(string skill) => Ladder.TryGetValue(skill, out string[]? titles) ? titles : [];
}
