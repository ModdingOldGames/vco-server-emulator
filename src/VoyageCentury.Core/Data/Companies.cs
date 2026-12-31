using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>What a rank of a company asks for: skill levels and standing.</summary>
public sealed class CompanyRank
{
    public string Title { get; set; } = "";
    public int Main { get; set; }
    public int Second { get; set; }
    public int Standing { get; set; }
}

/// <summary>Something one of the company's people says; the last line that fits the player counts.</summary>
public sealed class CompanyLine
{
    public string Text { get; set; } = "";
    public int MinRank { get; set; }
    /// <summary>Said once this quest is done; 0 = no condition.</summary>
    public int After { get; set; }
    /// <summary>Said only when this is remembered (TalkVariant.When); "" = no condition.</summary>
    public string When { get; set; } = "";
}

/// <summary>A line of somebody who belongs to no company (CompanyBook.Greetings).</summary>
public sealed class CompanyRemark
{
    public int Npc { get; set; }
    public string When { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class CompanyPerson
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>A 0.70 person's look, by its number.</summary>
    public int Model { get; set; }
    /// <summary>The room or camp and the place in it (its places.json / camp.json) where he stands.</summary>
    public int Room { get; set; }
    public string Place { get; set; } = "";
    /// <summary>Where he stands when he belongs to no room: a scene of the world and the spot in it.</summary>
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public int Facing { get; set; }
    /// <summary>He sits on the seat of data/game/seats.json that stands on his spot, and nobody else does.</summary>
    public bool Sits { get; set; }
    /// <summary>He is there only while one of these holds (ClientSession.RememberedAny); empty = always.</summary>
    public List<string> When { get; set; } = [];
    public List<CompanyLine> Lines { get; set; } = [];
    /// <summary>A conversation of his own, open to everybody at any time, with no task behind it (pages as in QuestDefinition.OfferTalk);
    /// empty = he only says his lines.</summary>
    public List<TalkNode> Talk { get; set; } = [];
}

public sealed class CompanyDefinition
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The head hall (rooms.json).</summary>
    public int Hall { get; set; }
    public string MainSkill { get; set; } = "";
    /// <summary>"WEAPON" = the best weapon skill.</summary>
    public string SecondSkill { get; set; } = "";
    public List<CompanyRank> Ranks { get; set; } = [];
    /// <summary>How many of the ranks can be reached today.</summary>
    public int OpenRanks { get; set; }
    /// <summary>Where one joins, for the journal.</summary>
    public string JoinHint { get; set; } = "";
    public List<CompanyPerson> People { get; set; } = [];
    /// <summary>What the leader says while only standing is missing for the next task; {0} = who has work meanwhile.</summary>
    public string ShortOfStanding { get; set; } = "";
    /// <summary>Who hears the oath of CompanyBook.OathRank and releases a captain from it, and what is said (pages release, released, return, sworn, elsewhere).</summary>
    public int Leader { get; set; }
    public List<TalkNode> OathTalk { get; set; } = [];
}

/// <summary>The companies one joins and rises in: data/game/companies.json (docs/design/organisations.md).</summary>
public sealed class CompanyBook
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, CompanyBook> Loaded = [];

    public List<CompanyDefinition> Companies { get; set; } = [];

    /// <summary>What people outside the companies say to a captain because of them; the last line that fits counts.</summary>
    public List<CompanyRemark> Greetings { get; set; } = [];

    /// <summary>The rank that comes with an oath to serve no other company (0: none).</summary>
    public int OathRank { get; set; }

    public CompanyDefinition? Find(string key) => Companies.FirstOrDefault(company => company.Key == key);

    public CompanyPerson? Person(int npc) => Companies.SelectMany(company => company.People).FirstOrDefault(person => person.Id == npc);

    public CompanyDefinition? Of(int npc) => Companies.FirstOrDefault(company => company.People.Any(person => person.Id == npc));

    public static CompanyBook For(EmulatorSettings settings)
    {
        string path = Path.GetFullPath(Path.Combine(settings.Root, "data", "game", "companies.json"));
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out CompanyBook? book)) return book;
            try
            {
                if (File.Exists(path)) book = JsonSerializer.Deserialize<CompanyBook>(File.ReadAllText(path), EmulatorSettings.Json);
            }
            catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException)
            {
                Log.Warn("Companies", $"Could not read {path}: {exception.Message}");
            }
            return Loaded[path] = CompanyShipBook.WithShipwrights(book ?? new CompanyBook(), settings);
        }
    }

    /// <summary>Puts the companies' people into their halls and camps. A room that is not there leaves its people out, and
    /// QuestCompletability then holds back the quests that need them.</summary>
    public void AddPeople(Dictionary<int, NpcDefinition> npcs)
    {
        foreach (CompanyDefinition company in Companies)
            foreach (CompanyPerson person in company.People)
            {
                if (person.Scene != 0)
                {
                    if (!npcs.TryAdd(person.Id, new NpcDefinition
                    {
                        Id = person.Id, Scene = person.Scene, Model = person.Model, Name = person.Name, PersonalName = person.Name, Title = person.Title,
                        Greeting = person.Lines.FirstOrDefault()?.Text ?? "Good day.", X = person.X, Y = person.Y, Z = person.Z, Facing = person.Facing, Sits = person.Sits, Story = person.When,
                    })) Log.Warn("Companies", $"{person.Name}: number {person.Id} is taken");
                    continue;
                }
                // not placed yet: the quests that need him are held back
                if (person.Room == 0) continue;
                if (RoomCatalog.File(person.Room) is not { } room) { Log.Warn("Companies", $"{person.Name}: room {person.Room} is not there"); continue; }
                if (room.Place(person.Place) is not { } place) { Log.Warn("Companies", $"{person.Name}: room {person.Room} has no place \"{person.Place}\""); continue; }
                if (npcs.ContainsKey(person.Id)) { Log.Warn("Companies", $"{person.Name}: number {person.Id} is taken"); continue; }
                npcs[person.Id] = new NpcDefinition
                {
                    Id = person.Id, Scene = room.Scene, Model = person.Model, Name = person.Name, PersonalName = person.Name, Title = person.Title,
                    Greeting = person.Lines.FirstOrDefault()?.Text ?? "Good day.", X = place.X, Y = place.Y, Z = place.Z,
                    Facing = (int)(((place.Facing % 360) + 360) % 360 * 10), Room = person.Room, Story = person.When,
                };
            }
    }
}
