param(
  [string]$MakeNsis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\NoxHub.csproj'
if (!(Test-Path $MakeNsis)) { throw 'Installez NSIS 3, puis précisez -MakeNsis si nécessaire.' }
[xml]$csproj = Get-Content -Raw $project
$version = [string]$csproj.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version projet invalide.' }
$stage = Join-Path ([System.IO.Path]::GetTempPath()) ('nox-hub-install-' + [guid]::NewGuid().ToString('N'))
$payload = Join-Path $stage 'payload'
$manifest = Join-Path $stage 'uninstall-files.nsh'
$output = Join-Path $root "NOX-Hub-Setup-$version-x64.exe"
try {
  New-Item -ItemType Directory -Path $payload | Out-Null
  & dotnet publish $project -c Release -r win-x64 --self-contained true -o $payload
  if ($LASTEXITCODE -ne 0) { throw 'Compilation .NET échouée.' }
  Get-ChildItem -LiteralPath $payload -Recurse -File -Filter '*.pdb' | Remove-Item -Force
  Copy-Item (Join-Path $root 'Licences') -Destination $payload -Recurse
  foreach ($doc in @('README.md','VERIFICATION.md')) { Copy-Item (Join-Path $root $doc) -Destination $payload }
  $files = @(Get-ChildItem -LiteralPath $payload -File -Recurse)
  $dirs = @(Get-ChildItem -LiteralPath $payload -Directory -Recurse | Sort-Object { $_.FullName.Length } -Descending)
  $lines = @($files | ForEach-Object { 'Delete "$INSTDIR\' + $_.FullName.Substring($payload.Length+1) + '"' })
  $lines += 'IfErrors un_failed'
  $lines += @($dirs | ForEach-Object { 'RMDir "$INSTDIR\' + $_.FullName.Substring($payload.Length+1) + '"' })
  $lines += 'ClearErrors'
  [IO.File]::WriteAllLines($manifest, [string[]]$lines, [Text.UTF8Encoding]::new($true))
  $size = [int][Math]::Ceiling(($files | Measure-Object -Property Length -Sum).Sum / 1KB)
  & $MakeNsis "/DPAYLOAD=$payload" "/DMANIFEST=$manifest" "/DOUTPUT=$output" "/DVERSION=$version" "/DICON_PATH=$(Join-Path $root 'src\nox.ico')" "/DESTIMATED_KB=$size" (Join-Path $PSScriptRoot 'NOX-Hub.nsi')
  if ($LASTEXITCODE -ne 0) { throw 'Compilation NSIS échouée.' }
  Write-Host "Installateur créé : $output"
} finally {
  Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}
