using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

internal static class Arguments
{
    /// <summary>OpenVCO names the article behind the numbers, so that a question answered late never takes another one; "" without it.</summary>
    public static string Named(ref string[] words, int count)
    {
        if (words.Length != count + 2) return "";
        string name = words[^1];
        words = words[..^1];
        return name;
    }

    public static bool Numbers(string[] words, int count, out int[] values)
    {
        values = new int[count];
        if (words.Length != count + 1) return false;
        for (int i = 0; i < count; i++)
        {
            if (!int.TryParse(words[i + 1], out values[i])) return false;
        }
        return true;
    }
}

public sealed class SelectCommand : ITextCommand
{
    private const int LeftClick = 0;
    private const int RightClick = 2;

    public IEnumerable<string> Names => ["Select"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (!Arguments.Numbers(words, 3, out int[] values)) return false;
        (int view, int how, int index) = (values[0], values[1], values[2]);
        // Ship provisions are passive. Ignore direct use from old shortcuts and clients.
        // A bag or ship chest stowed there is used like one in the bag.
        if (view == ViewId.ShipArticle && how == RightClick)
        {
            if (!session.TryFitMermaid(view, index)) session.TryUseSlotUnlock(view, index);
            return true;
        }
        if (session.OnTradeSelect(view, how, index) || session.OnStallSelect(view, how, index)) return true;
        if (session.OnWarehouseSelect(view, how, index)) return true;
        if (session.OnAuctionSelect(view, how, index)) return true;
        if (session.OnSpoilsSelect(view, how, index)) return true;

        if (how == RightClick)
        {
            if (session.FitShipArm(view, index)) return true;
            if (session.MoveGear(view, index)) return true;
            if (session.TakeFromCabin(view, index)) return true;
            return view == ViewId.BagItems && session.UseItem(index);
        }
        if (how != LeftClick) return false;
        if (session.AskShipyard(view, index)) return true;
        if (view == Protocol.Packets.SeaPackets.AmmunitionView)
        {
            session.SelectAmmunition(index);
            return true;
        }

        if (session.AskToBuy(view, index)) return true;
        if (session.TryBagStack(view, index, out var item))
        {
            session.SetHand(session.Hand == null ? item.Clone() : null, view, index);
            return true;
        }
        session.SetHand(null);
        return true;
    }
}

public sealed class SellCommand : ITextCommand
{
    public IEnumerable<string> Names => ["Sell"];

    public bool Execute(ClientSession session, string[] words)
    {
        string named = Arguments.Named(ref words, 4);
        if (!Arguments.Numbers(words, 4, out int[] values)) return false;
        if (named.Length > 0 && !session.StandsInBag(values[1], values[2], named)) return true;
        if (values[0] == ViewId.Booth)
        {
            session.SellToStall(values[1], values[2], values[3]);
            return true;
        }
        session.SellToShop(values[0], values[1], values[2], values[3]);
        return true;
    }
}

public sealed class BuyCommand : ITextCommand
{
    public IEnumerable<string> Names => ["Buy"];

    public bool Execute(ClientSession session, string[] words)
    {
        string named = Arguments.Named(ref words, 3);
        if (!Arguments.Numbers(words, 3, out int[] values)) return false;
        if (named.Length > 0 && !session.StandsOnShelf(values[0], values[1], named)) return true;
        if (values[0] == ViewId.Booth)
        {
            session.BuyFromStall(values[1], values[2]);
            return true;
        }
        if (session.ShipyardBuy(values[0], values[1], values[2])) return true;
        session.BuyFromShop(values[0], values[1], values[2]);
        return true;
    }
}

public sealed class RemoveItemCommand : ITextCommand
{
    public IEnumerable<string> Names => ["RemoveItem"];

    public bool Execute(ClientSession session, string[] words)
    {
        // OpenVCO names the amount and the article too, so that a question answered late never destroys something else
        if (words.Length == 5 && int.TryParse(words[1], out int view) && int.TryParse(words[2], out int slot) && int.TryParse(words[3], out int amount))
        {
            session.Destroy(view, slot, amount, words[4]);
            return true;
        }
        if (!Arguments.Numbers(words, 2, out int[] values)) return false;
        session.ThrowAway(values[1], values[0]);
        return true;
    }
}

/// <summary>OpenVCO: "DropItem view slot amount article", an article put on the ground (ClientSession.GroundItems).</summary>
public sealed class DropItemCommand : ITextCommand
{
    public IEnumerable<string> Names => ["DropItem"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length != 5 || !int.TryParse(words[1], out int view) || !int.TryParse(words[2], out int slot) || !int.TryParse(words[3], out int amount)) return false;
        session.DropItem(view, slot, amount, words[4]);
        return true;
    }
}

