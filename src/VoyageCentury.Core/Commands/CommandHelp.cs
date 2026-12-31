using System.Text.RegularExpressions;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands;

/// <summary>A slash command in the help: its word, its group (<see cref="CommandHelp.Groups"/>), what follows the word (one use
/// a line), an example and what it does.</summary>
public sealed partial record CommandInfo(string Word, string Group, string Arguments, string Example, string What)
{
    public bool Gm => CommandRouter.IsGmSlashCommand(Word);

    public IEnumerable<string> Uses => Arguments.Split('\n').Select(arguments => arguments.Length == 0 ? Word : Word + " " + arguments);

    /// <summary>What the player fills in himself ("&lt;ship or model number&gt;", "[level]"), brackets included. Words to be typed as
    /// they stand ("[on|off]", "list", the "hold" of /tp) are none.</summary>
    public IEnumerable<string> Blanks => Blank().Matches(Arguments).Select(blank => blank.Value);

    /// <summary>The uses with the blanks in the reader's language.</summary>
    public IEnumerable<string> UsesIn(Func<string, string> translate) => Uses.Select(use => Blank().Replace(use, blank => translate(blank.Value)));

    [GeneratedRegex(@"<[a-z][a-z ]+>|\[(?!hold\])[a-z][a-z .]+\]")]
    private static partial Regex Blank();
}

/// <summary>
/// The one list of slash commands: a word that is not in it does not run (CommandRouter.Slash), so no command can be left out.
/// /help and docs/gm-commands.md are made from it. Who may use a command is CommandRouter.PlayerSlashCommands' to say, not this
/// list's. The command words, the words to be typed as they stand and the examples stay English in every language; the
/// explanations and the blanks to be filled in are translated.
/// </summary>
public static class CommandHelp
{
    /// <summary>Group word ("/help ships") and title; players' groups first.</summary>
    public static readonly IReadOnlyList<(string Key, string Title)> Groups =
    [
        ("general", "Everyday commands"),
        ("fights", "Fights between players"),
        ("guild", "Guild and sieges"),
        ("client", "Used by the game itself"),
        ("items", "Items and silver"),
        ("ships", "Ships and sea"),
        ("character", "Character and skills"),
        ("travel", "Travel"),
        ("quests", "Quests, people and guilds"),
        ("world", "Weather and events"),
        ("bots", "Bots and tests"),
    ];

