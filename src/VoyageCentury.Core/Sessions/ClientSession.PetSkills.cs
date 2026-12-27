using System.Numerics;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Pet skills, gear and bag (docs/pets.md "Skills", "Equipment"): the five basic actions of the 0.70 pet skill page
/// (shortcut keys of resource/ini/window/shortcut/-1001.ini, "PetSkill &lt;key&gt;"): Frenzy 1*Pet_A, Alert 1*Pet_D, Yelling
/// 2*Hanhua&amp;1-3, Treasure Hunting 3*tanbao&amp;1-5, Sense 4*ganying, learned from the Pet_SB manuals; the pet bar's four
/// auto-release slots; the five gear cells of dlgPet; the pet bag opened by pet enlargement bags.
/// </summary>
public sealed partial class ClientSession
{
    public const int PetEquipCollar = 0;
    public const int PetEquipLeash = 1;
    public const int PetEquipNameplate = 2;
    public const int PetEquipBlood = 3;
    public const int PetEquipFeet = 4;

    private bool PetStateOn(PetRecord pet, string family) => pet.StateUntil.TryGetValue(family, out long until) && until > GameClock.UtcNow.Ticks;

    private bool PetSkillReady(PetRecord pet, string family) => !pet.ReadyAt.TryGetValue(family, out long ready) || ready <= GameClock.UtcNow.Ticks;

    /// <summary>A Pet_SB manual teaches the pet at your side its skill (a higher level replaces the lower one) [client].</summary>
    public bool LearnPetSkill(int index, PetItem manual)
    {
        PetRecord? pet = ActivePet;
        if (pet != null && SpeciesOf(pet)?.Sea == true) { SystemMessage("Sea pets cannot use land gear or skills."); return false; }
        if (pet == null)
        {
            SystemMessage("Call the pet you want to teach first.");
            return false;
        }
        if (!PetBook.SkillsByKey.TryGetValue(manual.Skill, out PetSkillDefinition? skill)) return false;
        string family = PetCatalog.Family(skill.Key);
        if (pet.Skills.TryGetValue(family, out string? known) && PetBook.SkillsByKey.GetValueOrDefault(known) is { } old && old.Level >= skill.Level)
        {
            SystemMessage($"{pet.Name} already knows {old.Name}.");
            return false;
        }
        if (skill.Level > 1 && (known == null || PetBook.SkillsByKey.GetValueOrDefault(known)?.Level != skill.Level - 1))
        {
            SystemMessage($"{pet.Name} must learn level {skill.Level - 1} first.");
            return false;
        }
        TakeFromBag(index, 1, "(pet skill book)");
        pet.Skills[family] = skill.Key;
        foreach (int slot in pet.AutoSkills.Where(p => PetCatalog.Family(p.Value) == family).Select(p => p.Key).ToList()) pet.AutoSkills[slot] = skill.Key;
        Save();
        SystemMessage($"{pet.Name} has learned {skill.Name}.", SystemMessageKind.Upgrade);
        SendPetInfo(pet);
        return true;
    }

    /// <summary>"csForgetPetSkill &lt;key or family&gt;" (dlgPet btnForgetSkill): the pet forgets the skill.</summary>
    public void ForgetPetSkill(string key)
    {
        PetRecord? pet = ActivePet;
        if (pet == null) return;
        string family = PetCatalog.Family(key);
        if (int.TryParse(key, out int row)) family = pet.Skills.Keys.OrderBy(k => k, StringComparer.Ordinal).ElementAtOrDefault(row) ?? "";
        if (!pet.Skills.Remove(family))
        {
            SystemMessage($"{pet.Name} does not know that skill.");
            return;
        }
        foreach (int slot in pet.AutoSkills.Where(p => PetCatalog.Family(p.Value) == family).Select(p => p.Key).ToList()) pet.AutoSkills.Remove(slot);
        Save();
        SystemMessage($"{pet.Name} has forgotten the skill.");
        SendPetInfo(pet);
        Send(ChatPackets.Script(0, "scSkillUpdate " + PetAutoSkillList(pet)), "(pet auto skills)");
    }

