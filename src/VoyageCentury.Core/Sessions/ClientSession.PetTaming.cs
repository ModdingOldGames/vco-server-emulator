using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Taming (docs/pets.md "Taming"): right-click a capture food, the cursor becomes the use cursor (MOUSE.INI state 14), click
/// a "Tamable ..." animal of the food's family within 10 m: the player stands still for 60 s [Snail 2006] while the capture
/// bar runs; moving, being hit, dying or the animal dying breaks it [IGG 2007 FAQ]. Success (species chance [estimate])
/// puts the species whistle with the new pet into the bag. The food is used up either way [estimate]. Nobody else can
/// capture the same animal meanwhile, though anyone may attack it [IGG 2007 FAQ].
/// </summary>
public sealed partial class ClientSession
{
    private sealed class CaptureAttempt
    {
        public required MonsterDefinition Monster { get; init; }
        public required PetSpecies Species { get; init; }
        public required long EndsAt { get; init; }
        public required float X { get; init; }
        public required float Z { get; init; }
    }

    private CaptureAttempt? _capture;

    /// <summary>Animals being captured: (monster id, copy) -> captor (shared by every session).</summary>
    private static readonly Dictionary<(int, int), ClientSession> Captures = [];

    public bool Capturing => _capture != null;

    /// <summary>Test and bot hook: the random roll of a capture (0-99 &lt; chance = success); null = Random.Shared.</summary>
    public Func<int>? CaptureRoll { get; set; }

    /// <summary>Right-click on a pet good in the bag (UseItem): whistles, capture food, kits, medicine, manuals, bags, gear.</summary>
    private bool TryUsePetItem(int index, ItemStack item)
    {
        if (item.Pet != null || PetBook.ByWhistle.ContainsKey(item.Name)) return TryUseWhistle(index, item);
        if (item.Name == MeatItem && ActivePet is { } carnivore && PetEats(carnivore, item.Name)) return FeedPetFrom(index) || true;
        if (PetBook.Item(item.Name) is not { } good) return false;
        switch (good.Kind)
        {
            case PetItemKind.Food:
                // the use cursor: the next click on a tamable animal starts the capture, on the own pet feeds it
                Send(ChatPackets.Script(0, $"scUseTarget {ViewId.BagItems} {index} {item.Photo}"), "(use on target)");
                SystemMessage("Click a tamable animal to capture it, or your pet to feed it.");
                return true;
            case PetItemKind.Kit:
            case PetItemKind.Medicine:
                // "may be used freely on the pet interface" / kits on a whistle without summoning [client, IGG 2008]
                PetRecord? patient = ActivePet ?? OwnedPets().Where(p => good.Health > 0 || good.Fealty > 0)
                    .OrderBy(p => good.Fealty > 0 ? p.Fealty : p.Health).FirstOrDefault();
                if (patient == null) SystemMessage("You have no pet to treat.");
                else MedicatePet(patient, index);
                return true;
            case PetItemKind.Manual:
                LearnPetSkill(index, good);
                return true;
            case PetItemKind.RosterSlot:
                if (Character.PetCapacity >= MaxRoster) { SystemMessage("Your pet roster is fully expanded."); return true; }
                TakeFromBag(index, 1, "(pet roster expanded)");
                Character.PetCapacity++;
                Save();
                SystemMessage($"You now have room for {Character.PetCapacity} pets.");
                SendPetRoster(Character.PetOut);
                return true;
            case PetItemKind.BagSlot:
                EnlargePetBag(index, null);
                return true;
            case PetItemKind.Equipment:
                EquipPet(index);
                return true;
            case PetItemKind.Whistle:
                return TryUseWhistle(index, item);
        }
        return false;
    }

    /// <summary>"UseTo &lt;view&gt; &lt;index&gt;" with the clicked object as the 0x10 target: a capture food on a tamable animal
    /// or on the own pet.</summary>
    public bool UseItemOn(int view, int index, int target)
    {
        if (view != ViewId.BagItems || !Items.TryGetValue(index, out ItemStack? item)) return false;
        if (target == PetObjectId && ActivePet != null)
        {
            if (PetBook.Item(item.Name) is { Kind: PetItemKind.Kit or PetItemKind.Medicine }) return MedicatePet(ActivePet, index);
            return FeedPetFrom(index);
        }
        if (PetBook.Item(item.Name) is not { Kind: PetItemKind.Food } food) return false;
        if (!PetBook.ByTamable.ContainsKey(target) && TamableNear(target, food) is int near) target = near;
        if (!Context.Data.Monsters.TryGetValue(target, out MonsterDefinition? monster) || !PetBook.ByTamable.TryGetValue(target, out PetSpecies? species))
        {
            SystemMessage("Only a specially marked tamable animal can be captured.");
            return false;
        }
        return StartCapture(monster, species, index, food);
    }

