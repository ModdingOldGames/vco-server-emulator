using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// Command words of the 0.70 client's dialogs (UILogic_Main format strings [RE]) and their server text twins
/// (docs/systems-070.md): SelectWork n, WorkSkill [key], csAddAutoSkill key slot, csRemoveAutoSkill slot, AskFleet*,
/// ChangeCaptain, JoinFleet, AskPostSell*, csShowSailorBarWnd / csHideSailorBarWnd, csQuizSubject, csQuizAnswer.
/// </summary>
public sealed class Systems070Commands : ITextCommand
{
    private static readonly string[] Fleet =
    [
        "AskFleetOpen", "AskFleetJoin", "AskFleetKick", "AskFleetQuit", "AskFleetDismiss", "AskFleetInfo", "AskFleetMemberList",
        "AskFleetMemberInfo", "AskFleetApplyerList", "AskFleetInstate", "AskFleetModifyBulletin", "AskFleetQueryBulletin",
        "AskFleetState", "JoinFleet",
    ];

    private static readonly string[] Auction =
    [
        "AskPostSellOpen", "AskPostSellClose", "AskPostSellSell", "AskPostSellUnSell", "AskPostSellBuy", "AskPostSellModify",
        "AskPostSellSearch", "AskPostSellNext", "AskPostSellPrev", "AskPostSellPageSearch", "AskPostSellPageSell",
        "AskPostSellPut", "AskPostSellPrice",
    ];

    /// <summary>Words of the 0.70 windows fed by the server (docs/systems-070.md "Window feeds").</summary>
    private static readonly string[] Windows =
    [
        "WorkUSKill", "WorkUSkill", "ChooseCityStyle", "SetCityName", "SetDLMap", "Suit", "SuitOne", "_SuitOne", "ChangeCaptain",
        "ASkTable39", "scQueryMatchPlayerHonor", "csQueryMatchLay", "csMatchHistryPrevPage", "csMatchHistryNextPage",
        "csMatchPlayersPrevPage", "csMatchPlayersNextPage", "csSetMatchLeader", "csGuessWinShip",
        "FindSellItem", "FindBuyItem", "FindSellItemPrev", "FindSellItemNext", "FindBuyItemPrev", "FindBuyItemNext",
    ];

    public IEnumerable<string> Names =>
        Fleet.Concat(Auction).Concat(Windows).Concat(ClientSession.CelebrityLists).Concat(["SelectWork", "WorkSkill", "csAddAutoSkill", "csRemoveAutoSkill", "csShowSailorBarWnd",
            "csHideSailorBarWnd", "csQuizSubject", "csQuizAnswer"]);

    public bool Execute(ClientSession session, string[] words)
    {
        string[] args = words[1..];
        int Number(int i) => args.Length > i && int.TryParse(args[i], out int n) ? n : -1;
        var kind = SystemMessageKind.Information;
        string reply = words[0] switch
        {
            "SelectWork" when args.Length == 0 => Open(session),
            "SelectWork" => session.SelectWork(Number(0)),
            "WorkSkill" when args.Length > 0 => session.RaiseWorkStunts([(args[0], 1)], out kind),
            "WorkSkill" => Open(session) + session.WindowEcho(WorkList(session)),
            "WorkUSKill" or "WorkUSkill" => session.RaiseWorkStunts(Pairs(args), out kind),
            "ChooseCityStyle" => session.ChooseColonyStyle(Number(0)),
            "SetCityName" => session.NameColony(string.Join(' ', args)),
            "SetDLMap" => session.SetDevRouteItem(Number(0)),
            "Suit" => session.WearSuit(Number(0)),
            "SuitOne" => session.SetSuitCell(Number(0), Number(1), args.Length > 2 ? args[2] : ""),
            "_SuitOne" => session.SetSuitCell(Number(0), Number(1), ""),
            "ChangeCaptain" => Promote(session, args.Length > 0 ? args[0] : ""),
            "csAddAutoSkill" => session.AddAutoSkill(args.Length > 0 ? args[0] : "", Number(1)),
            "csRemoveAutoSkill" => session.RemoveAutoSkill(Number(0)),
            "csShowSailorBarWnd" when args.Length > 0 => session.ShowSailorBar(Number(0)),
            "csShowSailorBarWnd" => session.QuizQuestion(),
            "csQuizSubject" when session.IsV070 => session.StartQuiz(),
            "csQuizSubject" => session.QuizQuestion(),
            "csHideSailorBarWnd" => session.HideSailorBar(),
            "csQuizAnswer" => session.QuizAnswer(Number(0), Number(1)),
            "csGuessWinShip" when args.Length >= 2 => BoatRaceDirectory.Of(session.Context).PlaceBet(session, Number(0), Number(1)),
            "csGuessWinShip" => BoatRaceDirectory.Of(session.Context).Status(session),
            "ASkTable39" => session.ShowArenaTop(),
            "scQueryMatchPlayerHonor" => session.ShowArenaPlayer(Number(0), args.Length > 1 ? args[1] : ""),
            "csQueryMatchLay" => session.ShowArenaBracket(Number(0), args.Length > 1 ? args[1] : "", args.Length > 2 ? args[2] : ""),
            "csMatchHistryPrevPage" or "csMatchHistryNextPage" => session.ShowArenaHistory(Math.Max(0, Number(0)), words[0].EndsWith("NextPage") ? 1 : -1),
            "csMatchPlayersPrevPage" or "csMatchPlayersNextPage" => session.ShowArenaPlayers(Math.Max(0, Number(0)), words[0].EndsWith("NextPage") ? 1 : -1),
            "csSetMatchLeader" => session.SetMatchLeader(args),
            _ when words[0].StartsWith("FindSellItem", StringComparison.Ordinal) || words[0].StartsWith("FindBuyItem", StringComparison.Ordinal) => session.FindBooth(words[0], args),
            _ when ClientSession.CelebrityLists.Contains(words[0]) => session.ShowCelebrities(words[0]),
            _ when Fleet.Contains(words[0]) => session.FleetCommand(words[0], args),
            _ when Auction.Contains(words[0]) => session.AuctionCommand(words[0], args),
            _ => "",
        };
        if (reply.Length > 0) session.SystemMessage(reply, kind);
        return true;
    }

    private static string Open(ClientSession session)
    {
        session.OpenWorkWindow();
        return "";
    }

    private static string Promote(ClientSession session, string name)
    {
        TeamDirectory.ChangeLeader(session, name);
        return "";
    }

    /// <summary>"WorkUSKill KEY n KEY n ...": key / added-levels pairs.</summary>
    private static List<(string Key, int Levels)> Pairs(string[] args)
    {
        var pairs = new List<(string, int)>();
        for (int i = 0; i + 1 < args.Length; i += 2)
            pairs.Add((args[i], int.TryParse(args[i + 1], out int n) ? n : 0));
        return pairs;
    }

    private static string WorkList(ClientSession session)
    {
        var stunts = Data.WorkStuntCatalog.Stunts.Values.OrderBy(s => s.Key).ToList();
        string route = session.Character.WorkRoute > 0 ? ClientSession.WorkRoutes[session.Character.WorkRoute] : "none";
        return $"Route: {route}; points sea {session.WorkPoints("Sea")}, land {session.WorkPoints("Land")}, crafting {session.WorkPoints("Make")}. Work stunts ({stunts.Count}): " + string.Join(", ", stunts.Take(40).Select(s => $"{s.Key} {s.Title} {session.WorkStuntLevel(s.Key)}/{s.MaxLevel}"));
    }
}
