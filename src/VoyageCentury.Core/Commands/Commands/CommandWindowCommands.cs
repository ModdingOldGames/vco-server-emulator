using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// The command words of the 0.70 Command window icons (resource/ini/window/fun.ini funN.command) that no other handler
/// takes. Friend (fun2, enabled by 3DCO function 8) adds the selected player (0x16 of 0x10) to the friend list; AutoCannon
/// (fun21) and PickUp (fun18) are the sea toggles (ClientSession.SeaToggles); Resipiscence (fun31) is the three-minute repentance of a pink name (ClientSession.StartResipiscence). The rest belong to
/// systems this server does not have (message book, mentors, item mall, guild-war assistance, extortion of
/// merchant ships, fencing stolen goods): they answer so that a click is never silent [server].
/// </summary>
public sealed class CommandWindowCommands : ITextCommand
{
    private static readonly Dictionary<string, string> Unavailable = new(StringComparer.Ordinal)
    {
        ["recvleaveword"] = "Your message book is empty.",
        ["OceanRob"] = "There is no merchant ship here to extort.",
        ["disposal"] = "You carry no stolen goods.",
        ["Division"] = "Masters and apprentices are not available on this server.",
        ["Prentice"] = "Masters and apprentices are not available on this server.",
        ["getteacher"] = "Masters and apprentices are not available on this server.",
        ["Store"] = "The item mall is not available on this server.",
        ["AskAssistWar"] = "Guild war assistance is not available on this server.",
        ["ListAssist"] = "Guild war assistance is not available on this server.",
        ["PortBrowser"] = "The port list is not available on this server.",
        ["AutoPath"] = "Use Find NPC (Ctrl+J) to walk to a person.",
        ["War"] = "There is no war to report.",
        ["AutoAim"] = "Automatic aiming is not available on this server.",
    };

    public IEnumerable<string> Names => Unavailable.Keys.Concat(["Friend", "AutoCannon", "Resipiscence", "PickUp"]);

    public bool Execute(ClientSession session, string[] words)
    {
        switch (words[0])
        {
            case "Friend":
            {
                ClientSession? target = session.CommandTargetPlayer();
                if (target == null || target == session)
                {
                    session.SystemMessage("Select the player you want to make friends with first.");
                    return true;
                }
                if (session.Character.Friends.Any(name => name.Equals(target.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    session.SystemMessage($"{target.Name} is already your friend.");
                    return true;
                }
                session.Character.Friends.Add(target.Name);
                VoyageCentury.Core.Population.BotPopulation.Find(session.Context)?.Befriend(target.Name);
                session.Character.Blacklist.Remove(target.Name);
                session.Save();
                session.SendSocialTables();
                session.SystemMessage($"{target.Name} is now on your friend list.");
                session.RefreshSelectionFunctions();
                return true;
            }
            case "AutoCannon":
                // the toggle (ClientSession.SeaToggles): "AutoCannon" alone flips it, "AutoCannon 1|0" sets it
                session.SetAutoBattery(words.Length < 2 ? !session.AutoBattery : words[1] != "0");
                return true;
            case "PickUp":
                session.TogglePickUp();
                return true;
            case "Resipiscence":
                session.StartResipiscence();
                return true;
            default:
                session.SystemMessage(Unavailable[words[0]]);
                return true;
        }
    }
}
