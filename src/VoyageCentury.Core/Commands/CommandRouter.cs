using VoyageCentury.Core.Commands.Commands;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands;

public interface ITextCommand
{
    IEnumerable<string> Names { get; }

    bool Execute(ClientSession session, string[] words);
}

public sealed class CommandRouter
{
    private static readonly HashSet<string> ClientCommands =
    [
        "AddBlacklist", "AddFriend", "AddShortcut", "AdjShipSpeed", "ApplyConsDept", "Buy", "BuySailor", "BuyShip",
        "CancelStallItem", "ChangeTeamOceanMode", "CheckStallBuy", "CloseConsDept", "ConsFireOut", "ConsRelationCmd",
        "Contraband", "CreateCons", "CreateConsDept", "DepositMoney", "display", "DoAction", "EncashMoney", "ERROR",
        "FireSailor", "GetPlayerInfo", "GetRecvItem", "HandToShortcut", "ItemPwdLogin", "ItemPwdSet", "JoinCons",
        "KickOut", "MakingItem", "nt", "QMI", "QueryRebuildShip", "QuerySTObj", "RebuildShip", "RebuildStatuary",
        "ReferConsTaskItem", "RemoveBlacklist", "RemoveFriend", "RemoveItem", "RemoveShortcut", "RemoveSM", "Repair", "AskRepair", "BoothPrice", "BoothFind",
        "rm", "SailDye", "SaveItem", "SaveSM", "SeeMemory", "SeeMemoryNum", "SeeRw_List", "SeeRw_ListNum", "Select",
        "Sell", "SellCard", "SendItem", "SendMoney", "SendSM", "SetConsDept", "SetConsDuty", "SetConsTenet",
        "SetExchange", "SetTitle", "ShipDye", "ShortcutPage", "Skill", "StallBuy", "StallSell", "StartStall", "State",
        "StatueSetMessage", "TakeUp", "TeamInvite", "TeamObj", "TransferConsProffer", "Unlay", "UseTo",
        "UseToBoxItem", "UseUniqueSkill", "WarCitySetting",
        "ChangePetName", "NoviceToNext", "PetCmd", "PetSkill", "ShowRewardInfo", "RecvSM", "RepairShip", "RenameShip", "ChangeShip", "FleetList", "SellShip", "NextAmmo",
        "ConsQuit", "ConsDismiss", "HandTo", "Chuck", "CloseConsApply", "ProcessConsApply", "ChangeConsWarState", "BeforeConsBid",
        // the offshore window dlgExitOffing (UILogic_Main [RE])
        "GoPort", "LeaveGroup",
        // the boarding deck's three sailor orders (0.70 maptype 6 panel, BoardingDirectory)
        "SailorAi",
    ];

    /// <summary>The refusal a player gets for a GM command.</summary>
    public const string NotAllowed = "You are not allowed to use this command.";

