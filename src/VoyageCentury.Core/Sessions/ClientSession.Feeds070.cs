using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Data feeds of the 0.70 client's own windows (docs/systems-070.md "Window feeds (decoded)"): the route windows
/// (PopSelectWorkWnd, WorkType / *Points), the colony founding windows (ShowCSCBox, InputCityName) and development
/// routes (ShowDLMap / UpdataDLMap), the fleet list (ShowFleetList), and the NPC options that open them.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Opens the development route window [server number]. No NPC offers it any more: the 0.70 Skill Tutor's menu
    /// (gnnpc003.ini) has no such entry and the window opens with Ctrl+S (HOTKEY_SKILL); kept for scripts and bots.</summary>
    public const int WorkRouteOption = 650;
    /// <summary>NPC option (Colonial Ministers): the list of captain fleets to join [server number].</summary>
    public const int FleetListOption = 651;
    /// <summary>NPC option (Bank Clerks): the item consignment window, as "AskPostSellOpen" [server number; the 0.70 client
    /// has no HUD button for it].</summary>
    public const int AuctionOption = 652;
    /// <summary>NPC option (Colonial Ministers): found a colony through the client's style and name windows [server number].</summary>
    public const int ColonyWindowOption = 625;

    /// <summary>World entry: route points, outfits, expired auction lots.</summary>
    private void EnterWorldFeeds070()
    {
        RefreshWorkProperties();
        SendSuits();
        Systems.ExpireLots();
    }

    // ---------------------------------------------------------------- colony founding windows

    /// <summary>Style chosen in DlgChooseColonieHafenStyle (or by option 621-624), waiting for the name.</summary>
    private int _pendingColonyStyle;

    /// <summary>"ChooseCityStyle i" [RE, medium]: 0 Idyllic, 1 Industrial, 2 Piratic -> server styles Village 1, Industrial Town 2, Pirate City 4.</summary>
    public static readonly int[] ColonyWindowStyles = [1, 2, 4];

    /// <summary>Starts the founding windows: "ShowCSCBox" (style), or with a style already chosen "InputCityName".</summary>
    public string StartColonyWindows(int style = 0)
    {
        ColonyDirectory colonies = ColonyDirectory.Of(Context);
        string refusal = colonies.FoundingRefusal(this);
        if (refusal.Length > 0) return refusal;
        _pendingColonyStyle = style;
        Send(ChatPackets.Script(0, style == 0 ? "ShowCSCBox" : "InputCityName"), "(colony founding window)");
        return "";
    }

    public string ChooseColonyStyle(int choice)
    {
        if (choice < 0 || choice >= ColonyWindowStyles.Length) return "There is no such colony style.";
        string refusal = ColonyDirectory.Of(Context).FoundingRefusal(this);
        if (refusal.Length > 0) return refusal;
        _pendingColonyStyle = ColonyWindowStyles[choice];
        Send(ChatPackets.Script(0, "InputCityName"), "(colony name window)");
        return "";
    }

    /// <summary>"SetCityName &lt;name&gt;" (DlgChooseCityName, at most 16 letters): founds the colony with the chosen style.</summary>
    public string NameColony(string name)
    {
        name = name.Replace('\u0003', ' ').Trim();
        if (_pendingColonyStyle == 0) return "Choose the colony's style first.";
        if (name.Length is 0 or > 16) return "A colony name has 1 to 16 letters.";
        string reply = ColonyDirectory.Of(Context).Found(this, _pendingColonyStyle, 0, name);
        if (reply.Contains("is founded", StringComparison.Ordinal)) _pendingColonyStyle = 0;
        return reply;
    }

    // ---------------------------------------------------------------- colony development routes

    private int _devRoute = -1;

    /// <summary>"ShowDLMap" of a route (default: the colony style's main direction) for its window [RE].</summary>
    public string ShowDevRoute(int route = -1)
    {
        ColonyDirectory colonies = ColonyDirectory.Of(Context);
        ColonyRecord? colony = colonies.OwnColony(this);
        if (colony == null) return "Your guild has no colony.";
        if (route is < 0 or > 3) route = Math.Max(0, Array.IndexOf(ColonyDirectory.IndexNames, colonies.StyleOf(colony).Index));
        _devRoute = route;
        Send(ChatPackets.Script(0, colonies.RouteFeed(colony, route, update: false)), "(development route)");
        return "";
    }

    /// <summary>"SetDLMap &lt;i&gt;" [RE]: one development point on item i of the route last shown; answered by "UpdataDLMap".</summary>
    public string SetDevRouteItem(int item)
    {
        if (_devRoute < 0) return "Open a development route first.";
        ColonyDirectory colonies = ColonyDirectory.Of(Context);
        string refusal = colonies.SpendRoutePoint(this, _devRoute, item);
        if (colonies.OwnColony(this) is { } colony) Send(ChatPackets.Script(0, colonies.RouteFeed(colony, _devRoute, update: true)), "(development route)");
        return refusal.Length > 0 ? refusal : $"{ColonyDirectory.RouteItems[_devRoute][item]} is developed.";
    }

    // ---------------------------------------------------------------- NPC options

    /// <summary>Options 625 and 650-651, and the 0.70 window variants of 611 and 621-624; true when handled.</summary>
    private bool HandleFeeds070Option(int target, int option)
    {
        string reply;
        switch (option)
        {
            case WorkRouteOption:
                if (!IsV070) break;
                CloseMenu();
                OpenWorkWindow();
                return true;
            case FleetListOption:
                if (!IsV070) break;
                CloseMenu();
                ShowFleetList();
                return true;
            case AuctionOption:
                if (!IsV070) break;
                CloseMenu();
                reply = AuctionCommand("AskPostSellOpen", []);
                if (reply.Length > 0) SystemMessage(reply);
                return true;
            case ColonyWindowOption:
            case > FirstColonyStyleOption and <= FirstColonyStyleOption + 4 when IsV070:
                if (!IsV070)
                {
                    reply = "Choose one of the colony styles.";
                    SendFeedsReply(target, reply);
                    return true;
                }
                reply = StartColonyWindows(option == ColonyWindowOption ? 0 : option - FirstColonyStyleOption);
                if (reply.Length == 0)
                {
                    CloseMenu();
                    return true;
                }
                SendFeedsReply(target, reply);
                return true;
            case ColonyStatusOption when IsV070:
                if (ColonyDirectory.Of(Context).OwnColony(this) is { } colony)
                {
                    ShowDevRoute();
                    SendFeedsReply(target, string.Join(" ", ColonyDirectory.Of(Context).Requirements(colony)));
                    return true;
                }
                return false;
            default:
                return false;
        }
        // Beta clients have no such window: the option answers in text.
        if (option == AuctionOption)
        {
            SendFeedsReply(target, AuctionCommand("AskPostSellOpen", []));
            return true;
        }
        reply = option == WorkRouteOption
            ? (Character.WorkRoute > 0 ? $"You follow the {WorkRoutes[Character.WorkRoute]} route: sea {WorkPoints("Sea")}, land {WorkPoints("Land")}, crafting {WorkPoints("Make")} point(s) free (WorkSkill <key>)." : "Choose a route with SelectWork 1-5.")
            : Systems.Fleets.Count == 0 ? "No captain's fleet sails yet." : "Fleets: " + string.Join(", ", Systems.Fleets.Select(f => $"{f.Name} ({f.Members.Count})"));
        SendFeedsReply(target, reply);
        return true;
    }

    private void SendFeedsReply(int target, string reply)
        => Send(NpcMenuPacket(target,
        [
            (DialogueEntry.Text, 0, reply),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(0.70 window option)");
}
