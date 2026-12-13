using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private const int PetObjectOffset = 100000;
    private const int PetModel = 3201003;
    private const int LongestPetName = 16;
    private const int Unlimited = -1;

    public int PetObjectId => PetObjectOffset + ObjectId;

    public void ShowPetMenu(int npc)
    {
        if (Character.Pet == null)
        {
            Character.Pet = new PetRecord();
            Save();
            SystemMessage("You have been given a pet.", SystemMessageKind.Upgrade);
            Log.Info(Tag, $"{Name} receives a pet");
        }
        PetRecord pet = Character.Pet;
        Send(ChatPackets.NpcDialogue(npc,
        [
            (DialogueEntry.Text, 0, $"{pet.Name} is level {pet.Level} and {(pet.Out ? "at your side" : "resting")}."),
            (DialogueEntry.Option, PetCallOption, pet.Out ? "Send my pet to rest" : "Call my pet"),
            (DialogueEntry.Option, PetWindowOption, "Look at my pet"),
            (DialogueEntry.Option, ByeOption, "Goodbye"),
        ]), "(pet dialogue)");
    }

    public void TogglePet()
    {
        if (Character.Pet == null) return;
        Character.Pet.Out = !Character.Pet.Out;
        if (!Character.Pet.Out) Character.Pet.Gorge = Math.Max(0, Character.Pet.Gorge - Rule.Pets.SatiationOnDismiss);
        Save();
        if (Character.Pet.Out) ShowPet();
        else if (!AtSea)
        {
            Send(ChatPackets.Script(PetObjectId, "scPetHide"), "(pet bar hidden)");
            Send(ScenePackets.RemoveObject(PetObjectId), "(pet rests)");
        }
    }

    public void ShowPet()
    {
        PetRecord? pet = Character.Pet;
        if (pet is not { Out: true } || Mover == null || AtSea) return;
        (float x, float z) = Mover.Now();
        Send(ScenePackets.CreateObject(PetObjectId, ObjectKind.Npc, PetModel), "(pet)");
        Send(ScenePackets.ObjectProperties(PetObjectId, PetProperties(pet)), "(pet properties)");
        Send(ScenePackets.PlaceObject(PetObjectId, x + 1.5f, Height, z + 1.5f), "(place pet)");
        Send(ScenePackets.ShowObject(PetObjectId), "(show pet)");
        // 0.70 dlgPetShortCut [RE]: "scPetShow" with the pet's object id opens the bar, which reads the pet's Photo, HP, MaxHP,
        // dictate, AutoSkillLock and AutoSkillList every 3 seconds; "scPetHide" closes it.
        Send(ChatPackets.Script(PetObjectId, "scPetShow"), "(pet bar)");
    }

    public void OpenPetWindow()
    {
        PetRecord? pet = Character.Pet;
        if (pet == null)
        {
            SystemMessage("You do not have a pet.");
            return;
        }
        if (AtSea)
        {
            SystemMessage("Your pet stays below deck at sea.");
            return;
        }
        if (!pet.Out)
        {
            pet.Out = true;
            Save();
        }
        ShowPet();
        Send(ChatPackets.Script(PetObjectId, "OpenPetWnd"), "(pet window)");
    }

    public bool ClickPet(int target)
    {
        if (target != PetObjectId || Character.Pet is not { Out: true }) return false;
        Send(ChatPackets.Script(PetObjectId, "OpenPetWnd"), "(pet window)");
        return true;
    }

    public void RenamePet(string name)
    {
        PetRecord? pet = Character.Pet;
        if (pet == null || name.Length == 0)
        {
            SystemMessage("You do not have a pet to name.");
            return;
        }
        pet.Name = name.Length > LongestPetName ? name[..LongestPetName] : name;
        Save();
        UpdatePet(new PropertyBag { ["Name"] = pet.Name });
        SystemMessage($"Your pet is now called {pet.Name}.");
    }

    public void CommandPet(string order)
    {
        PetRecord? pet = Character.Pet;
        if (pet is not { Out: true } || Mover == null)
        {
            SystemMessage("Your pet is not with you.");
            return;
        }
        switch (order)
        {
            case "Pet_Attack":
                if (pet.Fealty < PetObedientFealty)
                {
                    SystemMessage($"{pet.Name} ignores you. Feed it to win back its loyalty.");
                    return;
                }
                MonsterDefinition? monster = SkillTarget();
                if (monster == null)
                {
                    SystemMessage("There is no enemy within reach.");
                    return;
                }
                // the pet leaps to the monster's side and faces it (1 m east of it, so it looks west: heading 270 degrees)
                MonsterState state = Context.World.Monster(monster, Copy);
                Send(ScenePackets.PlaceObject(PetObjectId, state.X + 1f, monster.Y, state.Z, orient: 2700), "(pet attacks)");
                Send(ScenePackets.PlayAction(PetObjectId, Context.Data.Actions.Attack, attack: true), "(pet attacks)");
                Context.World.Provoke(monster, this);
                Wound(monster, state, CombatRules.Damage(Rule.Combat, 4 + 3 * pet.Level, MonsterDefence(monster, state)), 0xff8000);
                SetPetDictate(PetDictateAttack);
                break;
            case "Pet_Defend":
                SetPetDictate(PetDictateDefend);
                SystemMessage($"{pet.Name} guards you.");
                break;
            case "Pet_Feed":
                FeedPet();
                break;
            case "Pet_Follow":
                (float x, float z) = Mover.Now();
                Send(ScenePackets.PlaceObject(PetObjectId, x + 1.5f, Height, z + 1.5f), "(pet follows)");
                SetPetDictate(PetDictateFollow);
                break;
            case "Pet_Stop":
                SystemMessage($"{pet.Name} stays where it is.");
                break;
            default:
                SystemMessage("Your pet does not understand that order.");
                break;
        }
    }

    private const int PetObedientFealty = 30;

    /// <summary>Pet bar order shown by property dictate [RE]: 0 follow, 1 attack, 2 defend.</summary>
    public const int PetDictateFollow = 0;
    public const int PetDictateAttack = 1;
    public const int PetDictateDefend = 2;

    /// <summary>Portrait of the pet bar (Photo) [server, low: the pet picture index of the 0.70 client is not decoded].</summary>
    private const int PetPhoto = PetModel;

    private void SetPetDictate(int dictate)
    {
        if (Character.PetDictate == dictate) return;
        Character.PetDictate = dictate;
        Save();
        if (PropertyTable.Has("dictate")) UpdatePet(new PropertyBag { ["dictate"] = dictate });
    }

    /// <summary>
    /// Pet needs (rules.json "Pets", research sec7: the official 2007 pet guide via VKen85's FAQ [high]; the client shows gorge =
    /// satiation, health, appetency, fealty = loyalty): satiation drops once a minute while the pet is out; a well fed pet
    /// (70-100) gains health and loyalty every 30 minutes, a hungry one (0-49) loses them every 5 minutes; at 0 loyalty it runs
    /// away for good.
    /// </summary>
    private void TickPet(long tick)
    {
        PetRecord? pet = Character.Pet;
        if (pet is not { Out: true } || tick <= 0 || tick % 60 != 0) return;
        PetRules rules = Rule.Pets;
        long minute = tick / 60;
        pet.Gorge = Math.Max(0, pet.Gorge - rules.SatiationPerMinute);
        if (pet.Gorge >= rules.FullFrom && minute % Math.Max(1, rules.FullGainMinutes) == 0)
        {
            pet.Health = Math.Min(100, pet.Health + 1);
            pet.Fealty = Math.Min(100, pet.Fealty + 1);
        }
        else if (pet.Gorge < rules.HungryBelow && minute % Math.Max(1, rules.HungryLossMinutes) == 0)
        {
            pet.Fealty = Math.Max(0, pet.Fealty - 1);
            pet.Health = Math.Max(1, pet.Health - 1);
            if (pet.Fealty % 10 == 0) SystemMessage($"{pet.Name} is hungry. Feed it meat or fish (PetCmd Pet_Feed).", SystemMessageKind.Prompt);
        }
        if (pet.Fealty <= 0)
        {
            PetRunsAway();
            return;
        }
        UpdatePet(PetProperties(pet));
    }

    /// <summary>A pet whose loyalty reaches 0 leaves its owner for good (the whistle is gone with it).</summary>
    private void PetRunsAway()
    {
        PetRecord? pet = Character.Pet;
        if (pet == null) return;
        if (!AtSea && pet.Out)
        {
            Send(ChatPackets.Script(PetObjectId, "scPetHide"), "(pet bar hidden)");
            Send(ScenePackets.RemoveObject(PetObjectId), "(pet runs away)");
        }
        Character.Pet = null;
        Save();
        SystemMessage($"{pet.Name} has lost all loyalty and runs away for good.", SystemMessageKind.Prompt);
        Log.Info(Tag, $"{Name}'s pet runs away");
    }

    /// <summary>The pet's satiation and loyalty, minute by minute, for tests and GM tools.</summary>
    public void PetMinutes(int minutes)
    {
        for (int i = 1; i <= minutes && Character.Pet != null; i++) TickPet(60L * i);
    }

    /// <summary>Feeds the pet one piece of meat or fish from the bag.</summary>
    public void FeedPet()
    {
        PetRecord? pet = Character.Pet;
        if (pet == null) return;
        KeyValuePair<int, ItemStack> food = Items.Where(pair => IsPetFood(pair.Value.Name)).OrderBy(pair => pair.Key).FirstOrDefault();
        if (food.Value == null)
        {
            SystemMessage("You have nothing your pet would eat (meat or fish).");
            return;
        }
        TakeFromBag(food.Key, 1, "(pet food)");
        pet.Gorge = Math.Min(100, pet.Gorge + 25);
        pet.Fealty = Math.Min(100, pet.Fealty + 3);
        pet.Health = Math.Min(100, pet.Health + 10);
        pet.Appetency = Math.Min(100, pet.Appetency + 2);
        Save();
        UpdatePet(PetProperties(pet));
        SystemMessage($"{pet.Name} eats the {Context.Data.NameOf(food.Value.Name)} happily.");
    }

    private bool IsPetFood(string key)
    {
        string name = Context.Data.NameOf(key);
        return name.Contains("Meat", StringComparison.OrdinalIgnoreCase) || name.Contains("Fish", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Beef", StringComparison.OrdinalIgnoreCase) || name.Contains("Mutton", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Pork", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A loyal pet at its owner's side joins the fight now and then.</summary>
    private void PetAssist(MonsterDefinition monster, MonsterState state)
    {
        PetRecord? pet = Character.Pet;
        if (pet is not { Out: true } || AtSea || state.Dead || pet.Fealty < 50 || pet.Gorge <= 0 || !CombatRules.Chance(25)) return;
        Send(ScenePackets.PlayAction(PetObjectId, Context.Data.Actions.Attack, attack: true), "(pet assists)");
        Wound(monster, state, CombatRules.Damage(Rule.Combat, (4 + 3 * pet.Level) * Math.Max(20, pet.Health) / 100, MonsterDefence(monster, state)), 0x80ff80);
    }

    public void PetGainExperience(int amount)
    {
        PetRecord? pet = Character.Pet;
        if (pet is not { Out: true }) return;
        pet.Experience += amount;
        while (pet.Experience >= PetUpgradeExperience(pet))
        {
            pet.Experience -= PetUpgradeExperience(pet);
            pet.Level++;
            SystemMessage($"{pet.Name} has reached level {pet.Level}!", SystemMessageKind.Upgrade);
        }
        UpdatePet(PetProperties(pet));
    }

    private static int PetUpgradeExperience(PetRecord pet) => 50 * pet.Level;

    private void UpdatePet(PropertyBag values)
    {
        if (Character.Pet is { Out: true } && InWorld && !AtSea)
            Send(ScenePackets.ObjectProperties(PetObjectId, values), "(pet properties)");
    }

    private PropertyBag PetProperties(PetRecord pet)
    {
        int health = 40 + 15 * pet.Level;
        var values = new PropertyBag
        {
            ["Name"] = pet.Name,
            ["Model"] = PetModel,
            ["ActionSet"] = 0,
            ["CollideRadius"] = 0.5f,
            ["HP"] = health,
            ["MaxHP"] = health,
            ["RatioHP"] = 100,
            ["RatioSP"] = 100,
            ["Level"] = pet.Level,
            ["AT"] = 4 + 3 * pet.Level,
            ["DF"] = 2 + 2 * pet.Level,
            ["HitRatio"] = 75,
            ["DodgeRatio"] = 10,
            ["fealty"] = pet.Fealty,
            ["PetCurLoad"] = 0,
            ["life"] = Unlimited,
            ["ExistTime"] = Unlimited,
            ["PetLevel"] = pet.Level,
            ["gorge"] = pet.Gorge,
            ["health"] = pet.Health,
            ["appetency"] = pet.Appetency,
            ["NowExp"] = pet.Experience,
            ["UpgradeExp"] = PetUpgradeExperience(pet),
            ["PetTypeDesc"] = pet.Kind,
            ["Photo"] = PetPhoto,
            ["dictate"] = Character.PetDictate,
            ["AutoSkillLock"] = PetAutoSkillLock,
            ["AutoSkillList"] = AutoSkillList(),
        };
        foreach (string missing in values.Keys.Where(key => !PropertyTable.Has(key)).ToList()) values.Remove(missing);
        return values;
    }
}
