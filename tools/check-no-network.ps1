<#
.SYNOPSIS
    Static privacy gate (§11 SEC-01, §16.8): fails if any shipped src/ file references networking APIs.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$SrcDir = Join-Path $RepoRoot "src"

$forbidden = @(
    "System\.Net\.Http",
    "System\.Net\.Sockets",
    "System\.Net\.WebSockets",
    "HttpClient",
    "WebClient",
    "WebRequest",
    "WinHttp",
    "WinINet",
    "InternetOpen",
    "TcpClient",
    "UdpClient",
    "Socket\("
)

$failures = @()
Get-ChildItem $SrcDir -Recurse -Include *.cs,*.csproj | Where-Object {
    $_.FullName -notmatch '\\(obj|bin)\\'
} | ForEach-Object {
    $file = $_
    $lines = Get-Content $file.FullName
    for ($i = 0; $i -lt $lines.Count; $i++) {
        foreach ($pat in $forbidden) {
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
Write-Host "check-no-network: PASS (0 networking references in src/)"
