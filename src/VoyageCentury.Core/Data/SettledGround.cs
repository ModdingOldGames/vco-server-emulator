using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Which city- and dock-numbered scenes are settled towns (owner decision 2026-12-21, docs/city-life.md "Settled ground"):
/// townsfolk (TownLife) and guard patrols (CityGuards) only there, and there only outside the monster zones (MonsterZones).
/// A settled town is a city or dock of the scene list (not an island, a suburb, a bandit camp or a beach: Lemnos Isle, Sardinia,
/// Corsica and Crete Bandit Camps, Sicily Beach, Hurricane Island Beach ...) with at least <see cref="Npcs"/> NPCs standing
/// outside every monster zone.
/// </summary>
public static class SettledGround
{
    /// <summary>NPCs a town needs clear of every monster zone.</summary>
    public const int Npcs = 3;

    public static bool IsTown(EmulatorSettings settings, int scene, IEnumerable<NpcDefinition> npcs, IReadOnlyCollection<MonsterZones.Zone> zones)
    {
        if (GeneratedContent.SceneSummaries(settings).TryGetValue(scene, out GeneratedContent.SceneSummary? summary) && summary.Kind.Length > 0)
        {
            if (summary.Kind is not ("city" or "dock")) return false;
            if (summary.Name.Contains("Beach", StringComparison.OrdinalIgnoreCase) || summary.Name.Contains("Camp", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return npcs.Count(npc => npc.Scene == scene && npc.Hidden.Length == 0 && npc.Event.Length == 0 && !MonsterZones.Covers(zones, npc.X, npc.Z)) >= Npcs;
    }
}
