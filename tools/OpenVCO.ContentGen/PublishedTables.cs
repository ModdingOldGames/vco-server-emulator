using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;

namespace OpenVCO.ContentGen;

/// <summary>
/// "publish-research": the research tables as a release may carry them (docs/releasing-data.md). Our measurements and derived
/// numbers (positions, counts, levels, HP, ids, icon numbers) stay; sentences and names of the original games are hashed
/// (<see cref="HiddenCells"/>) where the generator needs them and dropped where it does not. It also writes
/// inputs.json (every file a release must have) and expected.json (what a generator run has to produce from them), which
/// "generate --check" compares: a table that is missing from a release stops the build.
/// </summary>
public static class PublishedTables
{
    private const string Inputs = "data/game/inputs.json";
    private const string Research = "data/game/research-070/";

    /// <summary>Files of data/ a release does not carry, with the reason. Every other tracked file has to be there.</summary>
    public static readonly (string Pattern, string Reason)[] LeftOut =
    [
        ("^data/game/generated", "made on the player's computer from his own 0.70 files"),
        (Research + @"bbo/bbo_item_texts\.csv$", "sentences of the later game; only quoted in the source notes of 34 articles"),
        (Research + @"bbo/(README\.md|bbo_atlas_ships_070\.csv|instances_bbo_screens\.csv)$", "no program reads it (a test compares one of them)"),
        (Research + @"items/missing_items_070_part2\.csv$", "list the generator writes"),
        (Research + "ru-forum/raw/", "copies of forum pages; the derived tables are used"),
        (Research + @"treasure-guide-2008/.*\.txt$", "text of a forum guide; its numbers are in the .csv files"),
        (Research + @"v4/raw/", "copy of a forum list; discoveries_tid16264.csv has the numbers"),
        (Research + @"vcwiki/tables_raw\.csv$", "copy of wiki pages; only counted"),
        (Research + @"almanac-109/tips\.csv$", "texts of the Almanac; no program reads it"),
        (Research + @"secF_item_mall_and_pets_070\.", "tooltips of the 0.70 client; only counted"),
        (Research + @"(secB_skill_routes_and_work_stunts|secD_colony_32_talents|secF_buffs_856_070)\.csv$", "the .json copy is read; the .csv of the skills is only compared"),
        (Research + @"secG_xinwuqi_and_070_weapons\.", "names and tooltips of the 0.70 client; only listed in the report"),
        (Research + @"secG_newworld_ships_creatures_070\.csv$", "the .json copy is read"),
        (Research + @"(battlefield|pet_|vocation_|missing_|current_loot_tables)[a-z_0-9]*\.csv$", "design notes; no program reads it"),
        (Research + @"RESEARCH_", "reports and prompts; no program reads them"),
        (Research + @"v3/_miss_tmp\.json$", "left over; no program reads it"),
    ];

    // ---------------------------------------------------------------- publish

