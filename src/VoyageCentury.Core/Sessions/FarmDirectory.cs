using System.Runtime.CompilerServices;
using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>A sown seed in an agricultural district: its owner, where it stands and when it was sown.</summary>
public sealed class PlantedCrop
{
    public int Id { get; init; }
    public CropKind Kind { get; init; } = null!;
    /// <summary>The agricultural district it was sown in.</summary>
    public ResourceNode Field { get; init; } = null!;
    public int Scene { get; init; }
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
    public string Owner { get; init; } = "";
    /// <summary>A player's crop, kept in crops.json over a restart (a playerbot's is not).</summary>
    public bool Saved { get; init; }
    /// <summary>GameClock.TickCount64 at sowing.</summary>
    public long SownAt { get; set; }
    /// <summary>Milliseconds of running server the ripe crop has waited for an owner who is away (since he was last here).</summary>
    public long Waited { get; set; }
    /// <summary>Growth stage last shown: 0 just sown, 1 growing, 2 ripe (the model stays the same).</summary>
    public int Shown { get; set; } = -1;
}

/// <summary>
/// The crops growing in the agricultural districts of the world (Planting, Bots.Knowledge.Crops070): every player in the
/// scene sees them; each second they move on a growth stage, the owner's protection runs out, and a ripe crop nobody
/// harvests withers. The players' crops outlive the server and wait, once ripe, for an owner who is away (FarmDirectory.Save.cs).
/// Video reference (docs/systems-070.md, Planting): a crop shows the ripe plant's model from the moment it is sown, named
/// "[Owner]'s foliage" while it grows and when ripe; only a click tells ("needs another 1minutes to become ripe"). The owner
/// gets no "ripe" notice. The object's RatioHP carries the growth (0, 33, 100 = ripe) for OpenVCO's Harvest script [server;
/// the client draws no HP bar on pick-up objects].
/// </summary>
public sealed partial class FarmDirectory
{
    /// <summary>Object ids of crops: 930000-939999 (gathering objects 900000+, ocean 940000+, sea instances 950000+).</summary>
    public const int FirstCropId = Crops070.FirstCropId, CropIdCount = Crops070.CropIdCount;

    /// <summary>"You can harvest your crops in real time twenty minutes later" (17173 guide 14, IGG guide) [high].</summary>
    public static int GrowSeconds { get; set; } = 20 * 60;
    /// <summary>Time a ripe crop is the planter's alone ("some time as a protection") [estimate: 5 minutes].</summary>
    public static int ProtectSeconds { get; set; } = 5 * 60;
    /// <summary>A ripe crop nobody harvests withers this long after its protection ends [estimate: 30 minutes; keeps the
    /// fields clear].</summary>
    public static int WitherSeconds { get; set; } = 30 * 60;
    /// <summary>Most plants one character tends at once [estimate: the video reference shows one planter's field of some
    /// 6 rows of about 20 plants, all "[Nederland]'s foliage"; the 0.70 limit is not known].</summary>
    public static int MostPerPlayer { get; set; } = Crops070.MostPlants;
    /// <summary>Least distance between two plants [server].</summary>
    public const float Spacing = Crops070.ClearRadius;

    private static readonly ConditionalWeakTable<ServerContext, FarmDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly object _gate = new();
    private readonly Dictionary<int, PlantedCrop> _crops = [];
    private int _next;

    private FarmDirectory(ServerContext context)
    {
        _context = context;
        _path = Path.Combine(Path.GetDirectoryName(context.Settings.Resolve(context.Settings.GuildsFile)) ?? ".", "crops.json");
        _file = context.Accounts.Join(_path, Text);
        _lastTick = Now;
        Load();
    }

    public static FarmDirectory Of(ServerContext context) => Directories.GetValue(context, key => new FarmDirectory(key));

    public static bool IsCropId(int id) => id >= FirstCropId && id < FirstCropId + CropIdCount;

    public PlantedCrop? Find(int id)
    {
        lock (_gate) return _crops.GetValueOrDefault(id);
    }

    public List<PlantedCrop> InScene(int scene)
    {
        lock (_gate) return _crops.Values.Where(crop => crop.Scene == scene).ToList();
    }

    public List<PlantedCrop> OwnedBy(string owner)
    {
        lock (_gate) return _crops.Values.Where(crop => crop.Owner == owner).ToList();
    }

