using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// More bag slots and more room on the ship's Article page (BagSpace has the numbers): the vocation level, crafted bags and
/// ship chests used by right-click, and quest rewards. A view's capacity travels in its create packet only, and the 0.70
/// client ignores a second create for a view it has [RE: wn_3dwnd 0x1011c8c0], so an unlock deletes the view, creates it with
/// the new capacity and sends its articles again; every client shows the new cells without a relog.
/// </summary>
public sealed partial class ClientSession
{
    private static readonly int[] BagTabs = [ViewId.BagEquip, ViewId.BagArticle, ViewId.BagItems];

    /// <summary>Slot lines earned before the player entered the world (levels reached before the feature), said after it.</summary>
    private readonly List<string> _slotNews = [];
    private string _slotStateSent = "";

    /// <summary>Slots of each bag tab.</summary>
    public int BagCapacity => BagSpace.Capacity(Character);

    /// <summary>Slots of one of the character's own views.</summary>
    private int Capacity(int view) => BagSpace.Capacity(Character, view);

    private int FreeSlotIn(int view) => FreeSlot(OwnSlots(view)!, Capacity(view));

    private int FreeSlotsIn(int view)
    {
        Dictionary<int, ItemStack> slots = OwnSlots(view)!;
        return Enumerable.Range(1, Capacity(view)).Count(slot => !slots.ContainsKey(slot));
    }

    /// <summary>At login: the slots of the vocation level reached and of quests finished before they gave slots.</summary>
    private void SettleBagSpace()
    {
        int before = BagCapacity;
        if (Character.VocationExp >= 0) BagSpace.NoteLevel(Character, VocationLevel);
        foreach (QuestProgress done in Character.CompletedQuests)
            if (QuestBook.Find(done.Id) is { BagSlots: > 0 } quest) BagSpace.GrantQuest(Character, quest.Id, quest.BagSlots);
        if (BagCapacity > before) _slotNews.Add($"Your bag has grown: {BagCapacity} slots in every tab now (+{BagCapacity - before}).");
    }

    private void AnnounceSlotNews()
    {
        foreach (string line in _slotNews) SystemMessage(line, SystemMessageKind.Upgrade);
        _slotNews.Clear();
    }

    /// <summary>Vocation level <paramref name="level"/> reached: at 30, 60, 90 and 120 every bag tab gets two more slots.</summary>
    private void NoteBagLevel(int level)
    {
        int before = BagCapacity;
        if (BagSpace.NoteLevel(Character, level)) BagGrown(before);
    }

    private void GrantQuestSlots(QuestDefinition quest)
    {
        int before = BagCapacity;
        if (BagSpace.GrantQuest(Character, quest.Id, quest.BagSlots)) BagGrown(before);
    }

    private void BagGrown(int before)
    {
        Log.Info(Tag, $"{Name}: bag tabs grow from {before} to {BagCapacity} slots");
        if (!_inventorySent)
        {
            _slotNews.Add($"Your bag has grown: {BagCapacity} slots in every tab now (+{BagCapacity - before}).");
            return;
        }
        ResizeViews(BagTabs);
        SystemMessage($"Your bag has grown: {BagCapacity} slots in every tab now (+{BagCapacity - before}).", SystemMessageKind.Upgrade);
        SendSlotState();
        CelebrateSlots();
    }

    /// <summary>The views again with their present capacity (see the class summary).</summary>
    private void ResizeViews(params int[] views)
    {
        if (!_inventorySent) return;
        foreach (int view in views)
        {
            Send(ViewPackets.Delete(view), $"(view {view} grows)");
            SendView(view);
            foreach (int slot in OwnSlots(view)!.Keys.Order().ToList())
            {
                RefreshDurability(view, slot);
                if (view != ViewId.ShipArticle) PriceOwnItem(view, slot);
            }
        }
    }

