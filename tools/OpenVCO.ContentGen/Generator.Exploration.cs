namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    private List<ItemCsv.Row> ExplorationRows(string file) =>
        ItemCsv.Read(Path.Combine(_gameFolder, "research-070", "exploration", file + ".csv"));

    /// <summary>
    /// Landmarks found where the building is really in view [our choice: neither the 0.70 files nor BBO place them]: the nearest
    /// open spot before it that no attacking monster reaches (roaming 7 m, attack from 10 m, 6 m for the sighting itself) and
    /// that can be walked to outside their reach. Pyramid: 51 m from its gate, below the slope. Taj Mahal: the middle of the
    /// causeway, 145 m before the front; tomb raiders hold everything nearer.
    /// </summary>
    private static readonly Dictionary<int, (float X, float Z)> LandmarkViews = new()
    {
        [5000903] = (1242f, 1225f),
        [5000911] = (-317f, -50f),
    };

    // Source comparisons and ID matching procedure in docs/exploration-research.md.
    // Compile once. The server and offline population consume the same generated prices.
    private void ApplyDiscoveryDirectory()
    {
        // WORK_USKILL_JIJIU5, KSZL5 and QTZL5 require a Medicine Cabinet.
        for (int level = 1; level <= 3; level++)
        {
            string key = $"DJ00709{level}";
            EnsureItem(key, 140101, 100 * level * level, "Medicine", 12, level,
                "0.70 Medicine Cabinet, namelist DJ007091-3 [price, icon, healing and consumption estimated]");
            if (!HandHasProps(key))
            {
                // suspend_goods.ini: "Requires Level 1 / 51 / 101 Armed Businessman" [high]
                _itemProps[key]["NeedWork"] = 5;
                _itemProps[key]["NeedWorkLevel"] = 50 * (level - 1) + 1;
            }
            foreach (var shop in _npcs.Where(n => n.Name is "Alchemist" or "Items Store" && n.Shop?.ContainsKey(17) == true))
            {
                if (!shop.Shop![17].Contains(key)) shop.Shop[17].Add(key);
                (shop.ShopSources ??= new())["Cabinets"] = "0.70 Medicine Cabinet, shop availability estimated";
            }
        }
        // Its properties are written by hand in itemprops.json, with what the ship needs for it.
        if (!HandHasProps("IDName00004404"))
        {
            var compass = _itemProps["IDName00004404"];
            compass["GoodsType"] = "Telescope";
            compass["ItemType"] = 10;
            compass["Level"] = 9;
        }
        _goodsSources["IDName00004404"] = "52PK 2005 and 2008 treasure guide, Maneuverability 91, discovery chance +50% [slot estimated]";
        foreach (int kit in new[] { 4697, 4699, 4701 })
            EnsureItem($"IDName{kit:D8}", 190101, 1000 * (kit - 4696), "Medicine", 12, 1,
                "0.70 medic kit, 52PK 2005 grade-ten diary [estimated photo, value and treatment]");
        foreach (var yard in _npcs.Where(n => n.Name == "Shipyard Boss" && n.Shop?.ContainsKey(18) == true))
        {
            foreach (string key in new[] { "IDName00004697", "IDName00004699", "IDName00004701" })
                if (!yard.Shop![18].Contains(key)) yard.Shop[18].Add(key);
            (yard.ShopSources ??= new())["CrewKit"] = "0.70 medic kits, shipyard availability estimated";
        }
        var prices = ExplorationRows("appraisals").ToDictionary(r => r.Int("id")!.Value);
        // Authentication pay seen in the later live game, for the finds no period price list has.
        string livePay = Path.Combine(_gameFolder, "research-070", "bbo", "bbo_authentications_1225.csv");
        var live = File.Exists(livePay) ? ItemCsv.Read(livePay).ToDictionary(r => r.Int("discovery")!.Value) : new Dictionary<int, ItemCsv.Row>();
        var pilot = ExplorationRows("pilot-tier").Select(r => r.Int("id")!.Value).ToHashSet();
        if (prices.Count == 0) throw new InvalidDataException("Missing exploration/appraisals.csv");
        var seen = new HashSet<int>();
        _discoveries.RemoveAll(d => !seen.Add(d.Id)); // 0.70 plant [384] repeats
        foreach (var d in _discoveries)
        {
            if (!prices.TryGetValue(d.Id, out var row) || row.Int("grade") != d.Grade)
                throw new InvalidDataException($"Missing or changed discovery {d.Id}");
            d.Route = row["route"];
            if (d.Route == "art") continue; // prices and dig spots come from treasures.json
            if (d.Route == "land" && d.Category != "animal")
            {
                int scene = d.Id switch
                {
                    4000901 => 1058999, 4000902 => 1040999, 4000903 => 1024999, 4000904 => 1508001,
                    4000905 => 1503001, 4000908 => 1502001, 4000909 => 1043999, 4000910 => 1506001,
                    4000911 => 1037999, 4000912 => 1054001,
                    5000901 => 1024001, 5000902 => 1024999, 5000903 => 1032999, 5000904 => 1026001,
                    5000908 => 1007999, 5000909 => 1012001, 5000910 => 1505001, 5000911 => 1048999,
                    5000912 => 1047999, 5000913 => 1051999,
                    _ => throw new InvalidDataException(d.Name)
                };
                var land = _scenes[scene];
                bool viewed = LandmarkViews.TryGetValue(d.Id, out var view);
                var point = viewed ? land.Ground(view.X, view.Z, land.SpawnY)
                    : land.Ground(land.SpawnX + (d.Category == "plant" ? -8 : 8), land.SpawnZ + 3, land.SpawnY);
                d.Scene = scene;
                d.X = R2(point.X);
                d.Z = R2(point.Z);
                d.Source = $"0.70 {d.Category} directory, {land.Place} {land.Kind} search site [location {(viewed ? "our choice: the building in view, out of the raiders' reach" : "estimated near entrance")}]";
            }
            if (pilot.Contains(d.Id)) d.PilotTier = true;
            if (d.Id == 5000013)
            {
                d.Scene = 1000001;
                d.X = -230.9f;
                d.Z = -274.1f;
                d.Source = "0.70 finding_relic [13], SFVC 2008 Olympia (-230.9,-274.1), corroborated by May 2009 JP directory near Athens. Corrected reversed Z sign in 17173.";
            }

            var proof = row["candidate_item"];
            if (proof.Length > 0 && proof != d.Item && d.Route != "shell")
            {
                if (string.IsNullOrWhiteSpace(_client.Name(proof)))
                    throw new InvalidDataException($"Unknown 0.70 proof {proof}");
                d.PreviousItem = d.Item;
                d.Item = proof;
                string source = $"0.70 namelist proof for {d.Name} by catalogue order [estimate], exploration/appraisals.csv #{d.Id}";
                EnsureItem(proof, 190101, 20 * d.Grade * d.Grade, "Logbook", 15, d.Grade, source);
                d.Source += "; " + source;
            }
            if ((row.Int("jp_silver") ?? row.Int("vip_silver")) is int silver &&
                (row.Int("jp_rep") ?? row.Int("vip_rep")) is int reputation)
            {
                d.Silver = silver;
                d.Reputation = reputation;
                d.PriceSource = $"exploration/appraisals.csv #{d.Id}, {row["evidence"]}, JP row {row["jp_rows"]} [regional]";
            }
            else if (live.TryGetValue(d.Id, out ItemCsv.Row? paid) && paid.Int("bbo_silver") is int liveSilver && paid.Int("bbo_reputation") is int liveReputation)
            {
                // No period price: what the later live game paid for this find comes before our own band.
                d.Silver = liveSilver;
                d.Reputation = liveReputation;
                d.PriceSource = $"bbo/bbo_authentications_1225.csv #{d.Id}: paid in BBO, checkpoint 20261225T0655Z (n {paid["times"]})";
            }
            else
            {
                (d.Silver, d.Reputation) = EstimatePrice(d);
                d.PriceSource = "Estimate from 2009 JP appraisal bands by route and grade, see Generator.Exploration.cs";
            }
        }
        ApplyAllianceDirectory();
    }

    private static (int, int) EstimatePrice(DiscoveryOut d)
    {
        int g = d.Grade;
        // Conservative extrapolation from shells at 500/40, 758/80, 967/120 and land proof medians.
        if (d.Route == "shell") return g switch { 1 => (500, 40), 2 => (758, 80), _ => (967 + 210 * (g - 3), 40 * g) };
        if (d.Route == "city") return (400, 32); // Athens Amphitheatre, only on the first visit
        if (d.Route == "land") return g switch
        {
            1 => (597, 35), 2 => (905, 70), 3 => (1131, 102),
            _ => (1351 + 235 * (g - 4), 137 + 34 * (g - 4))
        };
        // All 24 priced grade-two Pilot records in SFVC have this pair.
        if (g == 2 && d.PilotTier == true) return (5180, 114);
        return g switch
        {
            1 => (1348, 89), 2 => (4533, 108), 3 => (7718, 130), 4 => (10903, 161),
            // Low bands grow by about 2,700 silver per grade. Anchor at Florence (5).
            _ => (11970 + 2700 * (g - 5), 201 + 40 * (g - 5))
        };
    }
}
