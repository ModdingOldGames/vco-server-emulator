using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The F1-F12 bar's land and sea layouts (user request and player bug report 2026-12-17).
/// <para>0.70 client [RE, UILogic_Main / wn_3dwnd C3DToolsBar]: one "Shortcut" table (Index, Kind, Name), one "ShortcutPage"
/// property and the commands "AddShortcut %d %d %s", "RemoveShortcut %d", "HandToShortcut %d", "ShortcutPage %d"; the client
/// has no land/sea notion of its own, so a land and a sea layout can only be the server sending the other table. BBO
/// (local client screenshots, Bounty Bay Online(ENG)/ScreenShot) shows exactly that: ashore F1 is the land attack (fun16
/// l_attack.tga) on page 0, at sea F1 is the sea attack (fun15 s_attack.tga) on page 2 (once page 1) for the same character,
/// with other cells, so each bar keeps its own cells and its own page.</para>
/// <list type="bullet">
/// <item>Two layouts per character (CharacterRecord.Shortcuts / SeaShortcuts, four pages of 12 each) and two pages
/// (ShortcutPage / SeaShortcutPage); the shown one swaps when the player sails off or comes ashore (EnterScene).</item>
/// <item>Defaults on an empty bar, once per character: land F1 attack, F2 rest; sea F1 attack, F11 Auto fire, F12 Pick Up
/// (BBO screenshots for F1; the 2007 beta starting profile of vco-game-server creation.json for rest and the sea functions;
/// Auto fire / Pick Up from b947cae).</item>
/// <item>A newly learned active stunt goes to the first free cell of its bar (land, sea, or both by the 0.70 scenes of the
/// stunt), never over another shortcut, the next page when a page is full; passives never; each once only, so a shortcut
/// the player removed is not put back (CharacterRecord.ShortcutsOffered).</item>
/// </list>
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Cells of one bar: four pages of F1-F12.</summary>
    public const int HotbarCells = 48;
    public const int EmoteShortcutKind = 100;

    public const string LandAttackFunction = "IDName00006817";
    public const string SeaAttackFunction = "IDName00006825";
    public const string RestFunction = "IDName00006824";

    /// <summary>
    /// "Lay mine" (OpenVCO addition, BBO-derived: BBO's Torpedo shortcut; 0.70 has the SetupTorpedo word and the mine cell
    /// but no bar action, docs/research/bbo-sea-combat-rea.md): the client sends SetupTorpedo, as a right-click on the mine
    /// cell. Sea bar only.
    /// </summary>
    public const string LayMineFunction = "LayMine";

    /// <summary>Its wanted cell on the sea bar (F10), else the first free one.</summary>
    public const int LayMineSlot = 9;

    /// <summary>
    /// "Throw" (SHIP-14, OpenVCO addition): the thrower of cell 6 (ClientSession.UseShipThrower); the client sends the word as
    /// a command, as Lay mine sends SetupTorpedo. Sea bar only; offered once when a thrower is first fitted.
    /// </summary>
    public const string ThrowerFunction = "ShipThrower";

    /// <summary>Its wanted cell on the sea bar (F9), else the first free one.</summary>
    public const int ThrowerBarSlot = 8;

    /// <summary>
    /// "Swift Stride" (ours, ClientSession.SwiftStride.cs): the client sends the word as a command. Land bar only; a new
    /// character has it in F3, an older save gets it there once if F3 is free.
    /// </summary>
    public const string SwiftStrideFunction = "SwiftStride";

    /// <summary>Its cell on the land bar (F3).</summary>
    public const int SwiftStrideSlot = 2;

    /// <summary>
    /// "Fish" (ours, ClientSession.FishHere): the Command window's At Sea action that fishes the offshore water the ship lies
    /// in; the client sends the word as a command. Sea bar only.
    /// </summary>
    public const string FishFunction = "Fish";

    /// <summary>The hotbar layout version: 1 two bars, 2 the Lay mine action offered, 3 Swift Stride offered.</summary>
    public const int HotbarLayoutVersion = 3;

    private static readonly (int Slot, int Kind, string Name)[] LandDefaults =
    [
        (0, CommandShortcutKind, LandAttackFunction),
        (1, CommandShortcutKind, RestFunction),
        (SwiftStrideSlot, CommandShortcutKind, SwiftStrideFunction),
    ];

    private static readonly (int Slot, int Kind, string Name)[] SeaDefaults =
    [
        (0, CommandShortcutKind, SeaAttackFunction),
        (LayMineSlot, CommandShortcutKind, LayMineFunction),
        (10, CommandShortcutKind, AutoCannonFunction),
        (11, CommandShortcutKind, PickUpFunction),
    ];

    /// <summary>0.70 window/fun.ini functions marked ".Sea" (the At Sea page only).</summary>
    private static readonly HashSet<string> SeaOnlyFunctions =
        ["IDName00006826", "IDName00006827", SeaAttackFunction, "IDName00006828", AutoCannonFunction, "OceanRob", "disposal", "AutoAim", LayMineFunction, ThrowerFunction, FishFunction];

    /// <summary>0.70 window/fun.ini functions with neither ".All" nor ".Sea" (the On Land page only).</summary>
    private static readonly HashSet<string> LandOnlyFunctions =
    [
        "SKILL_FOUNDRY", "SKILL_SHIPBUILDING", "SKILL_ALCHEMY", "SKILL_SEWING", "SKILL_MINING", "SKILL_LUMBER",
        RestFunction, SwiftStrideFunction, "IDName00006823", LandAttackFunction, "scan", "PortBrowser", "AutoRecover", "AutoCollect", "Blog", "War",
    ];

    /// <summary>Where a special skill works: the 0.70 UniqueSkill scenes (on land; offshore, high seas, boarding) or the work
    /// stunt's side; passives (no cooldown) on neither bar.</summary>
    public static (bool Land, bool Sea) StuntPlaces(string key)
    {
        if (WorkStuntCatalog.Find(key) is { } work) return !work.Active ? (false, false) : (!work.Sea, work.Sea);
        UniqueSkillDefinition? definition = UniqueSkillCatalog.FirstOrDefault(candidate => candidate.Key == key);
        if (definition is not { Active: true }) return (false, false);
        const int sea = UniqueSkillDefinition.Offshore | UniqueSkillDefinition.HighSea | UniqueSkillDefinition.Boarding;
        bool land = (definition.Scenes & UniqueSkillDefinition.OnLand) != 0, atSea = (definition.Scenes & sea) != 0;
        // a stunt without scenes in the data counts as a land one (its Command window grid)
        return !land && !atSea ? (true, false) : (land, atSea);
    }

    private static bool IsStunt(string key) => UniqueSkillCatalog.Any(definition => definition.Key == key) || WorkStuntCatalog.Find(key) != null;

    /// <summary>Which bar a shortcut belongs on: stunts by their scenes, Command window functions by fun.ini, emotes ashore
    /// only, items, pets and everything else on both.</summary>
    public static (bool Land, bool Sea) ShortcutPlaces(int kind, string name)
    {
        if (IsStunt(name)) return StuntPlaces(name);
        if (kind == CommandShortcutKind)
            return SeaOnlyFunctions.Contains(name) ? (false, true) : LandOnlyFunctions.Contains(name) ? (true, false) : (true, true);
        if (kind == EmoteShortcutKind) return (true, false);
        return (true, true);
    }

    private static string OfferTag(bool sea, string name) => (sea ? "S:" : "L:") + name;

    /// <summary>Puts a shortcut in its wanted cell if free, else the first free cell (page by page); never over another and
    /// never twice. False when it is there already or the bar is full.</summary>
    private static bool PlaceShortcut(Dictionary<int, ShortcutEntry> bar, int kind, string name, int wanted = -1)
    {
        if (bar.Values.Any(entry => entry.Name == name && entry.Kind == kind)) return false;
        int slot = wanted >= 0 && wanted < HotbarCells && !bar.ContainsKey(wanted)
            ? wanted
            : Enumerable.Range(0, HotbarCells).FirstOrDefault(cell => !bar.ContainsKey(cell), -1);
        if (slot < 0) return false;
        bar[slot] = new ShortcutEntry { Kind = kind, Name = name };
        return true;
    }

    /// <summary>
    /// Brings an older save to two bars (once, at login): entries for one side only move to that side's bar, those for both
    /// are kept ashore and copied to sea; an empty land bar and the new sea bar get their default actions, and learned active
    /// stunts go onto a bar that was empty or new. On a bar the player had set up the learned stunts count as offered
    /// already: a stunt he took off before is not put back.
    /// </summary>
    public void EnsureHotbars()
    {
        CharacterRecord c = Character;
        if (c.HotbarVersion >= 1)
        {
            c.SeaShortcuts ??= [];
            // SHIP-14: a thrower fitted (or moved to cell 7) before the bar knew Throw gets it once
            if (SeaWeapons.Thrower(c.ShipThrower) != null || SeaWeapons.Thrower(c.ShipHook) != null) OfferThrowerShortcut();
            if (c.HotbarVersion < HotbarLayoutVersion)
            {
                // an existing character: Lay mine goes on the sea bar now if a mine is loaded, else when one is fitted
                if (c.HotbarVersion < 2 && c.ShipMine is { Amount: > 0 }) OfferLayMineShortcut();
                // an existing character: Swift Stride goes into F3 of the land bar once, only if F3 is free
                if (c.HotbarVersion < 3 && c.ShortcutsOffered.Add(OfferTag(false, SwiftStrideFunction)) && !c.Shortcuts.ContainsKey(SwiftStrideSlot))
                    PlaceShortcut(c.Shortcuts, CommandShortcutKind, SwiftStrideFunction, SwiftStrideSlot);
                c.HotbarVersion = HotbarLayoutVersion;
            }
            return;
        }
        bool landFresh = c.Shortcuts.Count == 0;
        bool seaFresh = c.SeaShortcuts == null || c.SeaShortcuts.Count == 0;
        if (c.SeaShortcuts == null) SplitSeaBar();
        Dictionary<int, ShortcutEntry> sea = c.SeaShortcuts!;
        foreach ((bool atSea, bool fresh, Dictionary<int, ShortcutEntry> bar, (int Slot, int Kind, string Name)[] defaults)
                 in new[] { (false, landFresh, c.Shortcuts, LandDefaults), (true, seaFresh, sea, SeaDefaults) })
        {
            foreach ((int slot, int kind, string name) in defaults)
            {
                // Auto fire / Pick Up were put on the sea bar once already (b947cae) when SeaTogglesOnBar is set
                bool toggle = atSea && (name == AutoCannonFunction || name == PickUpFunction);
                if (fresh && !(toggle && c.SeaTogglesOnBar)) PlaceShortcut(bar, kind, name, slot);
                c.ShortcutsOffered.Add(OfferTag(atSea, name));
            }
            foreach (ShortcutEntry entry in bar.Values) c.ShortcutsOffered.Add(OfferTag(atSea, entry.Name));
            if (!fresh)
            {
                foreach (UniqueSkillEntry stunt in c.UniqueSkills) c.ShortcutsOffered.Add(OfferTag(atSea, stunt.Key));
            }
        }
        c.SeaTogglesOnBar = true;
        PlaceLearnedStunts();
        // a set-up sea bar of an older save gets Lay mine as an existing one does (with a mine loaded, or when fitted)
        if (!seaFresh && c.ShipMine is { Amount: > 0 }) OfferLayMineShortcut();
        c.HotbarVersion = HotbarLayoutVersion;
    }

    /// <summary>
    /// Puts Lay mine on the sea bar once per character (F10 if free, else the first free cell, never over another entry);
    /// a player who took it off does not get it back. True when the bar changed (sent at once while the sea bar shows).
    /// </summary>
    public bool OfferLayMineShortcut()
    {
        CharacterRecord c = Character;
        if (c.SeaShortcuts == null) return false;
        if (!c.ShortcutsOffered.Add(OfferTag(true, LayMineFunction))) return false;
        if (!PlaceShortcut(c.SeaShortcuts, CommandShortcutKind, LayMineFunction, LayMineSlot)) return false;
        Log.Info(Tag, $"{Name}: {LayMineFunction} put on the sea bar");
        if (_seaShortcutsShown && InWorld) SendShortcuts();
        return true;
    }

    /// <summary>Puts Throw on the sea bar once per character, when a thrower is fitted (as OfferLayMineShortcut).</summary>
    public bool OfferThrowerShortcut()
    {
        CharacterRecord c = Character;
        if (c.SeaShortcuts == null || c.HotbarVersion < 1) return false;
        if (!c.ShortcutsOffered.Add(OfferTag(true, ThrowerFunction))) return false;
        if (!PlaceShortcut(c.SeaShortcuts, CommandShortcutKind, ThrowerFunction, ThrowerBarSlot)) return false;
        Log.Info(Tag, $"{Name}: {ThrowerFunction} put on the sea bar");
        if (_seaShortcutsShown && InWorld) SendShortcuts();
        return true;
    }

    /// <summary>The sea bar split off the single bar of an older save: one-side entries move, both-side entries are copied.</summary>
    private void SplitSeaBar()
    {
        var sea = new Dictionary<int, ShortcutEntry>();
        foreach ((int slot, ShortcutEntry entry) in Character.Shortcuts.ToList())
        {
            (bool land, bool atSea) = ShortcutPlaces(entry.Kind, entry.Name);
            if (!atSea) continue;
            sea[slot] = new ShortcutEntry { Kind = entry.Kind, Name = entry.Name };
            if (!land) Character.Shortcuts.Remove(slot);
        }
        Character.SeaShortcuts = sea;
    }

    /// <summary>Learned active stunts not yet offered go to the first free cell of their bar(s); true when a bar changed.</summary>
    public bool PlaceLearnedStunts()
    {
        CharacterRecord c = Character;
        if (c.SeaShortcuts == null) return false;
        bool changed = false;
        foreach (UniqueSkillEntry stunt in c.UniqueSkills.ToList())
        {
            if (stunt.Level <= 0) continue;
            (bool land, bool sea) = StuntPlaces(stunt.Key);
            foreach ((bool atSea, Dictionary<int, ShortcutEntry> bar) in new[] { (false, c.Shortcuts), (true, c.SeaShortcuts) })
            {
                if (!(atSea ? sea : land) || !c.ShortcutsOffered.Add(OfferTag(atSea, stunt.Key))) continue;
                if (PlaceShortcut(bar, SkillShortcutKind, stunt.Key))
                {
                    changed = true;
                    Log.Info(Tag, $"{Name}: {stunt.Key} put on the {(atSea ? "sea" : "land")} bar");
                }
            }
        }
        return changed;
    }

    /// <summary>The client's special-skill shortcut kind (UiData.SkillKind).</summary>
    public const int SkillShortcutKind = 18;

    /// <summary>The page of the bar the client shows.</summary>
    public int ShownShortcutPage
    {
        get => _seaShortcutsShown ? Character.SeaShortcutPage : Character.ShortcutPage;
        set
        {
            if (_seaShortcutsShown) Character.SeaShortcutPage = value;
            else Character.ShortcutPage = value;
        }
    }

    /// <summary>"AddShortcut" / "HandToShortcut": a shortcut the player placed counts as offered on that bar.</summary>
    public void SetShortcut(int slot, int kind, string name)
    {
        if (slot < 0 || slot >= HotbarCells) return;
        // Lay mine belongs on the sea bar only, which nobody sees ashore: put it there for the player (Cod 2026-12-24, UI-07)
        if (kind == CommandShortcutKind && name == LayMineFunction && !_seaShortcutsShown)
        {
            PutLayMineOnSeaBar(slot);
            SendShortcuts();
            return;
        }
        Dictionary<int, ShortcutEntry> bar = ShownShortcuts;
        if (bar.TryGetValue(slot, out ShortcutEntry? old) && (old.Kind != kind || old.Name != name))
        {
            // 0.70 and BBO overwrite the old shortcut [RE ToolsBar]; owner 2026-12-24: it must not get lost
            int free = FreeCell(bar, slot / 12);
            if (free < 0)
            {
                SystemMessage("Your shortcut bar is full. Take an icon off it first.");
                SendShortcuts();
                return;
            }
            bar[free] = old;
        }
        bar[slot] = new ShortcutEntry { Kind = kind, Name = name };
        Character.ShortcutsOffered.Add(OfferTag(_seaShortcutsShown, name));
        SendShortcuts();
    }

    /// <summary>The first free cell of this page, else of the whole bar; -1 when all 48 are taken.</summary>
    private static int FreeCell(Dictionary<int, ShortcutEntry> bar, int page)
        => Enumerable.Range(page * 12, 12).Concat(Enumerable.Range(0, HotbarCells)).FirstOrDefault(cell => !bar.ContainsKey(cell), -1);

    /// <summary>
    /// "MoveShortcut &lt;from&gt; &lt;to&gt;" (cells 0-47 of the bar shown; OpenVCO addition): moves a shortcut; one that lies on the
    /// target cell changes places with it. 0.70 and BBO send RemoveShortcut when an icon is picked up and AddShortcut when it
    /// is put down, which overwrites the target's [RE wn_3dwnd ToolsBar.cpp]; owner 2026-12-24: no icon may get lost.
    /// </summary>
    public void MoveShortcut(int from, int to)
    {
        Dictionary<int, ShortcutEntry> bar = ShownShortcuts;
        if (from != to && to >= 0 && to < HotbarCells && bar.Remove(from, out ShortcutEntry? moved))
        {
            if (bar.TryGetValue(to, out ShortcutEntry? other)) bar[from] = other;
            bar[to] = moved;
        }
        SendShortcuts();
    }

    /// <summary>Lay mine dropped on the land bar: it goes to the sea bar (that cell if free, else the first free one).</summary>
    private void PutLayMineOnSeaBar(int slot)
    {
        Dictionary<int, ShortcutEntry> sea = SeaShortcuts();
        bool placed = PlaceShortcut(sea, CommandShortcutKind, LayMineFunction, slot);
        Character.ShortcutsOffered.Add(OfferTag(true, LayMineFunction));
        int at = sea.Where(pair => pair.Value.Kind == CommandShortcutKind && pair.Value.Name == LayMineFunction).Select(pair => pair.Key).DefaultIfEmpty(-1).Min();
        if (at < 0) SystemMessage("Your bar at sea is full. Sail out and take an icon off it first.");
        else if (placed) SystemMessage($"Lay mine works at sea only, so it was put on your bar at sea: page {at / 12}, F{at % 12 + 1}. That bar appears by itself when you sail out.");
        else SystemMessage($"Lay mine works at sea only and is already on your bar at sea: page {at / 12}, F{at % 12 + 1}. That bar appears by itself when you sail out.");
    }

    /// <summary>"ShortcutPage &amp;lt;0-3&amp;gt;": the page of the bar shown now.</summary>
    public void SetShortcutPage(int page)
    {
        if (page < 0 || page >= HotbarCells / 12) return;
        ShownShortcutPage = page;
        SetProperty("ShortcutPage", page);
        Save();
    }
}
