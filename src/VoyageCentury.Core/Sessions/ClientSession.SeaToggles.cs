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
/// the starboard guns at another. Enemies are every hostile ship in the scene, whether it has noticed the captain or not:
/// pirates (battlefield, instance and offshore ones), sea monsters, siege defences he may attack, his own (or his team's)
/// encounter ships. A nation's ship or a peaceful one (the traffic of the world map, and the navy after a wanted pirate) is
/// fired on only when he attacked her by hand or she has struck him first (HoldsFire, coordinator 2027-01-01: one merchant
/// taken by hand made Spain hostile, the auto fire sank a Spanish cruiser by itself and he went to prison). Drifters, salvage
/// crates and other captains' encounters are never fired on by itself [server: how the 0.70 server picked targets is not in the client
/// files; BBO picks the best enemy per broadside]. No selection is needed, ever: a manual target (attacked or selected) is
/// only preferred, then ships hunting the captain, then the nearest. Until 2026-12-18 only ships already hunting him (or
/// the one he had clicked) counted, so a battlefield's pirates that had not noticed him yet (aggro radius below gun range,
/// a protected or wanted captain) were never fired on until he targeted one by hand. The client's own auto fire (the auto battle script's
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
            _seaAutoFirePlayer = null;
            SystemMessage("Close automatically fire", SystemMessageKind.Prompt);
            return;
        }
        SystemMessage("Open automatically fire", SystemMessageKind.Prompt);
        // a hostile ship selected when it is switched on becomes the main target (the old behaviour of the button)
        if (_selectionSent != 0 && Sea.FindFor(this, _selectionSent) is { Dead: false, Gone: false } picked && !SeaWorld.IsDrifter(picked.Definition)
            && !HoldsFire(picked) && SiegeDirectory.Of(Context).MayAttack(this, picked, out _))
            OnSeaObjectClicked(_selectionSent);
    }

    /// <summary>The toggles' state for the bar icons: script "SeaToggles &lt;autofire 0|1&gt; &lt;pickup 0|1&gt;" [OpenVCO].</summary>
    public void SendSeaToggles()
        => Send(ChatPackets.Script(0, $"SeaToggles {(_autoBattery ? 1 : 0)} {(_autoPickUp ? 1 : 0)}"), "(sea toggles)");

    /// <summary>0x0f SceneLoaded: the toggles' state again after every scene change (battlefield, offshore battle, sea
    /// instance, a new login), so the bar icon never shows "on" for a toggle the server holds off, or the other way round.</summary>
    public void ResendSeaToggles()
    {
        if (AtSea || _autoBattery || _autoPickUp) SendSeaToggles();
    }

    /// <summary>An enemy for the auto fire: any hostile ship in the scene, engaged or not (see the type summary). A manual
    /// target is never required.</summary>
    public bool IsAutoFireEnemy(SeaNpcState ship)
    {
        SeaNpcDefinition definition = ship.Definition;
        if (ship.Dead || ship.Gone || SeaWorld.IsDrifter(definition)) return false;
        if (!SiegeDirectory.Of(Context).MayAttack(this, ship, out _)) return false;
        // a nation's ship or a peaceful one: only what he attacked himself or what has struck him, hunting him is not enough
        if (KeepsPeace(definition)) return !HoldsFire(ship);
        // already fighting this captain: the ship he attacked, a ship hunting him
        if (definition.Id == _seaAutoFire || ship.Target == this) return true;
        // an encounter copy is its quarry's fight: his own, the captain he escorts, or his team's
        if (ship.Owner is { } owner)
            return owner == this || (Team != null && owner.Team == Team);
        // pirates, battlefield and instance ships, sea monsters, siege defences (MayAttack above)
        return true;
    }

    /// <summary>The sign for the client's own auto fire and the autopilot beside Notoriety: 1 = no automatic fire at this ship
    /// (properties.json tail; older clients do not read it, an older server does not send it).</summary>
    public const string GunsHoldProperty = "GunsHold";

    private bool _returnFireTold, _openFireTold;

    /// <summary>Nations whose ships this captain's side attacked first in this battle (SelfDefence).</summary>
    private readonly HashSet<string> _seaFightsBegun = [];

    /// <summary>The traffic of the world map, merchants, patrols and smugglers alike, and the navy's hunters of a wanted pirate.</summary>
    private static bool KeepsPeace(SeaNpcDefinition definition) => SeaWorld.IsTraffic(definition) || definition.Navy;

    /// <summary>No automatic fire at this ship: a nation's or a peaceful one that neither he nor his team attacked by hand and that
    /// has not struck them. Amity, notoriety and her hunting him do not change it.</summary>
    public bool HoldsFire(SeaNpcState ship)
        => KeepsPeace(ship.Definition) && ship.Definition.Id != _seaAutoFire && !ship.ChosenBy.Any(OnMySide) && !ship.Struck.Any(OnMySide);

    private bool OnMySide(ClientSession other) => other == this || Team != null && other.Team == Team;

    /// <summary>He attacks this ship by his own order: a click, a hostile act of any kind (SeaWorld.Provoke). It counts for his whole
    /// team in the battle. One that struck them first stays one whose fire they return.</summary>
    internal void ChooseByHand(SeaNpcState ship)
    {
        if (!KeepsPeace(ship.Definition) || ship.Struck.Any(OnMySide)) return;
        bool begun = false;
        foreach (ClientSession mate in MySideHere())
        {
            begun |= ship.ChosenBy.Add(mate);
            mate._seaFightsBegun.Add(ship.Definition.Nation);
        }
        if (begun) TellGunsHold(ship);
    }

    /// <summary>He and the members of his team in the same battle.</summary>
    private List<ClientSession> MySideHere()
        => Team == null ? [this] : Team.Members.Where(mate => mate == this || mate.InWorld && mate.Scene == Scene && mate.Copy == Copy).ToList();

    /// <summary>A nation's ship that struck first [owner 2027-01-01]: fighting her off costs no amity and no notoriety, so no prison
    /// either. Not when his side began: with her, or with another ship of her nation in the same battle.</summary>
    public bool SelfDefence(SeaNpcState ship)
        => Sea.TrafficRules.SelfDefenceFree && ship.Struck.Any(OnMySide) && !ship.ChosenBy.Any(OnMySide)
           && !MySideHere().Any(mate => mate._seaFightsBegun.Contains(ship.Definition.Nation));

    /// <summary>Her volley, ram or boarding at him, hit or miss: from now on his guns may answer by themselves.</summary>
    private void MarkStruckBy(SeaNpcState ship)
    {
        if (KeepsPeace(ship.Definition) && ship.Struck.Add(this)) TellGunsHold(ship);
    }

    private void TellGunsHold(SeaNpcState ship)
    {
        foreach (ClientSession session in Sea.Sailors(ship.Definition).ToList())
            session.Send(ScenePackets.ObjectProperties(ship.Definition.Id, SeaPackets.Known(new PropertyBag { [GunsHoldProperty] = session.HoldsFire(ship) ? 1 : 0 })), "(guns hold)");
    }

    /// <summary>Once a battle each: the first broadside back at a nation's ship that attacked him, and the first one at a ship he
    /// attacks himself, with what that can cost (only a nation with ports can arrest him).</summary>
    private void TellFirstBroadside(SeaNpcState ship)
    {
        SeaNpcDefinition definition = ship.Definition;
        if (!SeaWorld.IsTraffic(definition) || definition.TrafficRole == SeaWorld.RoleSmuggler || definition.Nation.Length == 0) return;
        if (SelfDefence(ship))
        {
            if (_returnFireTold) return;
            _returnFireTold = true;
            SystemMessage($"You return the fire of a ship of {definition.Nation}.", SystemMessageKind.System);
        }
        else if (!_openFireTold && Sea.TrafficRules.Nations.ContainsValue(definition.Nation))
        {
            _openFireTold = true;
            SystemMessage($"You open fire on a ship of {definition.Nation}. That costs amity and can bring you to prison.", SystemMessageKind.System);
        }
    }

    /// <summary>A ship that is this captain's enemy without his doing: not peaceful traffic, not a navy at peace with him, not an
    /// ally or protected ship (the NPC ship's Notoriety property, read by the auto battle).</summary>
    public bool HostileToMe(SeaNpcDefinition definition)
    {
        if (SeaWorld.IsDrifter(definition) || definition.BattleSide == SeaBattleSide.Ally || definition.Protected) return false;
        if (SeaWorld.IsTraffic(definition)) return SeaWorld.TrafficHostileTo(definition, this);
        if (definition.Navy) return IsPirate;
        return true;
    }

    /// <summary>Firing order of the auto fire's enemies: the ship under fire, the selected ship, ships hunting the captain,
    /// then the rest; nearest first within each.</summary>
    private int AutoFirePreference(SeaNpcState ship)
        => ship.Definition.Id == _seaAutoFire ? 0
            : ship.Definition.Id == _selectionSent || ship.Definition.Id == SeaTarget ? 1
            : ship.Target == this || ship.Owner != null ? 2
            : 3;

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
        List<SeaNpcState> enemies = Sea.SeenBy(this).Where(IsAutoFireEnemy)
            .OrderBy(AutoFirePreference)
            .ThenBy(ship => SeaDistance(x, z, ship.Position.X, ship.Position.Z)).ToList();
        // enemy captains too (Soldier96 2026-12-18 SEA-06: the arena's opponents were never fired on): the one under fire first
        List<ClientSession> captains = Context.World.Sessions.Where(IsAutoFirePlayerEnemy)
            .OrderBy(other => other == _seaAutoFirePlayer ? 0 : 1)
            .ThenBy(other => { (float ox, float oz) = other.Mover!.Now(); return SeaDistance(x, z, ox, oz); }).ToList();
        if (enemies.Count == 0 && captains.Count == 0) return;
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
            bool InArc(float tx, float tz)
            {
                double relative = RelativeBearing(heading, tx - x, tz - z);
                return (relative >= 0 ? 1 : 0) == side && SeaDistance(x, z, tx, tz) < range
                    && CombatRules.InFiringArc(relative, side, CannonFireAngle(cannon), Sea.Data.Rules.FireArcSlackDegrees)
                    && Sea.CannonPathClear(Scene, x, z, tx, tz, cannon);
            }
            ClientSession? captain = captains.FirstOrDefault(other => { (float ox, float oz) = other.Mover!.Now(); return InArc(ox, oz); });
            // the captain under fire comes before the NPC ships; other captains after them
            if (captain != null && (captain == _seaAutoFirePlayer || target == null)) FirePlayerBroadside(captain);
            else if (target != null) FireBroadside(target);
        }
    }

    /// <summary>"PickUp": toggles auto pick-up and fishes out every crate within reach now.</summary>
    public void TogglePickUp()
    {
        // ashore the 0.70 fun18 icon takes an article off the ground (ClientSession.GroundItems), never the sea toggle
        // (CommandWindowFunctionTests)
        if (PickUpNearest()) return;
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
}
