<#
.SYNOPSIS
  Stops the OpenVCO offline server cleanly (it saves accounts and the population first).
.DESCRIPTION
  Sets the server's named stop event OpenVCO.Server.Stop.<list port> and waits for it to exit.
#>
param([int]$ListPort = 3000, [int]$TimeoutSeconds = 30)
$name = "OpenVCO.Server.Stop.$ListPort"
$handle = $null
if (-not [System.Threading.EventWaitHandle]::TryOpenExisting($name, [ref]$handle)) {
    Write-Host "No OpenVCO server is running on list port $ListPort." -ForegroundColor Yellow
    exit 0
}
[void]$handle.Set()
$handle.Dispose()
Write-Host "Stop requested; waiting for the server to save and exit..."
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
while ((Get-Date) -lt $deadline) {
    $still = $null
    if (-not [System.Threading.EventWaitHandle]::TryOpenExisting($name, [ref]$still)) { Write-Host "Server stopped."; exit 0 }
    $still.Dispose()
    Start-Sleep -Milliseconds 300
}
Write-Host "The server did not exit within $TimeoutSeconds s." -ForegroundColor Red
exit 1
