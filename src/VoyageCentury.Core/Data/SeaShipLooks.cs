using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>One line of ship-looks.json: whom it fits (empty = anybody) and what such a ship may look like.</summary>
public sealed class ShipLookRule
{
    /// <summary>"Pirate", "Navy" or a traffic role ("Trade", "Convoy", "Patrol", "Escort"); a smuggler of the traffic is a pirate.</summary>
    public string Role { get; set; } = "";
    /// <summary>The ship's own name: bosses, flagships, traffic tiers (the names of seacombat.json).</summary>
    public List<string> Names { get; set; } = [];
    public List<string> Nations { get; set; } = [];
    /// <summary>Region prefixes ("Crete", "Ottoman") or waters of the open sea (<see cref="SeaShipLooks.Waters"/>).</summary>
    public List<string> At { get; set; } = [];
    /// <summary>First and last pirate rank.</summary>
    public List<int> Ranks { get; set; } = [];
    public List<string> Kinds { get; set; } = [];

    public List<int> Hulls { get; set; } = [];
    public List<int> Colors { get; set; } = [];
    public List<int> Sails { get; set; } = [];
    /// <summary>S/Flag; missing = the nation's, or none.</summary>
    public int? Flag { get; set; }
    public string Note { get; set; } = "";

    public bool Fits(string role, string name, string nation, string prefix, string waters, int rank, string kind)
        => (Role.Length == 0 || Same(Role, role)) && (Names.Count == 0 || Has(Names, name)) && (Nations.Count == 0 || Has(Nations, nation))
           && (At.Count == 0 || (prefix.Length > 0 ? Has(At, prefix) : Has(At, waters)))
           && (Ranks.Count < 2 || (rank >= Ranks[0] && rank <= Ranks[1])) && (Kinds.Count == 0 || Has(Kinds, kind));

    private static bool Has(List<string> list, string value) => value.Length > 0 && list.Contains(value, StringComparer.OrdinalIgnoreCase);

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A part of a world map outside every pirate region.</summary>
public sealed class ShipWaters
{
    public string Key { get; set; } = "";
    public int Map { get; set; }
    public float MinX { get; set; }
    public float MaxX { get; set; }
    public float MinZ { get; set; }
    public float MaxZ { get; set; }
}

public sealed class NationalLook
{
    public int Flag { get; set; }
    public List<int> Sails { get; set; } = [];
    public string Note { get; set; } = "";
}

/// <summary>
/// data/game/ship-looks.json: which hull, hull colour, sail cloth and flag an NPC ship shows, by faction, waters, rank and kind
/// (docs/sea-combat.md "Looks"). Only the look: everything a fight needs comes from seacombat.json. A ship no rule fits keeps the
/// hull seacombat.json gives its rank or tier.
/// </summary>
public sealed class SeaShipLooks
{
    public const string File = "ship-looks.json";
    public const string Pirate = "Pirate", Navy = "Navy";

    /// <summary>Hull colours every ship model of our own has.</summary>
    public List<int> OwnHullColors { get; set; } = [];
    public List<ShipWaters> Waters { get; set; } = [];
    public Dictionary<string, NationalLook> Nations { get; set; } = [];
    /// <summary>The roles that show their nation's sails; the others only fly its flag.</summary>
    public List<string> NationalSailRoles { get; set; } = [];
    public List<ShipLookRule> Rules { get; set; } = [];

    public static SeaShipLooks Load(EmulatorSettings settings)
    {
        string path = settings.Resolve(Path.Combine("data", "game", File));
        if (!System.IO.File.Exists(path)) return new SeaShipLooks();
        try
        {
            return JsonSerializer.Deserialize<SeaShipLooks>(System.IO.File.ReadAllText(path), EmulatorSettings.Json) ?? new SeaShipLooks();
        }
        catch (Exception exception)
        {
            Log.Warn("Sea", $"{File} unreadable: {exception.Message}");
            return new SeaShipLooks();
        }
    }

    public string WatersAt(int map, float x, float z)
        => Waters.FirstOrDefault(w => w.Map == map && x >= w.MinX && x <= w.MaxX && z >= w.MinZ && z <= w.MaxZ)?.Key ?? "";

    /// <summary>
    /// Dresses a ship. <paramref name="seed"/> picks among the looks of its rule, so a ship looks the same to everybody and in
    /// its battle copy; the ship's Name, Nation, Rank and Kind must be set (<paramref name="name"/>
    /// where the data calls it otherwise than the client).
    /// </summary>
    public void Dress(SeaNpcDefinition ship, string role, string prefix, string waters, int seed, string name = "")
    {
        ShipLookRule? rule = Rules.FirstOrDefault(r => r.Hulls.Count > 0 && r.Fits(role, name.Length > 0 ? name : ship.Name, ship.Nation, prefix, waters, ship.Rank, ship.Kind));
        if (rule != null)
        {
            ship.Model = Pick(rule.Hulls, seed, 1);
            List<int> colors = rule.Colors.Count > 0 ? rule.Colors : IsOwn(ship.Model) ? OwnHullColors : [];
            ship.Color = colors.Count > 0 ? Pick(colors, seed, 2) : 0;
            if (rule.Sails.Count > 0) ship.SailCloth = Pick(rule.Sails, seed, 3);
            ship.Flag = rule.Flag ?? ship.Flag;
        }
        if (Nations.GetValueOrDefault(ship.Nation) is not { } nation) return;
        if (rule?.Flag == null) ship.Flag = nation.Flag;
        if (rule is not { Sails.Count: > 0 } && nation.Sails.Count > 0 && NationalSailRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
            ship.SailCloth = Pick(nation.Sails, seed, 3);
    }

    /// <summary>A number that stays the same from run to run (string.GetHashCode does not).</summary>
    public static int Seed(string text) => (int)text.Aggregate(2166136261u, (hash, c) => (hash ^ c) * 16777619u);

    private static bool IsOwn(int model) => model is >= 2019001 and <= 2019999;

    private static int Pick(List<int> list, int seed, int part)
    {
        uint hash = ((uint)seed + 1) * 2654435761u ^ (uint)part * 0x9E3779B1u;
        hash = (hash ^ hash >> 15) * 0x85EBCA6Bu;
        hash ^= hash >> 13;
        return list[(int)(hash % (uint)list.Count)];
    }
}
