using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The Profession Mentor exchanges a captain's outfits of other professions for those of his own, once and for nothing (owner's decision
/// 2026-12-26, docs/outfit-professions.md): outfits asked for no profession before, so many captains own pieces they could not put on again.
/// Same kind, same level, no profit (ItemStack.SellsFor). He sees what is in the bag, never what is worn.
/// </summary>
public sealed partial class ClientSession
{
    public const int OutfitExchangeOption = 685, OutfitExchangeConfirm = 686;

    /// <summary>The pieces in the bag the mentor would take, and what he gives for each.</summary>
    private List<(int View, int Slot, ItemStack Piece, string Counterpart)> OutfitsToExchange()
    {
        var found = new List<(int, int, ItemStack, string)>();
        if (Character.OutfitsExchanged || Character.WorkRoute == 0) return found;
        foreach (int view in new[] { ViewId.BagEquip, ViewId.BagItems, ViewId.BagArticle })
            foreach ((int slot, ItemStack piece) in OwnSlots(view)!.OrderBy(pair => pair.Key))
                if (piece.Amount == 1 && !ProfessionOutfits.Fits(piece.Name, Character.WorkRoute)
                    && ProfessionOutfits.Counterpart(piece.Name, Character.WorkRoute, IsFemale) is { } counterpart) found.Add((view, slot, piece, counterpart));
        return found;
    }

    private bool IsProfessionMentor(int npc) => QuestBook.Find(ProfessionQuestId)?.ReturnTo == npc;

    private bool WearsOtherOutfit() => Bags[ViewId.Equipped].Values.Any(worn => !ProfessionOutfits.Fits(worn.Name, Character.WorkRoute));

    /// <summary>The offer on the mentor's first page, while there is something to exchange in the bag or on the captain himself.</summary>
    private void OfferOutfitExchange(NpcDefinition npc, List<(DialogueEntry, int, string)> entries)
    {
        if (IsProfessionMentor(npc.Id) && Character is { OutfitsExchanged: false, WorkRoute: > 0 } && (WearsOtherOutfit() || OutfitsToExchange().Count > 0))
            entries.Add((DialogueEntry.Option, OutfitExchangeOption, "Exchange outfits of other professions"));
    }

    private bool HandleOutfitExchange(int target, int option)
    {
        if (option is not (OutfitExchangeOption or OutfitExchangeConfirm)) return false;
        if (TalkingTo != target || !Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc) || !IsProfessionMentor(target) || npc.Scene != Scene || !InTalkReach(npc.X, npc.Z))
        {
            CloseMenu();
            return true;
        }
        List<(int View, int Slot, ItemStack Piece, string Counterpart)> pieces = OutfitsToExchange();
        if (option == OutfitExchangeConfirm && pieces.Count > 0 && !Trading && !StallOpen) ExchangeOutfits(target, pieces);
        else ShowOutfitExchange(target, pieces);
        return true;
    }

    private void ShowOutfitExchange(int target, List<(int View, int Slot, ItemStack Piece, string Counterpart)> pieces)
    {
        const string speech = "An outfit is worn by its own profession only. I exchange the ones of other professions for yours: the same kind, the same level, free of charge.";
        const string once = "I do this only once. Bring everything you want to exchange.";
        const string worn = "I exchange what is in your bag. Take off what you wear if I am to exchange it too.";
        List<string> lines = pieces.ConvertAll(p => $"{Context.Data.NameOf(p.Piece.Name)}: you get {Context.Data.NameOf(p.Counterpart)}.");
        if (lines.Count == 0) lines.Add("There is nothing in your bag that I could exchange.");
        if (WearsOtherOutfit()) lines.Add(worn);
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, speech), (DialogueEntry.Text, 0, once) };
        entries.AddRange(lines.Select(line => (DialogueEntry.Text, 0, line)));
        entries.Add((DialogueEntry.Option, TalkMenuOption, "Not now"));
        if (pieces.Count > 0) entries.Add((DialogueEntry.Option, OutfitExchangeConfirm, "Exchange them"));
        SendTalk(new TalkPage
        {
            Npc = target, Kind = "services", Speech = speech, Notes = lines, Warning = once,
            Answers = pieces.Count == 0 ? [] : [new(OutfitExchangeConfirm, Why: Trading || StallOpen ? "finish your trade first" : "")],
        }, entries, "(outfit exchange)");
    }

    private void ExchangeOutfits(int target, List<(int View, int Slot, ItemStack Piece, string Counterpart)> pieces)
    {
        Character.OutfitsExchanged = true;
        foreach ((int view, int slot, ItemStack piece, string counterpart) in pieces)
        {
            string old = piece.Name;
            ProfessionOutfits.Exchange(piece, counterpart, Context.Data.PhotoOf(counterpart), Math.Max(1, SalePrice(piece)));
            Send(ViewPackets.RemoveItem(view, slot), "(outfit exchange)");
            Send(ViewPackets.AddItem(view, slot, ItemProperties(piece, slot)), "(outfit exchange)");
            RefreshDurability(view, slot);
            Log.Info(Tag, $"{Name} exchanges {old} for {counterpart}");
        }
        Save();
        SystemMessage($"Outfits exchanged: {pieces.Count}.", SystemMessageKind.Upgrade);
        TalkMenu(target);
    }
}
