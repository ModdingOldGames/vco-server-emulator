using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// 0.70 item research, part 2 (data/game/research-070/items/REPORT_ITEMS_PART2.md): applied over part 1 where it beats the
/// current value (a part-2 [medium] or [low] row beats our [estimate]). Sources: items_found_part2.csv, jewellery_tables_part2.csv,
/// ship_equipment_tables_part2.csv, equipment_rules_part2.csv.
/// - Refined weapons: Attack, Hit, durability 1500 and price of the 52pk 2007-10-28 Tortuga shop list (Chinese server) [medium];
///   the required skill level follows the IGG English forum where it differs (Refined Katana Falchion 54, not 65), because the
///   0.70 client is the IGG English one; Tortuga's 61-91 shop weapons are "不可维修" (equipment_rules_part2.csv) -> Unrepairable.
///   The three 51-tier Refined weapons (Flame Dragon ingredients) are the same ladder extrapolated [estimate].
/// - Treasure weapons: stats of their own row (Sword of Damocles), else re-derived at the Dragon-recipe level tag (e.g. Muramasa 81):
///   Refined ladder of the type at that level x (Sword of Damocles / Refined Sword ladder at 75) [estimate].
/// - The 14 named suits are the Sea battle line (Pilot 48, Guardian 58, Executer 93 [medium/low]); other suits interpolated [estimate].
/// - Refined helmets Knight 61 / Templar 71 / Lord 81 / Ares 91 and their Tortuga prices (inferred, [low]; Lord [medium]).
/// - Jewellery sets: Bare-hand requirement [low] and Evidence-of-Hunt exchange cost (not modelled: noted in the source).
/// - Treasure jewellery (Pure Gold Mask, Mask of Prince Lanting, Crown of Thorns) never loses durability: NoWear = 1.
/// - Ship gear Lv7-10 (cannon, ram, grapple, ship armour): checked against the values in use; conflicts are noted.
/// </summary>
public sealed partial class Generator
{
    private const string Found2File = "items_found_part2.csv";
    private const string Jewel2File = "jewellery_tables_part2.csv";
    private const string Ship2File = "ship_equipment_tables_part2.csv";
    private const string TortugaShop = "hhsj.52pk.com/shtml/20071031/209012";

    private sealed class ItemResearchPart2
    {
        public Dictionary<string, List<ItemCsv.Row>> Rows { get; } = new(StringComparer.Ordinal);
        /// <summary>Refined weapon ladder per goods type: (skill level, Attack, Hit, price, row), Chinese 2007 Tortuga list.</summary>
        public Dictionary<string, List<(int Level, double Attack, double Hit, double Price)>> Refined { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, (int? BareHand, int? Cost, string CostText, bool NoWear, ItemCsv.Row Row)> Jewels { get; } = new(StringComparer.Ordinal);
        public List<ItemCsv.Row> Ships { get; } = new();
        /// <summary>Sword of Damocles Attack over the Refined Sword ladder at its level (treasure over Refined).</summary>
        public double TreasureFactor { get; set; } = 1.2;
        public string TreasureFactorText { get; set; } = "";
        /// <summary>Named suits with their own row: skill level -> (Defence, Dodge).</summary>
        public List<(int Level, double Defence, double Dodge)> Suits { get; } = new();
        public int Applied { get; set; }
        public SortedDictionary<string, int> AppliedByFamily { get; } = new(StringComparer.Ordinal);
        public List<string> Conflicts { get; } = new();
    }

    private ItemResearchPart2? _part2;

    private static IEnumerable<string> ExpandPart2Key(string key)
    {
        // "IDName00000561/566" = IDName00000561 and IDName00000566; "cbtsp1..5" is not a key.
        Match pair = Regex.Match(key, @"^([A-Za-z_]+?)(\d+)/(\d+)$");
        if (pair.Success)
        {
            string a = pair.Groups[2].Value, b = pair.Groups[3].Value;
            yield return pair.Groups[1].Value + a;
            yield return pair.Groups[1].Value + a[..(a.Length - b.Length)] + b;
            yield break;
        }
        if (!key.Contains("..", StringComparison.Ordinal)) yield return key;
    }

