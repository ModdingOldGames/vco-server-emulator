using System.Globalization;

namespace OpenVCO.ContentGen;

/// <summary>
/// The fan "VCO Almanac" (Cangoo; 1.05 full install 2008-11/12, 1.09 update 2009-03-18): a German/English community
/// reference of the 0.70-era IGG game, a 2007-2009 period source [medium]. tools/research/almanac_109.py turns its Data/*.data
/// files into data/game/research-070/almanac-109/*.csv; tools/research/almanac_109_crossref.py compares them with this
/// content and writes almanac_apply.csv: the values to take, each with the Almanac row it comes from. Every comparison and
/// decision: docs/research/almanac-109-crossref.md.
/// <list type="bullet">
/// <item>Only where ours was an estimate, a fit, a guess or BBO-derived (0.70 client data and other period sources are kept;
/// their disagreements are documented as conflicts), or where the Almanac's period value is the slower one (AGENTS.md).</item>
/// <item>Targets: discovery (world-map spot), monster (kill EXP), item (stats, durability, price via ItemPropsResearch),
/// quest (silver, reputation), drop (a land monster's loot table: an article the Almanac lists that ours lacks, at an
/// [estimate] rate; or the Almanac's list replacing a keyword-guess model/tier table). Sea-boss respawns and loot
/// (hand-made seacombat.json) are edited in that file, not here.</item>
/// </list>
/// Every value cites "VCO Almanac 1.09 (2008) &lt;file&gt; #&lt;row&gt;" and [medium], so the handbook shows a guide marker.
/// </summary>
public sealed partial class Generator
{
    private const string AlmanacCite = "VCO Almanac 1.09 (2008)";

    private void ApplyAlmanac109()
    {
        string path = Path.Combine(_gameFolder, "research-070", "almanac-109", "almanac_apply.csv");
        if (!File.Exists(path))
        {
            _notes.Add("Almanac 1.09: " + path + " missing; run tools/research/almanac_109_crossref.py");
            return;
        }
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (ItemCsv.Row row in ItemCsv.Read(path))
        {
            string target = row["target"], key = row["key"], field = row["field"], value = row["value"], old = row["old"];
            string cite = row["cite"];
            string was = old.Length > 0 ? $" (was {old})" : "";
            bool done = target switch
            {
                "discovery" => AlmanacDiscovery(key, value, cite, was),
                "monster" => AlmanacMonster(key, field, value, cite, was),
                "item" => AlmanacItem(key, field, value, cite, was),
                "quest" => AlmanacQuest(key, field, value, cite, was),
                "drop" => AlmanacDrop(key, field, value, old, cite, row["decision"]),
                "seaspawn" => true, // data/game/seacombat.json (hand-made) carries these
                "seadrop" => true, // so do the sea bosses' loot tables
                _ => false,
            };
            string bucket = $"{target} {(done ? "applied" : "not found")}";
            counts[bucket] = counts.GetValueOrDefault(bucket) + 1;
        }
        NoteAlmanacDrops();
        AlmanacRingSkills();
        _notes.Add("Almanac 1.09: " + string.Join(", ", counts.Select(p => $"{p.Value} {p.Key}")));
    }

    /// <summary>
    /// The Attractive Finger Ring asks for two skills, "Voyage and Eloquence Level 91" in the Almanac: the first as NeedSkill, the
    /// second as NeedAnySkill with one name, as the Hurricane Island jewels (both are checked). The crossref carries numbers only,
    /// so it stands here. The badge and the necklace of the same quests have no source for a level and stay free (owner, 2026-12-28).
    /// </summary>
    private void AlmanacRingSkills()
    {
        const string ring = "EspRes000453", cite = AlmanacCite + " Schmuck.data #181 'Attractive Finger Ring' [medium]";
        Research(ring, "NeedSkill", "SKILL_NAVIGATE", cite);
        Research(ring, "NeedSkillLevel", 91, cite);
        Research(ring, "NeedAnySkill", "SKILL_SPEECHCRAFT", cite);
        Research(ring, "NeedAnySkillLevel", 91, cite);
    }

    /// <summary>What the drop rows did per monster: the Almanac row, the articles added and the guess table replaced.</summary>
    private readonly Dictionary<string, (string Cite, List<string> Added, string? Replaced)> _almanacDrops = new(StringComparer.Ordinal);

