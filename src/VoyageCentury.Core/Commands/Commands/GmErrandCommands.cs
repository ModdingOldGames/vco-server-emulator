using System.Globalization;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// GM / QA slash commands that put population bots to work where a tester can watch them (live checks in the original
/// client, docs/bots.md "GM errands"):
/// "/botstall [n] [minutes]" - n bots (default 3) arrive around the GM in this land scene and open stalls at once (the
/// persona brain's StallBehaviour through the real protocol), kept in the world for the given minutes (default 20);
/// "/colonysiege guild &amp;lt;name&amp;gt;" - the GM founds a level-5 guild of his own at once (no supporters, no fee; the
/// declaration needs one);
/// "/colonysiege rival [guild]" - another guild gets a colony to besiege;
/// "/colonysiege start &lt;colony&gt; [minutes]" - the declared siege starts now (default 15 minutes);
/// "/colonysiege defend &lt;colony&gt; [n]" - n bots of the owning guild (default 3) guard the colony against the besiegers;
/// "/colonysiege end &lt;colony&gt;" - the siege ends now (score, plunder);
/// "/colonysiege" - the colonies and their sieges.
/// </summary>
public static class GmErrandCommands
{
    public static bool Slash(ClientSession session, string[] words)
    {
        if (words.Length == 0) return false;
        switch (words[0])
        {
            case "/botstall":
                session.SystemMessage(BotStalls(session, Number(words, 1, 3), Number(words, 2, 20)));
                return true;
            case "/colonysiege":
                string reply = ColonySiege(session, words);
                if (reply.Length > 0) session.SystemMessage(reply);
                return true;
            default:
                return false;
        }
    }

