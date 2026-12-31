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
/// Mounted mines do not count toward the ship's load, as mounted cannons and the rounds in the magazine do not [OpenVCO, decision
/// 2026-12-26]; on a ship page each weighs 10. So as many come off as the hold can carry, and a shop buys them from the cell.
/// </summary>
public sealed partial class ClientSession
{
    public const int MineSlot = 9;

    /// <summary>What a mounted mine adds to the ship's load (on a ship page it weighs 10).</summary>
    public const int MountedMineWeight = 0;

    /// <summary>Loads a stack of mines into the mine cell (in port; at sea a mine from the bag is laid instead).</summary>
    private bool FitShipMine(int view, int index, ItemStack item)
    {
        if (AtSea) return false;
        if (SeaWeapons.Mine(item.Name) is { } mine && MineRefusal(mine) is { } unfit)
        {
            SystemMessage(unfit, SystemMessageKind.Prompt);
            return true;
        }
        ItemStack? loaded = Character.ShipMine;
        if (loaded != null && loaded.Name != item.Name)
        {
            // what comes off must fit into the hold, less the stack that leaves it for the cell
            float room = ShipLoadMax - ShipLoad + (IsShipHold(view) ? Weight(item) : 0);
            if (Weight(loaded) > room && HoldRefusal(loaded.Name, loaded.Amount, always: true) is { } full)
            {
                SystemMessage(full, SystemMessageKind.Prompt);
                return true;
            }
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
        string label = Context.Data.NameOf(mines.Name);
        float unit = ItemCatalog.Weight(mines.Name);
        int fits = unit <= 0 ? mines.Amount : (int)Math.Clamp((ShipLoadMax - ShipLoad) / unit, 0, mines.Amount);
        if (fits == 0)
        {
            SystemMessage($"All {mines.Amount} x {label} stay in the mine cell: your ship's hold has no room left for even one. A shipyard buys them straight from the cell.", SystemMessageKind.Prompt);
            return true;
        }
        ItemStack off = mines.Clone();
        off.Amount = fits;
        if (!PlaceStack(ShipPageFor(mines.Name), off, "(mines off the mine cell)"))
        {
            SystemMessage("The ship's Equip page is full.", SystemMessageKind.Prompt);
            return true;
        }
        TakeFromMineCell(fits);
        RefreshLoad();
        SystemMessage(Character.ShipMine is { } rest
            ? $"{fits} x {label} taken off onto your ship's Equip page; {rest.Amount} stay in the mine cell, for the hold can carry no more."
            : $"The {label} were taken off the mine cell and put on your ship's Equip page.");
        Save();
        return true;
    }

    /// <summary>A sale straight from the mine cell (Soldier96 2026-12-26 SHOP-03): mounted mines weigh nothing, so a cell can hold
    /// more than the hold could take back. The other ship equipment has to come off first.</summary>
    private bool SellFromShipCell(int slot, int quantity)
    {
        if (AuxiliaryKindIn(slot) != MineSlot)
        {
            SystemMessage("Take the article off before you sell it.", SystemMessageKind.Prompt);
            return true;
        }
        if (Character.ShipMine is not { } mines) return true;
        if (!Sellable(mines.Name))
        {
            SystemMessage("The Trader only deals in trade goods.", SystemMessageKind.Prompt);
            return true;
        }
        if (quantity < 1)
        {
            SystemMessage("You must have at least 1 item to sell.", SystemMessageKind.Prompt);
            return true;
        }
        if (quantity > mines.Amount)
        {
            SystemMessage("You do not have that many to sell.", SystemMessageKind.Prompt);
            return true;
        }
        long price = (long)SalePrice(mines) * quantity;
        TakeFromMineCell(quantity);
        CreditSale(price, quantity);
        MarketTraded(mines.Name, quantity, sold: true);
        Save();
        Log.Info(Tag, $"{Name} sells {quantity} x {mines.Name} for {price} from the mine cell");
        return true;
    }

    /// <summary>Mines laid, taken off or sold from the cell.</summary>
    private void TakeFromMineCell(int count = 1)
    {
        if (Character.ShipMine is not { } mines) return;
        mines.Amount -= count;
        if (mines.Amount > 0)
        {
            Send(ViewPackets.UpdateItem(SeaPackets.ShipEquipmentView, CellOf(MineSlot), new PropertyBag { ["Amount"] = mines.Amount }), "(mine laid)");
            return;
        }
        Character.ShipMine = null;
        Send(ViewPackets.RemoveItem(SeaPackets.ShipEquipmentView, CellOf(MineSlot)), "(last mine laid)");
    }

    private void ShowShipMine()
    {
        if (Character.ShipMine is not { } mines) return;
        var item = new PropertyBag
        {
            ["Name"] = mines.Name,
            ["Index"] = CellOf(MineSlot),
            ["FitCells"] = FitCells(mines.Name),
            ["Amount"] = mines.Amount,
            ["Photo"] = mines.Photo != 0 ? mines.Photo : Context.Data.PhotoOf(mines.Name),
            ["Kind"] = 0,
            ["ItemType"] = SeaPackets.ItemTypeShipEquipment,
        };
        ItemCatalog.Extend(item, mines.Name);
        Send(ViewPackets.AddItem(SeaPackets.ShipEquipmentView, CellOf(MineSlot), SeaPackets.Known(item)), "(ship mines)");
        // mines loaded: the sea bar gets its Lay mine action once (ClientSession.Hotbar), after the login's bar set-up
        if (Character.HotbarVersion >= 1 && mines.Amount > 0) OfferLayMineShortcut();
    }
}
