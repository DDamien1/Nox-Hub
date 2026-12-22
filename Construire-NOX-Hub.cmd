@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo Le SDK .NET 8 ou plus recent est necessaire pour compiler.
  echo https://dotnet.microsoft.com/download/dotnet/8.0
  pause
  exit /b 1
)
echo Compilation de NOX Hub pour Windows 64 bits...
dotnet publish "src\NoxHub.csproj" -c Release -r win-x64 --self-contained true -o "%~dp0Application"
if errorlevel 1 (
  echo Echec de la compilation. Conserve les messages pour le diagnostic.
  pause
  exit /b 1
)
echo Compilation terminee. Ouvre Application\NOX Hub.exe.
pause
