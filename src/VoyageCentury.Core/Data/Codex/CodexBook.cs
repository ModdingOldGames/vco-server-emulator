using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data.Codex;

/// <summary>
/// The in-game Codex (OpenVCO addition, docs/codex.md): every guide, item, monster, NPC, place, quest, ship, skill and
/// pet this server knows, searchable, with a page each. Built once per server from the loaded game data (no 0.70 client
/// files beyond what the server reads anyway) and served to the client on request ("Codex" text command), so it works the
/// same against a remote server. What the world hides stays out: NPCs kept out of the world (npc-hidden.csv,
/// NpcPresence), quests nobody can complete (QuestCompletability), item-mall and timed articles (no-cash-shop.json), and
/// logbook articles (the discovery catalogue). Links to such things become plain text.
/// </summary>
public sealed partial class CodexBook
{
    public static readonly (string Kind, string Label)[] Kinds =
        [("guide", "Guides"), ("item", "Items"), ("monster", "Monsters"), ("npc", "NPCs"), ("scene", "Places"),
         ("quest", "Quests"), ("ship", "Ships"), ("skill", "Skills"), ("pet", "Pets")];

    private static readonly List<string> SearchRank = ["guide", "scene", "npc", "monster", "item", "ship", "pet", "skill", "quest"];

    /// <summary>Hits per kind in a search reply.</summary>
    public const int HitsPerKind = 8;

    /// <summary>Entries in one browse list.</summary>
    public const int ListMax = 400;

    public static readonly JsonSerializerOptions Wire = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // plain UTF-8 text (the client's JsonUtility reads it as is); the payload travels base64 anyway
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private sealed class Entry
    {
        public required CodexHit Hit { get; init; }
        public string Group { get; init; } = "";
        public double Order { get; init; }
        /// <summary>Lower-case name.</summary>
        public string Name { get; init; } = "";
        /// <summary>Lower-case words besides the name (place, category, guide text...).</summary>
        public string Extra { get; init; } = "";
    }

