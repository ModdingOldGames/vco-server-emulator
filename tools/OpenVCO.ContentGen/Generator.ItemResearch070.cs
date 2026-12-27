using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// 0.70 item research (data/game/research-070/items, REPORT_ITEMS.md): replaces the Photo-190101 placeholder articles of the
/// journal, recipe and discovery passes with typed, stat-bearing items. Order per article:
/// 1. item_catalog_070.csv: family, GoodsType / ItemType / Kind / level, base shop item and icon id (client data where the
///    client names one, e.g. stuff.ini; otherwise the prepared icon mapping, tagged [estimate]);
/// 2. stats from the article's own research row (items_found.csv, jewellery_tables.csv, ship_equipment_tables.csv) [research];
/// 3. else from the ladder of researched siblings (same line, material tier and grade) [estimate];
/// 4. else the catalogue's estimate (base shop item x grade) [estimate].
/// Quest gear: the only numbers found are vc.woniu.com 2012 (Chinese, later rebalance; a Novice weapon has Attack 42 where the
/// 2007 IGG Lv1 weapons have 4-8), so they are used as ratios (line, grade, level) on the 2007 IGG English ladders: weapons on
/// the IGG "Officer/Command" line (Attack, Hit, HP), outfits on the IGG shop clothes / hat of the same skill (Defence).
/// Every key still carrying an [estimate] or a missing value is listed in missing_items_070_part2.csv (the attachment of
/// RESEARCH_PROMPT_ITEMS_070_PART2.md). See docs/content-sources.md "0.70 item research".
/// </summary>
public sealed partial class Generator
{
    private const int PlaceholderPhoto = 190101;
    /// <summary>Generated articles this pass moved off GoodsType Task (the buff pass still turns them into consumables).</summary>
    private readonly HashSet<string> _itemResearchRetyped = new(StringComparer.Ordinal);
    private readonly List<ItemGap> _itemGaps = new();
    private readonly SortedDictionary<string, int[]> _itemFamilyCounts = new(StringComparer.Ordinal);

    private sealed record ItemGap(string Key, string Family, string Name, string Missing, string Values, string Source);

    private static readonly Dictionary<string, (string Goods, string Skill, int Kind)> WeaponTypes = new()
    {
        ["Falchion"] = ("Falchion", "SKILL_FALCHION", 6),
        ["Sword"] = ("Sword", "SKILL_SWORD", 5),
        ["Axe"] = ("Axe", "SKILL_AXE", 7),
        ["Gun"] = ("Gun", "SKILL_SHOT", 8),
    };

    /// <summary>ZZB005 quest weapon lines: first key, weapon type, vc.woniu 2012 table, the one-hand table of the type.</summary>
    private static readonly (int First, string Type, string Table, string BaseTable)[] QuestWeaponLines =
    {
        (5001, "Falchion", "dsd", "dsd"), (5043, "Falchion", "ssd", "dsd"), (5085, "Sword", "dj", "dj"), (5127, "Sword", "cj", "dj"),
        (5169, "Gun", "dq", "dq"), (5211, "Gun", "changq", "dq"), (5253, "Axe", "dbf", "dbf"), (5295, "Axe", "bf", "dbf"),
    };

    /// <summary>ZZB001 profession outfit lines (168 keys: male body, male hat, female body, female hat, 42 each).</summary>
    private static readonly (int First, string Table, string Skill)[] QuestOutfitLines =
    {
        (1001, "jlb", "SKILL_NAVIGATE"), (1169, "jwj", "SKILL_HAND"), (1337, "wzsr", "SKILL_SPEECHCRAFT"),
        (1505, "bzlr", "SKILL_NAVIGATE"), (1673, "hjjg", "SKILL_SEABATTLE"),
    };

    private static readonly string[] GradeNames = { "Old", "Ordinary", "Superior" };

    private void ApplyItemResearch070()
    {
        if (!Is070) return;
        string folder = Path.Combine(_gameFolder, "research-070", "items");
        string catalogPath = Path.Combine(folder, "item_catalog_070.csv");
        if (!File.Exists(catalogPath))
        {
            _notes.Add("0.70 item research: " + catalogPath + " missing; placeholder articles keep photo 190101");
            return;
        }
        var catalog = ItemCsv.Read(catalogPath);
        var found = ItemCsv.Read(Path.Combine(folder, "items_found.csv")).GroupBy(r => r["item_key"]).ToDictionary(g => g.Key, g => g.First());
        var ladders = new GearLadders(ItemCsv.Read(Path.Combine(folder, "reference_equipment_tables.csv")));
        var jewels = ItemCsv.Read(Path.Combine(folder, "jewellery_tables.csv"));
        var ships = ItemCsv.Read(Path.Combine(folder, "ship_equipment_tables.csv"));
        foreach (ItemCsv.Row row in catalog)
        {
            _catalogGoods[row["item_key"]] = row["goods_type"];
            _catalogLevels[row["item_key"]] = row.Int("level") ?? 0;
        }
        _part2 = LoadItemResearchPart2(folder);

        int applied = 0;
        foreach (ItemCsv.Row row in catalog)
        {
            string key = row["item_key"];
            if (HandHasProps(key) || !_itemProps.TryGetValue(key, out Dictionary<string, object>? props)) continue;
            var item = new ItemWork(key, row, props, found.GetValueOrDefault(key));
            ApplyCatalogRow(item);
            switch (item.Family)
            {
                case "quest_weapon": QuestWeapon(item, ladders); break;
                case "quest_armour_hat": QuestOutfit(item, ladders); break;
                case "jewellery_or_relic": Jewellery(item, jewels); break;
                case "named_weapon": case "armour_hat": NamedGear(item); break;
                case "ship_equipment": ShipEquipment(item, ships); break;
                default: Article(item); break;
            }
            ApplyItemResearchPart2(item);
            Finish(item);
            applied++;
        }
        ApplyShipArmResearch(ships);
        ApplyShipArmPart2();
        int swept = SweepPlaceholderPhotos();
        ReconcileChoiceRewards(Path.Combine(folder, "choice_reward_quests_070_client.csv"));
        WriteItemGaps(Path.Combine(folder, "missing_items_070_part2.csv"));
        _notes.Add($"0.70 item research: {applied} articles typed and given icons/stats; {swept} other photo-190101 articles swept; "
            + string.Join(", ", _itemFamilyCounts.Select(p => $"{p.Key} {p.Value[0]} researched / {p.Value[1]} derived / {p.Value[2]} estimate")));
        if (_part2 is { } part2)
        {
            _notes.Add($"0.70 item research part 2: {part2.Applied} articles took part-2 facts ("
                + string.Join(", ", part2.AppliedByFamily.Select(p => $"{p.Key} {p.Value}")) + $"); {part2.Conflicts.Count} conflict(s) kept as notes");
            foreach (string conflict in part2.Conflicts) _notes.Add("0.70 item research part 2 conflict: " + conflict);
        }
    }