    /// <summary>"PetSkill &lt;key&gt; [player]" (pet skill page, pet bar, shortcut bar): uses the pet's learned level of the family.</summary>
    public bool UsePetSkill(string key, string argument = "", bool auto = false)
    {
        PetRecord? pet = ActivePet;
        if (pet != null && SpeciesOf(pet)?.Sea == true) { SystemMessage("Sea pets cannot use land gear or skills."); return false; }
        if (pet == null)
        {
            if (!auto) SystemMessage("Your pet is not with you.");
            return false;
        }
        string family = PetCatalog.Family(key);
        if (!pet.Skills.TryGetValue(family, out string? learned) || !PetBook.SkillsByKey.TryGetValue(learned, out PetSkillDefinition? skill))
        {
            if (!auto) SystemMessage($"{pet.Name} has not learned that skill: teach it with a skill book from the Pet Merchant.");
            return false;
        }
        if (!PetSkillReady(pet, family))
        {
            if (!auto) SystemMessage($"{skill.Name} is cooling down ({(int)Math.Ceiling(TimeSpan.FromTicks(pet.ReadyAt[family] - GameClock.UtcNow.Ticks).TotalMinutes)} min).");
            return false;
        }
        if (pet.Fealty < PetRule.ObedientFealty)
        {
            if (!auto) SystemMessage($"{pet.Name} ignores you: its loyalty is too low.");
            return false;
        }
        bool used = skill.Kind switch
        {
            "frenzy" or "alert" => StartPetState(pet, skill, family),
            "yelling" => PetYell(pet, skill, family, auto),
            "treasure" => PetHuntTreasure(pet, skill, auto),
            "sense" => PetSense(argument),
            _ => false,
        };
        if (!used) return false;
        pet.ReadyAt[family] = GameClock.UtcNow.AddSeconds(skill.Seconds + skill.Cooldown).Ticks;
        Save();
        if (!auto) SendPetInfo(pet);
        return true;
    }

    /// <summary>Frenzy and Alert: a 20 minute state [client]; one replaces the other (same type) [IGG 2008].</summary>
    private bool StartPetState(PetRecord pet, PetSkillDefinition skill, string family)
    {
        foreach (string other in new[] { "1*Pet_A", "1*Pet_D" }.Where(f => f != family)) pet.StateUntil.Remove(other);
        pet.StateUntil[family] = GameClock.UtcNow.AddSeconds(skill.Seconds).Ticks;
        SystemMessage(skill.Kind == "frenzy" ? $"{pet.Name} is enraged: it attacks enemies within 10 m for 20 minutes."
            : $"{pet.Name} is alert: it attacks enemies within 10 m who attack you, for 20 minutes.");
        return true;
    }

    /// <summary>Yelling: with a stall open, the pet announces the first 1/3/5 article names and the stall's place (city chat)
    /// at once and every 20 minutes while the state lasts [client].</summary>
    private bool PetYell(PetRecord pet, PetSkillDefinition skill, string family, bool auto)
    {
        if (!StallOpen)
        {
            if (!auto) SystemMessage("Yelling only works while your stall is open.");
            return false;
        }
        pet.StateUntil[family] = GameClock.UtcNow.AddSeconds(skill.Seconds).Ticks;
        _petNextYellAt = 0;
        PetYellNow(pet, skill);
        return true;
    }

    private long _petNextYellAt;

    private void PetYellNow(PetRecord pet, PetSkillDefinition skill)
    {
        List<string> wares = StallWares().Take(Math.Max(1, skill.Items)).Select(Context.Data.NameOf).ToList();
        if (wares.Count == 0) return;
        (float x, float z) = Mover?.Now() ?? (0, 0);
        string text = $"{pet.Name} ({Name}'s stall at {x:0},{z:0}): {string.Join(", ", wares)}!";
        foreach (ClientSession other in Context.World.InScene(Scene).Where(s => s.Copy == Copy))
            other.Send(UiPackets.ChannelChat(ChatChannel.City, pet.Name, "", text), "(pet yelling)");
        _petNextYellAt = GameClock.TickCount64 + Math.Max(60, skill.Seconds) * 1000L;
        Log.Info(Tag, $"{Name}'s pet yells: {text}");
    }

