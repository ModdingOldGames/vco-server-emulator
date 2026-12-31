using System.Text.Json;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;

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
        /// <summary>[x, z] of found seats out of doors that are real ones (looked at one by one): the finder also takes tree tops,
        /// carts, goods and railings for seats there, so bots use only these, the added and the placed ones.</summary>
        public List<float[]> Real { get; set; } = [];
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerContext, SeatBoard> Boards = new();

    public static SeatBoard Of(ServerContext context) => Boards.GetValue(context, c => new SeatBoard(c));

    private readonly ServerContext _context;
    private readonly Dictionary<int, IReadOnlyList<SeatPlace>> _seats = [];
    private readonly Dictionary<int, List<int>> _outdoor = [];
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
            int found = list.Count - (own == null ? 0 : own.Add.Count + own.Props.Sum(p => SeatProps.Of(p.Prop)?.Places.Length ?? 0) + own.Ledges.Count);
            for (int i = 0; i < list.Count; i++) list[i].Index = i;
            _outdoor[scene] = own == null ? [] : [.. list.Where(s => s.Index >= found || own.Real.Any(r => r.Length >= 2 && MathF.Abs(r[0] - s.X) + MathF.Abs(r[1] - s.Z) < 0.1f)).Select(s => s.Index)];
            return _seats[scene] = list;
        }
    }

    /// <summary>Indexes of the seats bots may use when they loiter ("TownLife Outdoor"): those of seats.json, none elsewhere.</summary>
    public IReadOnlyList<int> Outdoor(int scene)
    {
        lock (_seats)
        {
            Seats(scene);
            return _outdoor[scene];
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
        if (Resident(scene, index) is { } resident) return resident;
        lock (_taken)
        {
            if (!_taken.TryGetValue((scene, index), out string? name)) return null;
            if (StillSeated(scene, index, name)) return name;
            _taken.Remove((scene, index));
            return null;
        }
    }

    /// <summary>The NPC whose own seat this is (NpcDefinition.Sits), by name.</summary>
    private string? Resident(int scene, int index) => Residents(scene).GetValueOrDefault(index);

    private readonly Dictionary<int, Dictionary<int, string>> _residents = [];

    private Dictionary<int, string> Residents(int scene)
    {
        IReadOnlyList<SeatPlace> seats = Seats(scene);
        lock (_residents)
        {
            if (_residents.TryGetValue(scene, out Dictionary<int, string>? known)) return known;
            var here = new Dictionary<int, string>();
            foreach (NpcDefinition npc in _context.Data.Npcs.Values.Where(npc => npc.Sits && npc.Scene == scene))
                if (seats.FirstOrDefault(seat => (npc.X - seat.X) * (npc.X - seat.X) + (npc.Z - seat.Z) * (npc.Z - seat.Z) < 0.04f) is { } own) here[own.Index] = npc.Name;
            return _residents[scene] = here;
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
        Dictionary<int, string> own = Residents(scene);
        lock (_taken) return [.. own.Keys, .. _taken.Keys.Where(k => k.Scene == scene).Select(k => k.Index).Where(i => !own.ContainsKey(i) && Holder(scene, i) != null)];
    }
}
