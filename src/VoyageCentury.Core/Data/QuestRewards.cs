using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The "choose one" quest rewards of 0.70 (NewTask.idres: 740 "Choose one of the following weapons", 747 "1 pig iron weapon for
/// the corresponding profession", 630 / 814 / 850 "one of them", "Any one of the weapons above", and the profession outfit
/// lists 810-878 with a Male and a Female cut for each of the five professions) [high: texts]. The 0.70 client has no
/// reward picker: the task window only lists the options, and the NPC dialogue is the server's. So the server picks, in
/// this order [server rule]:
/// 1. the cut for the character's sex (<see cref="ItemSex"/>; Carol Robe "Corresponding Gender");
/// 2. the article of the character's profession, once one is chosen (WorkRoute): its weapon from the 740 text (Cutlass "suitable
///    for Royal Military Officer", Coutel "for Imperial Guardian and Caribbean Pirate", Gun "for Treasure Hunter and Armed
///    Businessman") [high], its outfit piece (data/game/outfit-professions.csv), and then no other is offered;
/// 3. the weapon of the class the character fights with now (FightingSkill), then of its highest weapon skill;
/// 4. the first option.
/// </summary>
public static class QuestRewards
{
    public static readonly string[] WeaponSkills = ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];

    /// <summary>What the pick looks at: sex, profession name ("" none), worn weapon skill, skill levels, English names.</summary>
    public sealed record Chooser(bool Female, string Profession, string FightingSkill, Func<string, int> SkillLevel, Func<string, string> NameOf);

    /// <summary>The weapon of each profession (WorkRoute 1-5).</summary>
    private static readonly string[] ProfessionWeapons = ["", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_FALCHION", "SKILL_SHOT", "SKILL_SHOT"];

    /// <summary>Weapon class by name for reward articles without Kind / NeedSkill [estimate]: 0.70 English names "Cutlass",
    /// "Giant Sword" (CN 剑), "Coutel"/"Cutely", "Falchion", "Long Blade", "Knife" (CN 刀), "Axe", and "Gun", "Rifle" and the
    /// mistranslated "Spear" (CN 枪 = gun).</summary>
    private static readonly (string Skill, Regex Name)[] WeaponNames =
    [
        ("SKILL_SWORD", new(@"\b(?:Sword|Cutlass)\b", RegexOptions.IgnoreCase)),
        ("SKILL_FALCHION", new(@"\b(?:Falchion|Coutel|Cutely|Blade|Knife|Scimitar|Sabre)\b", RegexOptions.IgnoreCase)),
        ("SKILL_AXE", new(@"\bAxe\b", RegexOptions.IgnoreCase)),
        ("SKILL_SHOT", new(@"\b(?:Gun|Rifle|Spear|Musket)\b", RegexOptions.IgnoreCase)),
    ];

    /// <summary>The rewards a completed quest hands out: all of them, or for a choice quest the fixed ones plus one option.</summary>
    public static List<QuestItem> Granted(QuestDefinition quest, Chooser who, QuestItem? chosen = null)
    {
        if (!quest.RewardChoice || quest.RewardItems.Count < 2) return quest.RewardItems;
        List<QuestItem> granted = Fixed(quest).ToList();
        if ((chosen ?? Choose(ChoiceOf(quest), who)) is { } pick) granted.Add(pick);
        return granted;
    }

    /// <summary>The rewards that need no choice: all of them, or for a choice quest the ones beside the choice.</summary>
    public static IEnumerable<QuestItem> Fixed(QuestDefinition quest)
        => !quest.RewardChoice || quest.RewardItems.Count < 2 ? quest.RewardItems
            : quest.RewardItems.Where(reward => !reward.Choice && quest.RewardItems.Any(other => other.Choice));

    private static List<QuestItem> ChoiceOf(QuestDefinition quest)
        => !quest.RewardChoice || quest.RewardItems.Count < 2 ? []
            : quest.RewardItems.Any(reward => reward.Choice) ? quest.RewardItems.Where(reward => reward.Choice).ToList() : quest.RewardItems;

    /// <summary>The articles this character may choose from: those of the character's sex, or all when none fits; with a profession only
    /// its own outfit pieces, when the choice has one (owner's decision 2026-12-26: nobody is offered what he cannot wear).</summary>
    public static IReadOnlyList<QuestItem> Options(QuestDefinition quest, Chooser who) => Fitting(ChoiceOf(quest), who);

    private static IReadOnlyList<QuestItem> Fitting(IReadOnlyList<QuestItem> options, Chooser who)
    {
        List<QuestItem> fitting = options.Where(option => ItemSex.Fits(SexOf(option.Name, who), who.Female)).ToList();
        if (fitting.Count == 0) fitting = options.ToList();
        int route = ProfessionOutfits.RouteNamed(who.Profession);
        List<QuestItem> own = route == 0 ? [] : fitting.Where(option => ProfessionOutfits.RouteOf(option.Name) == route).ToList();
        return own.Count > 0 ? own : fitting;
    }

    /// <summary>The option the character gets (see the class summary for the order); null for no options.</summary>
    public static QuestItem? Choose(IReadOnlyList<QuestItem> options, Chooser who) => Choose(options, who, out _);

    /// <summary>As above, with the reason: "profession", "skill" or "" (nothing speaks for it, it is only the first).</summary>
    public static QuestItem? Choose(IReadOnlyList<QuestItem> options, Chooser who, out string reason)
    {
        reason = "";
        if (options.Count == 0) return null;
        options = Fitting(options, who);
        if (ProfessionOutfits.RouteNamed(who.Profession) is > 0 and var route
            && (options.FirstOrDefault(option => ProfessionOutfits.RouteOf(option.Name) == route)
                ?? options.FirstOrDefault(option => WeaponSkillOf(option.Name, who.NameOf) == ProfessionWeapons[route])) is { } own)
        {
            reason = "profession";
            return own;
        }
        if (Array.IndexOf(WeaponSkills, who.FightingSkill) >= 0
            && options.FirstOrDefault(option => WeaponSkillOf(option.Name, who.NameOf) == who.FightingSkill) is { } held)
        {
            reason = "skill";
            return held;
        }
        foreach (string skill in WeaponSkills.Where(skill => who.SkillLevel(skill) > 0).OrderByDescending(who.SkillLevel))
        {
            if (options.FirstOrDefault(option => WeaponSkillOf(option.Name, who.NameOf) == skill) is not { } trained) continue;
            reason = "skill";
            return trained;
        }
        return options[0];
    }

    /// <summary>The weapon skill an article trains: NeedSkill when it is one, else the weapon Kind (5-8), else its name.</summary>
    public static string WeaponSkillOf(string item, Func<string, string> nameOf)
    {
        string need = ItemCatalog.Text(item, "NeedSkill");
        if (Array.IndexOf(WeaponSkills, need) >= 0) return need;
        int kind = ItemCatalog.Number(item, "Kind");
        if (kind is >= 5 and <= 8) return WeaponSkills[kind - 5];
        string name = nameOf(item);
        foreach ((string skill, Regex pattern) in WeaponNames)
            if (pattern.IsMatch(name)) return skill;
        return "";
    }

    private static int? SexOf(string item, Chooser who) => ItemCatalog.NeedSex(item) ?? ItemSex.Of(who.NameOf(item));
}
