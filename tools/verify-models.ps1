<#
.SYNOPSIS
    Verifies local models/*.onnx against models/manifest.json SHA-256 checksums.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$ModelsDir = Join-Path $RepoRoot "models"
$Manifest = Get-Content (Join-Path $ModelsDir "manifest.json") -Raw | ConvertFrom-Json

$allOk = $true
foreach ($m in $Manifest.models) {
    $path = Join-Path $ModelsDir $m.fileName
    if (-not (Test-Path $path)) {
        Write-Error "MISSING model: $path"
        $allOk = $false
        continue
    }
    $actual = (Get-FileHash $path -Algorithm SHA256).Hash
    if ($actual -ne $m.sha256) {
        Write-Error "CHECKSUM MISMATCH for $($m.fileName): expected $($m.sha256), actual $actual"
        $allOk = $false
    } else {
        Write-Host "VERIFIED: $($m.fileName) ($actual)"
    }
}
if (-not $allOk) { exit 1 }
exit 0
