using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The Sea Mermaid (DJ006717, DJ007074; ITEM-13): 0.70's tooltip promises safety from storms and pirates at sea, for each group member who has one (window/suspend/data/suspend_goods.ini). Here it was a
/// quest token that did nothing. A right-click puts her up at the bow, another takes her down; she is not used up. The
/// original's 24 hours are left out: nothing in Reborn expires. In exchange a storm she keeps off gives nothing for its danger: no extra
/// Voyage and Maneuverability EXP, no training without provisions, no "Come through storms" (owner 2026-12-29). She counts for the whole
/// storm if she was up at any time in it, so the extra is only paid when the ship is out. No cell of the ship window is named for her in the 0.70 files, so
/// she stays in the bag [server].
/// </summary>
public sealed partial class ClientSession
{
    private static readonly HashSet<string> SeaMermaids = ["DJ006717", "DJ007074"];

    internal static bool IsSeaMermaid(string item) => SeaMermaids.Contains(item);

    /// <summary>She is up and still in his bag: no storm batters the ship and no pirate stops her on the high seas.</summary>
    public bool MermaidGuards => Character.SeaMermaidUp && SeaMermaids.Any(name => BagCount(name) > 0);

    private bool TryFitMermaid(ItemStack item)
    {
        if (!SeaMermaids.Contains(item.Name)) return false;
        Character.SeaMermaidUp = !Character.SeaMermaidUp;
        SystemMessage(Character.SeaMermaidUp
            ? "The Sea Mermaid is up at the bow: storms and pirates leave your ship alone on the high seas, but a storm then brings no extra Voyage EXP. Use her again to take her down."
            : "The Sea Mermaid is taken down: storms and pirates may find your ship again.", SystemMessageKind.Prompt);
        if (InStorm) GuardStorm();
        Save();
        return true;
    }
}