    /// <summary>A quest that gives an outfit cut for one sex gives the other sex its partner article: the outfit lines have both
    /// (42 keys a cut, see QuestOutfitLines) and the choice rewards list both, but a single reward names one, which half the
    /// characters could never wear [design; the partner's key and name are the client's].</summary>
    private void AddPartnerReward(int questId, string reward, string partner)
    {
        QuestOut? quest = _quests.FirstOrDefault(q => q.Id == questId);
        if (quest?.RewardItems is not { } rewards || rewards.FindIndex(r => r.Name == reward) is not (>= 0 and var at) || rewards.Any(r => r.Name == partner)
            || _client.Name(partner) is not { } name) return;
        EnsureItem(partner, PlaceholderPhoto, 1000, "Task", 13, 1, $"0.70 namelist {partner} '{name}' [high: name]; the other sex's cut of {reward}, the same in every number [design]");
        // the same article in every number, whatever pass gave it
        _goods[partner] = new GoodsOut { Photo = _goods[reward].Photo, Price = _goods[reward].Price, Heal = _goods[reward].Heal, ShopPrice = _goods[reward].ShopPrice };
        _itemProps[partner] = new Dictionary<string, object>(_itemProps[reward]);
        if (_researchProps.TryGetValue(reward, out var researched)) _researchProps[partner] = new(researched);
        rewards.Insert(at + 1, new QuestItemOut { Name = partner, Amount = 1, Choice = rewards[at].Choice });
        quest.RewardChoice = true;
        quest.Source += $"; the man's or the woman's cut, {partner} added [design]";
    }

    // ---------------------------------------------------------------- per article

    private sealed class ItemWork
    {
        public ItemWork(string key, ItemCsv.Row row, Dictionary<string, object> props, ItemCsv.Row? found)
        {
            Key = key;
            Row = row;
            Props = props;
            Found = found;
            Family = row["family"].Length > 0 ? row["family"] : "material_or_misc";
        }

        public string Key { get; }
        public ItemCsv.Row Row { get; }
        public Dictionary<string, object> Props { get; }
        public ItemCsv.Row? Found { get; }
        public string Family { get; }
        public int? Price { get; set; }
        public string PriceTag { get; set; } = "";
        /// <summary>researched, derived or estimate (the article's stats as a whole).</summary>
        public string Basis { get; set; } = "estimate";
        public List<string> Sources { get; } = new();
        /// <summary>Fields still [estimate] or missing, for missing_items_070_part2.csv.</summary>
        public SortedSet<string> Open { get; } = new(StringComparer.Ordinal);
    }

    private void ApplyCatalogRow(ItemWork item)
    {
        ItemCsv.Row row = item.Row;
        string goods = row["goods_type"];
        string before = item.Props.GetValueOrDefault("GoodsType") as string ?? "";
        if (before == "Task" && goods != "Task") _itemResearchRetyped.Add(item.Key);
        item.Props["GoodsType"] = goods;
        item.Props["ItemType"] = row.Int("item_type") ?? 13;
        item.Props["Kind"] = row.Int("kind") ?? 0;
        item.Props["Level"] = Math.Max(1, row.Int("level") ?? 1);
        int photo = row.Int("photo") ?? 0;
        string confidence = row["photo_confidence"];
        if (photo > 0 && _goods.TryGetValue(item.Key, out GoodsOut? goodsRow))
        {
            goodsRow.Photo = photo;
            item.Sources.Add($"photo {photo} " + (confidence == "high" ? "(client stuff.ini) [high]" : confidence == "medium" ? "(numbered client icon set) [medium]" : confidence == "bbo" ? "(BBO 1.9 client, icon ids identical to 0.70) [bbo-1.9 client, medium]" : "(icon mapping by family/tier) [estimate]"));
            if (confidence != "high") item.Open.Add("icon");
        }
        if (row.Int("finding_photo") is int finding) item.Props["FindingPhoto"] = finding;
        if (_goods.TryGetValue(item.Key, out GoodsOut? priced)) item.Price = priced.Price;
    }

    private void Finish(ItemWork item)
    {
        if (item.Price is int price && _goods.TryGetValue(item.Key, out GoodsOut? goods)) goods.Price = Math.Max(1, price);
        if (item.PriceTag.Length > 0) item.Sources.Add(item.PriceTag);
        if (item.Open.Count == 0 && item.Basis != "researched") item.Basis = "researched";
        string text = "0.70 item research: " + item.Family + ", stats " + item.Basis + "; " + string.Join("; ", item.Sources);
        _goodsSources[item.Key] = _goodsSources.TryGetValue(item.Key, out string? old) && old.Length > 0 ? old + " | " + text : text;
        if (!_itemFamilyCounts.TryGetValue(item.Family, out int[]? counts)) _itemFamilyCounts[item.Family] = counts = new int[3];
        counts[item.Basis switch { "researched" => 0, "derived" => 1, _ => 2 }]++;
        if (item.Open.Count > 0)
        {
            string values = string.Join(" ", new[] { "GoodsType", "Level", "AddAT", "AddDF", "AddHitRatio", "AddDodgeRatio", "AddMaxHP", "AddMaxSP", "AddMaxLoad", "NeedSkill", "NeedSkillLevel", "DFGMax" }
                .Where(item.Props.ContainsKey).Select(k => k + "=" + item.Props[k]))
                + (_goods.TryGetValue(item.Key, out GoodsOut? g) ? $" Photo={g.Photo} Price={g.Price}" : "");
            _itemGaps.Add(new ItemGap(item.Key, item.Family, NameOf(item.Key), string.Join("; ", item.Open), values, string.Join("; ", item.Sources)));
        }
    }

