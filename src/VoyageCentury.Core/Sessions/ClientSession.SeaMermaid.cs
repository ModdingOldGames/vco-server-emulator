using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The Sea Mermaid (DJ006717, DJ007074; ITEM-13): 0.70's tooltip promises safety from storms and pirates at sea, for each
/// group member who has one (window/suspend/data/suspend_goods.ini). She is an
/// article of the ship window's auxiliary cells, one of her kind, beside the fishing net and the mines: fitted by a right-click, or dragged onto
/// any ship cell, in port and at sea, and taken down by a right-click on her cell. She guards the captain, so she goes with
/// him to another ship, and she is not used up. Until 0.4.0 she stayed in the bag and nothing in the ship window took or showed her.
/// The original's 24 hours are left out: nothing in Reborn expires. In exchange a storm she keeps off gives nothing for its danger: no extra
/// Voyage and Maneuverability EXP, no training without provisions, no "Come through storms" (owner 2026-12-29). She counts for the whole
/// storm if she was up at any time in it, so the extra is only paid when the ship is out.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The Sea Mermaid's kind among the auxiliary articles, named by its first cell.</summary>
    public const int MermaidSlot = 7;
    /// <summary>ShipArmType of an auxiliary article that is neither net nor mine: any number above 0 marks ship gear [server].</summary>
    private const int MermaidArmType = 8;

    private static readonly HashSet<string> SeaMermaids = ["DJ006717", "DJ007074"];

    internal static bool IsSeaMermaid(string item) => SeaMermaids.Contains(item);

    /// <summary>She is up: no storm batters the ship and no pirate stops her on the high seas.</summary>
    public bool MermaidGuards => Character.ShipMermaid != null;

    /// <summary>A right-click on a Sea Mermaid of the bag or of a ship page; false for any other article.</summary>
    public bool TryFitMermaid(int view, int index)
    {
        if (view == SeaPackets.ShipEquipmentView || OwnSlots(view) is not { } slots || !slots.TryGetValue(index, out ItemStack? item) || !IsSeaMermaid(item.Name)) return false;
        if (Character.ShipMermaid != null)
        {
            SystemMessage("A Sea Mermaid is up at the bow already. One is enough.", SystemMessageKind.Prompt);
            return true;
        }
        ItemStack up = Part(item, 1);
        TakeFrom(view, index, 1, "(mermaid fitted to the ship)");
        Character.ShipMermaid = up;
        ShowShipMermaid();
        RefreshLoad();
        SystemMessage("The Sea Mermaid is up at the bow: storms and pirates leave your ship alone on the high seas, but a storm then brings no extra Voyage EXP. She stands in the ship window; right-click her there to take her down.", SystemMessageKind.Prompt);
        if (InStorm) GuardStorm();
        Save();
        Log.Info(Tag, $"{Name} fits {up.Name} to the ship");
        return true;
    }

    private bool UnfitMermaid()
    {
        if (Character.ShipMermaid is not { } up) return true;
        int cell = CellOf(MermaidSlot);
        if (!PlaceStack(ViewId.BagItems, up, "(mermaid back in the bag)"))
        {
            SystemMessage("Your bag is full.", SystemMessageKind.Prompt);
            return true;
        }
        Character.ShipMermaid = null;
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, cell), "(mermaid taken down)");
        RefreshLoad();
        SystemMessage("The Sea Mermaid is taken down and lies in your bag: storms and pirates may find your ship again.", SystemMessageKind.Prompt);
        Save();
        return true;
    }

    private void ShowShipMermaid()
    {
        if (Character.ShipMermaid is not { } up) return;
        var item = new PropertyBag
        {
            ["Name"] = up.Name,
            ["Index"] = CellOf(MermaidSlot),
            ["FitCells"] = FitCells(up.Name),
            ["Amount"] = 1,
            ["Photo"] = up.Photo != 0 ? up.Photo : Context.Data.PhotoOf(up.Name),
            ["Kind"] = 0,
            ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
            ["ShipArmType"] = MermaidArmType,
        };
        ItemCatalog.Extend(item, up.Name);
        Send(ViewPackets.AddItem(SeaPackets.ShipEquipmentView, CellOf(MermaidSlot), SeaPackets.Known(item)), "(sea mermaid)");
    }

    /// <summary>A save of 0.4.0 only noted that she was up and kept her in the bag: one of those goes into her cell.</summary>
    private void RehomeMermaid()
    {
        if (!Character.SeaMermaidUp) return;
        Character.SeaMermaidUp = false;
        if (Character.ShipMermaid != null) return;
        foreach (Dictionary<int, ItemStack> page in PersonalTabs.Select(view => OwnSlots(view)).OfType<Dictionary<int, ItemStack>>())
        foreach ((int slot, ItemStack stack) in page.OrderBy(pair => pair.Key).ToList())
        {
            if (!IsSeaMermaid(stack.Name) || stack.Amount <= 0) continue;
            Character.ShipMermaid = Part(stack, 1);
            if (--stack.Amount == 0) page.Remove(slot);
            return;
        }
    }
}
