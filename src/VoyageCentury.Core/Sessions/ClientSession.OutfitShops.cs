using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Where profession outfits are sold, in words (WorldSettings.OutfitVendors, docs/outfit-vendors.md): each city dresses other professions, so
/// a merchant says at every opening whose outfits he has and where the captain finds his own, and the Profession Mentor knows them all. Made
/// from outfit-vendors.json. With the setting off nobody says a word.
/// </summary>
public sealed partial class ClientSession
{
    public const int OutfitShopsOption = 687;

    /// <summary>Said once each time his shop opens; the shop takes the talk window's place, so it goes to the chat.</summary>
    private void TellOutfitShelf(NpcDefinition npc)
    {
        if (Context.Data.Outfits is not { } outfits || outfits.At(npc.Id).Count == 0) return;
        SystemMessage($"{npc.Name}: My outfits are for {outfits.ProfessionsAt(npc.Id)}.");
        int own = Character.WorkRoute;
        if (own == 0) SystemMessage($"Where each profession buys its outfits: {outfits.AllShops()}.");
        else if (!outfits.HasAll(npc.Id, own) && outfits.ShopsOf(own, except: npc.Id) is { Length: > 0 } elsewhere)
            SystemMessage(OutfitShopsLine(own, elsewhere));
    }

    private static string OutfitShopsLine(int route, string shops) => $"Outfits for the {ProfessionOutfits.NameOf(route)}: {shops}.";

    private void OfferOutfitShops(NpcDefinition npc, List<(DialogueEntry, int, string)> entries)
    {
        if (Context.Data.Outfits != null && IsProfessionMentor(npc.Id)) entries.Add((DialogueEntry.Option, OutfitShopsOption, "Where are profession outfits sold?"));
    }

    private bool HandleOutfitShops(int target, int option)
    {
        if (option != OutfitShopsOption) return false;
        if (Context.Data.Outfits is not { } outfits || TalkingTo != target || !Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc) || !IsProfessionMentor(target)
            || npc.Scene != Scene || !InTalkReach(npc.X, npc.Z))
        {
            CloseMenu();
            return true;
        }
        const string speech = "Each city sells other professions' outfits. These merchants have them:";
        List<string> lines = outfits.Table.Lines.Where(line => line.Vendors.Count > 0).OrderBy(line => line.Route == Character.WorkRoute ? 0 : 1)
            .Select(line => OutfitShopsLine(line.Route, outfits.ShopsOf(line.Route))).ToList();
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, speech) };
        entries.AddRange(lines.Select(line => (DialogueEntry.Text, 0, line)));
        entries.Add((DialogueEntry.Option, TalkMenuOption, "Back"));
        SendTalk(new TalkPage { Npc = target, Kind = "services", Speech = speech, Notes = lines }, entries, "(outfit shops)");
        return true;
    }
}
