using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Gaze.App.Controls;

public enum PillTone { Neutral, Ok, Attention, Privacy, Error }

public partial class StatusPill : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(StatusPill),
        new PropertyMetadata("Ready", OnPropsChanged));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(PillTone), typeof(StatusPill),
        new PropertyMetadata(PillTone.Neutral, OnPropsChanged));

    public StatusPill()
    {
        InitializeComponent();
        Loaded += (_, _) => SyncVisual();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public PillTone Tone
    {
        get => (PillTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    private static void OnPropsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((StatusPill)d).SyncVisual();

    private void SyncVisual()
    {
        LabelBlock.Text = Text;
        AutomationProperties.SetName(this, Text);

        string bgKey = Tone switch
        {
            PillTone.Ok => "StateOkBgBrush",
            PillTone.Attention => "StateAttentionBgBrush",
            PillTone.Privacy => "StatePrivacyBgBrush",
            PillTone.Error => "StateErrorBgBrush",
            _ => "StateNeutralBgBrush",
        };
        string fgKey = Tone switch
        {
            PillTone.Ok => "StateOkBrush",
            PillTone.Attention => "StateAttentionBrush",
            PillTone.Privacy => "StatePrivacyBrush",
            PillTone.Error => "StateErrorBrush",
            _ => "StateNeutralBrush",
        };

        PillBorder.SetResourceReference(Border.BackgroundProperty, bgKey);
        Dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, fgKey);
        LabelBlock.SetResourceReference(TextBlock.ForegroundProperty, fgKey);
    }
}
