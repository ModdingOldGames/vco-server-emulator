using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Male and female cuts of the 0.70 outfits. The goods tables carry no sex field; the English namelist name says whom the
/// cut is for, anywhere in the name: "Male Battling Hat", "High-Level Female Officer Uniform", "European Male Casual Dress",
/// "Refined Female Ares Helmet" (352 namelist articles, 211 of them ItemType-10 gear). The twins have the same stats and
/// often the same WearModel / WearModelF pair (IDName00000504 "Male Sail-controller Hat" 4000193 for both), so only the
/// name keeps a man out of a female cut [high: names; the rule is the server's reading]. Used for NeedSex in ItemCatalog
/// (ClientSession.MayWear), the population simulator's gear shopping and the "choose one" quest rewards.
/// </summary>
public static class ItemSex
{
    /// <summary>NeedSex values: 0 a male cut, 1 a female cut (absent: both sexes).</summary>
    public const int Male = 0, Female = 1;

    private static readonly Regex FemaleWord = new(@"\bFemale\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex MaleWord = new(@"\bMale\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The sex an English article name is cut for: <see cref="Female"/>, <see cref="Male"/>, or null for both.</summary>
    public static int? Of(string englishName)
        => FemaleWord.IsMatch(englishName) ? Female : MaleWord.IsMatch(englishName) ? Male : null;

    /// <summary>True when a character of this sex may wear an article that needs <paramref name="needSex"/> (null: anyone).</summary>
    public static bool Fits(int? needSex, bool female) => needSex == null || needSex == (female ? Female : Male);

    /// <summary>The same article in the cut of the other sex, when this one does not fit a character of this sex; null when it
    /// fits or has no twin. The twin has the same stats and the same name but for the sex, or the same pair of models ("Male
    /// Battling Hat", "Female Battle Hat"); of several the one with the nearest key.</summary>
    public static string? OtherCut(string item, bool female, Func<string, string> nameOf)
    {
        if (ItemCatalog.NeedSex(item) is not { } sex || Fits(sex, female)) return null;
        string Plain(string key) => string.Join(' ', FemaleWord.Replace(MaleWord.Replace(nameOf(key), " "), " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        static long Number(string key) => long.TryParse(new string(key.Where(char.IsAsciiDigit).ToArray()), out long number) ? number : 0;
        string name = Plain(item);
        return ItemCatalog.Names.Where(key => ItemCatalog.NeedSex(key) is { } other && other != sex && ItemCatalog.Text(key, "NeedSkill") == ItemCatalog.Text(item, "NeedSkill")
                && Stats.All(stat => ItemCatalog.Number(key, stat) == ItemCatalog.Number(item, stat)))
            .Select(key => (Key: key, Named: string.Equals(Plain(key), name, StringComparison.OrdinalIgnoreCase)))
            .Where(twin => twin.Named || Models.All(model => ItemCatalog.Number(twin.Key, model) == ItemCatalog.Number(item, model)))
            .OrderByDescending(twin => twin.Named).ThenBy(twin => Math.Abs(Number(twin.Key) - Number(item))).ThenBy(twin => twin.Key, StringComparer.Ordinal)
            .Select(twin => twin.Key).FirstOrDefault();
    }

    private static readonly string[] Stats = ["Kind", "ItemType", "Level", "NeedSkillLevel", "AddDF"], Models = ["WearModel", "WearModelF", "WearColor"];
}
