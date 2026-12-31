using System.Text.Json;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>
/// What a quest silently demands (owner, round 1229: "the quest text and tracker must say so"): a foe a captain of the level it is
/// offered at does not beat alone, or a better ship than the first. Measured by the fight simulators and written by QuestAuditTests
/// (VCO_WRITE_QUEST_AUDIT=1) to data/game/quest-advice.json; said on the offer and in the Voyage Log while it holds.
/// </summary>
public sealed class QuestAdvice
{
    /// <summary>The hardest foe of the quest; empty = none worth a word.</summary>
    public string Foe { get; set; } = "";
    public int FoeLevel { get; set; }
    /// <summary>Weapon skill from which a captain alone wins half the fights, in the best gear of that level; 0 = never.</summary>
    public int Alone { get; set; }
    /// <summary>Weapon skill from which a captain with four companions, all in gear ten levels older, wins half the fights; 0 = at the quest's own level, 121 = never.</summary>
    public int Party { get; set; }
    /// <summary>Where Party is not 0: the weapon skill from which four companions, one who takes the blows and one who heals among them, in gear ten
    /// levels older and with the potions for a great instance win nine fights in ten with him; 0 = at the quest's own level, 121 = never.</summary>
    public int Mixed { get; set; }
    /// <summary>The first warship level that beats its ships half the time; 0 = the first ship does, -1 = none does alone.</summary>
    public int Ship { get; set; }
    /// <summary>What the quest costs, fee and bought goods together, when that is far more than the start and its line have paid; 0 = not said.</summary>
    public long Silver { get; set; }
    /// <summary>An article wanted that takes a gathering or craft rank nothing before the quest asks for; empty = none.</summary>
    public string Article { get; set; } = "";
    public string Skill { get; set; } = "";
    public int SkillLevel { get; set; }

    public const string FileName = "quest-advice.json";
    private static readonly Dictionary<string, IReadOnlyDictionary<int, QuestAdvice>> Loaded = [];

    public static IReadOnlyDictionary<int, QuestAdvice> For(EmulatorSettings settings)
    {
        string path = settings.Resolve(Path.Combine("data", "game", FileName));
        lock (Loaded)
        {
            if (Loaded.TryGetValue(path, out var known)) return known;
            return Loaded[path] = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<int, QuestAdvice>>(File.ReadAllText(path), EmulatorSettings.Json) ?? [] : [];
        }
    }
}
