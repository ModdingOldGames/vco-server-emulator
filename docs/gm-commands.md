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

Open to every player:

| Command | What |
|---|---|
| `/where`, `/who` | position, who is online |
| `/version` | the server's version and commit (also printed on the console at start) |
| `/pk`, `/duel`, `/bounty`, `/pvp` | PvP switch, duels, bounties, PvP status |
| `/guildwar`, `/siege`, `/sieges` | guild war, siege declaration, siege info |
| `/explore`, `/authenticate` | land exploration and appraisal (the skills' word commands) |
| `/sail`, `/land` | leave port / come ashore |
| `/bribe`, `/amity` | answer a pirate demand, nation amity |
| `/charmodel` | the client's character-pack choice |
| `/room use <trigger>` | what the client sends for a click on a lever, chest or ladder in one of our own rooms (docs/models.md section 11) |
| `/room out` | what the client sends when it cannot show the room it has just entered: outside again, rooms shut until the next login; only within a minute of coming in |
| `/room nocamps` | what the client sends when it cannot show a camp of ours on this map: nothing of our camps stands in its way until the next login |
| `/cmd <word command>` | run a word command the client could send anyway (its GM words are still checked) |

Chat, whisper, team, guild, market, trade, stall, mail, emotes and the rest of normal play are word commands the client
sends, not slash commands, and are not affected.

GM / QA (need `Admin`):

| Command | What |
|---|---|
| `/money <n>`, `/points <n>` | set silver, game points |
| `/exp [skill] <n>`, `/skill <skill> [level]`, `/stunt US_<key> [level]`, `/vocation [level\|exp n]` | experience, skills, special skills, vocation |
| `/rep <n>`, `/notoriety <n>`, `/release` | reputation, notoriety, leave prison |
| `/give <item> [n]`, `/buff <key> [s]\|off\|list`, `/heal`, `/hull <n>`, `/shiparm <item>` | items, buffs, HP/SP, hull, ram/hook |
| `/guildlevel <n>`, `/questdone <id>`, `/growcrops [s]` | guild level, quest flag, farm growth |
| `/roomstate`, `/roomstate <name> <value>` | list the states of the room or camp of ours you are at, set one |
| `/go <scene>`, `/ship <scene>`, `/tp <x> <z> [hold]`, `/bring <player>` | travel and teleport |
| `/talk <npc>`, `/opt <n> [target]`, `/prologue` | talk to any NPC from anywhere, dialogue options, start the prologue |
| `/as <player> <command>` | run a command as another player |
| `/prop <name> <value>`, `/script <text>`, `/helm arcs\|straight`, `/devstate ...` | raw properties and scripts, QA switches, the client's Quick Start state |
| `/weather`, `/weather <clear\|cloudy\|gathering\|drizzle\|rain\|heavy\|thunder\|clearing\|mist> [city]`, `/weather auto [city]` | show, hold or release a city's weather, for everybody there (docs/city-weather.md) |
| `/weather hour <0-23\|off>`, `/weather <type\|off> [wind] [hour]` | for you alone: time of day; raw sky override (wind on the 0-12 scale, display only) |
| `/storm [now\|off]` | a storm 25 units ahead on the world map; `now` takes the ship into it, `off` out of it |
| `/wind [level] [degrees]` | show the sea wind and its speed factor on your course; on the high seas set its level and direction (it drifts on from there; SeaWind) |
| `/event force\|off\|clear\|list`, `/roman open\|close`, `/fleetbattle start\|stop\|status`, `/siegestart <port>` | events and battles out of schedule |
| `/encounter [kinds]`, `/traffic ...` | pirate encounter now, ambient sea traffic |
| `/botstall [n] [min]`, `/colonysiege ...` | GM errands for population bots (docs/bots.md) |
| any other or unknown `/word` | the GM help line |

Word commands that are GM commands (refused the same way, also through `/cmd`): `SiegeStart <port>` (start a
declared siege now) and `Arena cup start <type>` (start a cup's sign-up now).
