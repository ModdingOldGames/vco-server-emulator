using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    // A sighting unlocks the card. Only an actual specimen can be presented for payment.
    private void Sight(DiscoveryDefinition d)
    {
        _ = AuthenticatedDiscoveries;
        if (!Character.Discoveries.Add(d.Id)) return;
        Send(UiPackets.Found(d.Catalogue, d.Section), "(sighting)");
        SendTable(ProgressTables.TaskFinding, [FindingRow(d)], clear: false);
        GainSkillExperience("SKILL_NAVIGATE", DiscoveryBook.DiscoveryExperience(d.Grade));
        string proof = d.Category == "animal" ? "Hunt it for proof."
            : AtSea ? "Go ashore and use Explore at the landmark to collect proof."
            : "Use Explore here to collect proof.";
        SystemMessage($"Discovery! {d.Name}. {proof}");
        Save();
    }

    // The land coordinates of a city relic are the proof search site, often near the
    // town entrance. Sight the structure from its chart beacon, not from that spot.
    private const float CitySightRange = 8f; // estimated chart units
    private readonly List<(DiscoveryDefinition Site, float X, float Z, bool Inside)> _citySights = [];

    private bool IsCityLandmark(DiscoveryDefinition site) =>
        site.Category == "relic" && site.Scene % 1000 == 1 &&
        Gameplay.Ports.Any(p => p.Groups.Contains(site.Scene / 1000));

    private void PrepareCitySightings(List<SceneLink> ports)
    {
        _citySights.Clear();
        if (IsBot || Mover == null) return;
        var (x, z) = Mover.Now();
        var sites = Discoveries.LandSites;
        foreach (var port in ports)
        {
            if (port.Scene != Scene) continue;
            foreach (var site in sites[port.TargetScene / 1000 * 1000 + 1])
            {
                if (!IsCityLandmark(site) || Character.Discoveries.Contains(site.Id)) continue;
                var (bx, _, bz) = WorldPortBeacon(port);
                // Setting sail or reconnecting beside a city is not an approach.
                _citySights.Add((site, bx, bz, SeaDistance(x, z, bx, bz) <= CitySightRange));
            }
        }
    }

    private void TickCitySightings()
    {
        if (_citySights.Count == 0 || !OnOcean || Copy != 0 || SeaSunk || Mover == null) return;
        var (x, z) = Mover.Now();
        for (int i = _citySights.Count - 1; i >= 0; i--)
        {
            var sight = _citySights[i];
            bool inside = SeaDistance(x, z, sight.X, sight.Z) <= CitySightRange;
            if (inside && !sight.Inside)
            {
                Sight(sight.Site);
                _citySights.RemoveAt(i);
            }
            else if (!inside && sight.Inside)
                _citySights[i] = (sight.Site, sight.X, sight.Z, false);
        }
    }

    private void TickLandSurvey()
    {
        if (IsBot || AtSea || Mover == null || Hp <= 0) return;
        foreach (var monster in MonstersAround(6))
            if (Discoveries.Creatures.TryGetValue(monster.Name, out var d)) Sight(d);
        var (x, z) = Mover.Now();
        foreach (var site in Discoveries.LandSites[Scene])
            if (!IsCityLandmark(site) && SeaDistance(x, z, site.X, site.Z) <= 6) Sight(site);
    }

    /// <summary>The proof the last kill gave outside a task (monster, article): its spoils do not hold a second one.</summary>
    private (int Monster, string Item)? _specimen;

    public void DiscoverCreature(MonsterDefinition monster)
    {
        _specimen = null;
        if (!Discoveries.Creatures.TryGetValue(monster.Name, out var d)) return;
        Sight(d);
        // Delivery tasks need multiple specimens. Keep ordinary trophies uncommon [estimates].
        bool needed = Character.Quests.Any(p => QuestBook.TaskOf(p)?.Requires.Any(i =>
            i.Name == d.Item && Owned(i.Name) < i.Amount + (AuthenticatedDiscoveries.Contains(d.Id) ? 0 : 1)) == true);
        if (!needed && (AuthenticatedDiscoveries.Contains(d.Id) || Owned(d.Item) > 0)) return;
        if (CombatRules.Chance(needed ? 35 : 8) && GiveDiscoveryRecord(d.Item))
        {
            if (!needed) _specimen = (monster.Id, d.Item);
            AnnounceGain(d.Item, 1);
            Save();
        }
    }

    // Five beaches documented in 2005. Distribute the other conches across the remaining ports
    // in client catalogue order [estimate]. Never require a telescope on a beach.
    private DiscoveryDefinition? LocalShell()
    {
        var port = GameplayData.For(Context.Settings).Ports.FirstOrDefault(p => p.Groups.Contains(Scene / 1000));
        if (port == null) return null;
        int section = port.Place switch
        {
            "Beirut" => 1, "Istanbul" => 2, "Athens" => 4, "Alexander" => 5, "Venice" => 8,
            _ => 0
        };
        if (section == 0)
        {
            int index = GameplayData.For(Context.Settings).Ports.Where(p => p.Place is not ("Beirut" or "Istanbul" or "Athens" or "Alexander" or "Venice"))
                .OrderBy(p => p.Groups.Min()).TakeWhile(p => p != port).Count();
            section = Enumerable.Range(1, 42).Except([1, 2, 4, 5, 8]).ElementAt(index % 37);
        }
        return Discoveries.ById.GetValueOrDefault(2000000 + section);
    }

    private void NetShell()
    {
        if (CombatRules.Chance(6) && LocalShell() is { } shell && !Character.Discoveries.Contains(shell.Id)) Discover(shell);
    }

    private bool SurveyLand()
    {
        if (Mover == null) return false;
        var (x, z) = Mover.Now();
        var site = Discoveries.LandSites[Scene].OrderBy(d => SeaDistance(x, z, d.X, d.Z))
            .FirstOrDefault(d => SeaDistance(x, z, d.X, d.Z) <= 8 && (d.Category == "plant" ||
                (!AuthenticatedDiscoveries.Contains(d.Id) && Owned(d.Item) == 0)));
        if (site == null && Scene % 1000 == 2 && LocalShell() is { } shell && !Character.Discoveries.Contains(shell.Id))
            site = shell;
        if (site == null) return false;
        long now = GameClock.TickCount64;
        if (_exploreReadyAt > now || Sp < 1)
        {
            SystemMessage("Rest a moment before searching again.");
            return true;
        }
        _exploreReadyAt = now + ExploreCooldownMs;
        SetSp(Sp - 1);
        if (site.Route == "shell")
        {
            if (CombatRules.Chance(25)) Discover(site);
            else SystemMessage("You search the beach but find no shell this time.");
            return true;
        }
        Sight(site);
        if (!GiveDiscoveryRecord(site.Item)) SystemMessage("Make room in your bag for the specimen.");
        else
        {
            AnnounceGain(site.Item, 1);
            Save();
        }
        return true;
    }

    internal static bool IsDiscoveryChart(string key)
        => key.StartsWith("IDName000043", StringComparison.Ordinal) && int.TryParse(key.AsSpan(10), out int n) && n is >= 4379 and <= 4387;

    // Glint charts are permanent navigation aids. No dig maps or proofs are created.
    private bool ReadDiscoveryChart(string key)
    {
        if (!IsDiscoveryChart(key)) return false;
        int n = int.Parse(key.AsSpan(10));
        string place = n switch
        {
            4379 => "Athens", 4380 => "Venice", 4381 => "Barcelona", 4382 => "London", 4383 => "Accra",
            4384 => "Mozambique", 4385 => "Muscat", 4386 => "Quanzhou", _ => "Nagasaki"
        };
        var port = GameplayData.For(Context.Settings).Ports.First(p => p.Place == place);
        var list = Discoveries.ByScene[port.Map].Where(d => d.Route == "sea" && !Character.Discoveries.Contains(d.Id))
            .OrderBy(d => SeaDistance(d.X, d.Z, port.X, port.Z)).Take(5)
            .Select(d => $"{d.Name} ({d.X:0.#}, {d.Z:0.#}) grade {d.Grade}");
        SystemMessage($"{ItemName(key)} — unrecorded sites nearest {place}: " + string.Join(", ", list.DefaultIfEmpty("none")));
        return true;
    }
}