    /// <summary>Distance from a clicked animal within which a capture food finds the tamable one meant (rc10).</summary>
    public const float TamableClickSlack = 3f;

    /// <summary>
    /// The tamable animal a capture food click meant: in the Athens Suburb the tamable Red Foxes stand among a wild Red Fox
    /// of the same model (spawn 220 at 1.6 m), whose pick volume caught the click, so the food went to an animal that cannot
    /// be tamed. A click on a non-tamable monster (or on nothing) picks the nearest living tamable animal that wants this food
    /// within TamableClickSlack of the clicked one (or within the catch range of the player).
    /// </summary>
    private int? TamableNear(int target, PetItem food)
    {
        if (Mover == null) return null;
        float ax, az, reach;
        if (Context.Data.Monsters.TryGetValue(target, out MonsterDefinition? clicked) && clicked.Scene == Scene)
        {
            (float seenX, float seenZ) = Context.World.Monster(clicked, Copy).SeenAt(GameClock.TickCount64);
            (ax, az, reach) = (seenX, seenZ, TamableClickSlack);
        }
        else
        {
            (float x, float z) = Mover.Now();
            (ax, az, reach) = (x, z, PetRule.CatchRange);
        }
        int? best = null;
        float bestDistance = reach * reach;
        foreach ((int id, PetSpecies species) in PetBook.ByTamable)
        {
            if (species.Bait != food.Key || !Context.Data.Monsters.TryGetValue(id, out MonsterDefinition? tamable) || tamable.Scene != Scene) continue;
            MonsterState state = Context.World.Monster(tamable, Copy);
            if (state.Dead) continue;
            (float seenX, float seenZ) = state.SeenAt(GameClock.TickCount64);
            float dx = seenX - ax, dz = seenZ - az, distance = dx * dx + dz * dz;
            if (distance <= bestDistance) { bestDistance = distance; best = id; }
        }
        return best;
    }

    /// <summary>"UseToBoxItem &lt;view&gt; &lt;index&gt; &lt;view&gt; &lt;index&gt;": an item on another item (a kit, a medicine or a pet bag on a
    /// whistle) [client tooltips: "right-click ... and choose a pet whistle"].</summary>
    public bool UseItemOnItem(int view, int index, int targetView, int targetIndex)
    {
        if (view != ViewId.BagItems || targetView != ViewId.BagItems) return false;
        if (!Items.TryGetValue(index, out ItemStack? item) || !Items.TryGetValue(targetIndex, out ItemStack? whistle) || whistle.Pet == null) return false;
        return PetBook.Item(item.Name)?.Kind switch
        {
            PetItemKind.Kit or PetItemKind.Medicine => MedicatePet(whistle.Pet, index),
            PetItemKind.BagSlot => EnlargePetBag(index, whistle.Pet),
            _ => false,
        };
    }

    public bool StartCapture(MonsterDefinition monster, PetSpecies species, int foodSlot, PetItem food)
    {
        if (Mover == null || AtSea || Hp <= 0) return false;
        if (_capture != null)
        {
            SystemMessage("You are already capturing an animal.");
            return false;
        }
        if (food.Key != species.Bait)
        {
            SystemMessage($"The {species.Name} does not care for that food: it wants {Context.Data.NameOf(species.Bait)}.");
            return false;
        }
        MonsterState state = Context.World.Monster(monster, Copy);
        if (state.Dead)
        {
            SystemMessage("There is nothing left to capture.");
            return false;
        }
        (float x, float z) = Mover.Now();
        // where the player sees it, not where its walk will end (the animals wander)
        (float seenX, float seenZ) = state.SeenAt(GameClock.TickCount64);
        float dx = seenX - x, dz = seenZ - z;
        if (dx * dx + dz * dz > PetRule.CatchRange * PetRule.CatchRange)
        {
            SystemMessage($"Get closer: the animal must be within {PetRule.CatchRange:0} m.");
            return false;
        }
        if (FreeSlotIn(ViewId.BagItems) == 0)
        {
            SystemMessage("Your bag has no room for a whistle.");
            return false;
        }
        lock (Captures)
        {
            if (Captures.TryGetValue((monster.Id, Copy), out ClientSession? other) && other != this && other._capture?.Monster == monster)
            {
                SystemMessage($"{other.Name} is already capturing that animal.");
                return false;
            }
            Captures[(monster.Id, Copy)] = this;
        }
        TakeFromBag(foodSlot, 1, "(capture food)");
        _capture = new CaptureAttempt
        {
            Monster = monster,
            Species = species,
            EndsAt = GameClock.TickCount64 + PetRule.CatchSeconds * 1000L,
            X = x,
            Z = z,
        };
        ClearRoute();
        // ActGroup 315 "search0": crouched, busy with something on the ground
        PlayAction(Context.Data.Actions.IndexOf("315") is >= 0 and int busy ? busy : 0, "(capturing)", faceAt: (seenX, seenZ));
        Send(ChatPackets.Script(monster.Id, $"scPetCatch {PetRule.CatchSeconds} {species.Name.Replace(' ', '\u0003')}"), "(capture bar)");
        // pet_texts [IGG 2007 FAQ]
        SystemMessage("Don't move when you arrest the monster, otherwise your pet catching would fail.", SystemMessageKind.Prompt);
        Log.Info(Tag, $"{Name} starts capturing {species.Name} ({monster.Id})");
        return true;
    }

