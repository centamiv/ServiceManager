# Local build of the installer (same steps as the GitHub release workflow).
# Usage: .\build.ps1 -Version 1.2.3
param([string]$Version = "0.0.0-local")

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if ($Version -notmatch '^(\d+)\.(\d+)\.(\d+)') { throw "Version must look like 1.2.3" }
$fileVersion = "$($Matches[1]).$($Matches[2]).$($Matches[3]).0"

Remove-Item publish, dist -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish src/ServiceManager/ServiceManager.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -p:Version=$Version -p:FileVersion=$fileVersion -o publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

$iscc = Get-ChildItem "${env:ProgramFiles(x86)}\Inno Setup*\ISCC.exe", "$env:ProgramFiles\Inno Setup*\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup*\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup not found. Install it with: winget install JRSoftware.InnoSetup" }

& $iscc.FullName "/DMyAppVersion=$Version" "/DMyFileVersion=$fileVersion" installer\ServiceManager.iss
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }
Get-ChildItem dist
