<#
  KUmmand Center — serve the web app over HTTPS on https://localhost:4200 for the Outlook add-in (WO-2026-13 O-3).

  Outlook loads a task pane over HTTPS only, also on localhost. This runs `ng serve --ssl` with the ASP.NET Core
  development certificate that this machine already trusts (the API on https://localhost:7135 uses it), exported to
  %LOCALAPPDATA%\KUmmandCenter\addin-dev-cert — never into the repository. No package, no change to angular.json.

  Stop any other `ng serve` on port 4200 first (only one can listen there). The pane then calls the API at
  https://localhost:7135, which must list https://localhost:4200 in AllowedOrigins (local appsettings.json).

  Usage (from anywhere):  powershell -File frontend\outlook-addin-manifest\serve-https.ps1
  Then sideload frontend\outlook-addin-manifest\manifest.localhost.xml (see Docs\Outlook-Addin-Deployment.md).
#>
$ErrorActionPreference = 'Stop'

$certDir = Join-Path $env:LOCALAPPDATA 'KUmmandCenter\addin-dev-cert'
$pem = Join-Path $certDir 'localhost.pem'
$key = Join-Path $certDir 'localhost.key'
New-Item -ItemType Directory -Force $certDir | Out-Null

$check = (& dotnet dev-certs https --check --trust 2>&1) -join "`n"
if ($check -notmatch 'A trusted certificate was found') {
  Write-Error "No trusted ASP.NET Core development certificate. Run: dotnet dev-certs https --trust"
}

if (-not (Test-Path $pem) -or -not (Test-Path $key) -or ((Get-Item $pem).LastWriteTime -lt (Get-Date).AddDays(-30))) {
  & dotnet dev-certs https --export-path $pem --format Pem --no-password | Out-Null
  if (-not (Test-Path $pem) -or -not (Test-Path $key)) { Write-Error "Exporting the development certificate failed." }
}

$ui = Join-Path $PSScriptRoot '..\action-tracker-ui'
Push-Location $ui
try {
  & npx ng serve --ssl --ssl-cert $pem --ssl-key $key --host localhost --port 4200
} finally {
  Pop-Location
}