    /// <summary>The article names on sale at the own stall, in slot order.</summary>
    private IEnumerable<string> StallWares() => _stall.OrderBy(p => p.Key).Where(p => !p.Value.Buying).Select(p => p.Value.Name).Distinct();

    /// <summary>Treasure hunting: within 10 yards of the centre of a treasure on one of your maps, a 30-70% chance to find it
    /// (the pet digs it up) [client]; 5 minute cooldown either way.</summary>
    private bool PetHuntTreasure(PetRecord pet, PetSkillDefinition skill, bool auto)
    {
        TreasureBook book = Treasures;
        if (!book.Present) return false;
        var here = TreasureMaps.Select(m => (Map: m, Spot: book.Spots.GetValueOrDefault(m.Spot)))
            .Where(p => p.Spot != null && p.Spot.Scene == Scene)
            .Select(p => (p.Map, Spot: p.Spot!, Distance: MathF.Sqrt((p.Spot!.X - _petX) * (p.Spot.X - _petX) + (p.Spot.Z - _petZ) * (p.Spot.Z - _petZ))))
            .OrderBy(p => p.Distance).FirstOrDefault();
        if (auto && (here.Spot == null || here.Distance > skill.Range)) return false;
        if (here.Spot == null || here.Distance > skill.Range || !CombatRules.Chance(skill.Percent))
        {
            SystemMessage($"{pet.Name} sniffs around but finds nothing.");
            return true;
        }
        SystemMessage($"{pet.Name} scratches at the ground: something is buried here!", SystemMessageKind.Gain);
        DigTreasure(here.Map, here.Spot);
        return true;
    }

    /// <summary>Sense: teleports to the named player (on land, not in a battle copy) [client]; 12 hour cooldown.</summary>
    private bool PetSense(string name)
    {
        name = name.Replace('\u0003', ' ').Trim();
        if (name.Length == 0)
        {
            Send(ChatPackets.Script(PetObjectId, "scPetSense"), "(sense dialog)");
            return false;
        }
        ClientSession? target = Context.World.FindPlayer(name);
        if (target == null || !target.InWorld || target == this)
        {
            SystemMessage($"{name} cannot be sensed now.");
            return false;
        }
        if (target.AtSea || target.Copy != 0 || target.Imprisoned || Imprisoned || AtSea)
        {
            SystemMessage($"Your pet cannot lead you to {target.Name} there.");
            return false;
        }
        if (GoodsForbidJourney(target.Scene)) return false;
        (float x, float z) = target.Mover!.Now();
        SystemMessage($"Your pet senses {target.Name} and leads you there.");
        if (target.Scene == Scene) TeleportTo(x + 1, z + 1);
        else Travel(target.Scene, new Vector3(x + 1, target.Height, z + 1));
        return true;
    }

    // ---------------------------------------------------------------- the pet bar's auto-release slots

    public string PetAutoSkillList(PetRecord pet)
        => string.Join(",", Enumerable.Range(0, AutoSkillSlots).Select(i => pet.AutoSkills.GetValueOrDefault(i, "")));

    /// <summary>"csAddAutoSkill &lt;pet skill&gt; &lt;slot&gt;" while a pet is out: the slot fires the skill after each cooldown
    /// ("Automatically releases after each cooldown" [IGG 2008]). False for a key that is not a pet skill.</summary>
    private bool TryAddPetAutoSkill(string key, int slot, out string message)
    {
        message = "";
        PetRecord? pet = ActivePet;
        string family = PetCatalog.Family(key);
        if (pet == null || !PetBook.Skills.Any(s => PetCatalog.Family(s.Key) == family)) return false;
        if (slot < 0 || slot >= AutoSkillSlots || !pet.Skills.TryGetValue(family, out string? learned))
        {
            Send(ChatPackets.Script(0, "scSkillSet 0"), "(auto skill refused)");
            message = $"{pet.Name} has not learned that skill.";
            return true;
        }
        foreach (int other in pet.AutoSkills.Where(p => PetCatalog.Family(p.Value) == family).Select(p => p.Key).ToList()) pet.AutoSkills.Remove(other);
        pet.AutoSkills[slot] = learned;
        Save();
        Send(ChatPackets.Script(0, "scSkillSet 1"), "(auto skill confirmed)");
        Send(ChatPackets.Script(0, "scSkillUpdate " + PetAutoSkillList(pet)), "(pet auto skills)");
        UpdatePet(new PropertyBag { ["AutoSkillList"] = PetAutoSkillList(pet) });
        message = $"Auto skill slot {slot}: {PetBook.SkillsByKey[learned].Name}.";
        return true;
    }

