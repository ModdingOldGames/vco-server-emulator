using System.Globalization;
using System.Text;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// The OpenVCO Market Prices window and the tooltips' market price line (OpenVCO addition, docs/protocol.md "Market prices",
/// docs/market-prices.md). Client words:
/// "MarketPrices Item &lt;item key&gt; &lt;1|7|30&gt;" answers the script "MarketPrices ..." (chart, current offers, NPC prices);
/// "MarketPrices Search &lt;text&gt;" answers "MarketItems &lt;count&gt; (&lt;key&gt; &lt;tok name&gt;)..." (name suggestions);
/// "MarketPrices Quote &lt;key&gt;..." (up to 24 keys) answers "MarketQuote (&lt;key&gt; &lt;price&gt; &lt;trades 24 h&gt; &lt;seen 0|1&gt; &lt;markup&gt;
/// &lt;tok quality&gt;)..."; a key is an article, or "&lt;item&gt;~&lt;AddAT&gt;.&lt;AddDF&gt;.&lt;DFG&gt;.&lt;DFGMax&gt;" for one copy as its tooltip shows it
/// (ItemQuality.FromShown): price is then the article's market price, markup the copy's bonus / wear markup, quality its words
/// ("-" for a plain copy).
/// </summary>
public sealed class MarketCommands : ITextCommand
{
    public const int MostQuotes = 24;

    public IEnumerable<string> Names => ["MarketPrices"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return false;
        MarketLedger ledger = MarketLedger.Of(session.Context);
        switch (words[1])
        {
            case "Item" when words.Length >= 3:
            {
                int days = words.Length > 3 && int.TryParse(words[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int d) ? d : 7;
                MarketQuote quote = ledger.Query(words[2], days);
                session.Send(ChatPackets.Script(0, ledger.Script(quote)), "(market prices)");
                return true;
            }
            case "Search":
            {
                string text = TypedText.Of(words.Skip(2));
                List<(string Item, string Name)> found = ledger.Search(text, shown: session.English ? null : session.ArticleShown);
                var reply = new StringBuilder("MarketItems ").Append(found.Count);
                foreach ((string item, string name) in found) reply.Append(' ').Append(UiPackets.Token(item)).Append(' ').Append(UiPackets.Token(name));
                session.Send(ChatPackets.Script(0, reply.ToString()), "(market search)");
                return true;
            }
            case "Quote":
            {
                var reply = new StringBuilder("MarketQuote");
                foreach (string item in words.Skip(2).Distinct().Take(MostQuotes))
                {
                    (long price, int trades, bool seen, long markup, string label) = ledger.Quote(item);
                    reply.Append(' ').Append(UiPackets.Token(item)).Append(' ').Append(price.ToString(CultureInfo.InvariantCulture))
                        .Append(' ').Append(trades.ToString(CultureInfo.InvariantCulture)).Append(seen ? " 1" : " 0")
                        .Append(' ').Append(markup.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(UiPackets.Token(label.Length > 0 ? label : "-"));
                }
                session.Send(ChatPackets.Script(0, reply.ToString()), "(market quote)");
                return true;
            }
            default:
                return false;
        }
    }
}
