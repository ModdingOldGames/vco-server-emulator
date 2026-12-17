using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    /// <summary>
    /// Soldier96 rc8 UI-04: "/give" took any word as an item key, so "/give ship" left an article "ship" in the Item bag with
    /// no name, icon or use (a plain gold circle). The command now refuses unknown keys; this clears such stacks from saves
    /// at login: stacks of the Item bag whose key is neither an article of the game data nor of the item catalogue.
    /// </summary>
    private void DropUnknownArticles()
    {
        foreach ((int slot, ItemStack stack) in Items.ToArray())
        {
            if (stack.Pet != null || stack.Name == ProvisionItem || Context.Data.Items.Goods.ContainsKey(stack.Name) || ItemCatalog.Find(stack.Name) != null) continue;
            Items.Remove(slot);
            Log.Info(Tag, $"{Name}: dropped the unknown article '{stack.Name}' x{stack.Amount} from the bag");
        }
    }
}
