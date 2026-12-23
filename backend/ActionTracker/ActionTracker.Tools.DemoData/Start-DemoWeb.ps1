<#
.SYNOPSIS
    Starts the web app for the demo (DEMO-1): http://localhost:4390, talking to the demo API on port 5390.

.DESCRIPTION
    The demo build shows a DEMO banner and "DEMO" in the browser tab, and offers local sign-in only.
    Start the API first (Start-DemoApi.ps1). Stop it with Ctrl+C.
#>
$ErrorActionPreference = 'Stop'
$web = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\frontend\action-tracker-ui')).Path
try { $host.UI.RawUI.WindowTitle = 'DEMO - KUmmand Center web app (http://localhost:4390)' } catch { }
Push-Location $web
try {
    npm run start:demo
}
finally {
    Pop-Location
}
