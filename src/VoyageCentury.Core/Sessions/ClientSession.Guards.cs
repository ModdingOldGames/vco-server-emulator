using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The city guards at the suburb gates (Data/CityGuards): they set on a notorious captain (Pink or Red name, a wanted pirate
/// outside the pirates' haven) or an enemy of their nation (negative amity) who comes in sight, and a captain they beat is
/// not knocked out but arrested and taken to prison, as the guards of the cities and docks do on entry (ClientSession.Pvp
/// CheckGuards; 2007 FAQ "notorious ... attacked by NPC and put into prison" [2007]). Whoever attacks a guard turns pink
/// (by the rule of the city fleets at sea: attacking a patrol earns notoriety, 0.70 Suspend.ini Other_000010503) [server].
/// A guard is no monster to an honest captain (owner decision 2026-12-21, docs/research/town-guards.md): he sees the talk
/// cursor (SelectState 23) over it and a click gives a short guard line; to a marked captain (or one it fights) it shows the
/// hostile one and a click attacks. A force attack (Ctrl+click) by an honest captain attacks it too and turns his name pink.
/// </summary>
public sealed partial class ClientSession
{
    private long _guardWarnedAt;

    /// <summary>The SelectState last sent per guard of the scene (RefreshGuardLook).</summary>
    private readonly Dictionary<int, int> _guardLookSent = [];

    /// <summary>The cursor this player gets over a guard: hostile while the guard would set on him, fights him or holds him
    /// (overpowered, about to be led off to prison), else the talk cursor of an NPC.</summary>
    public int GuardSelectState(MonsterDefinition guard)
    {
        MonsterState state = Context.World.Monster(guard, Copy);
        return state.Target == this || _guardArrest || WantedByGuards(guard) ? HostileSelectState : NpcSelectState;
    }

    /// <summary>Remembers the SelectState sent with a guard (SendMonster).</summary>
    private void GuardLookSent(MonsterDefinition guard, int selectState) => _guardLookSent[guard.Id] = selectState;

    /// <summary>
    /// Every second: the guards of the scene show this player the cursor that fits his name now (a pink name gets the hostile
    /// one, a name that turned blue again the talk cursor).
    /// </summary>
    private void RefreshGuardLook()
    {
        if (!InWorld || AtSea) return;
        foreach (MonsterDefinition guard in CityGuards.In(Context.Data, Scene))
        {
            if (!_guardLookSent.TryGetValue(guard.Id, out int sent) || Context.World.Monster(guard, Copy).Dead) continue;
            int now = GuardSelectState(guard);
            if (now == sent) continue;
            _guardLookSent[guard.Id] = now;
            Send(ScenePackets.ObjectProperties(guard.Id, new PropertyBag { ["SelectState"] = now }), $"(guard {guard.Id} cursor)");
        }
    }

    /// <summary>
    /// A click on a guard. An honest captain's plain click talks to it (a short line in the NPC dialogue, nothing to attack);
    /// a marked captain's click, a click on the guard that fights him, or a force attack (Ctrl+click, modifier != 0) is an
    /// attack (the caller starts it; Wound turns an honest attacker's name pink). True when the click was talk.
    /// </summary>
    public bool TalkToGuard(MonsterDefinition guard, int modifier)
    {
        // overpowered: neither talk nor a fight until he is led off
        if (_guardArrest) return true;
        if (modifier != 0 || GuardSelectState(guard) == HostileSelectState || AtSea) return false;
        // in talk range only, as any NPC (the client walks up first; a patrol may have walked on meanwhile)
        MonsterState state = Context.World.Monster(guard, Copy);
        if (!InTalkReach(state.X, state.Z))
        {
            // the click still selects him (the Command window), only the talk waits until the captain stands by him
            SendGuardSelection(guard);
            SystemMessage($"The {guard.Name} is too far away to talk to. Walk up to him first.");
            return true;
        }
        StopAutoAttack();
        CloseMenu();
        SendGuardSelection(guard);
        if (Mover != null) { (float x, float z) = Mover.Now(); Context.World.HoldPatrolForTalk(guard, Copy, x, z); }
        Send(NpcMenuPacket(guard.Id,
        [
            (DialogueEntry.Text, 0, GuardLine(guard)),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(guard line)");
        return true;
    }

    /// <summary>A guard clicked to talk is selected with Force Attack enabled: without it the Command window's icon stayed grey
    /// and the Ctrl cursor did not change, so only a skill seemed to work on him (Soldier96 2026-12-26).</summary>
    private void SendGuardSelection(MonsterDefinition guard) => SendSelection(guard.Id, HostileFunctions(true), $"(select {guard.Name})");

    /// <summary>
    /// How far a captain may stand from an NPC or a guard he talks to (m): the client's talk distance (OpenVCO.Bots
    /// NpcFinder.TalkDistance 2.5 m, the walk-up of a click) with room for the last step, a guard that walked on and the lag of
    /// the position the server holds. A click from farther is refused (owner bug 2026-12-21: city life and guards talked from
    /// any distance).
    /// </summary>
    public const float TalkReach = 6f;

    /// <summary>Whether the captain stands within TalkReach of a point (true without a position: a GM move, the login).</summary>
    public bool InTalkReach(float x, float z)
    {
        if (Mover == null) return true;
        (float px, float pz) = Mover.Now();
        return (px - x) * (px - x) + (pz - z) * (pz - z) <= TalkReach * TalkReach;
    }

    private static readonly string[] GuardLines =
    [
        "Keep the peace in {0}, captain, and you have nothing to fear from us.",
        "Move along. The guards of {0} have an eye on every rogue in port.",
        "Pink or red names end up in prison here. Mind your manners and your sword.",
        "All quiet. Should anyone attack you in {0}, we will see to him.",
    ];

    /// <summary>The guard's short line, by the town it serves (one of a few, turning with the clock).</summary>
    private string GuardLine(MonsterDefinition guard)
    {
        string key = Context.Data.SceneNameKeyOf(guard.Scene);
        string town = key.Length > 0 ? Context.Data.NameOf(key) : "";
        if (town.Length == 0 || town == key) town = "this town";
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, GuardLines[(int)(GameClock.TickCount64 / 60_000 % GuardLines.Length)], town);
    }

    /// <summary>Whether the guard sets on this player when it sees him.</summary>
    public bool WantedByGuards(MonsterDefinition guard)
    {
        if (!InWorld || AtSea || Hp <= 0 || Fallen || Imprisoned || _guardArrest) return false;
        if (Character.Notoriety > 0) return !(IsPirate && Pvp.PirateHavenGroups.Contains(guard.Scene / 1000));
        string nation = GuardNation(guard);
        return nation.Length > 0 && NationAmity(nation) < 0;
    }

    /// <summary>The nation the guard serves: the one of its city.</summary>
    private string GuardNation(MonsterDefinition guard) => NationOfScene(guard.Scene / 1000 * 1000 + 1);

    /// <summary>A guard has set on this player: say so (once in a while).</summary>
    public void GuardsSetOn(MonsterDefinition guard)
    {
        long now = GameClock.TickCount64;
        if (now - _guardWarnedAt < 15_000) return;
        _guardWarnedAt = now;
        SystemMessage(Character.Notoriety > 0
            ? $"The {guard.Name} recognises you: \"Halt, in the name of the law!\""
            : $"The {guard.Name} of {GuardNation(guard)} recognises an enemy of the country: \"Halt!\"", SystemMessageKind.System);
    }

    /// <summary>
    /// The guard's blow knocks the captain out: he falls where he stands like in any defeat and is under arrest from that moment
    /// (the term is set and saved, so neither a revival, a logout nor a scene change gets round it). He lies there until he
    /// presses "To the prison", at the latest ArrestWaitSeconds (Soldier96 2026-12-26: moved off at once he saw nothing of it).
    /// No reputation is lost, as before [OpenVCO; 0.70 shows no arrest].
    /// </summary>
    private void ArrestedByGuard(MonsterDefinition guard, MonsterState state)
    {
        state.Target = null;
        if (_guardArrest || Imprisoned) return;
        string nation = GuardNation(guard);
        string why;
        if (Character.Notoriety <= 0 && nation.Length > 0 && NationAmity(nation) < 0)
        {
            // served, the prisoner is a friend of the nation again (as CheckNationGuards)
            Character.NationAmity[nation] = 0;
            SendCountryAmity();
            why = $"The guards of {nation} overpower an enemy of their country";
        }
        else why = Character.Notoriety >= Pvp.RedNotoriety ? "The guards overpower you for murder" : "The guards overpower you for the attack that turned your name pink";
        FallDown();
        _guardArrest = true;
        Arrest(why, lying: true);
    }

    /// <summary>Seconds an arrested captain may lie before the guards take him to the prison by themselves.</summary>
    public const int ArrestWaitSeconds = 60;

    /// <summary>Under arrest and lying there: the guards keep the hostile cursor, and nothing but the prison comes next.</summary>
    private bool _guardArrest;

    private int _arrestSerial;

    /// <summary>The window with the reason, the term and its one button (client script "Arrested"), and the time limit.</summary>
    private void LieArrested(string sentence)
    {
        Send(UiPackets.Custom("Arrested " + UiPackets.Line(sentence)), "(arrest window)");
        SystemMessage($"Press To the prison when you are ready; after {ArrestWaitSeconds} seconds the guards take you there.");
        int serial = ++_arrestSerial;
        Sea.Later(IsBot ? 4 : ArrestWaitSeconds, () =>
        {
            if (InWorld && Fallen && Imprisoned && serial == _arrestSerial) GoToPrison();
        });
    }

    /// <summary>A blow at a guard, also one that misses: the attacker's name turns pink (no experience, silver or spoils come from a guard).</summary>
    internal void OffendGuards(MonsterDefinition guard)
    {
        if (Character.Notoriety >= Pvp.PinkNotoriety) return;
        Character.Notoriety = Pvp.PinkNotoriety;
        Character.NotorietyClock = 0;
        SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
        SystemMessage($"You attacked a {guard.Name}: your name turns pink, and the guards will arrest you.", SystemMessageKind.Prompt);
        Save();
    }
}
