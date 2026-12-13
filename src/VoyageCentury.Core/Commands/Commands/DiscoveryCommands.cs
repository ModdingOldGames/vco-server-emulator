using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>Exploration: Explore [sailors] (the client's command-tab "explore"; its exact wire word is not established, so
/// both spellings are accepted) and Authenticate (at an identifier).</summary>
public sealed class DiscoveryCommands : ITextCommand
{
    public IEnumerable<string> Names => ["Explore", "explore", "Authenticate"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words[0] == "Authenticate")
        {
            session.Authenticate();
            return true;
        }
        session.Explore(words.Length > 1 && int.TryParse(words[1], out int sailors) ? sailors : 0);
        return true;
    }
}
