# GM / admin commands (cheats)

The emulator has GM and QA chat commands (`/money`, `/go`, `/skill`, ...). They are for server owners and testers, so
by default **nobody** may use them: a player who types one gets "You are not allowed to use this command." The server
console (the window the server runs in, `help` lists its commands) is not affected: whoever runs the server can always
use it.

## Local game: the client's "Enable cheats" switch

For single player there is nothing to edit: in the OpenVCO client, Control Panel (Ctrl+Q) > GAME FUNCTIONS > **Enable
cheats (local game only)** > Yes, then Yes at the bottom of the page. While it is on, the server **this computer runs for
offline play** lets the players on this computer use the GM commands, from their next command on (no restart). Off (the
default): they are refused like everywhere else.

How it works, and why it cannot give anyone GM rights on somebody else's server:

- The client never sends the switch to a server. It saves `EnableCheats` in its openvco.json, and the local server is
  *started* with `--local-cheats-file <that openvco.json>`: by the client when it starts the server itself (installed game,
  openvco.json `AutoStartLocalServer`) and by `Start-Server.cmd` / `Start-Server.ps1` (player bundle, dev builds). The
  server reads the file again whenever it changes; a missing or unreadable file means off.
- Only the person who starts a server decides its command line, so a remote or public server never sees the switch.
- Even with the switch on, only players connected **from this computer** (loopback: 127.0.0.1 / ::1) get GM rights, and no
  bot. A host that binds to its LAN or public address and started with the switch still gives nobody else GM rights.
- `--local-cheats` (no file) turns local cheats on for the whole run, for scripts. Neither option can be set in
  `config/emulator.json` (both are ignored there), so a dedicated server's config cannot switch them on by accident.
