using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>What one of the five grades asks for and gives, the same for every company.</summary>
public sealed class CompanyShipGrade
{
    public int Grade { get; set; }
    public int Rank { get; set; }
    /// <summary>Level of the company's main skill (CompanyDefinition.MainSkill).</summary>
    public int MainSkill { get; set; }
    public int Voyage { get; set; }
    /// <summary>The level of the normal ship whose hull and values she has.</summary>
    public int Tier { get; set; }
    /// <summary>The attribute of her class is at least at this level when she arrives.</summary>
    public int Attribute { get; set; }
    public int Silver { get; set; }
    /// <summary>Pieces of timber, and as many of metal, by the level of the material.</summary>
    public Dictionary<int, int> Materials { get; set; } = [];
}

/// <summary>The ships of one company.</summary>
public sealed class CompanyShipLine
{
    public string Company { get; set; } = "";
    /// <summary>1 to 3: the tens of S/Company, whose units are the grade.</summary>
    public int Number { get; set; }
    /// <summary>ShipRebuildRules.Battle, Merchant or Adventure.</summary>
    public int Kind { get; set; }
    public int Sail { get; set; }
    /// <summary>The name a bought ship has until her captain renames her.</summary>
    public string ShipName { get; set; } = "";
    /// <summary>The model of each grade, ours; and the 0.70 hull whose size, picture and masts it has while nothing else is known of it.</summary>
    public List<int> Hulls { get; set; } = [];
    public List<int> Stock { get; set; } = [];
    public CompanyPerson? Shipwright { get; set; }
}

/// <summary>
/// The ships the companies build for their members: data/game/company-ships.json (docs/design/organisations.md section 8) [ours,
/// owner's decisions 2026-12-23 and 2026-12-26]. They are normal 0.70 hulls with the values of the normal ship of that size and
/// they level like one; what differs is how a captain gets them and how they look. An owned one says so itself
/// (OwnedShip.Company, Grade, SilverPaid).
/// </summary>
public sealed class CompanyShipBook
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, CompanyShipBook> Loaded = [];

    /// <summary>How many grades can be had today.</summary>
    public int OpenGrades { get; set; }
    public List<CompanyShipGrade> Grades { get; set; } = [];
    public List<CompanyShipLine> Lines { get; set; } = [];

    public CompanyShipLine? Line(string company) => company.Length == 0 ? null : Lines.FirstOrDefault(line => line.Company == company);

    public CompanyShipLine? LineOf(int npc) => Lines.FirstOrDefault(line => line.Shipwright?.Id == npc);

    public CompanyShipGrade? Grade(int grade) => Grades.FirstOrDefault(entry => entry.Grade == grade);

    /// <summary>S/Company, how others see whose ship she is: the company's number and her grade, 0 for a normal ship.</summary>
    public int Look(OwnedShip ship) => Line(ship.Company) is { } line ? Look(line, ship.Grade) : 0;

    public static int Look(CompanyShipLine line, int grade) => 10 * line.Number + grade;

    /// <summary>
    /// The ship of a grade: the values of the line's class at the grade's level, the look of whatever hull the table names, whose
    /// type name and picture come from its 0.70 stand-in. The hull can be exchanged in company-ships.json without touching a value, and ships already bought take the new look.
    /// </summary>
    public ShipDefinition TypeOf(ShipCatalogData yard, CompanyShipLine line, int grade)
    {
        int index = Math.Clamp(grade, 1, line.Hulls.Count) - 1, model = line.Hulls[index], tier = Grade(grade)?.Tier ?? 0;
        return _types.GetOrAdd((model, line.Kind, tier), _ =>
        {
            ShipDefinition look = yard.Find(model) ?? yard.Find(line.Stock.ElementAtOrDefault(index)) ?? new ShipDefinition { Photo = 200100 + model % 100 };
            var type = new ShipDefinition
            {
                Model = model, Name = look.Name, Label = look.Label, Photo = look.Photo, Kind = line.Kind, Tier = tier, Dyeable = look.Dyeable,
                MastFront = look.MastFront, MastMiddle = look.MastMiddle, MastBack = look.MastBack,
            };
            if (yard.FindClass(line.Kind, tier) is { } values) type.Take(values);
            return type;
        });
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int, int, int), ShipDefinition> _types = new();

    /// <summary>Everything a grade takes, by article: timber and metal of each level.</summary>
    public static IEnumerable<(string Kind, string Item, int Level, int Count)> Materials(FleetRules rules, CompanyShipGrade grade)
        => new[] { ("timber", rules.Timber), ("metal", rules.Metal) }.SelectMany(kind => grade.Materials.OrderBy(entry => entry.Key)
            .Select(entry => (kind.Item1, ShipRebuildRules.MaterialKey(kind.Item2, entry.Key), entry.Key, entry.Value)))
            .Where(entry => entry.Item2.Length > 0);

    public static CompanyShipBook For(EmulatorSettings settings)
    {
        string path = Path.GetFullPath(Path.Combine(settings.Root, "data", "game", "company-ships.json"));
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out CompanyShipBook? book)) return book;
            try
            {
                if (File.Exists(path)) book = JsonSerializer.Deserialize<CompanyShipBook>(File.ReadAllText(path), EmulatorSettings.Json);
            }
            catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException)
            {
                Log.Warn("Companies", $"Could not read {path}: {exception.Message}");
            }
            return Loaded[path] = book ?? new CompanyShipBook();
        }
    }

    /// <summary>The shipwrights belong to their companies' people: they stand in the head halls and greet by rank.</summary>
    public static CompanyBook WithShipwrights(CompanyBook book, EmulatorSettings settings)
    {
        foreach (CompanyShipLine line in For(settings).Lines)
            if (line.Shipwright is { } person && book.Find(line.Company) is { } company && company.People.All(other => other.Id != person.Id)) company.People.Add(person);
        return book;
    }

    /// <summary>The shipwrights' answer that opens the window.</summary>
    public void AddOffers(Dictionary<int, NpcDefinition> npcs)
    {
        foreach (CompanyShipLine line in Lines)
            if (line.Shipwright is { } person && npcs.TryGetValue(person.Id, out NpcDefinition? npc) && npc.Extra.All(option => option.Option != Sessions.ClientSession.CompanyShipsOption))
                npc.Extra.Add(new NpcOption { Option = Sessions.ClientSession.CompanyShipsOption, Text = "Show me the company ships" });
    }
}
