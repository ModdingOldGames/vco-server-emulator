using System;

namespace OpenVCO.Bots.Knowledge
{
    /// <summary>How a bot trades (OpenVCO market model, docs/market-prices.md): drawn once from the bot's seed.</summary>
    public enum TraderKind
    {
        /// <summary>Asks around the market price, undercuts at a middling pace.</summary>
        Balanced,
        /// <summary>Asks well over the market price and comes down slowly; chases profit when choosing work.</summary>
        Greedy,
        /// <summary>Asks a little over the market price, bids low, never chases a price spike.</summary>
        Cautious,
        /// <summary>Asks under the market price and undercuts fast: wants the silver now.</summary>
        QuickSeller,
    }

    /// <summary>
    /// The hard pricing rules every bot obeys, and the per-personality factors around the market price (docs/market-prices.md).
    /// Pure functions: the server (abstract bots, VoyageCentury.Core.Economy) and the headless full bots (stalls, booths,
    /// auction) share them. Numbers marked [estimate] are OpenVCO choices, not 0.70 data.
    /// </summary>
    public static class MarketPriceRules
    {
        /// <summary>
        /// [estimate] Convenience premium: the most a bot asks over the NPC shop's selling price for an article an NPC shop
        /// sells (and the most a bot pays for one): 20 %, what a buyer pays for not walking to the merchant. No 0.70 source
        /// gives a number: an OpenVCO choice inside the 15-25 % range the design asked for.
        /// </summary>
        public const double ConveniencePremium = 0.20;

        /// <summary>
        /// [estimate] Gatherable premium: the most a bot asks or pays for a gatherable (ore, logs, smelted metal, timber, fish,
        /// plants) over its reference value (the 0.70 base price): +100 %, so the cap is twice the base price. A shortage may
        /// push the price up to that and no further, so a newbie smith is never priced out by a bot. The market price itself
        /// is held under it too. The merchants that sell gatherables (2026-12-17) charge the BBO live NPC price, 20-50 x the
        /// base, so the cap also keeps every bot well under the merchant.
        /// </summary>
        public const double GatherablePremium = 1.0;

        /// <summary>The most a bot asks or pays for a gatherable of base price <paramref name="reference"/>: twice the base, and
        /// at least one silver under the merchant's price <paramref name="npcSell"/> when a merchant sells it (0 = none).</summary>
        public static long GatherableCap(long reference, long npcSell = 0)
        {
            long cap = (long)Math.Floor(Math.Max(1, reference) * (1 + GatherablePremium));
            return npcSell > 1 ? Math.Min(cap, npcSell - 1) : cap;
        }

        /// <summary>[estimate] Undercut per 6 hours a listing stays unsold, by personality (fraction of the market price).</summary>
        public const double MaxUndercut = 0.40;

        /// <summary>What an NPC shop pays for an article, percent of its base price: the server's EconomyRules.SellBackPercent
        /// default (50) [server rule], for the full bots that only know the base price (atlas).</summary>
        public const int NpcSellBackPercent = 50;

        /// <summary>The drawings of the command sword, falchion, battle-axe and gun, levels 1 to 10: IDName_XDJ001009 to 1048.</summary>
        public static bool IsCommandDrawing(string item)
            => item.StartsWith("IDName_XDJ", StringComparison.Ordinal) && int.TryParse(item.Substring(10), out int number) && number >= 1009 && number <= 1048;

        /// <summary>The most a bot pays for a command weapon drawing of any level: twice what a shop pays (the server's
        /// EconomyRules.CommandDrawingSellBack, 975), for the full bots that only know the base price (atlas).</summary>
        public const int CommandDrawingWorth = 1950;

        /// <summary>Whether a bot pays <paramref name="price"/> for a drawing no shop sells (captains and bosses drop them often, and
        /// their base prices reach millions): no more than a shop does, half of <paramref name="basePrice"/>, or
        /// <see cref="CommandDrawingWorth"/> when that is more; for a command weapon drawing the latter only. True for anything else.</summary>
        public static bool MayPayForDrawing(string item, string goodsType, long basePrice, long price)
            => price <= CommandDrawingWorth || (!IsCommandDrawing(item) && (goodsType != "Drawing" || price <= NpcBuyBack(basePrice)));

        /// <summary>NPC buy-back price of an article of base price <paramref name="basePrice"/>.</summary>
        public static long NpcBuyBack(long basePrice) => Math.Max(1, basePrice * NpcSellBackPercent / 100);

        /// <summary>Goods types of voyage provisions that NPC shops sell (0.70 item properties GoodsType): bots never sell them
        /// at stalls or the auction house.</summary>
        public static bool IsProvisionType(string goodsType)
            => string.Equals(goodsType, "Provision", StringComparison.Ordinal) || string.Equals(goodsType, "Ammunition", StringComparison.Ordinal);

