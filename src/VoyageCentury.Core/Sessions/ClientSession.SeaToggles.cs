using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The two sea toggles of the shortcut bar (user request 2026-12-17, after Soldier96 rc8):
/// <list type="bullet">
/// <item>Auto fire: the 0.70 Command window's "AutoCannon" (fun.ini fun21, two states: interface\function\AutoCannon.tga /
/// AutoCannonClose.tga, Suspend AutoCannon / AutoCannonClose, "Open / Close automatically fire") [client]. While it is on,
/// each battery fires on its own whenever it is loaded and an enemy ship is in its arc and range: the port guns at one ship,
/// the starboard guns at another. Enemies are the ship the captain attacked, ships that have him as their target, and his
/// encounter's pirates; a peaceful ship is never fired on by itself [server: how the 0.70 server picked targets is not in the
/// client files]. It no longer needs a selection first. The client's own auto fire (the auto battle script's
/// WorldController.SetAutoFire) is unchanged: both end in the same per-side reload clock, so a battery never fires twice.</item>
/// <item>Auto pick-up: the 0.70 Command window's "Pick Up" (fun18, interface\function\collect.tga, Other_00000957, "retrieves
/// the lost Characters or the Articles surrounding the Ships") [client], made a toggle: while on, the ship sails to the
/// nearest floating "Goods in Wreck" crate of a salvage scene and fishes it out (ClientSession.Salvage), crate after crate;
/// a click on Pick Up also fishes out every crate within reach at once. 0.70 has one icon only; the "on" state is drawn
/// highlighted by the client [OpenVCO]. Sunk enemy ships still put their spoils straight into the bag, as before (nothing to
/// pick up), and the land "Auto loot" option is not touched.</item>
/// </list>
/// Both are put on the sea bar by default (F11 / F12 of the first page, else the first free cell), once per character.
/// </summary>
public sealed partial class ClientSession
{
    public const string AutoCannonFunction = "AutoCannon";
    /// <summary>fun18's name key: the shortcut bar stores a Command window function by it.</summary>
    public const string PickUpFunction = "Other_00000957";
    public const int CommandShortcutKind = 101;

    private bool _autoBattery;
    private bool _autoPickUp;

    public bool AutoBattery => _autoBattery;
    public bool AutoPickUp => _autoPickUp;

    /// <summary>"AutoCannon [1|0]": the auto-fire toggle. Off also ends the old single-target auto fire.</summary>
    public void SetAutoBattery(bool on)
    {
        if (on && !AtSea)
        {
            SystemMessage("This function can only be used at sea.");
            return;
        }
        _autoBattery = on;
        SendSeaToggles();
        if (!on)
        {
            _seaAutoFire = 0;
            SystemMessage("Close automatically fire", SystemMessageKind.Prompt);
            return;
        }
        SystemMessage("Open automatically fire", SystemMessageKind.Prompt);
        // a hostile ship selected when it is switched on becomes the main target (the old behaviour of the button)
        if (_selectionSent != 0 && Sea.Find(_selectionSent, Scene, Copy) is { Dead: false, Gone: false } picked && !SeaWorld.IsDrifter(picked.Definition)
            && SiegeDirectory.Of(Context).MayAttack(this, picked, out _))
            OnSeaObjectClicked(_selectionSent);
    }

    /// <summary>The toggles' state for the bar icons: script "SeaToggles &lt;autofire 0|1&gt; &lt;pickup 0|1&gt;" [OpenVCO].</summary>
    public void SendSeaToggles()
        => Send(ChatPackets.Script(0, $"SeaToggles {(_autoBattery ? 1 : 0)} {(_autoPickUp ? 1 : 0)}"), "(sea toggles)");

    /// <summary>An enemy for the auto fire: the attacked ship, a ship hunting this captain, or one of his encounter's ships.</summary>
    private bool IsAutoFireEnemy(SeaNpcState ship)
    {
        if (ship.Dead || ship.Gone || SeaWorld.IsDrifter(ship.Definition)) return false;
        if (ship.Definition.Id != _seaAutoFire && ship.Target != this && !Sea.EncounterShipsOf(this).Contains(ship)) return false;
        return SiegeDirectory.Of(Context).MayAttack(this, ship, out _);
    }

