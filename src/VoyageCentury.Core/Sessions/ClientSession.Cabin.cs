using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Unloading the ship's cabin (bag tab "Sail", view 8) into the item bag: a right-click on a cabin slot aboard, or on land
/// beside the port's Docker (the NPC offering "Sail"), moves the stack into the item bag. Bought goods stay in
/// the cabin; salvaged ones come out beside the Docker, other articles kept there (seeds, materials) at sea too [server: the 0.70 cabin
/// rules for non-goods are not known].
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>How near the Docker a player on land has to stand to reach the ship's cabin [server].</summary>
    public const float CabinReach = 8f;

    /// <summary>Bought goods leave the cabin only by a sale to a Trader or a hand-in (docs/guides/trading.md): the bag, and with it
    /// the warehouse, the account storage, the mail and the auction house, would take them to another city without the ship.</summary>
    private const string GoodsStayAboard = "Trade goods stay in the ship's cabin: sell them at a Trader.";

    /// <summary>On the ship, or on land beside a Docker of this scene.</summary>
    public bool NearOwnShip()
    {
        if (AtSea) return true;
        if (Mover == null) return false;
        (float x, float z) = Mover.Now();
        return Context.Data.Npcs.Values.Any(npc => npc.Scene == Scene && npc.Options.Any(option => option.Action == DialogueAction.Sail)
            && (npc.X - x) * (npc.X - x) + (npc.Z - z) * (npc.Z - z) <= CabinReach * CabinReach);
    }

    /// <summary>Right-click on a cabin slot: the stack goes into the item bag. False when it is no cabin slot.</summary>
    public bool TakeFromCabin(int view, int index)
    {
        if (view != ViewId.Cargo || !Bags.TryGetValue(ViewId.Cargo, out Dictionary<int, ItemStack>? cabin) || !cabin.TryGetValue(index, out ItemStack? stack)) return false;
        if (Bought(stack))
        {
            SystemMessage(GoodsStayAboard, SystemMessageKind.Prompt);
            return true;
        }
        // salvaged goods are for crafting, the storage or a friend, in port: at sea the light bag would be a second hold
        if (!NearOwnShip() || AtSea && TradeGoods(stack.Name))
        {
            SystemMessage("The ship's cabin is out of reach: go to the Docker of the port.", SystemMessageKind.Prompt);
            return true;
        }
        cabin.Remove(index);
        Send(ViewPackets.RemoveItem(ViewId.Cargo, index), "(out of the cabin)");
        if (!ReceiveUncapped(stack.Name, stack.Photo != 0 ? stack.Photo : Context.Data.PhotoOf(stack.Name), stack.Amount, "(out of the cabin)", TradeGoods(stack.Name) ? stack : null))
        {
            cabin[index] = stack;
            Send(ViewPackets.AddItem(ViewId.Cargo, index, ItemProperties(stack, index)), "(back to the cabin)");
            SystemMessage("Your bag is full.", SystemMessageKind.Prompt);
            return true;
        }
        SystemMessage($"You take {stack.Amount} x {ItemLabel(stack.Name)} out of the ship's cabin.");
        RefreshLoad();
        Save();
        return true;
    }
}
