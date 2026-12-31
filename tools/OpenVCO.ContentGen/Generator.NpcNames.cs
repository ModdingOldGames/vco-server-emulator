using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Misc;

namespace OpenVCO.ContentGen;

/// <summary>
/// Personal names and titles of the NPCs (docs/npc-names.md, data/game/npc-names.csv). Owner request (Discord feedback 2026-12):
/// "Novice Player Trainer" over a person's head breaks immersion; every NPC gets a name and, under it, a title. The 0.70 name
/// stays the NPC's Name, the key every lookup matches on. The table is the source of truth: every row found there is kept
/// as it is (the owner's edits included), so a name never changes across regenerations or wipes. A new NPC gets a row:
/// <list type="bullet">
/// <item>a 0.70 service role ("Docker"): a personal name from the culture pool of its city (NpcNamePools; a woman's name for a
/// woman's portrait), picked by a seeded hash of city, role and ordinal and never twice in one city, and the role's title
/// (NpcRoleTitles: "Dockmaster");</item>
/// <item>a story or event NPC: the curated entry of its 0.70 name (NpcNamesCurated: the 0.70 personal name kept with a title
/// from its quests, or a role given a pooled name, or not a person at all);</item>
/// <item>anything else: a personal name stays (no title), a role gets a pooled name and its cleaned 0.70 name as title.</item>
/// </list>
/// Covers the generated NPCs, the hand-made ones (data/game/npcs.json) and those only the server makes (event envoys, rulers,
/// pet merchants, the Apothecary, the jewel exchange). The server applies the table when it loads (VoyageCentury.Core NpcNames).
/// </summary>
public sealed partial class Generator
{
    /// <summary>Titles of the 0.70 service roles and of the NPCs the server makes (cleaned up: a person, not a shop).</summary>
    private static readonly Dictionary<string, string> NpcRoleTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bank Clerk"] = "Bank Clerk",
        ["Warehouse Manager"] = "Warehouse Keeper",
        ["Skill Tutor"] = "Skill Tutor",
        ["Guild Manager"] = "Guild Manager",
        ["Blacksmith"] = "Blacksmith",
        ["Weapon Store"] = "Weapon Merchant",
        ["Alchemist"] = "Alchemist",
        ["Items Store"] = "General Merchant",
        ["Tailor"] = "Tailor",
        ["Trader"] = "Trader",
        ["Black Market Merchant"] = "Black Market Merchant",
        // option "Apply for a noble title"
        ["Official"] = "Court Official",
        // the four alliances' quest givers of every port ("Do you have work for me?"): the alliance's envoy there; the
        // "Master of Alliance" gives the Labour tasks (task.ini 8xxyy)
        ["Ares Warrior Alliance Master"] = "Ares Warrior Alliance Envoy",
        ["Adventurer Alliance Master"] = "Adventurer Alliance Envoy",
        ["Merchant Guild Master"] = "Merchant Guild Envoy",
        ["Master of Alliance"] = "Labour Alliance Envoy",
        ["Docker"] = "Dockmaster",
        ["Shipyard Boss"] = "Shipyard Master",
        ["Priest"] = "Priest",
        ["Missionary"] = "Missionary",
        ["Tavern Keeper"] = "Tavern Keeper",
        ["Traveling Explorer"] = "Traveling Explorer",
        ["Colonial Minister"] = "Colonial Minister",
        ["Construction Minister"] = "Construction Minister",
        ["Practice Field Administrator"] = "Practice Field Master",
        // made by the server (GameData, PetCatalog, GameEvents, JewelExchange)
        ["Apothecary"] = "Apothecary",
        ["Pet Merchant"] = "Pet Merchant",
        ["Stable Keeper"] = "Stable Keeper",
        ["Fleet Contention Envoy"] = "Fleet Contention Envoy",
        ["Gold Exchange Staff"] = "Gold Exchange Clerk",
        ["Mayan Jeweler"] = "Jeweler",
        ["Fishing Contest Envoy"] = "Fishing Contest Envoy",
        ["Festival Envoy"] = "Festival Envoy",
        ["Mooncake Chef"] = "Mooncake Chef",
        ["Race Starter"] = "Race Starter",
        ["Labour Envoy"] = "Labour Day Envoy",
        ["Olympic Volunteer"] = "Olympic Volunteer",
        ["Athens Olympic Backup"] = "Olympic Assistant",
        ["Beijing Olympic Receptionist"] = "Olympic Receptionist",
    };

    /// <summary>Portraits of women get a woman's name: the same table that gives them a woman's voice.</summary>
    private static bool IsWoman(int portrait) => OpenVCO.Formats.Audio.VoicePeople.InTalk(portrait) is OpenVCO.Formats.Audio.VoiceBody.Woman or OpenVCO.Formats.Audio.VoiceBody.OldWoman;

    /// <summary>Words that mark a 0.70 name as a role rather than a person (for NPCs no table names).</summary>
    private static readonly string[] NpcRoleWords =
    {
        "merchant", "envoy", "clerk", "keeper", "master", "trainer", "instructor", "official", "minister", "manager", "guard",
        "soldier", "priest", "villager", "exchanger", "seller", "chef", "starter", "volunteer", "receptionist", "assistant",
        "administrator", "tutor", "smith", "tailor", "trader", "docker", "boss", "store", "judge", "guide", "explorer", "hunter",
        "peasant", "fisherman", "miner", "sailor", "captain of", "ambassador", "steward", "staff", "messenger",
    };

    private sealed record NpcNameSubject(string Id, int Scene, string Original, int Portrait, string Place, NpcOut? Out, string Greeting);

    private void NameNpcs070()
    {
        string path = Path.Combine(_gameFolder, NpcNameTable.FileName);
        List<NpcNameRow> table = NpcNameTable.Read(path);
        List<NpcNameSubject> subjects = NpcNameSubjects();
        static string Key(string s) => s.Trim().ToLowerInvariant();

        // 1. every NPC keeps its row: by id when the 0.70 name agrees, else the first free row of that name in that scene
        var free = new List<NpcNameRow>(table);
        var rowOf = new Dictionary<NpcNameSubject, NpcNameRow>();
        foreach (NpcNameSubject s in subjects)
        {
            NpcNameRow? row = free.FirstOrDefault(r => r.Id == s.Id && Key(r.Original) == Key(s.Original));
            if (row != null) { free.Remove(row); rowOf[s] = row; }
        }
        foreach (NpcNameSubject s in subjects.Where(s => !rowOf.ContainsKey(s)))
        {
            NpcNameRow? row = free.FirstOrDefault(r => r.Scene == s.Scene && s.Scene != 0 && Key(r.Original) == Key(s.Original));
            if (row == null) continue;
            free.Remove(row);
            row.Id = s.Id;
            rowOf[s] = row;
        }

        // 2. names taken in each city: the kept rows and the people who keep their 0.70 names
        var taken = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> Taken(string city) => taken.TryGetValue(city, out HashSet<string>? set) ? set : taken[city] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((NpcNameSubject s, NpcNameRow row) in rowOf)
            if (row.Name.Length > 0) Taken(NpcCity(s.Place)).Add(row.Name);
        foreach (NpcNameSubject s in subjects.Where(s => !rowOf.ContainsKey(s)))
            if (NpcNameRule(s) is { Kind: NpcKind.Person, Name.Length: > 0 } person) Taken(NpcCity(s.Place)).Add(person.Name);

        // 3. a row for every new NPC (ordered so the pick does not hang on ids: city, 0.70 name, scene, position in the list)
        int pooled = 0, keptNames = 0, curated = 0, things = 0;
        var ordinal = new Dictionary<(string, string), int>();
        foreach (NpcNameSubject s in subjects.Where(s => !rowOf.ContainsKey(s)).OrderBy(s => NpcSeedCity(s.Place), StringComparer.Ordinal)
                     .ThenBy(s => s.Original, StringComparer.Ordinal).ThenBy(s => s.Scene).ThenBy(s => subjects.IndexOf(s)))
        {
            string city = NpcCity(s.Place);
            NpcEntry rule = NpcNameRule(s);
            var row = new NpcNameRow { Id = s.Id, City = city, Scene = s.Scene, Original = s.Original, Title = rule.Title };
            switch (rule.Kind)
            {
                case NpcKind.Thing:
                    row.Source = "not a person";
                    things++;
                    break;
                case NpcKind.Person:
                    row.Name = rule.Name.Length > 0 ? rule.Name : s.Original;
                    row.Source = string.Equals(row.Name, s.Original, StringComparison.OrdinalIgnoreCase) ? "0.70 name" : "curated from the 0.70 name";
                    if (row.Source == "0.70 name") keptNames++; else curated++;
                    break;
                default:
                {
                    string culture = NpcCulture(s);
                    // the n-th NPC of this role in this city (a colony stage counts alone, its seed is the colony's)
                    var key = (city, Key(s.Original));
                    int k = ordinal.GetValueOrDefault(key);
                    ordinal[key] = k + 1;
                    bool female = IsWoman(s.Portrait);
                    row.Name = PickNpcName(culture, female, $"{NpcSeedCity(s.Place)}|{key.Item2}|{k}", Taken(city));
                    row.Source = "pool: " + culture + (female ? " (woman)" : "");
                    pooled++;
                    break;
                }
            }
            if (row.Name.Length > 0) Taken(city).Add(row.Name);
            rowOf[s] = row;
        }

        // 4. the NPC data and the table
        foreach ((NpcNameSubject s, NpcNameRow row) in rowOf)
        {
            row.City = row.City.Length > 0 ? row.City : NpcCity(s.Place);
            if (row.Scene == 0) row.Scene = s.Scene;
            if (s.Out is not { } npc) continue;
            npc.PersonalName = row.Name.Length > 0 ? row.Name : null;
            npc.Title = row.Title.Length > 0 ? row.Title : null;
            // "Greetings, captain. I am Points Exchanger." names him by his old role (dialogue itself is a later task)
            if (row.Name.Length > 0 && npc.Greeting.Length > 0)
                npc.Greeting = Regex.Replace(npc.Greeting, @"\bI am (the )?" + Regex.Escape(s.Original) + @"\b", _ => "I am " + NpcNameTable.Called(row.Name, row.Title, s.Original).Replace(" the ", ", the "), RegexOptions.IgnoreCase);
        }
        // a greeting that sends the player to another NPC by role and city ("visit the Arena Manager in Seville") names him
        var byRole = rowOf.Where(kv => kv.Value.Name.Length > 0).GroupBy(kv => (Key(kv.Key.Original), Key(NpcCity(kv.Key.Place))))
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Value);
        foreach (NpcOut npc in _npcs.Where(n => n.Greeting.Contains(" in ", StringComparison.Ordinal)))
            npc.Greeting = Regex.Replace(npc.Greeting, @"\bthe ([A-Z][\w ]+?) in ([A-Z][\w ]+?)\b(?=[.,;!?]|$)", m =>
                byRole.TryGetValue((Key(m.Groups[1].Value), Key(m.Groups[2].Value)), out NpcNameRow? other)
                    ? NpcNameTable.Called(other.Name, other.Title, other.Original) + " in " + m.Groups[2].Value : m.Value);
        var rows = rowOf.Values.OrderBy(r => r.City, StringComparer.Ordinal).ThenBy(r => r.Scene)
            .ThenBy(r => int.TryParse(r.Id, out int n) ? n : int.MaxValue).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        NpcNameTable.Write(path, rows);
        _notes.Add($"NPC names: {rows.Count} rows in {NpcNameTable.FileName} ({rows.Count - pooled - keptNames - curated - things} kept from the table, {pooled} new from the culture pools, "
            + $"{keptNames} new keeping their 0.70 names, {curated} new curated, {things} not persons; {free.Count} rows of NPCs that are gone dropped)");
        foreach (var dup in rows.Where(r => r.Name.Length > 0).GroupBy(r => (r.City, Key(r.Name))).Where(g => g.Count() > 1))
            _notes.Add($"NPC names: '{dup.First().Name}' twice in {dup.Key.City} ({string.Join(", ", dup.Select(r => r.Id + " " + r.Original))})");
    }

    /// <summary>Every NPC the server will show: the generated ones, the hand-made ones and those the server makes itself.</summary>
    private List<NpcNameSubject> NpcNameSubjects()
    {
        var list = new List<NpcNameSubject>();
        var ids = new HashSet<string>();
        void Add(NpcNameSubject s) { if (ids.Add(s.Id)) list.Add(s); }
        foreach (JsonElement npc in _handNpcs.EnumerateArray())
        {
            int scene = npc.GetProperty("Scene").GetInt32();
            int model = npc.TryGetProperty("Photo", out JsonElement photo) && photo.GetInt32() != 0 ? photo.GetInt32() : npc.TryGetProperty("Model", out JsonElement m) ? m.GetInt32() : 0;
            Add(new NpcNameSubject(npc.GetProperty("Id").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), scene,
                npc.GetProperty("Name").GetString() ?? "", model, PlaceOfScene(scene), null, ""));
        }
        foreach (NpcOut npc in _npcs)
            Add(new NpcNameSubject(npc.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), npc.Scene, npc.Name, npc.Photo ?? npc.Model, PlaceOfScene(npc.Scene), npc, npc.Greeting));
        // made by the server: the Apothecary (GameData.ApothecaryId, Athens, the Alchemist's look) and the Oslo fleet envoy
        Add(new NpcNameSubject("131", 1024001, "Apothecary", 3201110, "Athens", null, ""));
        Add(new NpcNameSubject("959999", 1001001, "Fleet Contention Envoy", 0, "Oslo", null, ""));
        JsonElement pets = ReadJson("pets.json");
        if (pets.TryGetProperty("Merchants", out JsonElement merchants))
            foreach (JsonElement m in merchants.EnumerateArray())
            {
                int scene = m.GetProperty("Scene").GetInt32();
                Add(new NpcNameSubject(m.GetProperty("Id").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), scene, m.GetProperty("Name").GetString() ?? "", 0, PlaceOfScene(scene), null, ""));
            }
        JsonElement stables = ReadJson("pack-animals.json");
        if (stables.TryGetProperty("Keepers", out JsonElement keepers))
            foreach (JsonElement k in keepers.EnumerateArray())
            {
                int scene = k.GetProperty("Scene").GetInt32();
                Add(new NpcNameSubject(k.GetProperty("Id").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), scene, "Stable Keeper",
                    k.TryGetProperty("Model", out JsonElement km) ? km.GetInt32() : 0, PlaceOfScene(scene), null, ""));
            }
        JsonElement jewel = ReadJson("jewel-exchange.json");
        if (jewel.TryGetProperty("Npcs", out JsonElement jewellers))
            foreach (JsonElement j in jewellers.EnumerateArray())
            {
                int scene = j.TryGetProperty("Scene", out JsonElement sc) ? sc.GetInt32() : 0;
                Add(new NpcNameSubject(j.GetProperty("Id").GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), scene, j.GetProperty("Name").GetString() ?? "",
                    j.TryGetProperty("Model", out JsonElement jm) ? jm.GetInt32() : 0, PlaceOfScene(scene), null, ""));
            }
        JsonElement rules = ReadJson("rules.json");
        if (rules.TryGetProperty("Nobility", out JsonElement nobility) && nobility.TryGetProperty("Courts", out JsonElement courts))
            foreach (JsonElement court in courts.EnumerateArray())
            {
                // a court on an existing NPC (Npc) is named with him; the others are made at their map pins
                if (!court.TryGetProperty("Id", out JsonElement id) || id.GetInt32() <= 0) continue;
                int scene = court.GetProperty("Scene").GetInt32();
                Add(new NpcNameSubject(id.GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), scene, court.GetProperty("Name").GetString() ?? "",
                    court.TryGetProperty("Model", out JsonElement cm) ? cm.GetInt32() : 0, PlaceOfScene(scene), null, ""));
            }
        JsonElement events = ReadJson("events.json");
        foreach (JsonElement e in events.GetProperty("Events").EnumerateArray())
            if (e.TryGetProperty("Npcs", out JsonElement npcs))
                foreach (JsonElement n in npcs.EnumerateArray())
                {
                    string place = n.GetProperty("Place").GetString() ?? "";
                    string kind = n.TryGetProperty("Kind", out JsonElement k) ? k.GetString() ?? "" : "";
                    // the server's GameEvents.SceneOf: the place's scene of that kind, else its dock, else its city
                    int scene = new[] { kind, "dock", "city" }.Select(want => _scenes.Values.Where(s => s.Place.Equals(place, StringComparison.OrdinalIgnoreCase) && s.Kind == want)
                        .OrderBy(s => s.Id).Select(s => s.Id).FirstOrDefault()).FirstOrDefault(id => id != 0);
                    Add(new NpcNameSubject("event:" + n.GetProperty("Key").GetString(), scene, n.GetProperty("Name").GetString() ?? "",
                        n.TryGetProperty("Model", out JsonElement em) ? em.GetInt32() : 0, scene != 0 ? PlaceOfScene(scene) : place, null, ""));
                }
        return list;
    }

    /// <summary>How a new NPC is named: the role table, the curated table, else a guess from the words of its 0.70 name.</summary>
    private static NpcEntry NpcNameRule(NpcNameSubject s)
    {
        if (NpcRoleTitles.TryGetValue(s.Original.Trim(), out string? title)) return new NpcEntry(NpcKind.Role, "", title);
        if (NpcCourts.TryGetValue(s.Id, out NpcEntry? court)) return court;
        if (NpcNamesCurated.TryGetValue(s.Original.Trim(), out NpcEntry? curated)) return curated;
        string lower = s.Original.ToLowerInvariant();
        if (Regex.IsMatch(s.Original, @"^Treasure Chest|^Jute$|^Linen$")) return new NpcEntry(NpcKind.Thing, "", "");
        if (NpcRoleWords.Any(w => lower.Contains(w)) || s.Original.Length > 0 && char.IsLower(s.Original.Split(' ').Last()[0]))
            return new NpcEntry(NpcKind.Role, "", CleanRoleTitle(s.Original));
        return new NpcEntry(NpcKind.Person, s.Original, "");
    }

    /// <summary>"Seville novice trainer" -> "Novice Trainer": no city in front, Title Case.</summary>
    private static string CleanRoleTitle(string original)
    {
        string text = original.Trim().TrimEnd('.');
        foreach (string place in NpcNamePools.CityCulture.Keys.OrderByDescending(p => p.Length))
            if (text.StartsWith(place + " ", StringComparison.OrdinalIgnoreCase)) { text = text[(place.Length + 1)..]; break; }
        return string.Join(" ", text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w is "of" or "the" or "and" ? w : char.ToUpperInvariant(w[0]) + w[1..]));
    }

    /// <summary>The city whose names must not repeat: the place, Alexandria for "Alexander", one stage of a colony.</summary>
    private static string NpcCity(string place) => place == "Alexander" ? "Alexandria" : place.Length > 0 ? place : "Elsewhere";

    /// <summary>The city of the seed: a colony's stages share it, so the same role keeps its name as the colony grows.</summary>
    private static string NpcSeedCity(string place)
        => Regex.Match(place, @"^(Colony \d+) stage") is { Success: true } m ? m.Groups[1].Value : NpcCity(place);

    /// <summary>The cultures of Christian Europe (their own priests); elsewhere a priest or missionary in the 0.70 cleric's
    /// robe is a European missionary (Jesuits, Franciscans and Dominicans from Portugal, Spain, Italy and France).</summary>
    private static readonly HashSet<string> ChristianCultures = new(StringComparer.OrdinalIgnoreCase)
        { "Norwegian", "Icelandic", "Swedish", "German", "English", "Dutch", "French", "Portuguese", "Spanish", "Catalan", "Italian", "Greek", "Mixed European" };

    private static string NpcCulture(NpcNameSubject s)
    {
        if (s.Original.StartsWith("Mayan ", StringComparison.OrdinalIgnoreCase)) return "Maya";
        if (s.Original.Contains("Chinese", StringComparison.OrdinalIgnoreCase) || s.Original.Contains("Taoist", StringComparison.OrdinalIgnoreCase)) return "Chinese";
        string culture = NpcNamePools.CityCulture.TryGetValue(NpcSeedCity(s.Place), out string? c) ? c
            : NpcNamePools.CityCulture.TryGetValue(s.Place, out c) ? c : "Mixed European";
        if (s.Original is "Priest" or "Missionary" && !ChristianCultures.Contains(culture)) return MissionaryCulture;
        return culture;
    }

    private const string MissionaryCulture = "European missionary";

    /// <summary>Men's names of the Portuguese, Spanish, Italian and French pools, in turn.</summary>
    private static readonly Lazy<NpcNamePools.Pool> MissionaryPool = new(() =>
    {
        string[][] pools = new[] { "Portuguese", "Spanish", "Italian", "French" }.Select(c => NpcNamePools.Cultures[c].Male).ToArray();
        var names = new List<string>();
        for (int i = 0; i < pools.Max(p => p.Length); i++)
            foreach (string[] pool in pools)
                if (i < pool.Length && !names.Contains(pool[i], StringComparer.OrdinalIgnoreCase)) names.Add(pool[i]);
        return new NpcNamePools.Pool(names.ToArray(), Array.Empty<string>());
    });

    /// <summary>A name of the pool not yet taken in the city: the seed's slot (FNV-1a, stable across runs), then the next ones.</summary>
    private string PickNpcName(string culture, bool female, string seed, HashSet<string> taken)
    {
        NpcNamePools.Pool pool = NpcNamePools.Cultures.TryGetValue(culture, out NpcNamePools.Pool? p) ? p : NpcMayaPool.Culture == culture ? NpcMayaPool.Pool
            : culture == MissionaryCulture ? MissionaryPool.Value : NpcNamePools.Cultures["Mixed European"];
        string[] names = female && pool.Female.Length > 0 ? pool.Female : pool.Male;
        uint hash = 2166136261;
        foreach (byte b in Encoding.UTF8.GetBytes(seed)) hash = (hash ^ b) * 16777619;
        int start = (int)(hash % (uint)names.Length);
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[(start + i) % names.Length];
            if (!taken.Contains(name)) return name;
        }
        // every name of the pool is taken in this city: the next pool of the same culture's other gender is no answer, so
        // the seed's own name with the number of the round (reported; add names to the pool)
        for (int round = 2; ; round++)
        {
            string name = names[start] + " " + round;
            if (taken.Contains(name)) continue;
            _notes.Add($"NPC names: the {culture} pool is used up in a city; '{name}' given (add names to NpcNamePools)");
            return name;
        }
    }
}

