<#
.SYNOPSIS
    Static gate (§16.8): fails on TODO/FIXME/NotImplementedException or test-double leakage into src/.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$SrcDir = Join-Path $RepoRoot "src"

$patterns = @(
    "NotImplementedException",
    "throw new NotImplemented",
    "\bTODO\b",
    "\bFIXME\b",
    "\bHACK\b",
    "Gaze\.Testing"
)

$failures = @()
Get-ChildItem $SrcDir -Recurse -Include *.cs,*.xaml,*.csproj | Where-Object {
    $_.FullName -notmatch '\\(obj|bin)\\'
} | ForEach-Object {
    $file = $_
    $lines = Get-Content $file.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        foreach ($pat in $patterns) {
            if ($lines[$i] -match $pat) {
                $failures += "$($file.FullName):$($i + 1) matched [$pat]: $($lines[$i].Trim())"
            }
        }
    }
}

if ($failures.Count -gt 0) {
    $failures | ForEach-Object { Write-Error $_ }
    exit 1
}
Write-Host "check-no-placeholders: PASS (0 violations in src/)"
