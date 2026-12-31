namespace VoyageCentury.Core.Data;

// Guide tables about the pack animals (docs/guides/pack-animals.md).
public static partial class GuideTables
{
    [GuideTable("pack-keepers")]
    private static string PackKeepers(Context context, string args)
        => Table(["City", "Stable Keeper", "Scene"], PackAnimalCatalog.For(context.Settings).Keepers.Where(k => context.Data.Npcs.ContainsKey(k.Id))
            .Select(k => (IReadOnlyList<object?>)new object?[] { k.City, SocietyNpc(context, k.Id, context.Data.Npcs[k.Id].Name), SocietyScene(context, k.Scene) }));

    [GuideTable("pack-animals")]
    private static string PackAnimals(Context context, string args)
        => Table(["Animal", "Price", "Skill level", "Places", "Load", "Best sewn packs"], PackAnimalCatalog.For(context.Settings).Animals
            .Select(a => (IReadOnlyList<object?>)new object?[] { a.Name, a.Price.ToString("N0"), a.Skill, a.Slots, a.Load, PackGradeNames[a.MaxGrade - 1] }));

    [GuideTable("pack-pieces")]
    private static string PackPieces(Context context, string args)
        => Table(["Pack", "Places", "Load"], PackAnimalCatalog.For(context.Settings).Packs
            .Select(p => (IReadOnlyList<object?>)new object?[] { $"[[item:{p.Key}|{context.Name(p.Key)}]]", p.Slots == 0 ? "-" : "+" + p.Slots, p.Load == 0 ? "-" : "+" + p.Load }));

    [GuideTable("pack-finds")]
    private static string PackFinds(Context context, string args)
        => Table(["Found on", "Scene", "Chance"], PackAnimalCatalog.For(context.Settings).Drops
            .Select(d => (IReadOnlyList<object?>)new object?[] { d.Monster, SocietyScene(context, d.Scene), d.ChancePercent + " %" }));

    private static readonly string[] PackGradeNames = ["Simple", "Sturdy", "Caravan"];
}
