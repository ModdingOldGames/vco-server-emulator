using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

public sealed class BountyBoardSpot
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>Tenths of a degree, 0 = +Z, clockwise.</summary>
    public int Facing { get; set; }
    /// <summary>Hangs flat on a house wall: X/Z lie on the wall, Y is the lower edge of the board (else it stands on its own feet at Y).</summary>
    public bool Wall { get; set; }
    /// <summary>What it hangs or stands by, for the docs. The two boards of a city need not be neighbours.</summary>
    public string Near { get; set; } = "";
}

/// <summary>Something of the furniture beside a board (<see cref="OpenVCO.Formats.Navigation.SeatProps"/>); TownSeatPlacementTests puts it into seats.json.</summary>
public sealed class BoardCompanion
{
    public string Prop { get; set; } = "";
    public float X { get; set; }
    public float Z { get; set; }
    public int Facing { get; set; }
}

public sealed class BountyBoardCity
{
    public int Scene { get; set; }
    public string City { get; set; } = "";
    public BountyBoardSpot Combat { get; set; } = new();
    public BountyBoardSpot Crafting { get; set; } = new();
    public List<BoardCompanion> Beside { get; set; } = [];
}

/// <summary>
/// The bounty boards of the cities (OpenVCO feature, not 0.70; docs/design/bounty-boards.md): two objects a city, each hung or
/// stood by hand where the townsfolk would put a notice (data/game/bounty-boards.json). They are NPC definitions,
/// so the click, the walk up to them and Find NPC work as for any NPC; NpcDefinition.Board tells them apart and no dialogue
/// ever opens on them.
/// </summary>
public static class BountyBoards
{
    public const string File = "bounty-boards.json";
    public const string Combat = "combat", Crafting = "crafting";
    public const string CombatName = "Bounty Board", CraftingName = "Craft Order Board";
    /// <summary>Board ids: 45000 + 2 x the city's place number (+1 the crafting board), between the generated NPCs and the scene links.</summary>
    public const int FirstId = 45_000;
    /// <summary>Our own notice boards (client docs/item-models.md), a pair for each building style. An original client is sent the
    /// 0.70 wooden training target 4000254 and the cloth rack 4001110 (item-models.json).</summary>
    public const int European = 4990001, Ottoman = 4990003, EastAsian = 4990005;

    public static int IdOf(int scene, string board) => FirstId + scene / 1000 % 1000 * 2 + (board == Crafting ? 1 : 0);

    /// <summary>A free-standing board's flat partner for a house wall: 4990011-4990016.</summary>
    public const int WallOffset = 10;

    /// <summary>The model of a city's board, in the style of its houses.</summary>
    public static int ModelOf(int scene, string board, bool wall = false) => (wall ? WallOffset : 0) + (scene / 1000) switch
    {
        1026 or 1030 or 1032 or 1033 or 1034 => Ottoman, // Istanbul, Beirut, Alexandria, Tripoli, Algiers
        >= 1053 and <= 1060 => EastAsian,                // Seoul, Beijing, Jejudo, Ulleung (and Quanzhou, Nagasaki, Edo, Zhigu)
        _ => European,
    } + (board == Crafting ? 1 : 0);

    public static List<BountyBoardCity> Load(EmulatorSettings settings)
    {
        string path = settings.Resolve(Path.Combine("data", "game", File));
        return System.IO.File.Exists(path)
            ? JsonSerializer.Deserialize<List<BountyBoardCity>>(System.IO.File.ReadAllText(path), EmulatorSettings.Json) ?? []
            : [];
    }

    public static int Install(EmulatorSettings settings, Dictionary<int, NpcDefinition> npcs, Func<int, bool> exists)
    {
        int count = 0;
        foreach (BountyBoardCity city in Load(settings).Where(c => exists(c.Scene)))
        {
            Add(npcs, city.Scene, Combat, city.Combat);
            Add(npcs, city.Scene, Crafting, city.Crafting);
            count += 2;
        }
        if (count > 0) Log.Info("Content", $"{count} bounty boards ({File})");
        return count;
    }

    private static void Add(Dictionary<int, NpcDefinition> npcs, int scene, string board, BountyBoardSpot at)
    {
        int id = IdOf(scene, board);
        npcs[id] = new NpcDefinition
        {
            Id = id, Scene = scene, Board = board, Name = board == Combat ? CombatName : CraftingName,
            Model = ModelOf(scene, board, at.Wall), X = at.X, Y = at.Y, Z = at.Z, Facing = at.Facing,
        };
    }
}
