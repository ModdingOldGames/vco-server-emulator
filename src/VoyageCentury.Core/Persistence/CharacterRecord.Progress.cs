namespace VoyageCentury.Core.Persistence;

public sealed class UniqueSkillEntry
{
    public string Key { get; set; } = "";
    public int Level { get; set; } = 1;
    /// <summary>Silver paid to Skill Tutors for these levels: what erasing them gives back. Null: learned before this was
    /// recorded (ClientSession.SkillReset PaidFor). Levels that came free add nothing.</summary>
    public long? Paid { get; set; }
    /// <summary>The part of the lessons paid with tuition credit (CharacterRecord.TuitionCredit).</summary>
    public long Credit { get; set; }
}

public sealed class QuestProgress
{
    public int Id { get; set; }
    public int Count { get; set; }
    public string Date { get; set; } = "";
    /// <summary>Kills per target of a quest with several (QuestDefinition.Targets), by target name.</summary>
    public Dictionary<string, int>? Counts { get; set; }
    /// <summary>Carrying quests (EconomyRules.PartialQuestDelivery): goods handed in so far.</summary>
    public int Delivered { get; set; }
    /// <summary>Completed entries: when (Unix seconds), for quests with a cooldown (daily / 8-hour quests); 0 = unknown.</summary>
    public long At { get; set; }
    public int AllianceStep { get; set; }
    /// <summary>Which demands the captain took the task with: 0 = before the Merchant Guild's tasks went back to the 0.70 text
    /// (2026-12-24), 1 = before 25 Ares errands went back to the 0.70 journal (2026-12-25), so an old one asks for what it
    /// asked then (QuestBook.TaskOf); <see cref="CurrentTerms"/> = today's.</summary>
    public int Terms { get; set; }

    public const int CurrentTerms = 2;
    /// <summary>Silver carried and banked when the task was taken (QuestDefinition.Gain).</summary>
    public long Wealth { get; set; }
    /// <summary>When a step that has to wait (QuestDefinition.WaitDays) can be handed in, in Unix seconds. 0 = at once: steps
    /// without a wait, and those taken before there were waits (2026-12-25).</summary>
    public long ReadyAt { get; set; }
    /// <summary>Treasures a map has already been led to for this task (ClientSession.QuestFinds): once each. Null in older saves.</summary>
    public List<string>? Mapped { get; set; }
}

/// <summary>
/// A tamed pet (docs/pets.md). It lives inside its whistle (ItemStack.Pet): trading, mailing or storing the whistle moves
/// the pet with it. Growth values are rolled once at capture [IGG 2008: "randomly chosen at level 1, then fixed"].
/// </summary>
public sealed class PetRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>Species key (pets.json Species.Key, the client's IDName_Pet0030 "Tamable Red Fox").</summary>
    public string Kind { get; set; } = "";
    public int Level { get; set; } = 1;
    public int Experience { get; set; }
    /// <summary>Satiation 0-100 (property gorge).</summary>
    public int Gorge { get; set; } = 80;
    /// <summary>Health degree 0-100 (property health), not HP.</summary>
    public int Health { get; set; } = 100;
    public int Appetency { get; set; } = 50;
    /// <summary>Loyalty 0-100 (property fealty).</summary>
    public int Fealty { get; set; } = 60;
    public int Life { get; set; } = 100;
    public int Hp { get; set; } = -1;
    /// <summary>Per-level growth: HP points, the others in tenths of a point (attack, defence, hit, dodge).</summary>
    public int HpGrowth { get; set; } = 46;
    public int AttackGrowth { get; set; } = 20;
    public int DefenceGrowth { get; set; } = 20;
    public int HitGrowth { get; set; } = 20;
    public int DodgeGrowth { get; set; } = 20;
    /// <summary>Minutes the pet has been out (property ExistTime).</summary>
    public long MinutesOut { get; set; }
    /// <summary>Learned skills: family ("1*Pet_A", "2*Hanhua") -> key of the learned level ("2*Hanhua&amp;2").</summary>
    public Dictionary<string, string> Skills { get; set; } = [];
    /// <summary>Pet bar auto-release slots 0-3 -> skill key.</summary>
    public Dictionary<int, string> AutoSkills { get; set; } = [];
    public bool AutoRelease { get; set; } = true;
    /// <summary>Gear: dlgPet PetEquip cell -> article.</summary>
    public Dictionary<int, ItemStack> Equipment { get; set; } = [];
    /// <summary>The pet's own bag (pet enlargement bags open slots 1..BagSlots).</summary>
    public Dictionary<int, ItemStack> Bag { get; set; } = [];
    public int BagSlots { get; set; }
    /// <summary>UTC ticks until the dead pet can be summoned again (0 = alive).</summary>
    public long DeadUntil { get; set; }
    /// <summary>Skill states and cooldowns: skill family -> UTC ticks.</summary>
    public Dictionary<string, long> StateUntil { get; set; } = [];
    public Dictionary<string, long> ReadyAt { get; set; } = [];
    /// <summary>Auto recover (dlgPetRecover): feed below / medicate below, 0 = off.</summary>
    public int AutoFeedBelow { get; set; }
    public int AutoHealthBelow { get; set; }
    public int AutoHpBelow { get; set; }
    public bool Out { get; set; }
    public bool Revealed { get; set; }

    public PetRecord Clone()
    {
        var copy = (PetRecord)MemberwiseClone();
        copy.Skills = new(Skills);
        copy.AutoSkills = new(AutoSkills);
        copy.Equipment = Equipment.ToDictionary(p => p.Key, p => p.Value.Clone());
        copy.Bag = Bag.ToDictionary(p => p.Key, p => p.Value.Clone());
        copy.StateUntil = new(StateUntil);
        copy.ReadyAt = new(ReadyAt);
        return copy;
    }
}

public sealed partial class CharacterRecord
{
    public Dictionary<string, int> LearnedSkills { get; set; } = [];
    public Dictionary<string, int> SkillExperience { get; set; } = [];
    public Dictionary<int, ItemStack> Warehouse { get; set; } = [];
    public int GamePoints { get; set; }
    public SortedSet<string> AdvancedSkills { get; set; } = [];
    /// <summary>Silver paid for the promotions held now; demoting gives it back.</summary>
    public long PromotionFees { get; set; }
    /// <summary>Paid places given up whose fee is not on record: so many promotions cost nothing.</summary>
    public int PromotionCredit { get; set; }
    /// <summary>Worth of erased special skills beyond the silver paid for them (bought when lessons were cheaper): it pays for
    /// lessons only and never turns into silver.</summary>
    public long TuitionCredit { get; set; }
    public List<UniqueSkillEntry> UniqueSkills { get; set; } = [];
    /// <summary>Drawings and recipe books learned (right-click in the bag): the recipes they teach show in the Compose window.</summary>
    public SortedSet<string> Drawings { get; set; } = [];
    public List<QuestProgress> Quests { get; set; } = [];
    public List<QuestProgress> CompletedQuests { get; set; } = [];
    // Regional fieldwork. Named findings already persist in Discoveries.
    public Dictionary<string, int> ExplorationCounts { get; set; } = [];
    public HashSet<string> ExplorationClaims { get; set; } = [];
    /// <summary>Placeholder pet of the pre-taming server (an NPC handed everyone one): dropped on login (docs/pets.md).</summary>
    public PetRecord? Pet { get; set; }
    /// <summary>Id of the pet now out (its whistle is in the bag), "" when none.</summary>
    public string PetOut { get; set; } = "";
    public List<ItemStack> PetRoster { get; set; } = [];
    public int PetCapacity { get; set; } = 10;
}
