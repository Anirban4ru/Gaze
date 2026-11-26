namespace Gaze.Core.Config;

/// <summary>
/// Presets and calibration helpers aligned with §9.7 and Appendix A.
/// </summary>
public static class SensitivityPresets
{
    public static void ApplyPreset(SensitivitySettings s, SensitivityPreset preset)
    {
        s.Preset = preset;
        switch (preset)
        {
            case SensitivityPreset.Relaxed:
                s.LookAwayDelayMs = 2500;
                s.AbsentDelayMs = 4000;
                s.HeadTurnEnterMarginDeg = 15f;
                s.HeadTurnExitMarginDeg = 8f;
                s.Secondary.ConfirmK = 3;
                s.Secondary.ConfirmN = 5;
                s.Secondary.ClearMs = 2000;
                s.Secondary.DetectionRange = DetectionRange.Near;
                s.ReturnConfirmMs = 700;
                s.UnreliableGraceMs = 2500;
                s.CameraUnavailableGraceMs = 2000;
                break;

            case SensitivityPreset.Balanced:
                s.LookAwayDelayMs = 1500;
                s.AbsentDelayMs = 2500;
                s.HeadTurnEnterMarginDeg = 10f;
                s.HeadTurnExitMarginDeg = 5f;
                s.Secondary.ConfirmK = 3;
                s.Secondary.ConfirmN = 5;
                s.Secondary.ClearMs = 3000;
                s.Secondary.DetectionRange = DetectionRange.Medium;
                s.ReturnConfirmMs = 1000;
                s.UnreliableGraceMs = 1500;
                s.CameraUnavailableGraceMs = 1000;
                break;

            case SensitivityPreset.Strict:
                s.LookAwayDelayMs = 800;
                s.AbsentDelayMs = 1500;
                s.HeadTurnEnterMarginDeg = 5f;
                s.HeadTurnExitMarginDeg = 2f;
                s.Secondary.ConfirmK = 2;
                s.Secondary.ConfirmN = 4;
                s.Secondary.ClearMs = 4000;
                s.Secondary.DetectionRange = DetectionRange.Far;
                s.ReturnConfirmMs = 1500;
                s.UnreliableGraceMs = 800;
                s.CameraUnavailableGraceMs = 500;
                break;

            case SensitivityPreset.Custom:
                break;
        }
    }
}
