namespace VoyageCentury.Core.Data;

// Guide tables about the companies' ships (docs/guides/company-ships.md).
public static partial class GuideTables
{
    /// <summary>The five grades: what each one asks for and gives, the same in every company.</summary>
    [GuideTable("company-ship-grades")]
    private static string CompanyShipGrades(Context context, string args)
        => Table(["Ship grade", "Rank", "Silver", "Timber level", "Metal level", "Pieces of each", "Ship level", "Main attribute"],
            CompanyShipBook.For(context.Settings).Grades.SelectMany(grade => grade.Materials.OrderBy(m => m.Key).Select((material, i) => i == 0
                ? new object?[] { RomanNumeral(grade.Grade), grade.Rank, grade.Silver, material.Key, material.Key, material.Value, grade.Tier, grade.Attribute }
                : ["", "", "", material.Key, material.Key, material.Value, "", ""])));

    /// <summary>The five ships of a company (args: its key), as they come from the shipwright, and the skills they ask for.</summary>
    [GuideTable("company-ships")]
    private static string CompanyShips(Context context, string args)
    {
        CompanyShipBook book = CompanyShipBook.For(context.Settings);
        if (book.Line(args.Trim()) is not { } line || CompanyBook.For(context.Settings).Find(line.Company) is not { } company) return "";
        FleetRules rules = context.Ships.Rules;
        return Table(["Ship grade", "Hull", "Sails", "Load", "Cannons", "Sailors", "Skills"], book.Grades.Select(grade =>
        {
            ShipDefinition type = book.TypeOf(context.Ships, line, grade.Grade);
            int up = grade.Attribute - 1, fight = line.Kind == ShipRebuildRules.Battle ? up : 0, structure = line.Kind == ShipRebuildRules.Merchant ? up : 0, move = line.Kind == ShipRebuildRules.Adventure ? up : 0;
            bool voyage = company.MainSkill == "SKILL_NAVIGATE";
            var skills = new List<string> { $"{context.Name(company.MainSkill)} {(voyage ? Math.Max(grade.MainSkill, grade.Voyage) : grade.MainSkill)}" };
            if (!voyage) skills.Add($"{context.Name("SKILL_NAVIGATE")} {grade.Voyage}");
            if (type.SecondSkillKey != company.MainSkill) skills.Add($"{context.Name(type.SecondSkillKey)} {type.SecondSkill}");
            return new object?[]
            {
                RomanNumeral(grade.Grade), type.Hull + rules.WeaponHull * fight + rules.StructureHull * structure, type.Sail + rules.ManeuverSail * move + rules.WeaponSail * fight,
                type.Load + rules.StructureLoad * structure, type.Cannons, type.Sailors, string.Join(", ", skills),
            };
        }));
    }

    private static string RomanNumeral(int grade) => grade switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => "V" };
}