    /// <summary>Base shop article (hand-made itemprops.json): model, wear slot, weight and durability of the same level.</summary>
    private void CopyBase(ItemWork item, params string[] fields)
    {
        string baseKey = item.Row["base_item"];
        if (baseKey.Length == 0 || !_handProps.TryGetProperty(baseKey, out JsonElement baseProps)) return;
        foreach (string field in fields)
        {
            if (!baseProps.TryGetProperty(field, out JsonElement value)) continue;
            item.Props[field] = value.ValueKind == JsonValueKind.Number ? value.GetInt32() : value.GetString() ?? "";
        }
        item.Sources.Add($"model/slot/weight/durability of the same-level shop article {baseKey} '{NameOf(baseKey)}' [estimate]");
    }

    /// <summary>The catalogue's estimate (props "Name=value;..." and price) for articles no research row or ladder covers.</summary>
    private void CatalogEstimate(ItemWork item, string why)
    {
        foreach (string pair in item.Row["estimate_props"].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            string name = pair[..eq], value = pair[(eq + 1)..];
            item.Props[name] = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : value;
        }
        if (item.Row.Int("estimate_price") is int price && price > 0)
        {
            item.Price = price;
            item.PriceTag = "price " + price + " (base article x grade) [estimate]";
            item.Open.Add("price");
        }
        item.Sources.Add("stats: " + why + " [estimate]");
        item.Open.Add("stats");
    }

    // ---------------------------------------------------------------- quest weapons (ZZB005)

    private static (string Grade, int Tier)? GradeTier(int offset)
        => offset switch
        {
            >= 0 and <= 13 => ("Old", offset + 1),
            >= 14 and <= 27 => ("Ordinary", offset - 13),
            >= 33 and <= 41 => ("Superior", offset - 27),
            _ => null,
        };

    /// <summary>Tier ladder Novice 1, Pig Iron 11, Bronze 21, Silver 31, Tungsten 41, Gold 51, Purple 61, Dark 71, Glazed 81,
    /// Crystal 91; tiers 11-14 (Dark Gold, Sea-Soul, Dictator's, named) 96-99 [estimate].</summary>
    private static int WeaponTierLevel(int tier) => tier <= 10 ? 10 * (tier - 1) + 1 : 85 + tier;

    private void QuestWeapon(ItemWork item, GearLadders ladders)
    {
        Match m = Regex.Match(item.Key, @"^ZZB00(\d{4})$");
        var line = m.Success ? QuestWeaponLines.LastOrDefault(l => l.First <= int.Parse(m.Groups[1].Value)) : default;
        if (!m.Success || line.Type == null || GradeTier(int.Parse(m.Groups[1].Value) - line.First) is not { } gt)
        {
            CatalogEstimate(item, "outside the ZZB005 line layout");
            return;
        }
        (string goods, string skill, int kind) = WeaponTypes[line.Type];
        int level = WeaponTierLevel(gt.Tier);
        item.Props["GoodsType"] = goods;
        item.Props["Kind"] = kind;
        item.Props["ItemType"] = 10;
        item.Props["Level"] = Math.Min(10, gt.Tier);
        item.Props["NeedSkill"] = skill;
        item.Props["NeedSkillLevel"] = level;
        item.Props.Remove("Unrepairable");
        CopyBase(item, "WearProp", "WearModel", "WearModelF", "Weight", "DFG", "DFGMax");
        item.Sources.Add($"line ZZB00{line.First} ({line.Type}, woniu {line.Table}), {gt.Grade} tier {gt.Tier} -> {skill} {level} (key offset rule; Dark = Black Gold Lv71, guns Dark Spear Lv61 / Death Spear Lv71 per REPORT_ITEMS.md) [research: tier]");

        bool own = ladders.WoniuWeapon(line.Table, gt.Grade, level) != null;
        foreach ((string prop, string stat) in new[] { ("AddAT", "attack"), ("AddHitRatio", "hit"), ("AddMaxHP", "hp") })
        {
            double officer = ladders.Officer(line.Type, stat, level);
            double ratio = ladders.WeaponRatio(line.Table, line.BaseTable, gt.Grade, level, stat);
            int value = (int)Math.Round(officer * ratio);
            if (value > 0) item.Props[prop] = value;
            else item.Props.Remove(prop);
        }
        string ownText = own
            ? $"the article's own 2012 row (woniu {line.Table} {gt.Grade} Lv{level}: " + ladders.WoniuWeapon(line.Table, gt.Grade, level)!.Cite("reference_equipment_tables.csv") + ")"
            : $"the woniu {line.Table} ladder interpolated for {gt.Grade} Lv{level} (Superior/Old {ladders.SuperiorOverOld:0.00}, Ordinary midway)";
        item.Sources.Add($"AddAT/AddHitRatio/AddMaxHP = IGG 2007 Officer {line.Type} ladder at {level} ({ladders.OfficerCite(line.Type)}) x {ownText} / woniu {line.BaseTable} Ordinary at {level}"
            + (own ? " [research low: 2012 CN rescaled to 0.70 scale]" : " [estimate]"));
        if (item.Found?.Int("attack") is int rawAttack) item.Sources.Add($"items_found.csv row gives raw 2012 Attack {rawAttack} (not used raw: other scale) {item.Found.Cite("items_found.csv")}");
        item.Basis = own ? "researched" : "derived";
        if (!own) item.Open.Add("stats");
        int price = (int)Math.Round(ladders.OfficerPrice(line.Type, level) * GradePrice(gt.Grade));
        item.Price = price;
        item.PriceTag = $"price {price} = IGG Officer {line.Type} price at {level} x {GradePrice(gt.Grade)} ({gt.Grade}) [estimate]";
        item.Open.Add("price");
        item.Open.Add("durability");
    }

    private static double GradePrice(string grade) => grade switch { "Old" => 0.5, "Superior" => 1.5, _ => 1.0 };

    // ---------------------------------------------------------------- quest outfits (ZZB001)