    public static int Publish(string voyage, string repository, string target, IReadOnlyCollection<string> files)
    {
        var hide = new Hider(voyage, repository);
        string To(string file) { string path = Path.Combine(target, file); Directory.CreateDirectory(Path.GetDirectoryName(path)!); return path; }
        void Csv(string file, string[] columns, Func<ItemCsv.Row, string[]?> make)
        {
            var text = new StringBuilder(string.Join(',', columns)).Append('\n');
            int rows = 0;
            foreach (ItemCsv.Row row in ItemCsv.Read(Path.Combine(repository, Research, file)))
                if (make(row) is { } cells) { text.Append(string.Join(',', cells.Select(ItemCsv.Escape))).Append('\n'); rows++; }
            File.WriteAllText(To(Research + file), text.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"{file}: {rows} rows");
        }
        void Keep(string file, string keep, params (string Column, Func<ItemCsv.Row, string> Make)[] made)
        {
            string[] columns = keep.Split(',').Concat(made.Select(m => m.Column)).ToArray();
            Csv(file, columns, row => keep.Split(',').Select(c => row[c]).Concat(made.Select(m => m.Make(row))).ToArray());
        }
        void Json(string file, Func<JsonObject, JsonObject?> make)
        {
            var rows = (JsonArray)JsonNode.Parse(File.ReadAllText(Path.Combine(repository, Research, file)))!;
            var made = new JsonArray();
            foreach (JsonNode? row in rows) if (make((JsonObject)row!) is { } x) made.Add(x);
            File.WriteAllText(To(Research + file), made.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\r\n", "\n") + "\n", new UTF8Encoding(false));
            Console.WriteLine($"{file}: {made.Count} rows");
        }

        Keep("bbo/bbo_atlas_guards_070.csv", "scene,key,rank,model,x,y,z,facing,patrol,sightings,visits,bbo_max_hp,bbo_attack,bbo_defence");
        Keep("bbo/bbo_atlas_plants_070.csv", "scene,key,model,x,y,z,sightings");
        Csv("bbo/bbo_atlas_items_070.csv", ["key", "property", "ours", "bbo", "decision", "confidence", "reason"], r => r["decision"] != "apply" ? null
            : [r["key"], r["property"], r["ours"], hide.Value(r["bbo"]), r["decision"], r["confidence"], "our value was an estimate or missing"]);
        // an NPC the published research names already (Shakespeare in London) and 0.70 only mentions in a sentence
        var npcs = JsonNode.Parse(File.ReadAllText(Path.Combine(repository, "data", "game", "generated", "npcs.json")))!["Npcs"]!.AsArray().Select(n => n!["Name"]!.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // the generator takes them in the order of their names, which the hashes do not have
        var order = ItemCsv.Read(Path.Combine(repository, Research, "bbo/bbo_atlas_npcs_070.csv")).OrderBy(r => r["name"], StringComparer.Ordinal).Select((r, i) => (r.Index, i)).ToDictionary(r => r.Index, r => r.i);
        Keep("bbo/bbo_atlas_npcs_070.csv", "scene,key,model,kind,x,y,z,facing,sightings", ("name_order", r => order[r.Index].ToString()), ("name", r => hide.SameName(r["name"], npcs)));
        Keep("bbo/bbo_atlas_spawn_regions_070.csv", "scene,survey,key,model,region,x,y,z,radius,count,points,concurrent,class,bbo_level,bbo_max_hp,bbo_attack,bbo_defence,bbo_hit,bbo_dodge,source", ("bbo_name", r => hide.Name(r["bbo_name"])));
        Keep("bbo/bbo_discovery_locations.csv", "id,key,category,bbo_scene,bbo_x,bbo_z,bbo_sf_id");
        Keep("bbo/bbo_instance_drops.csv", "instance_key,instance_level,our_scenes,slot,item_icon", ("item_name", r => hide.Name(r["item_name"])));
        Keep("bbo/bbo_item_icons.csv", "key,bbo_photo,bbo_file");
        Keep("bbo/bbo_quest_rewards.csv", "quest_id,bbo_group,silver,reputation,amity,item_keys,choose_or_random,ambiguous",
            ("experience", r => Regex.Replace(r["experience"], @"\?[^=;]*=", "?=")),
            ("named_items", r => string.Join(';', r["named_items"].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(hide.Counted))),
            ("title_stems", r => string.Join(' ', Generator.BboStems(r["bbo_title"]).Select(Generator.BboStemKey).Order(StringComparer.Ordinal))));
        Csv("items/choice_reward_quests_070_client.csv", ["quest_id", "kind", "items", "source_date_or_version", "confidence", "title"],
            r => [r["quest_id"], r["kind"].Split(' ')[0], r["items"], r["source_date_or_version"], r["confidence"], hide.Name(r["title"])]);
        Csv("items/items_found.csv", "item_key,family,goods_type,slot,level,need_skill,need_skill_level,sex,attack,defence,hit,dodge,hp,sp,load,durability,repairable,price,source_url,source_date_or_version,confidence".Split(','),
            r => "item_key,family,goods_type,slot,level,need_skill,need_skill_level,sex,attack,defence,hit,dodge,hp,sp,load,durability,repairable,price".Split(',').Select(c => r[c])
                .Append(LocalUrl(r["source_url"])).Append(r["source_date_or_version"]).Append(r["confidence"]).ToArray());

        static string T(JsonObject row, string key) => row[key]?.ToString() ?? "";
        JsonObject Base(JsonObject row, params (string, string)[] cells)
        {
            var made = new JsonObject();
            foreach ((string key, string value) in cells) made[key] = value;
            made["source_url"] = LocalUrl(T(row, "source_url"));
            made["source_date_or_version"] = T(row, "source_date_or_version");
            made["confidence"] = T(row, "confidence");
            return made;
        }
        Json("secF_buffs_856_070.json", row =>
        {
            // "every 3 seconds" is a tick, not the length of the effect (Generator.ApplyResearch070Buff): the sentence itself is not needed
            string duration = T(row, "parsed_duration").Split(';')[0].Trim();
            Match m = Regex.Match(duration, @"^(\d+)\s*([a-z]+)\b", RegexOptions.IgnoreCase);
            bool tick = m.Success && Regex.IsMatch(T(row, "english_tooltip"), @"(every|per)\s+" + m.Groups[1].Value + @"\s*" + m.Groups[2].Value, RegexOptions.IgnoreCase);
            return Base(row, ("buff_id", T(row, "buff_id")), ("parsed_duration", m.Success && !tick ? m.Value : ""));
        });
        Json("secD_colony_32_talents.json", row =>
        {
            Match need = Regex.Match(T(row, "index_and_prereq_requirements"), @"required\s*:\s*([^,)]+),\s*Required\s+points\s*:\s*(\d+)", RegexOptions.IgnoreCase);
            return Base(row, ("suspend_key", T(row, "suspend_key")), ("true_max_level", T(row, "true_max_level")),
                ("node_name", hide.Text(Regex.Replace(T(row, "node_name"), @"\s*\(Limit\s*\d+\)\s*$", "").Trim())),
                ("index_and_prereq_requirements", need.Success ? $"required: {hide.Text(need.Groups[1].Value.Trim())}, Required points: {need.Groups[2].Value}" : ""),
                ("effects_description", string.Join(" | ", T(row, "effects_description").Split(" | ").Select(hide.Text))));
        });
        Json("secB_skill_routes_and_work_stunts.json", row =>
        {
            string all = T(row, "prerequisite_and_point_gate") + " ; " + T(row, "sp_cost_and_cooldown") + " ; " + T(row, "effects_by_level");
            string Fact(string pattern, string text) => Regex.Match(all, pattern, RegexOptions.IgnoreCase) is { Success: true } m ? string.Format(CultureInfo.InvariantCulture, text, m.Groups[1].Value) : "";
            var facts = new[]
            {
                Fact(@"Highest\s+level\s*:\s*(\d+)", "Highest level: {0}"), Fact(@"SP\s+cost\s*:?\s*(\d+)", "SP cost: {0}"), Fact(@"Cost\s+(\d+)\s*SP", "Cost {0} SP"),
                Fact(@"cooldown\s*:?\s*(\d+)\s*sec", "cooldown: {0} sec"), Fact(@"cooldown\s*:?\s*(\d+)\s*min", "cooldown: {0} min"),
                Fact(@"duration\s*:?\s*(\d+)\s*sec", "duration: {0} sec"), Fact(@"duration\s*:?\s*(\d+)\s*min", "duration: {0} min"),
            };
            return Base(row, ("entry_type", T(row, "entry_type")), ("profession_scope", T(row, "profession_scope")), ("stunt_key", T(row, "stunt_key")), ("base_key", T(row, "base_key")),
                ("skill_name", hide.Known(T(row, "skill_name")) ? hide.Text(T(row, "skill_name")) : T(row, "skill_name")), ("sp_cost_and_cooldown", string.Join(" ; ", facts.Where(f => f.Length > 0))));
        });
        Json("secG_newworld_ships_creatures_070.json", row => Base(row, row.Where(c => c.Key is not ("source_url" or "source_date_or_version" or "confidence" or "notes")).Select(c => (c.Key, c.Value!.ToString())).ToArray()));

        string[] shipped = files.Where(f => Regex.IsMatch(f, @"^data/(game|i18n)/.*\.(csv|json|tsv|psv)$") && !LeftOut.Any(l => Regex.IsMatch(f, l.Pattern))).Order(StringComparer.Ordinal).ToArray();
        File.WriteAllText(To(Inputs), JsonSerializer.Serialize(shipped, new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n") + "\n");
        File.WriteAllText(To("data/game/expected.json"), Expected(Path.Combine(repository, "data", "game", "generated")).ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n") + "\n");
        Console.WriteLine($"{shipped.Length} input files listed; texts hashed: {hide.Hidden}, not in the 0.70 files: {hide.Unknown.Count}");
        return 0;
    }

    private static string LocalUrl(string url) => Regex.Replace(url, @"file:///[^|]*?/voyage/", "0.70 install: ");

    private sealed class Hider(string voyage, string repository)
    {
        private readonly Dictionary<string, string> _known = HiddenCells.Known(new InstallText(voyage));
        private readonly HashSet<string> _ours = I18nTables.OwnTexts(repository);
        private Dictionary<string, string>? _byNorm, _byCase;
        public int Hidden { get; private set; }
        public HashSet<string> Unknown { get; } = [];

        /// <summary>The hash of a text; an empty one and our own words stay.</summary>
        public string Text(string text)
        {
            if (text.Length == 0 || _ours.Contains(text)) return text;
            Hidden++;
            string hash = HiddenKey.Of(text);
            if (!_known.ContainsKey(hash)) Unknown.Add(text);
            return hash;
        }

        /// <summary>A name: written another way than in 0.70, the 0.70 name is hashed, so that the generator finds it.</summary>
        public string Name(string name)
        {
            if (name.Length == 0 || _ours.Contains(name) || _known.ContainsKey(HiddenKey.Of(name))) return Text(name);
            _byNorm ??= new InstallText(voyage).Names("ini", false).OrderBy(n => n.Key, StringComparer.Ordinal).GroupBy(n => Norm(n.Value)).ToDictionary(n => n.Key, n => n.First().Value);
            return Text(_byNorm.GetValueOrDefault(Norm(name), name));
        }

        /// <summary>A name the generator compares as it is written, but for capitals.</summary>
        public string SameName(string name, HashSet<string> published)
        {
            if (Known(name)) return Text(name);
            _byCase ??= new InstallText(voyage).Names("ini", false).OrderBy(n => n.Key, StringComparer.Ordinal).GroupBy(n => n.Value, StringComparer.OrdinalIgnoreCase).ToDictionary(n => n.Key, n => n.First().Value, StringComparer.OrdinalIgnoreCase);
            return _byCase.TryGetValue(name, out string? own) ? Text(own) : published.Contains(name) ? name : Text(name);
        }

        public bool Known(string text) => _known.ContainsKey(HiddenKey.Of(text));

        /// <summary>"name*count".</summary>
        public string Counted(string item) => Regex.Match(item, @"^(.*)\*(\d+)$") is { Success: true } m ? Name(m.Groups[1].Value.Trim()) + "*" + m.Groups[2].Value : Name(item);

        /// <summary>A property's value: a number or key as it is.</summary>
        public string Value(string value) => value.Contains(' ') ? Text(value) : value;

        private static string Norm(string name) => Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]", "");
    }

    // ---------------------------------------------------------------- check

    /// <summary>Notes and quoted sources differ between the working and the published tables; the game does not read them.</summary>
    private static readonly Regex Remark = new("^(Source|Sources|SecondsSource|Header|Notes?|Conflicts)$", RegexOptions.Compiled);

    /// <summary>Files whose content may differ, with the reason; their counts are not compared either.</summary>
    internal static readonly Dictionary<string, string> MayDiffer = new()
    {
        ["summary.json"] = "report of the run",
        ["research070.json"] = "report of the research; its rules are compared one by one",
    };

    private static readonly string[] Rules070 = ["Professions", "Stunts", "ColonyTalents", "Colony", "Fleets", "SailorBar", "Market", "Rankings", "Buffs", "Arenas", "Instances", "Keys", "Bosses", "Patches", "Events", "Ships"];

    /// <summary>Per generated file: how many entries each list has, and a digest of everything but the remarks.</summary>
    internal static JsonObject Expected(string generated)
    {
        var all = new JsonObject();
        foreach (string path in Directory.GetFiles(generated, "*.json").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            if (name.StartsWith("catalog-", StringComparison.Ordinal)) continue;   // reports for the handbook
            JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
            if (name == "research070.json")
            {
                var rules = new JsonObject();
                foreach (string rule in Rules070) rules[rule] = root[rule]?.DeepClone();
                root = rules;
            }
            else if (MayDiffer.ContainsKey(name)) continue;
            var counts = new JsonObject();
            if (root is JsonObject o)
                foreach ((string key, JsonNode? value) in o)
                    if (!Remark.IsMatch(key) && value is JsonArray or JsonObject) counts[key] = value is JsonArray a ? a.Count : ((JsonObject)value).Count;
            var plain = new StringBuilder();
            Plain(root, plain);
            all[name] = new JsonObject { ["Counts"] = counts, ["Digest"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plain.ToString())))[..32] };
        }
        return all;

        static void Plain(JsonNode? node, StringBuilder to)
        {
            if (node is JsonObject o) { foreach ((string key, JsonNode? value) in o) if (!Remark.IsMatch(key)) { to.Append(key).Append(':'); Plain(value, to); } to.Append('}'); }
            else if (node is JsonArray a) { foreach (JsonNode? value in a) Plain(value, to); to.Append(']'); }
            else to.Append(node?.ToJsonString() ?? "null").Append(',');
        }
    }

    /// <summary>The files a release has to carry (data/game/inputs.json) that are not there.</summary>
    public static List<string> MissingInputs(string repository)
    {
        string list = Path.Combine(repository, Inputs);
        return !File.Exists(list) ? [] : JsonSerializer.Deserialize<string[]>(File.ReadAllText(list))!.Where(f => !File.Exists(Path.Combine(repository, f))).ToList();
    }

    private static string? Shown(JsonNode? node) => node switch
    {
        JsonObject o => o.Where(c => !Remark.IsMatch(c.Key)).Select(c => Shown(c.Value)).FirstOrDefault(h => h != null),
        JsonArray a => a.Select(Shown).FirstOrDefault(h => h != null),
        JsonValue v when v.TryGetValue(out string? text) && HiddenCells.Has(text) => text,
        _ => null,
    };

    /// <summary>What a run made against data/game/expected.json: the differences, empty when the player gets the same game.</summary>
    public static List<string> Differences(string repository, string generated)
    {
        string path = Path.Combine(repository, "data", "game", "expected.json");
        if (!File.Exists(path)) return ["data/game/expected.json is missing"];
        var expected = (JsonObject)JsonNode.Parse(File.ReadAllText(path))!;
        JsonObject made = Expected(generated);
        var found = new List<string>();
        // a name nobody could find must not reach the player
        foreach (string file in Directory.GetFiles(generated, "*.json"))
            if (!MayDiffer.ContainsKey(Path.GetFileName(file)) && Shown(JsonNode.Parse(File.ReadAllText(file))) is { } hash) found.Add($"{Path.GetFileName(file)}: {hash} is a hash without a text");
        foreach ((string name, JsonNode? want) in expected)
        {
            if (made[name] is not { } have) { found.Add(name + ": not made"); continue; }
            foreach ((string list, JsonNode? count) in (JsonObject)want!["Counts"]!)
                if (have["Counts"]![list]?.ToString() != count!.ToString()) found.Add($"{name} {list}: {have["Counts"]![list]?.ToString() ?? "none"} instead of {count}");
            if (have["Digest"]!.ToString() != want["Digest"]!.ToString()) found.Add(name + ": other content");
        }
        return found;
    }
}
