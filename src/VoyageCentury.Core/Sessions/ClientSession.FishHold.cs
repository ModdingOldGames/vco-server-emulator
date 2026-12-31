using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The catch goes into the ship's hold, not the character's bag (Soldier96 2026-12-27). Fish, sea animals and the metal, timber
/// and cloth the net brings up land on the ship's Article page (view 7) and weigh on the ship's load; the 0.70 tooltip of
/// US_HALIEUTICS2 "Fishing Promotion" raises the Max Ship Load for that ("so you can carry more fish"). BBO put a caught Cod on the
/// cabin page 8 at 10 load (BBO-DeepResearch JOURNAL.md, Seville Offshore, 2026-12-22) [bbo field capture, medium]; OpenVCO uses the
/// Article page because the cabin has six cells, which bought goods need, and a caught stack can never mix with a bought one there.
/// Weights stay the catalogue's (1 for fish materials); caught trade goods (Fish, Salmon) weigh what a find weighs in the bag
/// (ItemCatalog.FoundGoodsWeight). Pearls, shell discoveries and logbooks still go to the bag. Fish already in a bag stay there.
/// Beside the ship (at sea, or in a town whose port has a Docker) crafting, colony deliveries and the warehouse take from the
/// hold too, the bag first; quests and events count the hold anywhere, as they did.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The ship page the catch goes on.</summary>
    public const int CatchPage = ViewId.ShipArticle;

    private const int MaterialItemType = 11;

    private bool _catchPageSaid;

    /// <summary>A net's yield that goes aboard: materials (fish, sea animals, metal, timber, cloth) and trade goods (Fish, Salmon);
    /// logbooks and the like go to the bag.</summary>
    public static bool CatchGoesAboard(string name)
        => ItemCatalog.Number(name, "ItemType") is MaterialItemType or SeaPackets.ItemTypeGoods;

    /// <summary>What one piece of the catch weighs aboard.</summary>
    public static float CatchWeight(string name) => ItemCatalog.CarriedWeight(name);

    /// <summary>
    /// Why the hold takes no more catch of these articles (null: it does). Asked before a cast spends SP or wears the net, so a full
    /// hold never costs a stroke: the load first, then the slots of the Article page for a kind not yet aboard.
    /// </summary>
    public string? HoldFullForCatch(IReadOnlyCollection<string> catches)
    {
        var aboard = catches.Where(CatchGoesAboard).Distinct().ToList();
        if (aboard.Count == 0) return null;
        if (ShipLoadExact + aboard.Max(CatchWeight) > ShipLoadMax + 0.001f)
            return $"Your hold is full: load {ShipLoad}/{ShipLoadMax}. Sell your catch or unload it in port to fish on.";
        Dictionary<int, ItemStack> page = OwnSlots(CatchPage)!;
        if (FreeSlotIn(CatchPage) == 0 && aboard.Any(item => !page.Values.Any(stack => Economy.ItemQuality.TakesMore(stack, item, FoundGoods.Is(item)))))
            return "Your ship's Article page has no free slot for a new kind of catch. Sell your catch or unload it in port to fish on.";
        return null;
    }

    /// <summary>One piece of the catch onto the ship's Article page. False when it does not fit (said).</summary>
    private bool ReceiveCatch(string name)
    {
        if (HoldFullForCatch([name]) is { } full)
        {
            SystemMessage(full, SystemMessageKind.Prompt);
            return false;
        }
        var stack = new ItemStack { Name = name, Photo = Context.Data.PhotoOf(name), Amount = 1, Found = FoundGoods.Is(name) };
        if (!PlaceStack(CatchPage, stack, "(caught)")) return false;
        if (!_catchPageSaid)
        {
            _catchPageSaid = true;
            SystemMessage("Your catch goes into your ship's hold: the Article page of Ship Property. Shops and Traders buy it from there.");
        }
        return true;
    }

    /// <summary>The ship's pages can be reached for work: at sea, or on land in a town whose port has a Docker (the ship lies there).</summary>
    public bool HoldInReach()
        => AtSea || Context.Data.Npcs.Values.Any(npc => npc.Scene / 1000 == Scene / 1000 && npc.Options.Any(option => option.Action == DialogueAction.Sail));

    /// <summary>Pieces of the article on the ship's Article page (provisions aside) while the hold is in reach.</summary>
    private int HoldCount(string name)
        => name == ProvisionItem || !HoldInReach() ? 0 : OwnSlots(CatchPage)!.Values.Where(stack => stack.Name == name).Sum(stack => stack.Amount);

    /// <summary>What work (crafting, a colony delivery) can use: the bag, and the hold beside the ship.</summary>
    private int WorkCount(string name) => BagCount(name) + HoldCount(name);

    public int WorkCountOf(string name) => OwnedAnywhere(name) + HoldCount(name);

    /// <summary>Takes for work: the bag first, then the hold beside the ship.</summary>
    private void TakeForWork(string name, int count, string note)
    {
        int fromBag = Math.Min(count, BagCount(name));
        if (fromBag > 0) TakeItems(name, fromBag, note);
        count -= fromBag;
        if (count <= 0 || HoldCount(name) <= 0) return;
        foreach ((int slot, ItemStack stack) in OwnSlots(CatchPage)!.Where(pair => pair.Value.Name == name).OrderBy(pair => pair.Key).ToList())
        {
            if (count <= 0) break;
            int taken = Math.Min(count, stack.Amount);
            TakeFrom(CatchPage, slot, taken, note);
            count -= taken;
        }
        RefreshLoad();
    }

    /// <summary>For a colony delivery: the bag (gear pages too, as before) first, then the hold beside the ship.</summary>
    public void TakeForWorkOf(string name, int count)
    {
        int fromBag = Math.Min(count, OwnedAnywhere(name));
        if (fromBag > 0) TakeBagOnly(name, fromBag, "(handed over)");
        if (count > fromBag) TakeForWork(name, count - fromBag, "(handed over)");
    }

    private void TakeBagOnly(string name, int count, string note)
    {
        foreach (int view in new[] { ViewId.BagItems, ViewId.BagEquip, ViewId.BagArticle })
        foreach ((int slot, ItemStack stack) in OwnSlots(view)!.Where(pair => pair.Value.Name == name).OrderBy(pair => pair.Key).ToList())
        {
            if (count <= 0) return;
            int taken = Math.Min(count, stack.Amount);
            TakeFrom(view, slot, taken, note);
            count -= taken;
        }
    }

    /// <summary>At a Trader: caught goods on the Article page are named once as the window opens (PriceOwnItems prices them there),
    /// so nobody looks for them in the cabin. New features need no support for the original 0.70 client (owner's rule).</summary>
    private void CatchAtTrader()
    {
        var caught = OwnSlots(CatchPage)!.Values.Where(stack => TradeGoods(stack.Name) && stack.Cost == 0).Select(stack => ItemLabel(stack.Name)).Distinct().ToList();
        if (caught.Count == 0) return;
        SystemMessage($"Your catch ({string.Join(", ", caught)}) lies on the Article page of Ship Property: click it there to sell it.");
    }
}
