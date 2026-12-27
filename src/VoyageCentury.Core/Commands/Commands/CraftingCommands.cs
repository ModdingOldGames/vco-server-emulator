using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

public sealed class CraftingCommands : ITextCommand
{
    public IEnumerable<string> Names => ["QMI", "MakingItem", ClientSession.WorkshopCommand];

    public bool Execute(ClientSession session, string[] words)
    {
        // "MakingItem <item> 1": the Compose window's "replace with high level materials" box is ticked (UILogic_Main
        // "MakingItem %s 1" [RE]); the 3-word form was refused before, so that box broke composing in the 0.70 client.
        if (words.Length > 3 || (words.Length == 3 && words[0] != "MakingItem")) return false;
        string name = words.Length >= 2 ? words[1] : "";
        if (words[0] == ClientSession.WorkshopCommand)
        {
            if (name.Length == 0) session.ShowWorkshop();
            else session.ShowWorkshop(name);
            return true;
        }
        if (words[0] == "QMI")
        {
            session.QueryRecipe(name);
            return true;
        }
        if (name.Length == 0) return false;
        session.Craft(name, words.Length == 3 && words[2] == "1");
        return true;
    }
}
