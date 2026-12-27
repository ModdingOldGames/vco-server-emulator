using System.Text.Json;

namespace OpenVCO.ContentGen;

/// <summary>
/// 0.70 ship tiers 11 and 12 (research secG rows 10-19 [high]; hulls 2011061-2011070 of the 0.70 shipinfo.ini /
/// objects/*.ini): the three tier-11 hulls and the five tier-12 profession flagships the 0.70 namelist names (CM0414-CM0418:
/// two Royal Multi Mast Armor Ships, two Guardian Multi Mast Vessels and the Multi Mast Ghost Ship), plus 2011069 (no 0.70
/// name; the research's July 2009 Poseidon) and 2011070 (CM0420 Caraoelle Sailboat; crew and cannons of the research's Ares).
/// Names are the 0.70 namelist's CM04xx strings (client wins where the research's class guess differs).
/// Stats: no 0.70 or 2007-09 source gives tier 11-12 numbers. The BBO-Wiki live survey's Shipyard Boss rebuild tooltips
/// (research-070/bbo-live/rebuild_survey.csv) give every one of the eight named ships; BBO prints each value as an increase
/// over the starter ship (hull 400, sail 300, 30 sailors, 4 cannons, load 300, square sail 60, turning 5), and on tiers 1-10
/// those totals equal the 17173 class table (ships.json Classes) in 234 of 240 values (no inflation factor, unlike BBO
/// monster HP), so the totals are taken [bbo-live, medium] (docs/research/bbo-wiki-crossref-ships.md). The BBO ship of each
/// namelist key: same name, and for the two name pairs the class its fitting requirement shows (Military Equipment 100 =
/// battle, Maneuverability 100 = adventure, Structure 100 = merchant). 2011069 / 2011070 keep the research crew and cannons
/// [high]; their other values are the BBO tier-12 ship(s) of their class [estimate]. Skill levels follow the research bands
/// (tier 11 Voyage 100-105, tier 12 115-120); BBO's Minglun and Ocean trade ship ask 105, inside the band, so they take it.
/// The New World shipyards (Seward, San Francisco, San Diego; research secG #0/#4/#5) rebuild and sell them; Tortue also
/// the Caribbean Pirate's ghost ship. Rebuild silver: BBO survey; materials (level 12 colony timber and ore) are [server].
/// </summary>
public sealed partial class Generator
{
    private const int ResearchHullFirst = 2011061, ResearchHullLast = 2011070;
    private readonly List<RebuildOut> _rebuilds = new();

    /// <summary>Totals of one tier 11-12 ship (BBO tooltip increase + the starter ship's base): hull, sail, sailors, cannons, load,
    /// square-sail drive, fore-and-aft drive, oar drive, turning.</summary>
    private sealed record Ship070Stats(int Hull, int Sail, int Sailors, int Cannons, int Load, int SquareSail, int ForeAft, int Oar, int Turning);

    private sealed record Ship070(int Model, string NameKey, string Fallback, int Kind, int Tier, int? Profession, int SkillLevel, Ship070Stats Stats,
        string StatSource);

    private const string Bbo070 = "BBO-Wiki live rebuild tooltip (rebuild_survey.csv) + starter base [bbo-live, medium]";

