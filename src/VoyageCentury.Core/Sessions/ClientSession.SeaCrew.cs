using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The captain's crew and protection at sea (docs/sea-combat.md "Crew, arcs and pacing"): wounded sailors recover over time
/// (faster in port, faster with the captain's Medicine skill), a ship with no healthy sailor cannot work her guns but is only
/// lost when her hull is gone or boarders beat her last man, the Protecting Flag (SeaProtect) keeps NPC pirates off, the
/// last port is remembered for the respawn after a sinking, and structured SeaEvent lines go out next to the text lines.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>A structured sea event for this captain (docs/protocol.md section 10, SeaEvent).</summary>
    public void SeaEvent(int shipId, string kind, params object[] args)
    {
        if (!Context.Settings.SeaCombat.Events) return;
        Send(SeaPackets.SeaEvent(shipId, kind, args), $"(sea event {kind})");
    }

    /// <summary>Seconds since this captain was last attacked (int.MaxValue when never).</summary>
    public int SecondsSinceAttacked => _attackedAt == 0 ? int.MaxValue : (int)Math.Min(int.MaxValue, (GameClock.TickCount64 - _attackedAt) / 1000);

    private static long UnixNow => GameClock.UnixSeconds;

    // ---------------------------------------------------------------- wounded sailors

    /// <summary>
    /// Applies the recovery steps due since the last one (ShipRules CrewRecovery*): every CrewRecoverySeconds a share of the
    /// crew limit (at least one sailor) of the wounded is fit again, CrewRecoveryPercentInPort ashore and
    /// CrewRecoveryPercentAtSea at sea out of combat, plus CrewRecoveryPercentPerDoctorLevel per level of the captain's Medicine
    /// skill. Time offline counts as time in port (a captain logging out at sea comes back in his last port). Returns the
    /// sailors healed.
    /// </summary>
    public int RecoverCrew(long? unixNow = null)
    {
        ShipRules rules = Sea.Data.Rules;
        long now = unixNow ?? UnixNow;
        // a deck fight is no rest: the wounded wait (the clock runs on and counts at sea afterwards)
        if (OnBoardingDeck) return 0;
        int period = Math.Max(1, rules.CrewRecoverySeconds);
        if (Character.SailorsWounded <= 0 || Character.CrewRestAt <= 0 || Character.CrewRestAt > now)
        {
            Character.CrewRestAt = now;
            return 0;
        }
        long steps = (now - Character.CrewRestAt) / period;
        if (steps <= 0) return 0;
        Character.CrewRestAt += steps * period;
        if (AtSea && (SeaSunk || SecondsSinceAttacked < rules.CrewRecoveryCalmSeconds)) return 0;
        int percent = (AtSea ? rules.CrewRecoveryPercentAtSea : rules.CrewRecoveryPercentInPort)
            + Math.Max(0, rules.CrewRecoveryPercentPerDoctorLevel) * SkillLevel("SKILL_LEECHCRAFT");
        if (percent <= 0) return 0;
        int perStep = Math.Max(1, FleetSailorsMax * percent / 100);
        int healed = (int)Math.Min(Character.SailorsWounded, steps * perStep);
        if (healed <= 0) return 0;
        SetSailors(Character.Sailors + healed, Character.SailorsWounded - healed);
        SeaEvent(0, "Crew", Character.Sailors, Character.SailorsWounded, FleetSailorsMax);
        if (Character.SailorsWounded == 0) SystemMessage("All your wounded sailors are fit for duty again.");
        Log.Debug(Tag, $"{Name}: {healed} wounded sailor(s) recover ({(AtSea ? "at sea" : "ashore")}, {percent} %)");
        return healed;
    }

    /// <summary>Wounded sailors are counted from now on (a new wound starts the clock; the oldest wound sets it).</summary>
    private void StartCrewClock()
    {
        if (Character.CrewRestAt <= 0) Character.CrewRestAt = UnixNow;
    }

    /// <summary>
    /// Hull, sail and crew damage to the own ship. Returns true when the ship is lost: her hull is gone, or (boarding) the
    /// boarders beat her last healthy sailor. A ship with hull left but no healthy crew stays afloat (she is slow and her guns
    /// are silent until the wounded recover), so a hit on an empty deck no longer counts as a sinking.
    /// </summary>
    private bool HarmShip(int hull, int sail, int sailors, bool boarding)
    {
        // Route passives (Additional Armor, Compound Sail, Medical Room): less hull, sail and crew damage.
        int Less(int amount, string stat) => amount <= 0 || BuffEffect(stat) == 0 ? amount : Math.Max(1, amount * Math.Max(0, 100 + BuffEffect(stat)) / 100);
        hull = Less(hull, "HullTakenPercent");
        sail = Less(sail, "SailTakenPercent");
        sailors = Less(sailors, "SailorsTakenPercent");
        if (sail > 0 && ShipSail > 0) SetShipSail(ShipSail - sail);
        int struck = Math.Min(Math.Max(0, sailors), Character.Sailors);
        if (struck > 0)
        {
            StartCrewClock();
            SetSailors(Character.Sailors - struck, Character.SailorsWounded + struck);
            if (Character.Sailors == 0 && !boarding)
                SystemMessage("Every one of your sailors is wounded: the guns fall silent until some of them recover.", SystemMessageKind.System);
        }
        if (ShipHull - hull <= 0) return true;
        if (boarding && Character.Sailors <= 0) return true;
        if (hull > 0) SetShipHull(ShipHull - hull);
        return false;
    }

    /// <summary>Whether "no healthy sailors to man the guns" was said since the guns were last manned.</summary>
    private bool _toldGunsUnmanned;

    /// <summary>The guns need hands (ShipRules.GunsNeedHealthyCrew). The refusal is said once while the crew stays down, not
    /// on every broadside the auto-fire tries (rc10: the line came five times in a row): again only after sailors were fit.</summary>
    private bool GunsManned()
    {
        if (!Sea.Data.Rules.GunsNeedHealthyCrew || Character.Sailors > 0)
        {
            _toldGunsUnmanned = false;
            return true;
        }
        if (!_toldGunsUnmanned)
        {
            _toldGunsUnmanned = true;
            SystemMessage("You have no healthy sailors to man the guns.", SystemMessageKind.Prompt);
        }
        return false;
    }

    // ---------------------------------------------------------------- the last port

    /// <summary>Called as a scene is left: a land scene with a berth (a sail link) is a port, remembered for the respawn after a
    /// sinking however the captain went to sea (the Docker, the dock link, a walk-in exit).</summary>
    private void RememberPort()
    {
        if (AtSea || Scene == 0 || Links.SailFrom(Scene) == null) return;
        Character.LastPort = Scene;
    }

    // ---------------------------------------------------------------- Protecting Flag (SeaProtect)

    public bool SeaProtected => Character.SeaProtectUntil > UnixNow;

    public long SeaProtectSecondsLeft => Math.Max(0, Character.SeaProtectUntil - UnixNow);

    /// <summary>Using a Protecting Flag (seacombat.json ProtectingFlags): NPC pirates leave the captain alone for its hours.</summary>
    public bool TryUseProtectingFlag(int index, ItemStack item)
    {
        if (!Sea.Combat.ProtectingFlags.TryGetValue(item.Name, out int hours) || hours <= 0) return false;
        if (SeaProtected)
        {
            SystemMessage($"A Protecting Flag is already flying ({(SeaProtectSecondsLeft + 59) / 60} minute(s) left).", SystemMessageKind.Prompt);
            return true;
        }
        Character.SeaProtectUntil = UnixNow + hours * 3600L;
        TakeFromBag(index, 1, "(protecting flag)");
        RefreshSeaProtect();
        SystemMessage($"You hoist the {Context.Data.NameOf(item.Name)}: NPC pirates will leave you alone for {hours} hour(s).");
        Save();
        Log.Info(Tag, $"{Name} hoists {item.Name} for {hours} h");
        return true;
    }

    /// <summary>Shows the flag state (property SeaProtect, drawn on the ship by the ship model's [SeaProtect] INCLUDEADJ) and
    /// lowers an expired flag.</summary>
    private void RefreshSeaProtect()
    {
        bool on = SeaProtected;
        if (!on && Character.SeaProtectUntil != 0)
        {
            Character.SeaProtectUntil = 0;
            SystemMessage("Your Protecting Flag is lowered: NPC pirates may attack you again.");
        }
        if (PropertyTable.Has("SeaProtect")) SetProperty("SeaProtect", on ? 1 : 0, visibleToOthers: true);
        SeaEvent(0, "Protect", (int)Math.Min(int.MaxValue, SeaProtectSecondsLeft));
    }

    /// <summary>The periodic upkeep of the sea clock (every few seconds, at sea and ashore).</summary>
    public void SeaUpkeep()
    {
        if (!InWorld) return;
        if (Character.SailorsWounded > 0) RecoverCrew();
        if (Character.SeaProtectUntil != 0 && !SeaProtected) RefreshSeaProtect();
    }

    /// <summary>Firing arc and range of the own guns, for clients that steer the auto fire (SeaEvent Arc).</summary>
    private void SendGunArc()
    {
        CannonDefinition cannon = SideCannon(Character.CannonsLeft <= 0 && Character.CannonsRight > 0 ? 1 : 0);
        SeaEvent(0, "Arc", CannonFireAngle(cannon), CannonRange(cannon), Sea.Data.Rules.FireArcSlackDegrees);
    }
}
