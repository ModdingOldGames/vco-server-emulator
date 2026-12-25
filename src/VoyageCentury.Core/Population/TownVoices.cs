using System.Runtime.CompilerServices;
using OpenVCO.Formats.Misc;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Which language the people of a scene speak by birth (docs/voices.md). The client greets with recorded words only in that language and
/// otherwise makes sounds without words, so only the languages the voices can speak are told. Nobody is given another people's language
/// instead: Catalans, Icelanders, Javanese, Wolof, Akan, Mbundu, Somali, Gujarati, Sinhalese, Maya and Nahua have none here. An NPC's comes from
/// the culture his name was drawn from (data/game/npc-names.csv, "pool: English"), the townsfolk's from the city.
/// </summary>
public static class TownVoices
{
    /// <summary>Culture of the name pool, language, and the cities whose townsfolk speak it.</summary>
    private static readonly (string Pool, string Tongue, string[] Cities)[] Tongues =
    [
        ("English", "en", ["London"]),
        ("Dutch", "nl", ["Amsterdam", "Cape Town"]),
        ("German", "de", ["Hamburg"]),
        ("Norwegian", "no", ["Oslo"]),
        ("Swedish", "sv", ["Stockholm"]),
        ("French", "fr", ["Bordeaux"]),
        ("Spanish", "es", ["Seville", "Las Palmas"]),
        ("Portuguese", "pt", ["Lisbon", "Madeira"]),
        ("Italian", "it", ["Genoa", "Venice"]),
        ("Greek", "el", ["Athens"]),
        ("Ottoman Turkish", "tr", ["Istanbul"]),
        ("Arabic", "ar", ["Beirut", "Alexand", "Tripoli", "Algiers", "Suez", "Aden", "Muscat", "Basra"]),
        ("Swahili", "sw", ["Mozambique"]),
        ("Malay", "ms", ["Malacca"]),
        ("Vietnamese", "vi", ["Tourane"]),
        ("Chinese", "zh", ["Quanzhou", "Zhigu", "Beijing"]),
        ("Korean", "ko", ["Seoul", "Jejudo", "Ulleung"]),
        ("Japanese", "ja", ["Nagasaki", "Edo"]),
    ];

    private static readonly ConditionalWeakTable<ServerContext, Dictionary<int, List<Speaker>>> Known = new();

    /// <summary>An NPC with words of his own; Seller: he keeps a shop or a tavern, and bids customers welcome.</summary>
    public sealed record Speaker(int Npc, string Tongue, bool Seller);

    /// <summary>The language of the townsfolk; "" = none we have words for.</summary>
    public static string TongueOf(ServerContext context, int scene)
    {
        string city = TownLife.CityOf(context, scene);
        return city.Length == 0 ? "" : Tongues.FirstOrDefault(t => t.Cities.Any(c => city.StartsWith(c, StringComparison.OrdinalIgnoreCase))).Tongue ?? "";
    }

    /// <summary>The NPCs of a scene who speak such a language.</summary>
    public static List<Speaker> Speakers(ServerContext context, int scene)
        => Known.GetValue(context, Load).GetValueOrDefault(scene) ?? [];

    private static Dictionary<int, List<Speaker>> Load(ServerContext context)
    {
        var result = new Dictionary<int, List<Speaker>>();
        // by scene and name: an event's NPC has no number of its own in the table
        var rows = NpcNameTable.Read(NpcNames.TablePath(context.Settings)).Where(r => r.Name.Length > 0).ToLookup(r => (r.Scene, r.Original, r.Name));
        foreach (NpcDefinition npc in context.Data.Npcs.Values)
        {
            string source = rows[(npc.Scene, npc.Name, npc.PersonalName)].FirstOrDefault()?.Source ?? "";
            string tongue = Tongues.FirstOrDefault(t => source == "pool: " + t.Pool || source == "pool: " + t.Pool + " (woman)").Tongue ?? "";
            if (tongue.Length == 0) continue;
            if (!result.TryGetValue(npc.Scene, out List<Speaker>? list)) result[npc.Scene] = list = [];
            list.Add(new Speaker(npc.Id, tongue, npc.Shop is { Count: > 0 } || npc.Name.Contains("Tavern Keeper", StringComparison.OrdinalIgnoreCase)));
        }
        return result;
    }
}
