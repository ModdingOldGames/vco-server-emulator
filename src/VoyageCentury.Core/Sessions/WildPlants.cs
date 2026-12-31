using System.Runtime.CompilerServices;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The wild plants of the agricultural districts (the Planting gathering objects of ClientSession.Gathering): 17173 guide 14
/// [high]: "野生植物会在城市郊外随机产生，时间和具体地点不固定，需要时常的收集" (wild plants appear at random in the city suburbs,
/// at no fixed time or place, so they must be gathered regularly) and "左键点击后，可以摘得种子和农作物" (a left click picks its
/// seeds and crops). So a plant that has been picked is gone; after a while it grows again somewhere else in the district.
/// BBO live: all 29 picks gave both, 1-4 crops and 1-2 seeds, at any Planting level, with no work EXP (docs/bbo-ingest-1229.md);
/// ours gives one of each. How long it stays away is not given [estimate: 3-6 minutes].
/// Per server, in memory (the plants stand again after a restart) [server].
/// </summary>
public sealed class WildPlants
{
    /// <summary>A picked plant grows again after RespawnMinSeconds-RespawnMaxSeconds [estimate].</summary>
    public static int RespawnMinSeconds { get; set; } = 180;
    public static int RespawnMaxSeconds { get; set; } = 360;
    /// <summary>What a pick gives, always both [bbo-live: 29 of 29; the numbers there were 1-4 and 1-2, a small sample].</summary>
    public const int CropsPerPick = 1;
    public const int SeedsPerPick = 1;

    private static readonly ConditionalWeakTable<ServerContext, WildPlants> Directories = new();
    private readonly ServerContext _context;
    private readonly object _gate = new();
    private readonly Dictionary<int, long> _goneUntil = [];
    private readonly Dictionary<int, GatherSpot> _moved = [];

    private WildPlants(ServerContext context) => _context = context;

    public static WildPlants Of(ServerContext context) => Directories.GetValue(context, key => new WildPlants(key));

    /// <summary>A gathering object that is a wild plant of an agricultural district (not ore, a tree or a sown crop).</summary>
    public static bool IsWildPlant(GatherSpot spot) => spot.Node.Skill == ClientSession.PlantingSkill && !FarmDirectory.IsCropId(spot.Id);

    /// <summary>The plant has been picked and has not grown again yet.</summary>
    public bool Gone(int id)
    {
        lock (_gate) return _goneUntil.TryGetValue(id, out long until) && GameClock.TickCount64 < until;
    }

    /// <summary>The plant where it stands now (it grows again at another place of its district).</summary>
    public GatherSpot Current(GatherSpot spot)
    {
        lock (_gate) return _moved.TryGetValue(spot.Id, out GatherSpot? moved) ? moved : spot;
    }

    /// <summary>The plant was picked: it goes from every player's view and grows again later, elsewhere in the district.</summary>
    public void Picked(GatherSpot spot)
    {
        int seconds = Random.Shared.Next(RespawnMinSeconds, Math.Max(RespawnMinSeconds, RespawnMaxSeconds) + 1);
        lock (_gate) _goneUntil[spot.Id] = GameClock.TickCount64 + seconds * 1000L;
        byte[] gone = ScenePackets.RemoveObject(spot.Id);
        foreach (ClientSession session in _context.World.InScene(spot.Node.Scene)) session.Send(gone, "(wild plant picked)");
        _ = Task.Run(async () =>
        {
            await GameClock.Delay(seconds * 1000);
            lock (_context.World.Sync) Regrow(spot);
        });
    }

    /// <summary>Every picked plant grows again now (tests and the admin).</summary>
    public void RegrowAll()
    {
        List<int> gone;
        lock (_gate) gone = _goneUntil.Keys.ToList();
        IReadOnlyList<GatherSpot> spots = _context.World.Sessions.FirstOrDefault()?.GatherSpots
            ?? ClientSession.BuildGatherSpots(GameplayData.For(_context.Settings), _context.Data.Scenes);
        foreach (GatherSpot spot in spots.Where(spot => gone.Contains(spot.Id))) Regrow(spot);
    }

    private void Regrow(GatherSpot original)
    {
        // once: the delayed regrowth after RegrowAll finds the plant standing
        lock (_gate)
            if (!_goneUntil.ContainsKey(original.Id)) return;
        ResourceNode node = original.Node;
        float x, y, z;
        // a plant of the BBO spots grows again at another seen spot of its kind in the scene (they stand where BBO's do)
        // (a district's plants within its fields, the country ones out of them: ClientSession.WildPlantSpots)
        GameplayData gameplay = GameplayData.For(_context.Settings);
        ResourceNode? district = gameplay.Nodes.FirstOrDefault(n => n.Scene == node.Scene && n.Skill == ClientSession.PlantingSkill);
        bool country = node.Id.EndsWith("-wild", StringComparison.Ordinal);
        var seen = gameplay.WildPlants
            .Where(w => w.Scene == node.Scene && OpenVCO.Bots.Knowledge.Crops070.ByCrop(w.Crop)?.Model == original.Model
                        && (district != null && ClientSession.InDistrict(district, w.X, w.Z)) != country).ToList();
        if (seen.Count > 0)
        {
            WildPlantSpot at = seen[Random.Shared.Next(seen.Count)];
            (x, y, z) = (at.X, at.Y, at.Z);
        }
        else
        {
            float radius = Math.Max(2f, node.Reach * 0.8f);
            double angle = Random.Shared.NextDouble() * Math.PI * 2, distance = Math.Sqrt(Random.Shared.NextDouble()) * radius;
            (x, y, z) = ClientSession.OnDistrictFloor(_context.Data.Scenes, node,
                node.X + (float)(distance * Math.Cos(angle)), node.Z + (float)(distance * Math.Sin(angle)));
        }
        GatherSpot grown = original with { X = x, Y = y, Z = z };
        lock (_gate)
        {
            _goneUntil.Remove(original.Id);
            _moved[original.Id] = grown;
        }
        foreach (ClientSession session in _context.World.InScene(node.Scene)) session.SendGatherSpot(grown);
    }
}
