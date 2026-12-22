@echo off
setlocal
cd /d "%~dp0"
if not exist "Application\NOX Hub.exe" (
  echo Application non compilee. Lance d'abord Construire-NOX-Hub.cmd.
  pause
  exit /b 1
)
start "" "%~dp0Application\NOX Hub.exe"
