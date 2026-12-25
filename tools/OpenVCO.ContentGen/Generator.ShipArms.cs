namespace OpenVCO.ContentGen;

/// <summary>
/// Rams and grappling hooks (ship equipment for the Ramming and Grappling special skills). Names and keys: namelist.idres.
/// Ram levels, ramming force, prices and selling ports: Voyage Century Wiki "List of rams" (non-craftable rams; later
/// versions, but the same ten names as the 1.21 namelist) [low-medium]. Hooks: the ten "... Grappling Hook" names of the
/// namelist in the order of the GameFAQs shipyard lists (Grappling Hook, Iron, Alloy, Spear, Crossbow, Heavy Crossbow,
/// Ballista, Lightning Spike/Shark/Falcon); their stats and prices mirror the ram of the same level [low].
/// </summary>
public sealed partial class Generator
{
    private sealed record ArmFact(string Name, int Level, int Force, int Durability, int Price, string[] Ports);

    private static readonly ArmFact[] Rams =
    {
        new("Ram", 1, 20, 650, 50, new[] { "Athens" }),
        new("Wood Ram", 2, 22, 1000, 400, new[] { "Athens" }),
        new("Iron Ram", 3, 24, 2000, 1500, new[] { "Algiers" }),
        new("Alloy Ram", 4, 26, 3000, 3500, new[] { "Algiers" }),
        new("Swordfish Ram", 5, 28, 5500, 6800, new[] { "Seville" }),
        new("Whale Ram", 6, 30, 7500, 12000, new[] { "Seville" }),
        new("Titan Ram", 7, 32, 12500, 18000, new[] { "Hamburg", "Tortue" }),
        new("Thunder Ram", 8, 34, 15500, 25000, new[] { "Hamburg", "Tortue" }),
        new("Monstrous Ram", 9, 37, 25500, 35000, new[] { "Muscat", "Tortue" }),
        new("Neptune Ram", 10, 40, 32500, 45000, new[] { "Tortue" }),
    };

    private static readonly string[] HookNames =
    {
        "Grappling Hook", "Iron Grappling Hook", "Alloy Grappling Hook", "Spear Grappling Hook", "Crossbow Grappling Hook",
        "Heavy Crossbow Grappling Hook", "Ballista Grappling Hook", "Lightning Spike Grappling Hook", "Lightning Shark Grappling Hook",
        "Lightning Falcon Grappling Hook",
    };

    private const int ShipArmPhoto = 160101;
    private readonly List<(string Key, string Type, int Level, string[] Ports)> _shipArms = new();

    /// <summary>Adds rams and hooks to the item catalogue (before NPC shops are built, so fan shop lists can match them).</summary>
    private void BuildShipArmItems()
    {
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string name) in _client.Names.OrderBy(p => p.Key, StringComparer.Ordinal))
            if (key.StartsWith("IDName", StringComparison.OrdinalIgnoreCase)) byName.TryAdd(name.Trim(), key);
        foreach (ArmFact ram in Rams)
        {
            if (!byName.TryGetValue(ram.Name, out string? key)) { _notes.Add($"ram '{ram.Name}' not in the namelist"); continue; }
            AddArm(key, "Ram", ram.Level, ram.Price, ram.Durability, 2, ram.Force, 0, ram.Ports,
                $"namelist '{ram.Name}' [high]; level, ramming force {ram.Force}, durability, price, ports: fandom List of rams [low-medium]; photo: generic ship equipment [low]");
        }
        for (int i = 0; i < HookNames.Length; i++)
        {
            if (!byName.TryGetValue(HookNames[i], out string? key)) { _notes.Add($"hook '{HookNames[i]}' not in the namelist"); continue; }
            ArmFact twin = Rams[i];
            AddArm(key, "Hook", i + 1, twin.Price, twin.Durability, 5, 0, 20 + 2 * (i + 1), twin.Ports,
                $"namelist '{HookNames[i]}' [high]; level by GameFAQs shipyard order [low]; range 20+2L, price/durability of the level-{i + 1} ram [low]");
        }
    }

    private void AddArm(string key, string type, int level, int price, int durability, int armType, int force, int range, string[] ports, string source)
    {
        EnsureItem(key, ShipArmPhoto, price, type, 13, level, source);
        if (_itemProps.TryGetValue(key, out Dictionary<string, object>? props))
        {
            props["Weight"] = type == "Ram" ? 50 : 20;
            props["DFG"] = durability;
            props["DFGMax"] = durability;
            props["ShipArmType"] = armType;
            // SHIP-13: the Ramming / Grappling stunt at the item's level (52pk; BBO tooltip "Usage Requirements Ramming N"),
            // as cannons need Cannon Fight; it was Sea Battle
            props["NeedSkill"] = type == "Ram" ? "US_BUMP" : "US_HOOK";
            props["NeedSkillLevel"] = level;
            if (force > 0) props["S/BumpPower"] = force;
            if (range > 0) props["GrappleRange"] = range;
        }
        _knownItems.TryAdd(ItemNorm(NameOf(key)), key);
        _shipArms.Add((key, type, level, ports));
    }

    /// <summary>Shipyard bosses sell the rams and hooks of their port (wiki locations); every shipyard also sells the level-1 pair.</summary>
    private void AddShipArmsToShipyards()
    {
        foreach (NpcOut npc in _npcs.Where(n => n.Role == "Shipyard Boss"))
        {
            string place = PlaceOfScene(npc.Scene);
            var arms = _shipArms.Where(a => a.Level == 1 || a.Ports.Contains(place)).OrderBy(a => a.Level).ThenBy(a => a.Type).Select(a => a.Key).ToList();
            if (arms.Count == 0) continue;
            npc.Shop ??= new SortedDictionary<int, List<string>>();
            if (!npc.Shop.TryGetValue(18, out List<string>? shelf)) npc.Shop[18] = shelf = new List<string>();
            foreach (string arm in arms) if (!shelf.Contains(arm)) shelf.Add(arm);
            npc.ShopSources ??= new Dictionary<string, string>();
            npc.ShopSources["ShipArms"] = $"rams/hooks of {place}: fandom List of rams locations, level 1 everywhere [low]";
        }
        // Moulds (the 'Cloth/Hat Model' of the sewing recipes): tailors sell levels up to 3 + 1.5 x the region band [low].
        foreach (NpcOut npc in _npcs.Where(n => n.Role == "Tailor"))
        {
            int tier = Curated.Tier(PlaceOfScene(npc.Scene));
            var moulds = _moulds.Where(m => ItemLevel(m) <= 3 + tier * 3 / 2).ToList();
            if (moulds.Count == 0) continue;
            npc.Shop ??= new SortedDictionary<int, List<string>>();
            if (!npc.Shop.TryGetValue(23, out List<string>? shelf)) npc.Shop[23] = shelf = new List<string>();
            foreach (string mould in moulds) if (!shelf.Contains(mould) && shelf.Count < 18) shelf.Add(mould);
            npc.ShopSources ??= new Dictionary<string, string>();
            npc.ShopSources["Moulds"] = "moulds for sewing recipes, levels by region band [low]";
        }
    }

    private int ItemLevel(string key)
        => _itemProps.TryGetValue(key, out Dictionary<string, object>? props) && props.TryGetValue("Level", out object? level) && level is int l ? l : 1;

    private void Unused()
    {
    }
}
