# Voyage Century Online: Reborn — server emulator

A C# (.NET 9) server emulator for **Voyage Century Online**, targeting the English 0.70 client (IGG, September 2009)
and the slow 2007–2009 game it served. It is the server half of *Voyage Century Online: Reborn*; the Unity client
remake lives in [voyage-century-reborn-client](https://github.com/ModdingOldGames/voyage-century-reborn-client). It
also runs the original 0.70 (and 2007 beta 1.21) client.

This repository is a fork of [Mikael/vco-server-emulator](https://github.com/Mikael/vco-server-emulator): the upstream
history (branch `0.5`) is kept unchanged, and the work of the Reborn project is added on top (branch `main`).
Upstream community: https://discord.gg/9R7ar6yacY

Project direction (a slow journey, no catch-up shortcuts, every value keeps its source and era): see [AGENTS.md](AGENTS.md).

## What is (and is not) in this repository

- **No proprietary game assets and no extracted client data.** Nothing from the Voyage Century Online or Bounty Bay
  Online clients is included: no models, textures, sounds, maps, fonts, and no dumps of the client's text or data
  tables. The world content the server needs from the client (scenes, NPC and monster placements, item, quest and string
  tables) is **extracted locally from your own 0.70 install** by `tools/OpenVCO.ContentGen` into `data/game/generated/`,
  which is git-ignored.
- What *is* here: the server, the shared OpenVCO libraries, the content generator, hand-made game data
  (`data/game/*.json`) and research tables compiled from public web sources of the era (fan wikis, guides, forum posts;
  `data/game/research*`, `data/game/fan`), each value with its source.
- You need your **own Voyage Century Online 0.70 client install**. A Bounty Bay Online 1.9 install is optional and only
  used as a reference during development; no BBO data is shipped.
- The client remake supports custom character packs (alternative player models); none are shipped, and the server only
  relays a pack id.

## Requirements

- .NET 9 SDK
- Your own Voyage Century Online 0.70 client (the `voyage` folder)

## Building the game content

`data/game/generated/` must be built once from your client install (and again after pulling changes to
`tools/OpenVCO.ContentGen` or `data/game`):

    powershell -ExecutionPolicy Bypass -File tools\build-content.ps1 -ClientPath "D:\Games\Voyage Century Online 0.70\voyage"
    # or
    tools/build-content.sh "/path/to/Voyage Century Online 0.70/voyage"

Pass `-Version 1.21` (`.sh`: second argument `1.21`) for the 2007 beta install; that writes `data/game/generated-121`.
The server refuses to start without generated content and says how to build it (set
`OPENVCO_ALLOW_MISSING_GENERATED=1` to start with the hand-made data only). The integration tests need it too, plus
`VCO_CLIENT_PATH` pointing at the install (the format tests use `VCO_CLIENT_PATH` / `VCO_CLIENT_PATH_070`).

Note: a few research tables were left out of this repository because they are mostly copies of the client's own files
(tooltips, buff and item-mall texts) or come from the Bounty Bay Online client (`research-070/bbo`). The generator skips
missing tables. Rebuilt from a 0.70 install, the content has the same counts as the development set except four
instance loot tables (215 instead of 219) that came from the BBO facts. Research from web sources is kept as fact
tables (CSV/JSON with source URL and date per row); copies of the web pages themselves are not included.

## Running

See [Local server setup, saves and XP tuning](docs/local-server.md) for Windows, Linux and macOS.

Place this folder next to the client's `voyage` folder, or set `ClientPath` in `config/emulator.json`, then:

    start-server.bat
    # or
    dotnet run --project src/VoyageCentury.Server

`tools/server-scripts/Start-Server.cmd` / `Stop-Server.cmd` start and stop a published server for the Unity client
(list port 3000, game port 3001). To play with the original client, point `voyage/login.ini` at 127.0.0.1 port 3000
and start `voyage\Core.exe` (`play-local.bat` does both).

## Tests

    dotnet build VoyageCentury.sln
    dotnet test tests/OpenVCO.Protocol.Tests
    dotnet test tests/OpenVCO.Formats.Tests        # needs a client install
    dotnet test tests/OpenVCO.Integration.Tests    # needs generated content and a client install

Eight translation tests (in SeaScriptTextTests, I18nTableTests, PublishedTranslationTests, QuestTextLanguageTests and
PlayerTextLanguageTests) fail in this public repository, and that is expected. They look up English sentences in data/i18n,
but sentences of the original game are stored here as hashes, because they may not be published (docs/i18n.md, "Published
tables"). The game is not affected: tools/build-content writes the readable entries to data/game/generated/i18n-own.

## Cheats / admin commands

The GM chat commands (`/money`, `/go`, `/skill`, ...) are off for everybody by default. To allow them, list the login
names in `config/emulator.json` and restart the server:

```json
"Admin": {
  "Accounts": [ "youraccount" ],
  "AllAccountsAreAdmins": false
}
```

`"AllAccountsAreAdmins": true` makes every account a GM (private single-player servers only). The full list of GM and
player commands is in [docs/gm-commands.md](docs/gm-commands.md).

Single player with the OpenVCO client: no config edit needed. Control Panel > GAME FUNCTIONS > "Enable cheats (local game
only)" switches the GM commands on for the players on your own computer, on the server the client or `Start-Server.cmd`
starts (`--local-cheats-file`, read live). It never reaches another server: see
[docs/gm-commands.md](docs/gm-commands.md#local-game-the-clients-enable-cheats-switch).

## Log file

The server writes `logs/emulator.log` (Info and above, no packet dumps). It is renamed to `emulator.log.1` at 50 MB, so
at most about 100 MB is kept. `Logging` in `config/emulator.json`: `File` (`""` = no file), `FileLevel`
(`Debug`/`Info`/`Warn`/`Error`), `PacketsToFile`, `MaxFileMB` (0 = no limit); see
[docs/hosting-and-bots.md](docs/hosting-and-bots.md#log-file).

## OpenVCO libraries

The protocol, a headless client and a bot framework are shared .NET Standard 2.1 libraries (`src/OpenVCO.*`), usable
from Unity (`tools/sync-unity.sh` builds them into the client's `Assets/Plugins/OpenVCO`). The server can also run
from a library call (`EmbeddedServer.StartAsync`) or as a self-contained exe
(`dotnet publish src/VoyageCentury.Server -p:PublishProfile=win-x64`). See:

- [docs/protocol.md](docs/protocol.md) - the wire protocol and command catalogue
- [docs/gm-commands.md](docs/gm-commands.md) - GM / admin commands and how to enable them
- [docs/hosting-and-bots.md](docs/hosting-and-bots.md) - hosting options, the headless client, bots, tests
- [docs/content-sources.md](docs/content-sources.md) - where every piece of content comes from
- [docs/content-gap.md](docs/content-gap.md) - content the C++ reference server has that this emulator lacks

## Licence

Licensing is **pending the upstream project's decision**: the upstream repository has no licence, so this fork adds
none either. Until a licence is chosen, default copyright applies to the upstream code. This repository contains no
GPL code (the GPL-3.0 Storm Engine ports live only in the client repository; the format readers here are clean-room).

"Voyage Century Online" and "Bounty Bay Online" are trademarks of their owners. This is an unofficial fan project and
is not affiliated with or endorsed by them.
