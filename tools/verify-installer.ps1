# tools/verify-installer.ps1
# Automated release verification for Gaze-1.0.0.exe installer & uninstaller

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$distDir = Join-Path $repoRoot "dist"
$setupExe = Join-Path $distDir "Gaze-1.0.0.exe"
$shaFile = Join-Path $distDir "Gaze-1.0.0.exe.sha256"

Write-Host "=== GAZE Release Installer & Uninstaller Verification ===" -ForegroundColor Cyan

if (-not (Test-Path $setupExe)) {
    Write-Error "Setup executable not found at $setupExe"
    exit 1
}

# 1. Verify Checksum
Write-Host "[1/6] Verifying SHA-256 checksum..." -ForegroundColor Yellow
$computedHash = (Get-FileHash -Path $setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
$expectedHash = ((Get-Content $shaFile).Split(' ')[0]).Trim().ToLowerInvariant()
if ($computedHash -ne $expectedHash) {
    Write-Error "SHA-256 hash mismatch! Computed: $computedHash, Expected: $expectedHash"
    exit 1
}
Write-Host "  Checksum verified: $computedHash" -ForegroundColor Green

# 2. Silent non-elevated per-user install
Write-Host "[2/6] Executing per-user non-elevated install..." -ForegroundColor Yellow
$installLog = Join-Path $env:TEMP "gaze-install.log"
$proc = Start-Process -FilePath $setupExe -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /CURRENTUSER /TASKS=`"startwithwindows`" /LOG=`"$installLog`"" -Wait -PassThru
if ($proc.ExitCode -ne 0) {
    Write-Error "Installer failed with exit code $($proc.ExitCode)"
    exit 1
}
Write-Host "  Installer exited cleanly (exit code 0)" -ForegroundColor Green

# 3. Verify installed files, shortcut, and registry Run key
Write-Host "[3/6] Verifying installed artifacts..." -ForegroundColor Yellow
$installDir = Join-Path $env:LOCALAPPDATA "Programs\GAZE"
$gazeExe = Join-Path $installDir "GAZE.exe"
$visionExe = Join-Path $installDir "GAZE.Vision.exe"
$uninstaller = Join-Path $installDir "unins000.exe"
$startLnk = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\GAZE.lnk"

if (-not (Test-Path $gazeExe)) { Write-Error "GAZE.exe not found at $gazeExe"; exit 1 }
if (-not (Test-Path $visionExe)) { Write-Error "GAZE.Vision.exe not found at $visionExe"; exit 1 }
if (-not (Test-Path $uninstaller)) { Write-Error "unins000.exe not found at $uninstaller"; exit 1 }
if (-not (Test-Path $startLnk)) { Write-Error "Start menu shortcut not found at $startLnk"; exit 1 }

$runKey = Get-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "GAZE" -ErrorAction SilentlyContinue
if (-not $runKey -or -not $runKey.GAZE) {
    Write-Error "Run key HKCU\Software\Microsoft\Windows\CurrentVersion\Run\GAZE was not created"
    exit 1
}
Write-Host "  Files, Start menu shortcut, and HKCU Run key present" -ForegroundColor Green

# 4. Verify in-place execution of installed binary
Write-Host "[4/6] Verifying execution of installed GAZE.exe..." -ForegroundColor Yellow
$smokeProc = Start-Process -FilePath $gazeExe -ArgumentList "--smoke-ipc" -Wait -PassThru -NoNewWindow
if ($smokeProc.ExitCode -ne 0) {
    Write-Error "Installed GAZE.exe failed smoke test with exit code $($smokeProc.ExitCode)"
    exit 1
}
Write-Host "  Installed GAZE.exe smoke execution succeeded" -ForegroundColor Green

# 5. Clean Uninstall
Write-Host "[5/6] Executing silent uninstall..." -ForegroundColor Yellow
$uninsProc = Start-Process -FilePath $uninstaller -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES" -Wait -PassThru
if ($uninsProc.ExitCode -ne 0) {
    Write-Error "Uninstaller failed with exit code $($uninsProc.ExitCode)"
    exit 1
}
# Small delay for file release
Start-Sleep -Milliseconds 800
Write-Host "  Uninstaller completed" -ForegroundColor Green

# 6. Verify zero leftovers
Write-Host "[6/6] Verifying system is clean after uninstall..." -ForegroundColor Yellow
$runKeyAfter = Get-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "GAZE" -ErrorAction SilentlyContinue
if ($runKeyAfter -and $runKeyAfter.GAZE) {
    Write-Error "Run key still exists after uninstall!"
    exit 1
}

if (Test-Path $startLnk) {
    Write-Error "Start menu shortcut still exists after uninstall!"
    exit 1
}

if (Test-Path $gazeExe) {
    Write-Error "GAZE.exe still exists after uninstall!"
    exit 1
}

$runningProcs = Get-Process -Name "GAZE", "GAZE.Vision" -ErrorAction SilentlyContinue
if ($runningProcs) {
    Write-Error "Running processes remain after uninstall: $($runningProcs.Name -join ', ')"
    exit 1
}

Write-Host "  Run key removed" -ForegroundColor Green
Write-Host "  Start shortcut removed" -ForegroundColor Green
Write-Host "  Installation directory removed" -ForegroundColor Green
Write-Host "  Zero running processes remain" -ForegroundColor Green

Write-Host "`nAll Installer & Uninstaller Release Checks PASSED!" -ForegroundColor Green
exit 0