    private void QuestOutfit(ItemWork item, GearLadders ladders)
    {
        Match m = Regex.Match(item.Key, @"^ZZB00(\d{4})$");
        int number = m.Success ? int.Parse(m.Groups[1].Value) : 0;
        var line = QuestOutfitLines.LastOrDefault(l => l.First <= number && number < l.First + 168);
        bool hat = item.Row["goods_type"] == "Hat";
        int level;
        string grade;
        if (line.Table != null && GradeTier((number - line.First) % 42) is { } gt)
        {
            grade = gt.Grade;
            level = gt.Tier <= 10 ? 10 * gt.Tier - 5 : 105 + 5 * (gt.Tier - 11);
        }
        else
        {
            // ZZB001841-850 duplicates (quest copies): the catalogue's level and the line of the name [estimate].
            grade = Regex.Match(NameOf(item.Key), @"\((Old|Ordinary|Superior)\)") is { Success: true } g ? g.Groups[1].Value : "Ordinary";
            level = 10 * Math.Max(1, item.Row.Int("level") ?? 1) - 5;
            line = QuestOutfitLines[0];
            item.Open.Add("line");
        }
        item.Props["ItemType"] = 10;
        item.Props["Kind"] = hat ? 4 : 3;
        item.Props["GoodsType"] = hat ? "Hat" : "Clothes";
        item.Props["Level"] = Math.Max(1, Math.Min(12, (level + 5) / 10));
        item.Props["NeedSkill"] = line.Skill;
        item.Props["NeedSkillLevel"] = level;
        CopyBase(item, "WearProp", "WearModel", "WearModelF", "Weight", "DFG", "DFGMax", "WearColor");
        item.Sources.Add($"line ZZB00{line.First} (woniu {line.Table}, {line.Skill}), {grade}, profession/skill level {level} (key offset rule; vc.woniu 2012 profession pages) [research: tier]");

        string slot = hat ? "hat" : "body";
        GearLadders.Stat? own = ladders.WoniuOutfit(line.Table, slot, grade, level);
        double shop = ladders.Shop(hat ? "Hat" : "Clothes", line.Skill, "defence", level);
        double reference = ladders.WoniuOutfitValue(line.Table, slot, "Ordinary", level, "defence");
        double k = reference > 0 ? shop / reference : 0;
        foreach ((string prop, string stat) in new[] { ("AddDF", "defence"), ("AddDodgeRatio", "dodge"), ("AddMaxHP", "hp"), ("AddMaxSP", "sp") })
        {
            double v = ladders.WoniuOutfitValue(line.Table, slot, grade, level, stat);
            if (v <= 0 && stat == "hp") v = ladders.WoniuOutfitValue("jlb", slot, grade, level, stat);
            int value = (int)Math.Round(v * k);
            if (value > 0) item.Props[prop] = value;
            else item.Props.Remove(prop);
        }
        item.Sources.Add($"AddDF/AddDodgeRatio/AddMaxHP/AddMaxSP = woniu {line.Table} {slot} {grade} Lv{level}"
            + (own != null ? " (" + own.Cite("reference_equipment_tables.csv") + ")" : " (interpolated)")
            + $" x IGG 2007 shop {(hat ? "hat" : "clothes")} Defence {shop:0.#} / woniu Ordinary Defence {reference:0.#} at the same level"
            + (own != null ? " [research low: 2012 CN rescaled to 0.70 scale]" : " [estimate]"));
        item.Basis = own != null ? "researched" : "derived";
        if (own == null) item.Open.Add("stats");
        int price = (int)Math.Round(ladders.Shop(hat ? "Hat" : "Clothes", line.Skill, "price", level) * GradePrice(grade));
        item.Price = price;
        item.PriceTag = $"price {price} = IGG shop {(hat ? "hat" : "clothes")} price at {level} x {GradePrice(grade)} [estimate]";
        item.Open.Add("price");
        item.Open.Add("durability");
    }

    // ---------------------------------------------------------------- jewellery

    private static readonly Dictionary<string, string> JewelSlotWear = new() { ["Ring"] = "Ring", ["Necklace"] = "Necklace", ["Badge"] = "Badge" };

    private void Jewellery(ItemWork item, List<ItemCsv.Row> jewels)
    {
        string goods = item.Row["goods_type"];
        if (!JewelSlotWear.ContainsKey(goods))
        {
            Article(item);
            return;
        }
        item.Props["ItemType"] = 10;
        item.Props["WearProp"] = JewelSlotWear[goods];
        item.Props["Weight"] = 1;
        string name = NameOf(item.Key);
        // Own research row (52pk 863902 / Tieba / Fandom): the Hurricane Island trio.
        if (item.Found is { } own && own.Int("attack") is not null)
        {
            SetStat(item, "AddAT", own.Int("attack"));
            SetStat(item, "AddDF", own.Int("defence"));
            SetStat(item, "AddHitRatio", own.Int("hit"));
            SetStat(item, "AddDodgeRatio", own.Int("dodge"));
            SetStat(item, "AddMaxHP", own.Int("hp"));
            SetStat(item, "AddMaxSP", own.Int("sp"));
            if (own.Int("need_skill_level") is int need)
            {
                // "Sea Battle 110 + Bare-hand 110": NeedSkill and NeedAnySkill (a list of one) are both checked.
                item.Props["NeedSkill"] = "SKILL_SEABATTLE";
                item.Props["NeedSkillLevel"] = need;
                item.Props["NeedAnySkill"] = "SKILL_HAND";
                item.Props["NeedAnySkillLevel"] = need;
                item.Props["Level"] = 11;
            }
            item.Sources.Add("stats " + own.Cite("items_found.csv") + "; extras not modelled by the server: " + own["other_bonuses"] + " " + own["special_effect"]);
            item.Basis = "researched";
            item.Open.Add("special effects (not modelled)");
            item.Open.Add("price");
            item.Open.Add("durability");
            return;
        }
        Match ladder = Regex.Match(item.Key, @"^EspRes001(\d{3})$");
        if (ladder.Success && int.Parse(ladder.Groups[1].Value) is int n && (n <= 52 || n is >= 79 and <= 104))
        {
            int index = (n - 1) % 13 + 1;
            int tier = Math.Min(12, index + 1);
            string grade = Regex.Match(name, @"\((Old|Ordinary|Superior)\)") is { Success: true } g ? g.Groups[1].Value : "Ordinary";
            string colonySlot = goods switch { "Ring" => "ring", "Necklace" => "necklace", _ => "assistance" };
            ItemCsv.Row? colony = jewels.FirstOrDefault(r => r["slot"] == colonySlot && r["obtained_from"].Contains("colony", StringComparison.Ordinal)
                && Regex.Match(r["level"], @"item Lv (\d+)") is { Success: true } lv && int.Parse(lv.Groups[1].Value) == tier);
            item.Props["Level"] = tier;
            item.Props["NeedSkill"] = "SKILL_HAND";
            item.Props["NeedSkillLevel"] = WeaponTierLevel(tier);
            if (colony != null)
            {
                double f = grade switch { "Old" => 0.85, "Superior" => 1.2, _ => 1.0 };
                string bonuses = colony["bonuses"];
                SetStat(item, "AddMaxHP", Bonus(bonuses, "HP", f));
                SetStat(item, "AddMaxSP", Bonus(bonuses, "SP", f));
                SetStat(item, "AddAT", Bonus(bonuses, "atk", f));
                SetStat(item, "AddDF", Bonus(bonuses, "def", f));
                SetStat(item, "AddHitRatio", Bonus(bonuses, "hit", f));
                SetStat(item, "AddDodgeRatio", Bonus(bonuses, "dodge", f));
                SetStat(item, "AddMaxLoad", Bonus(bonuses, "load", f));
                item.Sources.Add($"{(n <= 13 || n is >= 27 and <= 39 || n is >= 79 and <= 91 ? "metal" : "gem")} {goods.ToLowerInvariant()} ladder index {index} -> material tier {tier}; stats of the colony {colonySlot} Lv{tier} ({colony.Cite("jewellery_tables.csv")}) x {f} ({grade}); requirement Bare-hand {WeaponTierLevel(tier)} [estimate]");
                item.Basis = "derived";
                item.Open.Add("stats");
                item.Open.Add("requirement");
                item.Open.Add("price");
                return;
            }
        }
        CatalogEstimate(item, "no research row for this jewellery (named set / purified relic); catalogue guess");
    }

