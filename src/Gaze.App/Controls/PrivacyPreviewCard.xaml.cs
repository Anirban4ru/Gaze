using System.Windows;
using System.Windows.Controls;

namespace Gaze.App.Controls;

public partial class PrivacyPreviewCard : UserControl
{
    public static readonly DependencyProperty BlurIntensityProperty = DependencyProperty.Register(
        nameof(BlurIntensity), typeof(double), typeof(PrivacyPreviewCard), new PropertyMetadata(0.8, OnChanged));

    public static readonly DependencyProperty DarkeningProperty = DependencyProperty.Register(
        nameof(Darkening), typeof(double), typeof(PrivacyPreviewCard), new PropertyMetadata(0.35, OnChanged));

    public static readonly DependencyProperty ShowIndicatorProperty = DependencyProperty.Register(
        nameof(ShowIndicator), typeof(bool), typeof(PrivacyPreviewCard), new PropertyMetadata(true, OnChanged));

    public static readonly DependencyProperty UseDiscreetTextProperty = DependencyProperty.Register(
        nameof(UseDiscreetText), typeof(bool), typeof(PrivacyPreviewCard), new PropertyMetadata(false, OnChanged));

    public PrivacyPreviewCard()
    {
        InitializeComponent();
        Loaded += (_, _) => Sync();
    }

    public double BlurIntensity { get => (double)GetValue(BlurIntensityProperty); set => SetValue(BlurIntensityProperty, value); }
    public double Darkening { get => (double)GetValue(DarkeningProperty); set => SetValue(DarkeningProperty, value); }
    public bool ShowIndicator { get => (bool)GetValue(ShowIndicatorProperty); set => SetValue(ShowIndicatorProperty, value); }
    public bool UseDiscreetText { get => (bool)GetValue(UseDiscreetTextProperty); set => SetValue(UseDiscreetTextProperty, value); }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((PrivacyPreviewCard)d).Sync();

    private void Sync()
    {
        double clampedBlur = Math.Clamp(BlurIntensity, 0.1, 1.0);
        PreviewBlur.Radius = 6.0 + clampedBlur * 32.0;
        DarkTintRect.Opacity = Math.Clamp(Darkening, 0.0, 0.85);
        IndicatorPanel.Visibility = ShowIndicator ? Visibility.Visible : Visibility.Collapsed;
        PreviewTitle.Text = UseDiscreetText ? "Protecting your screen" : "Someone else is nearby";
    }
}
