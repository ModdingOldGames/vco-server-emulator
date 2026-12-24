using System.Text.Json;
using OpenVCO.Formats.Navigation;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The seats of a scene and who sits on them (OpenVCO addition, docs/city-life.md "Seats"): the chairs, benches and stools
/// <see cref="SeatFinder"/> reads from the scene's own geometry, plus hand-placed seats of data/game/seats.json for scenes
/// whose furniture it cannot read (Seoul and Edo taverns sit on the floor at low tables). One sitter per seat: players and
/// full bots claim a seat through "TownLife Sit &lt;index&gt;"; a claim lapses when its holder stands up, leaves the scene or
/// logs off (checked lazily on the next claim). The client's townsfolk keep off seats a real sitter holds.
/// </summary>
public sealed class SeatBoard
{
    public sealed class AuthoredSeat
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public int Heading { get; set; }
        public float StandX { get; set; }
        public float StandZ { get; set; }
        public string Kind { get; set; } = "authored";
    }

    public sealed class AuthoredScene
    {
        /// <summary>Drop the found seats of the scene (only the authored ones count).</summary>
        public bool NoFound { get; set; }
        public List<AuthoredSeat> Add { get; set; } = [];
        /// <summary>Found seats within 0.4 m of one of these points are dropped.</summary>
        public List<float[]> Remove { get; set; } = [];
        /// <summary>The town's name, for the reader of the file.</summary>
        public string Name { get; set; } = "";
        /// <summary>Benches, stools, stumps and crates put down in the open (SeatProps), written by the placer in
        /// TownSeatPlacementTests (OPENVCO_WRITE_SEATS=1).</summary>
        public List<PlacedSeat> Props { get; set; } = [];
        /// <summary>Places on the town's own quays, piers, terraces and low walls (TownLedgePlacementTests).</summary>
        public List<PlacedLedge> Ledges { get; set; } = [];
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerContext, SeatBoard> Boards = new();

    public static SeatBoard Of(ServerContext context) => Boards.GetValue(context, c => new SeatBoard(c));

    private readonly ServerContext _context;
    private readonly Dictionary<int, IReadOnlyList<SeatPlace>> _seats = [];
    private readonly Dictionary<(int Scene, int Index), string> _taken = [];
    private Dictionary<string, AuthoredScene>? _authored;

    private SeatBoard(ServerContext context) => _context = context;

    /// <summary>The scene's seats (found and authored), indexed as the client sees them.</summary>
    public IReadOnlyList<SeatPlace> Seats(int scene)
    {
        lock (_seats)
        {
            if (_seats.TryGetValue(scene, out IReadOnlyList<SeatPlace>? known)) return known;
            _authored ??= LoadAuthored(_context.Settings);
            _authored.TryGetValue(scene.ToString(System.Globalization.CultureInfo.InvariantCulture), out AuthoredScene? own);
            var list = new List<SeatPlace>();
            if (own == null || !own.NoFound)
                foreach (SeatPlace s in SeatFinder.Get(_context.Settings.ResourcePath, scene))
                    if (own == null || !own.Remove.Any(r => r.Length >= 2 && (r[0] - s.X) * (r[0] - s.X) + (r[1] - s.Z) * (r[1] - s.Z) < 0.16f))
                        list.Add(new SeatPlace { X = s.X, Y = s.Y, Z = s.Z, Heading = s.Heading, Kind = s.Kind, Rise = s.Rise, StandX = s.StandX, StandZ = s.StandZ, AtTable = s.AtTable });
            if (own != null)
                foreach (AuthoredSeat a in own.Add)
                    list.Add(new SeatPlace { X = a.X, Y = a.Y, Z = a.Z, Heading = a.Heading, Kind = a.Kind, StandX = a.StandX, StandZ = a.StandZ, AtTable = true });
            if (own != null) foreach (PlacedSeat p in own.Props) list.AddRange(SeatProps.Places(p));
            if (own != null) list.AddRange(own.Ledges.Select(PlacedLedge.Place));
            for (int i = 0; i < list.Count; i++) list[i].Index = i;
            return _seats[scene] = list;
        }
    }

    /// <summary>The seats put down in the scene, for the client to draw ("TownLife Props").</summary>
    public IReadOnlyList<PlacedSeat> Props(int scene)
    {
        lock (_seats)
        {
            _authored ??= LoadAuthored(_context.Settings);
            return _authored.TryGetValue(scene.ToString(System.Globalization.CultureInfo.InvariantCulture), out AuthoredScene? own) ? own.Props : [];
        }
    }

    public static Dictionary<string, AuthoredScene> LoadAuthored(VoyageCentury.Core.Configuration.EmulatorSettings settings)
    {
        string path = settings.Resolve(Path.Combine("data", "game", "seats.json"));
        try
        {
            if (File.Exists(path))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (doc.RootElement.TryGetProperty("Scenes", out JsonElement scenes))
                    return JsonSerializer.Deserialize<Dictionary<string, AuthoredScene>>(scenes.GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return [];
    }

    /// <summary>Who sits on the seat (a name), or null.</summary>
    public string? Holder(int scene, int index)
    {
        lock (_taken)
        {
            if (!_taken.TryGetValue((scene, index), out string? name)) return null;
            if (StillSeated(scene, index, name)) return name;
            _taken.Remove((scene, index));
            return null;
        }
    }

    private bool StillSeated(int scene, int index, string name)
    {
        ClientSession? holder = _context.World.Sessions.FirstOrDefault(s => s.InWorld && s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return holder != null && holder.Scene == scene && holder.Resting && holder.SeatIndex == index;
    }

    /// <summary>Claims a free seat for the session (true), false when someone else holds it.</summary>
    public bool TryClaim(int scene, int index, string name)
    {
        lock (_taken)
        {
            string? holder = Holder(scene, index);
            if (holder != null && !holder.Equals(name, StringComparison.OrdinalIgnoreCase)) return false;
            _taken[(scene, index)] = name;
            return true;
        }
    }

    public void Release(int scene, int index, string name)
    {
        lock (_taken)
            if (_taken.TryGetValue((scene, index), out string? holder) && holder.Equals(name, StringComparison.OrdinalIgnoreCase)) _taken.Remove((scene, index));
    }

    /// <summary>Indexes of the scene's held seats.</summary>
    public List<int> Held(int scene)
    {
        lock (_taken) return _taken.Keys.Where(k => k.Scene == scene).Select(k => k.Index).Where(i => Holder(scene, i) != null).ToList();
    }
}
