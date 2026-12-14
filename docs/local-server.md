# Running the Reborn server

The Windows, Linux and macOS client installers already include a local server. Log in through the installed client to start it automatically. For a separate instance or development, use the steps below. Do not start two servers against the same save directory.

## From source on Windows

Install the .NET 9 SDK and Git. From PowerShell in the server checkout, replace the example path with the folder containing resource, then run

```powershell
$env:VCO_CLIENT_PATH = 'C:\Games\Voyage Century Online 0.70\voyage'
dotnet build VoyageCentury.sln -c Release
./tools/build-content.ps1 -ClientPath $env:VCO_CLIENT_PATH
dotnet run --project src/VoyageCentury.Server -c Release -- --bind 127.0.0.1 --list-port 3000 --game-port 3001 --population 200 --full-bots 20
```

On Linux and macOS run from the repository root

```sh
export VCO_CLIENT_PATH="$HOME/Games/Voyage Century Online 0.70/voyage"
dotnet build VoyageCentury.sln -c Release
bash tools/build-content.sh "$VCO_CLIENT_PATH"
dotnet run --project src/VoyageCentury.Server -c Release -- --bind 127.0.0.1 --list-port 3000 --game-port 3001 --population 200 --full-bots 20
```

Check for `Ready list=3000 game=3001`. Open the Unity player, select offline play, enter a fresh local ID and use a unique local password. The first login creates the local account. Type `quit` at the server console to save and shut down. Back up the entire data directory with the server stopped. Keep saves, credentials, the generated folder and logs private.

If you installed the release and want manual control, set `AutoStartLocalServer` to false in the installed openvco.json with the player closed. From the installed Server folder run `.\VoyageCentury.Server.exe` (Windows) or `./VoyageCentury.Server` (Unix). The installer configures ClientPath. Check that the ports in both settings files agree. With automatic launch a private child may use dynamically allocated ports.

## Configuration

Edit files under the server root (the installed Server directory or this checkout) with the server stopped. Keep a backup. Restart to reload. Keep loopback binding for offline play. Neither the old protocol nor the development commands are intended for an Internet-facing service.

| File | Settings and effect |
| --- | --- |
| config/emulator.json | BindAddress and PublicAddress for local hosting, ListPort and GamePort for connections. ClientPath points at the 0.70 voyage directory. VCO_CLIENT_PATH overrides it. |
| data/game/rules.json → Skills | ExperienceFactor controls the required XP for the next skill level. Larger means slower. PhaseOneCap, PhaseTwoCap and TotalLevelCap limit progression. |
| Skills → VoyageExperienceSeconds | Seconds between qualifying sailing awards. Keep positive. Use 20 instead of 10 to halve the frequency for a slower local game. |
| Skills → VoyageExperience, VoyageByTier, AdventureVoyageByTier | Base sailing skill award and the per-tier ordinary and adventure ship tables. The first entry in either array is tier 1. Keep both arrays populated. |
| Skills → ManeuverExperience, StructureSharePercent | Passive maneuverability gain per effective tier and the structure share. See [ship experience](ship-experience.md) for triggering actions and estimates. |
| Skills → CombatExperiencePerDamage, SeaBattleExperiencePerDamage | Land fallback and sea combat XP. A monster’s explicit KillExp takes priority over the land fallback. |
| Skills → WorkExperience, EloquenceExperiencePerProfit | Work awards and trade progression. |
| data/game/rules.json → Vocation | Profession experience thresholds and credit from skill gains, separate from ordinary skill levels. |
| data/game/quests.json and monsters.json | Hand-written quest rewards and monster stats. These are merged with generated world content. Follow the existing schema, IDs and source notes. |

There is no single global XP multiplier. To adjust one activity, change its award or interval. To change the skill curve, the next threshold is ExperienceFactor × (current level + 1)³. For example, with factor 50, advancing from skill 1 takes 400 XP. Existing levels and earned XP are saved. Test changes with a fresh character. Check syntax on Windows with `Get-Content data/game/rules.json -Raw | ConvertFrom-Json | Out-Null`.

## Troubleshooting and verification

- Missing generated content means the generator needs the 0.70 folder containing resource/animation_new. Rerun it after upgrading the game data or generator. Never edit generated output as a permanent fix.
- If the server exits before Ready, inspect the server console, port numbers, permissions and the path in `config/emulator.json`. When running from source, keep `VCO_CLIENT_PATH` set in the same terminal.
- File logging is off by default. To troubleshoot, set `Logging.FileEnabled` to `true` in `config/emulator.json` and restart. The server appends packet traces to `logs/emulator.log`. They can grow quickly, so set the option back to `false` and restart when done. Disabling logging leaves existing files intact.
- For a small integration check use `dotnet test tests/OpenVCO.Integration.Tests -c Release --filter "FullyQualifiedName~Hurricane|FullyQualifiedName~Pirate_Lair"` after building content. The tests read the local installation.
- The [client release workflow](https://github.com/ModdingOldGames/voyage-century-reborn-client/tree/main/Installer) pins a server revision and regenerates the handbook from this same loader. Local tuning does not change the public wiki.
