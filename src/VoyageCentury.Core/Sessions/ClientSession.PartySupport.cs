using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    // Suspend.ini WORK_USKILL_* and profession 5 tree. Range for targeted spells, cabinet
    // strength and charges are estimates. The tree gives a 5 m radius for Group Healing.
    private const float AidRange = 15, ShipAidRange = 60;
    private static readonly string[] Cabinets = ["DJ007091", "DJ007092", "DJ007093"];
    /// <summary>"Healing amount: 250 / 500 / 1000" (suspend_goods.ini article texts; owner 2026-12-25, before 150 a grade).</summary>
    private static readonly int[] CabinetHealing = [250, 500, 1000];
    private long _aidReady, _reviveDeadline;

    /// <summary>He has just come in or stood up again: until then no monster on its way home sets on him (World.Follow.cs).</summary>
    public long CalmUntil { get; private set; }
    private int _sacrificeTicks;

    /// <summary>The group stunts that reach every teammate around the caster (Group Healing, Shield). On the boarding deck they
    /// also reach the caster's own deck sailors in the same reach (DeckCrewAround), never the enemy's actors; elsewhere (land,
    /// sea, the calculated player-vs-player boarding) only the team.</summary>
    private static bool IsGroupSupport(string key) => key is "WORK_USKILL_QTZL" or "WORK_USKILL_SH";

    /// <summary>Reach of the group stunts on land: the tree's 5 m for Group Healing.</summary>
    private const float GroupReach = 5;

    private static bool IsSupport(string key) => key is
        "WORK_USKILL_JIJIU" or "WORK_USKILL_KSZL" or "WORK_USKILL_QTZL" or "WORK_USKILL_FH"
        or "WORK_USKILL_HL" or "WORK_USKILL_SP" or "WORK_USKILL_SH" or "WORK_USKILL_MH"
        or "WORK_USKILL_ZHG" or "WORK_USKILL_ZY" or "WORK_USKILL_QX" or "WORK_USKILL_XS"
        or "WORK_USKILL_SSQH" or "WORK_USKILL_FQH" or "WORK_USKILL_CTQH" or "WORK_USKILL_QMQH";

    private void RestorePartyHp(int amount)
    {
        if (Hp <= 0 || Hp >= MaxHp) return;
        int actual = Math.Min(amount, MaxHp - Hp);
        SetHp(Hp + actual);
        ShowHeal(actual);
    }

    /// <summary>The best cabinet carried that the character may use: 0.70 "Requires Level 1 / 51 / 101 Armed Businessman".</summary>
    private int CabinetStrength()
    {
        for (int i = Cabinets.Length - 1; i >= 0; i--)
            if (Owned(Cabinets[i]) > 0 && MeetsProfession(Cabinets[i])) return i + 1;
        return 0;
    }

    /// <summary>The profession and its level an article asks for (itemprops NeedWork / NeedWorkLevel, after the 0.70 names of
    /// suspend_goods.ini "Profession Requirement" / "Profession Level"); true without a requirement.</summary>
    public bool MeetsProfession(string name)
        => ItemCatalog.Number(name, "NeedWork") is var work && (work == 0 || Character.WorkRoute == work)
           && VocationLevel >= ItemCatalog.Number(name, "NeedWorkLevel");

    internal bool MayHeal => MeetsProfession(Cabinets[0]);

    private void RefuseProfession(string name)
        => SystemMessage($"You must be an Armed Businessman of level {Math.Max(1, ItemCatalog.Number(name, "NeedWorkLevel"))} or higher to use this article.", SystemMessageKind.Prompt);

    /// <summary>A right-click on a Medicine Cabinet: it is spent by the healing stunts, never on its own.</summary>
    private bool TryUseCabinet(string name)
    {
        if (!Cabinets.Contains(name)) return false;
        if (!MeetsProfession(name)) RefuseProfession(name);
        else SystemMessage("First Aid, Quick Heal and Group Healing use up a Medicine Cabinet each time. It is not used on its own.");
        return true;
    }

    private int UseCabinet(int strength)
    {
        TakeOwned(Cabinets[strength - 1], 1, "(medicine cabinet)");
        return CabinetHealing[strength - 1] * (100 + BuffEffect("HealingPercent")) / 100;
    }

    // Basic dressing lets a character without the doctor's route spend a cabinet on one ally.
    // Shares its timer across all patients. No free heals or automatic friendly fire.
    public void PartyAid(int id)
    {
        if (SailorAid(id)) return;
        var patient = Team?.Members.FirstOrDefault(m => m.ObjectId == id);
        if (patient == null || !InPartyRange(patient, AidRange) || AtSea || Hp <= 0 || Stunned || Silenced ||
            patient.Hp <= 0 || patient.Hp >= patient.MaxHp || GameClock.TickCount64 < _aidReady)
        {
            SystemMessage("Aid requires an injured teammate within 15 m on land and has a 10 second cooldown.");
            return;
        }
        int strength = CabinetStrength();
        if (strength == 0) { NeedCabinet(); return; }
        _aidReady = GameClock.TickCount64 + 10000;
        patient.RestorePartyHp(UseCabinet(strength) / 2);
        patient.SystemMessage($"{Name} dressed your wounds.");
        Save();
    }

    private bool NeedCabinet()
    {
        if (Cabinets.FirstOrDefault(cabinet => Owned(cabinet) > 0) is { } carried) RefuseProfession(carried);
        else SystemMessage("Buy a Medicine Cabinet from an Alchemist or Items Store.");
        return false;
    }

    private void PartyBuff(string key, int duration, Dictionary<string, int>? effects = null, int heal = 0, int shield = 100)
    {
        if (!ApplyBuff(key, duration, "team stunt") || !_buffs.TryGetValue(key, out var active)) return;
        active.StuntEffects = effects;
        active.HealingPerSecond = heal;
        active.Age = 0;
        active.Absorbed = 0;
        active.ShieldPercent = shield;
        if (effects != null && BuffChangesStats(active.Definition)) RefreshStats();
    }

    private bool CastSupport(string key, int level, ClientSession? explicitTarget)
    {
        bool refuse(string message) { SystemMessage(message); return false; }
        bool area = key is "WORK_USKILL_QTZL" or "WORK_USKILL_SH" or "WORK_USKILL_XS";
        // on the boarding deck an own sailor may be the patient (BoardingDirectory.Support)
        MonsterDefinition? chosen = _deckPatient;
        _deckPatient = null;
        if (chosen != null && Boarding.AllySailor(this, chosen.Id) == null) return refuse("You can only tend your own sailors.");
        MonsterDefinition? sailor = chosen ?? (explicitTarget == null && !area ? SelectedSailor : null);
        if (sailor != null && !area) return CastOnSailor(key, level, sailor);
        // The portrait selection and the skill are two packets. Never spend the cast
        // on a previous patient if the new one left between the click and the command.
        if (explicitTarget == null && !area && _failedPartySelection)
        {
            _failedPartySelection = false;
            return refuse("Choose an available teammate before casting.");
        }
        ClientSession? target = explicitTarget ?? this;
        if (explicitTarget == null && !area && SelectedPlayerId != 0 && SelectedPlayerId == _selectionSent)
            target = Team?.Members.FirstOrDefault(m => m.ObjectId == SelectedPlayerId);
        if (target == null || !InPartyRange(target, AtSea ? ShipAidRange : AidRange) || target.SeaSunk)
            return refuse("Select a teammate in range in the same area.");
        if (key == "WORK_USKILL_FH")
        {
            if (target.Hp > 0 || target._reviveDeadline <= GameClock.TickCount64) return refuse("Select a fallen teammate.");
            target.StandUp(Math.Max(1, target.MaxHp / 5));
            target.SystemMessage($"{Name} revived you.");
            return true;
        }
        if (target.Hp <= 0) return refuse("That teammate needs revival.");
        var allies = Team?.Members.Where(m => m.Hp > 0 && !m.SeaSunk && InPartyRange(m, AtSea ? ShipAidRange : GroupReach)).ToList() ?? [this];
        // the group stunts also reach the own deck sailors around the caster (none off the deck)
        List<MonsterDefinition> crew = IsGroupSupport(key) ? DeckCrewAround(GroupReach) : [];
        switch (key)
        {
            case "WORK_USKILL_JIJIU":
            case "WORK_USKILL_KSZL":
            case "WORK_USKILL_QTZL":
                List<ClientSession> patients = key == "WORK_USKILL_QTZL" ? allies : [target];
                if (patients.All(m => m.Hp >= m.MaxHp) && (key != "WORK_USKILL_QTZL" || !crew.Any(Boarding.Hurt))) return refuse("Nobody in range needs healing.");
                int strength = CabinetStrength();
                if (strength == 0) return NeedCabinet();
                int power = UseCabinet(strength);
                foreach (var m in patients)
                {
                    if (key == "WORK_USKILL_JIJIU") m.PartyBuff("BF2037", 16, heal: power * (10 + 2 * level) / 100);
                    else m.RestorePartyHp(power * (5 + level) / (key == "WORK_USKILL_KSZL" ? 5 : 10));
                }
                if (key == "WORK_USKILL_QTZL") foreach (MonsterDefinition s in crew) Boarding.HealSailor(s, power * (5 + level) / 10);
                break;
            case "WORK_USKILL_HL":
                target.PartyBuff("BF2038", 900, new() { ["MaxSP"] = 300 * level });
                break;
            case "WORK_USKILL_SP":
                var debuff = target._buffs.Values.FirstOrDefault(b => b.Definition.Debuff);
                if (debuff == null) return refuse("No harmful effect to remove.");
                target.RemoveBuff(debuff.Definition.Key);
                break;
            case "WORK_USKILL_SH":
                foreach (var m in allies)
                    m.PartyBuff("BF2034", 120, shield: level * RoutePercent("WORK_USKILL_QHJB", 100));
                foreach (MonsterDefinition s in crew)
                    Boarding.BuffSailor(s, "BF2034", 120, shieldPercent: level * RoutePercent("WORK_USKILL_QHJB", 100));
                break;
            case "WORK_USKILL_MH":
                // Confusion's English buff name also matches a sleep debuff. Never apply that to allies.
                target._reducedThreatUntil = GameClock.TickCount64 + 900000;
                break;
            case "WORK_USKILL_ZHG":
                // Commander: 20 / 40 / 60 % (0.70 route tree WORK_USKILL_ZHG1 "Level 1:20%"); it was 2 a level (sea stunts audit 2026-12-17)
                target.PartyBuff("BF2017", 900, new() { ["SeaDebuffResistPercent"] = CommanderResistPerLevel * level });
                break;
            case "WORK_USKILL_SSQH":
                target.PartyBuff("BF2012", 900, new() { ["SailorsTakenPercent"] = -3 * level });
                break;
            case "WORK_USKILL_FQH":
                target.PartyBuff("BF2013", 900, new() { ["SailTakenPercent"] = -3 * level });
                break;
            case "WORK_USKILL_CTQH":
                target.PartyBuff("BF2014", 900, new() { ["HullTakenPercent"] = -3 * level });
                break;
            case "WORK_USKILL_QMQH":
                target.PartyBuff("BF2015", 900, new() { ["HullTakenPercent"] = -5, ["SailTakenPercent"] = -5, ["SailorsTakenPercent"] = -5 });
                break;
            case "WORK_USKILL_XS":
                if (!allies.Any(m => m != this)) return refuse("No teammates within transfer range.");
                _sacrificeTicks = 20;
                break;
            case "WORK_USKILL_ZY":
            case "WORK_USKILL_QX":
                if (target == this || !TransferTo(target, 5 + 15 * level, key.EndsWith("_ZY"), key.EndsWith("_QX")))
                    return refuse("Select a nearby teammate who needs the transfer.");
                break;
            default: return false;
        }
        return true;
    }

    private bool TransferTo(ClientSession target, int permille, bool crew, bool repair)
    {
        static int amount(int have, int missing, int rate) =>
            Math.Max(0, Math.Min(missing, Math.Min(have - 1, Math.Max(1, have * rate / 1000))));
        int sailors = crew ? amount(Character.Sailors, target.FleetSailorsMax - target.Character.Sailors - target.Character.SailorsWounded, permille) : 0;
        int hull = repair ? amount(ShipHull, target.ShipHullMax - target.ShipHull, permille) : 0;
        int sail = repair ? amount(ShipSail, target.FleetSailMax - target.ShipSail, permille) : 0;
        if (sailors > 0)
        {
            SetSailors(Character.Sailors - sailors, Character.SailorsWounded);
            target.SetSailors(target.Character.Sailors + sailors, target.Character.SailorsWounded);
        }
        if (hull > 0) { SetShipHull(ShipHull - hull); target.SetShipHull(target.ShipHull + hull); }
        if (sail > 0) { SetShipSail(ShipSail - sail); target.SetShipSail(target.ShipSail + sail); }
        return sailors + hull + sail > 0;
    }
}