public sealed class ShortcutCommands : ITextCommand
{
    public IEnumerable<string> Names => ["HandToShortcut", "AddShortcut", "MoveShortcut", "RemoveShortcut", "ShortcutPage"];

    public bool Execute(ClientSession session, string[] words)
    {
        switch (words[0])
        {
            case "ShortcutPage":
                // the 0.70 bar has four pages (0..3), empty ones included (Soldier96 rc8 SKILL-06)
                // each of the land and sea bars keeps its own page (ClientSession.Hotbar)
                if (words.Length == 2 && int.TryParse(words[1], out int page)) session.SetShortcutPage(page);
                return true;
            case "HandToShortcut" when words.Length == 2 && int.TryParse(words[1], out int slot):
                if (session.Hand != null)
                {
                    string held = session.Hand.Name;
                    session.SetHand(null);
                    session.SetShortcut(slot, ViewId.BagItems, held);
                }
                return true;
            case "AddShortcut" when words.Length >= 4 && int.TryParse(words[1], out int slot) && int.TryParse(words[2], out int kind):
            {
                string name = string.Join(' ', words.Skip(3));
                // a passive special skill works without being used: it has no place on the bar (Soldier96 rc6 SKILL-02)
                if (ClientSession.IsPassiveStunt(name))
                {
                    session.SystemMessage("That special skill is passive: it works without being used, so it cannot go on the shortcut bar.");
                    return true;
                }
                session.SetShortcut(slot, kind, name);
                return true;
            }
            case "MoveShortcut" when words.Length == 3 && int.TryParse(words[1], out int from) && int.TryParse(words[2], out int to):
                session.MoveShortcut(from, to);
                return true;
            case "RemoveShortcut" when words.Length == 2 && int.TryParse(words[1], out int row):
                List<int> keys = session.ShownShortcuts.Keys.Order().ToList();
                if (row >= 0 && row < keys.Count) session.ShownShortcuts.Remove(keys[row]);
                session.SendShortcuts();
                return true;
            default:
                return false;
        }
    }
}

/// <summary>MoveShipItem &lt;fromView&gt; &lt;index&gt; &lt;toView&gt;: an article between the bag (views 1..3, 0 = wherever it belongs) and
/// the ship's Equip / Article pages (views 6 / 7) - the Ship Property window's drag and right-click (Soldier96 rc6 SHIP-03).</summary>
public sealed class MoveShipItemCommand : ITextCommand
{
    public IEnumerable<string> Names => ["MoveShipItem"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (!Arguments.Numbers(words, 3, out int[] values)) return false;
        return session.MoveShipItem(values[0], values[1], values[2]);
    }
}

/// <summary>MoveBagItem &lt;view&gt; &lt;from&gt; &lt;to&gt; &lt;article&gt;: an article to another slot of its page (bag tabs 1..3, ship pages
/// 6 / 7); the article's key guards against a request that comes too late (ClientSession.BagMoves).</summary>
public sealed class MoveBagItemCommand : ITextCommand
{
    public IEnumerable<string> Names => ["MoveBagItem"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 5 || !Arguments.Numbers(words[..4], 3, out int[] values)) return false;
        session.MoveBagItem(values[0], values[1], values[2], string.Join(' ', words.Skip(4)));
        return true;
    }
}

/// <summary>FitShipCell &lt;view&gt; &lt;index&gt; &lt;cell&gt; &lt;article&gt;: an article dropped on a cell of the ship window (view 10), from a bag or
/// ship page or from another of its cells (ClientSession.AuxiliaryCells).</summary>
public sealed class FitShipCellCommand : ITextCommand
{
    public IEnumerable<string> Names => ["FitShipCell"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length != 5 || !Arguments.Numbers(words[..4], 3, out int[] values)) return false;
        session.FitShipCell(values[0], values[1], values[2], words[4]);
        return true;
    }
}

/// <summary>Cursor commands: HandTo a (wear the held article; i/A/I are not supported) and Chuck (drop the held article back).</summary>
public sealed class HandToCommand : ITextCommand
{
    public IEnumerable<string> Names => ["HandTo", "Chuck"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words[0] == "Chuck")
        {
            session.SetHand(null);
            return true;
        }
        if (words.Length < 2 || words[1] != "a") return false;
        if (!session.WearHeld()) session.SystemMessage("Pick up the article you want to wear first.");
        return true;
    }
}
