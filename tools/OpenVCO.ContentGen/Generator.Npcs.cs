using System.Numerics;
using System.Text;
using System.Text.Json;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    private sealed record RoleDef(string Name, int Model, string[] Actions, string? Shop, string Greeting);

    // Models: the portrait the Athens NPC of the same role shows in the BBO-Wiki survey (data/game/npcs.json; the 0.70 scene
    // preload lists of Athens, its church and the shared tavern interior 1018004 name each of them, except the Black Market
    // Merchant). ApplyNpcPortraitModels070 then sets each NPC from its own portrait.
    private static readonly Dictionary<string, RoleDef> Roles = new()
    {
        ["Bank Clerk"] = new("Bank Clerk", 3201063, new[] { "Bank", "Bye" }, null, "Welcome to the bank of {0}. Your silver is safe with us."),
        ["Warehouse Manager"] = new("Warehouse Manager", 3201013, new[] { "Warehouse", "Bye" }, null, "Goods left with me in {0} are kept safe."),
        ["Bank Clerk & Warehouseman"] = new("Bank Clerk", 3201063, new[] { "Bank", "Warehouse", "Bye" }, null, "I keep both the strongroom and the warehouse of {0}."),
        ["Skill Tutor"] = new("Skill Tutor", 3201074, new[] { "SkillTutor", "Bye" }, null, "Come to me to learn new skills and to open their next phase."),
        ["Guild Manager"] = new("Guild Manager", 3201071, new[] { "Guild", "Bye" }, null, "Captains who sail under one banner register their guild with me."),
        ["Blacksmith"] = new("Blacksmith", 3201005, new[] { "Trade", "Bye" }, "smithy", "Blades, guns and tools, forged here in {0}."),
        ["Weapon Store"] = new("Weapon Store", 3201005, new[] { "Trade", "Bye" }, "smithy", "Weapons and tools for sale. Everything here was forged in {0}."),
        ["Alchemist"] = new("Alchemist", 3201110, new[] { "Trade", "Bye" }, "alchemist", "Potions, dyes and vessels for every voyage."),
        ["Items Store"] = new("Items Store", 3201012, new[] { "Trade", "Bye" }, "alchemist", "Potions, letter paper and craft tools. Take what you need."),
        ["Tailor"] = new("Tailor", 3201012, new[] { "Trade", "Bye" }, "tailor", "Fine clothes and hats, cut and sewn in {0}."),
        ["Trader"] = new("Trader", 3201064, new[] { "Trade", "Bye" }, "trader", "These are the goods {0} sells. Buy them low here and sell them high elsewhere."),
        ["Black Market Merchant"] = new("Black Market Merchant", 3201022, new[] { "Trade", "Bye" }, "blackmarket", "Ask me no questions and I will ask you none."),
        ["Official"] = new("Official", 3201071, new[] { "Nobility", "Bye" }, null, "Titles of nobility are granted by this office to captains of good reputation."),
        ["Ares Warrior Alliance Master"] = new("Ares Warrior Alliance Master", 3205125, new[] { "Quests", "Bye" }, null, "The Ares Warrior Alliance has work for fighting captains in {0}."),
        ["Adventurer Alliance Master"] = new("Adventurer Alliance Master", 3205127, new[] { "Quests", "Bye" }, null, "The Adventurer Alliance pays for every discovery made at sea."),
        ["Master of Alliance"] = new("Master of Alliance", 3205126, new[] { "Quests", "Bye" }, null, "Craftsmen of {0} gather under the Master of Alliance."),
        ["Merchant Guild Master"] = new("Merchant Guild Master", 3205136, new[] { "Quests", "Bye" }, null, "The Merchant Guild of {0} rewards honest trade."),
        ["Docker"] = new("Docker", 3201016, new[] { "Sail", "Trade", "Bye" }, "docker", "I am the docker of {0}. Are you ready to set sail?"),
        ["Shipyard Boss"] = new("Shipyard Boss", 3201020, new[] { "Trade", "Sail", "Bye" }, "shipyard", "Ships are built, repaired and refitted at the {0} shipyard."),
        ["Priest"] = new("Priest", 3201048, Array.Empty<string>(), null, "May the sea be calm for you, traveller."),
        ["Missionary"] = new("Missionary", 3201048, Array.Empty<string>(), null, "May the sea be calm for you, traveller."),
        ["Tavern Keeper"] = new("Tavern Keeper", 3201065, new[] { "Trade", "Bye" }, "docker", "Food and drink for you and your crew. Sailors looking for a berth wait in here too."),
    };

    private sealed record HandNpc(int Id, int Scene, string Name, float X, float Z, SortedDictionary<int, List<string>>? Shop, List<(string Action, string Text)> Options)
    {
        public int Facing { get; init; } = -1;
    }

    private List<HandNpc> HandNpcs()
    {
        var list = new List<HandNpc>();
        foreach (JsonElement npc in _handNpcs.EnumerateArray())
        {
            SortedDictionary<int, List<string>>? shop = null;
            if (npc.TryGetProperty("Shop", out JsonElement s) && s.ValueKind == JsonValueKind.Object)
            {
                shop = new SortedDictionary<int, List<string>>();
                foreach (JsonProperty view in s.EnumerateObject())
                    shop[int.Parse(view.Name)] = view.Value.EnumerateArray().Select(v => v.GetString() ?? "").ToList();
            }
            var options = npc.TryGetProperty("Options", out JsonElement o)
                ? o.EnumerateArray().Select(x => (x.GetProperty("Action").GetString() ?? "", x.GetProperty("Text").GetString() ?? "")).ToList()
                : new List<(string, string)>();
            list.Add(new HandNpc(npc.GetProperty("Id").GetInt32(), npc.GetProperty("Scene").GetInt32(), npc.GetProperty("Name").GetString() ?? "",
                npc.GetProperty("X").GetSingle(), npc.GetProperty("Z").GetSingle(), shop, options)
            {
                Facing = npc.TryGetProperty("Facing", out JsonElement facing) ? facing.GetInt32() : -1,
            });
        }
        return list;
    }

    private FanPort? FanPortOf(string place)
        => _faq?.Ports.FirstOrDefault(p => FindPlace(p.Name) == place || FindPlace(Curated.PlaceAliases.GetValueOrDefault(Norm(p.Name), p.Name)) == place);

    /// <summary>
    /// 0.70 map marks whose position in the file is a typo: the mark lies outside the scene's walk patch and its map, so the
    /// NPC placed at it could not be walked to, while the corrected spot is open ground at a building's door.
    /// </summary>
    private static readonly Dictionary<(int Scene, int Mark), (float X, float Z, string Why)> MarkTypos = new()
    {
        // Industrial Town colony, stage 4 (levels 7-10): mark6 'Guild' says y=301.0, 245 m north of the walk patch (z -314..69)
        // and off the map; at z -301 it stands on open ground before the door of a hall in the town's south-east, as the
        // Guild marks of the other stages stand before theirs (FindNpcTests walk-up test, 2026-12-23)
        [(1702004, 6)] = (202.6f, -301f, "the sign of y is lost; the Guild Manager stands at (202.6, -301)"),
    };

    private void BuildNpcs()
    {
        List<HandNpc> hand = HandNpcs();
        var optionText = new Dictionary<string, string>();
        foreach (HandNpc npc in hand)
            foreach ((string action, string text) in npc.Options)
                if (action != "Trade") optionText.TryAdd(action, text);
        string TradeText(RoleDef role)
        {
            string athens = role.Shop switch { "smithy" => "Blacksmith", "alchemist" => "Alchemist", "tailor" => "Tailor", "trader" or "blackmarket" => "Trader", "docker" => "Docker", "shipyard" => "Shipyard Boss", _ => "" };
            return hand.FirstOrDefault(h => h.Name == athens)?.Options.FirstOrDefault(o => o.Action == "Trade").Text ?? "Let me see your goods";
        }
        HandNpc? Athens(string name) => hand.FirstOrDefault(n => n.Name == name);

        int nextId = FirstNpcId;
        var placed = new List<(SceneInfo Scene, Mark? Mark, string Role, Vector3 At, string Evidence)>();
        foreach (SceneInfo scene in _scenes.Values.OrderBy(s => s.Id))
            foreach (Mark mark in scene.Marks.Where(m => m.Kind == "npc" && m.Role != null))
            {
                if (MarkTypos.TryGetValue((scene.Id, mark.Index), out (float X, float Z, string Why) typo))
                    placed.Add((scene, mark, mark.Role!, scene.Ground(typo.X, typo.Z, mark.Y),
                        $"map mark '{mark.Text}' ({scene.Id}.ini mark{mark.Index}, at ({mark.X:0.##}, {mark.Z:0.##}) in the file: {typo.Why}) [medium]"));
                else placed.Add((scene, mark, mark.Role!, mark.Position, $"map mark '{mark.Text}' ({scene.Id}.ini mark{mark.Index})"));
            }
        // Tavern keepers: inside the tavern interior when the client has one, else at the tavern mark.
        foreach (SceneInfo scene in _scenes.Values.OrderBy(s => s.Id))
            foreach (Mark mark in scene.Marks.Where(m => m.Kind == "building" && m.Role == "tavern"))
            {
                if (mark.Target is int inside && _scenes.TryGetValue(inside, out SceneInfo? tavern))
                {
                    if (placed.Any(p => p.Scene.Id == tavern.Id && p.Role == "Tavern Keeper")) continue;
                    // the 0.70 map2 chart pins the keeper ("Tavern Boss", IDName00004882) behind the counter [high]
                    if (ReadWorldChart(tavern.Id) is var chart && (chart.TryGetValue("Tavern Boss", out Vector3 boss) || chart.TryGetValue("Pirate barkeeper", out boss)))
                        placed.Add((tavern, null, "Tavern Keeper", tavern.Ground(boss.X, boss.Z, tavern.SpawnY), $"inferred: tavern interior {tavern.Id} (city mark '{mark.Text}'); position: 0.70 world pin map2/{tavern.Id}.ini 'Tavern Boss' [high]"));
                    else
                    placed.Add((tavern, null, "Tavern Keeper", tavern.Ground(tavern.SpawnX + 2f, tavern.SpawnZ + 2f, tavern.SpawnY), $"inferred: tavern interior {tavern.Id} (city mark '{mark.Text}')"));
                }
                else placed.Add((scene, mark, "Tavern Keeper", scene.Ground(mark.X + 2f, mark.Z, mark.Y), $"inferred: beside map mark '{mark.Text}'"));
            }

        foreach ((SceneInfo scene, Mark? mark, string roleName, Vector3 at, string evidence) in placed)
        {
            RoleDef role = Roles[roleName];
            HandNpc? twin = hand.FirstOrDefault(h => h.Scene == scene.Id && (h.Name.Equals(role.Name, StringComparison.OrdinalIgnoreCase)
                || Vector2.Distance(new(h.X, h.Z), new(at.X, at.Z)) <= 6f));
            if (twin != null) continue;
            string place = scene.Place == "Alexander" ? "Alexandria" : scene.Place;
            var npc = new NpcOut
            {
                Id = nextId++,
                Scene = scene.Id,
                Model = role.Model,
                Name = role.Name,
                X = R2(at.X), Y = R2(at.Y), Z = R2(at.Z),
                Greeting = string.Format(role.Greeting, place),
                Role = roleName,
                StuntCap = roleName == "Skill Tutor" ? Curated.TutorStuntCap(scene.Place) : 10,
                Source = evidence + "; model of the Athens NPC with this role [medium]",
            };
            var actions = role.Actions.ToList();
            bool telescopeSeller = scene.Id == 1521001 && string.Equals(mark?.Text, "Prop merchant", StringComparison.OrdinalIgnoreCase);
            if (role.Shop != null)
            {
                (SortedDictionary<int, List<string>>? shop, string source) = ShopFor(role, scene.Place, Athens, telescopeSeller);
                if (role.Shop == "alchemist" && shop != null && SellDyesByAlmanac(shop, scene.Place) is { } dyeNote) source += dyeNote;
                if (shop != null && shop.Values.Any(v => v.Count > 0))
                {
                    npc.Shop = shop;
                    npc.ShopSources = new Dictionary<string, string> { ["Stock"] = source };
                }
                else actions.Remove("Trade");
            }
            npc.Options = actions.Select(a => new OptionOut
            {
                Action = a,
                Text = a == "Trade" ? (telescopeSeller ? "Buy equipment and supplies" : TradeText(role)) : optionText.GetValueOrDefault(a, a),
            }).ToList();
            _npcs.Add(npc);
        }
    }

    private (SortedDictionary<int, List<string>>? Shop, string Source) ShopFor(RoleDef role, string place, Func<string, HandNpc?> athens, bool telescopeSeller)
    {
        FanPort? port = FanPortOf(place);
        switch (role.Shop)
        {
            case "trader":
                return _traderGoods.TryGetValue(place, out var goods)
                    ? (new SortedDictionary<int, List<string>> { [21] = goods.Keys }, goods.Source)
                    : (null, "no goods list for this port in the fan sources");
            case "docker":
            case "shipyard":
            {
                HandNpc? model = athens(role.Shop == "docker" ? "Docker" : "Shipyard Boss");
                return (Copy(model?.Shop), $"copy of hand-made Athens {(role.Shop == "docker" ? "Docker" : "Shipyard Boss")} stock (FAQ: every shipyard sells the level-1 ship) [medium]");
            }
            case "blackmarket":
            {
                List<FanEntry>? entries = port?.Shops.FirstOrDefault(s => s.Key.Contains("Black Market", StringComparison.OrdinalIgnoreCase)).Value;
                if (entries != null)
                {
                    var shop = ShopFrom(entries, out int unmatched);
                    if (shop.Count > 0) return (shop, $"gamefaqs-vken85 Black Market list ({unmatched} unmatched) [medium]");
                }
                return _traderGoods.TryGetValue(place, out var g) ? (new SortedDictionary<int, List<string>> { [21] = g.Keys }, g.Source) : (null, "");
            }
            default:
            {
                string[] sections = role.Shop switch
                {
                    "smithy" => new[] { "Smithy", "Armed Peddlery" },
                    "alchemist" => new[] { "Alchemist", "Item Store", "Liquid Medicine" },
                    _ => new[] { "Tailor", "Loricae" },
                };
                List<FanEntry>? entries = port?.Shops.Where(s => sections.Any(name => s.Key.Contains(name, StringComparison.OrdinalIgnoreCase)))
                    .SelectMany(s => s.Value).ToList();
                if (entries is { Count: > 0 })
                {
                    var telescopes = entries.Where(entry => _knownItems.TryGetValue(ItemNorm(entry.Name), out string? key)
                        && _handProps.TryGetProperty(key, out var props) && props.TryGetProperty("GoodsType", out var type)
                        && type.GetString() == "Telescope").ToList();
                    var shop = ShopFrom(entries.Except(telescopes), out int unmatched);
                    if (telescopeSeller && telescopes.Count > 0)
                    {
                        if (!shop.TryGetValue(15, out List<string>? equipment)) shop[15] = equipment = new List<string>();
                        equipment.InsertRange(0, telescopes.Select(entry => _knownItems[ItemNorm(entry.Name)]));
                    }
                    if (shop.Values.Sum(v => v.Count) > 0)
                        return (shop, $"gamefaqs-vken85 {port!.Name} {string.Join("/", sections)} list: {shop.Values.Sum(v => v.Count)} matched, {unmatched} not in the server item catalogue [medium]"
                            + (telescopeSeller ? "; telescope stock from the Item Store / Pro Merchant list [medium]" : ""));
                }
                string athensRole = role.Shop switch { "smithy" => "Blacksmith", "alchemist" => "Alchemist", _ => "Tailor" };
                SortedDictionary<int, List<string>>? copy = Copy(athens(athensRole)?.Shop);
                if (copy != null) foreach (List<string> shelf in copy.Values) shelf.RemoveAll(AthensOnly.Contains);
                return (copy, $"fallback: copy of hand-made Athens {athensRole} stock (no matching fan list) [low]");
            }
        }
    }

    /// <summary>Dyes and paint (0.70 IDName00000914-921): the Alchemists and Item Sellers of the cities the Almanac 1.09
    /// dyes.csv names sell each, on the Materials tab (23), and nobody else (igg-site rules_found row 77: dyestuff from an Item
    /// Seller or an Alchemist; owner 2026-12-25). The shipyards no longer sell them.</summary>
    private static readonly Dictionary<string, string> DyeKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Black Dye"] = "IDName00000914", ["Blue Dye"] = "IDName00000916", ["Green Dye"] = "IDName00000917", ["Paint"] = "IDName00000918",
        ["Red Dye"] = "IDName00000919", ["White Dye"] = "IDName00000920", ["Yellow Dye"] = "IDName00000921",
    };

    private Dictionary<string, List<string>>? _dyeCities;

    /// <summary>Dye keys by city, from the Almanac (its spellings Athen, Zighu read as Athens, Zhigu).</summary>
    private Dictionary<string, List<string>> DyeCities()
    {
        if (_dyeCities != null) return _dyeCities;
        _dyeCities = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        string path = Path.Combine(_gameFolder, "research-070", "almanac-109", "dyes.csv");
        if (!File.Exists(path)) return _dyeCities;
        foreach (List<string> row in ResearchWorld070Tables.ReadCsv(File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF')).Skip(1))
        {
            if (row.Count < 4 || !DyeKeys.TryGetValue(row[2].Trim(), out string? key)) continue;
            foreach (string raw in row[3].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string city = raw switch { "Athen" => "Athens", "Zighu" => "Zhigu", _ => raw };
                if (!_dyeCities.TryGetValue(city, out List<string>? keys)) _dyeCities[city] = keys = new List<string>();
                if (!keys.Contains(key)) keys.Add(key);
            }
        }
        return _dyeCities;
    }

    /// <summary>Takes every dye off the shop, then puts this city's on the Materials tab; the note for the shop's source.</summary>
    private string? SellDyesByAlmanac(SortedDictionary<int, List<string>> shop, string place)
    {
        var dyes = new HashSet<string>(DyeKeys.Values);
        foreach (List<string> tab in shop.Values) tab.RemoveAll(dyes.Contains);
        if (!DyeCities().TryGetValue(place, out List<string>? here) || here.Count == 0)
            return "; dyes: none here (Almanac 1.09 dyes.csv) [medium]";
        if (!shop.TryGetValue(23, out List<string>? materials)) shop[23] = materials = new List<string>();
        materials.InsertRange(0, here.OrderBy(k => k, StringComparer.Ordinal));
        return $"; dyes: {here.Count} by the Almanac 1.09 dyes.csv [medium]";
    }

    private static SortedDictionary<int, List<string>>? Copy(SortedDictionary<int, List<string>>? shop)
        => shop == null ? null : new SortedDictionary<int, List<string>>(shop.ToDictionary(p => p.Key, p => p.Value.ToList()));
}
