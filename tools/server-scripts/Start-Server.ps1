<#
.SYNOPSIS
  Starts the OpenVCO offline server (VoyageCentury.Server.exe) in this console, with the living bot population.

.DESCRIPTION
  Play offline: run Start-Server.cmd, wait for "Ready", then start OpenVCO2007.exe and log in.
  The server binds 127.0.0.1, list port 3000 / game port 3001 (what the player connects to). It reports Ready within a
  few seconds; the population (1000 bot characters) loads / catches up / is created in the background afterwards
  ("Population warming up n/1000" ... "Population ready"). Stop with Ctrl+C, by typing quit, by closing this window, or
  with Stop-Server.cmd: the server saves accounts and the population before it exits.

  Client install (the folder that holds resource\): -ClientPath, else ClientPath of the player's openvco.json
  (next to the player in an installed game, else %USERPROFILE%\AppData\LocalLow\DefaultCompany\OpenVCO2007Client\openvco.json),
  else the server config's ClientPath.

  Cheats: the server follows the player's Options switch "Enable cheats (local game only)" (EnableCheats in that
  openvco.json, read live): while it is on, players on this computer may use the GM commands (docs/gm-commands.md).
#>
param(
    [string]$ClientPath = "",
    [int]$Population = 1000,
    [int]$FullBots = 20,
    [int]$PlayerBots = -1,      # -1 = the server config's PlayerBots.Count
    [int]$ListPort = 3000,
    [int]$GamePort = 3001
)
$ErrorActionPreference = "Stop"

# the exe: Server\ next to the player (Builds/Win64), or this folder (the dev publish output)
$exe = Join-Path $PSScriptRoot "Server\VoyageCentury.Server.exe"
if (-not (Test-Path $exe)) { $exe = Join-Path $PSScriptRoot "VoyageCentury.Server.exe" }
if (-not (Test-Path $exe)) { Write-Host "VoyageCentury.Server.exe not found next to this script (or in Server\)." -ForegroundColor Red; exit 1 }
$root = Split-Path $exe -Parent

# the player's settings: next to the player in an installed game (installed.local), else the player's profile folder
$json = Join-Path $PSScriptRoot "openvco.json"
if (-not ((Test-Path (Join-Path $PSScriptRoot "installed.local")) -and (Test-Path $json))) {
    $json = Join-Path $env:USERPROFILE "AppData\LocalLow\DefaultCompany\OpenVCO2007Client\openvco.json"
}
if (-not $ClientPath) {
    if (Test-Path $json) {
        try { $ClientPath = (Get-Content $json -Raw | ConvertFrom-Json).ClientPath } catch { }
    }
}

# already running? (the player connects to the one that is up)
$probe = New-Object System.Net.Sockets.TcpClient
try {
    $wait = $probe.ConnectAsync("127.0.0.1", $ListPort).Wait(700)
    if ($wait -and $probe.Connected) {
        Write-Host "A server already listens on 127.0.0.1:$ListPort - start OpenVCO2007.exe (Stop-Server.cmd stops it)." -ForegroundColor Yellow
        exit 0
    }
} catch { } finally { $probe.Dispose() }

$arguments = @("--bind", "127.0.0.1", "--list-port", "$ListPort", "--game-port", "$GamePort",
               "--population", "$Population", "--full-bots", "$FullBots", "--bots", "0")
if ($PlayerBots -ge 0) { $arguments += @("--playerbots", "$PlayerBots") }
# the Options switch "Enable cheats (local game only)": the server reads EnableCheats from the file (missing = off)
$arguments += @("--local-cheats-file", $json)
if ($ClientPath) {
    if (-not (Test-Path (Join-Path $ClientPath "resource"))) { Write-Host "No resource\ folder in $ClientPath (client install)." -ForegroundColor Red; exit 1 }
    $arguments += @("--client-path", $ClientPath)
}

try { $Host.UI.RawUI.WindowTitle = "OpenVCO server 127.0.0.1:$ListPort" } catch { }
Write-Host "OpenVCO offline server: $exe" -ForegroundColor Cyan
Write-Host "  client install: $(if ($ClientPath) { $ClientPath } else { '(server config)' })"
Write-Host "  population $Population (full bots $FullBots); wait for 'Ready', then start OpenVCO2007.exe."
Write-Host "  Stop: Ctrl+C, type quit, close this window, or Stop-Server.cmd (saves first)." -ForegroundColor Cyan
Write-Host ""
Push-Location $root
try {
    & $exe @arguments
    $code = $LASTEXITCODE
} finally { Pop-Location }
Write-Host ""
Write-Host "Server stopped (exit $code)."
exit $code
