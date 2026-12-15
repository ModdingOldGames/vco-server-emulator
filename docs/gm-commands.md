# GM / admin commands (cheats)

The emulator has GM and QA chat commands (`/money`, `/go`, `/skill`, ...). They are for server owners and testers, so
by default **nobody** may use them: a player who types one gets "You are not allowed to use this command." The server
console (the window the server runs in, `help` lists its commands) is not affected: whoever runs the server can always
use it.

## Enabling them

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

The OpenVCO client does not turn GM commands on by itself, also not when it starts the local server for offline play
(openvco.json `AutoStartLocalServer`): edit the server's config as above if you want cheats in single player. The
client's Quick Start presets (`/devstate`) need GM rights too.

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
| `/pk`, `/duel`, `/bounty`, `/pvp` | PvP switch, duels, bounties, PvP status |
| `/guildwar`, `/siege`, `/sieges` | guild war, siege declaration, siege info |
| `/explore`, `/authenticate` | land exploration and appraisal (the skills' word commands) |
| `/sail`, `/land` | leave port / come ashore |
| `/bribe`, `/amity` | answer a pirate demand, nation amity |
| `/charmodel` | the client's character-pack choice |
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
| `/go <scene>`, `/ship <scene>`, `/tp <x> <z> [hold]`, `/bring <player>` | travel and teleport |
| `/talk <npc>`, `/opt <n> [target]`, `/prologue` | talk to any NPC from anywhere, dialogue options, start the prologue |
| `/as <player> <command>` | run a command as another player |
| `/prop <name> <value>`, `/script <text>`, `/helm arcs\|straight`, `/devstate ...` | raw properties and scripts, QA switches, the client's Quick Start state |
| `/weather <type\|off> [wind] [hour]`, `/storm [now\|off]` | weather override, storms |
| `/event force\|off\|clear\|list`, `/roman open\|close`, `/fleetbattle start\|stop\|status`, `/siegestart <port>` | events and battles out of schedule |
| `/encounter [kinds]`, `/traffic ...` | pirate encounter now, ambient sea traffic |
| `/botstall [n] [min]`, `/colonysiege ...` | GM errands for population bots (docs/bots.md) |
| any other or unknown `/word` | the GM help line |

Word commands that are GM commands (refused the same way, also through `/cmd`): `SiegeStart <port>` (start a
declared siege now) and `Arena cup start <type>` (start a cup's sign-up now).