        /// <summary>The most a bot asks or pays for an article an NPC shop sells at <paramref name="npcSell"/> (0 = no shop sells it: no cap).</summary>
        public static long PremiumCap(long npcSell) => npcSell <= 0 ? long.MaxValue : (long)Math.Floor(npcSell * (1 + ConveniencePremium));

        /// <summary>
        /// A bot's asking price made lawful: never more than the premium cap of a shop article, never less than what an NPC shop
        /// pays for it (<paramref name="npcBuyBack"/>: the bot would rather sell it to the merchant). The floor wins.
        /// </summary>
        public static long ClampAsk(long ask, long npcBuyBack, long npcSell)
        {
            if (npcSell > 0) ask = Math.Min(ask, PremiumCap(npcSell));
            return Math.Max(ask, Math.Max(1, npcBuyBack));
        }

        /// <summary>Whether a bot may pay <paramref name="price"/> for an article an NPC shop sells at <paramref name="npcSell"/>.</summary>
        public static bool MayPay(long price, long npcSell) => npcSell <= 0 || price <= PremiumCap(npcSell);

        /// <summary>The personality a seed gives (a quarter each, spread independently of the persona).</summary>
        public static TraderKind KindOf(int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 2654435761u;
                return (TraderKind)((h >> 7) % 4);
            }
        }

        /// <summary>[estimate] Ask over the market price for a fresh listing, <paramref name="roll"/> in 0..1 spreading the bots.</summary>
        public static double AskFactor(TraderKind kind, double roll)
        {
            switch (kind)
            {
                case TraderKind.Greedy: return 1.10 + 0.15 * roll;
                case TraderKind.Cautious: return 1.00 + 0.08 * roll;
                case TraderKind.QuickSeller: return 0.88 + 0.08 * roll;
                default: return 0.95 + 0.15 * roll;
            }
        }

        /// <summary>[estimate] Undercut per 6 hours unsold (fraction of the market price).</summary>
        public static double UndercutPerSixHours(TraderKind kind)
        {
            switch (kind)
            {
                case TraderKind.Greedy: return 0.02;
                case TraderKind.Cautious: return 0.03;
                case TraderKind.QuickSeller: return 0.06;
                default: return 0.04;
            }
        }

        /// <summary>[estimate] The most a bot that wants an article pays, as a factor of the market price.</summary>
        public static double BidFactor(TraderKind kind)
        {
            switch (kind)
            {
                case TraderKind.Greedy: return 0.95;
                case TraderKind.Cautious: return 0.90;
                case TraderKind.QuickSeller: return 1.15;
                default: return 1.05;
            }
        }

        /// <summary>
        /// A bot's asking price: the market price times its personality's factor, a little lower when it is short of silver,
        /// undercut for every 6 hours the listing has gone unsold (at most <see cref="MaxUndercut"/>), then clamped to the hard
        /// rules (<see cref="ClampAsk"/>).
        /// </summary>
        public static long Ask(double marketPrice, TraderKind kind, double roll, bool needsSilver, long ageSeconds, long npcBuyBack, long npcSell)
        {
            double factor = AskFactor(kind, roll);
            if (needsSilver) factor *= 0.94;
            double undercut = Math.Min(MaxUndercut, Math.Max(0, ageSeconds) / 21600.0 * UndercutPerSixHours(kind));
            long ask = (long)Math.Round(marketPrice * factor * (1 - undercut));
            return ClampAsk(Math.Max(1, ask), npcBuyBack, npcSell);
        }

        /// <summary>
        /// The price of a copy with a crafted bonus or wear: the lawful price of the plain article (&lt;paramref name="plainPrice"/&gt;,
        /// already within the premium cap, which applies to the base part only) times the copy's value factor (the server's
        /// ItemQuality: the bonus part has its own cap, +100 %), never under &lt;paramref name="floor"/&gt; (the NPC buy-back price
        /// for an ask: a bot still never sells under what a shop pays).
        /// </summary>
        public static long WithQuality(long plainPrice, double qualityFactor, long floor)
            => Math.Max(Math.Max(1, floor), (long)Math.Round(plainPrice * Math.Max(0, qualityFactor)));

        /// <summary>A bot's highest bid for an article it wants: the market price times its bid factor, within the premium cap.</summary>
        public static long Bid(double marketPrice, TraderKind kind, long npcSell)
        {
            long bid = (long)Math.Round(marketPrice * BidFactor(kind));
            if (npcSell > 0) bid = Math.Min(bid, PremiumCap(npcSell));
            return Math.Max(1, bid);
        }

        /// <summary>[estimate] How strongly a personality chases a profitable article when choosing work (0 = never).</summary>
        public static double ProfitDrive(TraderKind kind)
        {
            switch (kind)
            {
                case TraderKind.Greedy: return 1.0;
                case TraderKind.QuickSeller: return 0.6;
                case TraderKind.Balanced: return 0.4;
                default: return 0.0;
            }
        }
    }
}