    public static readonly IReadOnlyList<CommandInfo> All =
    [
        new("/help", "general", "[group or command]", "/help give", "Lists the commands you may use."),
        new("/cheats", "general", "[group or command]", "/cheats ships", "The same as /help."),
        new("/where", "general", "", "/where", "Shows the map you are on and your position."),
        new("/who", "general", "", "/who", "Lists who is online."),
        new("/version", "general", "", "/version", "Shows the version of the server."),
        new("/sail", "general", "", "/sail", "Sails out of the port."),
        new("/land", "general", "", "/land", "Goes ashore."),
        new("/explore", "general", "[sailors]", "/explore 5", "Searches the place you are at, or sends sailors ashore."),
        new("/authenticate", "general", "", "/authenticate", "Appraises your finds."),
        new("/amity", "general", "", "/amity", "Shows how the nations think of you."),
        new("/bribe", "general", "[pay|refuse]", "/bribe pay", "Answers pirates who demand silver."),

        new("/pk", "fights", "[on|off]", "/pk on", "Lets you attack other players, or stops it."),
        new("/pvp", "fights", "", "/pvp", "Shows your standing in fights with players."),
        new("/duel", "fights", "<player>", "/duel Marco", "Challenges a player close by to a duel."),
        new("/bounty", "fights", "<player> <silver>", "/bounty Marco 5000", "Puts a price on the head of a player."),
        new("/confess", "fights", "", "/confess", "Pays the priest beside you to forgive your crimes."),

        new("/guild", "guild", "", "/guild", "Shows the level and the fund of your guild."),
        new("/guilddonate", "guild", "<silver>", "/guilddonate 5000", "Gives silver to your guild."),
        new("/guildtask", "guild", "", "/guildtask", "Hands in the goods of the guild task."),
        new("/guildwar", "guild", "<guild>", "/guildwar Sea Wolves", "Declares war on another guild."),
        new("/siege", "guild", "<port> [bid]", "/siege Athens", "Declares a siege of a port."),
        new("/sieges", "guild", "", "/sieges", "Lists the ports, who holds them and the sieges planned."),

        new("/charmodel", "client", "<pack>|original", "/charmodel original", "Chooses the character pack you are drawn with."),
        new("/room", "client", "use <trigger>\nout\nnocamps", "/room out", "Clicks and ways out in the rooms the project built itself."),
        new("/cmd", "client", "<game command>", "/cmd Arena team land", "Sends a command of the game's own windows."),

        new("/give", "items", "<article> [number]", "/give Old Cutlass 2", "Puts articles into your bag, by name or by key."),
        new("/money", "items", "<silver>", "/money 100000", "Sets the silver you carry."),
        new("/points", "items", "<points>", "/points 500", "Sets your game points."),

        new("/giveship", "ships", "<ship or model number>\nlist", "/giveship Cruiser", "Puts a ship into your dock. Part of the name is enough."),
        new("/companyship", "ships", "eic|astrolabe|blackpennant <1-5>", "/companyship blackpennant 3", "Puts your company ship at a grade, or gives you one."),
        new("/ship", "ships", "<map number>", "/ship 1024003", "Takes you to a map aboard your ship."),
        new("/shiparm", "ships", "<ram or hook>", "/shiparm Iron Ram", "Fits a ram or a grappling hook to your ship."),
        new("/hull", "ships", "<points>", "/hull 500", "Sets the hull of your ship. 0 sinks her at sea."),
        new("/helm", "ships", "arcs|straight", "/helm arcs", "Makes ships turn in arcs, or sail in straight legs."),
        new("/wind", "ships", "[level] [degrees]", "/wind 6 90", "Shows the wind, or sets it on the high seas."),
        new("/storm", "ships", "[now|off]", "/storm now", "Raises a storm ahead, or ends the one you are in."),
        new("/encounter", "ships", "[kind ...]", "/encounter armed raiding", "Sends pirates after you at once."),
        new("/traffic", "ships", "\nlaunch <class> [port]\nhour <0-23|off>", "/traffic launch trade Athens", "Shows the ships on the world map, or sends one out."),

        new("/skill", "character", "<skill> [level]", "/skill sword 40", "Teaches you a skill and sets its level."),
        new("/exp", "character", "[skill] <points>", "/exp sword 5000", "Gives experience, without a skill to the one of your weapon."),
        new("/stunt", "character", "<special skill> [level]", "/stunt US_SWORD1 1", "Teaches you a special skill, by its key."),
        new("/vocation", "character", "[level]\nexp <points>", "/vocation 30", "Shows or sets your vocation level."),
        new("/heal", "character", "", "/heal", "Fills your HP and SP."),
        new("/buff", "character", "<key> [seconds]\noff <key>\nlist", "/buff AT1 600", "Puts an effect on you, takes it off or lists yours."),
        new("/rep", "character", "<points>", "/rep 1000", "Gives you reputation."),
        new("/notoriety", "character", "<points>", "/notoriety 0", "Sets your notoriety."),
        new("/company", "character", "eic|astrolabe|blackpennant <0-10>", "/company blackpennant 6", "Sets your rank in a company. 0 = no member."),
        new("/release", "character", "", "/release", "Lets you out of prison."),

        new("/go", "travel", "<map number>", "/go 1024001", "Takes you to a map on foot. /where shows a map's number."),
        new("/tp", "travel", "<x> <z> [hold]", "/tp 120 80", "Moves you to a place on this map."),
        new("/bring", "travel", "<player>", "/bring Marco", "Brings a player of this map to you."),

        new("/questdone", "quests", "<quest number>", "/questdone 145", "Marks a quest as done."),
        new("/prologue", "quests", "", "/prologue", "Starts the prologue."),
        new("/talk", "quests", "<person number>", "/talk 28061", "Talks to a person from anywhere."),
        new("/opt", "quests", "<number> [person number]", "/opt 1", "Chooses an answer in the talk."),
        new("/guildlevel", "quests", "<1-10>", "/guildlevel 5", "Sets the level of your guild."),
        new("/siegestart", "quests", "<port>", "/siegestart Athens", "Starts a declared siege now."),
        new("/colonysiege", "quests", "\nguild <name>\nrival [guild]\nstart <colony> [minutes]\ndefend <colony> [number]\nend <colony>", "/colonysiege rival", "Shows the colonies, or sets up a siege of one."),

        new("/weather", "world", "\n<state> [city]\nauto [city]\nhour <0-23|off>\n<type|off> [wind] [hour]", "/weather rain Athens", "Shows or sets the weather of a city, or your own hour of the day."),
        new("/event", "world", "list\nforce <event>\noff <event>\nclear", "/event force fishing", "Starts and ends the events of the year."),
        new("/roman", "world", "open|close", "/roman open", "Opens or closes the Roman Arena."),
        new("/fleetbattle", "world", "start|stop|status", "/fleetbattle start", "Starts or ends the Oslo Fleet Contention."),
        new("/growcrops", "world", "[seconds]", "/growcrops 600", "Makes your plants grow."),
        new("/overland", "world", "start <trip> <stops> [encounter]", "/overland start athens 5", "Sets out on an overland expedition, if wanted at a given encounter."),
        new("/roomstate", "world", "\n<name> <value>", "/roomstate", "Shows or sets the state of a room the project built itself."),

        new("/botstall", "bots", "[number] [minutes]", "/botstall 3 20", "Lets bots open booths around you."),
        new("/as", "bots", "<player> <command>", "/as Marco /heal", "Runs a command as another player."),
        new("/prop", "bots", "<property> <value>", "/prop Level 5", "Sets a property of your character as the client sees it."),
        new("/script", "bots", "<text>", "/script TopText Hello", "Sends a line of script to your client."),
        new("/devstate", "bots", "<key=value> ...", "/devstate money=5000 hour=12", "Sets several things at once, as Quick Start does."),
    ];

