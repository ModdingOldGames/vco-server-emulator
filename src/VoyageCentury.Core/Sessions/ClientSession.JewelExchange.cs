using System.Globalization;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The jewel exchange (JewelExchangeCatalog, data/game/jewel-exchange.json): the Gold Exchange Staff in Seville Port and the
/// Mayan Jeweler in the Rain Forest Relic take Rare Gold, Pearls or Black Pearls and silver for Superior jewels; offshore
/// catches now and then bring up a Pearl or a Black Pearl. docs/research/rare-gold.md.
/// </summary>
public sealed partial class ClientSession
{
    private JewelExchangeCatalog JewelExchange => Context.Data.JewelExchange;

    /// <summary>Exchange options 760-899; true when handled.</summary>
    public bool HandleJewelExchangeOption(int target, int option)
    {
        if (option is < JewelExchangeCatalog.FirstGroupOption or > JewelExchangeCatalog.LastOption) return false;
        JewelExchangeCatalog catalog = JewelExchange;
        if (catalog.NpcById(target) is not { } npc) return false;
        if (!Context.Data.Npcs.TryGetValue(target, out NpcDefinition? definition) || definition.Scene != Scene || Mover == null) return true;
        (float x, float z) = Mover.Now();
        if (MathF.Sqrt((definition.X - x) * (definition.X - x) + (definition.Z - z) * (definition.Z - z)) > TreasureNpcReach)
        {
            Send(NpcMenuPacket(target, [(DialogueEntry.Text, 0, "Come closer."), (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye")]), "(jewel exchange)");
            return true;
        }
        string reply;
        if (option < JewelExchangeCatalog.FirstOfferOption)
        {
            int group = option - JewelExchangeCatalog.FirstGroupOption;
            if (group >= catalog.Groups.Count || catalog.Groups[group].Npc != npc.Key) return true;
            ShowJewelGroup(target, npc, group);
            return true;
        }
        bool confirm = option >= JewelExchangeCatalog.FirstConfirmOption;
        int index = option - (confirm ? JewelExchangeCatalog.FirstConfirmOption : JewelExchangeCatalog.FirstOfferOption);
        if (index < 0 || index >= catalog.Offers.Count || catalog.Offers[index].Npc != npc.Key) return true;
        JewelExchangeOffer offer = catalog.Offers[index];
        if (!confirm)
        {
            Send(NpcMenuPacket(target,
            [
                (DialogueEntry.Text, 0, $"{JewelCost(offer)} for one {ItemLabel(offer.Item)}?"),
                (DialogueEntry.Option, JewelExchangeCatalog.FirstConfirmOption + index, "Exchange"),
                (DialogueEntry.Option, JewelExchangeCatalog.FirstGroupOption + catalog.Groups.IndexOf((offer.Npc, offer.Group)), "Back"),
                (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
            ]), "(jewel exchange)");
            return true;
        }
        reply = ExchangeJewel(offer);
        Send(NpcMenuPacket(target,
        [
            (DialogueEntry.Text, 0, reply),
            (DialogueEntry.Option, JewelExchangeCatalog.FirstGroupOption + catalog.Groups.IndexOf((offer.Npc, offer.Group)), "Back"),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(jewel exchange)");
        return true;
    }

    private void ShowJewelGroup(int target, JewelExchangeNpc npc, int group)
    {
        JewelExchangeCatalog catalog = JewelExchange;
        (string _, string name) = catalog.Groups[group];
        var offers = catalog.Offers.Select((offer, index) => (offer, index)).Where(p => p.offer.Npc == npc.Key && p.offer.Group == name).ToList();
        var entries = new List<(DialogueEntry, int, string)>();
        if (offers.Count > 0)
        {
            JewelExchangeOffer first = offers[0].offer;
            string have = string.Join(", ", first.Needs.Keys.Select(k => $"{OwnedAnywhere(k)} {ItemLabel(k)}")) + $" and {Money.ToString("N0", CultureInfo.InvariantCulture)} silver";
            entries.Add((DialogueEntry.Text, 0, $"{name}: each costs {JewelCost(first)}. You have {have}."));
        }
        foreach ((JewelExchangeOffer offer, int index) in offers)
            entries.Add((DialogueEntry.Option, JewelExchangeCatalog.FirstOfferOption + index, ItemLabel(offer.Item)));
        entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
        Send(NpcMenuPacket(target, entries), "(jewel exchange)");
    }

    private string JewelCost(JewelExchangeOffer offer)
        => string.Join(", ", offer.Needs.Select(n => $"{n.Value.ToString("N0", CultureInfo.InvariantCulture)} {ItemLabel(n.Key)}")) + (offer.Silver > 0 ? $" and {offer.Silver.ToString("N0", CultureInfo.InvariantCulture)} silver" : "");

    /// <summary>One exchange: checks the articles, the silver and the bag, then takes them and hands over the jewel.</summary>
    public string ExchangeJewel(JewelExchangeOffer offer)
    {
        foreach ((string item, int count) in offer.Needs)
            if (OwnedAnywhere(item) < count) return $"That takes {JewelCost(offer)}. You have {OwnedAnywhere(item)} {ItemLabel(item)}.";
        if (Money < offer.Silver) return $"That takes {JewelCost(offer)}. You have {Money.ToString("N0", CultureInfo.InvariantCulture)} silver coins.";
        if (!HasRoomFor(offer.Item)) return "Your bag is full.";
        foreach ((string item, int count) in offer.Needs) TakeOwned(item, count, "(jewel exchange)");
        if (offer.Silver > 0) SetMoney(Money - offer.Silver);
        if (!ReceiveIntoBag(offer.Item, Context.Data.PhotoOf(offer.Item), 1, "(jewel exchange)")) return "Your bag is full.";
        AnnounceGain(offer.Item, 1);
        Save();
        Log.Info(Tag, $"{Name} exchanges {string.Join(", ", offer.Needs.Select(n => n.Value + " " + n.Key))} and {offer.Silver} silver for {offer.Item}");
        return $"Here is your {ItemLabel(offer.Item)}. Wear it well.";
    }

    /// <summary>After a successful offshore catch: now and then a Pearl or a Black Pearl comes up in the net too.</summary>
    private void OnJewelMaterialFished(ResourceNode node)
    {
        if (!AtSea || node.Skill != "SKILL_HALIEUTICS") return;
        foreach (JewelFishingFind find in JewelExchange.Fishing)
        {
            if (find.Permille <= 0 || Random.Shared.Next(1000) >= find.Permille) continue;
            if (ReceiveIntoBag(find.Item, Context.Data.PhotoOf(find.Item), 1, "(gathered)")) AnnounceGain(find.Item, 1);
        }
    }
}
