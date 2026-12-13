using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The spoils window of a land kill, dlgCollect (UI/main/dlg/DlgCollect.xml, "spoils pick-up window" in dlgload.xml)
/// [RE of UILogic_Main 0.70, behaviour only]: its gridItems binds item view 25. The window opens when the view is created
/// (unless the auto play "auto-collect" option is on: then the client takes the items itself), a left click on a cell sends
/// "Select 25 0 &lt;slot&gt;", the close button only hides the window, and deleting the view hides it. There is no
/// "take all" button in 0.70 or Bounty Bay Online 1.9 (DlgCollect.xml identical).
/// [server] The roll is the same as before (LootFor, DropChance) and belongs to the credited killer (yellow name); the
/// spoils wait in view 25 until taken, until the corpse is removed (CorpseSeconds, 17-23 s on crabs) or until the player
/// changes scene. Each kill re-creates the view so the window pops up again. Playerbots (IsBot) and corpses removed at
/// once keep the straight-into-the-bag loot.
/// </summary>
public sealed partial class ClientSession
{
    public const int SpoilsView = 25;
    /// <summary>The window's gridItems shows 6 x 3 cells (the dlgDepot grid art).</summary>
    public const int SpoilsSlots = 18;

    private sealed class Spoil
    {
        public required string Item { get; init; }
        public int Amount { get; init; }
        /// <summary>The monster and copy whose corpse holds it (0: found by work, e.g. a harvest; no corpse removes it).</summary>
        public int Monster { get; init; }
        public int Copy { get; init; }
    }

    private readonly SortedDictionary<int, Spoil> _spoils = new();

    /// <summary>Spoils waiting in view 25: slot -&gt; (item key, amount) (tests, bots).</summary>
    public IReadOnlyDictionary<int, (string Item, int Amount)> Spoils
        => _spoils.ToDictionary(pair => pair.Key, pair => (pair.Value.Item, pair.Value.Amount));

    /// <summary>A land kill credited to this player: the monster's spoils go to the spoils window (view 25), or straight into
    /// the bag for playerbots and corpses that do not stay.</summary>
    public void LootCorpse(MonsterDefinition monster, int copy)
    {
        if (IsBot || !Context.World.Monster(monster, copy).CorpseShown)
        {
            DropLoot(monster);
            return;
        }
        List<(string Item, int Amount)> rolled = RollLoot(monster);
        if (rolled.Count == 0) return;
        foreach ((string item, int amount) in rolled)
        {
            int slot = Enumerable.Range(1, SpoilsSlots).FirstOrDefault(s => !_spoils.ContainsKey(s));
            if (slot == 0) break;
            _spoils[slot] = new Spoil { Item = item, Amount = amount, Monster = monster.Id, Copy = copy };
        }
        Log.Info(Tag, $"{Name} finds {string.Join(", ", rolled.Select(d => $"{d.Item} x{d.Amount}"))} on the {monster.Name}");
        SendSpoils();
    }

    /// <summary>Items found by work rather than a kill (a harvested plant): they wait in the spoils window like kill loot, until
    /// taken or until the player leaves the scene (no corpse takes them away). What does not fit the window's cells goes
    /// straight into the bag.</summary>
    public void OfferSpoils(IEnumerable<(string Item, int Amount)> found, string reason)
    {
        bool any = false;
        foreach ((string item, int amount) in found)
        {
            if (amount <= 0) continue;
            int slot = Enumerable.Range(1, SpoilsSlots).FirstOrDefault(s => !_spoils.ContainsKey(s));
            if (slot == 0)
            {
                if (ReceiveIntoBag(item, Context.Data.PhotoOf(item), amount, reason)) AnnounceGain(item, amount);
                continue;
            }
            _spoils[slot] = new Spoil { Item = item, Amount = amount };
            any = true;
        }
        if (any) SendSpoils();
    }

    /// <summary>(Re)creates view 25 with every waiting spoil: the client opens the spoils window on the create.</summary>
    private void SendSpoils()
    {
        Send(ViewPackets.Delete(SpoilsView), "(spoils cleared)");
        if (_spoils.Count == 0) return;
        Send(ViewPackets.Create(SpoilsView, SpoilsSlots), "(spoils view)");
        foreach ((int slot, Spoil spoil) in _spoils)
            Send(ViewPackets.AddItem(SpoilsView, slot, ItemProperties(new ItemStack { Name = spoil.Item, Photo = Context.Data.PhotoOf(spoil.Item), Amount = spoil.Amount }, slot)), "(spoil)");
    }

    /// <summary>"Select 25 &lt;how&gt; &lt;slot&gt;": take that spoil into the bag (the "[Gain]" notice); the last one taken closes the
    /// window. A full bag leaves it in the window.</summary>
    public bool OnSpoilsSelect(int view, int how, int index)
    {
        if (view != SpoilsView) return false;
        if (!_spoils.TryGetValue(index, out Spoil? spoil)) return true;
        if (!ReceiveIntoBag(spoil.Item, Context.Data.PhotoOf(spoil.Item), spoil.Amount, "(spoils taken)"))
        {
            SystemMessage("Your bag is full.", SystemMessageKind.Prompt);
            return true;
        }
        _spoils.Remove(index);
        AnnounceGain(spoil.Item, spoil.Amount);
        Log.Info(Tag, $"{Name} takes {spoil.Item} x{spoil.Amount}");
        if (_spoils.Count == 0) Send(ViewPackets.Delete(SpoilsView), "(spoils all taken)");
        else Send(ViewPackets.RemoveItem(SpoilsView, index), "(spoil taken)");
        return true;
    }

    /// <summary>The corpse of that monster was removed: its spoils go with it.</summary>
    public void ExpireSpoils(int monster, int copy)
    {
        var gone = _spoils.Where(pair => pair.Value.Monster == monster && pair.Value.Copy == copy).Select(pair => pair.Key).ToList();
        if (gone.Count == 0) return;
        foreach (int slot in gone)
        {
            _spoils.Remove(slot);
            if (_spoils.Count > 0) Send(ViewPackets.RemoveItem(SpoilsView, slot), "(spoil gone with the corpse)");
        }
        if (_spoils.Count == 0) Send(ViewPackets.Delete(SpoilsView), "(spoils gone with the corpse)");
    }

    /// <summary>Leaving the scene leaves the spoils behind.</summary>
    private void ClearSpoils()
    {
        if (_spoils.Count == 0) return;
        _spoils.Clear();
        Send(ViewPackets.Delete(SpoilsView), "(spoils left behind)");
    }
}
