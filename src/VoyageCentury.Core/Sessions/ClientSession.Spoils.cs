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
        /// <summary>Kept back until the killer stands at the corpse (LootReach): not yet in the window.</summary>
        public bool Held { get; set; }
    }

    /// <summary>
    /// How near the corpse the killer must stand before its spoils show (tester rc8: "The player should go near the corpse of
    /// the NPC/Animal it loots before the loot drops"). No 0.70 number: the reach of a melee swing and a little more
    /// [estimate], so a sword kill opens the window at once and a shot from afar walks over first.
    /// </summary>
    public static float LootReach { get; set; } = 3.5f;

    private MonsterDefinition? _lootCorpse;
    private int _lootCopy;
    private bool _lootWalk, _lootWalkStarted;

    /// <summary>Spoils wait at a corpse the killer has not reached yet (the combat clock walks him there).</summary>
    public bool LootPending => _lootCorpse != null;

    private readonly SortedDictionary<int, Spoil> _spoils = new();

    /// <summary>Spoils waiting in view 25: slot -&gt; (item key, amount) (tests, bots).</summary>
    public IReadOnlyDictionary<int, (string Item, int Amount)> Spoils
        => _spoils.ToDictionary(pair => pair.Key, pair => (pair.Value.Item, pair.Value.Amount));

    /// <summary>A land kill credited to this player: the monster's spoils go to the spoils window (view 25), or straight into
    /// the bag for playerbots and corpses that do not stay.</summary>
    public void LootCorpse(MonsterDefinition monster, int copy, bool walk = false)
    {
        if (monster.Guard) return;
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
        // the killer walks over to a corpse out of reach (a shot from afar) before its spoils show [server]
        if (walk && CorpseDistance(monster, copy) > LootReach)
        {
            foreach (Spoil spoil in _spoils.Values.Where(s => s.Monster == monster.Id && s.Copy == copy)) spoil.Held = true;
            // the spoils of an earlier corpse still kept back show now: one walk at a time
            ReleaseHeldSpoils(except: (monster.Id, copy));
            _lootCorpse = monster;
            _lootCopy = copy;
            _lootWalk = true;
            _lootWalkStarted = false;
            return;
        }
        SendSpoils();
    }

    /// <summary>One more article on the corpse of a kill, shown at once (a sure trophy that found no room in the bag).</summary>
    private void AddSpoil(MonsterDefinition monster, string item)
    {
        int slot = Enumerable.Range(1, SpoilsSlots).FirstOrDefault(s => !_spoils.ContainsKey(s));
        if (slot == 0 || IsBot) return;
        _spoils[slot] = new Spoil { Item = item, Amount = 1, Monster = monster.Id, Copy = Copy };
        SendSpoils();
    }

    private float CorpseDistance(MonsterDefinition monster, int copy)
    {
        if (Mover == null) return 0f;
        MonsterState corpse = Context.World.Monster(monster, copy);
        (float x, float z) = Mover.Now();
        return MathF.Sqrt((corpse.X - x) * (corpse.X - x) + (corpse.Z - z) * (corpse.Z - z));
    }

    /// <summary>Shows the spoils kept back at a corpse (the killer reached it, gave up the walk for a new fight, or it cannot
    /// be reached) and ends the walk.</summary>
    private void ReleaseHeldSpoils((int Monster, int Copy)? except = null)
    {
        _lootCorpse = null;
        _lootWalk = _lootWalkStarted = false;
        List<Spoil> held = _spoils.Values.Where(s => s.Held && (s.Monster, s.Copy) != except).ToList();
        if (held.Count == 0) return;
        foreach (Spoil spoil in held) spoil.Held = false;
        SendSpoils();
    }

    /// <summary>A move ordered by the player ends the walk to the corpse; the spoils show once he comes within reach of it
    /// (until the corpse goes).</summary>
    public void StopLootWalk() => _lootWalk = false;

    /// <summary>A click on the corpse whose spoils wait: walk over again. False when no spoils wait there.</summary>
    private bool WalkToCorpse(MonsterDefinition monster)
    {
        if (_lootCorpse != monster) return false;
        _lootWalk = true;
        _lootWalkStarted = false;
        TickLootWalk();
        return true;
    }

    /// <summary>Called by the world's combat clock: walk to the corpse whose spoils wait, and show them on arrival.</summary>
    public void TickLootWalk()
    {
        if (_lootCorpse is not { } corpse) return;
        if (!_spoils.Values.Any(s => s.Held))
        {
            _lootCorpse = null;
            return;
        }
        if (!InWorld || AtSea || Mover == null || corpse.Scene != Scene || Hp <= 0)
        {
            ReleaseHeldSpoils();
            return;
        }
        float distance = CorpseDistance(corpse, _lootCopy);
        if (distance <= LootReach)
        {
            ReleaseHeldSpoils();
            return;
        }
        if (!_lootWalk || _autoAttack != null || _autoAttackPlayer != null || Gathering) return;
        if (_lootWalkStarted)
        {
            // the walk ended short of the corpse (it lies where the walk grid does not reach): show the spoils anyway
            if (RouteLegsLeft == 0 && Mover.SecondsLeft <= 0f) ReleaseHeldSpoils();
            return;
        }
        _lootWalkStarted = true;
        MonsterState state = Context.World.Monster(corpse, _lootCopy);
        (float x, float z) = Mover.Now();
        float dx = state.X - x, dz = state.Z - z;
        float scale = (distance - LootReach * 0.5f) / distance;
        MoveTo(x + dx * scale, z + dz * scale);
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
                if (ReceiveFound(item, amount, reason)) AnnounceGain(item, amount);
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
        if (!_spoils.Values.Any(s => !s.Held)) return;
        Send(ViewPackets.Create(SpoilsView, SpoilsSlots), "(spoils view)");
        foreach ((int slot, Spoil spoil) in _spoils.Where(pair => !pair.Value.Held))
            Send(ViewPackets.AddItem(SpoilsView, slot, ItemProperties(new ItemStack { Name = spoil.Item, Photo = Context.Data.PhotoOf(spoil.Item), Amount = spoil.Amount, Found = FoundGoods.Is(spoil.Item) }, slot)), "(spoil)");
    }

    /// <summary>"Select 25 &lt;how&gt; &lt;slot&gt;": take that spoil into the bag (the "[Gain]" notice); the last one taken closes the
    /// window. A full bag leaves it in the window.</summary>
    public bool OnSpoilsSelect(int view, int how, int index)
    {
        if (view != SpoilsView) return false;
        if (!_spoils.TryGetValue(index, out Spoil? spoil) || spoil.Held) return true;
        if (!ReceiveFound(spoil.Item, spoil.Amount, "(spoils taken)"))
        {
            // a full hold was said already, with its numbers
            if (HoldRefusal(spoil.Item, spoil.Amount) == null) SystemMessage("Your bag is full.", SystemMessageKind.Prompt);
            return true;
        }
        _spoils.Remove(index);
        AnnounceGain(spoil.Item, spoil.Amount);
        Log.Info(Tag, $"{Name} takes {spoil.Item} x{spoil.Amount}");
        if (!_spoils.Values.Any(s => !s.Held)) Send(ViewPackets.Delete(SpoilsView), "(spoils all taken)");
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
            bool shown = !_spoils[slot].Held;
            _spoils.Remove(slot);
            if (shown && _spoils.Values.Any(s => !s.Held)) Send(ViewPackets.RemoveItem(SpoilsView, slot), "(spoil gone with the corpse)");
        }
        if (_lootCorpse?.Id == monster && _lootCopy == copy) _lootCorpse = null;
        if (!_spoils.Values.Any(s => !s.Held)) Send(ViewPackets.Delete(SpoilsView), "(spoils gone with the corpse)");
    }

    /// <summary>Leaving the scene leaves the spoils behind.</summary>
    private void ClearSpoils()
    {
        _lootCorpse = null;
        _lootWalk = _lootWalkStarted = false;
        if (_spoils.Count == 0) return;
        _spoils.Clear();
        Send(ViewPackets.Delete(SpoilsView), "(spoils left behind)");
    }
}