    /// <summary>
    /// Slash commands every player may use: normal play (PvP, sieges, exploration, the pirates' bribe, leaving and
    /// entering port), information (/where, /who, /version, /help), the client's own character-pack choice (/charmodel), its clicks in our own rooms (/room) and /cmd, which
    /// only runs word commands a client may send anyway (the GM words among them are checked again in &lt;see cref="Execute"/&gt;).
    /// Every other slash command is a GM / QA command (docs/gm-commands.md) and needs EmulatorSettings.Admin.
    /// </summary>
    public static readonly IReadOnlySet<string> PlayerSlashCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "/where", "/who", "/pk", "/duel", "/bounty", "/pvp", "/confess", "/guildwar", "/guilddonate", "/guildtask", "/guild", "/siege", "/sieges", "/explore", "/authenticate",
        "/sail", "/land", "/bribe", "/amity", "/charmodel", "/room", "/cmd", "/version", "/help", "/cheats",
    };

    /// <summary>Word commands (sent as text, or through /cmd) that are GM commands: SiegeStart starts a declared siege now,
    /// "Arena cup start" starts a cup's sign-up now.</summary>
    public static bool IsGmWordCommand(string[] words)
        => words.Length > 0 && (words[0] == "SiegeStart"
            || words[0] == "Arena" && words.Length > 2 && words[1].Equals("cup", StringComparison.OrdinalIgnoreCase)
                && words.Skip(2).Any(w => w.Equals("start", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether a slash command needs GM rights.</summary>
    public static bool IsGmSlashCommand(string word) => !PlayerSlashCommands.Contains(word);

    public static bool IsAdmin(ClientSession session)
        => session.Context.Settings.Admin.IsAdmin(session.Account, localPlayer: !session.IsBot && session.FromThisMachine);

    private readonly Dictionary<string, ITextCommand> _commands = [];
    private readonly SlashCommands _slash = new();

    public CommandRouter Add(ITextCommand command)
    {
        foreach (string name in command.Names) _commands[name] = command;
        return this;
    }

    public static CommandRouter CreateDefault()
        => new CommandRouter()
            .Add(new SelectCommand())
            .Add(new SellCommand())
            .Add(new BuyCommand())
            .Add(new RemoveItemCommand())
            .Add(new DropItemCommand())
            .Add(new ShortcutCommands())
            .Add(new GroupCommands())
            .Add(new BankCommands())
            .Add(new DoActionCommand())
            .Add(new AdjShipSpeedCommand())
            .Add(new SetTitleCommand())
            .Add(new ShipServiceCommands())
            .Add(new SendMoneyCommand())
            .Add(new UnlayCommand())
            .Add(new ChannelChatCommand())
            .Add(new MotionCommands())
            .Add(new TakeUpCommand())
            .Add(new WorldActionCommands())
            .Add(new SkillCommand())
            .Add(new UseUniqueSkillCommand())
            .Add(new QuestLogCommands())
            .Add(new NoviceCommands())
            .Add(new PetCommands())
            .Add(new PackCommands())
            .Add(new ExchangeCommand())
            .Add(new SwitchCommand())
            .Add(new TradeCommands())
            .Add(new StallCommands())
            .Add(new MailCommands())
            .Add(new CraftingCommands())
            .Add(new TeamCommands())
            .Add(new TeamChatCommand())
            .Add(new LogoutCommands())
            .Add(new PlayerInfoCommand())
            .Add(new FriendCommands())
            .Add(new ChatChannelCommand())
            .Add(new AnswerCommand())
            .Add(new LeaveGroupCommand())
            .Add(new GuildCommands())
            .Add(new GuildChatCommand())
            .Add(new FleetCommands())
            .Add(new CompanyShipCommands())
            .Add(new EventCommands())
            .Add(new PvpCommands())
            .Add(new SiegeCommands())
            .Add(new HandToCommand())
            .Add(new MoveShipItemCommand())
            .Add(new MoveBagItemCommand())
            .Add(new FitShipCellCommand())
            .Add(new DiscoveryCommands())
            .Add(new SeaCommands())
            .Add(new Content070Commands())
            .Add(new V070QueryCommands())
            .Add(new BuffTableCommand())
            .Add(new Systems070Commands())
            .Add(new CommandWindowCommands())
            .Add(new MarketCommands())
            .Add(new CodexCommands())
            .Add(new TownLifeCommands())
            .Add(new LanguageCommand());

    public bool Knows(string name) => ClientCommands.Contains(name);

    public IEnumerable<string> Implemented => _commands.Keys.Order();

    public IEnumerable<string> NotImplemented => ClientCommands.Where(name => !_commands.ContainsKey(name)).Order();

    public bool Execute(ClientSession session, string[] words)
    {
        if (!_commands.TryGetValue(words[0], out ITextCommand? command)) return false;
        if (IsGmWordCommand(words) && !IsAdmin(session))
        {
            Refuse(session, string.Join(' ', words));
            return true;
        }
        return command.Execute(session, words);
    }

    /// <summary>A chat line starting with "/": only words in <see cref="CommandHelp.All"/>, and GM commands (all but &lt;see cref="PlayerSlashCommands"/&gt;) only for admins.</summary>
    public void Slash(ClientSession session, string[] words)
    {
        if (words.Length == 0) return;
        if (CommandHelp.Find(words[0]) is not { } command)
        {
            CommandHelp.Unknown(session, words[0]);
            return;
        }
        words = [command.Word, .. words[1..]]; // "/Give" is "/give"
        if (IsGmSlashCommand(words[0]) && !IsAdmin(session))
        {
            Refuse(session, string.Join(' ', words));
            return;
        }
        if (SeaCommands.Slash(session, words) || GmErrandCommands.Slash(session, words)) return;
        _slash.Execute(session, words, this);
    }

    private static void Refuse(ClientSession session, string line)
    {
        Logging.Log.Info(session.Tag, $"{session.Name} ({session.Account}) refused GM command: {line}");
        session.SystemMessage(NotAllowed);
    }
}