    private bool TryRemovePetAutoSkill(int slot, out string message)
    {
        message = "";
        PetRecord? pet = ActivePet;
        if (pet == null || !pet.AutoSkills.Remove(slot)) return false;
        Save();
        Send(ChatPackets.Script(0, "scSkillSet 1"), "(auto skill confirmed)");
        Send(ChatPackets.Script(0, "scSkillUpdate " + PetAutoSkillList(pet)), "(pet auto skills)");
        UpdatePet(new PropertyBag { ["AutoSkillList"] = PetAutoSkillList(pet) });
        message = $"Auto skill slot {slot} cleared.";
        return true;
    }

    /// <summary>Each second: states run out, the yelling repeats, the auto slots release their skills when ready.</summary>
    private void TickPetSkills(PetRecord pet)
    {
        long now = GameClock.UtcNow.Ticks;
        foreach (string family in pet.StateUntil.Where(p => p.Value <= now).Select(p => p.Key).ToList())
        {
            pet.StateUntil.Remove(family);
            SystemMessage($"{pet.Name}'s {PetBook.SkillsByKey.GetValueOrDefault(pet.Skills.GetValueOrDefault(family, family))?.Name ?? "state"} wears off.");
        }
        if (pet.Skills.TryGetValue("2*Hanhua", out string? yell) && PetStateOn(pet, "2*Hanhua") && StallOpen && _petNextYellAt > 0
            && GameClock.TickCount64 >= _petNextYellAt && PetBook.SkillsByKey.TryGetValue(yell, out PetSkillDefinition? yelling))
            PetYellNow(pet, yelling);
        if (!pet.AutoRelease || Hp <= 0) return;
        foreach ((int _, string key) in pet.AutoSkills.OrderBy(p => p.Key))
        {
            string family = PetCatalog.Family(key);
            if (family == "4*ganying" || PetStateOn(pet, family) || !PetSkillReady(pet, family)) continue;
            if (UsePetSkill(key, auto: true)) return;
        }
    }

    // ---------------------------------------------------------------- gear

    /// <summary>Right-click pet gear with the pet out: it goes into its cell (the old piece back to the bag); the pet's level
    /// must reach the piece's [estimate]; numtostring.ini [dlgpet] 3 refuses the rest.</summary>
    public bool EquipPet(int index)
    {
        PetRecord? pet = ActivePet;
        if (pet != null && SpeciesOf(pet)?.Sea == true) { SystemMessage("Sea pets cannot use land gear or skills."); return false; }
        if (pet == null || !Items.TryGetValue(index, out ItemStack? item) || PetBook.Item(item.Name) is not { Kind: PetItemKind.Equipment } gear)
        {
            SystemMessage("Call the pet you want to dress first.");
            return false;
        }
        if (pet.Level < gear.PetLevel || gear.Slot is < 0 or > 4)
        {
            SystemMessage("The pet selected by the whistle is not fit for the pet equipment.");
            return false;
        }
        ItemStack piece = item.Clone();
        piece.Amount = 1;
        // the piece worn so far needs a place: the one this piece leaves, or another
        if (pet.Equipment.TryGetValue(gear.Slot, out ItemStack? worn) && !(item.Amount == 1 && !Unstackable(worn.Name)) && !HasRoomFor(worn.Name, 1, worn))
        {
            SystemMessage("Your bag is full.", SystemMessageKind.Prompt);
            return false;
        }
        TakeFromBag(index, 1, "(pet gear on)");
        if (pet.Equipment.Remove(gear.Slot, out ItemStack? old)) ReceiveIntoBag(old.Name, old.Photo, 1, "(pet gear off)", old);
        pet.Equipment[gear.Slot] = piece;
        pet.Hp = Math.Min(pet.Hp, PetStats(pet).MaxHp);
        Save();
        UpdatePet(PetProperties(pet));
        SendPetInfo(pet);
        SystemMessage($"{pet.Name} now wears the {Context.Data.NameOf(piece.Name)}.");
        return true;
    }

