using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    // BBO numtostring.ini [PetHelp] starts with ten shared places. The ceiling
    // and expansion item are local rules, as are the two sea whistle prices.
    private const int MaxRoster = 36;
    private IEnumerable<PetRecord> OwnedPets() => Character.PetRoster.Concat(Items.Values)
        .Where(w => w.Pet != null).Select(w => w.Pet!);
    /// <summary>A pet's head on the shortcut bar: "&lt;pet id&gt;:&lt;portrait&gt;" (the client's PetPanel.Head).</summary>
    public const int PetShortcutKind = 102;

    /// <summary>
    /// The name a shortcut is sent with. A pet's carries the portrait of the day it was put on the bar, which was the
    /// whistle's icon for the Jackal and the tigers before 2026-12-26: the species' portrait of today goes out instead.
    /// </summary>
    private string ShortcutName(ShortcutEntry entry)
    {
        if (entry.Kind != PetShortcutKind) return entry.Name;
        string id = entry.Name.Split(':')[0];
        PetRecord? pet = ActivePet?.Id == id ? ActivePet
            : Character.PetRoster.Concat(Items.Values).Select(item => item.Pet).FirstOrDefault(p => p?.Id == id);
        return pet != null && SpeciesOf(pet) is { } species ? id + ":" + species.Photo : entry.Name;
    }

    private static bool Revealed(PetRecord p) => p.Revealed || p.Out || p.MinutesOut > 0;
    private bool PetFighting => _petTarget != null || _petPlayerTarget != null;

    // The selection belongs to this request, not the session. A late drag,
    // confirmation or skill click must never act on a newly summoned pet.
    public void ManagePets(string action, string id, string[] args)
    {
        int Number(int index) => int.TryParse(args.ElementAtOrDefault(index), out int n) ? n : -1;
        if (action == "list") { SendPetRoster(id); return; }
        if (action == "add")
        {
            if (!int.TryParse(id, out int index) || !Items.TryGetValue(index, out var item)) return;
            if (args.Length != 0 && item.Name != args[0]) return;
            if (Character.PetRoster.Count >= Character.PetCapacity) { SystemMessage("Your pet roster is full."); return; }
            if (item.Pet != null && item.Pet == ActivePet && PetFighting) { SystemMessage("Your pet is fighting."); return; }
            if (item.Pet == null)
            {
                if (PetBook.ByWhistle.GetValueOrDefault(item.Name) is not { Sea: true } species) return;
                // Unopened merchant whistles may stack. Only roll one pet.
                TakeFromBag(index, 1, "(sea whistle opened)");
                item = new ItemStack { Name = item.Name, Photo = item.Photo, Amount = 1, Pet = NewPet(species) };
            }
            else
            {
                if (item.Amount != 1) return;
                Items.Remove(index);
                Send(ViewPackets.RemoveItem(ViewId.BagItems, index), "(whistle registered)");
            }
            Character.PetRoster.Add(item);
            RefreshLoad();
            Save();
            Send(ChatPackets.Script(PetObjectId, "OpenPetWnd"), "(pet window)");
            SendPetRoster(item.Pet.Id);
            return;
        }
        var whistle = Character.PetRoster.Find(w => w.Pet?.Id == id);
        var pet = whistle?.Pet;
        if (pet == null && ActivePet?.Id == id) pet = ActivePet; // legacy bag summon
        if (pet == null) { SystemMessage("That pet is no longer in the roster."); SendPetRoster(""); return; }
        switch (action)
        {
            case "take" when whistle != null:
                if (pet == ActivePet) { SystemMessage("Recall your pet before returning its whistle."); return; }
                int free = FreeSlotIn(ViewId.BagItems);
                if (free == 0) { SystemMessage("Your backpack is full."); return; }
                Character.PetRoster.Remove(whistle);
                Items[free] = whistle;
                Send(ViewPackets.AddItem(ViewId.BagItems, free, ItemProperties(whistle, free)), "(whistle returned)");
                RefreshLoad();
                Save();
                id = "";
                break;
            case "call":
                if (PetFighting && ActivePet != null) { SystemMessage("Your pet is fighting."); return; }
                if (ActivePet == pet) DismissPet();
                else SummonPet(pet);
                break;
            case "rename":
                RenamePet(string.Join(' ', args), pet);
                break;
            case "recover" when args.Length == 3:
                SetPetRecover(Number(0), Number(1), Number(2), pet);
                break;
            case "use" when Items.TryGetValue(Number(0), out var good):
                int slot = Number(0);
                if (PetBook.Item(good.Name)?.Kind == PetItemKind.BagSlot) EnlargePetBag(slot, pet);
                else if (PetBook.Item(good.Name)?.Kind is PetItemKind.Medicine or PetItemKind.Kit) MedicatePet(pet, slot);
                else if (ActivePet != pet) SystemMessage("Call this pet first.");
                else if (PetEats(pet, good.Name)) FeedPetFrom(slot);
                else if (PetBook.Item(good.Name)?.Kind == PetItemKind.Equipment) EquipPet(slot);
                else if (PetBook.Item(good.Name) is { Kind: PetItemKind.Manual } book) LearnPetSkill(slot, book);
                else SystemMessage("That item cannot be used with this pet.");
                break;
            default:
                if (pet != ActivePet) { SystemMessage("Call this pet first."); return; }
                switch (action)
                {
                    case "order" when args.Length == 1: CommandPet(args[0]); break;
                    case "skill" when args.Length == 1: UsePetSkill(args[0]); break;
                    case "forget" when args.Length == 1: ForgetPetSkill(args[0]); break;
                    case "off": UnequipPet(Number(0)); break;
                    case "put": PetBagPut(Number(0)); break;
                    case "get": PetBagTake(Number(0)); break;
                    default: return;
                }
                break;
        }
        SendPetRoster(id);
    }

    private void SendPetRoster(string selected)
    {
        var pets = Character.PetRoster.Select(w => w.Pet!).ToList();
        if (ActivePet is { } active && !pets.Contains(active)) pets.Add(active);
        var focus = selected is "land" or "sea" ? pets.FirstOrDefault(p => SpeciesOf(p)?.Sea == (selected == "sea"))
            : pets.Find(p => p.Id == selected) ?? ActivePet ?? pets.FirstOrDefault(p => SpeciesOf(p)?.Sea == AtSea) ?? pets.FirstOrDefault();
        List<string> fields = [Character.PetCapacity.ToString(), focus?.Id ?? "", Character.PetOut];
        foreach (var pet in pets)
        {
            var species = SpeciesOf(pet);
            fields.Add($"{pet.Id},{(species?.Sea == true ? 1 : 0)},{species?.Photo},{pet.Level},{(Revealed(pet) ? species?.Tier : 0)},{pet.Name.Replace('\b', ' ')}");
        }
        Send(ChatPackets.Script(0, "scPetRoster " + string.Join("\b", fields)), "(pet roster)");
        if (focus != null) SendPetInfo(focus);
    }
}
