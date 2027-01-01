using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The ship's three auxiliary cells (view 10 cells 7, 8 and 9). 0.70 Suspend.ini gives all three the same hover text
/// (Other_000010516-18): fishing net, torpedo or grappling, one article of each type; only the fourth (Other_000010519, our
/// cell 6) is for grappling alone [client]. A thrower is a grappling article as the hook is, so it shares cell 6 with it
/// (owner 2027-01-01). A fishing net, sea mines and the Sea Mermaid go into any of the three. What is fitted
/// stays in its own save field (ShipMermaid, ShipNet, ShipMine); CharacterRecord.AuxiliaryCells only says which cell each
/// kind is shown in. The three cells are always shared out among the three kinds, so no kind can take another's place: dropped on a cell with
/// something else in it, the two change places. In the code a kind is named by its first cell: MermaidSlot, NetSlot, MineSlot.
/// </summary>
public sealed partial class ClientSession
{
    private static readonly int[] AuxiliaryKinds = [MermaidSlot, NetSlot, MineSlot];

    /// <summary>The kind of an auxiliary article (MermaidSlot, NetSlot or MineSlot); 0 for anything else.</summary>
    public static int AuxiliaryKindOf(string article)
        => SeaWeapons.Mine(article) != null ? MineSlot : FishingNet(article) ? NetSlot : IsSeaMermaid(article) ? MermaidSlot : 0;

    /// <summary>The cell a kind is shown in; cells 1-6 are their own.</summary>
    public int CellOf(int kind)
    {
        int at = Array.IndexOf(AuxiliaryKinds, kind);
        return at < 0 ? kind : SharedOut()[at];
    }

    /// <summary>The kind a cell belongs to now; cells 1-6 are their own.</summary>
    private int AuxiliaryKindIn(int cell)
    {
        int at = Array.IndexOf(SharedOut(), cell);
        return at < 0 ? cell : AuxiliaryKinds[at];
    }

    /// <summary>The cells of mermaid, net and mines. A save without them, or with nonsense in them, has each in its first cell.</summary>
    private int[] SharedOut()
        => Character.AuxiliaryCells is { Length: 3 } cells && AuxiliaryKinds.All(cells.Contains) ? cells : AuxiliaryKinds;

    /// <summary>FitShipCell: an article dropped on a ship cell. From a bag or ship page it is fitted, and an auxiliary one goes
    /// into the cell it was dropped on; from another auxiliary cell it only moves. <paramref name="name"/> guards against a
    /// request that comes too late.</summary>
    public void FitShipCell(int view, int index, int cell, string name)
    {
        int kind = AuxiliaryKindOf(name);
        if (view == SeaPackets.ShipEquipmentView)
        {
            if (kind == 0 || CellOf(kind) != index || FittedAuxiliary(kind) != name) return;
        }
        else
        {
            if (OwnSlots(view) is not { } slots || !slots.TryGetValue(index, out var item) || item.Name != name) return;
            if (kind == 0 || !AuxiliaryKinds.Contains(cell))
            {
                FitShipArm(view, index);
                return;
            }
            if (!AtSea || kind == MermaidSlot) FitShipArm(view, index);
        }
        if (!AuxiliaryKinds.Contains(cell)) return;
        if (AtSea && kind != MermaidSlot)
        {
            SystemMessage("Ship equipment can only be fitted in port.");
            return;
        }
        // refused (skill, ship level, no room): the reason has been given, nothing moves
        if (FittedAuxiliary(kind) == name) MoveAuxiliary(kind, cell);
    }

    private string FittedAuxiliary(int kind)
        => kind == MineSlot ? Character.ShipMine?.Name ?? "" : kind == NetSlot ? Character.ShipNet?.Name ?? "" : Character.ShipMermaid?.Name ?? "";

    private void MoveAuxiliary(int kind, int cell)
    {
        int from = CellOf(kind), other = AuxiliaryKindIn(cell);
        if (from == cell) return;
        foreach (int moved in new[] { kind, other })
            if (FittedAuxiliary(moved).Length > 0) Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, CellOf(moved)), "(auxiliary moved)");
        int[] cells = [.. SharedOut()];
        cells[Array.IndexOf(AuxiliaryKinds, kind)] = cell;
        cells[Array.IndexOf(AuxiliaryKinds, other)] = from;
        Character.AuxiliaryCells = cells;
        foreach (int moved in new[] { kind, other })
        {
            if (moved == MineSlot) ShowShipMine();
            else if (moved == NetSlot) ShowShipNet();
            else ShowShipMermaid();
        }
        Save();
        Log.Info(Tag, $"{Name} moves {FittedAuxiliary(kind)} from ship cell {from} to {cell}");
    }
}
