using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Gaze.App.Controls;

public enum BannerTone { Info, Warning, Error }

public partial class GazeBanner : UserControl
{
    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(BannerTone), typeof(GazeBanner), new PropertyMetadata(BannerTone.Info, OnChanged));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(GazeBanner), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(GazeBanner), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty ActionTextProperty = DependencyProperty.Register(
        nameof(ActionText), typeof(string), typeof(GazeBanner), new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty CanDismissProperty = DependencyProperty.Register(
        nameof(CanDismiss), typeof(bool), typeof(GazeBanner), new PropertyMetadata(false, OnChanged));

    public event EventHandler? ActionClicked;
    public event EventHandler? Dismissed;

    public GazeBanner()
    {
        InitializeComponent();
        Loaded += (_, _) => Sync();
    }

    public BannerTone Tone { get => (BannerTone)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
    public string? ActionText { get => (string?)GetValue(ActionTextProperty); set => SetValue(ActionTextProperty, value); }
    public bool CanDismiss { get => (bool)GetValue(CanDismissProperty); set => SetValue(CanDismissProperty, value); }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((GazeBanner)d).Sync();

    private void Sync()
    {
        TitleBlock.Text = Title;
        TitleBlock.Visibility = string.IsNullOrWhiteSpace(Title) ? Visibility.Collapsed : Visibility.Visible;
        MsgBlock.Text = Message;

        ActionBtn.Content = ActionText;
        ActionBtn.Visibility = string.IsNullOrWhiteSpace(ActionText) ? Visibility.Collapsed : Visibility.Visible;
        DismissBtn.Visibility = CanDismiss ? Visibility.Visible : Visibility.Collapsed;

        (string bg, string fg, string iconKey) = Tone switch
        {
            BannerTone.Warning => ("StateAttentionBgBrush", "StateAttentionBrush", "IconWarning"),
            BannerTone.Error => ("StateErrorBgBrush", "StateErrorBrush", "IconWarning"),
            _ => ("StatePrivacyBgBrush", "StatePrivacyBrush", "IconInfo"),
        };

        RootBorder.SetResourceReference(Border.BackgroundProperty, bg);
        BannerIcon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, fg);
        if (TryFindResource(iconKey) is Geometry geo)
            BannerIcon.Data = geo;
    }

    private void OnActionClick(object sender, RoutedEventArgs e) => ActionClicked?.Invoke(this, EventArgs.Empty);
    private void OnDismissClick(object sender, RoutedEventArgs e) => Dismissed?.Invoke(this, EventArgs.Empty);
}
