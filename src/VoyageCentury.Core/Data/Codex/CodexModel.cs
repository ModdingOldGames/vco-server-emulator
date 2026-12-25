namespace VoyageCentury.Core.Data.Codex;

// The in-game Codex wire model (OpenVCO addition, docs/codex.md). The server serialises these with System.Text.Json and
// the client reads them with Unity's JsonUtility, so the shapes stay flat: public fields of plain classes and arrays,
// no dictionaries, no polymorphism. Property names are the wire names.

/// <summary>One searchable thing: a guide, item, monster, NPC, place, quest, ship, skill or pet.</summary>
public sealed class CodexHit
{
    public string Kind { get; set; } = "";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>One short line under the name (level, place, category).</summary>
    public string Sub { get; set; } = "";
    /// <summary>Picture id: an item / NPC / monster / ship icon (TEXTURES/interface/icon), 0 = none.</summary>
    public int Icon { get; set; }
}

/// <summary>Search results of one kind.</summary>
public sealed class CodexGroup
{
    public string Kind { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>All matches of this kind (Hits holds the best of them).</summary>
    public int Total { get; set; }
    public CodexHit[] Hits { get; set; } = [];
}

/// <summary>"Codex Search" reply.</summary>
public sealed class CodexFound
{
    public string Query { get; set; } = "";
    public CodexGroup[] Groups { get; set; } = [];
}

/// <summary>"Codex List" reply: the groups of a kind (with their sizes) and the entries of one group.</summary>
public sealed class CodexList
{
    public string Kind { get; set; } = "";
    public string Group { get; set; } = "";
    public string[] Groups { get; set; } = [];
    /// <summary>The groups as the player reads them, in his language; <see cref="Groups"/> are the words the client sends back.</summary>
    public string[] Labels { get; set; } = [];
    public int[] Counts { get; set; } = [];
    public CodexHit[] Hits { get; set; } = [];
}

/// <summary>A place the client's travel code can take the player to (NpcFinderController: TravelToContact / TravelToHunt).</summary>
public sealed class CodexSpot
{
    public int Id { get; set; }
    public int Scene { get; set; }
    public string Name { get; set; } = "";
    public float X { get; set; }
    public float Z { get; set; }
    public bool Encounter { get; set; }
}

/// <summary>"Go there": an NPC (Id &gt; 0: talk on arrival), a place (Scene, X, Z) or a hunting ground (Spots: the nearest).</summary>
public sealed class CodexGo
{
    public string Name { get; set; } = "";
    public int Id { get; set; }
    public int Scene { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public CodexSpot[] Spots { get; set; } = [];
}

public sealed class CodexRow
{
    public string[] Cells { get; set; } = [];
}

/// <summary>
/// One block of a page. T: "h1" | "h2" | "h3" heading, "p" paragraph, "li" list item (Mark: "" bullet or "1." number),
/// "kv" a label (Text) and value (Value), "quote" note, "shot" screenshot caption, "code" preformatted line, "table" (Rows,
/// the first row is the header), "go" a Go there button (Go, Text = caption), "rule" separator. Text and Value carry
/// inline markup: **bold**, *italic*, `code` and links [[kind:id|label]].
/// </summary>
public sealed class CodexBlock
{
    public string T { get; set; } = "p";
    public string Text { get; set; } = "";
    public string Value { get; set; } = "";
    public string Mark { get; set; } = "";
    public CodexRow[] Rows { get; set; } = [];
    public CodexGo? Go { get; set; }
}

/// <summary>"Codex Page" reply. Missing = the entry does not exist here (or is hidden in this world).</summary>
public sealed class CodexPage
{
    public string Kind { get; set; } = "";
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Sub { get; set; } = "";
    public int Icon { get; set; }
    public bool Missing { get; set; }
    public CodexBlock[] Blocks { get; set; } = [];
    /// <summary>3D pictures of the page (CodexViews): one per look, e.g. an article on a man and on a woman.</summary>
    public CodexView[]? Views { get; set; }
}

/// <summary>One model for the page's preview: "actor" (ActorFactory: player role, monster, NPC, pet) or "ship"
/// (ShipFactory), the model id and the world properties the server would send for it.</summary>
public sealed class CodexView
{
    public string? Label { get; set; }
    public string Kind { get; set; } = "actor";
    public int Model { get; set; }
    /// <summary>The worn slot of an article (WearProp: BodyType, Hat, LeftHand, RightHand); a hat is framed on the head.</summary>
    public string? Slot { get; set; }
    public CodexProp[]? Props { get; set; }
}

public sealed class CodexProp
{
    public string N { get; set; } = "";
    public int V { get; set; }
}
