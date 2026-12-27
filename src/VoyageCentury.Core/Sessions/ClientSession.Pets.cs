using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Pets (docs/pets.md): tamed at the client guide's tame places (ClientSession.PetTaming.cs), kept in their whistles
/// (ItemStack.Pet), one out at a time (Character.PetOut). Right-click a whistle to summon or recall its pet. Care, growth
/// and death follow one ruleset: the IGG English 2008 pet guide, the 2007 IGG introduction where it is silent, the 0.70
/// client for names, slots and item numbers (data/game/pets.json "RuleSources").
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Object id of the own pet: 100000 + the player's (sessions start at 1,000,000, monsters stay below 200,000).</summary>
    private const int PetObjectOffset = 100000;
    private const int LongestPetName = 16;
    private const int Unlimited = -1;

    public int PetObjectId => PetObjectOffset + ObjectId;

    public PetCatalog PetBook => PetCatalog.For(Context.Settings);

    private PetRuleSet PetRule => PetBook.Rules;

    /// <summary>Pet bar order shown by property dictate [RE]: 0 follow, 1 attack, 2 defend.</summary>
    public const int PetDictateFollow = 0;
    public const int PetDictateAttack = 1;
    public const int PetDictateDefend = 2;

    /// <summary>The whistles in the bag that hold a pet (item tab), by slot.</summary>
    public IEnumerable<(int Slot, ItemStack Whistle)> PetWhistles()
        => Items.Where(pair => pair.Value.Pet != null).OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value));

    /// <summary>The pet now at the player's side, null when none (or its whistle left the bag).</summary>
    public PetRecord? ActivePet
        => Character.PetOut.Length == 0 ? null : Character.PetRoster.Concat(Items.Values).FirstOrDefault(item => item.Pet?.Id == Character.PetOut)?.Pet;

    public PetSpecies? SpeciesOf(PetRecord pet) => PetBook.ByKey.GetValueOrDefault(pet.Kind);

    // ---------------------------------------------------------------- whistles

    /// <summary>A new pet of the species with its growth rolled once [IGG 2008]: HP 40-52 a level, the others 0-4.</summary>
    public PetRecord NewPet(PetSpecies species, Random? random = null)
    {
        PetRecord pet = PetBook.Create(species, random);
        pet.Hp = PetStats(pet).MaxHp;
        return pet;
    }

    /// <summary>Puts a whistle holding the pet into a free item-tab slot (one whistle per slot); false when the bag is full.</summary>
    public bool ReceiveWhistle(PetRecord pet, string note)
    {
        PetSpecies? species = SpeciesOf(pet);
        string whistle = species?.Whistle ?? "IDName_call0030";
        int slot = FreeSlotIn(ViewId.BagItems);
        if (slot == 0) return false;
        Items[slot] = new ItemStack { Name = whistle, Photo = Context.Data.PhotoOf(whistle), Amount = 1, Pet = pet };
        Send(ViewPackets.AddItem(ViewId.BagItems, slot, ItemProperties(Items[slot], slot)), note);
        Save();
        return true;
    }

    /// <summary>Gives a pet of the species (GM tools, tests, bots' promotion): its whistle goes into the bag.</summary>
    public PetRecord? GivePet(string speciesKey, int level = 1)
    {
        PetSpecies? species = PetBook.ByKey.GetValueOrDefault(speciesKey)
            ?? PetBook.ByKey.Values.FirstOrDefault(s => s.Name.Equals(speciesKey, StringComparison.OrdinalIgnoreCase));
        if (species == null) return null;
        PetRecord pet = NewPet(species);
        pet.Level = Math.Clamp(level, 1, PetRule.MaxLevel);
        pet.Hp = PetStats(pet).MaxHp;
        return ReceiveWhistle(pet, "(pet whistle)") ? pet : null;
    }

    /// <summary>Right-click on a whistle: summons its pet, or recalls it when it is out.</summary>
    private bool TryUseWhistle(int index, ItemStack item)
    {
        if (item.Pet == null)
        {
            if (PetBook.ByWhistle.GetValueOrDefault(item.Name)?.Sea == true)
            {
                ManagePets("add", index.ToString(), []);
                return true;
            }
            if (!PetBook.IsWhistle(item.Name)) return false;
            SystemMessage("This whistle calls no pet: tame one with its favourite food.");
            return true;
        }
        if (Character.PetOut == item.Pet.Id) DismissPet("(pet recalled)");
        else SummonPet(item.Pet);
        return true;
    }

    public bool SummonPet(PetRecord pet)
    {
        if (SpeciesOf(pet)?.Sea != AtSea)
        {
            SystemMessage(AtSea ? "Land pets stay ashore." : "Call this pet at sea.");
            return false;
        }
        if (Imprisoned || Scene == Pvp.PrisonScene)
        {
            SystemMessage("No pet can be called out in prison.", SystemMessageKind.Prompt);
            return false;
        }
        if (pet.DeadUntil > GameClock.UtcNow.Ticks)
        {
            int minutes = (int)Math.Ceiling(TimeSpan.FromTicks(pet.DeadUntil - GameClock.UtcNow.Ticks).TotalMinutes);
            SystemMessage($"{pet.Name} is still recovering and cannot be called for {minutes} more minute(s).", SystemMessageKind.Prompt);
            return false;
        }
        if (ActivePet is { } current && current != pet) DismissPet("(pet recalled)");
        if (pet.DeadUntil != 0)
        {
            pet.DeadUntil = 0;
            pet.Hp = PetStats(pet).MaxHp;
        }
        if (pet.Hp < 0 || pet.Hp > PetStats(pet).MaxHp) pet.Hp = PetStats(pet).MaxHp;
        pet.Out = true;
        pet.Revealed = true;
        Character.PetOut = pet.Id;
        Save();
        _petTarget = null;
        _petPlayerTarget = null;
        _petStay = false;
        ShowPet();
        foreach (ClientSession other in Others()) ShowPetTo(other);
        SystemMessage($"{pet.Name} comes to your side.");
        Log.Info(Tag, $"{Name} summons {pet.Kind} '{pet.Name}' (level {pet.Level})");
        return true;
    }

    public void DismissPet(string note = "(pet recalled)")
    {
        PetRecord? pet = ActivePet;
        if (pet != null)
        {
            pet.Out = false;
            pet.Gorge = Math.Max(0, pet.Gorge - PetRule.SatiationOnDismiss);
        }
        HidePetObject(note);
        Character.PetOut = "";
        _petTarget = null;
        _petPlayerTarget = null;
        Save();
    }

    /// <summary>
    /// A captain under arrest goes to prison without his pet: hunger runs on beside a prisoner, and a term of 8 hours and more
    /// could cost him the pet for good (the coordinator's order of 2026-12-26). The ordinary recall; the whistle stays where it is.
    /// </summary>
    private void RecallPetForPrison()
    {
        if (ActivePet is not { } pet) return;
        DismissPet();
        SystemMessage($"{pet.Name} goes back to its whistle, as pets stay out of prison. Call it again when you are free.");
    }

    private void HidePetObject(string note)
    {
        if (!InWorld) return;
        Send(ChatPackets.Script(PetObjectId, "scPetHide"), "(pet bar hidden)");
        Send(ScenePackets.RemoveObject(PetObjectId), note);
        ToOthers(ScenePackets.RemoveObject(PetObjectId), note);
    }

    /// <summary>Kept for the old NPC option and tests: summons the first pet, or recalls the one that is out.</summary>
    public void TogglePet()
    {
        if (ActivePet != null)
        {
            DismissPet();
            return;
        }
        if (OwnedPets().FirstOrDefault(p => SpeciesOf(p)?.Sea == AtSea) is { } pet) SummonPet(pet);
        else SystemMessage("You have no pet. Tame one at a tame place with its favourite food (Pet Merchant).");
    }

    /// <summary>Shows the own pet and its bar to the owner (scene entered, summoned).</summary>
    public void ShowPet()
    {
        // the pre-taming placeholder pet (an NPC handed one to everybody) is gone: docs/pets.md
        if (Character.Pet != null)
        {
            Character.Pet = null;
            Save();
        }
        PetRecord? pet = ActivePet;
        if (pet == null)
        {
            if (Character.PetOut.Length > 0)
            {
                Character.PetOut = "";
                Save();
            }
            return;
        }
        if (SpeciesOf(pet)?.Sea != AtSea) { DismissPet(); return; }
        if (Mover == null) return;
        (_petX, _petZ) = Mover.Now();
        _petX += AtSea ? 5 : 1.5f;
        _petZ += AtSea ? 5 : 1.5f;
        ShowPetTo(this);
        // 0.70 dlgPetShortCut [RE]: "scPetShow" with the pet's object id opens the bar, which reads the pet's Photo, HP, MaxHP,
        // dictate, AutoSkillLock and AutoSkillList every 3 seconds; "scPetHide" closes it.
        Send(ChatPackets.Script(PetObjectId, "scPetShow"), "(pet bar)");
        Send(ChatPackets.Script(0, "scSkillUpdate " + PetAutoSkillList(pet)), "(pet auto skills)");
    }

    /// <summary>The pet as another player (or the owner) sees it: an NPC object with the species model, following its owner.</summary>
    public void ShowPetTo(ClientSession viewer)
    {
        PetRecord? pet = ActivePet;
        if (pet == null || Mover == null || SpeciesOf(pet)?.Sea != AtSea || viewer.Scene != Scene || viewer.Copy != Copy) return;
        PetSpecies? species = SpeciesOf(pet);
        viewer.Send(ScenePackets.CreateObject(PetObjectId, ObjectKind.Npc, species?.Model ?? 3320205), "(pet)");
        PropertyBag values = PetProperties(pet);
        if (viewer != this) foreach (string own in values.Keys.Where(key => !PublicPetProperties.Contains(key)).ToList()) values.Remove(own);
        viewer.Send(ScenePackets.ObjectProperties(PetObjectId, values), "(pet properties)");
        viewer.Send(ScenePackets.PlaceObject(PetObjectId, _petX, GroundAt(_petX, _petZ, Height), _petZ), "(place pet)");
        viewer.Send(ScenePackets.ShowObject(PetObjectId), "(show pet)");
    }

    private static readonly HashSet<string> PublicPetProperties = ["Name", "Model", "Photo", "ActionSet", "CollideRadius", "HP", "MaxHP", "RatioHP", "Level", "PetLevel"];

    public void OpenPetWindow()
    {
        Send(ChatPackets.Script(PetObjectId, "OpenPetWnd"), "(pet window)");
        SendPetRoster(Character.PetOut);
    }

    public bool ClickPet(int target)
    {
        if (target != PetObjectId || ActivePet == null) return false;
        OpenPetWindow();
        return true;
    }

    public void RenamePet(string name, PetRecord? selected = null)
    {
        PetRecord? pet = selected ?? ActivePet;
        name = name.Replace('\u0003', ' ').Trim();
        if (pet == null)
        {
            SystemMessage("Summon the pet you want to name first.");
            return;
        }
        if (name.Length == 0)
        {
            // numtostring.ini [dlgpet] 1
            SystemMessage("Pet's name cannot be empty!");
            return;
        }
        pet.Name = Commands.TypedText.Cut(name, LongestPetName);
        Save();
        if (pet == ActivePet) UpdatePet(new PropertyBag { ["Name"] = pet.Name }, everyone: true);
        ShowOnWhistle(pet);
        SendPetInfo(pet);
        SystemMessage($"Your pet is now called {pet.Name}.");
    }

    private void SetPetDictate(int dictate)
    {
        if (Character.PetDictate == dictate) return;
        Character.PetDictate = dictate;
        Save();
        if (PropertyTable.Has("dictate")) UpdatePet(new PropertyBag { ["dictate"] = dictate });
    }

    // ---------------------------------------------------------------- care

    /// <summary>
    /// Each second while a pet is out: HP regenerates 1 per 3 s [IGG 2008], the capture channel runs, the pet follows and
    /// fights (PetCombat), auto skills fire; each minute of the pet's time out the care rules apply (PetMinute).
    /// </summary>
    private void TickPet(long tick)
    {
        TickCapture();
        PetRecord? pet = ActivePet;
        if (pet == null)
        {
            if (Character.PetOut.Length > 0)
            {
                // its whistle left the bag (traded, sold, stored): the pet goes with it
                HidePetObject("(pet gone with its whistle)");
                Character.PetOut = "";
                Save();
            }
            return;
        }
        if (SpeciesOf(pet)?.Sea != AtSea) { DismissPet(); return; }
        if (tick > 0 && tick % Math.Max(1, PetRule.HpRegenSeconds) == 0 && pet.Hp < PetStats(pet).MaxHp) pet.Hp++;
        if (AtSea)
        {
            if (Mover != null)
            {
                var (x, z) = Mover.Now();
                FollowOwner(pet, x, z);
            }
        }
        else
        {
            TickPetCombat(pet);
            if (ActivePet == null) return;
            TickPetSkills(pet);
        }
        if (tick > 0 && tick % 60 == 0) PetMinute(pet);
        else if (tick % 3 == 0) UpdatePet(new PropertyBag { ["HP"] = pet.Hp, ["RatioHP"] = 100 * pet.Hp / Math.Max(1, PetStats(pet).MaxHp) }, everyone: true);
    }

    /// <summary>
    /// One minute of the pet's time out: satiation -1 [IGG 2008]; full (70-100) +1 loyalty every 30 minutes, hungry (0-49)
    /// -1 loyalty every 5 minutes [IGG 2007]; health -1 every 15 minutes [IGG 2008] (0 = death); 1 EXP [IGG 2008]; the auto
    /// recover thresholds (dlgPetRecover) feed and medicate from the bag. Loyalty 0: the pet flees for good.
    /// </summary>
    private void PetMinute(PetRecord pet)
    {
        PetRuleSet rules = PetRule;
        pet.MinutesOut++;
        long minute = pet.MinutesOut;
        pet.Gorge = Math.Max(0, pet.Gorge - rules.SatiationPerMinute);
        if (pet.Gorge >= rules.FullFrom && minute % Math.Max(1, rules.FullLoyaltyMinutes) == 0) pet.Fealty = Math.Min(100, pet.Fealty + 1);
        else if (pet.Gorge < rules.HungryBelow && minute % Math.Max(1, rules.HungryLoyaltyMinutes) == 0)
        {
            pet.Fealty = Math.Max(0, pet.Fealty - 1);
            if (pet.Fealty % 10 == 0) SystemMessage($"{pet.Name} is hungry and grows disloyal. Feed it its favourite food.", SystemMessageKind.Prompt);
        }
        if (minute % Math.Max(1, rules.HealthLossMinutes) == 0) pet.Health = Math.Max(0, pet.Health - 1);
        AutoRecoverPet(pet);
        if (pet.Fealty <= 0)
        {
            PetRunsAway(pet);
            return;
        }
        if (pet.Health <= 0)
        {
            PetDies(pet, "its health gave out");
            return;
        }
        PetGainExperience(rules.ExperiencePerMinute);
        UpdatePet(PetProperties(pet));
    }

    /// <summary>The pet's minutes out, for tests and GM tools (the second ticks in between are skipped).</summary>
    public void PetMinutes(int minutes)
    {
        for (int i = 0; i < minutes && ActivePet is { } pet; i++) PetMinute(pet);
    }

    /// <summary>A pet whose loyalty reaches 0 leaves its owner for good, and its whistle with it [client tooltip petnear].</summary>
    private void PetRunsAway(PetRecord pet)
    {
        HidePetObject("(pet runs away)");
        Character.PetOut = "";
        Character.PetRoster.RemoveAll(i => i.Pet == pet);
        foreach ((int slot, ItemStack whistle) in PetWhistles().Where(w => w.Whistle.Pet == pet).ToList())
            TakeFromBag(slot, 1, "(the whistle is useless now)");
        Save();
        SystemMessage($"{pet.Name} has lost all loyalty and flees forever.", SystemMessageKind.Prompt);
        Log.Info(Tag, $"{Name}'s pet {pet.Kind} '{pet.Name}' runs away");
    }

    /// <summary>HP 0 or health 0: the pet dies, loses 12 loyalty and cannot be called for 5 minutes [IGG 2008].</summary>
    private void PetDies(PetRecord pet, string why)
    {
        pet.Hp = 0;
        pet.Fealty = Math.Max(0, pet.Fealty - PetRule.DeathFealtyLoss);
        pet.DeadUntil = GameClock.UtcNow.AddSeconds(PetRule.DeathWaitSeconds).Ticks;
        if (pet.Health <= 0) pet.Health = 1;
        pet.Out = false;
        HidePetObject("(pet dies)");
        Character.PetOut = "";
        _petTarget = null;
        Save();
        SystemMessage($"{pet.Name} has died ({why}). Its loyalty falls by {PetRule.DeathFealtyLoss}; it can be called again in {PetRule.DeathWaitSeconds / 60} minutes.", SystemMessageKind.Battle);
        if (pet.Fealty <= 0)
        {
            Character.PetRoster.RemoveAll(i => i.Pet == pet);
            foreach ((int slot, ItemStack _) in PetWhistles().Where(w => w.Whistle.Pet == pet).ToList()) TakeFromBag(slot, 1, "(the whistle is useless now)");
            Save();
            SystemMessage($"{pet.Name} has lost all loyalty and flees forever.", SystemMessageKind.Prompt);
        }
    }

    /// <summary>Foods the species eats: its family's favourite food (the capture food) [client], meat for the carnivores [estimate].</summary>
    public bool PetEats(PetRecord pet, string item)
    {
        PetSpecies? species = SpeciesOf(pet);
        if (species == null) return false;
        if (item == species.Bait) return true;
        return species.EatsMeat && item == MeatItem;
    }

    /// <summary>Meat (namelist IDName00004621), a monster drop.</summary>
    public const string MeatItem = "IDName00004621";

    /// <summary>Feeds the out pet one piece of food from the bag slot (item tab, or the Article tab where Meat, a Material,
    /// is kept since 1e56372): +1 satiation [IGG 2008].</summary>
    public bool FeedPetFrom(int slot, bool quiet = false, int view = ViewId.BagItems)
    {
        PetRecord? pet = ActivePet;
        if (pet == null || OwnSlots(view) is not { } bag || !bag.TryGetValue(slot, out ItemStack? food)) return false;
        if (!PetEats(pet, food.Name))
        {
            if (!quiet) SystemMessage($"{pet.Name} will not eat that.");
            return false;
        }
        if (pet.Gorge >= 100)
        {
            if (!quiet) SystemMessage($"{pet.Name} is full.");
            return false;
        }
        TakeFrom(view, slot, 1, "(pet food)");
        pet.Gorge = Math.Min(100, pet.Gorge + PetRule.FoodSatiation);
        Save();
        UpdatePet(new PropertyBag { ["gorge"] = pet.Gorge });
        return true;
    }

    /// <summary>"Feed" (PetCmd Pet_Feed): feeds the out pet from the bag until it is full or the food runs out [server].</summary>
    public int FeedPet(int upTo = 100)
    {
        PetRecord? pet = ActivePet;
        if (pet == null)
        {
            SystemMessage("Your pet is not with you.");
            return 0;
        }
        int eaten = 0;
        while (pet.Gorge < Math.Min(100, upTo))
        {
            // the pet's bait in the item tab, then Meat (a Material) in the Article tab
            (int view, int slot) = new[] { ViewId.BagItems, ViewId.BagArticle }
                .Select(v => (View: v, Slot: OwnSlots(v) is { } bag ? bag.Where(pair => PetEats(pet, pair.Value.Name)).Select(pair => pair.Key).DefaultIfEmpty(0).Min() : 0))
                .FirstOrDefault(found => found.Slot != 0);
            if (slot == 0 || !FeedPetFrom(slot, quiet: true, view)) break;
            eaten++;
        }
        if (eaten == 0) SystemMessage(pet.Gorge >= 100 ? $"{pet.Name} is full." : $"You have nothing {pet.Name} would eat ({FoodNames(pet)}).");
        else SystemMessage($"{pet.Name} eats {eaten} portion(s): satiation {pet.Gorge}.");
        UpdatePet(PetProperties(pet));
        return eaten;
    }

    private string FoodNames(PetRecord pet)
    {
        PetSpecies? species = SpeciesOf(pet);
        if (species == null) return "";
        string food = Context.Data.NameOf(species.Bait);
        return species.EatsMeat ? food + " or meat" : food;
    }

    /// <summary>dlgPetRecover thresholds (0 = off): below them the bag's food and medicine are used each minute.</summary>
    private void AutoRecoverPet(PetRecord pet)
    {
        if (pet.AutoFeedBelow > 0 && pet.Gorge < pet.AutoFeedBelow) FeedPet(pet.AutoFeedBelow);
        if (pet.AutoHealthBelow > 0 && pet.Health < pet.AutoHealthBelow)
        {
            int slot = Items.Where(pair => PetBook.Item(pair.Value.Name) is { Health: > 0 }).OrderBy(pair => PetBook.Item(pair.Value.Name)!.Health)
                .Select(pair => pair.Key).FirstOrDefault();
            if (slot != 0) MedicatePet(pet, slot);
        }
        if (pet.AutoHpBelow > 0 && 100 * pet.Hp < pet.AutoHpBelow * PetStats(pet).MaxHp)
        {
            int slot = Items.Where(pair => PetBook.Item(pair.Value.Name) is { Hp: > 0 }).OrderBy(pair => PetBook.Item(pair.Value.Name)!.Hp)
                .Select(pair => pair.Key).FirstOrDefault();
            if (slot != 0) MedicatePet(pet, slot);
        }
    }

    /// <summary>"PetRecover feed health hp" (dlgPetRecover): the three thresholds in percent, 0 = off.</summary>
    public void SetPetRecover(int feed, int health, int hp, PetRecord? selected = null)
    {
        PetRecord? pet = selected ?? ActivePet;
        if (pet == null) return;
        pet.AutoFeedBelow = Math.Clamp(feed, 0, 100);
        pet.AutoHealthBelow = Math.Clamp(health, 0, 100);
        pet.AutoHpBelow = Math.Clamp(hp, 0, 100);
        Save();
        SendPetInfo(pet);
    }

    /// <summary>A first-aid kit or a pet medicine on a pet (out or in its whistle): health, HP or loyalty [client].</summary>
    public bool MedicatePet(PetRecord pet, int slot)
    {
        if (!Items.TryGetValue(slot, out ItemStack? item) || PetBook.Item(item.Name) is not { } medicine) return false;
        if (medicine.Kind is not (PetItemKind.Kit or PetItemKind.Medicine)) return false;
        if (medicine.Hp > 0 && (pet.DeadUntil != 0 || ActivePet != pet))
        {
            SystemMessage("Recovery pills work on a pet at your side.");
            return false;
        }
        int maxHp = PetStats(pet).MaxHp;
        if (medicine.Health > 0 && pet.Health >= 100 || medicine.Hp > 0 && pet.Hp >= maxHp || medicine.Fealty > 0 && pet.Fealty >= 100)
        {
            SystemMessage($"{pet.Name} does not need that.");
            return false;
        }
        TakeFromBag(slot, 1, "(pet medicine)");
        pet.Health = Math.Min(100, pet.Health + medicine.Health);
        pet.Hp = Math.Min(maxHp, pet.Hp + medicine.Hp);
        pet.Fealty = Math.Min(100, pet.Fealty + medicine.Fealty);
        Save();
        SystemMessage($"{pet.Name}: health {pet.Health}, HP {pet.Hp}/{maxHp}, loyalty {pet.Fealty}.");
        if (ActivePet == pet) UpdatePet(PetProperties(pet));
        return true;
    }

    // ---------------------------------------------------------------- growth

    /// <summary>Pet EXP: 1 a minute out and up to 5 a second of fighting [IGG 2008]; next level = level x 12 + 6, cap 100;
    /// each level +10 loyalty [IGG 2008].</summary>
    public void PetGainExperience(int amount)
    {
        PetRecord? pet = ActivePet;
        if (pet == null || amount <= 0 || pet.Level >= PetRule.MaxLevel) return;
        pet.Experience += amount;
        bool up = false;
        while (pet.Level < PetRule.MaxLevel && pet.Experience >= PetRule.ExperienceToNext(pet.Level))
        {
            pet.Experience -= PetRule.ExperienceToNext(pet.Level);
            pet.Level++;
            pet.Fealty = Math.Min(100, pet.Fealty + PetRule.LevelUpFealty);
            up = true;
            SystemMessage($"{pet.Name} has reached level {pet.Level}!", SystemMessageKind.Upgrade);
        }
        if (pet.Level >= PetRule.MaxLevel) pet.Experience = 0;
        if (up)
        {
            pet.Hp = PetStats(pet).MaxHp;
            UpdatePet(PetProperties(pet), everyone: true);
            ShowOnWhistle(pet);
            Save();
        }
    }

    /// <summary>A pet's new name or level on its whistle in the bag.</summary>
    private void ShowOnWhistle(PetRecord pet)
    {
        foreach ((int slot, ItemStack item) in Items.Where(pair => pair.Value.Pet == pet))
            Send(ViewPackets.UpdateItem(ViewId.BagItems, slot, new PropertyBag { ["WhistlePet"] = pet.Name, ["WhistlePetLevel"] = pet.Level }), "(whistle)");
    }

    public readonly record struct PetStatLine(int MaxHp, int Attack, int Defence, int Hit, int Dodge, int HpGrowth, int AttackGrowth, int DefenceGrowth, int HitGrowth, int DodgeGrowth);

    /// <summary>
    /// Battle attributes: base + (level - 1) x growth [IGG 2008] (bases by species tier [estimate]), the gear on top, then
    /// satiation: full 120% attack / 90% defence, hungry 80% / 80% [IGG 2008]. <paramref name="gear"/> false leaves the
    /// gear out (the pet window shows its part apart).
    /// </summary>
    public PetStatLine PetStats(PetRecord pet, bool gear = true)
    {
        PetSpecies species = SpeciesOf(pet) ?? new PetSpecies();
        int levels = Math.Max(0, pet.Level - 1);
        int Grown(int @base, int tenths) => @base + levels * tenths / 10;
        int hp = species.BaseHp + levels * pet.HpGrowth;
        int at = Grown(species.BaseAttack, pet.AttackGrowth);
        int df = Grown(species.BaseDefence, pet.DefenceGrowth);
        int hit = Grown(species.BaseHit, pet.HitGrowth);
        int dodge = Grown(species.BaseDodge, pet.DodgeGrowth);
        foreach (ItemStack piece in pet.Equipment.Values)
        {
            if (!gear || PetBook.Item(piece.Name) is not { } item) continue;
            hp += item.Stats.GetValueOrDefault("MaxHp");
            at += item.Stats.GetValueOrDefault("Attack");
            df += item.Stats.GetValueOrDefault("Defence");
            hit += item.Stats.GetValueOrDefault("Hit");
            dodge += item.Stats.GetValueOrDefault("Dodge");
        }
        PetRuleSet rules = PetRule;
        if (pet.Gorge >= rules.FullFrom)
        {
            at = at * rules.FullAttackPercent / 100;
            df = df * rules.FullDefencePercent / 100;
        }
        else if (pet.Gorge < rules.HungryBelow)
        {
            at = at * rules.HungryAttackPercent / 100;
            df = df * rules.HungryDefencePercent / 100;
        }
        return new PetStatLine(hp, at, df, hit, dodge, pet.HpGrowth, pet.AttackGrowth, pet.DefenceGrowth, pet.HitGrowth, pet.DodgeGrowth);
    }

    /// <summary>Follow speed by health: 60-100 full, 30-59 60%, 1-29 30% [IGG 2008].</summary>
    private static int PetSpeedPercent(PetRecord pet) => pet.Health >= 60 ? 100 : pet.Health >= 30 ? 60 : 30;

    // ---------------------------------------------------------------- the pet object and the window

    private void UpdatePet(PropertyBag values, bool everyone = false)
    {
        if (ActivePet == null || !InWorld) return;
        foreach (string missing in values.Keys.Where(key => !PropertyTable.Has(key)).ToList()) values.Remove(missing);
        if (values.Count == 0) return;
        Send(ScenePackets.ObjectProperties(PetObjectId, values), "(pet properties)");
        if (!everyone) return;
        var shown = new PropertyBag();
        foreach ((string key, object value) in values) if (PublicPetProperties.Contains(key)) shown[key] = value;
        if (shown.Count > 0) ToOthers(ScenePackets.ObjectProperties(PetObjectId, shown), "(pet properties)");
    }

    private PropertyBag PetProperties(PetRecord pet)
    {
        PetStatLine stats = PetStats(pet);
        PetSpecies? species = SpeciesOf(pet);
        var values = new PropertyBag
        {
            ["Name"] = pet.Name,
            ["Model"] = species?.Model ?? 3320205,
            ["ActionSet"] = 0,
            ["CollideRadius"] = 0.5f,
            ["HP"] = Math.Max(0, pet.Hp),
            ["MaxHP"] = stats.MaxHp,
            ["RatioHP"] = 100 * Math.Max(0, pet.Hp) / Math.Max(1, stats.MaxHp),
            ["RatioSP"] = 100,
            ["Level"] = pet.Level,
            ["AT"] = stats.Attack,
            ["DF"] = stats.Defence,
            ["HitRatio"] = stats.Hit,
            ["DodgeRatio"] = stats.Dodge,
            ["fealty"] = pet.Fealty,
            ["PetCurLoad"] = PetLoad(pet),
            ["life"] = Unlimited,
            ["ExistTime"] = (int)Math.Min(int.MaxValue, pet.MinutesOut),
            ["PetLevel"] = pet.Level,
            ["gorge"] = pet.Gorge,
            ["health"] = pet.Health,
            ["appetency"] = pet.Appetency,
            ["NowExp"] = pet.Experience,
            ["UpgradeExp"] = PetRule.ExperienceToNext(pet.Level),
            ["PetTypeDesc"] = species?.Name ?? pet.Kind,
            ["Photo"] = species?.Photo ?? 190841,
            ["dictate"] = Character.PetDictate,
            ["AutoSkillLock"] = PetAutoSkillLock,
            ["AutoSkillList"] = PetAutoSkillList(pet),
        };
        foreach (string missing in values.Keys.Where(key => !PropertyTable.Has(key)).ToList()) values.Remove(missing);
        return values;
    }

    /// <summary>The load the pet window shows: its bag, everything at the weight it has in the owner's bag. No limit goes by it.</summary>
    public static int PetLoad(PetRecord pet) => (int)Math.Ceiling(pet.Bag.Values.Sum(CarriedWeight));

    /// <summary>
    /// "scPetInfo" (server word for the dlgPet window; the 0.70 window reads most of this from the pet object and from
    /// server-only properties nobody decoded): fields joined by \b: name, species, level, exp, next, HP, max HP, satiation,
    /// health, loyalty, load, minutes out, attack, defence, hit, dodge, the five growths (HP, attack/defence/hit/dodge in
    /// tenths), state (out / dead minutes), bag slots, auto feed, auto health, auto HP, then the learned skills as key:name
    /// pairs joined by "|" and the gear as cell:item:photo joined by "|", then the pet bag as slot:item:photo:amount, then the
    /// active states as family:seconds and the cooldowns as family:seconds, photo, id, model, tier, sea, revealed, then what
    /// the gear adds to HP, attack, defence, hit and dodge (contained in the totals above) and each piece's PetGear text as
    /// cell=text joined by "|".
    /// </summary>
    public void SendPetInfo(PetRecord pet)
    {
        PetStatLine s = PetStats(pet), bare = PetStats(pet, gear: false);
        PetSpecies? species = SpeciesOf(pet);
        long now = GameClock.UtcNow.Ticks;
        int deadMinutes = pet.DeadUntil > now ? (int)Math.Ceiling(TimeSpan.FromTicks(pet.DeadUntil - now).TotalMinutes) : 0;
        string skills = string.Join("|", pet.Skills.Values.Select(key => key + ":" + (PetBook.SkillsByKey.GetValueOrDefault(key)?.Name ?? key)));
        string gear = string.Join("|", pet.Equipment.Select(pair => pair.Key + ":" + pair.Value.Name + ":" + pair.Value.Photo));
        string bag = string.Join("|", pet.Bag.Select(pair => pair.Key + ":" + pair.Value.Name + ":" + PictureOf(pair.Value) + ":" + pair.Value.Amount));
        string states = string.Join("|", pet.StateUntil.Where(p => p.Value > now).Select(p => p.Key + ":" + (int)TimeSpan.FromTicks(p.Value - now).TotalSeconds));
        string cooling = string.Join("|", pet.ReadyAt.Where(p => p.Value > now).Select(p => p.Key + ":" + (int)TimeSpan.FromTicks(p.Value - now).TotalSeconds));
        string[] fields =
        [
            pet.Name, species?.Name ?? pet.Kind, pet.Level.ToString(), pet.Experience.ToString(), PetRule.ExperienceToNext(pet.Level).ToString(),
            Math.Max(0, pet.Hp).ToString(), s.MaxHp.ToString(), pet.Gorge.ToString(), pet.Health.ToString(), pet.Fealty.ToString(),
            PetLoad(pet).ToString(), pet.MinutesOut.ToString(), s.Attack.ToString(), s.Defence.ToString(), s.Hit.ToString(), s.Dodge.ToString(),
            s.HpGrowth.ToString(), s.AttackGrowth.ToString(), s.DefenceGrowth.ToString(), s.HitGrowth.ToString(), s.DodgeGrowth.ToString(),
            ActivePet == pet ? "out" : deadMinutes > 0 ? "dead " + deadMinutes : "rest", pet.BagSlots.ToString(),
            pet.AutoFeedBelow.ToString(), pet.AutoHealthBelow.ToString(), pet.AutoHpBelow.ToString(), skills, gear, bag, states, cooling,
            (species?.Photo ?? 190841).ToString(), pet.Id, (species?.Model ?? 0).ToString(), (species?.Tier ?? 0).ToString(),
            species?.Sea == true ? "1" : "0", Revealed(pet) ? "1" : "0",
            (s.MaxHp - bare.MaxHp).ToString(), (s.Attack - bare.Attack).ToString(), (s.Defence - bare.Defence).ToString(),
            (s.Hit - bare.Hit).ToString(), (s.Dodge - bare.Dodge).ToString(),
            string.Join("|", pet.Equipment.Select(pair => pair.Key + "=" + (PetBook.Item(pair.Value.Name)?.GearText ?? ""))),
        ];
        Send(ChatPackets.Script(PetObjectId, "scPetInfo " + string.Join("\b", fields.Select(f => f.Replace('\b', ' ')))), "(pet window data)");
    }

    /// <summary>The order buttons of the pet bar and window (PetCmd Pet_Attack / Pet_Defend / Pet_Follow / Pet_Stop / Pet_Feed,
    /// Pet_SkillOpen / Pet_SkillClose, Pet_Info).</summary>
    public void CommandPet(string order)
    {
        PetRecord? pet = ActivePet;
        if (pet == null)
        {
            SystemMessage("Your pet is not with you.");
            return;
        }
        if (SpeciesOf(pet)?.Sea == true && order is not ("Pet_Info" or "Pet_Feed" or "Pet_Dismiss" or "Pet_Follow"))
        {
            SystemMessage("Sea pets follow your ship and cannot fight.");
            return;
        }
        switch (order)
        {
            case "Pet_Attack":
                OrderPetAttack(pet);
                break;
            case "Pet_Defend":
                _petStay = false;
                _petTarget = null;
                SetPetDictate(PetDictateDefend);
                SystemMessage($"{pet.Name} guards you: it attacks whatever attacks you.");
                break;
            case "Pet_Follow":
                _petStay = false;
                _petTarget = null;
                SetPetDictate(PetDictateFollow);
                SystemMessage($"{pet.Name} follows you.");
                break;
            case "Pet_Stop":
                _petStay = true;
                _petTarget = null;
                SetPetDictate(PetDictateDefend);
                SystemMessage($"{pet.Name} stays where it is and attacks any enemy that comes near.");
                break;
            case "Pet_Feed":
                FeedPet();
                break;
            case "Pet_SkillOpen":
            case "Pet_SkillClose":
                pet.AutoRelease = order == "Pet_SkillOpen";
                Save();
                SystemMessage(pet.AutoRelease ? "Auto-release of pet skills on." : "Auto-release of pet skills off.");
                break;
            case "Pet_Info":
                SendPetInfo(pet);
                break;
            case "Pet_Dismiss":
                DismissPet();
                break;
            default:
                SystemMessage("Your pet does not understand that order.");
                break;
        }
    }

    /// <summary>The old "About pets" option (npcs.json): where pets come from now (docs/pets.md).</summary>
    public void ShowPetHelp(int npc)
    {
        PetSpecies? near = PetBook.Species.OrderBy(s => s.Scene / 1000 == Scene / 1000 ? 0 : 1).ThenBy(s => s.Tier).FirstOrDefault();
        string where = near == null ? "" : $" The nearest: a {near.Name} in {Context.Data.NameOf(Context.Data.SceneNameKeyOf(near.Scene))}, which wants {Context.Data.NameOf(near.Bait)}.";
        Send(NpcMenuPacket(npc,
        [
            (DialogueEntry.Text, 0, "Pets are tamed, not given: buy the favourite food of the beast you want from a Pet Merchant (Seville, Athens, Cape Town, Zhigu), find a specially marked tamable animal, use the food on it and stand still until it is yours." + where),
            (DialogueEntry.Option, ByeOption, "Goodbye"),
        ]), "(pet help)");
    }
}
