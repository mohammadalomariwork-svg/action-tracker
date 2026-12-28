<#
  Invoke-Reset1.ps1  (RESET-1, 2026-12-23) — runs one RESET-1 step and keeps its output under
  Docs/RESET-1/results. A one-off: not part of any build or deployment.

  The connection comes from the API's git-ignored settings file as it is (ConnectionStrings:
  DefaultConnection) and reaches sqlcmd only through environment variables of this process
  (SQLCMDSERVER / SQLCMDUSER / SQLCMDPASSWORD / SQLCMDDBNAME) — never on a command line, never
  printed, never written to a file. The server's and login's names are blanked out of the kept
  output. Every step connects with ActionsCenter as its initial catalogue; no script uses USE.

  Steps:
    check    read-only: is an API of ours running? (Hangfire heartbeats, latest tokens, runs)
    proof    read-only evidence: the recount before, the result after       (-Mode PRODUCTION -Phase)
    counts   no database: writes RESET-1-counts.sql from a proof's "P3 counts" line (-FromResult)
    delete   the clean-up in one transaction                               (-Mode PRODUCTION -Finish -Confirm)
               -Finish ROLLBACK -Confirm 'DRY RUN RESET-1 IN ActionsCenter'   the dry run
               -Finish COMMIT   -Confirm 'DELETE FOR GOOD IN ActionsCenter'   the real run
  -LocalDb   against (localdb)\MSSQLLocalDB with Windows sign-in (tests of the scripts only);
             only then (or for counts, which touches no database) may -ScriptDir name another
             folder of scripts.
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)][ValidateSet('check', 'proof', 'counts', 'delete')][string]$Step,
  [ValidateSet('PRODUCTION')][string]$Mode,
  [string]$Phase = '',
  [ValidateSet('ROLLBACK', 'COMMIT')][string]$Finish,
  [string]$Confirm = '',
  [string]$FromResult = '',
  [string]$ResultsDir = '',
  [string]$ScriptDir = '',
  [switch]$LocalDb
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if ($ScriptDir -and -not $LocalDb -and $Step -ne 'counts') { throw '-ScriptDir is for script tests on LocalDB only.' }
if (-not $ScriptDir) { $ScriptDir = $here }
if (-not $ResultsDir) { $ResultsDir = Join-Path $here 'results' }
New-Item -ItemType Directory -Force $ResultsDir | Out-Null

# ---- counts: RESET-1-counts.sql from a proof result (no database) -------------------------
if ($Step -eq 'counts') {
  if (-not $FromResult -or -not (Test-Path $FromResult)) { throw 'Step counts needs -FromResult <a proof result file>.' }
  $lines = Get-Content $FromResult -Encoding utf8
  $hit = @($lines | Where-Object { $_ -match '^P3 counts\|' })
  if ($hit.Count -ne 1) { throw "Expected one 'P3 counts' line in $FromResult; found $($hit.Count)." }
  $values = ($hit[0] -split '\|', 2)[1].Trim()
  $pairs = [regex]::Matches($values, '\((\d+), (\d+)\)')
  if ($pairs.Count -lt 1 -or ((($pairs | ForEach-Object { $_.Value }) -join ', ') -ne $values)) { throw 'The P3 counts line is not a list of (step, count).' }
  $exitLine = @($lines | Where-Object { $_ -match '^finished \(UTC\):.*sqlcmd exit code: 0$' })
  if ($exitLine.Count -ne 1) { throw 'That proof did not finish with exit code 0.' }
  $hash = (Get-FileHash $FromResult -Algorithm SHA256).Hash.ToLower()
  $name = Split-Path -Leaf $FromResult
  $text = @(
    '/* =====================================================================================',
    '   RESET-1-counts.sql  (RESET-1, 2026-12-23) — the accepted count of every step of the plan',
    '   (RESET-1-common.sql), included with :r by RESET-1-delete.sql and RESET-1-proof.sql.',
    "   Written by Invoke-Reset1.ps1 -Step counts from the recount: results\$name",
    "   (SHA-256 $hash). The dry run and the commit run both use this file.",
    '   ===================================================================================== */',
    'UPDATE p SET p.Expected = v.n',
    '  FROM #reset1_plan p',
    "  JOIN (VALUES $values) v(s, n) ON v.s = p.Step;",
    "IF (SELECT COUNT(*) FROM #reset1_plan WHERE Expected IS NOT NULL) <> $($pairs.Count) OR (SELECT COUNT(*) FROM #reset1_plan) <> $($pairs.Count)",
    "    THROW 51014, N'RESET-1: RESET-1-counts.sql does not cover exactly the steps of the plan.', 1;",
    'GO') -join "`r`n"
  Set-Content -Path (Join-Path $ScriptDir 'RESET-1-counts.sql') -Value $text -Encoding utf8
  Get-Content (Join-Path $ScriptDir 'RESET-1-counts.sql') -Encoding utf8
  exit 0
}

$script = @{ check = 'RESET-1-check.sql'; proof = 'RESET-1-proof.sql'; delete = 'RESET-1-delete.sql' }[$Step]
$database = 'ActionsCenter'
if ($Step -in 'proof', 'delete' -and $Mode -ne 'PRODUCTION') { throw "Step $Step needs -Mode PRODUCTION." }
if ($Step -eq 'delete' -and (-not $Finish -or -not $Confirm)) { throw 'Step delete needs -Finish ROLLBACK|COMMIT and -Confirm with its phrase.' }

