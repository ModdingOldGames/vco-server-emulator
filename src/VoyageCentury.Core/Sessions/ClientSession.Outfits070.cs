using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>Client tables (0x22) that the 0.70 windows read and the server fills (docs/systems-070.md "Window feeds").</summary>
public static class Feeds070Tables
{
    public const int SuitCount = 3;
    public const int SuitSlots = 11;

    /// <summary>dlgChangeArm [RE]: one row per suit (0-2), 11 String cells = the item of equipment slots RoleEquip0-10.</summary>
    public static readonly TableDefinition OneKeySuit = new(31, "OneKeySuit",
        Enumerable.Range(0, SuitSlots).Select(i => new TableColumn("Equip" + i, PropertyType.String)).ToArray());

    /// <summary>dlgCelebrityList [RE]: rank (0 = the asker's own row), name, value = High * 0x7FFFFFFF + Low.</summary>
    public static readonly TableDefinition Top10List = new(32, "Top10List",
    [
        new("Rank", PropertyType.U32),
        new("Name", PropertyType.String),
        new("Low", PropertyType.U32),
        new("High", PropertyType.U32),
    ]);

    public static readonly TableDefinition[] All = [OneKeySuit, Top10List];
}

/// <summary>
/// One-key outfits of the 0.70 dlgChangeArm [RE]: "Suit &lt;suit&gt;" wears a whole suit, "SuitOne &lt;suit&gt; &lt;slot&gt; &lt;ItemID&gt;"
/// sets a cell, "_SuitOne &lt;suit&gt; &lt;slot&gt;" clears one; the window reads the client table OneKeySuit. Cells hold item keys
/// (the item's Name property; the client has no ItemID property in the server's table). Persisted per character.
/// </summary>
public sealed partial class ClientSession
{
    private string[] SuitRow(int suit)
    {
        while (Character.Suits.Count < Feeds070Tables.SuitCount) Character.Suits.Add(new string[Feeds070Tables.SuitSlots]);
        string[] row = Character.Suits[suit];
        if (row.Length != Feeds070Tables.SuitSlots)
        {
            Array.Resize(ref row, Feeds070Tables.SuitSlots);
            Character.Suits[suit] = row;
        }
        for (int i = 0; i < row.Length; i++) row[i] ??= "";
        return row;
    }

    public void SendSuits()
    {
        var rows = Enumerable.Range(0, Feeds070Tables.SuitCount).Select(suit => SuitRow(suit).Cast<object>().ToArray()).ToList();
        Send(TablePackets.Clear(Feeds070Tables.OneKeySuit), "(clear OneKeySuit)");
        Send(TablePackets.Rows(Feeds070Tables.OneKeySuit, rows), "(OneKeySuit)");
    }

    public string SetSuitCell(int suit, int slot, string item)
    {
        if (suit is < 0 or >= Feeds070Tables.SuitCount || slot is < 0 or >= Feeds070Tables.SuitSlots) return "There is no such outfit slot.";
        SuitRow(suit)[slot] = item.Trim();
        Save();
        Send(TablePackets.UpdateCell(Feeds070Tables.OneKeySuit, suit, slot, SuitRow(suit)[slot]), "(OneKeySuit cell)");
        return item.Length == 0 ? $"Outfit {suit + 1}: slot {slot} cleared." : $"Outfit {suit + 1}: slot {slot} = {Context.Data.NameOf(item)}.";
    }

    /// <summary>"Suit &lt;n&gt;": every article of the suit that is in a bag tab and not worn yet is put on (MoveGear rules).</summary>
    public string WearSuit(int suit)
    {
        if (suit is < 0 or >= Feeds070Tables.SuitCount) return "There is no such outfit.";
        int worn = 0, missing = 0;
        // the blade before the pistol, which then goes to the off hand; without a blade in the outfit the pistol is the weapon
        List<string> pieces = SuitRow(suit).Where(cell => cell.Length > 0).OrderBy(cell => ItemCatalog.Number(cell, "Kind") == 8 ? 1 : 0).ToList();
        foreach (string item in pieces)
        {
            if (Bags[ViewId.Equipped].Values.Any(stack => stack.Name == item)) continue;
            (int view, int slot) = new[] { ViewId.BagEquip, ViewId.BagItems, ViewId.BagArticle }
                .Select(v => (v, OwnSlots(v)!.Where(pair => pair.Value.Name == item).Select(pair => pair.Key).DefaultIfEmpty(0).Min()))
                .FirstOrDefault(found => found.Item2 != 0);
            if (slot == 0)
            {
                missing++;
                continue;
            }
            if (MoveGear(view, slot, hand: pieces.Any(piece => piece != item && MayPair(piece, item)) ? 0 : 1) && Bags[ViewId.Equipped].Values.Any(stack => stack.Name == item)) worn++;
        }
        Log.Info(Tag, $"{Name} wears outfit {suit}: {worn} piece(s), {missing} missing");
        return missing > 0 ? $"Outfit {suit + 1}: {worn} piece(s) put on, {missing} not in your bags." : $"Outfit {suit + 1}: {worn} piece(s) put on.";
    }
}
