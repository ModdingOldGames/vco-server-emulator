using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

public sealed class SceneLink
{
    public int Id { get; set; }
    public int Scene { get; set; }
    public string Name { get; set; } = "";
    public int Model { get; set; }
    public int ModelId { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Orient { get; set; }
    /// <summary>Optional visual ring X/Z at the rendered harbour.</summary>
    public float[]? WorldMapRingPosition { get; set; }
    /// <summary>Optional visual beacon X/Y/Z above the town. Older data can supply X/Z at sea level.</summary>
    public float[]? WorldMapBeaconPosition { get; set; }
    public float Radius { get; set; }
    public bool Sail { get; set; }
    public int TargetScene { get; set; }
    public float TargetX { get; set; }
    public float TargetY { get; set; }
    public float TargetZ { get; set; }
    public string Message { get; set; } = "";
    /// <summary>Item key the traveller must carry to pass (the Key of the Pyramid); empty = none.</summary>
    public string RequiredItem { get; set; } = "";
    /// <summary>Silver charged on passing (the Goree Island dungeon, 100,000); 0 = free.</summary>
    public int Fee { get; set; }
    /// <summary>Quests whose open step lies behind this door: their captain passes without the fee.</summary>
    public List<int> FreeFor { get; set; } = [];
    /// <summary>Key of the land instance this portal opens a team copy of (0.70 "Go to the Mallorca Instance" next to the
    /// instance's quest NPC); empty = an ordinary link (into the shared scene when the instance has SharedFloors).</summary>
    public string Instance { get; set; } = "";
    /// <summary>A way of one of our stories: it lets a captain pass while one of these holds (ClientSession.RememberedAny), else it says
    /// Message. Empty = open to everybody.</summary>
    public List<string> When { get; set; } = [];

    public bool HasObject => Model > 0;

    public float DistanceTo(float x, float z) => MathF.Sqrt((x - X) * (x - X) + (z - Z) * (z - Z));

    public bool Covers(float x, float z) => Radius > 0f && DistanceTo(x, z) <= Radius;
}

public sealed class SceneLinkData
{
    public float UseRange { get; set; } = 6f;
    /// <summary>Object model that marks walk-in exits on land (0.70 4000190 "大门", the gate: blue anchor and light ring); 0 = unmarked.</summary>
    public int GateModel { get; set; } = 4000190;
    public List<SceneLink> Links { get; set; } = [];

    public IEnumerable<SceneLink> InScene(int scene) => Links.Where(link => link.Scene == scene);

    public SceneLink? Find(int scene, int id) => Links.FirstOrDefault(link => link.Scene == scene && link.Id == id);

    public SceneLink? WalkInto(int scene, float fromX, float fromZ, float toX, float toZ)
        => Links.FirstOrDefault(link => link.Scene == scene && link.Covers(toX, toZ) && !link.Covers(fromX, fromZ));

    /// <summary>Outside a map nobody can enter; null for every other one, and where a door still leads in (the 1.21 data).</summary>
    public (int Scene, float X, float Y, float Z)? OutsideClosed(int scene)
        => SceneLinks.Closed.TryGetValue(scene, out var outside) && Links.All(l => l.TargetScene != scene) ? outside : null;

    public SceneLink? SailFrom(int scene) => Links.FirstOrDefault(link => link.Sail && link.Scene == scene);

    public SceneLink? SailBackFrom(int scene) => Links.FirstOrDefault(link => link.Sail && link.TargetScene == scene);

    /// <summary>
    /// Where a captain stands who comes back from the sea to this berth: the arrival of the way ashore, beside the Docker. The
    /// berth itself is the Docker's own spot, and whoever logged out at sea or was sunk came back standing inside him.
    /// </summary>
    public (float X, float Y, float Z) AshoreAt(SceneLink berth)
        => Links.FirstOrDefault(link => !link.Sail && link.Scene == berth.TargetScene && link.TargetScene == berth.Scene) is { } way
            ? (way.TargetX, way.TargetY, way.TargetZ) : (berth.X, berth.Y, berth.Z);
}

public static class SceneLinks
{
    /// <summary>Maps nobody can enter, and where their doors stood until 2027-01-01: four have no model in any client (bare sea or
    /// nothing at all), 1001000 is the harbour of the login screen, 1058022 an empty copy of a coast (tools
    /// Generator.ExitPins070.cs). Who is saved there, or sent there, stands outside again.</summary>
    public static readonly IReadOnlyDictionary<int, (int Scene, float X, float Y, float Z)> Closed = new Dictionary<int, (int, float, float, float)>
    {
        [1016008] = (1016999, -37f, 29.82f, 578.4f),
        [1016013] = (1016999, -39f, 29.9f, 582.4f),
        [1018009] = (1018999, -60.9f, 24.84f, 63.7f),
        [1032020] = (1032021, 81.01f, -4.23f, 41.66f),
        [1001000] = (1001999, -10.7f, 44.6f, -129.4f),
        [1058022] = (1058999, -30.8f, -8.6f, -58.3f),
    };

