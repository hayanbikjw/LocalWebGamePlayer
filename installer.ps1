# Publishes the app and packs it into a Setup executable with Inno Setup 6.
# Usage: .\installer.ps1
$ErrorActionPreference = 'Stop'

$compiler = @(
    (Get-Command iscc -ErrorAction SilentlyContinue).Source
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if (-not $compiler) {
    throw 'Inno Setup 6 was not found. Install it with: winget install --id JRSoftware.InnoSetup --exact'
}

& (Join-Path $PSScriptRoot 'publish.ps1') win-x64

# The version is defined once, in the app project.
$project = Join-Path $PSScriptRoot 'src\LocalWebGamePlayer\LocalWebGamePlayer.csproj'
$version = (dotnet msbuild $project -getProperty:Version).Trim()

& $compiler /Qp "/DAppVersion=$version" (Join-Path $PSScriptRoot 'installer\LocalWebGamePlayer.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)" }
Write-Host "Done: $PSScriptRoot\publish\installer\LocalWebGamePlayer-Setup-$version.exe"
