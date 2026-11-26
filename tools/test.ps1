<#
.SYNOPSIS
    Runs all GAZE automated test suites.
#>
[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [string]$Filter = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$DotnetExe = if (Test-Path "$env:LOCALAPPDATA\dotnet10\dotnet.exe") {
    "$env:LOCALAPPDATA\dotnet10\dotnet.exe"
} else {
    "dotnet"
}
$env:DOTNET_ROOT = Split-Path -Parent $DotnetExe

Set-Location $RepoRoot
$argsList = @("test", "GAZE.slnx", "-c", $Configuration, "--nologo", "--verbosity", "normal")
if (-not [string]::IsNullOrWhiteSpace($Filter)) {
    $argsList += @("--filter", $Filter)
}
& $DotnetExe @argsList
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
