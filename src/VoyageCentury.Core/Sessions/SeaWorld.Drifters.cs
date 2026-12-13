using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Drifters (0.70 namelist IDName00000324 "Drifters", IDName00000325 "Wreckage Drifters"): floating wreckage in the offshore
/// scenes, the treasure guide's best source of map pieces ("Drifters, especially Wreckage Drifters have TONS (Recommended)",
/// treasure guide 2008-02-17 line 13; RU forum 2007-04-04 and FR wikibook 2009-02-11 say the same; BBO 1.9 EBookInfo
/// "Gained from Sea Drifters"). They hold their spot, never fire or answer fire, and break up under a broadside or a boarding
/// party: the captain who breaks one gets its pieces (ClientSession.Treasure SalvageDrifter). treasures.json Rules.Drifters
/// gives the kinds; how many float where, their hull, yield and return time are [estimate] (no source gives them), and
/// neither 0.70 nor BBO 1.9 has a drifter model, so they borrow a ship hull (Model) [estimate].
/// </summary>
public sealed partial class SeaWorld
{
    public const string DrifterKind = "Drifter";
    private const int FirstDrifterId = 946_000;
    private const int LastDrifterId = 949_999;
    private readonly HashSet<int> _driftersBuilt = [];
    private int _nextDrifterId = FirstDrifterId;

    public static bool IsDrifter(SeaNpcDefinition definition) => definition.Kind == DrifterKind;

    /// <summary>Puts the drifters of an offshore scene (xxxx003, not a sea instance, not the world map) on its water the first
    /// time it is sailed: at stable places drawn from the scene's sea mask.</summary>
    public void EnsureDrifters(int scene)
    {
        if (IsOceanScene(scene) || scene % 1000 != 3 || !_driftersBuilt.Add(scene)) return;
        if (!_context.Data.Scenes.IsSea(scene) || Combat.Instances.Any(instance => instance.Scene == scene)) return;
        List<TreasureDrifter> kinds = TreasureBook.For(_context.Settings).Rules.Drifters;
        if (kinds.Count == 0) return;
        NavGrid? grid = GridOf(scene);
        var dice = new Random(scene);
        int count = 0;
        foreach (TreasureDrifter kind in kinds)
        {
            for (int i = 0; i < kind.PerScene && _nextDrifterId <= LastDrifterId; i++)
            {
                if (DrifterPlace(grid, dice) is not { } place) break;
                var definition = new SeaNpcDefinition
                {
                    Id = _nextDrifterId++,
                    Scene = scene,
                    Model = kind.Model,
                    Name = _context.Data.NameOf(kind.Name) is { Length: > 0 } name && name != kind.Name ? name : kind.Name,
                    Level = 1,
                    Hull = Math.Max(1, kind.Hull),
                    Sail = 1,
                    Sailors = 1,
                    Cannons = 0,
                    Gold = 0,
                    Kind = DrifterKind,
                    Loot = kind.Name,
                    Ai = "",
                    X = place.X,
                    Z = place.Z,
                    Heading = dice.Next(3600),
                    RespawnSeconds = Math.Max(60, kind.RespawnSeconds),
                    RespawnMaxSeconds = Math.Max(kind.RespawnSeconds, kind.RespawnMaxSeconds),
                    ExperiencePercent = 0,
                };
                _ships[definition.Id] = new SeaNpcState(definition);
                count++;
            }
        }
        if (count > 0) Log.Info("Sea", $"scene {scene}: {count} drifter(s) afloat");
    }

    /// <summary>A free water cell well inside the sea mask (all four neighbours a few cells away open too).</summary>
    private static (float X, float Z)? DrifterPlace(NavGrid? grid, Random dice)
    {
        if (grid == null || grid.Width < 8 || grid.Height < 8) return null;
        const int Margin = 6;
        for (int attempt = 0; attempt < 400; attempt++)
        {
            int cx = dice.Next(Margin, grid.Width - Margin), cz = dice.Next(Margin, grid.Height - Margin);
            if (!grid.IsOpen(cx, cz) || !grid.IsOpen(cx + Margin, cz) || !grid.IsOpen(cx - Margin, cz) || !grid.IsOpen(cx, cz + Margin) || !grid.IsOpen(cx, cz - Margin)) continue;
            (float x, float z) = grid.Center(cx, cz);
            if (grid.IsWaterLevel && !ClientSession.InMainWater(grid, x, z)) continue; // not in a lagoon cut off from the sea
            return (x, z);
        }
        return null;
    }

    /// <summary>The kind a drifter was made from (its Loot holds the kind's name key).</summary>
    public TreasureDrifter? DrifterKindOf(SeaNpcDefinition definition)
        => IsDrifter(definition) ? TreasureBook.For(_context.Settings).Rules.Drifters.FirstOrDefault(kind => kind.Name == definition.Loot) : null;
}
