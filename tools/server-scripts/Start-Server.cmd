@echo off
rem OpenVCO offline server: Ready in seconds, the bot population loads behind it. Then start OpenVCO2007.exe.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-Server.ps1" %*
if errorlevel 1 pause