    private static readonly object Gate = new();
    // one list for each set of rooms: a second server in the process with rooms of its own must not leave its doors in the first one's
    private static readonly Dictionary<RoomCatalog, SceneLinkData> Loaded = [];

    // 0.70 [estimated positions on the measured walk patches]. These map marks are
    // outside the playable surface. Move both ends of a bad landing, keeping the
    // arrival outside the return gate. Match the old coordinates to spare custom maps.
    private static void CorrectLandExits(SceneLinkData data)
    {
        foreach (var link in data.Links)
        {
            switch (link.Scene, link.TargetScene)
            {
                case (1043002, 1043999) when link.X > 250: // Mogadishu port
                    (link.X, link.Y, link.Z) = (0, 5.17f, -35);
                    break;
                case (1043999, 1043002) when link.TargetX > 250:
                    (link.TargetX, link.TargetY, link.TargetZ) = (10, 5.25f, -35);
                    break;
                case (1051999, 1051002) when link.Z < -450: // Semarang suburb
                    (link.X, link.Y, link.Z) = (-47.5f, 6.12f, -429);
                    break;
                case (1051002, 1051999) when link.TargetZ < -450:
                    (link.TargetX, link.TargetY, link.TargetZ) = (-41, 6.12f, -428);
                    break;
                case (1030009, 1030999) when link.X > 22: // Beirut
                    (link.X, link.Y, link.Z) = (17, 1.23f, -2);
                    break;
                case (1900125, 1024002) when link.Z < -215: // prologue
                    (link.X, link.Y, link.Z) = (54, -19.08f, -201);
                    break;
            }
        }
    }

    /// <summary>
    /// A hand-made door into a stand-in room (OpenVCO.Formats.Scenes.SceneStandIns: the Athens Tavern is the Genoa room, our
    /// addition) whose generated set has no such room (generated-121 of the beta 1.21 client, or a set made before the
    /// stand-ins) stays closed with a message: without the room's way out the player would be stuck inside.
    /// </summary>
    private static void CloseUnbuiltStandIns(SceneLinkData data)
    {
        foreach (SceneLink link in data.Links)
        {
            if (!OpenVCO.Formats.Scenes.SceneStandIns.IsStandIn(link.TargetScene) || link.Sail) continue;
            if (data.Links.Any(other => other.Scene == link.TargetScene && other.TargetScene > 0)) continue;
            link.Message = $"The {(string.IsNullOrWhiteSpace(link.Name) ? "door" : link.Name.ToLowerInvariant())} is closed.";
            link.TargetScene = 0;
        }
    }

    /// <summary>
    /// An instance portal arrives where the open entrance beside it arrives, at the start of the first floor. Generated sets
    /// made before ContentGen took the old entrance from the portal's own scene used the arrival of the 2nd floor's way back
    /// (same place number) and put the party at the stairs to the next floor (Crete Maze, Imperial Mausoleum; Soldier96
    /// 2026-12-18 INST-02).
    /// </summary>
    private static void AlignInstancePortals(SceneLinkData data)
    {
        foreach (SceneLink portal in data.Links.Where(link => link.Instance.Length > 0))
        {
            // the 0.70 instance gate (ini/objects/7000001.ini: the gate with the effect\fuben swirl, fuben = 副本 "instance")
            // instead of the ordinary exit gate 4000190 (Soldier96 2026-12-18 INST-04) [client]
            if (portal.Model == data.GateModel) portal.Model = InstancePortalModel;
            SceneLink? open = data.Links.FirstOrDefault(link => link.Instance.Length == 0 && link.Scene == portal.Scene
                && link.TargetScene == portal.TargetScene);
            if (open != null) (portal.TargetX, portal.TargetY, portal.TargetZ) = (open.TargetX, open.TargetY, open.TargetZ);
        }
    }

    /// <summary>0.70 ini/objects/7000001.ini: the instance gate.</summary>
    public const int InstancePortalModel = 7000001;

    public static SceneLinkData Load(EmulatorSettings settings)
    {
        lock (Gate)
        {
            RoomCatalog rooms = RoomCatalog.Load(settings);
            if (Loaded.TryGetValue(rooms, out SceneLinkData? data)) return data;
            string path = settings.Resolve("data\\game\\scenelinks.json");
            try
            {
                data = File.Exists(path)
                    ? JsonSerializer.Deserialize<SceneLinkData>(File.ReadAllText(path), EmulatorSettings.Json) ?? new SceneLinkData()
                    : new SceneLinkData();
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                Log.Error("SceneLinks", $"Could not read {path}: {exception.Message}");
                data = new SceneLinkData();
            }
            data.Links = data.Links.Where(link => link.Id > 0 && link.Scene > 0).DistinctBy(link => link.Id).ToList();
            int hand = data.Links.Count;
            int generated = GeneratedContent.MergeLinks(settings, data);
            CloseUnbuiltStandIns(data);
            CorrectLandExits(data);
            AlignInstancePortals(data);
            rooms.AddLinks(data);
            Log.Info("SceneLinks", $"{data.Links.Count} scene link(s) loaded ({hand} hand-made, {generated} generated)");
            return Loaded[rooms] = data;
        }
    }
}
