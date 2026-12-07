# Compila LED Studio Lite, lo pubblica (self-contained, non serve installare .NET) e crea l'installer in dist\.
param(
    [string]$Version = "1.0.0",
    [switch]$SkipInstaller
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "C:\Program Files\dotnet\dotnet.exe" }

Get-Process LedStudio -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item -Recurse -Force "$root\publish" -ErrorAction SilentlyContinue

& $dotnet publish "$root\src\LedStudio\LedStudio.csproj" -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:DebugType=None -o "$root\publish" -nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish non riuscito" }

if ($SkipInstaller) { return }

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 non trovato (winget install JRSoftware.InnoSetup)" }

& $iscc "/DAppVersion=$Version" "$root\installer\LedStudio.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC non riuscito" }
Write-Host "Installer: $root\dist\LedStudio-Setup-$Version.exe"