    private void SendView(int view)
    {
        Send(ViewPackets.Create(view, Capacity(view)), $"(view {view})");
        foreach ((int slot, ItemStack item) in OwnSlots(view)!.OrderBy(pair => pair.Key))
            Send(ViewPackets.AddItem(view, slot, ItemProperties(item, slot)), $"(view {view} item {item.Name})");
    }

    private void CelebrateSlots() => Send(UiPackets.PlaySound("SE3011"), "(more slots)");

    /// <summary>A ship chest is fitted aboard: at sea, or in a scene with a Docker (the ship lies in this port).</summary>
    public bool ShipInPort()
        => AtSea || Context.Data.Npcs.Values.Any(npc => npc.Scene == Scene && npc.Options.Any(option => option.Action == DialogueAction.Sail));

    /// <summary>What this character can do with the article now: "ok", "used", "max" (every slot open) or "away" (a chest, not in
    /// port).</summary>
    public string SlotUnlockState(SlotUnlock unlock)
        => BagSpace.Used(Character, unlock) ? "used"
            : !BagSpace.Useful(Character, unlock) ? "max"
            : unlock.Kind == SlotUnlockKind.ShipChest && !ShipInPort() ? "away" : "ok";

    /// <summary>
    /// Tells the OpenVCO client the capacities and what every bag and chest does for this character, for the tooltips:
    /// "SlotUnlocks bag bagMax ship shipMax key,kind,size,slots,state ... moves". The last word says that this server moves
    /// articles within a page (MoveBagItem); clients up to rc11 skip a word without commas. Sent when it changed (login, scene, unlock). The
    /// 0.70 client has no such command and is not sent one.
    /// </summary>
    private void SendSlotState()
    {
        if (!DrawsItemModels || !_inventorySent) return;
        string line = $"SlotUnlocks {BagCapacity} {ViewId.BagMaxSlots} {BagSpace.ShipCapacity(Character)} {ViewId.ShipArticleMaxSlots} "
            + string.Join(" ", BagSpace.Unlocks.Select(u => $"{u.Key},{(u.Kind == SlotUnlockKind.Bag ? "bag" : "chest")},{u.Size},{u.Slots},{SlotUnlockState(u)}")) + " drops moves";
        if (line == _slotStateSent) return;
        _slotStateSent = line;
        Send(UiPackets.Custom(line), "(slot unlocks)");
    }

    /// <summary>
    /// Right-click on a bag or ship chest in <paramref name="view"/>: consumed, more slots for good. A size this character used
    /// before, or one that would add nothing, stays where it is and says why. False when the article is neither.
    /// </summary>
    public bool TryUseSlotUnlock(int view, int index)
    {
        if (OwnSlots(view) is not { } slots || !slots.TryGetValue(index, out ItemStack? item) || BagSpace.Find(item.Name) is not { } unlock) return false;
        string label = ItemLabel(item.Name);
        bool chest = unlock.Kind == SlotUnlockKind.ShipChest;
        int before = BagSpace.Capacity(Character, unlock.Kind);
        string? refusal = SlotUnlockState(unlock) switch
        {
            "used" => $"This character has already used a {label}: each size works once. You can still sell or trade it.",
            "max" => chest ? $"Your ship's Article page already has all {before} slots." : $"Your bag already has all {before} slots in every tab.",
            "away" => "Your ship is out of reach: use the chest in a port or at sea.",
            _ => null,
        };
        if (refusal != null)
        {
            SystemMessage(refusal, SystemMessageKind.Prompt);
            return true;
        }
        if (!BagSpace.Use(Character, unlock)) return true;
        TakeFrom(view, index, 1, "(slot unlock used)");
        if (chest)
        {
            int after = BagSpace.ShipCapacity(Character);
            Log.Info(Tag, $"{Name}: ship Article page grows from {before} to {after} slots");
            ResizeViews(ViewId.ShipArticle);
            SystemMessage($"You stow the {label} aboard: your ship's Article page has {after} slots now (+{after - before}).", SystemMessageKind.Upgrade);
            SendSlotState();
            CelebrateSlots();
        }
        else BagGrown(before);
        RefreshLoad();
        Save();
        return true;
    }
}
