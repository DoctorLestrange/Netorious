@echo off
rem Build Netorious.exe from Netorious.cs (no admin rights or downloads required).
where powershell.exe >nul 2>&1 && (set "PS=powershell.exe") || (set "PS=pwsh.exe")
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build.ps1"
echo.
pause
