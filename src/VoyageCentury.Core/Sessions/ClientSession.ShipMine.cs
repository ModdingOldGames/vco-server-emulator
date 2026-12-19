using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The Ship Property window's mine cell (0.70 interface ini SHIP_ARMPOS_TORPEDO, draw Other_00000277_Other_00000458; the IGG
/// Ship Attribute page names the assistant cells "grappling iron, mine, kit"). Soldier96 2026-12-18 ART-03: the cell stayed
/// empty because nothing was ever fitted there. Mines bought at the shipyard are loaded into it (the whole stack of one kind);
/// a right-click on it at sea is SetupTorpedo (the aiming disc, ClientSession.BeginMineAim; as using a mine from the bag)
/// and takes the stack off onto the ship's Equip page in port. The cell's own 0.70 art is an empty slot: the icon is the loaded mine's. [server: which 0.70 action filled the
/// cell is not recorded]
/// </summary>
public sealed partial class ClientSession
{
    public const int MineSlot = 9;

    /// <summary>Loads a stack of mines into the mine cell (in port; at sea a mine from the bag is laid instead).</summary>
    private bool FitShipMine(int view, int index, ItemStack item)
    {
        if (AtSea) return false;
        ItemStack? loaded = Character.ShipMine;
        if (loaded != null && loaded.Name != item.Name)
        {
            if (!PlaceStack(ViewId.ShipEquip, loaded, "(mines off the mine cell)"))
            {
                SystemMessage("The ship's Equip page is full.", SystemMessageKind.Prompt);
                return true;
            }
            loaded = null;
        }
        int amount = item.Amount;
        TakeFrom(view, index, amount, "(mines loaded)");
        if (loaded != null) loaded.Amount += amount;
        else Character.ShipMine = new ItemStack { Name = item.Name, Photo = item.Photo != 0 ? item.Photo : Context.Data.PhotoOf(item.Name), Amount = amount };
        ShowShipMine();
        RefreshLoad();
        SystemMessage($"{amount} x {Context.Data.NameOf(item.Name)} loaded into your ship's mine cell.");
        Save();
        Log.Info(Tag, $"{Name} loads {amount} x {item.Name} into the mine cell");
        return true;
    }

    /// <summary>Right-click on the mine cell: aim one at sea (SetupTorpedo), take the stack off onto the Equip page in port.</summary>
    private bool UseShipMineCell()
    {
        if (Character.ShipMine is not { } mines) return true;
        if (AtSea) return BeginMineAim(mines.Name, fromCell: true);
        if (HoldRefusal(mines.Name, mines.Amount, always: true) is { } full)
        {
            SystemMessage(full, SystemMessageKind.Prompt);
            return true;
        }
        if (!PlaceStack(ShipPageFor(mines.Name), mines, "(mines off the mine cell)"))
        {
            SystemMessage("The ship's Equip page is full.", SystemMessageKind.Prompt);
            return true;
        }
        Character.ShipMine = null;
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, MineSlot), "(mine cell emptied)");
        RefreshLoad();
        SystemMessage($"The {Context.Data.NameOf(mines.Name)} were taken off the mine cell and put on your ship's Equip page.");
        Save();
        return true;
    }

    /// <summary>One mine laid from the cell.</summary>
    private void TakeFromMineCell()
    {
        if (Character.ShipMine is not { } mines) return;
        mines.Amount--;
        if (mines.Amount > 0)
        {
            Send(ViewPackets.UpdateItem(SeaPackets.ShipEquipmentView, MineSlot, new PropertyBag { ["Amount"] = mines.Amount }), "(mine laid)");
            return;
        }
        Character.ShipMine = null;
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, MineSlot), "(last mine laid)");
    }

    private void ShowShipMine()
    {
        if (Character.ShipMine is not { } mines) return;
        var item = new PropertyBag
        {
            ["Name"] = mines.Name,
            ["Index"] = MineSlot,
            ["Amount"] = mines.Amount,
            ["Photo"] = mines.Photo != 0 ? mines.Photo : Context.Data.PhotoOf(mines.Name),
            ["Kind"] = 0,
            ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
        };
        ItemCatalog.Extend(item, mines.Name);
        Send(ViewPackets.AddItem(SeaPackets.ShipEquipmentView, MineSlot, SeaPackets.Known(item)), "(ship mines)");
        // mines loaded: the sea bar gets its Lay mine action once (ClientSession.Hotbar), after the login's bar set-up
        if (Character.HotbarVersion >= 1 && mines.Amount > 0) OfferLayMineShortcut();
    }
}
