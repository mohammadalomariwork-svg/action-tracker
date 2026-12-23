<#
.SYNOPSIS
    Starts the KUmmand Center API against the demo database (DEMO-1): environment Demo, http://localhost:5390.

.DESCRIPTION
    The API reads only the demo settings file (KUMMAND_DEMO_SETTINGS) and refuses to start in the Demo
    environment unless it names a KUmmandDemo... database on an allowed server, configures no mail server,
    no Azure AD and no HR source. It builds into its own folder, so a Visual Studio run of the normal API
    is not disturbed. Stop it with Ctrl+C.

.PARAMETER Settings
    The demo settings file. Default: %USERPROFILE%\KUmmandDemo\appsettings.Demo.json
#>
param(
    [string]$Settings = (Join-Path $env:USERPROFILE 'KUmmandDemo\appsettings.Demo.json')
)
$ErrorActionPreference = 'Stop'

if (-not (Test-Path $Settings)) {
    throw "There is no demo settings file at $Settings. Run the demo data tool's 'create' command first (Docs/Demo-Database.md)."
}

$api   = (Resolve-Path (Join-Path $PSScriptRoot '..\ActionTracker.API')).Path
$build = Join-Path $env:LOCALAPPDATA 'KUmmandDemo\build'

Write-Host 'Building the API for the demo (own output folder)...'
dotnet build (Join-Path $api 'ActionTracker.API.csproj') --artifacts-path $build -v quiet -nologo
if ($LASTEXITCODE -ne 0) { throw 'The API did not build.' }

$env:ASPNETCORE_ENVIRONMENT = 'Demo'
$env:KUMMAND_DEMO_SETTINGS  = (Resolve-Path $Settings).Path
$env:ASPNETCORE_URLS        = 'http://localhost:5390'
try { $host.UI.RawUI.WindowTitle = 'DEMO - KUmmand Center API (http://localhost:5390)' } catch { }

Write-Host 'DEMO API on http://localhost:5390 - database from' $env:KUMMAND_DEMO_SETTINGS
Push-Location $api
try {
    dotnet (Join-Path $build 'bin\ActionTracker.API\debug\ActionTracker.API.dll')
}
finally {
    Pop-Location
}
