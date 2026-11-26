<#
.SYNOPSIS
    Downloads and verifies GAZE ONNX models into ./models/ per models/manifest.json.
    Never called at runtime by the shipped product (§4.2).
#>
[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
$ModelsDir = Join-Path $RepoRoot "models"
$ManifestPath = Join-Path $ModelsDir "manifest.json"
$Manifest = Get-Content $ManifestPath -Raw | ConvertFrom-Json

# 1. YuNet ONNX
$yunet = $Manifest.models | Where-Object { $_.id -eq "yunet-2026may" }
$yunetDest = Join-Path $ModelsDir $yunet.fileName
if (-not (Test-Path $yunetDest) -or ((Get-FileHash $yunetDest -Algorithm SHA256).Hash -ne $yunet.sha256)) {
    Write-Host "Downloading $($yunet.fileName)..."
    Invoke-WebRequest -Uri $yunet.sourceUrl -OutFile $yunetDest -UseBasicParsing
}
$yh = (Get-FileHash $yunetDest -Algorithm SHA256).Hash
if ($yh -ne $yunet.sha256) { throw "SHA-256 mismatch for $($yunet.fileName): expected $($yunet.sha256), got $yh" }
Write-Host "OK: $($yunet.fileName) ($yh)"

# 2. MediaPipe Face Landmarker (.task -> .tflite -> .onnx)
$lm = $Manifest.models | Where-Object { $_.id -eq "mediapipe-face-landmarker" }
$lmDest = Join-Path $ModelsDir $lm.fileName
$needsConvert = (-not (Test-Path $lmDest)) -or ((Get-FileHash $lmDest -Algorithm SHA256).Hash -ne $lm.sha256)
if ($needsConvert) {
    $tmp = Join-Path $env:TEMP "gaze_model_fetch"
    New-Item -ItemType Directory -Force $tmp | Out-Null
    $taskFile = Join-Path $tmp "face_landmarker.task"
    if (-not (Test-Path $taskFile) -or ((Get-FileHash $taskFile -Algorithm SHA256).Hash -ne $lm.sourceTaskSha256)) {
        Write-Host "Downloading MediaPipe face_landmarker.task..."
        Invoke-WebRequest -Uri $lm.sourceTaskUrl -OutFile $taskFile -UseBasicParsing
    }
    $th = (Get-FileHash $taskFile -Algorithm SHA256).Hash
    if ($th -ne $lm.sourceTaskSha256) { throw "SHA-256 mismatch for face_landmarker.task: expected $($lm.sourceTaskSha256), got $th" }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($taskFile)
    try {
        $entry = $zip.GetEntry("face_landmarks_detector.tflite")
        $tfliteOut = Join-Path $tmp "face_landmarks_detector.tflite"
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $tfliteOut, $true)
    } finally { $zip.Dispose() }

    $sysPy = Get-Command "python" -ErrorAction SilentlyContinue
    $usedSysPy = $false
    if ($sysPy) {
        & $sysPy.Source -c "import tf2onnx" 2>$null
        if ($LASTEXITCODE -eq 0) {
            Write-Host "Converting face_landmarks_detector.tflite -> $($lm.fileName)..."
            & $sysPy.Source -m tf2onnx.convert --tflite $tfliteOut --output $lmDest --opset 15
            $usedSysPy = $true
        }
    }

    if (-not $usedSysPy) {
        $venvPy = Join-Path $tmp ".venv\Scripts\python.exe"
        if (-not (Test-Path $venvPy)) {
            if (-not (Get-Command uv -ErrorAction SilentlyContinue)) {
                throw "Python with tf2onnx or uv is required to convert face_landmarks_detector.tflite to ONNX."
            }
            uv venv --python 3.12 (Join-Path $tmp ".venv")
            uv pip install --python $venvPy onnx tf2onnx tensorflow
        }
        Write-Host "Converting face_landmarks_detector.tflite -> $($lm.fileName)..."
        & $venvPy -m tf2onnx.convert --tflite $tfliteOut --output $lmDest --opset 15
    }
}
$lh = (Get-FileHash $lmDest -Algorithm SHA256).Hash
Write-Host "OK: $($lm.fileName) ($lh)"
if ($lh -ne $lm.sha256) {
    Write-Warning "Note: converted ONNX hash ($lh) differs from manifest ($($lm.sha256)); source .task verified ($($lm.sourceTaskSha256))."
}