    private readonly EmulatorSettings _settings;
    private readonly GameData _data;
    private readonly Dictionary<string, Dictionary<string, Entry>> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string Kind, string Id), string> _pages = new();

    public GuideBook Guides { get; }

    // ---- construction --------------------------------------------------------------------------------------------

    private static readonly ConditionalWeakTable<ServerContext, Task<CodexBook>> Books = new();

    /// <summary>The book of a running server: built once in the background on first use (null while it is built).</summary>
    public static CodexBook? Of(ServerContext context)
    {
        Task<CodexBook> task = Books.GetValue(context, c =>
        {
            IReadOnlyList<SeaBattlefield> fields = [];
            try
            {
                SeaWorld sea = SeaWorld.Of(c);
                if (sea.BattlefieldsOn) fields = sea.Combat.Battlefields.ToList();
            }
            catch (Exception e)
            {
                Log.Warn("Codex", "battlefields not read: " + e.Message);
            }
            return Task.Run(() =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var book = new CodexBook(c.Settings, c.Data, fields);
                Log.Info("Codex", $"codex ready: {book.Count} entries, {book.Guides.Guides.Count} guide(s) in {watch.ElapsedMilliseconds} ms");
                return book;
            });
        });
        if (task.IsFaulted)
        {
            Log.Error("Codex", task.Exception!.GetBaseException());
            Books.Remove(context);
            return null;
        }
        return task.IsCompletedSuccessfully ? task.Result : null;
    }

    /// <summary>Waits for the book of a running server (tests, tools).</summary>
    public static CodexBook Wait(ServerContext context, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (Of(context) is { } book) return book;
            Thread.Sleep(20);
        }
        throw new TimeoutException("the codex was not built in time");
    }

    public CodexBook(EmulatorSettings settings, GameData data, IReadOnlyList<SeaBattlefield> battlefields, GuideBook? guides = null)
    {
        _settings = settings;
        _data = data;
        Guides = guides ?? GuideBook.For(settings);
        _quests = QuestBook.For(settings);
        _recipes = RecipeBook.For(settings);
        _gameplay = GameplayData.For(settings);
        _ships = ShipCatalog.Load(settings);
        _pets = PetCatalog.For(settings);
        _clientText = ClientText.For(settings.ResourcePath);
        _battlefields = battlefields;
        _sea = SeaContent.Load(settings);
        try { _instances = InstanceData.Load(settings, data.Scenes); }
        catch (Exception e) { Log.Warn("Codex", "instances not read: " + e.Message); }
        ReadScenes();
        ReadSkills();
        IndexItems();
        IndexMonsters();
        IndexNpcs();
        IndexScenes();
        IndexQuests();
        IndexShips();
        IndexSkills();
        IndexPets();
        IndexGuides();
        IndexSources();
        IndexShipLoot();
        IndexOtherSources();
        IndexUncataloguedItems();
    }

    public int Count => _entries.Values.Sum(kind => kind.Count);

    public int CountOf(string kind) => _entries.TryGetValue(kind, out var map) ? map.Count : 0;

    public IReadOnlyCollection<string> Ids(string kind) => _entries.TryGetValue(kind, out var map) ? map.Keys : [];

    /// <summary>Whether the entry exists (and is shown in this world).</summary>
    public bool Has(string kind, string id) => Find(kind, id) != null;

    public CodexHit? Hit(string kind, string id) => Find(kind, id)?.Hit;

    private Entry? Find(string kind, string id)
    {
        if (!_entries.TryGetValue(kind, out var map)) return null;
        if (map.TryGetValue(id, out Entry? entry)) return entry;
        // a monster link may name any spawn of the creature; a guide link may use any case
        if (kind == "monster" && int.TryParse(id, out int spawn) && _monsterGroupOf.TryGetValue(spawn, out string? group))
            return map.GetValueOrDefault(group);
        // an id that went to another person when two entries became one
        if (kind == "npc" && int.TryParse(id, out int former) && _data.FindNpc(former) is { } npc)
            return map.GetValueOrDefault(npc.Id.ToString(CultureInfo.InvariantCulture));
        if (kind is "guide" or "skill" or "pet") return map.Values.FirstOrDefault(e => e.Hit.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        return null;
    }

    private void Add(string kind, string id, string name, string sub, string group, double order, int icon = 0, string extra = "")
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(id)) return;
        if (!_entries.TryGetValue(kind, out var map)) _entries[kind] = map = new Dictionary<string, Entry>(StringComparer.Ordinal);
        if (map.ContainsKey(id)) return;
        map[id] = new Entry
        {
            Hit = new CodexHit { Kind = kind, Id = id, Name = name.Trim(), Sub = sub, Icon = icon },
            Group = group.Length > 0 ? group : "Other",
            Order = order,
            Name = Fold(name),
            Extra = Fold(group + " " + sub + " " + extra),
        };
    }

    /// <summary>Lower case without accents: "cekic" finds "Çekiç".</summary>
    private static string Fold(string text)
    {
        text = text.Replace('\u0003', ' ');
        if (System.Text.Ascii.IsValid(text)) return text.ToLowerInvariant();
        var folded = new System.Text.StringBuilder(text.Length);
        foreach (char c in text.Normalize(System.Text.NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                folded.Append(c switch { 'ı' => "i", 'ß' => "ss", 'œ' or 'Œ' => "oe", '\u00a0' => " ", _ => char.ToLowerInvariant(c).ToString() });
        return folded.ToString();
    }

    private readonly ConcurrentDictionary<string, Task<Dictionary<Entry, (string Name, string Extra)>>> _localNames = new();

    /// <summary>The names and lines of every entry in another language, for its search; null while they are made (once per
    /// language, beside the game).</summary>
    private Dictionary<Entry, (string Name, string Extra)>? LocalNames(OpenVCO.Formats.I18n.Translator text)
    {
        var task = _localNames.GetOrAdd(text.Language, _ => Task.Run(() => _entries.Values.SelectMany(m => m.Values).Distinct().ToDictionary(e => e,
            e => (Fold(Localization.CodexText.Line(e.Hit.Name, text)), Fold(Localization.CodexText.Line(e.Hit.Sub, text))))));
        if (!task.IsFaulted) return task.IsCompletedSuccessfully ? task.Result : null;
        Log.Error("Codex", task.Exception!.GetBaseException());
        return [];
    }

    /// <summary>Whether a search in the reader's language can be answered now; the first call starts its preparation.</summary>
    public bool ReadyFor(OpenVCO.Formats.I18n.Translator text) => text.IsEnglish || LocalNames(text) != null;

    // ---- names ---------------------------------------------------------------------------------------------------

    /// <summary>English text of a client string key (namelist), else the text itself.</summary>
    public string Name(string key) => string.IsNullOrEmpty(key) ? "" : _data.NameOf(key).Replace('\u0003', ' ').Trim();

    /// <summary>A canonical link "[[kind:id|label]]" (the label without the link syntax characters).</summary>
    public static string Link(string kind, string id, string label)
        => "[[" + kind + ":" + id + "|" + label.Replace("[", "(").Replace("]", ")").Replace("|", "/") + "]]";

    /// <summary>A link when the target is in the codex, else the bare label.</summary>
    public string LinkTo(string kind, string id, string? label = null)
    {
        Entry? entry = Find(kind, id);
        string text = label is { Length: > 0 } ? label : entry?.Hit.Name ?? id;
        return entry == null ? text : Link(kind, entry.Hit.Id, text);
    }

    private string ResolveLink(string kind, string id, string? label) => LinkTo(kind, id, label);

    // ---- search and lists -----------------------------------------------------------------------------------------

    /// <summary>Every entry whose name or words hold all the words of the query, best first, grouped by kind.</summary>
    /// <param name="text">The reader's language: his words are looked for in the names he sees and in the English ones.</param>
    public CodexFound Search(string query, int perKind = HitsPerKind, OpenVCO.Formats.I18n.Translator? text = null)
    {
        var local = text is { IsEnglish: false } ? LocalNames(text) : null;
        string q = Fold(query).Trim();
        string[] words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new CodexFound { Query = query };
        if (words.Length == 0) return found;
        var groups = new List<(CodexGroup Group, double Best, int Rank)>();
        foreach ((string kind, string label) in Kinds)
        {
            if (!_entries.TryGetValue(kind, out var map)) continue;
            var scored = new List<(Entry Entry, double Score)>();
            foreach (Entry e in map.Values)
            {
                double score = Score(e.Name, e.Extra, q, words);
                if (local != null && local.TryGetValue(e, out var own)) score = Math.Max(score, Score(own.Name, own.Extra, q, words));
                if (score > 0) scored.Add((e, score));
            }
            if (scored.Count == 0) continue;
            groups.Add((new CodexGroup
            {
                Kind = kind, Label = label, Total = scored.Count,
                Hits = scored.OrderByDescending(s => s.Score).ThenBy(s => s.Entry.Hit.Name.Length).ThenBy(s => s.Entry.Order)
                    .Take(perKind).Select(s => s.Entry.Hit).ToArray(),
            }, scored.Max(s => s.Score), SearchRank.IndexOf(kind)));
        }
        // the kind with the best match first; on a tie places and people before things, guides (full text) last
        found.Groups = groups.OrderByDescending(g => g.Best).ThenBy(g => g.Rank).Select(g => g.Group).ToArray();
        return found;
    }

    private static double Score(string name, string extra, string q, string[] words)
    {
        foreach (string w in words)
            if (!name.Contains(w, StringComparison.Ordinal) && !extra.Contains(w, StringComparison.Ordinal)) return 0;
        if (name == q) return 1000;
        if (name.StartsWith(q, StringComparison.Ordinal)) return 600;
        if (name.Contains(" " + q, StringComparison.Ordinal)) return 400;
        if (name.Contains(q, StringComparison.Ordinal)) return 300;
        if (words.All(w => name.Contains(w, StringComparison.Ordinal))) return 200;
        return 10 + words.Count(w => name.Contains(w, StringComparison.Ordinal)) * 20;
    }

    /// <summary>A kind's groups, and the entries of one group (the first group when none is given).</summary>
    public CodexList List(string kind, string group)
    {
        var list = new CodexList { Kind = kind, Group = group };
        if (!_entries.TryGetValue(kind, out var map)) return list;
        var groups = map.Values.GroupBy(e => e.Group).OrderBy(g => g.Min(e => e.Order)).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        list.Groups = groups.Select(g => g.Key).ToArray();
        list.Labels = list.Groups;
        list.Counts = groups.Select(g => g.Count()).ToArray();
        var chosen = groups.FirstOrDefault(g => g.Key.Equals(group, StringComparison.OrdinalIgnoreCase)) ?? groups.FirstOrDefault();
        if (chosen == null) return list;
        list.Group = chosen.Key;
        list.Hits = chosen.OrderBy(e => e.Order).ThenBy(e => e.Hit.Name, StringComparer.Ordinal).Take(ListMax).Select(e => e.Hit).ToArray();
        return list;
    }

    // ---- pages ---------------------------------------------------------------------------------------------------

    /// <summary>A page as its wire JSON (built once, then kept).</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Language, string Kind, string Id), string> _localPages = new();

    /// <summary>A page in a session's language (docs/i18n.md): guides from their translated Markdown, every other text
    /// through the session's tables. Cached per language.</summary>
    public string PageJson(string kind, string id, OpenVCO.Formats.I18n.Translator text)
    {
        if (text.IsEnglish) return PageJson(kind, id);
        Entry? entry = kind == "home" ? null : Find(kind, id);
        string key = entry?.Hit.Id ?? id;
        return _localPages.GetOrAdd((text.Language, kind, key), k => Localization.LocalizedText.Codex(
            JsonSerializer.Serialize(Page(k.Kind, k.Id, md => Localization.LocalizedText.Markdown(md, text)), Wire), text, k.Kind == "guide"));
    }

    public string PageJson(string kind, string id)
    {
        Entry? entry = kind == "home" ? null : Find(kind, id);
        string key = entry?.Hit.Id ?? id;
        return _pages.GetOrAdd((kind, key), k => JsonSerializer.Serialize(Page(k.Kind, k.Id), Wire));
    }

    public CodexPage Page(string kind, string id) => Page(kind, id, null);

    /// <param name="markdown">Turns a guide's Markdown into the reader's language (null = English).</param>
    public CodexPage Page(string kind, string id, Func<string, string>? markdown)
    {
        if (kind == "home") return Home();
        Entry? entry = Find(kind, id);
        if (entry == null) return new CodexPage { Kind = kind, Id = id, Title = "Not in this world", Missing = true,
            Blocks = [new CodexBlock { Text = "This entry does not exist here, or it is not part of this world." }] };
        var page = new CodexPage { Kind = kind, Id = entry.Hit.Id, Title = entry.Hit.Name, Sub = entry.Hit.Sub, Icon = entry.Hit.Icon };
        var blocks = new List<CodexBlock>();
        try
        {
            switch (kind)
            {
                case "guide": GuidePage(entry.Hit.Id, blocks, markdown); break;
                case "item": ItemPage(entry.Hit.Id, blocks); break;
                case "monster": MonsterPage(entry.Hit.Id, blocks); break;
                case "npc": NpcPage(int.Parse(entry.Hit.Id, CultureInfo.InvariantCulture), blocks); break;
                case "scene": ScenePage(entry.Hit.Id, blocks); break;
                case "quest": QuestPage(int.Parse(entry.Hit.Id, CultureInfo.InvariantCulture), blocks, markdown == null); break;
                case "ship": ShipPage(int.Parse(entry.Hit.Id, CultureInfo.InvariantCulture), blocks); break;
                case "skill": SkillPage(entry.Hit.Id, blocks, markdown == null); break;
                case "pet": PetPage(entry.Hit.Id, blocks); break;
            }
        }
        catch (Exception e)
        {
            Log.Error("Codex", e);
            blocks.Add(new CodexBlock { T = "quote", Text = "This page could not be built." });
        }
        page.Blocks = blocks.ToArray();
        if (Views(kind, entry.Hit.Id) is { Length: > 0 } views) page.Views = views;
        return page;
    }

    private CodexPage Home()
    {
        var blocks = new List<CodexBlock>
        {
            new() { Text = "Everything this world knows: the guides, every item, monster, character, place, quest, ship, skill and pet. Type in the search box, pick a category on the left, or start with a guide below. Blue words are links; **Go there** walks or sails you to the place." },
        };
        foreach (var category in Guides.Guides.GroupBy(g => g.Category).OrderBy(g => GuideBook.CategoryIndex(g.Key)))
        {
            blocks.Add(new CodexBlock { T = "h3", Text = category.Key });
            foreach (Guide g in category)
                blocks.Add(new CodexBlock { T = "li", Text = Link("guide", g.Id, g.Title) + (g.Summary.Length > 0 ? " - " + g.Summary : "") });
        }
        blocks.Add(new CodexBlock { T = "h3", Text = "In this world" });
        foreach ((string kind, string label) in Kinds.Skip(1))
            blocks.Add(new CodexBlock { T = "kv", Text = label, Value = CountOf(kind).ToString("#,0", CultureInfo.InvariantCulture) });
        return new CodexPage { Kind = "home", Id = "home", Title = "Codex", Sub = "The captain's reference", Blocks = blocks.ToArray() };
    }
}