    private static int Number(string[] words, int index, int fallback)
        => words.Length > index && int.TryParse(words[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : fallback;

    private static string BotStalls(ClientSession session, int count, int minutes)
    {
        if (!session.InWorld || session.AtSea || session.Mover == null) return "/botstall: only on land.";
        BotPopulation? population = BotPopulation.Find(session.Context);
        if (population == null) return "/botstall: no population (start the server with --population N).";
        count = Math.Clamp(count, 1, 8);
        minutes = Math.Clamp(minutes, 1, 240);
        (float x, float z) = session.Mover.Now();
        float y = session.Height;
        int scene = session.Scene;
        OpenVCO.Formats.Navigation.NavGrid? grid = session.MovementGrid;
        // A loose arc in front of the GM, 4-7 m away, 2.5 m apart.
        (int, float, float, float) Place(int i)
        {
            double angle = (i - (count - 1) / 2.0) * 0.55 + Math.PI / 2;
            float r = 5f + (i % 2) * 2f;
            float px = x + (float)Math.Cos(angle) * r, pz = z + (float)Math.Sin(angle) * r;
            if (grid != null && !grid.IsWalkable(px, pz) && grid.NearestWalkable(px, pz, 8) is { } open) (px, pz) = open;
            return (scene, px, y, pz);
        }
        List<string> names = population.SummonForErrand(count, bot => session.Context.World.FindPlayer(bot.Name) == null, "StallNow", minutes, Place,
            (bot, botSession) =>
            {
                StockStall(botSession, bot.Seed);
                OpenStall(botSession);
            });
        return names.Count == 0
            ? "/botstall: no bot available."
            : $"{string.Join(", ", names)} will open stalls here for {minutes} minutes.";
    }

    /// <summary>Makes sure a stall bot has articles to sell (at least two kinds in the Item tab): consumables from the goods list.</summary>
    private static void StockStall(ClientSession session, int seed)
    {
        int kinds = session.Items.Values.Select(i => i.Name).Distinct().Count();
        if (kinds >= 2) return;
        var random = new Random(seed);
        foreach (string name in session.Context.Data.Items.Goods
                     .Where(g => g.Value.Price is >= 20 and <= 5000 && (g.Value.Heal > 0 || g.Value.Sp > 0))
                     .Select(g => g.Key).OrderBy(_ => random.Next()).ToList())
        {
            int before = session.Items.Count;
            if (session.GiveItem(name, 3 + random.Next(8)) && session.Items.Count > before) kinds++;
            if (kinds >= 3) break;
        }
    }

    /// <summary>
    /// Opens the stall on the server for a summoned bot: up to three Item-tab articles (five of each at most; never provisions)
    /// at 1.1 times their market price within the NPC floor and premium cap, through the same StallSell / StartStall path as a player. The brain only holds its post (FullBotHost
    /// "StallNow"), so the stall stays open until the bot is demoted. A live check in Athens Port showed the brain's own
    /// stall behaviour losing out to grinding and travel right after the summons, so the GM errand does not rely on it.
    /// </summary>
    private static void OpenStall(ClientSession session)
    {
        if (session.StallOpen || session.AtSea) return;
        int listed = 0;
        foreach ((int slot, Persistence.ItemStack item) in session.Items.OrderBy(pair => pair.Key).ToList())
        {
            Economy.MarketPricing pricing = Economy.MarketPricing.Of(session.Context);
            if (listed >= 3 || item.Amount <= 0 || pricing.IsProvision(item.Name)) continue;
            // the bot's own ask around the market price, within the hard rules (docs/market-prices.md)
            int price = (int)Math.Min(int.MaxValue, pricing.ClampAsk(item.Name, (long)Math.Round(Economy.MarketLedger.Of(session.Context).PriceOf(item.Name) * 1.1)));
            session.StallSell(OpenVCO.Protocol.ViewId.BagItems, slot, Math.Min(item.Amount, 5), price);
            listed++;
        }
        if (listed > 0) session.StartStall(0, session.Name + "'s wares");
    }

    private static string ColonySiege(ClientSession session, string[] words)
    {
        ColonyDirectory colonies = ColonyDirectory.Of(session.Context);
        string sub = words.Length > 1 ? words[1].ToLowerInvariant() : "";
        string Rest(int from, bool skipNumber = false)
        {
            IEnumerable<string> rest = words.Skip(from);
            if (skipNumber && words.Length > from + 1 && int.TryParse(words[^1], out _)) rest = words.Skip(from).Take(words.Length - from - 1);
            return string.Join(' ', rest);
        }
        int Trailing(int fallback) => words.Length > 3 && int.TryParse(words[^1], out int n) ? n : fallback;
        switch (sub)
        {
            case "guild":
                return GmGuild(session, Rest(2));
            case "rival":
                return colonies.GmRivalColony(session, Rest(2));
            case "start":
                return colonies.GmStartSiege(Rest(2, skipNumber: true), Trailing(15));
            case "end":
                return colonies.GmEndSiege(Rest(2));
            case "defend":
                return Defenders(session, colonies, Rest(2, skipNumber: true), Trailing(3));
            default:
                return colonies.Colonies.Count == 0
                    ? "No colonies. /colonysiege rival [guild] | start <colony> [min] | defend <colony> [n] | end <colony>"
                    : string.Join(" ", colonies.Colonies.Select(c => $"{c.Name} ({c.Guild}, level {c.Level}, fund {c.Fund}"
                        + (c.Besieger.Length > 0 ? $", besieged by {c.Besieger} {c.SiegeAttackerKills}:{c.SiegeDefenderKills}" : "") + ")."));
        }
    }

    /// <summary>"/colonysiege guild &lt;name&gt;": a level-5 guild led by the GM (QA: the siege declaration needs one).</summary>
    private static string GmGuild(ClientSession session, string name)
    {
        if (session.Guild is { } own) return $"You already lead or belong to {own.Name}.";
        if (name.Length == 0) name = session.Name + "s";
        Guild? guild = GuildDirectory.Found(session.Context, name, new GuildMember { Name = session.Name, Duty = GuildDuty.Leader }, "", 0);
        if (guild == null) return $"Could not found {name} (invalid or taken).";
        guild.Level = 5;
        session.ApplyGuild(guild, guild.Members[0]);
        GuildDirectory.RefreshLater(session, 100);
        return $"{guild.Name} founded (level 5, led by {session.Name}).";
    }

    private static string Defenders(ClientSession session, ColonyDirectory colonies, string target, int count)
    {
        ColonyRecord? colony = colonies.Find(target);
        if (colony == null) return "No such colony.";
        if (colony.Besieger.Length == 0) return $"{colony.Name} is not under siege.";
        BotPopulation? population = BotPopulation.Find(session.Context);
        if (population == null) return "/colonysiege defend: no population (start the server with --population N).";
        if (session.AtSea || session.Mover == null) return "Come ashore first.";
        Guild? owner = GuildDirectory.Find(session.Context, colony.Guild);
        Guild? besieger = GuildDirectory.Find(session.Context, colony.Besieger);
        if (owner == null || besieger == null) return "The guilds of this siege are gone.";
        var foes = new HashSet<string>(besieger.Members.Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
        (float x, float z) = session.Mover.Now();
        int scene = session.Scene;
        float y = session.Height;
        List<string> names = population.SummonForErrand(Math.Clamp(count, 1, 8),
            bot => owner.Member(bot.Name) != null && session.Context.World.FindPlayer(bot.Name) == null, "Guard", 30,
            i => (scene, x + 1.5f * (i + 1), y, z),
            (bot, botSession) =>
            {
                string refusal = colonies.Visit(botSession, colony);
                if (refusal.Length > 0) Logging.Log.Warn("Colonies", $"defender {bot.Name}: {refusal}");
            },
            foes);
        return names.Count == 0
            ? $"No bot of {owner.Name} is free to defend {colony.Name}."
            : $"{string.Join(", ", names)} of {owner.Name} come to defend {colony.Name}.";
    }
}