internal enum NpcKind { Person, Role, Thing }

/// <summary>Person: keeps Name (the 0.70 name, or the person's name cut out of it) with Title; Role: a pooled personal name
/// with Title; Thing: no name, no title (a chest, a plant).</summary>
internal sealed record NpcEntry(NpcKind Kind, string Name, string Title);

/// <summary>Yucatec Maya names for the Mayan people of the Salinas station: baptismal name and Maya lineage name, as the
/// 16th-century Yucatan records write them (Pech, Chi, Cocom, Couoh, Xiu...).</summary>
internal static class NpcMayaPool
{
    public const string Culture = "Maya";
    public static readonly NpcNamePools.Pool Pool = new(
        new[] { "Juan Chi", "Pedro Pech", "Francisco Cocom", "Diego Couoh", "Gaspar Chel", "Andres Canul", "Pablo Tun", "Martin Ek",
            "Lorenzo May", "Gonzalo Xiu", "Alonso Ucan", "Baltasar Dzib", "Melchor Poot", "Tomas Cupul", "Mateo Itza", "Domingo Balam",
            "Nicolas Chan", "Sebastian Huchim", "Bartolome Kumul", "Jeronimo Tzuc", "Cristobal Moo", "Esteban Canche", "Miguel Noh", "Gaspar Uc" },
        new[] { "Ana Pech", "Catalina Chi", "Ines Couoh", "Isabel Tun", "Juana Ek", "Francisca May", "Magdalena Balam", "Beatriz Cocom",
            "Lucia Chan", "Clara Noh", "Luisa Poot", "Agustina Xiu" });
}