    /// <summary>Breaks the capture (moved, attacked, died, the animal gone).</summary>
    public void InterruptCapture(string why)
    {
        CaptureAttempt? capture = _capture;
        if (capture == null) return;
        EndCapture(capture);
        SystemMessage(why, SystemMessageKind.Prompt);
    }

    private void EndCapture(CaptureAttempt capture)
    {
        _capture = null;
        lock (Captures)
        {
            if (Captures.TryGetValue((capture.Monster.Id, Copy), out ClientSession? holder) && holder == this) Captures.Remove((capture.Monster.Id, Copy));
        }
        Send(ChatPackets.Script(capture.Monster.Id, "scPetCatchEnd"), "(capture bar closed)");
    }

    /// <summary>Each second: the captor must stay put (0.5 m), alive and unharmed; at the end the species chance decides.</summary>
    private void TickCapture()
    {
        CaptureAttempt? capture = _capture;
        if (capture == null) return;
        if (Mover == null || Hp <= 0 || AtSea)
        {
            InterruptCapture("The capture failed.");
            return;
        }
        (float x, float z) = Mover.Now();
        if ((x - capture.X) * (x - capture.X) + (z - capture.Z) * (z - capture.Z) > 0.25f)
        {
            InterruptCapture("You moved: the capture failed. Don't move when you arrest the monster.");
            return;
        }
        MonsterState state = Context.World.Monster(capture.Monster, Copy);
        if (state.Dead)
        {
            InterruptCapture($"The {capture.Species.Name} is gone: the capture failed.");
            return;
        }
        if (GameClock.TickCount64 < capture.EndsAt) return;
        EndCapture(capture);
        int roll = CaptureRoll?.Invoke() ?? Random.Shared.Next(100);
        if (roll >= capture.Species.CatchPercent)
        {
            SystemMessage($"The {capture.Species.Name} breaks free: the capture failed. Try again with more food.", SystemMessageKind.Prompt);
            Deed("escape");
            Log.Info(Tag, $"{Name} fails to capture {capture.Species.Name}");
            return;
        }
        PetRecord pet = NewPet(capture.Species);
        if (!ReceiveWhistle(pet, "(pet whistle)"))
        {
            SystemMessage("Your bag has no room for the whistle: the animal runs off.", SystemMessageKind.Prompt);
            return;
        }
        // the animal leaves the wild: no kill, no loot; it returns after the respawn time [estimate]
        state.Dead = true;
        state.Target = null;
        byte[] gone = ScenePackets.RemoveObject(capture.Monster.Id);
        foreach (ClientSession viewer in Context.World.InScene(capture.Monster.Scene, Copy)) viewer.Send(gone, "(animal tamed)");
        Context.World.ScheduleRespawn(capture.Monster, Copy);
        SystemMessage($"You tamed a {capture.Species.Name}! Its whistle ({Context.Data.NameOf(capture.Species.Whistle)}) is in your bag: right-click it to call your pet.", SystemMessageKind.Gain);
        Log.Info(Tag, $"{Name} tames a {capture.Species.Name}");
        DeedMet("pets", pet.Kind);
        OnPetTamed(pet);
    }

    /// <summary>Hook for quests and bots (nothing yet).</summary>
    partial void OnPetTamed(PetRecord pet);
}
