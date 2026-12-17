using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// 0.70 ship tiers 11 and 12 (research secG rows 10-19 [high]; hulls 2011061-2011070 of the 0.70 shipinfo.ini /
/// objects/*.ini): the three tier-11 hulls, the four profession flagships of tier 12 and the three Lv 110 ships of July 2009
/// (Apollo, Poseidon, Ares: crew and cannons from vc.woniu.com [high]). Names are the 0.70 namelist's CM04xx strings
/// (client wins where the research's class guess differs: CM0405 is a raiding ship, CM0406 a trade ship). Stats other
/// than the researched crew/cannons continue the hand-made class table (tier 10 + n x the tier 9 -> 10 step) [server];
/// skill requirements follow the research bands (tier 11 Voyage 100-105, tier 12 115-120, the Lv 110 ships 110).
/// The New World shipyards (Seward, San Francisco, San Diego; research secG #0/#4/#5) rebuild and sell them; Tortue also
/// the Caribbean Pirate's ghost ship. Rebuild silver and materials (level 12 colony timber and ore) are [server].
/// </summary>
public sealed partial class Generator
{
    private const int ResearchHullFirst = 2011061, ResearchHullLast = 2011070;
    private readonly List<RebuildOut> _rebuilds = new();

    private sealed record Ship070(int Model, string NameKey, string Fallback, int Kind, int Tier, int? Profession, int SkillLevel, int Crew = 0, int Cannons = 0);

    private static readonly Ship070[] Ships070 =
    {
        new(2011061, "IDNAME_CM0404", "Minglun double mast gunboat", 0, 11, null, 100),
        new(2011062, "CM0405", "Armored Multi Mast Raiding Ship", 2, 11, null, 100),
        new(2011063, "CM0406", "Ocean Multi Mast Trade Ship", 1, 11, null, 100),
        new(2011064, "CM0414", "Royal Multi Mast Armor Ship", 0, 12, 1, 115),
        new(2011065, "CM0415", "Guardian Multi Mast Vessel", 0, 12, 2, 115),
        new(2011066, "CM0416", "Multi Mast Ghost Ship", 2, 12, 3, 115),
        new(2011067, "CM0417", "Royal Multi Mast Armor Ship", 2, 12, 4, 115),
        new(2011068, "CM0418", "Apollo Warship", 1, 12, 5, 110, 840, 54),
        new(2011069, "", "Poseidon Merchant Ship", 1, 12, null, 110, 850, 48),
        new(2011070, "CM0420", "Ares Assault Ship", 2, 12, null, 110, 820, 50),
    };

    private static readonly string[] NewWorldYards = { "Seward", "San Francisco", "San Diego" };

    /// <summary>Rebuild silver of tiers 11 and 12: 50,000,000 each, the BBO-Wiki live survey's Shipyard Boss rebuild previews
    /// (research-070/bbo-live/rebuild_survey.csv: Minglun Double Mast Gunboat, Armored Multi Mast Raiding Ship, Ocean Multi Mast
    /// Trade Ship, Royal Multi Mast Armor Ship, Guardian Multi Mast Vessel, Multi Mast Ghost Ship all quote 50,000,000) [bbo-live,
    /// medium]. The 0.70 research gives none (was 60,000,000 / 90,000,000 [server]); BBO quotes tiers 1-9 exactly as the 2007
    /// guides (500 ... 3,000,000), so its rebuild silver looks unchanged from 0.70.</summary>
    private static readonly Dictionary<int, int> Silver070 = new() { [11] = 50_000_000, [12] = 50_000_000 };

