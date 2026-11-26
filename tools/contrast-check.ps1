<#
.SYNOPSIS
    Audits WCAG 2.1 contrast ratios across all foreground/background token pairs
    defined in ThemeTokens.Dark.xaml and ThemeTokens.Light.xaml (§5.2, §5.8, §15 M2).
#>
$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot

function Get-ThemeColors([string]$xamlPath) {
    [xml]$doc = Get-Content -Path $xamlPath -Raw
    $map = @{}
    foreach ($node in $doc.ResourceDictionary.Color) {
        $key = $node.GetAttribute("Key", "http://schemas.microsoft.com/winfx/2006/xaml")
        if (-not [string]::IsNullOrEmpty($key)) {
            $map[$key] = $node.InnerText.Trim()
        }
    }
    return $map
}

function ConvertFrom-Hex([string]$hex) {
    $h = $hex.TrimStart('#')
    if ($h.Length -eq 8) { $h = $h.Substring(2) }
    $r = [Convert]::ToInt32($h.Substring(0, 2), 16) / 255.0
    $g = [Convert]::ToInt32($h.Substring(2, 2), 16) / 255.0
    $b = [Convert]::ToInt32($h.Substring(4, 2), 16) / 255.0
    return @($r, $g, $b)
}

function Get-Luminance([string]$hex) {
    $rgb = ConvertFrom-Hex $hex
    $lin = foreach ($c in $rgb) {
        if ($c -le 0.03928) { $c / 12.92 } else { [Math]::Pow(($c + 0.055) / 1.055, 2.4) }
    }
    return 0.2126 * $lin[0] + 0.7152 * $lin[1] + 0.0722 * $lin[2]
}

function Get-Contrast([string]$fgHex, [string]$bgHex) {
    $l1 = Get-Luminance $fgHex
    $l2 = Get-Luminance $bgHex
    $hi = [Math]::Max($l1, $l2)
    $lo = [Math]::Min($l1, $l2)
    return ($hi + 0.05) / ($lo + 0.05)
}

$pairsText = @(
    @("TextPrimaryColor", "SurfaceBgColor"),
    @("TextPrimaryColor", "SurfaceCardColor"),
    @("TextPrimaryColor", "SurfaceElevatedColor"),
    @("TextPrimaryColor", "SurfaceSubtleColor"),
    @("TextSecondaryColor", "SurfaceBgColor"),
    @("TextSecondaryColor", "SurfaceCardColor"),
    @("TextSecondaryColor", "SurfaceSubtleColor"),
    @("TextTertiaryColor", "SurfaceBgColor"),
    @("TextTertiaryColor", "SurfaceCardColor"),
    @("TextOnAccentColor", "AccentFillColor"),
    @("AccentTextColor", "SurfaceCardColor"),
    @("StateOkColor", "SurfaceCardColor"),
    @("StateOkColor", "StateOkBgColor"),
    @("StateAttentionColor", "SurfaceCardColor"),
    @("StateAttentionColor", "StateAttentionBgColor"),
    @("StatePrivacyColor", "SurfaceCardColor"),
    @("StatePrivacyColor", "StatePrivacyBgColor"),
    @("StateErrorColor", "SurfaceCardColor"),
    @("StateErrorColor", "StateErrorBgColor"),
    @("StateNeutralColor", "StateNeutralBgColor")
)

$pairsUi = @(
    @("BorderDefaultColor", "SurfaceCardColor"),
    @("BorderStrongColor", "SurfaceCardColor"),
    @("FocusRingColor", "SurfaceCardColor"),
    @("FocusRingColor", "SurfaceBgColor")
)

$failures = 0
foreach ($theme in @("Dark", "Light")) {
    $path = Join-Path $RepoRoot "src\Gaze.App\DesignSystem\ThemeTokens.$theme.xaml"
    $colors = Get-ThemeColors $path
    Write-Host "=== WCAG 2.1 Audit: $theme ($path) ==="

    foreach ($p in $pairsText) {
        $ratio = Get-Contrast $colors[$p[0]] $colors[$p[1]]
        $ok = $ratio -ge 4.5
        if (-not $ok) { $failures++ }
        Write-Host ("  [Text >= 4.5] {0,-22} on {1,-22}: {2:F2}:1 {3}" -f $p[0], $p[1], $ratio, $(if ($ok) { "PASS" } else { "FAIL" }))
    }
    foreach ($p in $pairsUi) {
        $ratio = Get-Contrast $colors[$p[0]] $colors[$p[1]]
        $ok = $ratio -ge 3.0
        if (-not $ok) { $failures++ }
        Write-Host ("  [UI   >= 3.0] {0,-22} on {1,-22}: {2:F2}:1 {3}" -f $p[0], $p[1], $ratio, $(if ($ok) { "PASS" } else { "FAIL" }))
    }
}

if ($failures -gt 0) {
    Write-Error "WCAG contrast check failed with $failures violation(s)."
    exit 1
}
Write-Host "contrast-check: PASS (all text pairs >= 4.5:1, all UI/border/focus pairs >= 3.0:1)"
