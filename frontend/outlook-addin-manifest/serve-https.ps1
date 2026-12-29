<#
  KUmmand Center — serve the web app over HTTPS on https://localhost:4200 (WO-2026-13 O-3).

  Since 2026-12-28 the development server always serves HTTPS: `npm start` (and `ng serve`) in action-tracker-ui
  use the ASP.NET Core development certificate this machine already trusts (the API on https://localhost:7135 uses
  it), exported by action-tracker-ui/scripts/dev-cert.mjs to the git-ignored action-tracker-ui/.ssl folder. This
  script is kept for the existing instructions and simply runs `npm start`. The folder the earlier version used,
  %LOCALAPPDATA%\KUmmandCenter\addin-dev-cert, is no longer read.

  Stop any other `ng serve` on port 4200 first (only one can listen there). The pane then calls the API at
  https://localhost:7135, which must list https://localhost:4200 in AllowedOrigins (local appsettings.json).

  Usage (from anywhere):  powershell -File frontend\outlook-addin-manifest\serve-https.ps1
  Then sideload frontend\outlook-addin-manifest\manifest.localhost.xml (see Docs\Outlook-Addin-Deployment.md).
#>
$ErrorActionPreference = 'Stop'

$ui = Join-Path $PSScriptRoot '..\action-tracker-ui'
Push-Location $ui
try {
  & npm start
} finally {
  Pop-Location
}
