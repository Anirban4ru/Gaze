<#
.SYNOPSIS
    Builds the GAZE solution cleanly using .NET 10 SDK.
#>
[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug"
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
& $DotnetExe build "GAZE.slnx" -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