# sqlcmd scripting variables, given as environment variables of this process only (no -v: the
# confirmation phrase stays off the command line)
$vars = [ordered]@{ Mode = $(if ($Mode) { $Mode } else { 'NONE' }); Phase = $(if ($Phase) { $Phase } else { 'none' }) }
if ($Step -eq 'delete') { $vars.Finish = $Finish; $vars.Confirm = $Confirm }

$redact = @()
$saved = @{}
$code = 1
$names = @('SQLCMDSERVER', 'SQLCMDUSER', 'SQLCMDPASSWORD', 'SQLCMDDBNAME', 'Mode', 'Phase', 'Finish', 'Confirm')
foreach ($k in $names) { $saved[$k] = [Environment]::GetEnvironmentVariable($k, 'Process') }
try {
  if ($LocalDb) {
    $env:SQLCMDSERVER = '(localdb)\MSSQLLocalDB'
    Remove-Item Env:SQLCMDUSER, Env:SQLCMDPASSWORD -ErrorAction SilentlyContinue
    $auth = @('-E')
  } else {
    $settings = Join-Path $here '..\..\backend\ActionTracker\ActionTracker.API\appsettings.json'
    $b = New-Object System.Data.Common.DbConnectionStringBuilder
    $b.set_ConnectionString((Get-Content $settings -Raw | ConvertFrom-Json).ConnectionStrings.DefaultConnection)
    $pick = { param([string[]]$keys) foreach ($n in $keys) { if ($b.ContainsKey($n)) { return [string]$b[$n] } }; '' }
    $server = & $pick 'server', 'data source', 'address', 'addr', 'network address'
    $user = & $pick 'user id', 'uid', 'user', 'username'
    $pw = & $pick 'password', 'pwd'
    $b = $null
    if (-not $server) { throw 'The settings file''s connection names no server; stopping.' }
    if ($server -match '(?i)localdb') { throw 'The settings file points at LocalDB; RESET-1 runs against the database server.' }
    $env:SQLCMDSERVER = $server
    if ($user) { $env:SQLCMDUSER = $user; $env:SQLCMDPASSWORD = $pw; $auth = @() } else { $auth = @('-E') }
    # what to blank out of the kept output: the password, the login, the server as written and its host / instance names
    $hostOnly = (($server -replace '^(?i)(tcp|np|lpc):', '') -split ',')[0]
    $redact = @($pw, $user, $server, $hostOnly, ($hostOnly -split '\\')[0]) | Where-Object { $_ -and $_.Length -ge 3 } |
              Sort-Object -Property Length -Descending -Unique
    $pw = $null; $user = $null
  }
  $env:SQLCMDDBNAME = $database
  foreach ($k in 'Mode', 'Phase', 'Finish', 'Confirm') { Remove-Item "Env:$k" -ErrorAction SilentlyContinue }
  foreach ($k in @($vars.Keys)) { Set-Item "Env:$k" $vars[$k] }

  $stamp = (Get-Date).ToUniversalTime().ToString('yyyyMMdd-HHmmss')
  $label = (@($Step, $Mode, $Phase, $(if ($Finish) { "finish-$Finish" })) | Where-Object { $_ }) -join '-'
  $out = Join-Path $ResultsDir ("$stamp-" + ($label -replace '[^A-Za-z0-9_-]', '_') + '.txt')
  $raw = Join-Path ([IO.Path]::GetTempPath()) "reset1-$PID-$stamp.raw"

  $files = @($script) + $(if ($Step -in 'proof', 'delete') { @('RESET-1-common.sql', 'RESET-1-counts.sql') } else { @() })
  $hashes = foreach ($f in $files) { '  {0}  {1}' -f (Get-FileHash (Join-Path $ScriptDir $f) -Algorithm SHA256).Hash.ToLower(), $f }
  $header = @(
    "RESET-1 step: $Step   mode: $(if ($Mode) { $Mode } else { '-' })   phase: $(if ($Phase) { $Phase } else { '-' })   finish: $(if ($Finish) { $Finish } else { '-' })",
    "started (UTC): $((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm:ss'))   initial catalogue: $database   target: $(if ($LocalDb) { 'LocalDB (script test)' } else { 'the database server' })",
    'script SHA-256:') + $hashes + @(('-' * 100))

  Push-Location $ScriptDir
  try {
    & sqlcmd @auth -C -I -b -f 65001 -W -s '|' -w 4000 -i $script -o $raw
    $code = $LASTEXITCODE
  } finally { Pop-Location }

  $text = if (Test-Path $raw) { Get-Content $raw -Raw -Encoding utf8 } else { '' }
  if (Test-Path $raw) { Remove-Item $raw -Force }
  foreach ($r in $redact) { $text = [regex]::Replace($text, [regex]::Escape($r), '[blanked]', 'IgnoreCase') }
  $footer = @(('-' * 100), "finished (UTC): $((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm:ss'))   sqlcmd exit code: $code")
  (@($header) + @($text) + @($footer)) -join "`r`n" | Set-Content -Path $out -Encoding utf8
  Get-Content $out -Encoding utf8
  "results: $out"
} finally {
  foreach ($k in @($saved.Keys)) {
    if ($null -eq $saved[$k]) { Remove-Item "Env:$k" -ErrorAction SilentlyContinue } else { Set-Item "Env:$k" $saved[$k] }
  }
  $redact = $null
}
exit $code
