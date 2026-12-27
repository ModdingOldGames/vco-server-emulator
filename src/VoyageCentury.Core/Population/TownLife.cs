using System.Globalization;
using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// What the ambient townsfolk of a port say (OpenVCO addition, not in 0.70; docs/city-life.md). The client draws the crowd
/// itself (a cosmetic simulation, like the 0.70 login harbour's [NPCn] walkers) and asks the server once per scene for
/// lines: "TownLife Gossip" answers "TownGossip &lt;culture&gt; &lt;place&gt; &lt;count&gt; (&lt;kind&gt; &lt;tok line&gt;)...". Kinds: "gossip" (about real
/// bots and players: their histories, trades, discoveries, sunk ships), "you" (the asker's own deeds), "market" (recent
/// trades in this port), and the hand-written "common", "dock", "tavern", "night", "drunk", "child",
/// "rain", "watch", "smoke" and "culture" lines of data/game/town-chatter.json.
/// </summary>
public static class TownLife
{
    public sealed class Chatter
    {
        public Dictionary<string, List<string>> Cities { get; set; } = [];

        /// <summary>The culture key of a city by its English name ("Athens", "Athens City"); "" for none.</summary>
        public string CultureOf(string city)
            => city.Length == 0 ? "" : Cities.FirstOrDefault(c => c.Value.Any(name => city.StartsWith(name, StringComparison.OrdinalIgnoreCase))).Key ?? "";
        public List<string> Common { get; set; } = [];
        public List<string> Dock { get; set; } = [];
        public List<string> Tavern { get; set; } = [];
        public List<string> Night { get; set; } = [];
        /// <summary>Lines the client gives to one kind of person or weather only (docs/city-life.md "Day and night").</summary>
        public List<string> Drunk { get; set; } = [];
        public List<string> Child { get; set; } = [];
        public List<string> Rain { get; set; } = [];
        public List<string> Watch { get; set; } = [];
        public Dictionary<string, List<string>> Cultures { get; set; } = [];
        /// <summary>What a man with a pipe says, by part of the world (<see cref="SmokeOf"/>).</summary>
        public Dictionary<string, List<string>> Smoke { get; set; } = [];
    }

    /// <summary>At most this many gossip lines about bots and players per answer.</summary>
    public const int MostGossip = 8;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerContext, Chatter> Loaded = new();

    public static Chatter ChatterOf(ServerContext context) => Loaded.GetValue(context, c => Load(c.Settings.Resolve(Path.Combine("data", "game", "town-chatter.json"))));

