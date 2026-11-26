using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Gaze.App.Controls;

public enum OrbVisualState { Ready, LookingAway, Protected, Paused, Disabled, Error }

public partial class ProtectionOrb : UserControl
{
    public static readonly DependencyProperty OrbStateProperty = DependencyProperty.Register(
        nameof(OrbState), typeof(OrbVisualState), typeof(ProtectionOrb),
        new PropertyMetadata(OrbVisualState.Disabled, OnChanged));

    public static readonly DependencyProperty ReducedMotionProperty = DependencyProperty.Register(
        nameof(ReducedMotion), typeof(bool), typeof(ProtectionOrb),
        new PropertyMetadata(false, OnChanged));

    private Storyboard? _pulse;

    public ProtectionOrb()
    {
        InitializeComponent();
        Loaded += (_, _) => Sync();
        Unloaded += (_, _) => StopPulse();
    }

    public OrbVisualState OrbState
    {
        get => (OrbVisualState)GetValue(OrbStateProperty);
        set => SetValue(OrbStateProperty, value);
    }

    public bool ReducedMotion
    {
        get => (bool)GetValue(ReducedMotionProperty);
        set => SetValue(ReducedMotionProperty, value);
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((ProtectionOrb)d).Sync();

    private void Sync()
    {
        StopPulse();

        (string fgKey, string bgKey, double haloOpacity, string desc) = OrbState switch
        {
            OrbVisualState.Ready => ("StateOkBrush", "StateOkBgBrush", 0.45, "Protection active"),
            OrbVisualState.LookingAway => ("StateAttentionBrush", "StateAttentionBgBrush", 0.65, "Looking away"),
            OrbVisualState.Protected => ("StatePrivacyBrush", "StatePrivacyBgBrush", 0.72, "Privacy overlay active"),
            OrbVisualState.Error => ("StateErrorBrush", "StateErrorBgBrush", 0.65, "Camera error"),
            OrbVisualState.Paused => ("StateNeutralBrush", "StateNeutralBgBrush", 0.25, "Monitoring paused"),
            _ => ("StateNeutralBrush", "StateNeutralBgBrush", 0.16, "Protection off"),
        };

        OuterHalo.Opacity = haloOpacity;
        OuterHalo.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, fgKey);
        OuterHalo.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, bgKey);
        IrisInnerRing.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, fgKey);
        IrisOuterRing.Opacity = OrbState is OrbVisualState.Disabled or OrbVisualState.Paused ? 0.55 : 0.95;
        PupilDot.Opacity = OrbState == OrbVisualState.Protected ? 0.4 : (OrbState == OrbVisualState.Disabled ? 0.5 : 1.0);

        AutomationProperties.SetName(this, desc);

        // Calm idle breathing pulse ONLY when actively Ready and motion is enabled (§5.3, zero idle churn otherwise)
        if (OrbState == OrbVisualState.Ready && !ReducedMotion && IsLoaded)
        {
            StartPulse();
        }
    }

    private void StartPulse()
    {
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        var animX = new DoubleAnimation(0.96, 1.07, TimeSpan.FromSeconds(2.2))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = ease,
        };
        var animY = animX.Clone();
        var animOp = new DoubleAnimation(0.28, 0.56, TimeSpan.FromSeconds(2.2))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = ease,
        };
        Storyboard.SetTarget(animX, HaloScale);
        Storyboard.SetTargetProperty(animX, new PropertyPath(System.Windows.Media.ScaleTransform.ScaleXProperty));
        Storyboard.SetTarget(animY, HaloScale);
        Storyboard.SetTargetProperty(animY, new PropertyPath(System.Windows.Media.ScaleTransform.ScaleYProperty));
        Storyboard.SetTarget(animOp, OuterHalo);
        Storyboard.SetTargetProperty(animOp, new PropertyPath(OpacityProperty));

        _pulse = new Storyboard();
        _pulse.Children.Add(animX);
        _pulse.Children.Add(animY);
        _pulse.Children.Add(animOp);
        _pulse.Begin();
    }

    private void StopPulse()
    {
        _pulse?.Stop();
        _pulse = null;
        HaloScale.ScaleX = 1.0;
        HaloScale.ScaleY = 1.0;
    }
}
