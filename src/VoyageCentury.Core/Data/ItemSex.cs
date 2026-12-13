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
}
