using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Population;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Which soldier guards a city (CityGuards: gates, town posts, patrols and suburbs alike). A city BBO shows guards in keeps
/// the look most of its posts have (generated/guards.json) [bbo-live]; every other city takes the soldier of its culture
/// (PvpRules.GuardModelByCulture) [picked by eye from the 0.70 models, docs/research/town-guards.md "Looks"]. The culture is
/// the one the townsfolk live by: town-chatter.json "Cities".
/// </summary>
public sealed class GuardLooks
{
    private readonly PvpRules _rules;
    private readonly TownLife.Chatter _chatter;
    private readonly Dictionary<int, string> _cities;
    private readonly Dictionary<int, int> _posted;

    public GuardLooks(EmulatorSettings settings, PvpRules rules, IEnumerable<CityGuards.Post> posts)
    {
        _rules = rules;
        _chatter = TownLife.Load(settings.Resolve(Path.Combine("data", "game", "town-chatter.json")));
        _cities = GeneratedContent.SceneSummaries(settings).Values.Where(s => s.Place.Length > 0 && s.Kind != "ocean")
            .GroupBy(s => s.Id / 1000).ToDictionary(g => g.Key, g => g.OrderBy(s => s.Id).First().Place);
        _posted = posts.Where(p => p.Model > 0).GroupBy(p => p.Scene / 1000)
            .ToDictionary(g => g.Key, g => g.GroupBy(p => p.Model).OrderByDescending(m => m.Count()).ThenBy(m => m.Key).First().Key);
    }

    /// <summary>The culture key of a scene group's city; "" where the table has none (bandit camps, islands).</summary>
    public string CultureOf(int group) => _cities.TryGetValue(group, out string? city) ? _chatter.CultureOf(city) : "";

    /// <summary>The guards' model of a scene group: one look for the whole city. Only a place without a culture (the camps of
    /// Corsica and Crete) lets each post keep its own <paramref name="postModel"/>.</summary>
    public int Of(int group, int postModel = 0)
        => postModel > 0 && CultureOf(group).Length == 0 ? postModel
            : _posted.TryGetValue(group, out int posted) ? posted
            : _rules.GuardModelByCulture.TryGetValue(CultureOf(group), out int look) ? look : _rules.GuardModel;
}
