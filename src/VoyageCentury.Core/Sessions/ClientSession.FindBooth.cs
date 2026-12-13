using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The 0.70 booth finder dlgFindBooth [RE of UILogic_Main 0.70]: "FindSellItem &lt;goods name&gt;" (Sale enquiry: stalls that sell
/// it) and "FindBuyItem &lt;goods name&gt;" (Purchase enquiry: stalls that buy it), "FindSellItemPrev/Next" and
/// "FindBuyItemPrev/Next" page. The window's gridGoods (7 rows) binds item view 33 [RE: the grid is bound with 0x21]; each
/// item carries Name, Photo, Amount, AmountStall, ShowPrice, StallPlayerName, StallPlayerPosX, StallPlayerPosZ.
/// Search over every open stall of the world (own scene first) [server], partial and case-insensitive on the article name.
/// The original client sends the word even with an empty name box [RE: UILogic_Main 0x100eac10 has no empty check]; an
/// empty name lists every article of every open stall [server: what the original server answered is not known].
/// </summary>
public sealed partial class ClientSession
{
    public const int FindBoothView = 33;
    public const int FindBoothRows = 7;

    private string _findBoothName = "";
    private bool _findBoothBuying;
    private bool _findBoothAsked;
    private int _findBoothPage;

    public string FindBooth(string word, string[] args)
    {
        bool buying = word.StartsWith("FindBuyItem", StringComparison.Ordinal);
        if (word.EndsWith("Prev", StringComparison.Ordinal) || word.EndsWith("Next", StringComparison.Ordinal))
        {
            if (!_findBoothAsked || buying != _findBoothBuying) return "Enter the name of an article first.";
            _findBoothPage = Math.Max(0, _findBoothPage + (word.EndsWith("Next", StringComparison.Ordinal) ? 1 : -1));
        }
        else
        {
            _findBoothName = string.Join(' ', args).Replace('\u0003', ' ').Trim();
            _findBoothBuying = buying;
            _findBoothPage = 0;
            _findBoothAsked = true;
        }
        var found = FindStallEntries(_findBoothName, buying);
        int pages = Math.Max(1, (found.Count + FindBoothRows - 1) / FindBoothRows);
        _findBoothPage = Math.Min(_findBoothPage, pages - 1);
        Send(ViewPackets.Delete(FindBoothView), "(booth finder cleared)");
        Send(ViewPackets.Create(FindBoothView, FindBoothRows), "(booth finder view)");
        int row = 1;
        foreach ((ClientSession owner, StallEntry entry, float x, float z) in found.Skip(_findBoothPage * FindBoothRows).Take(FindBoothRows))
        {
            PropertyBag bag = ItemProperties(new ItemStack { Name = entry.Name, Photo = entry.Photo, Amount = entry.Amount }, row, entry.Price);
            bag["AmountStall"] = entry.Done;
            bag["StallPlayerName"] = owner.Name;
            bag["StallPlayerPosX"] = (int)MathF.Round(x);
            bag["StallPlayerPosZ"] = (int)MathF.Round(z);
            // [server] the scene of the stall, so a row click can travel there (the original's row click only walks the
            // current scene; this server searches the whole world)
            if (PropertyTable.Has("StallPlayerScene")) bag["StallPlayerScene"] = owner.Scene;
            Send(ViewPackets.AddItem(FindBoothView, row, bag), "(booth finder row)");
            row++;
        }
        if (found.Count == 0)
            return _findBoothName.Length == 0 ? $"No stall is open{(buying ? " to buy" : "")}." : $"No open stall {(buying ? "buys" : "sells")} {_findBoothName}.";
        return IsV070 ? "" : string.Join("; ", found.Skip(_findBoothPage * FindBoothRows).Take(FindBoothRows)
            .Select(f => $"{f.Owner.Name}: {f.Entry.Remaining} x {Context.Data.NameOf(f.Entry.Name)} at {f.Entry.Price} ({Context.Data.NameOf(Context.Data.CityKeyOf(f.Owner.Scene))} {f.X:F0},{f.Z:F0})"));
    }

    private List<(ClientSession Owner, StallEntry Entry, float X, float Z)> FindStallEntries(string name, bool buying)
    {
        string wanted = name.ToLowerInvariant();
        var found = new List<(ClientSession, StallEntry, float, float)>();
        foreach (ClientSession owner in Context.World.Sessions.Where(s => s.InWorld && s.StallOpen).OrderBy(s => s.Scene == Scene ? 0 : 1).ThenBy(s => s.Name, StringComparer.Ordinal))
        {
            (float x, float z) = owner.Mover?.Now() ?? (0f, 0f);
            foreach (StallEntry entry in owner._stall.OrderBy(p => p.Key).Select(p => p.Value))
            {
                if (entry.Buying != buying || entry.Remaining <= 0) continue;
                string article = Context.Data.NameOf(entry.Name);
                if (article.Contains(wanted, StringComparison.OrdinalIgnoreCase) || entry.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                    found.Add((owner, entry, x, z));
            }
        }
        return found;
    }
}
