<#
.SYNOPSIS
    Runs the demo data tool (DEMO-1): create, load, check or drop the KUmmandDemo database.

.DESCRIPTION
    Builds the tool into its own folder (%LOCALAPPDATA%\KUmmandDemo\tool), so a Visual Studio run of the
    normal API is not disturbed, then runs it with the command given. The tool refuses any database whose
    name does not start with KUmmandDemo, refuses ActionsCenter by name and never connects to it.

.EXAMPLE
    .\Invoke-DemoData.ps1 create
    .\Invoke-DemoData.ps1 load --replace
    .\Invoke-DemoData.ps1 check
    .\Invoke-DemoData.ps1 drop
#>
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('create', 'load', 'check', 'drop')]
    [string]$Command,

    [Parameter(ValueFromRemainingArguments)]
    [string[]]$Rest
)
$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot 'ActionTracker.Tools.DemoData.csproj'
$build   = Join-Path $env:LOCALAPPDATA 'KUmmandDemo\tool'

dotnet build $project --artifacts-path $build -v quiet -nologo
if ($LASTEXITCODE -ne 0) { throw 'The demo data tool did not build.' }

dotnet (Join-Path $build 'bin\ActionTracker.Tools.DemoData\debug\ActionTracker.Tools.DemoData.dll') $Command @Rest
exit $LASTEXITCODE