    /// <summary>
    /// A drop row (tools/research/almanac_109_crossref.py, crossref_drops.csv): <paramref name="item"/> goes into the loot
    /// table of the monster named <paramref name="name"/> at <paramref name="value"/> percent. A table only this monster uses
    /// takes it in place; a shared one is copied to "almanac:&lt;name&gt;" first. With <paramref name="guess"/> (the model or
    /// tier table the monster fell back to, a keyword guess [low]) the Almanac's list replaces it: a new table holding only
    /// the listed articles ("kept" rows carry the guess's chance; an empty item = the Almanac lists coins and map pieces only).
    /// A monster that only hand-made data places (the Athens Depressed Poet) has its "research:&lt;name&gt;" table changed in place.
    /// </summary>
    private bool AlmanacDrop(string name, string item, string value, string guess, string cite, string decision)
    {
        // the crossref only writes articles the generated item data holds; a crafted product (High-Level Flintlock Gun) gets
        // its data after this pass (RetryCraftRecipes), so a namelist article is enough here (Almanac109Tests checks the result)
        if (item.Length > 0 && !KnownItem(item) && !_itemProps.ContainsKey(item) && !_researchProps.ContainsKey(item) && _client.Name(item) == null) return false;
        List<MonsterOut> spawns = _monsters.Where(m => m.Name == name).ToList();
        string table = "almanac:" + name;
        if (spawns.Count == 0)
        {
            table = "research:" + name;
            if (!_lootTables.ContainsKey(table) || guess.Length > 0) return false;
        }
        else if (!_lootTables.ContainsKey(table))
        {
            string? current = spawns.Select(m => m.Loot).FirstOrDefault(t => t != null && _lootTables.ContainsKey(t));
            bool own = current != null && _monsters.Where(m => m.Loot == current).All(m => m.Name == name);
            if (guess.Length == 0 && own) table = current!;
            else _lootTables[table] = guess.Length == 0 && current != null
                ? _lootTables[current].Select(d => new LootOut { Item = d.Item, Amount = d.Amount, AmountMax = d.AmountMax, ChancePercent = d.ChancePercent }).ToList()
                : new List<LootOut>();
        }
        foreach (MonsterOut m in spawns) m.Loot = table;
        if (!_almanacDrops.TryGetValue(name, out var note)) _almanacDrops[name] = note = (cite, new List<string>(), null);
        if (guess.Length > 0) _almanacDrops[name] = note = (note.Cite, note.Added, guess);
        if (item.Length == 0) return true;
        int chance = int.Parse(value, CultureInfo.InvariantCulture);
        List<LootOut> list = _lootTables[table];
        if (list.All(d => d.Item != item)) list.Add(new LootOut { Item = item, ChancePercent = chance });
        if (decision == "added") note.Added.Add($"added {NameOf(item).Replace(",", "")} ({item}) {chance}%");
        return true;
    }

    /// <summary>One Source segment per monster whose drops the Almanac changed (the crossref reads it back on a re-run).</summary>
    private void NoteAlmanacDrops()
    {
        foreach ((string name, var note) in _almanacDrops)
        {
            var parts = new List<string>(note.Added);
            if (note.Replaced != null) parts.Add($"replaces the keyword guess '{note.Replaced}' [low]");
            if (parts.Count == 0) continue;
            string segment = $"; drops by the {note.Cite}: {string.Join(", ", parts)}{(note.Added.Count > 0 ? " [estimate: rates]" : "")}";
            foreach (MonsterOut m in _monsters.Where(m => m.Name == name)) m.Source += segment;
        }
    }

    private bool AlmanacDiscovery(string key, string value, string cite, string was)
    {
        DiscoveryOut? d = _discoveries.FirstOrDefault(x => x.Id.ToString(CultureInfo.InvariantCulture) == key);
        string[] parts = value.Split('|');
        if (d == null || parts.Length != 3) return false;
        d.Scene = int.Parse(parts[0], CultureInfo.InvariantCulture);
        d.X = float.Parse(parts[1], CultureInfo.InvariantCulture);
        d.Z = float.Parse(parts[2], CultureInfo.InvariantCulture);
        d.Source += $"; spot ({parts[1]}, {parts[2]}) on the world map{was}: {cite} [medium]";
        return true;
    }

    private bool AlmanacMonster(string name, string field, string value, string cite, string was)
    {
        if (field != "KillExp") return false;
        int exp = int.Parse(value, CultureInfo.InvariantCulture);
        bool any = false;
        foreach (MonsterOut m in _monsters.Where(m => m.Name == name))
        {
            m.KillExp = exp;
            m.Source += $"; kill EXP {exp}{was}: {cite} [medium]";
            any = true;
        }
        return any;
    }

    private bool AlmanacItem(string key, string field, string value, string cite, string was)
    {
        if (!_itemProps.ContainsKey(key) && !_researchProps.ContainsKey(key) && !_handProps.TryGetProperty(key, out _)) return false;
        int number = (int)Math.Round(double.Parse(value, CultureInfo.InvariantCulture));
        if (field == "Price")
        {
            if (!_goods.TryGetValue(key, out GoodsOut? goods)) return false;
            goods.Price = number;
            _goodsSources[key] = (_goodsSources.TryGetValue(key, out string? old) && old.Length > 0 ? old + " | " : "") + $"Price {number}{was}: {cite} [medium]";
            return true;
        }
        Research(key, field, number, $"{cite}{was} [medium]");
        if (field == "DFGMax") Research(key, "DFG", number, $"{cite}: DFG = DFGMax (a new copy is whole) [medium]");
        return true;
    }

    private bool AlmanacQuest(string key, string field, string value, string cite, string was)
    {
        QuestOut? q = _quests.FirstOrDefault(x => x.Id.ToString(CultureInfo.InvariantCulture) == key);
        if (q == null) return false;
        int number = int.Parse(value, CultureInfo.InvariantCulture);
        switch (field)
        {
            case "Gold": q.Gold = number; q.Source += $"; reward silver {number}{was}: {cite} [medium]"; return true;
            case "Reputation": q.Reputation = number; q.Source += $"; reward reputation {number}{was}: {cite} [medium]"; return true;
            default: return false;
        }
    }
}
