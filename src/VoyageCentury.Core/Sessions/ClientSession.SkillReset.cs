using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Taking points back at the Skill Tutor (docs/design/skill-reset.md): free, and what the points had cost comes back.
/// "Skill 5 &lt;skill&gt;" demotes a promoted skill to Level 31; "Skill 6 &lt;special skill | skill | ALL&gt;" erases special skills;
/// "Skill 7 &lt;Sea | Land | Make | ALL&gt;" takes the profession points of a pool back. The 0.70 client sends 5 and 6 itself.
/// What each would take and return goes out with the tutor's lists as laReset (laReset+ for more), seven words an entry:
/// "S &lt;special skill&gt; &lt;skill&gt; &lt;level&gt; &lt;level kept&gt; &lt;silver back&gt; &lt;tuition credit back&gt;", "P &lt;pool&gt; - &lt;points spent&gt; 0 0 0",
/// "D &lt;skill&gt; - &lt;level&gt; &lt;level after&gt; &lt;silver back&gt; &lt;1 = the next promotion is free&gt;" and "C - - 0 0 0 &lt;tuition credit held&gt;".
/// Every request is reckoned again here.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>"ALL" in a reset request: every special skill, every pool.</summary>
    public const string ResetAll = "ALL";

    public static readonly string[] WorkPools = ["Sea", "Land", "Make"];

    /// <summary>The buffs the support stunts leave on their caster (ClientSession.PartySupport).</summary>
    private static readonly Dictionary<string, string> SupportBuffs = new()
    {
        ["WORK_USKILL_JIJIU"] = "BF2037", ["WORK_USKILL_HL"] = "BF2038", ["WORK_USKILL_SH"] = "BF2034", ["WORK_USKILL_ZHG"] = "BF2017",
        ["WORK_USKILL_SSQH"] = "BF2012", ["WORK_USKILL_FQH"] = "BF2013", ["WORK_USKILL_CTQH"] = "BF2014", ["WORK_USKILL_QMQH"] = "BF2015",
    };

    /// <summary>The states the stance stunts start (PerformStunt).</summary>
    private static readonly Dictionary<string, string> StuntStates = new()
    {
        ["US_SWORD3"] = "IsUSSword3", ["US_FALCHION3"] = "IsUSFalchion3", ["US_FALCHION4"] = "IsUSFalchion4", ["US_AXE3"] = "IsUSAxe3", ["US_SHOT4"] = "IsUSShot4",
    };

    /// <summary>The level a reset leaves: a free study skill stays at 1, or its owner could gather nothing.</summary>
    private int LevelKept(string stunt)
        => Rule.Skills.GrantedStunts.ContainsValue(stunt) && SkillLevel(StuntSkill(stunt)) > 0 ? 1 : 0;

    /// <summary>
    /// What a special skill's levels were paid with. A level learned before that was recorded counts as silver at the lower of
    /// the old price (300 x N) and today's, and the rest of today's price as tuition credit: its owner can learn as much again
    /// for nothing, and the old cheap lesson never comes back as more silver than it cost.
    /// </summary>
    private (long Silver, long Credit) PaidFor(UniqueSkillEntry entry)
    {
        if (entry.Paid is { } paid) return (paid, entry.Credit);
        SkillRules rules = Rule.Skills;
        long silver = 0, list = 0;
        for (int level = 1 + LevelKept(entry.Key); level <= entry.Level; level++)
        {
            silver += Math.Min((long)rules.OldStuntPrice * level, rules.StuntPrice(level));
            list += rules.StuntPrice(level);
        }
        return (silver, list - silver);
    }

    /// <summary>What erasing a special skill gives back: today's price of its levels, never more than was paid; free levels give nothing.</summary>
    public (long Silver, long Credit) StuntRefund(UniqueSkillEntry entry)
    {
        long list = 0;
        for (int level = 1 + LevelKept(entry.Key); level <= entry.Level; level++) list += Rule.Skills.StuntPrice(level);
        if (StuntSkill(entry.Key).Length == 0) return (0, 0); // bought with profession points
        (long silver, long credit) = PaidFor(entry);
        silver = Math.Min(silver, list);
        return (silver, Math.Min(credit, list - silver));
    }

    /// <summary>The promotion fee of the place after so many promoted skills.</summary>
    private int PlaceFee(int promoted) => promoted >= Rule.Skills.FreePromotions ? Rule.Skills.PaidPromotionFee : Rule.Skills.PromotionFee;

    /// <summary>What giving up one place brings: its fee, as PromotionCost would ask it again. A fee nobody recorded (an older
    /// save, a promotion given by a GM) comes back as a free promotion instead of silver.</summary>
    private (long Silver, int Free) PlaceRefund()
    {
        int fee = PlaceFee(Character.AdvancedSkills.Count - 1);
        return fee <= 0 ? (0, 0) : Character.PromotionFees >= fee ? (fee, 0) : (0, 1);
    }

    /// <summary>The special skills of a skill (or ResetAll) that a reset would take anything from.</summary>
    private List<UniqueSkillEntry> Erasable(string skill)
        => Character.UniqueSkills.Where(entry => StuntSkill(entry.Key) is { Length: > 0 } of && (skill == ResetAll || of == skill) && entry.Level > LevelKept(entry.Key)).ToList();

    /// <summary>A promoted skill that can go back; the one every captain is born with cannot (it comes back at the next login).</summary>
    private bool Demotable(string skill) => Character.AdvancedSkills.Contains(skill) && skill != Rule.Skills.BornPromoted;

    private void SendResetList()
    {
        var parts = new List<string> { "" };
        void Add(string entry)
        {
            if (parts[^1].Length + entry.Length > TutorListLength) parts.Add("");
            parts[^1] += entry;
        }
        foreach (UniqueSkillEntry entry in Erasable(ResetAll))
        {
            (long silver, long credit) = StuntRefund(entry);
            Add($" S {entry.Key} {StuntSkill(entry.Key)} {entry.Level} {LevelKept(entry.Key)} {silver} {credit}");
        }
        foreach (string pool in WorkPools.Where(pool => WorkPointsSpent(pool) > 0)) Add($" P {pool} - {WorkPointsSpent(pool)} 0 0 0");
        (long fee, int free) = PlaceRefund();
        foreach (string skill in SkillKeys().Where(Demotable))
            Add($" D {skill} - {SkillLevel(skill)} {Math.Min(SkillLevel(skill), Rule.Skills.PhaseOneCap)} {fee} {free}");
        if (Character.TuitionCredit > 0) Add($" C - - 0 0 0 {Character.TuitionCredit}");
        for (int i = 0; i < parts.Count; i++) Send(ChatPackets.Script(0, (i == 0 ? "laReset" : "laReset+") + parts[i]), "(tutor resets)");
    }

    private void EraseSpecialSkills(string which)
    {
        List<UniqueSkillEntry> gone = which == ResetAll || which.StartsWith("SKILL_", StringComparison.Ordinal)
            ? Erasable(which)
            : Erasable(ResetAll).Where(entry => entry.Key == which).ToList();
        if (gone.Count == 0)
        {
            SystemMessage(UniqueSkillLevel(which) > 0 ? "That special skill came with its skill and stays at Level 1." : "There is no special skill to erase.");
            return;
        }
        long silver = gone.Sum(entry => StuntRefund(entry).Silver);
        int points = gone.Sum(entry => entry.Level - LevelKept(entry.Key));
        if (!MayReset(silver) || CannonsHold(gone)) return;
        TakeBack(gone, silver);
        ResetDone($"erases {which}: {points} points, {silver} silver back");
        SystemMessage($"Special skill points free again: {points}. Silver returned: {silver}.", SystemMessageKind.Information);
    }

    private void ResetProfessionPoints(string which)
    {
        List<string> pools = WorkPools.Where(pool => (which == ResetAll || which == pool) && WorkPointsSpent(pool) > 0).ToList();
        if (pools.Count == 0)
        {
            SystemMessage("You have spent no profession points there.");
            return;
        }
        int points = pools.Sum(WorkPointsSpent);
        if (!MayReset(0)) return;
        TakeBack(Character.UniqueSkills.Where(entry => WorkStuntCatalog.Find(entry.Key) is { } stunt && pools.Contains(stunt.Pool)).ToList(), 0);
        ResetDone($"takes {points} profession points back ({string.Join(", ", pools)})");
        SystemMessage($"Profession points free again: {points}. Spend them in the profession window (Ctrl+S).", SystemMessageKind.Information);
    }

    private void DemoteSkill(string key)
    {
        if (!Character.AdvancedSkills.Contains(key))
        {
            SystemMessage("That skill has not been promoted.");
            return;
        }
        if (!Demotable(key))
        {
            SystemMessage($"{Context.Data.NameOf(key)} is promoted from birth and cannot be demoted.");
            return;
        }
        int level = Math.Min(SkillLevel(key), Rule.Skills.PhaseOneCap);
        List<UniqueSkillEntry> gone = Erasable(key);
        (long fee, int free) = PlaceRefund();
        long silver = fee + gone.Sum(entry => StuntRefund(entry).Silver);
        if (!MayReset(silver) || CannonsHold(gone) || GearHolds(key, level)) return;
        Character.AdvancedSkills.Remove(key);
        Character.PromotionFees -= fee;
        Character.PromotionCredit += free;
        SetSkillLevel(key, level);
        Character.SkillExperience.Remove(key);
        TakeBack(gone, silver);
        ResetDone($"demotes {key}, {silver} silver back");
        SystemMessage($"{Context.Data.NameOf(key)} is back at Level {level}, and its special skills are erased.", SystemMessageKind.Information);
    }

    /// <summary>Whether a reset may happen now that brings so much silver.</summary>
    private bool MayReset(long silver)
    {
        string refusal = InCombat || Hp <= 0 ? "Not during a fight. Come back when you have caught your breath."
            : StallOpen || Trading ? "Finish your trade first."
            : Money + silver > Rule.Economy.SilverCap ? "Your purse cannot hold so much silver. Take some to the bank first." : "";
        if (refusal.Length > 0) SystemMessage(refusal, SystemMessageKind.Prompt);
        return refusal.Length == 0;
    }

    /// <summary>Guns above grade 1 need Cannon Fight at their grade to be mounted, so it cannot go while they are.</summary>
    private bool CannonsHold(List<UniqueSkillEntry> gone)
    {
        if (gone.All(entry => entry.Key != "US_CANNON")) return false;
        int[] counts = [Character.CannonsLeft, Character.CannonsRight];
        for (int side = 0; side < 2; side++)
        {
            if (counts[side] <= 0 || SideCannon(side) is not { Grade: > 1 } cannon) continue;
            SystemMessage($"Take the {Context.Data.NameOf(cannon.Name)} off your ship first: it needs Cannon Fight Level {cannon.Grade}.", SystemMessageKind.Prompt);
            return true;
        }
        return false;
    }

    /// <summary>Worn gear and ship equipment that ask for more of a skill than would be left.</summary>
    private bool GearHolds(string skill, int level)
    {
        IEnumerable<string> worn = (Character.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values.Select(item => item.Name) ?? [])
            .Concat([Character.ShipRam, Character.ShipHook, Character.ShipThrower, Character.ShipNet?.Name ?? ""]);
        // a pair asks for a level in both weapon skills
        if (level < Rule.Combat.OffHandSkillLevel && OffHandWeapon is { } pistol && (skill == OffHandSkill || skill == FightingSkill()))
        {
            SystemMessage($"Take off the {Context.Data.NameOf(pistol.Name)} first: it needs {Context.Data.NameOf(skill)} Level {Rule.Combat.OffHandSkillLevel}.", SystemMessageKind.Prompt);
            return true;
        }
        foreach (string name in worn.Where(name => name.Length > 0))
        {
            if (ItemCatalog.Find(name) is not { } item) continue;
            int needed = item.TryGetValue("NeedSkill", out object? need) && need as string == skill ? ItemCatalog.Number(name, "NeedSkillLevel") : 0;
            if (item.TryGetValue("NeedAnySkill", out object? any) && any is string list && list.Split(',') is { } keys && keys.Contains(skill)
                && ItemCatalog.Number(name, "NeedAnySkillLevel") is int least && keys.All(key => key == skill || SkillLevel(key) < least))
                needed = Math.Max(needed, least);
            if (needed <= level) continue;
            SystemMessage($"Take off the {Context.Data.NameOf(name)} first: it needs {Context.Data.NameOf(skill)} Level {needed}.", SystemMessageKind.Prompt);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Takes special skills back with all that hangs on them. The record comes first and whole (skills, shortcuts of both bars,
    /// auto skills, purse), so no save in between can keep a half of it; then cooldowns, states and buffs end.
    /// </summary>
    private void TakeBack(List<UniqueSkillEntry> gone, long silver)
    {
        var lost = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (UniqueSkillEntry entry in gone)
        {
            Character.TuitionCredit += StuntRefund(entry).Credit;
            if (LevelKept(entry.Key) is > 0 and int kept)
            {
                entry.Level = kept;
                (entry.Paid, entry.Credit) = (0, 0);
                continue;
            }
            Character.UniqueSkills.Remove(entry);
            lost.Add(entry.Key);
            // learned again it goes onto the bar again, like any new special skill
            Character.ShortcutsOffered.Remove(OfferTag(false, entry.Key));
            Character.ShortcutsOffered.Remove(OfferTag(true, entry.Key));
        }
        bool bars = false, autos = false;
        foreach (Dictionary<int, ShortcutEntry> bar in new[] { Character.Shortcuts, Character.SeaShortcuts ?? [] })
            foreach (int cell in bar.Where(pair => lost.Contains(pair.Value.Name)).Select(pair => pair.Key).ToList()) bars |= bar.Remove(cell);
        foreach (int slot in Character.AutoSkills.Where(pair => lost.Contains(pair.Value)).Select(pair => pair.Key).ToList()) autos |= Character.AutoSkills.Remove(slot);
        SetMoney(Money + silver);

        foreach (UniqueSkillEntry entry in gone)
            if (_skillReady.Remove(entry.Key)) Send(ChatPackets.Script(0, $"UniqueSkillReload {entry.Key} 0"), "(special skill cooldown over)");
        foreach (string key in lost)
        {
            if (StuntStates.TryGetValue(key, out string? state)) EndState(state);
            if (SupportBuffs.TryGetValue(key, out string? support)) RemoveBuff(support);
            foreach (string buff in _buffs.Values.Where(active => active.Source.Equals("work stunt " + key, StringComparison.OrdinalIgnoreCase)).Select(active => active.Definition.Key).ToList())
                RemoveBuff(buff);
        }
        if (lost.Contains("WORK_USKILL_LD")) _comboUntil = 0;
        if (lost.Contains("WORK_USKILL_LS")) _potshotUntil = 0;
        if (lost.Contains("WORK_USKILL_MH")) _reducedThreatUntil = 0;
        if (lost.Contains("WORK_USKILL_XS")) _sacrificeTicks = 0;
        if (bars) SendShortcuts();
        if (autos) SendAutoSkills(confirm: false);
    }

    /// <summary>One save for the whole reset, then everything the points reach is shown anew.</summary>
    private void ResetDone(string what)
    {
        Bounties.RatingReset(this);
        TutorDone(what);
        RefreshWorkProperties();
        RefreshCannonArcs();
    }
}