    /// <summary>"PetUnequip &lt;cell&gt;" (right-click a PetEquip cell of dlgPet): the piece goes back to the bag.</summary>
    public bool UnequipPet(int cell)
    {
        PetRecord? pet = ActivePet;
        if (pet == null || !pet.Equipment.TryGetValue(cell, out ItemStack? piece)) return false;
        if (!HasRoomFor(piece.Name, 1, piece))
        {
            SystemMessage("Your bag is full.");
            return false;
        }
        pet.Equipment.Remove(cell);
        ReceiveIntoBag(piece.Name, piece.Photo, 1, "(pet gear off)", piece);
        pet.Hp = Math.Min(pet.Hp, PetStats(pet).MaxHp); // a nameplate's HP goes with it
        Save();
        UpdatePet(PetProperties(pet));
        SendPetInfo(pet);
        return true;
    }

    // ---------------------------------------------------------------- the pet bag

    /// <summary>A pet enlargement bag: +1 pet bag slot, 10 at most; the pet must be recalled first [client].</summary>
    public bool EnlargePetBag(int index, PetRecord? pet)
    {
        if (ActivePet != null)
        {
            SystemMessage("Call your pet back first, then use it.");
            return false;
        }
        pet ??= OwnedPets().Where(p => p.BagSlots < PetRule.MaxBagSlots).OrderBy(p => p.BagSlots).FirstOrDefault();
        if (pet == null)
        {
            SystemMessage("None of your pets has room for a larger bag.");
            return false;
        }
        if (pet.BagSlots >= PetRule.MaxBagSlots)
        {
            SystemMessage($"{pet.Name}'s bag already has {PetRule.MaxBagSlots} slots.");
            return false;
        }
        TakeFromBag(index, 1, "(pet bag)");
        pet.BagSlots++;
        Save();
        SystemMessage($"{pet.Name}'s bag now has {pet.BagSlots} slot(s).");
        return true;
    }

    /// <summary>"PetBagPut &lt;bag item slot&gt;": the whole stack goes into the out pet's bag.</summary>
    public bool PetBagPut(int index)
    {
        PetRecord? pet = ActivePet;
        if (pet == null || !Items.TryGetValue(index, out ItemStack? item)) return false;
        if (item.Pet != null)
        {
            SystemMessage("A whistle cannot go into a pet's bag.");
            return false;
        }
        int slot = Enumerable.Range(1, pet.BagSlots).FirstOrDefault(s => !pet.Bag.ContainsKey(s));
        if (slot == 0)
        {
            SystemMessage(pet.BagSlots == 0 ? $"{pet.Name} has no bag yet: use a pet enlargement bag." : $"{pet.Name}'s bag is full.");
            return false;
        }
        pet.Bag[slot] = WithReadings(item.Clone());
        TakeFromBag(index, item.Amount, "(into the pet bag)");
        Save();
        RefreshLoad();
        UpdatePet(new PropertyBag { ["PetCurLoad"] = PetLoad(pet) });
        SendPetInfo(pet);
        return true;
    }

    /// <summary>"PetBagTake &lt;pet bag slot&gt;": back into the own bag.</summary>
    public bool PetBagTake(int slot)
    {
        PetRecord? pet = ActivePet;
        if (pet == null || !pet.Bag.TryGetValue(slot, out ItemStack? item)) return false;
        if (!HasRoomFor(item.Name, item.Amount, item))
        {
            SystemMessage("Your bag is full.");
            return false;
        }
        pet.Bag.Remove(slot);
        ReceiveIntoBag(item.Name, item.Photo, item.Amount, "(out of the pet bag)", item);
        Save();
        RefreshLoad();
        UpdatePet(new PropertyBag { ["PetCurLoad"] = PetLoad(pet) });
        SendPetInfo(pet);
        return true;
    }
}
