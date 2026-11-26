using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Gaze.App.Controls;

/// <summary>Accessible pill toggle switch styled in GazeControls.xaml.</summary>
public sealed class GazeToggleSwitch : ToggleButton
{
    private const double CheckedThumbX = 22.0;

    private TranslateTransform? _thumbSlide;
    private ScaleTransform? _thumbStretch;

    static GazeToggleSwitch()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(GazeToggleSwitch),
            new FrameworkPropertyMetadata(typeof(GazeToggleSwitch)));
    }

    public GazeToggleSwitch()
    {
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
                SyncThumb(animate: false);
        };
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _thumbSlide = GetTemplateChild("ThumbSlide") as TranslateTransform;
        _thumbStretch = GetTemplateChild("ThumbStretch") as ScaleTransform;
        SyncThumb(animate: false);
    }

    protected override void OnChecked(RoutedEventArgs e)
    {
        base.OnChecked(e);
        SyncThumb(animate: IsLoaded && IsVisible && SystemParameters.ClientAreaAnimation);
    }

    protected override void OnUnchecked(RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        SyncThumb(animate: IsLoaded && IsVisible && SystemParameters.ClientAreaAnimation);
    }

    private void SyncThumb(bool animate)
    {
        if (_thumbSlide == null) return;
        double targetX = IsChecked == true ? CheckedThumbX : 0.0;

        if (!animate)
        {
            _thumbSlide.BeginAnimation(TranslateTransform.XProperty, null);
            _thumbSlide.X = targetX;
            if (_thumbStretch != null)
            {
                _thumbStretch.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _thumbStretch.ScaleX = 1.0;
            }
            return;
        }

        var slideAnim = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(145))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
        };
        _thumbSlide.BeginAnimation(TranslateTransform.XProperty, slideAnim);

        if (_thumbStretch != null)
        {
            var stretch = new DoubleAnimationUsingKeyFrames();
            stretch.KeyFrames.Add(new EasingDoubleKeyFrame(1.18, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(45))));
            stretch.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(145)),
                new CubicEase { EasingMode = EasingMode.EaseOut }));
            _thumbStretch.BeginAnimation(ScaleTransform.ScaleXProperty, stretch);
        }
    }
}

/// <summary>Themed rounded surface card container styled in GazeControls.xaml (§5.4).</summary>
public sealed class GazeCard : ContentControl
{
    static GazeCard()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(GazeCard),
            new FrameworkPropertyMetadata(typeof(GazeCard)));
    }
}
