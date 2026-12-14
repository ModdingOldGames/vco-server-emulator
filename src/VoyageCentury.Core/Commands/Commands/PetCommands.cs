using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// Pet words (docs/pets.md, docs/protocol.md "Pets"). The 0.70 client's own: ChangePetName &lt;name&gt;, PetCmd &lt;order&gt;
/// (Pet_Attack, Pet_Stop, Pet_Follow, Pet_SkillOpen/Close [Suspend.ini]), PetSkill &lt;key&gt; (shortcut/-1001.ini), UseTo
/// &lt;view&gt; &lt;index&gt; with the 0x10 target (an item on an object), UseToBoxItem (an item on an item), csForgetPetSkill. The
/// server's own for what nobody decoded: PetCmd Pet_Defend/Pet_Feed/Pet_Info/Pet_Dismiss, PetUnequip &lt;cell&gt;, PetBagPut
/// &lt;bag slot&gt;, PetBagTake &lt;pet slot&gt;, PetRecover &lt;feed&gt; &lt;health&gt; &lt;hp&gt;, PetWindow.
/// </summary>
public sealed class PetCommands : ITextCommand
{
    public IEnumerable<string> Names =>
        ["ChangePetName", "PetCmd", "PetSkill", "UseTo", "UseToBoxItem", "csForgetPetSkill", "PetUnequip", "PetBagPut", "PetBagTake", "PetRecover", "PetWindow", "PetRoster"];

    public bool Execute(ClientSession session, string[] words)
    {
        int Number(int at) => words.Length > at && int.TryParse(words[at], out int value) ? value : -1;
        switch (words[0])
        {
            case "ChangePetName":
                session.RenamePet(string.Join(' ', words.Skip(1)));
                return true;
            case "PetCmd" when words.Length > 1:
                session.CommandPet(words[1]);
                return true;
            case "PetSkill" when words.Length > 1:
                session.UsePetSkill(words[1], string.Join(' ', words.Skip(2)));
                return true;
            case "UseTo" when words.Length > 2:
                session.UseItemOn(Number(1), Number(2), session.ExchangeTargetId);
                return true;
            case "UseToBoxItem" when words.Length > 4:
                session.UseItemOnItem(Number(1), Number(2), Number(3), Number(4));
                return true;
            case "csForgetPetSkill" when words.Length > 1:
                session.ForgetPetSkill(words[1]);
                return true;
            case "PetUnequip":
                session.UnequipPet(Number(1));
                return true;
            case "PetBagPut":
                session.PetBagPut(Number(1));
                return true;
            case "PetBagTake":
                session.PetBagTake(Number(1));
                return true;
            case "PetRecover" when words.Length > 3:
                session.SetPetRecover(Number(1), Number(2), Number(3));
                return true;
            case "PetRoster" when words.Length >= 2:
                session.ManagePets(words[1], words.ElementAtOrDefault(2) ?? "", words.Skip(3).ToArray());
                return true;
            case "PetWindow":
                session.OpenPetWindow();
                return true;
        }
        return false;
    }
}