    /// <summary>"58.5万 (=585000)" / "90万" / "41.5万 (inferred)" / "585000" -> silver.</summary>
    private static int? Part2Price(string text)
    {
        if (Regex.Match(text, @"\(=(\d+)\)") is { Success: true } exact) return int.Parse(exact.Groups[1].Value, CultureInfo.InvariantCulture);
        if (Regex.Match(text, @"(\d+(?:\.\d+)?)\s*万") is { Success: true } wan) return (int)Math.Round(double.Parse(wan.Groups[1].Value, CultureInfo.InvariantCulture) * 10000);
        if (Regex.Match(text, @"^(\d+(?:\.\d+)?)\s*W\b", RegexOptions.IgnoreCase) is { Success: true } w) return (int)Math.Round(double.Parse(w.Groups[1].Value, CultureInfo.InvariantCulture) * 10000);
        return Regex.Match(text.Replace(",", ""), @"^\d+") is { Success: true } n ? int.Parse(n.Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Item level of a skill requirement: 1-10 -> 1, 51 -> 6, 65 -> 7, 95 -> 10, 115 -> 12 (WeaponTierLevel inverted).</summary>
    private static int TierOfSkill(int skill) => Math.Clamp((skill - 1) / 10 + 1, 1, 12);

    /// <summary>Part 2 replaced the catalogue's stat guess: drop its "stats: ..." line; durability no longer comes from the base article.</summary>
    private static void Supersede(ItemWork item, bool durability)
    {
        item.Sources.RemoveAll(s => s.StartsWith("stats: ", StringComparison.Ordinal) && s.EndsWith("[estimate]", StringComparison.Ordinal));
        if (!durability) return;
        for (int i = 0; i < item.Sources.Count; i++)
            item.Sources[i] = item.Sources[i].Replace("model/slot/weight/durability of", "model/slot/weight of", StringComparison.Ordinal);
    }

    private static int? LeadingInt(string text) => Regex.Match(text, @"^\s*(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>Linear through the nearest two points (extrapolated beyond the ends).</summary>
    private static double Ladder(IReadOnlyList<(int Level, double Value)> points, int level)
    {
        if (points.Count == 0) return 0;
        if (points.Count == 1) return points[0].Value;
        int i = 1;
        while (i < points.Count - 1 && points[i].Level < level) i++;
        (int la, double va) = points[i - 1];
        (int lb, double vb) = points[i];
        return lb == la ? va : va + (vb - va) * (level - la) / (lb - la);
    }

    private static double RefinedAt(ItemResearchPart2 p, string goods, int level, Func<(int Level, double Attack, double Hit, double Price), double> stat)
        => p.Refined.TryGetValue(goods, out var ladder) ? Ladder(ladder.Select(r => (r.Level, stat(r))).ToList(), level) : 0;

    private ItemResearchPart2 LoadItemResearchPart2(string folder)
    {
        var p = new ItemResearchPart2();
        foreach (ItemCsv.Row row in ItemCsv.Read(Path.Combine(folder, Found2File)))
            foreach (string key in ExpandPart2Key(row["item_key"]))
            {
                if (!p.Rows.TryGetValue(key, out List<ItemCsv.Row>? list)) p.Rows[key] = list = new List<ItemCsv.Row>();
                list.Add(row);
            }
        foreach (ItemCsv.Row row in p.Rows.Values.SelectMany(r => r).Distinct())
        {
            if (row["family"] == "named_weapon" && row["english_name"].StartsWith("Refined", StringComparison.Ordinal) && row.Int("attack") is int at
                && row.Int("need_skill_level") is int need && row["source_url"].Contains(TortugaShop, StringComparison.Ordinal)
                && _catalogGoods.GetValueOrDefault(row["item_key"]) is { } goods)
            {
                if (!p.Refined.TryGetValue(goods, out var ladder)) p.Refined[goods] = ladder = new();
                ladder.Add((need, at, row.Num("hit"), Part2Price(row["price"]) ?? 0));
                ladder.Sort((a, b) => a.Level.CompareTo(b.Level));
            }
            if (row["family"] == "armour_hat" && row["slot"] == "body" && row.Int("defence") is int df && row.Int("need_skill_level") is int suit)
                p.Suits.Add((suit, df, row.Num("dodge")));
        }
        p.Suits.Sort((a, b) => a.Level.CompareTo(b.Level));
        if (p.Rows.GetValueOrDefault("IDName00000373")?.FirstOrDefault(r => r.Int("attack") != null) is { } damocles
            && RefinedAt(p, "Sword", damocles.Int("need_skill_level") ?? 75, r => r.Attack) is > 0 and double refined)
        {
            p.TreasureFactor = Math.Round(damocles.Num("attack") / refined, 3);
            p.TreasureFactorText = $"x {p.TreasureFactor:0.###} (Sword of Damocles Attack {damocles.Num("attack")} / Refined Sword ladder {refined:0.#} at {damocles.Int("need_skill_level")})";
        }

        foreach (ItemCsv.Row row in ItemCsv.Read(Path.Combine(folder, Jewel2File)))
        {
            var ids = new List<string>();
            foreach (Match m in Regex.Matches(row["name"], @"EspRes(\d{6})(?:-(\d{3}))?"))
            {
                int first = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                int last = m.Groups[2].Success ? first / 1000 * 1000 + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : first;
                for (int n = first; n <= last; n++) ids.Add("EspRes" + n.ToString("D6", CultureInfo.InvariantCulture));
            }
            string price = row["price"].Split(" vs ")[0].Split(';')[0];
            var costs = Regex.Matches(price, @"\d+").Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
            // "Barehand 95" / "Bare Hand 115"; the 110 trio ("Sea battle 110 + Bare-hand 110") keeps part 1's double requirement.
            int? bare = !row["level"].Contains("Sea", StringComparison.OrdinalIgnoreCase)
                && Regex.Match(row["level"], @"bare\W*hand\s*(\d+)", RegexOptions.IgnoreCase) is { Success: true } b ? int.Parse(b.Groups[1].Value, CultureInfo.InvariantCulture) : null;
            bool noWear = row["bonuses"].Contains("no durability loss", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < ids.Count; i++)
                p.Jewels.TryAdd(ids[i], (bare, i < costs.Count ? costs[i] : null, row["price"], noWear, row));
        }
        p.Ships.AddRange(ItemCsv.Read(Path.Combine(folder, Ship2File)));
        return p;
    }

    /// <summary>Catalogue goods type per key (filled from item_catalog_070.csv before part 2 loads).</summary>
    private readonly Dictionary<string, string> _catalogGoods = new(StringComparer.Ordinal);

    private void ApplyItemResearchPart2(ItemWork item)
    {
        if (_part2 is not { } p) return;
        bool applied = item.Family switch
        {
            "named_weapon" => Part2Weapon(item, p),
            "armour_hat" => Part2Outfit(item, p),
            "quest_weapon" => Part2QuestWeapon(item, p),
            "jewellery_or_relic" => Part2Jewel(item, p),
            "ship_equipment" => Part2ShipArmour(item, p),
            _ => Part2Article(item, p),
        };
        if (!applied) return;
        p.Applied++;
        p.AppliedByFamily[item.Family] = p.AppliedByFamily.GetValueOrDefault(item.Family) + 1;
    }

    private bool Part2Weapon(ItemWork item, ItemResearchPart2 p)
    {
        List<ItemCsv.Row> rows = p.Rows.GetValueOrDefault(item.Key) ?? new();
        if (rows.Count == 0) return false;
        string goods = item.Row["goods_type"];
        if (!WeaponTypes.TryGetValue(goods, out var type)) return false;
        ItemCsv.Row first = rows[0];
        string identity = first["chinese_name"].Length > 0 ? $"Chinese name {first["chinese_name"]} {first.Cite(Found2File)}" : "identity " + first.Cite(Found2File);
        bool refined = item.Row["english_name"].StartsWith("Refined", StringComparison.Ordinal);

        if (rows.FirstOrDefault(r => r.Int("attack") != null) is { } stat)
        {
            int chinese = stat.Int("need_skill_level") ?? 0;
            ItemCsv.Row? igg = rows.FirstOrDefault(r => r != stat && r["source_url"].Contains("igg.com", StringComparison.Ordinal) && r.Int("need_skill_level") != null);
            int need = igg?.Int("need_skill_level") ?? chinese;
            item.Props["NeedSkill"] = type.Skill;
            item.Props["NeedSkillLevel"] = need;
            item.Props["Level"] = TierOfSkill(chinese);
            SetStat(item, "AddAT", stat.Int("attack"));
            SetStat(item, "AddHitRatio", stat.Int("hit"));
            int? hpBonus = LeadingInt(stat["hp"].TrimStart('+'));
            SetStat(item, "AddMaxHP", hpBonus);
            if (stat.Int("durability") is int dur)
            {
                item.Props["DFG"] = dur;
                item.Props["DFGMax"] = dur;
                item.Open.Remove("durability");
            }
            item.Sources.Add($"part 2: Attack {stat["attack"]}, Hit {stat["hit"]}" + (hpBonus is int hp ? $", HP +{hp}" : "")
                + (stat.Int("durability") is int d ? $", durability {d}" : "") + $", {stat["need_skill"]} {chinese} {stat.Cite(Found2File)}");
            if (igg != null && need != chinese)
            {
                item.Sources.Add($"required {type.Skill} {need} from the IGG English forum {igg.Cite(Found2File)}, not the Chinese 2007 Tortuga {chinese}: "
                    + "the 0.70 client is the IGG English one (conflict kept; Level stays the Chinese tier)");
                p.Conflicts.Add($"{item.Key} {NameOf(item.Key)}: required {stat["need_skill"]} {need} (IGG English forum, used) vs {chinese} (Chinese 2007 Tortuga)");
            }
            if (stat["special_effect"].Length > 0) item.Sources.Add("special effect not modelled by the server: " + stat["special_effect"]);
            if (Part2Price(stat["price"]) is int price && price > 0)
            {
                item.Price = price;
                item.PriceTag = $"price {price} ({stat["price"].Split(' ')[0]}) {stat.Cite(Found2File)}";
                item.Open.Remove("price");
            }
            if (refined && stat["source_url"].Contains(TortugaShop, StringComparison.Ordinal))
            {
                item.Props["Unrepairable"] = 1;
                item.Sources.Add("Unrepairable: Tortuga's 61/71/81/91 shop weapons (same prices) are 不可维修 (equipment_rules_part2.csv #3, 2007-10-28 Chinese) [medium]; equip-bound (装备绑定) is not modelled");
            }
            else if (!refined && RefinedAt(p, goods, chinese, r => r.Price) is > 0 and double ladderPrice)
            {
                int estimate = (int)Math.Round(ladderPrice * p.TreasureFactor / 1000) * 1000;
                item.Price = estimate;
                item.PriceTag = $"price {estimate} = Refined {goods} price ladder at {chinese} x {p.TreasureFactor:0.###} [estimate]";
            }
            Supersede(item, stat.Int("durability") != null);
            bool low = stat["confidence"] == "low";
            if (!low) item.Open.Remove("stats");
            item.Basis = low ? "derived" : "researched";
            if (first != stat) item.Sources.Add(identity);
            return true;
        }

        // Recipe level tag: "81 (recipe tag)", "95?", or the Refined "真砍刀 (51)".
        int? tag = LeadingInt(first["need_skill_level"]) ?? (Regex.Match(first["chinese_name"], @"\((\d+)\)") is { Success: true } t ? int.Parse(t.Groups[1].Value, CultureInfo.InvariantCulture) : null);
        if (tag is not int level || !p.Refined.ContainsKey(goods))
        {
            item.Sources.Add($"part 2: {identity}; {first["obtained_from"]} {first["notes"]}".TrimEnd() + " (no level or stats: derived values kept)");
            return true;
        }
        double factor = refined ? 1.0 : p.TreasureFactor;
        int attack = (int)Math.Round(RefinedAt(p, goods, level, r => r.Attack) * factor);
        int hit = (int)Math.Round(RefinedAt(p, goods, level, r => r.Hit));
        int priceAt = (int)Math.Round(RefinedAt(p, goods, level, r => r.Price) * factor / 1000) * 1000;
        int durability = refined ? 1500 : p.Rows.GetValueOrDefault("IDName00000373")?.FirstOrDefault(r => r.Int("durability") != null)?.Int("durability") ?? 3000;
        item.Props["NeedSkill"] = type.Skill;
        item.Props["NeedSkillLevel"] = level;
        item.Props["Level"] = TierOfSkill(level);
        item.Props["AddAT"] = attack;
        item.Props["AddHitRatio"] = hit;
        item.Props["DFG"] = durability;
        item.Props["DFGMax"] = durability;
        item.Price = priceAt;
        item.PriceTag = $"price {priceAt} = Refined {goods} price ladder at {level}" + (refined ? "" : $" x {factor:0.###}") + " [estimate]";
        item.Sources.Add($"part 2: {identity}; Dragon-recipe level {level} [{first["confidence"]}]; Attack {attack} / Hit {hit} re-derived at {level}: Refined {goods} ladder "
            + $"({Found2File}, Chinese 2007 Tortuga [medium])" + (refined ? " extrapolated to the 51 tier" : " " + p.TreasureFactorText)
            + $", durability {durability} of the " + (refined ? "Refined ladder" : "Sword of Damocles") + " [estimate]");
        Supersede(item, true);
        item.Basis = "derived";
        item.Open.Add("stats");
        item.Open.Add("price");
        return true;
    }

    private bool Part2Outfit(ItemWork item, ItemResearchPart2 p)
    {
        string goods = item.Row["goods_type"];
        ItemCsv.Row? own = p.Rows.GetValueOrDefault(item.Key)?.FirstOrDefault();
        if (goods == "Hat")
        {
            if (own == null) return false;
            int? need = LeadingInt(own["need_skill_level"]);
            bool inferred = own["need_skill_level"].Contains("inferred", StringComparison.Ordinal);
            if (need is int n)
            {
                item.Props["NeedSkill"] = "SKILL_SEABATTLE";
                item.Props["NeedSkillLevel"] = n;
                item.Props["Level"] = TierOfSkill(n);
            }
            if (Part2Price(own["price"]) is int price && price > 0)
            {
                if (item.Price == price && !item.Open.Contains("price")) item.Sources.Add($"part 2 agrees: price {price} {own.Cite(Found2File)}");
                else
                {
                    item.Price = price;
                    item.PriceTag = $"price {price} ({own["price"]}: Tortuga 61/71/81/91 sea-battle hats, ladder matched on the Lord Helmet's IGG 900,000) {own.Cite(Found2File)}";
                    item.Open.Remove("price");
                }
            }
            item.Sources.Add($"part 2: Sea battle {need}" + (inferred ? " (inferred from the Knight 61 / Templar 71 / Lord 81 / Ares 91 ladder)" : "") + " " + own.Cite(Found2File));
            return true;
        }
        if (goods != "Clothes" || p.Suits.Count == 0) return false;
        // The named suits are the Sea battle line: own row, else the same suit of the other sex, else the ladder.
        string name = NameOf(item.Key);
        string twinName = name.StartsWith("Male ", StringComparison.Ordinal) ? "Female " + name[5..] : name.StartsWith("Female ", StringComparison.Ordinal) ? "Male " + name[7..] : "";
        ItemCsv.Row? twin = own == null && twinName.Length > 0
            ? p.Rows.Values.SelectMany(r => r).FirstOrDefault(r => r.Int("defence") != null && Regex.Replace(r["english_name"], @"\s*\(probable\)", "") == twinName)
            : null;
        ItemCsv.Row? stat = own?.Int("defence") != null ? own : twin;
        if (stat != null)
        {
            int need = stat.Int("need_skill_level") ?? 0;
            item.Props["NeedSkill"] = "SKILL_SEABATTLE";
            item.Props["NeedSkillLevel"] = need;
            item.Props["Level"] = TierOfSkill(need);
            SetStat(item, "AddDF", stat.Int("defence"));
            SetStat(item, "AddDodgeRatio", stat.Int("dodge"));
            if (stat.Int("durability") is int dur)
            {
                item.Props["DFG"] = dur;
                item.Props["DFGMax"] = dur;
                item.Open.Remove("durability");
            }
            item.Sources.Add($"part 2: Sea battle {need}, Defence {stat["defence"]}, Dodge {stat["dodge"]}" + (stat.Int("durability") is int d ? $", durability {d}" : "")
                + (stat == twin ? $" of the {twinName} (same suit, other sex) [low] " : " ") + stat.Cite(Found2File) + (stat["notes"].Length > 0 ? " (" + stat["notes"] + ")" : ""));
            Supersede(item, stat.Int("durability") != null);
            bool researched = stat == own && own!["confidence"] != "low";
            if (researched) item.Open.Remove("stats");
            item.Basis = researched ? "researched" : "derived";
            return true;
        }
        // No row: the suit's level on the Sea battle ladder of the dated suits (Pilot Lv5 48, Guardian Lv6 58, Executer Lv10 93).
        var levels = p.Rows.Values.SelectMany(r => r).Where(r => r.Int("defence") != null && r["slot"] == "body")
            .Select(r => (Level: _catalogLevels.GetValueOrDefault(r["item_key"]), Skill: r.Int("need_skill_level") ?? 0)).Where(x => x.Level > 0)
            .GroupBy(x => x.Level).Select(g => (g.Key, (double)g.First().Skill)).OrderBy(x => x.Key).ToList();
        int itemLevel = item.Row.Int("level") ?? 1;
        int skill = (int)Math.Round(Ladder(levels, itemLevel));
        item.Props["NeedSkill"] = "SKILL_SEABATTLE";
        item.Props["NeedSkillLevel"] = skill;
        int df = (int)Math.Round(Ladder(p.Suits.Select(s => (s.Level, s.Defence)).ToList(), skill));
        int dodge = (int)Math.Round(Ladder(p.Suits.Select(s => (s.Level, s.Dodge)).ToList(), skill));
        item.Props["AddDF"] = df;
        item.Props["AddDodgeRatio"] = dodge;
        item.Props["Level"] = TierOfSkill(skill);
        Supersede(item, false);
        item.Sources.Add($"part 2: named suits are the Sea battle line (Pilot 48, Guardian 58, Executer 93 in {Found2File}); this Lv{itemLevel} suit -> Sea battle {skill}, "
            + $"Defence {df}, Dodge {dodge} interpolated on those rows [estimate]" + (own != null ? $"; identity {own["chinese_name"]} {own.Cite(Found2File)}" : ""));
        item.Basis = "derived";
        item.Open.Add("stats");
        return true;
    }

    /// <summary>Catalogue item level per key (for the suit ladder).</summary>
    private readonly Dictionary<string, int> _catalogLevels = new(StringComparer.Ordinal);

    private bool Part2QuestWeapon(ItemWork item, ItemResearchPart2 p)
    {
        if (p.Rows.GetValueOrDefault(item.Key)?.FirstOrDefault() is not { } own || own.Int("level") is not int level) return false;
        int now = item.Props.GetValueOrDefault("NeedSkillLevel") is int n ? n : 0;
        if (now != level)
        {
            p.Conflicts.Add($"{item.Key} {NameOf(item.Key)}: level {level} (IGG forum) replaces the key-offset {now}");
            item.Props["NeedSkillLevel"] = level;
        }
        item.Sources.Add($"part 2: required level {level} " + (now == level ? "confirms the key-offset tier " : "") + own.Cite(Found2File) + "; no stats found anywhere");
        item.Open.Remove("requirement");
        return true;
    }

    private bool Part2Jewel(ItemWork item, ItemResearchPart2 p)
    {
        bool any = false;
        if (p.Jewels.TryGetValue(item.Key, out var jewel))
        {
            any = true;
            if (jewel.BareHand is int need)
            {
                item.Props["NeedSkill"] = "SKILL_HAND";
                item.Props["NeedSkillLevel"] = need;
                item.Props.Remove("NeedAnySkill");
                item.Props.Remove("NeedAnySkillLevel");
                item.Props["Level"] = TierOfSkill(need);
                item.Sources.Add($"part 2: requirement Bare-hand {need} {jewel.Row.Cite(Jewel2File)}");
                item.Open.Remove("requirement");
            }
            if (jewel.Cost is int cost)
                item.Sources.Add($"part 2: exchange cost {cost} Evidence of Hunt (DJ002263) at the Jewelry Exchanger, Lisbon ({jewel.CostText}) {jewel.Row.Cite(Jewel2File)}; not modelled (no token exchange in the server), silver price kept"
                    + (jewel.Row["notes"].StartsWith("Conflict", StringComparison.Ordinal) ? "; " + jewel.Row["notes"] : ""));
            if (jewel.NoWear) MarkNoWear(item, jewel.Row.Cite(Jewel2File));
            if (jewel.BareHand == null && jewel.Cost == null && !jewel.NoWear)
                item.Sources.Add("part 2 agrees / adds: " + jewel.Row["bonuses"] + " " + jewel.Row.Cite(Jewel2File));
        }
        if (p.Rows.GetValueOrDefault(item.Key)?.FirstOrDefault() is { } own)
        {
            any = true;
            item.Sources.Add("part 2: " + own["obtained_from"] + " " + own.Cite(Found2File));
            if (own["goods_type"].Contains("jewellery-class", StringComparison.Ordinal)) MarkNoWear(item, own.Cite(Found2File));
        }
        return any;
    }

    private static void MarkNoWear(ItemWork item, string cite)
    {
        item.Props["NoWear"] = 1;
        item.Sources.Add("NoWear: treasure jewellery never loses durability (equipment_rules_part2.csv #6, IGG forum Jewelry Guide) " + cite);
    }

    private bool Part2ShipArmour(ItemWork item, ItemResearchPart2 p)
    {
        string name = NameOf(item.Key);
        ItemCsv.Row? row = p.Ships.FirstOrDefault(r => r["kind"] == "ship_armour" && Norm(Regex.Replace(r["name"], @"\s*\(.*?\)", "")) == Norm(name));
        if (row == null || Part2Price(row["price"]) is not int price) return false;
        if (item.Price == price) item.Sources.Add($"part 2 agrees: price {price} {row.Cite(Ship2File)}");
        else
        {
            item.Sources.Add($"part 2 lists {price} {row.Cite(Ship2File)}; kept {item.Price} ({row["notes"].Split(';')[0]})");
            p.Conflicts.Add($"{item.Key} {name}: price {price} (Tortuga 2007, {row["notes"].Split(';')[0]}) vs {item.Price} kept (WikiHouse IGG English [high])");
        }
        return true;
    }

    /// <summary>Quest tokens, treasures and materials: what they are and where they come from [part 2].</summary>
    private bool Part2Article(ItemWork item, ItemResearchPart2 p)
    {
        if (p.Rows.GetValueOrDefault(item.Key)?.FirstOrDefault() is not { } own) return false;
        string what = string.Join("; ", new[] { own["obtained_from"], own["use_or_contents"] }.Where(s => s.Length > 0));
        item.Sources.Add($"part 2: {own["goods_type"]}" + (own["chinese_name"].Length > 0 ? $" ({own["chinese_name"]})" : "") + (what.Length > 0 ? ": " + what : "") + " " + own.Cite(Found2File));
        item.Open.Remove("what it is / where it comes from");
        if (item.Basis == "estimate") item.Basis = "derived";
        if (own["goods_type"].Contains("jewellery-class", StringComparison.Ordinal)) MarkNoWear(item, own.Cite(Found2File));
        return true;
    }

    /// <summary>Rams and grappling hooks Lv7-10: the Tortuga list against the values in use (equal: cited; different: noted).</summary>
    private void ApplyShipArmPart2()
    {
        if (_part2 is not { } p) return;
        foreach ((string key, string type, int level, _) in _shipArms)
        {
            string kind = type == "Ram" ? "ram" : "grapple_hook";
            if (p.Ships.FirstOrDefault(r => r["kind"] == kind && r.Int("level") == level) is not { } row) continue;
            if (!_goods.TryGetValue(key, out GoodsOut? goods) || !_itemProps.TryGetValue(key, out Dictionary<string, object>? props)) continue;
            var checks = new List<string>();
            if (Part2Price(row["price"]) is int price) checks.Add(goods.Price == price ? $"price {price}" : $"price {price} vs {goods.Price} kept");
            if (row.Int("durability") is int dur) checks.Add(props.GetValueOrDefault("DFGMax") is int d && d == dur ? $"durability {dur}" : $"durability {dur} vs {props.GetValueOrDefault("DFGMax")} kept");
            if (Regex.Match(row["stats"], @"ram (\d+)") is { Success: true } force)
                checks.Add(props.GetValueOrDefault("S/BumpPower") is int f && f == int.Parse(force.Groups[1].Value, CultureInfo.InvariantCulture) ? $"ramming force {force.Groups[1].Value}" : $"ramming force {force.Groups[1].Value} vs {props.GetValueOrDefault("S/BumpPower")} kept");
            if (checks.Count == 0) continue;
            _goodsSources[key] += "; part 2 (Tortuga 2007) " + string.Join(", ", checks) + " " + row.Cite(Ship2File);
            foreach (string c in checks.Where(c => c.Contains(" vs ", StringComparison.Ordinal)))
                p.Conflicts.Add($"{key} {NameOf(key)}: {c}");
            p.Applied++;
            p.AppliedByFamily["ship_arms"] = p.AppliedByFamily.GetValueOrDefault("ship_arms") + 1;
        }
    }
}
