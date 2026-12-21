using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>The captain's support for his own deck sailors (BoardingDirectory.Support): selecting one, the doctor's stunts and
/// Basic dressing on him, and the bot captain's healing.</summary>
public sealed partial class ClientSession
{
    /// <summary>A bot's (or a test's) chosen sailor patient for the next support stunt; used once.</summary>
    private MonsterDefinition? _deckPatient;

    internal static string DeckBuffRow(string key, int seconds)
        => $"ut {BuffTable}{UiPackets.FieldSeparator}{key}{UiPackets.FieldSeparator}1{UiPackets.FieldSeparator}{Math.Max(1, seconds)}";

    internal static string DeckBuffRemoveRow(string key) => BuffRemoveText(key);

    /// <summary>A click on one of the own deck sailors: he is selected (target frame, his buff rows, the support stunts' patient),
    /// never attacked.</summary>
    public void SelectSailor(MonsterDefinition sailor)
    {
        StopAutoAttack();
        _failedPartySelection = false;
        SelectedPlayerId = sailor.Id;
        SendPlainSelection(sailor.Id, $"(select own sailor {sailor.Name})");
    }

    /// <summary>A crew panel portrait on the deck (TeamTarget): an own living sailor is selected, the captain's own portrait
    /// clears the selection so the support stunts aim at himself (a teammate's frame still goes through the team). False when
    /// the id is neither (the team path answers).</summary>
    private bool SelectDeckCrew(int id)
    {
        if (Boarding.AllySailor(this, id) is { } sailor)
        {
            SelectSailor(sailor);
            AnswerBuffTable();
            return true;
        }
        if (id == ObjectId && Team == null)
        {
            _failedPartySelection = false;
            SelectedPlayerId = 0;
            return true;
        }
        if (Context.Data.Monsters.TryGetValue(id, out MonsterDefinition? monster) && BoardingDirectory.IsDeckActor(monster))
        {
            // an enemy or a fallen sailor: no patient (the client attacks enemies with a click on the deck instead)
            _failedPartySelection = true;
            SystemMessage("Only your own standing sailors can be chosen for a heal or buff.");
            return true;
        }
        return false;
    }

    /// <summary>The own deck sailor selected now, alive, or null.</summary>
    public MonsterDefinition? SelectedSailor
        => SelectedPlayerId != 0 && SelectedPlayerId == _selectionSent ? Boarding.AllySailor(this, SelectedPlayerId) : null;

    private bool InSailorRange(MonsterDefinition sailor, float reach)
    {
        if (Mover == null) return false;
        (float x, float z) = Mover.Now();
        (float a, float b) = Boarding.PositionOf(sailor);
        return (a - x) * (a - x) + (b - z) * (b - z) <= reach * reach;
    }

    /// <summary>The own sailors in Group Healing / Shield reach of the caster on the deck (none elsewhere).</summary>
    private List<MonsterDefinition> DeckCrewAround(float reach)
    {
        if (!OnBoardingDeck || Mover == null) return [];
        (float x, float z) = Mover.Now();
        return Boarding.AllySailorsNear(this, x, z, reach);
    }

    /// <summary>A single-target support stunt on an own deck sailor, as on a teammate: First Aid's heal-over-time buff, Quick
    /// Heal, Purify. The others (revival, MaxSP, threat, the sea and transfer stunts) have nothing to work on in a sailor.</summary>
    private bool CastOnSailor(string key, int level, MonsterDefinition sailor)
    {
        bool refuse(string message) { SystemMessage(message); return false; }
        if (!InSailorRange(sailor, AidRange)) return refuse("Select a sailor of yours within 15 m.");
        switch (key)
        {
            case "WORK_USKILL_JIJIU":
            case "WORK_USKILL_KSZL":
            {
                if (!Boarding.Hurt(sailor)) return refuse("That sailor needs no healing.");
                int strength = CabinetStrength();
                if (strength == 0) return NeedCabinet();
                int power = UseCabinet(strength);
                if (key == "WORK_USKILL_JIJIU") Boarding.BuffSailor(sailor, "BF2037", 16, heal: power * (10 + 2 * level) / 100);
                else Boarding.HealSailor(sailor, power * (5 + level) / 5);
                return true;
            }
            case "WORK_USKILL_SP":
                return Boarding.DispelSailor(sailor) || refuse("No harmful effect to remove.");
            default:
                return refuse("That skill has no effect on a sailor.");
        }
    }

    /// <summary>Basic dressing (TeamAid) on an own deck sailor: half a medicine cabinet's heal, the same 10 s timer.</summary>
    private bool SailorAid(int id)
    {
        if (Boarding.AllySailor(this, id) is not { } sailor) return false;
        if (!InSailorRange(sailor, AidRange) || Hp <= 0 || Stunned || Silenced || !Boarding.Hurt(sailor) || GameClock.TickCount64 < _aidReady)
        {
            SystemMessage("Aid requires an injured sailor of yours within 15 m and has a 10 second cooldown.");
            return true;
        }
        int strength = CabinetStrength();
        if (strength == 0) { NeedCabinet(); return true; }
        _aidReady = GameClock.TickCount64 + 10000;
        Boarding.HealSailor(sailor, UseCabinet(strength) / 2);
        Save();
        return true;
    }

    /// <summary>A bot captain on deck patches up a hurt sailor with what he has: Quick Heal, First Aid, else Basic dressing with a
    /// medicine cabinet. True when he did.</summary>
    public bool DeckBotHeal(MonsterDefinition sailor)
    {
        if (Hp <= 0 || Stunned || Silenced) return false;
        if (DeckBotStunt("KSZL", sailor) || !Boarding.SailorHasBuff(sailor, "BF2037") && DeckBotStunt("JIJIU", sailor)) return true;
        if (CabinetStrength() == 0 || GameClock.TickCount64 < _aidReady) return false;
        SailorAid(sailor.Id);
        return true;
    }

    private bool DeckBotStunt(string suffix, MonsterDefinition sailor)
    {
        string key = "WORK_USKILL_" + suffix;
        var entry = Character.UniqueSkills.FirstOrDefault(e => e.Key == key);
        if (entry == null || WorkStuntCatalog.Find(key) is not { Active: true } skill || skill.Sea != AtSea
            || Sp < skill.SpCost || GameClock.UtcNow < _skillReady.GetValueOrDefault(key)) return false;
        _deckPatient = sailor;
        UseWorkStunt(entry);
        _deckPatient = null;
        return _skillReady.GetValueOrDefault(key) > GameClock.UtcNow;
    }

    /// <summary>Tests: a support stunt by key on an own deck sailor, through the same path as the Command window.</summary>
    public void UseWorkStuntOnSailor(string key, MonsterDefinition sailor)
    {
        var entry = Character.UniqueSkills.FirstOrDefault(e => e.Key == key);
        if (entry == null) { SystemMessage("You have not learned that special skill."); return; }
        _deckPatient = sailor;
        UseWorkStunt(entry);
        _deckPatient = null;
    }
}
