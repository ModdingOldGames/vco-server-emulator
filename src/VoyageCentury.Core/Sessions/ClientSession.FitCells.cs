using System.Collections.Concurrent;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Which cells an article fits, for the green light on them while it is dragged (BBO shows one [owner's decision 2026-12-26]).
/// Property FitCells: "E" for the character's cells or "S" for the ship's, then the cells in the order they are tried, then
/// ":" and the kind for articles of which only one is worn ("E9,4:SKILL_SEWING", "S7,8,9:MINE"). The rules are MoveGear's and FitShipArm's.
/// </summary>
public sealed partial class ClientSession
{
    private static readonly ConcurrentDictionary<string, string> FitCellsByName = new(StringComparer.Ordinal);

    public static string FitCells(string name) => FitCellsByName.GetOrAdd(name, static article =>
    {
        if (AuxiliaryKindOf(article) is > 0 and int aboard)
            return $"S{MermaidSlot},{NetSlot},{MineSlot}:" + (aboard == MineSlot ? "MINE" : aboard == NetSlot ? "NET" : "MERMAID");
        if (SeaWeapons.Thrower(article) != null) return $"S{HookSlot}:THROWER"; // the grappling hook's own cell, one of the two
        switch (ItemCatalog.Text(article, "GoodsType"))
        {
            case FigureheadGoodsType: return "S" + FigureheadSlot;
            case ArmourGoodsType: return "S" + ArmourSlot;
            case RamGoodsType or HookGoodsType: return "S" + ArmSlotOf(article);
            case "Cannon": return $"S{SeaPackets.LeftCannonSlot},{SeaPackets.RightCannonSlot}";
        }
        if (AccessorySlots(article) is { } cells)
            return "E" + string.Join(',', cells) + (AuxiliaryKind(article) is { Length: > 0 } kind ? ":" + kind : "");
        return GearClass(article) is > 0 and int gear ? "E" + gear : "";
    });
}