    private static int? Bonus(string text, string stat, double factor)
    {
        Match m = Regex.Match(text, @"(?:^|[ ,;])" + Regex.Escape(stat) + @"\s*\+?(\d+)", RegexOptions.IgnoreCase);
        return m.Success ? (int)Math.Round(int.Parse(m.Groups[1].Value) * factor) : null;
    }

    private static void SetStat(ItemWork item, string prop, int? value)
    {
        if (value is int v && v > 0) item.Props[prop] = v;
        else item.Props.Remove(prop);
    }

    // ---------------------------------------------------------------- named and refined gear

    private void NamedGear(ItemWork item)
    {
        string goods = item.Row["goods_type"];
        bool weapon = WeaponTypes.ContainsKey(goods);
        item.Props["ItemType"] = 10;
        CatalogEstimate(item, weapon ? "named / Refined weapon = base article x 1.2-1.3 (catalogue)" : "Refined helmet / suit = base article x 1.2 (catalogue)");
        CopyBase(item, "WearProp", "WearModel", "WearModelF", "Weight", "DFG", "DFGMax", "WearColor");
        item.Basis = "estimate";
        if (item.Found is not { } own) return;
        // Own research row (IGG 2007 Refined Lord Helmet, Fandom Refined Overlord's Axe).
        bool any = false;
        if (own.Int("defence") is int df) { item.Props["AddDF"] = df; any = true; }
        if (own.Int("hp") is int hp) { item.Props["AddMaxHP"] = hp; any = true; }
        if (own.Int("hit") is int hit) { item.Props["AddHitRatio"] = hit; any = true; }
        if (own.Int("durability") is int dur) { item.Props["DFG"] = dur; item.Props["DFGMax"] = dur; any = true; }
        if (own.Int("attack") is int at)
        {
            // Fandom's Refined Overlord's Axe (Attack 152, Axe-playing 64) is a later rebalance: the 2007 Overlord Axe it refines
            // has Attack 221 at Axe 91, so the attack and requirement stay derived; hit and durability are taken.
            item.Sources.Add($"research Attack {at} / {own["need_skill"]} {own["need_skill_level"]} not applied (later version, below the base article)");
        }
        if (goods is "Hat" && own.Int("need_skill_level") is int need && own.Int("defence") != null)
        {
            item.Props["NeedSkill"] = "SKILL_SEABATTLE";
            item.Props["NeedSkillLevel"] = need;
            item.Props.Remove("AddAT");
        }
        if (own.Int("price") is int price && price > 0)
        {
            item.Price = price;
            item.PriceTag = "price " + price + " " + own.Cite("items_found.csv");
            item.Open.Remove("price");
        }
        if (!any) return;
        item.Sources.Add("stats " + own.Cite("items_found.csv"));
        bool full = goods == "Hat" && own.Int("defence") != null;
        item.Basis = full ? "researched" : "derived";
        if (full) item.Open.Remove("stats");
    }

    // ---------------------------------------------------------------- ship equipment and plain articles

