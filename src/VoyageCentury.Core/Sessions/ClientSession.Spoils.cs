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
/// spoils wait in view 25 until taken, until the corpse is removed (CorpseSeconds, 17-23 s on crabs; ExpireSpoils) or until
/// the player changes scene; what the bag has no room for when the corpse goes stays until he leaves the area (owner 2026-12-30).
/// Each kill re-creates the view so the window pops up again. Playerbots (IsBot) and corpses removed at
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
        /// <summary>The monster and copy whose corpse holds it (0: found by work, e.g. a harvest, or the corpse
        /// went before the captain reached it; no corpse removes it).</summary>
        public int Monster { get; set; }
        public int Copy { get; init; }
        /// <summary>Kept back until the killer stands at the corpse (LootReach): not yet in the window.</summary>
        public bool Held { get; set; }
        /// <summary>When a spoil that was kept back showed (GameClock.TickCount64); 0 = it showed at the kill.</summary>
        public long ShownLate { get; set; }
        /// <summary>The corpse went while the bag had no room for it: it waits until there is some or until he leaves the area.</summary>
        public bool NoRoom { get; set; }
        /// <summary>Shown again since there is room for it.</summary>
        public bool Offered { get; set; }
        /// <summary>Counts up: the oldest gives way first (PlaceSpoil).</summary>
        public long Order { get; set; }
    }

    /// <summary>A full bag is said at most this often: the client's Auto loot asks for every article of the window at once [estimate].</summary>
    private const int SpoilsFullSaidMilliseconds = 3_000;

    private long _spoilsOrder, _spoilsFullSaid = long.MinValue / 2, _spoilsLook;
    private string _spoilsSaid = "";

    /// <summary>Spoils wait for room in the bag (the combat clock looks after them).</summary>
    public bool SpoilsNeedRoom => _spoils.Values.Any(s => s.NoRoom);

    /// <summary>Spoils that show only on arrival can be taken at least this long, also when the corpse goes in that moment: gone any
    /// sooner they count as never seen and wait like those (ExpireSpoils) [estimate, half of a corpse's usual time].</summary>
    private const int LateSpoilsMilliseconds = 10_000;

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
        if (PieceCaptain() is { } captain)
        {
            List<(string Item, int Amount)> all = RollLoot(monster), pieces = all.Where(d => MapPieces.OfTreasureMaps(d.Item)).ToList();
            if (pieces.Count > 0) captain.TakePiecesOver(this, monster, copy, pieces);
            DropLoot(monster, all.Where(d => !MapPieces.OfTreasureMaps(d.Item)).ToList());
            return;
        }
        if (IsBot || !Context.World.Monster(monster, copy).CorpseShown)
        {
            DropLoot(monster);
            return;
        }
        List<(string Item, int Amount)> rolled = RollLoot(monster);
        if (rolled.Count == 0) return;
        LayOut(monster.Id, copy, rolled);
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

    private void LayOut(int monster, int copy, List<(string Item, int Amount)> articles)
    {
        foreach ((string item, int amount) in articles) PlaceSpoil(new Spoil { Item = item, Amount = amount, Monster = monster, Copy = copy }, "(spoils)");
    }

    /// <summary>Puts a spoil into a cell of the window. With every cell taken it goes straight into the bag; without room there either, the
    /// oldest one that waits for room gives way (map pieces last), so the window is no second bag. False when it is not in the window.</summary>
    private bool PlaceSpoil(Spoil spoil, string reason)
    {
        spoil.Order = ++_spoilsOrder;
        int slot = Enumerable.Range(1, SpoilsSlots).FirstOrDefault(s => !_spoils.ContainsKey(s));
        if (slot == 0)
        {
            if (HasRoomForFind(spoil.Item, spoil.Amount) && ReceiveFound(spoil.Item, spoil.Amount, reason))
            {
                AnnounceGain(spoil.Item, spoil.Amount);
                Log.Info(Tag, $"{Name} takes {spoil.Item} x{spoil.Amount}");
                return false;
            }
            slot = _spoils.Where(pair => pair.Value.NoRoom).OrderBy(pair => MapPieces.OfTreasureMaps(pair.Value.Item)).ThenBy(pair => pair.Value.Order).Select(pair => pair.Key).FirstOrDefault();
            Spoil lost = slot == 0 ? spoil : _spoils[slot];
            Log.Info(Tag, $"{Name} loses {lost.Item} x{lost.Amount}: no cell in the spoils window");
            SaySpoilsFull("Your bag is full: some of the spoils are lost.");
            if (slot == 0) return false;
            Send(ViewPackets.RemoveItem(SpoilsView, slot), "(spoil gives way)");
        }
        _spoils[slot] = spoil;
        return true;
    }

    private void SaySpoilsFull(string text)
    {
        long now = GameClock.TickCount64;
        if (text == _spoilsSaid && now - _spoilsFullSaid < SpoilsFullSaidMilliseconds) return;
        (_spoilsSaid, _spoilsFullSaid) = (text, now);
        SystemMessage(text, SystemMessageKind.Prompt);
    }

    /// <summary>Called by the world's combat clock: once there is room for spoils that waited for it, the window comes up again (with Auto loot
    /// the client then takes them).</summary>
    public void TickSpoilsRoom()
    {
        long now = GameClock.TickCount64;
        if (now < _spoilsLook || !SpoilsNeedRoom || !InWorld || Hp <= 0) return;
        _spoilsLook = now + 1000;
        bool news = false;
        foreach (Spoil spoil in _spoils.Values.Where(s => s.NoRoom))
        {
            bool room = HasRoomForFind(spoil.Item, spoil.Amount);
            news |= room && !spoil.Offered;
            spoil.Offered = room;
        }
        if (news) SendSpoils();
    }

    /// <summary>
    /// The player whose team this bot is in, when he is there to take the treasure map pieces that would fall to the bot (owner 2026-12-29:
    /// under every loot rule, pieces only): the team's leader, or its first player where a bot leads. Null for players, for bots among
    /// themselves, and while he is in another scene or copy, knocked out or sunk; then the loot rule stands.
    /// </summary>
    private ClientSession? PieceCaptain()
    {
        if (!IsBot || Team is not { } team) return null;
        ClientSession? captain = team.Leader.IsBot ? team.Members.FirstOrDefault(m => !m.IsBot) : team.Leader;
        return captain != null && SamePartyArea(captain) && captain.Hp > 0 && !captain.SeaSunk ? captain : null;
    }

    /// <summary>The map pieces of a bot's kill, in this captain's spoils window like those of his own.</summary>
    private void TakePiecesOver(ClientSession bot, MonsterDefinition monster, int copy, List<(string Item, int Amount)> pieces)
    {
        // where no corpse stays they wait until he leaves the area
        LayOut(Context.World.Monster(monster, copy).CorpseShown ? monster.Id : 0, copy, pieces);
        Log.Info(Tag, $"{Name} finds {string.Join(", ", pieces.Select(d => $"{d.Item} x{d.Amount}"))} on the {monster.Name} (from {bot.Name})");
        SendSpoils();
    }

    /// <summary>One more article on the corpse of a kill, shown at once (a sure trophy that found no room in the bag).</summary>
    private void AddSpoil(MonsterDefinition monster, string item)
    {
        if (!IsBot && PlaceSpoil(new Spoil { Item = item, Amount = 1, Monster = monster.Id, Copy = Copy }, "(spoils)")) SendSpoils();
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
        foreach (Spoil spoil in held) (spoil.Held, spoil.ShownLate) = (false, Math.Max(1, GameClock.TickCount64));
        SendSpoils();
    }

    /// <summary>A move ordered by the player ends the walk to the corpse, and its spoils show at once, as for a new fight (owner
    /// 2026-12-29: kept back, they went unseen with the corpse).</summary>
    public void StopLootWalk() => ReleaseHeldSpoils();

    /// <summary>A click on the corpse whose spoils wait: walk over. False when no spoils wait there.</summary>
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
            if (amount > 0) any |= PlaceSpoil(new Spoil { Item = item, Amount = amount }, reason);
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
            if (HoldRefusal(spoil.Item, spoil.Amount) == null) SaySpoilsFull("Your bag is full.");
            return true;
        }
        _spoils.Remove(index);
        AnnounceGain(spoil.Item, spoil.Amount);
        Log.Info(Tag, $"{Name} takes {spoil.Item} x{spoil.Amount}");
        if (!_spoils.Values.Any(s => !s.Held)) Send(ViewPackets.Delete(SpoilsView), "(spoils all taken)");
        else Send(ViewPackets.RemoveItem(SpoilsView, index), "(spoil taken)");
        return true;
    }

    /// <summary>The corpse of that monster was removed: its spoils go with it. Those still kept back, because the captain is on his
    /// way to it (round a wall or a bay, or a long way), show now instead and wait like finds without a corpse, until taken or until he
    /// leaves the area (owner 2026-12-29). So do those he reached only just before (LateSpoilsMilliseconds), and those the bag has
    /// no room for (owner 2026-12-30); what he had room for and left lying still goes.</summary>
    public void ExpireSpoils(int monster, int copy)
    {
        List<Spoil> unseen = _spoils.Values.Where(s => s.Held && s.Monster == monster && s.Copy == copy).ToList();
        if (unseen.Count > 0)
        {
            foreach (Spoil spoil in unseen) (spoil.Monster, spoil.NoRoom) = (0, !HasRoomForFind(spoil.Item, spoil.Amount));
            Log.Info(Tag, $"{Name} was still on the way to the corpse: {string.Join(", ", unseen.Select(s => $"{s.Item} x{s.Amount}"))} wait in the window");
            ReleaseHeldSpoils();
        }
        List<Spoil> full = _spoils.Values.Where(s => s.Monster == monster && s.Copy == copy && !HasRoomForFind(s.Item, s.Amount)).ToList();
        if (full.Count > 0)
        {
            if (!SpoilsNeedRoom) SystemMessage("Your bag is full: the spoils wait for you until you leave this area.", SystemMessageKind.Prompt);
            foreach (Spoil spoil in full) (spoil.Monster, spoil.NoRoom) = (0, true);
            Log.Info(Tag, $"{Name} has no room for {string.Join(", ", full.Select(s => $"{s.Item} x{s.Amount}"))}: they wait in the window");
        }
        long now = GameClock.TickCount64;
        foreach (Spoil spoil in _spoils.Values.Where(s => s.Monster == monster && s.Copy == copy && s.ShownLate > 0 && now - s.ShownLate < LateSpoilsMilliseconds)) spoil.Monster = 0;
        var gone = _spoils.Where(pair => pair.Value.Monster == monster && pair.Value.Copy == copy).Select(pair => pair.Key).ToList();
        if (gone.Count == 0) return;
        foreach (int slot in gone)
        {
            Spoil lost = _spoils[slot];
            _spoils.Remove(slot);
            Log.Info(Tag, $"{Name} loses {lost.Item} x{lost.Amount} with the corpse");
            if (_spoils.Values.Any(s => !s.Held)) Send(ViewPackets.RemoveItem(SpoilsView, slot), "(spoil gone with the corpse)");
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