    private static readonly Ship070[] Ships070 =
    {
        new(2011061, "IDNAME_CM0404", "Minglun double mast gunboat", 0, 11, null, 105, new(70000, 20000, 530, 154, 1800, 110, 0, 15, 10),
            Bbo070 + "; Voyage / Sea Battle 105 (BBO, inside the research band 100-105)"),
        new(2011062, "CM0405", "Armored Multi Mast Raiding Ship", 2, 11, null, 100, new(48200, 48100, 780, 94, 1800, 145, 30, 0, 10),
            Bbo070 + "; skill 100 (research band; BBO asks Sea Battle 60 / Voyage 60, below every tier-10 ship: not taken)"),
        new(2011063, "CM0406", "Ocean Multi Mast Trade Ship", 1, 11, null, 105, new(48200, 17300, 280, 64, 3300, 125, 0, 0, 5),
            Bbo070 + " (no turning line: + 0); Voyage / Eloquence 105 (BBO, inside the research band)"),
        new(2011064, "CM0414", "Royal Multi Mast Armor Ship", 0, 12, 1, 115, new(119030, 42100, 490, 190, 1650, 110, 15, 0, 10),
            Bbo070 + " (the Military Equipment 100 Royal)"),
        new(2011065, "CM0415", "Guardian Multi Mast Vessel", 2, 12, 2, 115, new(75920, 75820, 880, 104, 1800, 146, 0, 31, 11),
            Bbo070 + " (the Maneuverability 100 Guardian: adventure class, was battle [server])"),
        new(2011066, "CM0416", "Multi Mast Ghost Ship", 2, 12, 3, 115, new(86030, 69050, 830, 134, 1800, 145, 30, 0, 11), Bbo070),
        new(2011067, "CM0417", "Royal Multi Mast Armor Ship", 2, 12, 4, 115, new(61050, 96060, 580, 74, 1900, 147, 32, 0, 12),
            Bbo070 + " (the Maneuverability 100 Royal)"),
        new(2011068, "CM0418", "Guardian Multi Mast Vessel", 1, 12, 5, 115, new(100900, 34000, 300, 54, 3600, 110, 0, 0, 7),
            Bbo070 + " (the Structure 100 Guardian; the research's Apollo crew 840 / 54 cannons belonged to a hull the 0.70 namelist calls Guardian: dropped)"),
        new(2011069, "", "Poseidon Merchant Ship", 1, 12, null, 110, new(100900, 34000, 850, 48, 3600, 110, 0, 0, 7),
            "crew 850, cannons 48 [high: research, vc.woniu.com 2009-07]; other values those of the merchant Guardian (BBO) [estimate]"),
        new(2011070, "CM0420", "Ares Assault Ship", 2, 12, null, 110, new(74330, 80310, 820, 50, 1830, 146, 21, 10, 11),
            "crew 820, cannons 50 [high: research, vc.woniu.com 2009-07]; other values the mean of the three BBO tier-12 adventure ships [estimate]"),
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
            Ship070Stats stats = ship.Stats;
            ResearchRow? row = rows.FirstOrDefault(x => x.Text("id_or_code").StartsWith(ship.Model.ToString(), StringComparison.Ordinal));
            string label = ship.NameKey.Length > 0 ? _client.Name(ship.NameKey) ?? ship.Fallback : ship.Fallback;
            if (label.Length > 0) label = char.ToUpperInvariant(label[0]) + label[1..];
            var ports = new List<string>();
            // the Caraoelle Sailboat (2011070): no 0.70 or BBO source gives it a tier; its 31.6 m hull carries the starter's lateen
            // rig and BBO's Crete Battlefield gives it the starter's 400 hull. Out of the yards, an NPC hull only (coordinator's
            // decision 2026-12-26, Soldier96 SHIP-18); a captain who owns one keeps it.
            bool npcOnly = ship.Model == 2011070;
            foreach (string place in npcOnly ? Array.Empty<string>() : ship.Model is 2011069 ? new[] { "San Francisco", "San Diego" } : ship.Profession == 3 ? NewWorldYards.Append("Tortue") : NewWorldYards)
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
                Cannons = stats.Cannons,
                Hull = stats.Hull,
                Sail = stats.Sail,
                Sailors = stats.Sailors,
                Load = stats.Load,
                Triangular = stats.SquareSail,
                Square = stats.ForeAft,
                Oar = stats.Oar,
                Turning = stats.Turning,
                Voyage = ship.SkillLevel,
                SecondSkill = ship.SkillLevel,
                Profession = ship.Profession,
                NpcOnly = npcOnly ? true : null,
                Source = (row != null ? $"research {row.Cite()}" : "research secG (row not found)")
                    + $"; name: 0.70 namelist {(ship.NameKey.Length > 0 ? ship.NameKey : "(none: research name)")} [client wins over the research class]"
                    + (hulls.Contains(ship.Model) ? "; shipinfo.ini hull [high]" : "; objects ini only (no shipinfo.ini section: default sailing figures)")
                    + $"; stats: {ship.StatSource}; skill level {ship.SkillLevel} [medium]"
                    + (ship.Profession is int p ? $"; flagship of profession {p} [medium: research names it after the profession]" : "")
                    + (npcOnly ? "; NPC hull only, sold and rebuilt nowhere (decision 2026-12-26: no source gives its tier) [server]"
                        : "; ports: New World shipyards [high: research secG], price 2 x rebuild silver [server]"),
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
            Tier = 12, Silver = Silver070[12], Count = 250, Timber = new() { 10 }, Metal = new() { 10 }, AttributeLevel = 100, SecondaryAttributeLevel = 61,
            Items = new() { ["CJ002252"] = 40, ["CJ002247"] = 40 }, Cities = NewWorldYards.Where(p => FindPlace(p) != null).ToList(),
            Source = "research secG #13: Lv 12 flagships use Lv 12 colony timber + Titaniumgold [high]; silver 50,000,000 and attribute level 100 (BBO tier-12 fitting requirement: main attribute 100, the other two 61): BBO-Wiki live survey rebuild previews [bbo-live, medium]; amounts [server]",
        });
        _notes.Add($"0.70 ships tiers 11-12: {added} hulls, 2 rebuild steps");
    }
}