    private void ShipEquipment(ItemWork item, List<ItemCsv.Row> ships)
    {
        string goods = item.Row["goods_type"];
        item.Props["ItemType"] = 13;
        item.Props["Kind"] = 0;
        item.Props["Weight"] = 50;
        ItemCsv.Row? own = item.Found;
        ItemCsv.Row? table = goods == "Figurehead"
            ? ships.FirstOrDefault(r => r["kind"] == "figurehead" && Norm(Regex.Replace(r["name"], @"\(.*?\)", "")) == Norm(NameOf(item.Key)))
            : ships.FirstOrDefault(r => r["kind"] == "ship_armour" && Norm(r["name"]) == Norm(NameOf(item.Key)));
        bool derived = false;
        if (table == null && goods == "Ship Armor")
        {
            // IDName00004301 "Armour": unresolved name; the level-1 Ship Armour row [estimate].
            table = ships.FirstOrDefault(r => r["kind"] == "ship_armour" && r["level"] == "1");
            derived = true;
        }
        if (table == null)
        {
            Article(item);
            return;
        }
        int level = int.TryParse(table["level"], out int l) ? l : 1;
        item.Props["Level"] = level;
        item.Props["NeedShipLevel"] = level;
        string stats = table["stats"];
        if (Regex.Match(stats, @"weight (\d+)") is { Success: true } w) item.Props["Weight"] = int.Parse(w.Groups[1].Value);
        foreach ((string prop, string pattern) in new[]
        {
            ("ArmourHull", @"hull damage reduction (\d+)"), ("ArmourSail", @"sail damage reduction (\d+)"), ("ArmourRam", @"ram damage reduction (\d+)"),
            ("AddCannons", @"cannons \+(\d+)"), ("AddShipLoad", @"load \+(\d+)"), ("AddHull", @"hull \+(\d+)"), ("AddSail", @"sail \+(\d+)"),
            ("AddSailors", @"sailors \+(\d+)"), ("ResistBurn", @"burn resist (\d+)%"), ("ResistSmoke", @"smoke resist (\d+)%"), ("ResistStorm", @"storm resist (\d+)%"),
            ("UpgradeExp", @"upgrade exp (\d+)"),
        })
            if (Regex.Match(stats, pattern) is { Success: true } hit) item.Props[prop] = int.Parse(hit.Groups[1].Value);
        if (int.TryParse(table["durability"], out int durability) && durability > 0)
        {
            item.Props["DFG"] = durability;
            item.Props["DFGMax"] = durability;
        }
        // a figurehead keeps ShipFittingTables' price, the 52pk value over ten: merchants paid about 120,000 for a level 6 one
        // in 2008 (forums-en/items_found.csv) and 3,784 for a Fire Dolphin in BBO, where 52pk lists 1,206,430 and 37,836
        VoyageCentury.Core.Data.FigureheadRow? figurehead = VoyageCentury.Core.Data.ShipFittingTables.Figurehead(item.Key);
        if (figurehead != null)
        {
            item.Price = figurehead.Price;
            item.PriceTag = "price " + figurehead.Price + " (a tenth of the 52pk value, ShipFittingTables)";
        }
        else if (int.TryParse(table["price"], out int price) && price > 0)
        {
            item.Price = price;
            item.PriceTag = "price " + price + " " + table.Cite("ship_equipment_tables.csv");
        }
        item.Sources.Add((derived ? "unresolved 'Armour': the level-1 Ship Armour row " : "stats ") + table.Cite("ship_equipment_tables.csv")
            + (goods == "Figurehead" ? "; the server does not apply figurehead bonuses yet" : "; the server does not model ship armour yet"));
        item.Basis = derived ? "derived" : "researched";
        if (derived) item.Open.Add("identity and stats");
        if (own != null) item.Sources.Add(own.Cite("items_found.csv"));
    }

    /// <summary>Materials, quest tokens, boxes and logbooks: type and icon only; prices keep the generator's rule [estimate].</summary>
    private void Article(ItemWork item)
    {
        item.Basis = item.Found != null ? "derived" : "estimate";
        if (item.Found is { } own)
        {
            if (own.Int("need_skill_level") is int craft && item.Row["goods_type"] == "Material") item.Props["Level"] = Math.Max(1, Math.Min(10, (craft + 9) / 10));
            item.Sources.Add("type " + own.Cite("items_found.csv"));
        }
        if (item.Props.GetValueOrDefault("GoodsType") is "Logbook")
        {
            item.Open.Add("icon (book 140803; FindingPhoto has the client picture)");
            item.Open.Add("price");
            return;
        }
        item.Open.Add("price");
        if (item.Row["goods_type"] == "Task" && Regex.IsMatch(NameOf(item.Key), @"Box|Chest|Bag|Sack|Stocking|Reward", RegexOptions.IgnoreCase)) item.Open.Add("contents / right-click use");
        else if (item.Found == null) item.Open.Add("what it is / where it comes from");
    }

    // ---------------------------------------------------------------- rams and hooks

    /// <summary>Grappling hooks: durability and prices of the WikiHouse table (300-3000, 50-45,000) [research high]; rams keep
    /// their prices (the table has none) and get the numbered ram icons 130201-130210; hooks 190575-190584 [estimate].</summary>
    private void ApplyShipArmResearch(List<ItemCsv.Row> ships)
    {
        foreach ((string key, string type, int level, _) in _shipArms)
        {
            if (!_itemProps.TryGetValue(key, out Dictionary<string, object>? props) || !_goods.TryGetValue(key, out GoodsOut? goods)) continue;
            if (type == "Ram")
            {
                goods.Photo = 130200 + level;
                if (ships.FirstOrDefault(r => r["kind"] == "ram" && r["level"] == level.ToString(CultureInfo.InvariantCulture)) is { } ram
                    && int.TryParse(ram["durability"], out int rd))
                {
                    props["DFG"] = rd;
                    props["DFGMax"] = rd;
                    _goodsSources[key] += "; durability " + ram.Cite("ship_equipment_tables.csv") + "; photo 1302xx ram icon by level [estimate]";
                }
                continue;
            }
            if (type != "Hook") continue;
            goods.Photo = 190574 + level;
            if (ships.FirstOrDefault(r => r["kind"] == "grapple_hook" && r["level"] == level.ToString(CultureInfo.InvariantCulture)) is not { } hook) continue;
            if (int.TryParse(hook["durability"], out int hd)) { props["DFG"] = hd; props["DFGMax"] = hd; }
            if (int.TryParse(hook["price"], out int hp)) goods.Price = hp;
            props["Weight"] = 50;
            _goodsSources[key] += "; durability, price, weight " + hook.Cite("ship_equipment_tables.csv") + "; photo 1905xx hook icon by level [estimate]";
        }
    }

    /// <summary>Any other generated article still on the cannonball icon (190101) gets the icon of its type [estimate];
    /// ammunition keeps it (190101-190107 are cannonballs).</summary>
    private int SweepPlaceholderPhotos()
    {
        int swept = 0;
        foreach ((string key, GoodsOut goods) in _goods)
        {
            if (goods.Photo != PlaceholderPhoto) continue;
            string type = _itemProps.TryGetValue(key, out Dictionary<string, object>? props) ? props.GetValueOrDefault("GoodsType") as string ?? "" : "";
            if (type == "Ammunition") continue;
            goods.Photo = _stuffPhotos.TryGetValue(key, out int stuff) ? stuff : type switch
            {
                "Logbook" => 140803,
                "Material" => 190162,
                "Ship Part" => 190232,
                _ => Regex.IsMatch(NameOf(key), @"letter|note|paper", RegexOptions.IgnoreCase) ? 140802 : Regex.IsMatch(NameOf(key), @"\bkey\b", RegexOptions.IgnoreCase) ? 140806 : 140817,
            };
            _goodsSources[key] = (_goodsSources.GetValueOrDefault(key) ?? "") + $"; photo {goods.Photo} by type '{type}' (was the 190101 cannonball placeholder) [estimate]";
            swept++;
        }
        return swept;
    }