    public static long Now => GameClock.TickCount64;

    /// <summary>Growth stage now: 0 sprout (first third), 1 young plant, 2 ripe [stages: estimate].</summary>
    public static int Stage(PlantedCrop crop, long now)
    {
        long grown = now - crop.SownAt, ripe = GrowSeconds * 1000L;
        return grown >= ripe ? 2 : grown * 3 >= ripe ? 1 : 0;
    }

    public static bool Ripe(PlantedCrop crop, long now) => Stage(crop, now) == 2;

    /// <summary>Seconds left until the crop ripens (0 when ripe).</summary>
    public static int SecondsToRipe(PlantedCrop crop, long now) => (int)Math.Max(0, (crop.SownAt + GrowSeconds * 1000L - now + 999) / 1000);

    /// <summary>Seconds of the owner's protection left (0 when anyone may harvest it).</summary>
    public static int ProtectionLeft(PlantedCrop crop, long now) => (int)Math.Max(0, (crop.SownAt + (GrowSeconds + ProtectSeconds) * 1000L - now + 999) / 1000);

    /// <summary>The model at a growth stage: the ripe plant's at every stage (video reference: unripe plants look the same
    /// as ripe ones) [high for Sisal].</summary>
    public static int ModelOf(PlantedCrop crop, int stage) => crop.Kind.Model;

    public PlantedCrop? Sow(CropKind kind, ResourceNode field, int scene, float x, float y, float z, string owner, bool saved = true)
    {
        PlantedCrop crop;
        lock (_gate)
        {
            int id = 0;
            for (int i = 0; i < CropIdCount && id == 0; i++)
            {
                int candidate = FirstCropId + (_next++ % CropIdCount);
                if (!_crops.ContainsKey(candidate)) id = candidate;
            }
            if (id == 0) return null;
            crop = new PlantedCrop { Id = id, Kind = kind, Field = field, Scene = scene, X = x, Y = y, Z = z, Owner = owner, Saved = saved, SownAt = Now };
            _crops[id] = crop;
            if (saved) _file.Touch();
        }
        Show(crop);
        return crop;
    }

    /// <summary>GM "/growcrops": moves this owner's plants on by so many seconds (the next tick shows the new stage).</summary>
    public int Advance(string owner, int seconds)
    {
        lock (_gate)
        {
            List<PlantedCrop> mine = _crops.Values.Where(crop => crop.Owner == owner).ToList();
            foreach (PlantedCrop crop in mine) crop.SownAt -= seconds * 1000L;
            if (mine.Any(crop => crop.Saved)) _file.Touch();
            return mine.Count;
        }
    }

    public bool Remove(PlantedCrop crop)
    {
        lock (_gate)
        {
            if (!_crops.Remove(crop.Id)) return false;
            if (crop.Saved) _file.Touch();
        }
        byte[] gone = ScenePackets.RemoveObject(crop.Id);
        foreach (ClientSession session in _context.World.InScene(crop.Scene)) session.Send(gone, "(crop gone)");
        return true;
    }

    /// <summary>The crop object at its current stage, to everyone in its scene: created on sowing; later stages keep the
    /// model, so only the properties (RatioHP, the growth) are sent again (a model change would re-create the object).</summary>
    private void Show(PlantedCrop crop)
    {
        int stage = Stage(crop, Now);
        int shown = crop.Shown;
        crop.Shown = stage;
        bool remodel = shown >= 0 && ModelOf(crop, shown) != ModelOf(crop, stage);
        foreach (ClientSession session in _context.World.InScene(crop.Scene))
        {
            if (shown >= 0 && !remodel)
            {
                session.Send(ScenePackets.ObjectProperties(crop.Id, Properties(crop, stage)), $"(crop {crop.Kind.Crop} stage {stage})");
                continue;
            }
            if (remodel) session.Send(ScenePackets.RemoveObject(crop.Id), "(crop grows)");
            ShowTo(crop, session);
        }
    }

    /// <summary>Name of the crop object at every stage: "[Owner]'s foliage" (video reference: "[Nederland]'s foliage", white
    /// on the hover box) [high; the brackets may belong to that player's name: medium].</summary>
    public string Label(PlantedCrop crop, int stage) => Crops070.CropLabel(crop.Owner);

