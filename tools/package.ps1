<#
.SYNOPSIS
    Builds the self-contained Release binaries, packages the Inno Setup installer,
    and generates the SHA-256 release checksum.
#>
[CmdletBinding()]
param(
    [string]$Version = "1.0.0",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot

$DotnetExe = if (Test-Path "$env:LOCALAPPDATA\dotnet10\dotnet.exe") {
    "$env:LOCALAPPDATA\dotnet10\dotnet.exe"
} else {
    "dotnet"
}
$env:DOTNET_ROOT = Split-Path -Parent $DotnetExe

Write-Host "=== 1. Verifying ONNX Models ===" -ForegroundColor Cyan
& "$PSScriptRoot\verify-models.ps1"
if (-not $? -or $LASTEXITCODE -ne 0) { throw "Model verification failed." }

$PublishDir = Join-Path $RepoRoot "artifacts\publish"
$DistDir = Join-Path $RepoRoot "dist"

Write-Host "=== 2. Cleaning output directories ===" -ForegroundColor Cyan
if (Test-Path $PublishDir) { Remove-Item -Recurse -Force $PublishDir }
if (Test-Path $DistDir) { Remove-Item -Recurse -Force $DistDir }
New-Item -ItemType Directory -Force -Path $PublishDir | Out-Null
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

Write-Host "=== 3. Publishing GAZE.exe (self-contained win-x64) ===" -ForegroundColor Cyan
& $DotnetExe publish (Join-Path $RepoRoot "src\Gaze.App\Gaze.App.csproj") `
    -c $Configuration `
    -r win-x64 `
    --self-contained `
    -o $PublishDir `
    --nologo
if ($LASTEXITCODE -ne 0) { throw "Failed to publish Gaze.App" }

Write-Host "=== 4. Publishing GAZE.Vision.exe (self-contained win-x64) ===" -ForegroundColor Cyan
& $DotnetExe publish (Join-Path $RepoRoot "src\Gaze.VisionHost\Gaze.VisionHost.csproj") `
    -c $Configuration `
    -r win-x64 `
    --self-contained `
    -o $PublishDir `
    --nologo
if ($LASTEXITCODE -ne 0) { throw "Failed to publish Gaze.VisionHost" }

Write-Host "=== 5. Copying bundled models ===" -ForegroundColor Cyan
$DestModels = Join-Path $PublishDir "models"
New-Item -ItemType Directory -Force -Path $DestModels | Out-Null
Copy-Item (Join-Path $RepoRoot "models\*") -Destination $DestModels -Recurse -Force

# Verify critical binaries exist in publish dir
$GazeExe = Join-Path $PublishDir "GAZE.exe"
$VisionExe = Join-Path $PublishDir "GAZE.Vision.exe"
$YunetModel = Join-Path $DestModels "face_detection_yunet_2026may.onnx"
$MpModel = Join-Path $DestModels "face_landmarks_detector.onnx"

if (-not (Test-Path $GazeExe)) { throw "Missing expected binary: $GazeExe" }
if (-not (Test-Path $VisionExe)) { throw "Missing expected binary: $VisionExe" }
if (-not (Test-Path $YunetModel)) { throw "Missing expected model: $YunetModel" }
if (-not (Test-Path $MpModel)) { throw "Missing expected model: $MpModel" }

Write-Host "Publish bundle verified:" -ForegroundColor Green
Write-Host "  $GazeExe ($((Get-Item $GazeExe).Length / 1MB | ForEach-Object { '{0:N2} MB' -f $_ }))"
Write-Host "  $VisionExe ($((Get-Item $VisionExe).Length / 1MB | ForEach-Object { '{0:N2} MB' -f $_ }))"

Write-Host "=== 6. Locating Inno Setup 6 Compiler ===" -ForegroundColor Cyan
$IsccCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$Iscc = $IsccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $Iscc) {
    $cmd = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    if ($cmd) { $Iscc = $cmd.Source }
}
if (-not $Iscc) {
    throw "Inno Setup 6 compiler (ISCC.exe) not found."
}
Write-Host "Using ISCC: $Iscc" -ForegroundColor Gray

Write-Host "=== 7. Compiling Installer ===" -ForegroundColor Cyan
$IssScript = Join-Path $RepoRoot "tools\installer\gaze-setup.iss"
& $Iscc "/DAppVersion=$Version" "/Q" $IssScript
if ($LASTEXITCODE -ne 0) { throw "ISCC compilation failed." }

$SetupExe = Join-Path $DistDir "Gaze-$Version.exe"
if (-not (Test-Path $SetupExe)) { throw "Installer output not found: $SetupExe" }

Write-Host "=== 8. Generating SHA-256 Checksum ===" -ForegroundColor Cyan
$Hash = (Get-FileHash -Path $SetupExe -Algorithm SHA256).Hash.ToLowerInvariant()
$ChecksumFile = "$SetupExe.sha256"
"$Hash *Gaze-$Version.exe" | Set-Content -Path $ChecksumFile -Encoding UTF8 -NoNewline

Write-Host "`nRelease Artifacts Successfully Built:" -ForegroundColor Green
Write-Host "  Installer: $SetupExe ($((Get-Item $SetupExe).Length / 1MB | ForEach-Object { '{0:N2} MB' -f $_ }))"
Write-Host "  SHA-256:   $Hash"
Write-Host "  Checksum:  $ChecksumFile"