    private static readonly Dictionary<string, CommandInfo> ByWord = All.ToDictionary(command => command.Word, StringComparer.OrdinalIgnoreCase);

    public static CommandInfo? Find(string word) => ByWord.GetValueOrDefault(word);

    /// <summary>Told to a player whose slash word is no command.</summary>
    public static void Unknown(ClientSession session, string word)
        => session.SystemMessage($"There is no command {word}. Type /help for a list.");

    /// <summary>"/help", "/help ships", "/help give": only what the player may use, in short lines.</summary>
    public static void Show(ClientSession session, string[] words)
    {
        bool gm = CommandRouter.IsAdmin(session);
        string asked = words.Length > 1 ? words[1] : "";
        if (asked.Length == 0)
        {
            session.SystemMessage(session.Tr("Commands you can type here. For more: /help and a word below, like /help general."));
            foreach ((string key, string title) in Groups)
            {
                List<CommandInfo> open = Of(key, gm);
                if (open.Count > 0) session.SystemMessage($"[{key}] {session.Tr(title)}: {string.Join(" ", open.Select(command => command.Word))}");
            }
            if (!gm) CheatsOff(session);
            return;
        }
        // "/help ship" is the group; the command of that name is in it, and "/help /ship" shows it alone
        string group = asked.StartsWith('/') ? "" : Groups.FirstOrDefault(g => Same(g.Key, asked)).Key ?? "";
        if (group.Length > 0)
        {
            List<CommandInfo> open = Of(group, gm);
            if (open.Count == 0) { CheatsOff(session); return; }
            foreach (CommandInfo command in open) session.SystemMessage($"{command.Example} - {session.Tr(command.What)}");
            return;
        }
        if (Find(asked.StartsWith('/') ? asked : "/" + asked) is not { } one) Unknown(session, asked);
        else if (one.Gm && !gm) CheatsOff(session);
        else Explain(session, one);

        static bool Same(string key, string asked) => key.TrimEnd('s').Equals(asked.TrimEnd('s', 'S'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>One command: what it does, its uses and an example. Also the answer to a command typed wrong.</summary>
    public static void Explain(ClientSession session, CommandInfo command)
    {
        session.SystemMessage($"{command.Word}: {session.Tr(command.What)}");
        foreach (string use in command.UsesIn(session.Tr)) session.SystemMessage(use);
        if (command.Example != command.Word) session.SystemMessage($"{session.Tr("Example")}: {command.Example}");
    }

    private static void CheatsOff(ClientSession session)
        => session.SystemMessage("Cheats are off. In your own local game: Control Panel (Ctrl+Q) > GAME FUNCTIONS > Enable cheats.");

    private static List<CommandInfo> Of(string group, bool gm) => All.Where(command => command.Group == group && (gm || !command.Gm)).ToList();
}