    /// <summary>Each loaded battery fires at an enemy in its own arc (the main target first, then the nearest).</summary>
    public void TickAutoBatteries()
    {
        if (!_autoBattery) return;
        if (InWorld && !AtSea)
        {
            // ashore (docked, landed) the toggle goes off by itself
            _autoBattery = false;
            SendSeaToggles();
            return;
        }
        if (!InWorld || SeaSunk || Mover == null || OnOcean) return;
        EnsureShipState();
        (float x, float z) = Mover.Now();
        int heading = Mover.HeadingNow();
        CannonDefinition cannon = ShipCannon;
        float range = CannonRange(cannon);
        long now = SeaWorld.Now;
        List<SeaNpcState> enemies = Sea.InScene(Scene, Copy).Where(IsAutoFireEnemy)
            .OrderBy(ship => ship.Definition.Id == _seaAutoFire ? 0 : 1)
            .ThenBy(ship => SeaDistance(x, z, ship.Position.X, ship.Position.Z)).ToList();
        if (enemies.Count == 0) return;
        for (int side = 0; side < 2; side++)
        {
            if (now < _seaReadyAt[side] || (side == 0 ? Character.CannonsLeft : Character.CannonsRight) <= 0) continue;
            cannon = SideCannon(side);
            range = CannonRange(cannon);
            SeaNpcState? target = enemies.FirstOrDefault(ship =>
            {
                (float tx, float tz) = ship.Position;
                double relative = RelativeBearing(heading, tx - x, tz - z);
                return (relative >= 0 ? 1 : 0) == side && SeaDistance(x, z, tx, tz) < range
                    && CombatRules.InFiringArc(relative, side, CannonFireAngle(cannon), Sea.Data.Rules.FireArcSlackDegrees)
                    && Sea.CannonPathClear(Scene, x, z, tx, tz, cannon);
            });
            if (target != null) FireBroadside(target);
        }
    }

    /// <summary>"PickUp": toggles auto pick-up and fishes out every crate within reach now.</summary>
    public void TogglePickUp()
    {
        // ashore the 0.70 fun18 icon would pick up ground loot, which this server does not have: answer instead of
        // switching a sea toggle on while walking (CommandWindowFunctionTests)
        if (!AtSea && !_autoPickUp)
        {
            SystemMessage("There is nothing here to pick up.");
            return;
        }
        _autoPickUp = !_autoPickUp;
        SendSeaToggles();
        SystemMessage(_autoPickUp ? "Auto pick-up on: your crew fishes out floating goods by itself." : "Auto pick-up off.", SystemMessageKind.Prompt);
        if (_autoPickUp) PickUpAround();
    }

    private void PickUpAround()
    {
        if (!AtSea || Mover == null || SeaSunk) return;
        (float x, float z) = Mover.Now();
        foreach (SeaNpcState crate in Sea.InScene(Scene, Copy).Where(s => SeaWorld.IsSalvageCrate(s.Definition) && !s.Dead && !s.Gone).ToList())
            if (SeaDistance(x, z, crate.X, crate.Z) <= SalvageCrateReach) PickUpCrate(crate);
    }

    /// <summary>Once a second while auto pick-up is on: sail to the nearest crate (a player's own order wins: it waits until the
    /// ship has stopped).</summary>
    private void TickAutoPickUp()
    {
        if (!_autoPickUp || _crateBound != 0 || !AtSea || Mover == null || SeaSunk || OnOcean) return;
        (float x, float z) = Mover.Now();
        bool stopped = RouteLegsLeft == 0 && MathF.Abs(x - Mover.DestinationX) < 0.05f && MathF.Abs(z - Mover.DestinationZ) < 0.05f;
        if (!stopped) return;
        SeaNpcState? crate = Sea.InScene(Scene, Copy).Where(s => SeaWorld.IsSalvageCrate(s.Definition) && !s.Dead && !s.Gone)
            .OrderBy(s => SeaDistance(x, z, s.X, s.Z)).FirstOrDefault();
        if (crate != null) OnSalvageCrateClicked(crate);
    }

    /// <summary>Puts Auto fire and Pick Up on the sea bar once per character (F11 / F12 of page 1, else the first free cells).</summary>
    private void AddSeaToggleShortcuts(Dictionary<int, ShortcutEntry> sea)
    {
        if (Character.SeaTogglesOnBar) return;
        Character.SeaTogglesOnBar = true;
        int[] wanted = [10, 11];
        string[] functions = [AutoCannonFunction, PickUpFunction];
        for (int i = 0; i < functions.Length; i++)
        {
            if (sea.Values.Any(entry => entry.Kind == CommandShortcutKind && entry.Name == functions[i])) continue;
            int slot = !sea.ContainsKey(wanted[i]) ? wanted[i] : Enumerable.Range(0, 48).FirstOrDefault(s => !sea.ContainsKey(s), -1);
            if (slot >= 0) sea[slot] = new ShortcutEntry { Kind = CommandShortcutKind, Name = functions[i] };
        }
    }
}