- The server logs the state at start ("GM commands: ...; local cheats off for players on this machine, following
  EnableCheats in ...").

A local server started by an older script or client (without `--local-cheats-file`) ignores the switch: restart it with the
current `Start-Server.cmd`, or use the Admin block below.

## Dedicated servers: the Admin block

In `config/emulator.json` next to the server (for the player bundle: `Server/config/emulator.json`), restart after a change:

```json
"Admin": {
  "Accounts": [ "skipper", "tester2" ],
  "AllAccountsAreAdmins": false
}
```

- `Accounts`: login names (not character names) that may use GM commands. Case does not matter.
- `AllAccountsAreAdmins`: `true` makes every account a GM. Meant for a private single-player or test server only:
  never on a server other people join.

The server logs who has GM rights at start ("GM commands: ...") and every refused GM command.

The `Admin` block applies to every connection, local or not: use it for a server other people join, and the client switch
above for your own offline game. The client's Quick Start presets (`/devstate`) need GM rights too: either way works.

Updating keeps this file: the client's build (Editor/OpenVCOServerBundle) and the installer's update keep the player's
`Server/config/emulator.json`, and the build adds only the settings it lacks from the new default
(missing keys are added, nothing else is changed; `VoyageCentury.Server --merge-config <new default> <emulator.json>` does
the same for scripts and installers).

Tests and development hosts set `Admin.AllAccountsAreAdmins = true` (tests/OpenVCO.Integration.Tests: `ServerFixture`
and the hosts that start their own server).

## Which commands are GM commands

The rule is kept in one place, `CommandRouter` (src/VoyageCentury.Core/Commands/CommandRouter.cs): every slash command
that is **not** in `CommandRouter.PlayerSlashCommands` needs GM rights, so a new slash command is a GM command until it
is added to that list.

In the game, `/help` (or `/cheats`) lists the commands the player may use, `/help ships` a group and `/help give` one
command. That list and the tables below come from one place, `CommandHelp.All` (src/VoyageCentury.Core/Commands/CommandHelp.cs):
a word without an entry there does not run, and `CommandHelpTests` fails while the code, the list and this page differ (run it
with `OPENVCO_WRITE_DOCS=1` to write the tables here anew). An explanation also needs its entry in `data/i18n/*/system.json`.

<!-- commands: made from CommandHelp.All, do not edit by hand -->
Open to every player:

**Everyday commands** (`/help general`)

| Command | What | Example |
|---|---|---|
| `/help [group or command]` | Lists the commands you may use. | `/help give` |
| `/cheats [group or command]` | The same as /help. | `/cheats ships` |
| `/where` | Shows the map you are on and your position. | `/where` |
| `/who` | Lists who is online. | `/who` |
| `/version` | Shows the version of the server. | `/version` |
| `/sail` | Sails out of the port. | `/sail` |
| `/land` | Goes ashore. | `/land` |
| `/explore [sailors]` | Searches the place you are at, or sends sailors ashore. | `/explore 5` |
| `/authenticate` | Appraises your finds. | `/authenticate` |
| `/amity` | Shows how the nations think of you. | `/amity` |
| `/bribe [pay\|refuse]` | Answers pirates who demand silver. | `/bribe pay` |

**Fights between players** (`/help fights`)

| Command | What | Example |
|---|---|---|
| `/pk [on\|off]` | Lets you attack other players, or stops it. | `/pk on` |
| `/pvp` | Shows your standing in fights with players. | `/pvp` |
| `/duel <player>` | Challenges a player close by to a duel. | `/duel Marco` |
| `/bounty <player> <silver>` | Puts a price on the head of a player. | `/bounty Marco 5000` |
| `/confess` | Pays the priest beside you to forgive your crimes. | `/confess` |

**Guild and sieges** (`/help guild`)

| Command | What | Example |
|---|---|---|
| `/guild` | Shows the level and the fund of your guild. | `/guild` |
| `/guilddonate <silver>` | Gives silver to your guild. | `/guilddonate 5000` |
| `/guildtask` | Hands in the goods of the guild task. | `/guildtask` |
| `/guildwar <guild>` | Declares war on another guild. | `/guildwar Sea Wolves` |
| `/siege <port> [bid]` | Declares a siege of a port. | `/siege Athens` |
| `/sieges` | Lists the ports, who holds them and the sieges planned. | `/sieges` |

**Used by the game itself** (`/help client`)

| Command | What | Example |
|---|---|---|
| `/charmodel <pack>\|original` | Chooses the character pack you are drawn with. | `/charmodel original` |
| `/room use <trigger>`<br>`/room out`<br>`/room nocamps` | Clicks and ways out in the rooms the project built itself. | `/room out` |
| `/cmd <game command>` | Sends a command of the game's own windows. | `/cmd Arena team land` |

GM / QA (need `Admin` or the cheats switch):

**Items and silver** (`/help items`)

| Command | What | Example |
|---|---|---|
| `/give <article> [number]` | Puts articles into your bag, by name or by key. | `/give Old Cutlass 2` |
| `/money <silver>` | Sets the silver you carry. | `/money 100000` |
| `/points <points>` | Sets your game points. | `/points 500` |

**Ships and sea** (`/help ships`)

| Command | What | Example |
|---|---|---|
| `/giveship <ship or model number>`<br>`/giveship list` | Puts a ship into your dock. Part of the name is enough. | `/giveship Cruiser` |
| `/companyship eic\|astrolabe\|blackpennant <1-5>` | Puts your company ship at a grade, or gives you one. | `/companyship blackpennant 3` |
| `/ship <map number>` | Takes you to a map aboard your ship. | `/ship 1024003` |
| `/shiparm <ram or hook>` | Fits a ram or a grappling hook to your ship. | `/shiparm Iron Ram` |
| `/hull <points>` | Sets the hull of your ship. 0 sinks her at sea. | `/hull 500` |
| `/helm arcs\|straight` | Makes ships turn in arcs, or sail in straight legs. | `/helm arcs` |
| `/wind [level] [degrees]` | Shows the wind, or sets it on the high seas. | `/wind 6 90` |
| `/storm [now\|off]` | Raises a storm ahead, or ends the one you are in. | `/storm now` |
| `/encounter [kind ...]` | Sends pirates after you at once. | `/encounter armed raiding` |
| `/traffic`<br>`/traffic launch <class> [port]`<br>`/traffic hour <0-23\|off>` | Shows the ships on the world map, or sends one out. | `/traffic launch trade Athens` |

**Character and skills** (`/help character`)

| Command | What | Example |
|---|---|---|
| `/skill <skill> [level]` | Teaches you a skill and sets its level. | `/skill sword 40` |
| `/exp [skill] <points>` | Gives experience, without a skill to the one of your weapon. | `/exp sword 5000` |
| `/stunt <special skill> [level]` | Teaches you a special skill, by its key. | `/stunt US_SWORD1 1` |
| `/vocation [level]`<br>`/vocation exp <points>` | Shows or sets your vocation level. | `/vocation 30` |
| `/heal` | Fills your HP and SP. | `/heal` |
| `/buff <key> [seconds]`<br>`/buff off <key>`<br>`/buff list` | Puts an effect on you, takes it off or lists yours. | `/buff AT1 600` |
| `/rep <points>` | Gives you reputation. | `/rep 1000` |
| `/notoriety <points>` | Sets your notoriety. | `/notoriety 0` |
| `/company eic\|astrolabe\|blackpennant <0-10>` | Sets your rank in a company. 0 = no member. | `/company blackpennant 6` |
| `/release` | Lets you out of prison. | `/release` |

**Travel** (`/help travel`)

| Command | What | Example |
|---|---|---|
| `/go <map number>` | Takes you to a map on foot. /where shows a map's number. | `/go 1024001` |
| `/tp <x> <z> [hold]` | Moves you to a place on this map. | `/tp 120 80` |
| `/bring <player>` | Brings a player of this map to you. | `/bring Marco` |

**Quests, people and guilds** (`/help quests`)

| Command | What | Example |
|---|---|---|
| `/questdone <quest number>` | Marks a quest as done. | `/questdone 145` |
| `/prologue` | Starts the prologue. | `/prologue` |
| `/talk <person number>` | Talks to a person from anywhere. | `/talk 28061` |
| `/opt <number> [person number]` | Chooses an answer in the talk. | `/opt 1` |
| `/guildlevel <1-10>` | Sets the level of your guild. | `/guildlevel 5` |
| `/siegestart <port>` | Starts a declared siege now. | `/siegestart Athens` |
| `/colonysiege`<br>`/colonysiege guild <name>`<br>`/colonysiege rival [guild]`<br>`/colonysiege start <colony> [minutes]`<br>`/colonysiege defend <colony> [number]`<br>`/colonysiege end <colony>` | Shows the colonies, or sets up a siege of one. | `/colonysiege rival` |

**Weather and events** (`/help world`)

| Command | What | Example |
|---|---|---|
| `/weather`<br>`/weather <state> [city]`<br>`/weather auto [city]`<br>`/weather hour <0-23\|off>`<br>`/weather <type\|off> [wind] [hour]` | Shows or sets the weather of a city, or your own hour of the day. | `/weather rain Athens` |
| `/event list`<br>`/event force <event>`<br>`/event off <event>`<br>`/event clear` | Starts and ends the events of the year. | `/event force fishing` |
| `/roman open\|close` | Opens or closes the Roman Arena. | `/roman open` |
| `/fleetbattle start\|stop\|status` | Starts or ends the Oslo Fleet Contention. | `/fleetbattle start` |
| `/growcrops [seconds]` | Makes your plants grow. | `/growcrops 600` |
| `/overland start <trip> <stops> [encounter]` | Sets out on an overland expedition, if wanted at a given encounter. | `/overland start athens 5` |
| `/roomstate`<br>`/roomstate <name> <value>` | Shows or sets the state of a room the project built itself. | `/roomstate` |

**Bots and tests** (`/help bots`)

| Command | What | Example |
|---|---|---|
| `/botstall [number] [minutes]` | Lets bots open booths around you. | `/botstall 3 20` |
| `/as <player> <command>` | Runs a command as another player. | `/as Marco /heal` |
| `/prop <property> <value>` | Sets a property of your character as the client sees it. | `/prop Level 5` |
| `/script <text>` | Sends a line of script to your client. | `/script TopText Hello` |
| `/devstate <key=value> ...` | Sets several things at once, as Quick Start does. | `/devstate money=5000 hour=12` |
<!-- commands end -->

Notes:

- `/giveship` puts the ship into the dock of the port you are in, as a bought one: no silver, material or skill is asked, the
  flagship stays as she is, and the fleet limit holds. It needs dry land.
- `/room` is what the client sends for a click on a lever, chest or ladder in one of our own rooms (docs/models.md section 11);
  `out` when it cannot show the room it has just entered (within a minute of coming in; rooms stay shut until the next login);
  `nocamps` when it cannot show a camp of ours on this map: nothing of our camps stands in its way until the next login.
- `/cmd` runs a word command the client could send anyway; its GM words are still checked.
- `/weather <state>` (clear, cloudy, gathering, drizzle, rain, heavy, thunder, clearing, mist) holds the weather for everybody in
  the city, `auto` gives it back to its calendar (docs/city-weather.md). `hour` and `<type|off> [wind] [hour]` are for you alone.
- `/storm` raises one 25 units ahead on the world map; `now` takes the ship into it, `off` out of it.
- `/wind <level> [degrees]` sets the high seas' wind, which drifts on from there (SeaWind).
- `/botstall` and `/colonysiege` are errands for population bots (docs/bots.md).

Word commands that are GM commands (refused the same way, also through `/cmd`): `SiegeStart <port>` (start a
declared siege now) and `Arena cup start <type>` (start a cup's sign-up now).
