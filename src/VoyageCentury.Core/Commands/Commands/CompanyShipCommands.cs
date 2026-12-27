using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>The window of a company's shipwright: "CompanyShip look", "CompanyShip close", "CompanyShip take &lt;serial&gt; &lt;grade&gt;".</summary>
public sealed class CompanyShipCommands : ITextCommand
{
    public IEnumerable<string> Names => [ClientSession.CompanyShipCommand];

    public bool Execute(ClientSession session, string[] words)
    {
        switch (words.ElementAtOrDefault(1))
        {
            case "look":
                session.LookAtCompanyShips();
                return true;
            case "close":
                session.CloseCompanyShips();
                return true;
            case "take" when words.Length == 4 && int.TryParse(words[2], out int serial) && int.TryParse(words[3], out int grade):
                session.TakeCompanyShip(serial, grade);
                return true;
            default:
                return false;
        }
    }
}
