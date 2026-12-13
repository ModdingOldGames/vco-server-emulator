<#
.SYNOPSIS
  Rebuilds data/game/generated (or generated-121) from your own Voyage Century Online client install.

.DESCRIPTION
  The generated content (scenes, NPCs, monsters, items, quests, strings, ...) is extracted from the original client's
  data files, so it is not part of this repository. Run this once after cloning, and again after pulling changes to
  tools/OpenVCO.ContentGen or data/game. Requires the .NET 9 SDK.

.PARAMETER ClientPath
  The client's "voyage" folder (the one holding resource/), e.g. "D:\Games\Voyage Century Online 0.70\voyage".
  Defaults to $env:VCO_CLIENT_PATH.

.PARAMETER Version
  0.70 (default, detected from the install) or 1.21 (2007 beta; writes data/game/generated-121).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\build-content.ps1 -ClientPath "D:\Games\Voyage Century Online 0.70\voyage"
#>
param(
    [string]$ClientPath = $env:VCO_CLIENT_PATH,
    [string]$Version = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($ClientPath)) {
    Write-Error "Pass -ClientPath <your Voyage Century Online 0.70 'voyage' folder> (or set VCO_CLIENT_PATH)."
}
if (-not (Test-Path (Join-Path $ClientPath "resource"))) {
    Write-Error "'$ClientPath' does not look like a client install: no 'resource' folder inside. Point -ClientPath at the 'voyage' folder."
}
$cliArgs = @("run", "--project", (Join-Path $root "tools/OpenVCO.ContentGen"), "-c", "Release", "--",
             "generate", "--client", $ClientPath, "--repo", $root)
if ($Version) { $cliArgs += @("--version", $Version) }
& dotnet @cliArgs
if ($LASTEXITCODE -ne 0) { Write-Error "ContentGen failed (exit $LASTEXITCODE)." }
Write-Host "Done. Generated content is in data/game/generated (never commit it; it is git-ignored)."
