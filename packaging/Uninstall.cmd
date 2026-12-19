@echo off
rem Removes Dorfgemeinschaft (and BepInEx, if the installer added it and no other mod uses it).
setlocal
set "SCRIPT=%~dp0installer\Dorfgemeinschaft.Installer.ps1"
if not exist "%SCRIPT%" (
  echo Bitte zuerst die ganze ZIP-Datei entpacken ^(Rechtsklick, "Alle extrahieren"^).
  echo Please extract the whole ZIP file first ^(right-click, "Extract All"^).
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%SCRIPT%" -Uninstall -Gui %*
exit /b %errorlevel%