    private void AddResearchShips070(JsonElement hand)
    {
        LoadResearch070();
        var classes = new Dictionary<(int Kind, int Tier), JsonElement>();
        if (hand.TryGetProperty("Classes", out JsonElement table))
            foreach (JsonElement c in table.EnumerateArray())
                classes[(c.GetProperty("Kind").GetInt32(), c.GetProperty("Tier").GetInt32())] = c;
        var rows = _r070?.NewWorld.Where(x => x.Text("content_type") == "New Ship / Hull").ToList() ?? new List<ResearchRow>();
        var hulls = new HashSet<int>(_client.Ini("ini/shipinfo.ini").Sections.Select(s => int.TryParse(s.Name, out int m) ? m : 0));
        int added = 0;
        foreach (Ship070 ship in Ships070)
        {
            if (!_client.Exists($"ini/objects/{ship.Model}.ini"))
            {
                _notes.Add($"0.70 ship {ship.Model}: no objects/{ship.Model}.ini in this client: not added");
                continue;
            }
            if (!classes.TryGetValue((ship.Kind, 10), out JsonElement t10) || !classes.TryGetValue((ship.Kind, 9), out JsonElement t9)) continue;
            int steps = ship.Tier - 10;
            int Step(string field) => t10.GetProperty(field).GetInt32() + steps * Math.Max(0, t10.GetProperty(field).GetInt32() - t9.GetProperty(field).GetInt32());
            ResearchRow? row = rows.FirstOrDefault(x => x.Text("id_or_code").StartsWith(ship.Model.ToString(), StringComparison.Ordinal));
            string label = ship.NameKey.Length > 0 ? _client.Name(ship.NameKey) ?? ship.Fallback : ship.Fallback;
            if (label.Length > 0) label = char.ToUpperInvariant(label[0]) + label[1..];
            var ports = new List<string>();
            foreach (string place in ship.Tier == 12 && ship.Crew > 0 ? new[] { "San Francisco", "San Diego" } : ship.Profession == 3 ? NewWorldYards.Append("Tortue") : NewWorldYards)
                if (FindPlace(place) is { } found && !ports.Contains(found)) ports.Add(found);
            (int front, int middle, int back) = Masts(ship.Model);
            _shipTypes.Add(new ShipOut
            {
                Model = ship.Model,
                Name = ship.NameKey.Length > 0 && _client.Name(ship.NameKey) != null ? ship.NameKey : label,
                Label = label,
                Photo = 200100 + ship.Model % 1000,
                Kind = ship.Kind,
                Tier = ship.Tier,
                Price = ShipPrice(Silver070[ship.Tier]),
                MastFront = front,
                MastMiddle = middle,
                MastBack = back,
                Ports = ports,
                Cannons = ship.Cannons > 0 ? ship.Cannons : Step("Cannons"),
                Hull = Step("Hull"),
                Sail = Step("Sail"),
                Sailors = ship.Crew > 0 ? ship.Crew : Step("Sailors"),
                Load = Step("Load"),
                Triangular = Step("Triangular"),
                Square = Step("Square"),
                Turning = Step("Turning"),
                Voyage = ship.SkillLevel,
                SecondSkill = ship.SkillLevel,
                Profession = ship.Profession,
                Source = (row != null ? $"research {row.Cite()}" : "research secG (row not found)")
                    + $"; name: 0.70 namelist {(ship.NameKey.Length > 0 ? ship.NameKey : "(none: research name)")} [client wins over the research class]"
                    + (hulls.Contains(ship.Model) ? "; shipinfo.ini hull [high]" : "; objects ini only (no shipinfo.ini section: default sailing figures)")
                    + (ship.Crew > 0 ? $"; crew {ship.Crew}, cannons {ship.Cannons} [high: research]" : "")
                    + $"; other stats: tier 10 + {steps} x the tier 9->10 step of class {ship.Kind} [server]; skill level {ship.SkillLevel} (research band) [medium]"
                    + (ship.Profession is int p ? $"; flagship of profession {p} [medium: research names it after the profession]" : "")
                    + $"; ports: New World shipyards [high: research secG], price 2 x rebuild silver [server]",
            });
            added++;
        }
        if (added == 0) return;
        _rebuilds.Add(new RebuildOut
        {
            Tier = 11, Silver = Silver070[11], Count = 220, Timber = new() { 9, 10 }, Metal = new() { 9, 10 }, AttributeLevel = 100,
            Items = new() { ["CJ002248"] = 20, ["CJ002243"] = 20 }, Cities = NewWorldYards.Where(p => FindPlace(p) != null).ToList(),
            Source = "research secG: New World shipyards rebuild Lv 11-12 ships with colony / New World timber and metal [high]; silver 50,000,000: BBO-Wiki live survey rebuild previews [bbo-live, medium]; amounts and the level 12 colony materials Norland Timber / Truesilver Ore chosen [server]",
        });
        _rebuilds.Add(new RebuildOut
        {
            Tier = 12, Silver = Silver070[12], Count = 250, Timber = new() { 10 }, Metal = new() { 10 }, AttributeLevel = 110,
            Items = new() { ["CJ002252"] = 40, ["CJ002247"] = 40 }, Cities = NewWorldYards.Where(p => FindPlace(p) != null).ToList(),
            Source = "research secG #13: Lv 12 flagships use Lv 12 colony timber + Titaniumgold [high]; silver 50,000,000: BBO-Wiki live survey rebuild previews [bbo-live, medium]; amounts [server]",
        });
        _notes.Add($"0.70 ships tiers 11-12: {added} hulls, 2 rebuild steps");
    }
}