    // ---------------------------------------------------------------- choice rewards

    /// <summary>
    /// choice_reward_quests_070_client.csv: 28 NewTask reward lines are true "choose one". A quest the journal pass built for
    /// such a line without RewardChoice gets it; quests flagged by the server's own reading but listed there as fixed bundles
    /// keep the flag when the reward text says "one of" / "corresponding profession" (747) or lists one weapon per class (842).
    /// </summary>
    private void ReconcileChoiceRewards(string path)
    {
        if (!File.Exists(path)) return;
        int flagged = 0, absent = 0, kept = 0;
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            if (!int.TryParse(row["quest_id"].Split('-').Last(), out int id)) continue;
            QuestOut? quest = _quests.FirstOrDefault(q => q.Id == id && q.Name.Trim().Equals(row["title"].Trim(), StringComparison.OrdinalIgnoreCase))
                ?? _quests.FirstOrDefault(q => q.Id == id && q.RewardItems != null && row["items"].Split(' ').Intersect(q.RewardItems.Select(r => r.Name)).Any());
            bool choose = row["kind"].StartsWith("choose-one", StringComparison.Ordinal);
            if (quest == null)
            {
                if (choose) absent++;
                continue;
            }
            if (choose && quest.RewardChoice != true && quest.RewardItems is { Count: > 1 })
            {
                quest.RewardChoice = true;
                quest.Source += "; choose one " + row.Cite("choice_reward_quests_070_client.csv");
                flagged++;
            }
            else if (!choose && quest.RewardChoice == true) kept++;
        }
        _notes.Add($"0.70 choice rewards: {flagged} quest(s) newly flagged choose-one, {kept} kept although listed as fixed (one weapon per class), {absent} choose-one line(s) without a server quest");
    }

    // ---------------------------------------------------------------- outputs

    private void WriteItemGaps(string path)
    {
        var text = new StringBuilder("key,family,name,missing_fields,current_values,current_source\n");
        foreach (ItemGap gap in _itemGaps.OrderBy(g => g.Family, StringComparer.Ordinal).ThenBy(g => g.Key, StringComparer.Ordinal))
            text.Append(string.Join(",", new[] { gap.Key, gap.Family, gap.Name, gap.Missing, gap.Values, gap.Source }.Select(ItemCsv.Escape))).Append('\n');
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }
}

/// <summary>The 2007 IGG English ladders (shop clothes/hats, Officer weapons) and the vc.woniu 2012 quest-gear ladders.</summary>
internal sealed class GearLadders
{
    public sealed record Stat(int Level, double Attack, double Hit, double Hp, double Defence, double Dodge, double Sp, double Price, ItemCsv.Row Row)
    {
        public double Get(string stat) => stat switch
        {
            "attack" => Attack, "hit" => Hit, "hp" => Hp, "defence" => Defence, "dodge" => Dodge, "sp" => Sp, "price" => Price, _ => 0,
        };

        public string Cite(string file) => Row.Cite(file);
    }

    private readonly Dictionary<string, List<Stat>> _officer = new();
    private readonly Dictionary<string, List<Stat>> _shop = new();
    private readonly Dictionary<string, List<Stat>> _woniu = new();

    public GearLadders(List<ItemCsv.Row> rows)
    {
        foreach (ItemCsv.Row row in rows)
        {
            string table = row["source_table"];
            int? level = row.Int("level");
            if (level is not int l) continue;
            var stat = new Stat(l, row.Num("attack"), row.Num("hit"), row.Num("hp"), row.Num("defence"), row.Num("dodge"),
                Regex.Match(row["other"], @"SP\(精力\)=(\d+)") is { Success: true } sp ? double.Parse(sp.Groups[1].Value, CultureInfo.InvariantCulture) : 0,
                row.Num("price"), row);
            if (table.StartsWith("vc.igg.com", StringComparison.Ordinal))
            {
                string kind = row["kind"];
                if (kind is "Falchion" or "Sword" or "Axe" or "Gun")
                {
                    if (stat.Hit > 0 && l <= 91) Add(_officer, kind, stat);
                }
                else if (kind is "Clothes" or "Hat" && SkillOf(row["need_skill"]) is { } skill) Add(_shop, kind + "|" + skill, stat);
            }
            else if (Regex.Match(table, @"zbdj_(\w+)\.html") is { Success: true } m && row["grade"].Length > 0)
            {
                string slot = row["kind"].Contains("helmet", StringComparison.OrdinalIgnoreCase) ? "hat" : "body";
                Add(_woniu, m.Groups[1].Value + "|" + slot + "|" + row["grade"], stat);
            }
        }
        var pairs = new List<double>();
        foreach (string key in _woniu.Keys.Where(k => k.EndsWith("|body|Superior", StringComparison.Ordinal)))
            foreach (Stat sup in _woniu[key])
                if (_woniu.GetValueOrDefault(key.Replace("Superior", "Old"))?.FirstOrDefault(o => o.Level == sup.Level) is { Attack: > 0 } old && sup.Attack > 0)
                    pairs.Add(sup.Attack / old.Attack);
        SuperiorOverOld = pairs.Count > 0 ? Math.Round(pairs.Average(), 3) : 1.2;
    }

    /// <summary>Superior / Old attack of the 2012 weapon tables (same line and level), averaged.</summary>
    public double SuperiorOverOld { get; }

    private static void Add(Dictionary<string, List<Stat>> map, string key, Stat stat)
    {
        if (!map.TryGetValue(key, out List<Stat>? list)) map[key] = list = new List<Stat>();
        if (list.All(s => s.Level != stat.Level)) list.Add(stat);
        list.Sort((a, b) => a.Level.CompareTo(b.Level));
    }

    private static string? SkillOf(string need) => need switch
    {
        _ when need.StartsWith("Sea battle", StringComparison.OrdinalIgnoreCase) => "SKILL_SEABATTLE",
        _ when need.StartsWith("Voyage level", StringComparison.OrdinalIgnoreCase) => "SKILL_NAVIGATE",
        _ when need.StartsWith("Eloquence", StringComparison.OrdinalIgnoreCase) => "SKILL_SPEECHCRAFT",
        _ when need.StartsWith("Bare-handed", StringComparison.OrdinalIgnoreCase) => "SKILL_HAND",
        _ => null,
    };