    private PropertyBag Properties(PlantedCrop crop, int stage) => new()
    {
        ["Name"] = Label(crop, stage),
        ["Model"] = ModelOf(crop, stage),
        ["Photo"] = _context.Data.PhotoOf(crop.Kind.Crop), // the target frame's picture: 0.70 has none of a plant
        // MouseShape.ini [12] "can be picked up": the grab cursor with any ActionSet (the video's yellow hand, ripe or not)
        ["SelectState"] = ClientSession.PickUpSelectState,
        ["ActionSet"] = 0,
        ["CollideRadius"] = 0.5f,
        // OpenVCO: the growth for the Harvest script (Crops070.GrowthRipe); the original shows none
        ["RatioHP"] = stage >= 2 ? Crops070.GrowthRipe : stage * 33,
    };

    public void ShowTo(PlantedCrop crop, ClientSession session)
    {
        int stage = Math.Max(0, crop.Shown);
        int model = ModelOf(crop, stage);
        string note = $"(crop {crop.Kind.Crop} stage {stage})";
        session.Send(ScenePackets.CreateObject(crop.Id, ObjectKind.Npc, model), note);
        session.Send(ScenePackets.ObjectProperties(crop.Id, Properties(crop, stage)), note);
        session.Send(ScenePackets.PlaceObject(crop.Id, crop.X, crop.Y, crop.Z), note);
        session.Send(ScenePackets.ShowObject(crop.Id), note);
    }

    /// <summary>The crop is a player's and he is not in the game: once ripe it waits for him, and nobody else may harvest it.</summary>
    public bool WaitsForOwner(PlantedCrop crop) => crop.Saved && _context.World.FindPlayer(crop.Owner) is not { InWorld: true };

    /// <summary>Holds the clock of the ripe crops whose owners are away: the time since the last tick does not count, except
    /// what a crop still needed to ripen. True when the clock of a player's ripe crop runs.</summary>
    private bool WaitForOwners(List<PlantedCrop> all, long now)
    {
        long passed = Math.Max(0, now - _lastTick);
        _lastTick = now;
        bool runs = false;
        foreach (IGrouping<string, PlantedCrop> owned in all.Where(crop => crop.Saved && Ripe(crop, now)).GroupBy(crop => crop.Owner))
        {
            if (!WaitsForOwner(owned.First()))
            {
                runs = true;
                foreach (PlantedCrop crop in owned) crop.Waited = 0;
                continue;
            }
            foreach (PlantedCrop crop in owned)
            {
                long held = Math.Min(passed, now - crop.SownAt - GrowSeconds * 1000L);
                crop.SownAt += held;
                crop.Waited += held;
            }
        }
        return runs;
    }

    /// <summary>Once a second (World.Tick): growth stages, withering.</summary>
    public void Tick()
    {
        long now = Now;
        List<PlantedCrop> all;
        lock (_gate) all = _crops.Values.ToList();
        if (WaitForOwners(all, now) && now - _savedAt >= ClockSaveSeconds * 1000L) _file.Touch();
        if (now - _savedAt >= WaitSaveSeconds * 1000L && all.Any(crop => crop.Waited > 0)) _file.Touch();
        double longest = _context.Settings.World.AbandonedCropDays * 86_400_000.0;
        foreach (PlantedCrop crop in all)
        {
            int stage = Stage(crop, now);
            // no "ripe" notice: the video's planter checks plants by clicking them
            if (stage != crop.Shown) Show(crop);
            if ((now - crop.SownAt >= (GrowSeconds + ProtectSeconds + WitherSeconds) * 1000L || longest > 0 && crop.Waited >= longest) && Remove(crop))
            {
                Log.Info("Farm", $"{crop.Owner}'s {crop.Kind.Crop} withered in {crop.Scene}");
                bool here = _context.World.FindPlayer(crop.Owner) != null;
                lock (_gate)
                {
                    // told below, or when he comes back
                    if (here || crop.Saved) NoteWithered(crop.Owner, crop.Kind.Crop);
                    if (here) _witheredSince.TryAdd(crop.Owner, now);
                }
            }
        }
        if (_witheredSince.Count > 0) TellWitheredHere(all, now);
        if (_file.Due && now - _savedAt >= SaveSeconds * 1000L) _file.Save();
    }
}
