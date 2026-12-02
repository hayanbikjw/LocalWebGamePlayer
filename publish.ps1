# Publishes a single executable that runs without .NET or Windows App Runtime installed.
# Usage: .\publish.ps1            (x64)
#        .\publish.ps1 win-arm64
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src\LocalWebGamePlayer'
$output = Join-Path $PSScriptRoot "publish\$Runtime"
$platform = if ($Runtime -eq 'win-arm64') { 'ARM64' } else { 'x64' }

dotnet publish $project -c Release -r $Runtime -o $output `
    -p:Platform=$platform `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:PublishReadyToRun=false `
    -p:DebugType=none `
    -p:DebugSymbols=false

if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
Write-Host "Done: $output\LocalWebGamePlayer.exe"
