using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>What an arena bot is measured by on land: the health of the player it is made for, the skill of the weapon he holds
/// and his Medicine, and his profession level when he has chosen one (it gives health; 0 = none) (ArenaDirectory.Bots).</summary>
public sealed record FighterMark(int MaxHp, int WeaponSkill, int Medicine, int Profession);

/// <summary>
/// Fair land fighters (players' report 2026-12-24, ARENA-01: a rival of the same total level had 140 health against the
/// player's 388, because the total level counts trades and seamanship as well). The grown character keeps its total level;
/// the points between its fighting skills and its other skills are shared out anew, and its weapon follows its skill.
/// </summary>
public sealed partial class ActivitySimulator
{
    /// <summary>How far a land fighter's health and weapon skill may lie from the player's, either way.</summary>
    public const double FighterBand = 0.2;

    public void ShapeFighter(PopulationBot bot, CharacterRecord record, FighterMark mark, Random random)
    {
        const string hand = "SKILL_HAND", medicine = "SKILL_LEECHCRAFT";
        int total = _progress.TotalLevel(record);
        string main = MainWeaponSkill(bot, record);
        // drawn a little inside the band: whole levels are rounded
        double Vary() => 1 + (random.NextDouble() * 2 - 1) * FighterBand * 0.75;
        void Set(string key, double level)
        {
            // a skill above the first cap is a promoted one, as the player's is
            if (level > _progress.Rules.PhaseOneCap) record.AdvancedSkills.Add(key);
            int wanted = Math.Clamp((int)Math.Round(level), 1, _progress.Cap(record, key));
            if (_progress.SkillLevel(record, key) == wanted) return;
            _progress.SetSkillLevel(record, key, wanted);
            record.SkillExperience.Remove(key);
        }

        Set(main, mark.WeaponSkill * Vary());
        // a second weapon or a better healing hand would be a hidden advantage; a lower one is left as it grew
        foreach (string other in ArenaDirectory.LandCombatSkills.Where(key => key != main && key != hand))
        {
            int most = Math.Max(1, other == medicine ? mark.Medicine : mark.WeaponSkill);
            if (_progress.SkillLevel(record, other) > most) Set(other, most);
        }

        RearmFighter(bot, record, main, random);
        if (mark.Profession > 0)
        {
            if (record.WorkRoute == 0) record.WorkRoute = 1;
            record.VocationExp = _progress.Vocation.TotalAt(Math.Min(_progress.Vocation.MaxLevel, mark.Profession));
        }
        else record.WorkRoute = 0; // its profession's health alone could exceed that of a player without one
        WearOwnProfession(record);
        CharacterRules body = Data.Rules.Character;
        Set(hand, (mark.MaxHp * Vary() - body.BaseHp - GearHp(record) - ProfessionHp(record)) / Math.Max(1, body.HpPerBareHandedLevel));

        // the total level stays what was ordered: the other skills give or take the difference
        List<string> rest = _progress.SkillKeys(record).Where(key => !ArenaDirectory.LandCombatSkills.Contains(key) && _progress.SkillLevel(record, key) > 0).ToList();
        for (int over = _progress.TotalLevel(record) - total; over > 0; over--)
        {
            if (rest.Where(key => _progress.SkillLevel(record, key) > 1).MaxBy(key => _progress.SkillLevel(record, key)) is not { } highest) break;
            Set(highest, _progress.SkillLevel(record, highest) - 1);
        }
        for (int under = total - _progress.TotalLevel(record); under > 0; under--)
        {
            if (rest.Where(key => _progress.SkillLevel(record, key) < _progress.Cap(record, key)).MinBy(key => _progress.SkillLevel(record, key)) is not { } lowest) break;
            Set(lowest, _progress.SkillLevel(record, lowest) + 1);
        }
    }

    /// <summary>A weapon and clothes its changed skills allow, from the shops and with its own silver as while it grew; a weapon that has
    /// become too good for it goes back for the best shop weapon of its level.</summary>
    private void RearmFighter(PopulationBot bot, CharacterRecord record, string main, Random random)
    {
        int level = _progress.SkillLevel(record, main);
        bool quiet = Quiet;
        Quiet = true; // no auction lots for a throwaway character
        try
        {
            if (_progress.WornWeapon(record) is not { } worn || ItemCatalog.Text(worn, "NeedSkill") != main || !MayWear(record, worn))
            {
                Weapon? fitting = _world.Weapons.Where(w => w.Skill == main && w.Level <= Math.Max(1, level)).OrderByDescending(w => w.Attack).ThenBy(w => w.Price).FirstOrDefault();
                if (fitting != null) SellOff(record, _progress.Wear(record, fitting.Item));
            }
            else if (NextWeapon(bot, record, random) is { } better) BuyAndWear(bot, record, better, bot.Clock);
        }
        finally
        {
            Quiet = quiet;
        }
    }

    /// <summary>Health of the worn gear, as ClientSession.ComputeStats counts it.</summary>
    private static int GearHp(CharacterRecord record)
        => record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn) ? ClientSession.StatGear(worn).Sum(item => Worn(item, "AddMaxHP")) : 0;

    /// <summary>Health of the chosen profession, as ClientSession.ComputeStats counts it.</summary>
    private double ProfessionHp(CharacterRecord record)
        => Data.Research070.Profession(record.WorkRoute) is { } profession
            ? profession.HpPerLevel * Math.Min(_progress.Vocation.MaxLevel, _progress.VocationLevel(record)) : 0;
}