    /// <summary>Linear interpolation over the levels of a ladder (clamped at its ends); 0 for an empty ladder.</summary>
    public static double Interp(IReadOnlyList<Stat>? ladder, string stat, int level)
    {
        var points = ladder?.Where(s => s.Get(stat) > 0).ToList() ?? new List<Stat>();
        if (points.Count == 0) return 0;
        if (level <= points[0].Level) return points[0].Get(stat);
        if (level >= points[^1].Level) return points[^1].Get(stat);
        for (int i = 1; i < points.Count; i++)
        {
            if (points[i].Level < level) continue;
            Stat a = points[i - 1], b = points[i];
            return a.Get(stat) + (b.Get(stat) - a.Get(stat)) * (level - a.Level) / (b.Level - a.Level);
        }
        return points[^1].Get(stat);
    }

    public double Officer(string type, string stat, int level) => Interp(_officer.GetValueOrDefault(type), stat, level);

    public double OfficerPrice(string type, int level) => Interp(_officer.GetValueOrDefault(type), "price", level);

    public string OfficerCite(string type)
        => _officer.GetValueOrDefault(type)?.FirstOrDefault() is { } first ? first.Cite("reference_equipment_tables.csv") : "IGG Officer ladder missing";

    public double Shop(string kind, string skill, string stat, int level) => Interp(_shop.GetValueOrDefault(kind + "|" + skill), stat, level);

    public Stat? WoniuWeapon(string table, string grade, int level)
        => _woniu.GetValueOrDefault(table + "|body|" + grade)?.FirstOrDefault(s => s.Level == level);

    /// <summary>2012 value of a weapon line, grade and level: the row, else the Old ladder (interpolated; below the line's first
    /// level scaled from the one-hand line) times the grade factor.</summary>
    private double WoniuWeaponValue(string table, string baseTable, string grade, int level, string stat)
    {
        if (WoniuWeapon(table, grade, level) is { } row && row.Get(stat) > 0) return row.Get(stat);
        List<Stat>? old = _woniu.GetValueOrDefault(table + "|body|Old");
        double value;
        if (old is { Count: > 0 } && level >= old[0].Level) value = Interp(old, stat, level);
        else
        {
            double scale = old is { Count: > 0 } && Interp(_woniu.GetValueOrDefault(baseTable + "|body|Old"), stat, old[0].Level) is > 0 and double b
                ? old[0].Get(stat) / b : 1;
            value = Interp(_woniu.GetValueOrDefault(baseTable + "|body|Old"), stat, level) * scale;
        }
        return value * grade switch { "Superior" => SuperiorOverOld, "Ordinary" => (1 + SuperiorOverOld) / 2, _ => 1 };
    }

    /// <summary>Line/grade value over the one-hand Ordinary value at the same level (the IGG Officer line is the Ordinary one-hand).</summary>
    public double WeaponRatio(string table, string baseTable, string grade, int level, string stat)
    {
        double reference = WoniuWeaponValue(baseTable, baseTable, "Ordinary", level, stat);
        return reference > 0 ? WoniuWeaponValue(table, baseTable, grade, level, stat) / reference : 1;
    }

    public Stat? WoniuOutfit(string table, string slot, string grade, int level)
        => _woniu.GetValueOrDefault(table + "|" + slot + "|" + grade)?.FirstOrDefault(s => s.Level == level);

    public double WoniuOutfitValue(string table, string slot, string grade, int level, string stat)
    {
        if (WoniuOutfit(table, slot, grade, level) is { } row && row.Get(stat) > 0) return row.Get(stat);
        double value = Interp(_woniu.GetValueOrDefault(table + "|" + slot + "|" + grade), stat, level);
        if (value > 0) return value;
        double ordinary = Interp(_woniu.GetValueOrDefault(table + "|" + slot + "|Ordinary"), stat, level);
        return ordinary * grade switch { "Superior" => 1.15, "Old" => 0.88, _ => 1 };
    }
}

/// <summary>Minimal RFC 4180 CSV reader/writer for the research tables (quoted cells with commas, quotes and newlines).</summary>
internal static class ItemCsv
{
    public sealed class Row
    {
        private readonly Dictionary<string, string> _cells;

        public Row(int index, Dictionary<string, string> cells)
        {
            Index = index;
            _cells = cells;
        }

        public int Index { get; }

        public string this[string column] => _cells.TryGetValue(column, out string? value) ? value.Trim() : "";

        public int? Int(string column)
        {
            Match m = Regex.Match(this[column].Replace(",", ""), @"^-?\d+");
            return m.Success ? int.Parse(m.Value, CultureInfo.InvariantCulture) : null;
        }

        public double Num(string column) => Int(column) ?? 0;

        public string Cite(string file)
        {
            string url = this["source_url"].Split('|')[0].Trim();
            string version = this["source_date_or_version"];
            string confidence = this["confidence"];
            return $"{file} #{Index + 2}" + (url.Length > 0 ? $" ({url}{(version.Length > 0 ? ", " + version : "")})" : "") + (confidence.Length > 0 ? $" [{confidence}]" : "");
        }
    }

    public static List<Row> Read(string path)
    {
        var rows = new List<Row>();
        if (!File.Exists(path)) return rows;
        string text = File.ReadAllText(path);
        var records = new List<List<string>>();
        var record = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
                continue;
            }
            switch (c)
            {
                case '"': quoted = true; break;
                case ',': record.Add(cell.ToString()); cell.Clear(); break;
                case '\r': break;
                case '\n':
                    record.Add(cell.ToString());
                    cell.Clear();
                    records.Add(record);
                    record = new List<string>();
                    break;
                default: cell.Append(c); break;
            }
        }
        if (cell.Length > 0 || record.Count > 0)
        {
            record.Add(cell.ToString());
            records.Add(record);
        }
        if (records.Count == 0) return rows;
        List<string> header = records[0].Select(h => h.Trim().TrimStart('﻿')).ToList();
        for (int r = 1; r < records.Count; r++)
        {
            if (records[r].Count < 2) continue;
            var cells = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int c = 0; c < header.Count; c++) cells[header[c]] = c < records[r].Count ? HiddenCells.Reveal(records[r][c]) : "";
            rows.Add(new Row(r - 1, cells));
        }
        return rows;
    }

    public static string Escape(string value)
        => value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
}
