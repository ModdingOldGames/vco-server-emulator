using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    // Stable option numbers use the catalogue index, never mutable inventory slots.
    private const int SelectProof = 691, ProofPage = 15000, ProofOption = 16000, ProofPageSize = 8;

    private bool NearbyIdentifier(int? target)
    {
        if (Mover == null) return false;
        var (x, z) = Mover.Now();
        return Context.Data.Npcs.Values.Any(n => (!target.HasValue || n.Id == target)
            && n.Scene == Scene && IsIdentifier(n) && Events.Visible(n)
            && MathF.Sqrt((n.X - x) * (n.X - x) + (n.Z - z) * (n.Z - z)) <= IdentifierReach);
    }

    private IEnumerable<(int View, int Slot, DiscoveryDefinition Finding, int Silver, int Fame)> CarriedProofs()
    {
        foreach (int view in CarriedViews)
        foreach (var (slot, stack) in OwnSlots(view)!)
        {
            if (stack.Amount <= 0) continue;
            if (Treasures.Art(stack.Name) is { } art && Discoveries.ById.TryGetValue(art.Discovery, out var treasure))
            {
                yield return (view, slot, treasure, art.Silver, art.Reputation);
                continue;
            }
            var d = Discoveries.Pending(stack.Name, Character.Discoveries, AuthenticatedDiscoveries);
            // Shells may come straight from the net. Other findings require a sighting.
            d ??= Discoveries.Proofs[stack.Name].FirstOrDefault(s => s.Route == "shell" && !AuthenticatedDiscoveries.Contains(s.Id));
            if (d == null) continue;
            var (silver, fame) = DiscoveryBook.AuthenticationWorth(d);
            yield return (view, slot, d, silver, fame);
        }
    }

    private bool IsQuestProof(string item) =>
        Character.Quests.Any(p => QuestBook.Find(p.Id) is { } q && (q.Requires.Any(r => r.Name == item) || q.Item == item));

    private bool HandleAppraisal(int target, int action)
    {
        if (action != SelectProof && (action < ProofPage || action >= ProofOption + Discoveries.Spots.Count)) return false;
        if (TalkingTo != target || !NearbyIdentifier(target)) return true;
        if (action >= ProofOption)
        {
            Authenticate(target, Discoveries.Spots[action - ProofOption].Id);
            return true;
        }
        var proofs = CarriedProofs().Select(p => p.Finding.Id).ToHashSet();
        var rows = Discoveries.Spots.Select((d, index) => (d, index)).Where(r => proofs.Contains(r.d.Id)).ToList();
        int pages = Math.Max(1, (rows.Count + ProofPageSize - 1) / ProofPageSize);
        int page = action == SelectProof ? 0 : (action - ProofPage) % pages;
        var entries = new List<(DialogueEntry, int, string)>
        {
            (DialogueEntry.Text, 0, rows.Count == 0 ? "You have no new proof." :
                "Choose one proof to hand in. A star marks an item also used in a task.")
        };
        foreach (var (d, index) in rows.Skip(page * ProofPageSize).Take(ProofPageSize))
        {
            var art = Treasures.Art(d.Item);
            var (silver, fame) = DiscoveryBook.AuthenticationWorth(d);
            string mark = IsQuestProof(d.Item) ? "* " : "";
            entries.Add((DialogueEntry.Option, ProofOption + index, $"{mark}{d.Name}  {art?.Silver ?? silver:N0} silver, {art?.Reputation ?? fame:N0} rep"));
        }
        if (pages > 1) entries.Add((DialogueEntry.Option, ProofPage + (page + 1) % pages, "More findings..."));
        entries.Add((DialogueEntry.Option, ByeOption, "Goodbye"));
        Send(ChatPackets.NpcDialogue(target, entries), "(select discovery proof)");
        return true;
    }

    public void Authenticate(int? target = null, int? selected = null)
    {
        if (!NearbyIdentifier(target))
        {
            SystemMessage("Bring your records to an identifier such as Pascal in Athens City, or a nearby Adventurer Alliance Master.");
            return;
        }
        int count = 0, silver = 0, fame = 0;
        bool reserved = false, capped = false;
        foreach (var proof in CarriedProofs().ToArray())
        {
            var d = proof.Finding;
            if (selected.HasValue && d.Id != selected.Value) continue;
            bool art = Treasures.Art(d.Item) != null;
            if (!art && AuthenticatedDiscoveries.Contains(d.Id)) continue;
            if (!selected.HasValue && IsQuestProof(d.Item))
            {
                reserved = true;
                continue;
            }
            int units = art && !selected.HasValue ? OwnSlots(proof.View)![proof.Slot].Amount : 1;
            if ((long)Money + silver + (long)units * proof.Silver > Rule.Economy.SilverCap ||
                (long)Character.Reputation + fame + (long)units * proof.Fame > int.MaxValue)
            {
                capped = true;
                continue;
            }
            TakeFrom(proof.View, proof.Slot, units, "(authenticated)");
            Character.Discoveries.Add(d.Id);
            if (AuthenticatedDiscoveries.Add(d.Id) && d.Route == "sea" && ShipTier >= DiscoveryBook.RequiredShipTier(d.Grade))
                GainShipExperience(ShipAttribute.Move, DiscoveryBook.AppraisalExperience(d.Grade));
            silver += proof.Silver * units;
            fame += proof.Fame * units;
            count += units;
            if (selected.HasValue) break;
        }
        if (reserved) SystemMessage("Task items kept. Choose individual proof to hand them in.");
        if (capped) SystemMessage("Payment would exceed your limit. Your proof was kept.");
        if (count == 0)
        {
            if (!reserved && !capped) SystemMessage("You carry nothing to authenticate.");
            return;
        }
        SetMoney((long)Money + silver);
        GainReputation(fame);
        SendDiscoveries();
        SendQuestState();
        SystemMessage($"{count} discovery record(s) authenticated: {silver} silver coins and {fame} reputation.");
        Save();
    }
}