    public static Chatter Load(string path)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<Chatter>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? new Chatter();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new Chatter();
    }

    /// <summary>English city name of a scene ("Athens"), or "".</summary>
    public static string CityOf(ServerContext context, int scene)
    {
        string key = context.Data.CityKeyOf(scene);
        if (key.Length > 0) return context.Data.NameOf(key);
        // a block the city table leaves out (Beijing 1058xxx): the name of its city scene
        if (scene < 1000000 || scene >= 2000000) return "";
        string named = context.Data.SceneNameKeyOf(scene / 1000 * 1000 + 1);
        return named.Length == 0 ? "" : context.Data.NameOf(named);
    }

    /// <summary>The culture key (town-chatter.json Cities) of a scene's city: "north", "ottoman", "japan"...; "" for none.</summary>
    public static string CultureOf(ServerContext context, int scene)
    {
        return ChatterOf(context).CultureOf(CityOf(context, scene));
    }

    /// <summary>The model of the night watch among the townsfolk: the soldier who guards this city (CityGuards, GuardLooks), so the watch
    /// never wears another town's coat; in a town without guards the soldier of its culture, 0 where there is none.</summary>
    public static int WatchOf(ServerContext context, int scene)
    {
        var guards = context.Data.Monsters.Values.Where(m => m.Guard && m.Scene / 1000 == scene / 1000).GroupBy(m => m.Model)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
        if (guards != null) return guards.Key;
        return context.Data.Rules.Pvp.GuardModelByCulture.GetValueOrDefault(CultureOf(context, scene));
    }

    // A city's map number is not a reliable class. Salinas ends in 003
    // and Las Palmas has a named tavern with seats but no keeper mark.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerContext, Dictionary<int, string>> Places = new();

    private static Dictionary<int, string> TownPlaces(ServerContext context)
    {
        var result = new Dictionary<int, string>();
        foreach (var scene in GeneratedContent.SceneSummaries(context.Settings).Values)
        {
            if (scene.Kind == "interior" && scene.Name.Contains("Tavern", StringComparison.OrdinalIgnoreCase))
                result[scene.Id] = "tavern";
            else if (scene.Kind == "city" || scene.Kind == "dock")
                result[scene.Id] = scene.Kind;
        }
        return result;
    }

    /// <summary>What kind of place a scene is for the crowd: "city", "dock", "suburb", "tavern", "interior", "wild" or "sea".
    /// "wild": a scene numbered like a city or dock that is no settled town (Lemnos Isle 1507001 and the other islands, a
    /// city scene with no service NPCs clear of its monsters): no townsfolk there (owner decision 2026-12-21, docs/city-life.md
    /// "Settled ground").</summary>
    public static string PlaceOf(ServerContext context, int scene, bool atSea)
    {
        string place = Place(context, scene, atSea);
        return place is "city" or "dock" && !Settled(context, scene) ? "wild" : place;
    }

    /// <summary>NPCs a city or dock scene needs clear of every monster zone to be a settled town (SettledGround).</summary>
    public const int SettledNpcs = SettledGround.Npcs;

    /// <summary>Whether a city- or dock-numbered scene is a settled town (SettledGround, cached per loaded data). Townsfolk then keep
    /// out of its monster zones (TownLife Zones, client TownLife).</summary>
    public static bool Settled(ServerContext context, int scene)
    {
        Dictionary<int, bool> known = SettledCache.GetValue(context, _ => []);
        lock (known)
        {
            if (!known.TryGetValue(scene, out bool settled))
                known[scene] = settled = SettledGround.IsTown(context.Settings, scene, context.Data.Npcs.Values, [.. MonsterZones.Of(context.Data, scene)]);
            return settled;
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ServerContext, Dictionary<int, bool>> SettledCache = new();

    private static string Place(ServerContext context, int scene, bool atSea)
    {
        if (atSea) return "sea";
        if (scene < 1000000 || scene >= 2000000) return "sea";
        if (Places.GetValue(context, TownPlaces).TryGetValue(scene, out var place)) return place;
        switch (scene % 1000)
        {
            case 1: return "city";
            case 2: return "dock";
            case 3: return "suburb";
        }
        string key = context.Data.SceneNameKeyOf(scene);
        string name = key.Length > 0 ? context.Data.NameOf(key) : "";
        if (name.Contains("Tavern", StringComparison.OrdinalIgnoreCase)) return "tavern";
        // the Asian and Ottoman taverns (Istanbul 1026004, Edo 1056004 ...) are named after their city: a Tavern Keeper makes one
        return context.Data.Npcs.Values.Any(npc => npc.Scene == scene && npc.Event.Length == 0
            && npc.Name.Equals("Tavern Keeper", StringComparison.OrdinalIgnoreCase)) ? "tavern" : "interior";
    }

    /// <summary>The lines for a player standing in a scene (kind, text), gossip first.</summary>
    public static List<(string Kind, string Text)> Lines(ClientSession asker, Random? random = null)
    {
        ServerContext context = asker.Context;
        random ??= new Random(HashCode.Combine(asker.Name, GameClock.UtcNow.Ticks));
        var lines = new List<(string, string)>();
        int scene = asker.Scene;
        string city = CityOf(context, scene);
        string culture = CultureOf(context, scene);
        lines.AddRange(Gossip(context, asker.Name, city, random).Select(t => ("gossip", t)));
        lines.AddRange(Deeds(asker, random).Select(t => ("you", t)));
        lines.AddRange(Market(context, scene, random).Select(t => ("market", t)));
        Chatter chatter = ChatterOf(context);
        string Fill(string s) => s.Replace("{player}", asker.Name, StringComparison.Ordinal);
        lines.AddRange(chatter.Common.Select(s => ("common", Fill(s))));
        lines.AddRange(chatter.Dock.Select(s => ("dock", Fill(s))));
        lines.AddRange(chatter.Tavern.Select(s => ("tavern", Fill(s))));
        lines.AddRange(chatter.Night.Select(s => ("night", Fill(s))));
        lines.AddRange(chatter.Drunk.Select(s => ("drunk", Fill(s))));
        lines.AddRange(chatter.Child.Select(s => ("child", Fill(s))));
        lines.AddRange(chatter.Rain.Select(s => ("rain", Fill(s))));
        lines.AddRange(chatter.Watch.Select(s => ("watch", Fill(s))));
        if (chatter.Smoke.TryGetValue(SmokeOf(culture), out List<string>? pipe)) lines.AddRange(pipe.Select(s => ("smoke", Fill(s))));
        if (culture.Length > 0 && chatter.Cultures.TryGetValue(culture, out List<string>? own)) lines.AddRange(own.Select(s => ("culture", Fill(s))));
        return lines;
    }

    /// <summary>The part of the world whose pipe lines a culture has (town-chatter.json Smoke).</summary>
    public static string SmokeOf(string culture) => culture switch
    {
        "ottoman" or "maghreb" or "arabia" => "levant",
        "china" or "korea" or "japan" => "east",
        "africa" or "india" or "southeast" => culture,
        _ => "europe",
    };

    private static readonly string[] HeardOpeners = ["They say ", "I heard ", "Word on the quay: ", "Folk say ", "A sailor told me "];

    /// <summary>Lines about bots (from their histories, BotStories) and other players online, those of this city first.</summary>
    public static List<string> Gossip(ServerContext context, string asker, string city, Random random)
    {
        var lines = new List<string>();
        BotPopulation? population = BotPopulation.Find(context);
        if (population != null)
        {
            List<PopulationBot> bots;
            lock (context.World.Sync) bots = population.Bots.Where(b => !b.Ephemeral && b.History.Count > 0).ToList();
            lines.AddRange(FromBots(bots, city, random));
        }
        // other players: someone who sank ships or made discoveries
        List<ClientSession> online;
        lock (context.World.Sync) online = context.World.Sessions.Where(s => s.InWorld && !s.IsBot && !s.Name.Equals(asker, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (ClientSession other in online.OrderBy(_ => random.Next()).Take(2))
        {
            string? line = other.Character.ShipsSunk > 0 ? $"{other.Name} has sunk {other.Character.ShipsSunk} ships, they say. Keep clear of that one."
                : other.Character.Discoveries.Count > 0 ? $"{other.Name} has found {other.Character.Discoveries.Count} wonders of the world. A true explorer."
                : null;
            if (line != null) lines.Add(line);
        }
        return lines;
    }

    /// <summary>Hearsay about bots from their histories (BotStories), bots of this city first; at most MostGossip - 2 lines.</summary>
    public static List<string> FromBots(IEnumerable<PopulationBot> bots, string city, Random random)
    {
        var lines = new List<string>();
        IEnumerable<PopulationBot> order = bots.OrderBy(b => city.Length > 0 && b.HomePort.Equals(city, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(_ => random.Next());
        foreach (PopulationBot bot in order)
        {
            List<string> stories;
            try { stories = BotStories.From(bot); }
            catch (Exception e) when (e is FormatException or OverflowException or ArgumentException) { continue; }
            if (stories.Count == 0) continue;
            string story = stories[random.Next(stories.Count)];
            int bar = story.IndexOf('|');
            string text = bar >= 0 ? story[(bar + 1)..] : story;
            lines.Add(Third(bot.Name, text, random));
            if (lines.Count >= MostGossip - 2) break;
        }
        return lines;
    }

    /// <summary>A first-person story turned into hearsay: "sold 40 silk in Venice" -&gt; "They say Aldo sold 40 silk in Venice."</summary>
    public static string Third(string name, string story, Random random)
    {
        string text = story.Trim().TrimEnd('.');
        text = text.Replace(" my ", " his ", StringComparison.Ordinal).Replace("lost my ", "lost his ", StringComparison.Ordinal);
        if (text.StartsWith("got ", StringComparison.Ordinal)) text = text[4..];
        string opener = HeardOpeners[random.Next(HeardOpeners.Length)];
        return opener + name + " " + text + ".";
    }

    /// <summary>The asker's own deeds as the town sees them.</summary>
    public static List<string> Deeds(ClientSession asker, Random random)
    {
        var lines = new List<string>();
        var c = asker.Character;
        if (c.ShipsSunk > 0) lines.Add($"You're {asker.Name}, who sank {c.ShipsSunk} ships? The whole quay talks of it.");
        if (c.Discoveries.Count > 0) lines.Add($"{asker.Name} the explorer! {c.Discoveries.Count} discoveries, they say.");
        if (c.Reputation >= 1000) lines.Add($"Your name is known here, {asker.Name}. Good things, mostly.");
        else if (c.Reputation < 50) lines.Add("New in port? Keep your wits about you.");
        return lines;
    }

    /// <summary>Recent trades in this port (stalls, buy stalls).</summary>
    public static List<string> Market(ServerContext context, int scene, Random random)
    {
        var lines = new List<string>();
        MarketLedger ledger = MarketLedger.Of(context);
        long since = GameClock.UnixSeconds - 3 * 86400;
        List<MarketTrade> trades;
        GameplayData gameplay = GameplayData.For(context.Settings);
        lock (context.World.Sync) trades = ledger.Trades.Where(t => t.At >= since && gameplay.SamePort(t.Scene, scene) && t.Unit > 0).ToList();
        foreach (MarketTrade t in trades.OrderBy(_ => random.Next()).Take(2))
        {
            string item = context.Data.NameOf(t.Item);
            if (item.StartsWith("IDName", StringComparison.Ordinal)) continue;
            lines.Add($"{t.Buyer} paid {t.Unit.ToString(CultureInfo.InvariantCulture)} silver a piece for {item} here.");
        }
        return lines;
    }
}
