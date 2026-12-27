namespace VoyageCentury.Core.Data;

/// <summary>
/// First names of the bots and whom they fit: the simulated captains (Population/BotPopulation), the loopback players
/// (OpenVCO.Bots Persona) and the hosted "bot..." characters (data/game/bots.json) all draw from this table, half women and
/// half men. A bot with a name of an operator's own is not in it (null): his looks decide.
/// </summary>
public static class BotNames
{
    public static readonly string[] Women =
    [
        "Alma", "Anna", "Astrid", "Beatriz", "Bianca", "Carmen", "Cecilia", "Chiara", "Dora", "Elena", "Freya", "Greta", "Helena",
        "Ines", "Ingrid", "Isabel", "Juana", "Leila", "Leonor", "Lucia", "Margit", "Mariana", "Nadia", "Olga", "Rosa", "Selma",
        "Sofia", "Teresa", "Yara",
    ];

    public static readonly string[] Men =
    [
        "Anders", "Aurel", "Bruno", "Cosimo", "Dario", "Diego", "Erik", "Felipe", "Gaspar", "Hendrik", "Henri", "Henrik", "Iker",
        "Jakob", "Joao", "Lorenzo", "Luis", "Marco", "Matteo", "Nuno", "Pablo", "Pieter", "Rafael", "Rui", "Sven", "Tomas",
        "Vasco", "Willem",
    ];

    private static readonly Dictionary<string, bool> Known = Women.Select(name => (name, true)).Concat(Men.Select(name => (name, false)))
        .ToDictionary(pair => pair.name, pair => pair.Item2, StringComparer.OrdinalIgnoreCase);

    /// <summary>True for a woman's name, false for a man's, null for a name outside the table. The first name may carry the
    /// hosted bots' prefix, a surname, a number or the loopback players' filling x: "botAnna8", "HelenaLund", "Marcoxx".</summary>
    public static bool? IsWoman(string name)
    {
        if (name.Length > 3 && name.StartsWith("bot", StringComparison.Ordinal) && char.IsUpper(name[3])) name = name[3..];
        int end = 1;
        while (end < name.Length && char.IsLower(name[end])) end++;
        return name.Length == 0 ? null
            : Known.TryGetValue(name[..end], out bool woman) || Known.TryGetValue(name[..end].TrimEnd('x'), out woman) ? woman : null;
    }
}
