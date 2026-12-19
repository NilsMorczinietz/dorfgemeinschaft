@echo off
rem Installs Dorfgemeinschaft. Double-click this file after extracting the whole ZIP archive.
setlocal
set "SCRIPT=%~dp0installer\Dorfgemeinschaft.Installer.ps1"
if not exist "%SCRIPT%" (
  echo Bitte zuerst die ganze ZIP-Datei entpacken ^(Rechtsklick, "Alle extrahieren"^).
  echo Please extract the whole ZIP file first ^(right-click, "Extract All"^).
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "%SCRIPT%" -Gui %*
exit /b %errorlevel%
