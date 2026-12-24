using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Beggars, monks and worshippers of the towns (OpenVCO addition, data/game/devout.json; docs/city-life.md "Beggars, monks and
/// worshippers"): who kneels or sits where, who walks the streets, and what they say. Only our own client asks for them and
/// draws them; nobody can give them anything (owner decision).
/// </summary>
public static class TownDevout
{
    /// <summary>One way such a person looks: the 0.70 figure and how it is held.</summary>
    public sealed class Look
    {
        /// <summary>"beggar", "sitter" (a monk or sadhu at rest), "worshipper", "monk" (walks the streets) or
        /// "smoker" (sits on a <see cref="Carpet"/>).</summary>
        public string Kind { get; set; } = "";
        public int Model { get; set; }
        /// <summary>Another colour of the cloth (ClothDye), "" = as it is.</summary>
        public string Dye { get; set; } = "";
        public float Size { get; set; } = 1f;
        /// <summary>FloorPoses.Legs and FloorPoses.Hands; "" for who walks.</summary>
        public string Legs { get; set; } = "";
        public string Hands { get; set; } = "";
        /// <summary>How far the figure is raised, so that hems and shoes stay on the ground (m).</summary>
        public float Lift { get; set; }
        /// <summary>What lies before them, is under them or in their hands (TownDevoutProps of the client).</summary>
        public List<string> Props { get; set; } = [];
        /// <summary>The words they use (<see cref="Words"/>).</summary>
        public string Speech { get; set; } = "";
    }

    /// <summary>What a kind of person says: pleas aloud now and then, lines when spoken to.</summary>
    public sealed class Words
    {
        public List<string> Pleas { get; set; } = [];
        public List<string> Lines { get; set; } = [];
    }

    /// <summary>Somebody on the ground: heading in tenths of a degree like the seats.</summary>
    public sealed class Person
    {
        public string Look { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public int Heading { get; set; }
    }

    /// <summary>A carpet with a water pipe (docs/city-life.md "Pipes and water pipes"): its middle, the way to the street, and the looks of the
    /// men on it in the order of OpenVCO.Formats.Actors.CoffeeRound.Seats.</summary>
    public sealed class Carpet
    {
        /// <summary>Which carpet and pipe (CoffeeRound.Which).</summary>
        public int Variant { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public int Heading { get; set; }
        public List<string> Men { get; set; } = [];
    }

    public sealed class Town
    {
        public string Name { get; set; } = "";
        public List<Person> People { get; set; } = [];
        /// <summary>The looks of the monks who walk here.</summary>
        public List<string> Walkers { get; set; } = [];
        public List<Carpet> Carpets { get; set; } = [];
    }

    public sealed class Book
    {
        public Dictionary<string, Look> Looks { get; set; } = [];
        public Dictionary<string, Words> Speech { get; set; } = [];
        public Dictionary<string, Town> Scenes { get; set; } = [];

        public Town? In(int scene) => Scenes.GetValueOrDefault(scene.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerContext, Book> Loaded = new();

    public static string FileOf(EmulatorSettings settings) => settings.Resolve(Path.Combine("data", "game", "devout.json"));

    public static Book Of(ServerContext context) => Loaded.GetValue(context, c => Load(FileOf(c.Settings)));

    public static Book Load(string path)
        => File.Exists(path) ? JsonSerializer.Deserialize<Book>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new Book() : new Book();
}
