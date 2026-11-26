using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gaze.App.DesignSystem;
using Gaze.Core.Config;

namespace Gaze.App.Views;

public partial class DesignGalleryWindow : Window
{
    public DesignGalleryWindow()
    {
        InitializeComponent();
        System.Windows.Media.TextOptions.SetTextFormattingMode(GalleryRoot, System.Windows.Media.TextFormattingMode.Ideal);
        Loaded += (_, _) => UpdateThemeButtonLabel();
        ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(bool _) => UpdateThemeButtonLabel();

    private void OnToggleThemeClick(object sender, RoutedEventArgs e)
    {
        var next = ThemeManager.CurrentIsDark ? AppTheme.Light : AppTheme.Dark;
        ThemeManager.ApplyTheme(Application.Current, next);
        UpdateThemeButtonLabel();
    }

    private void UpdateThemeButtonLabel()
    {
        if (ToggleThemeButton != null)
        {
            ToggleThemeButton.Content = ThemeManager.CurrentIsDark
                ? "Switch to Light Theme"
                : "Switch to Dark Theme";
        }
    }

    private void OnPreviewSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (PreviewCard == null || BlurSlider == null || DarkSlider == null) return;
        PreviewCard.BlurIntensity = BlurSlider.Value;
        PreviewCard.Darkening = DarkSlider.Value;
    }

    /// <summary>Renders the live WPF gallery visual tree at the requested DPI to a PNG file (§16.7).</summary>
    public void ExportSnapshot(string pngPath, double dpi = 144.0)
    {
        ThemeManager.PrepareSnapshotSurface(this, ThemeManager.CurrentIsDark);
        GalleryRoot.Background = Background;
        UpdateLayout();
        double widthDip = ActualWidth > 10 ? ActualWidth : Width;
        double heightDip = ActualHeight > 10 ? ActualHeight : Height;
        if (GalleryRoot.ActualHeight > heightDip)
            heightDip = GalleryRoot.ActualHeight + 48;

        double scale = dpi / 96.0;
        int pxW = Math.Max(1, (int)Math.Ceiling(widthDip * scale));
        int pxH = Math.Max(1, (int)Math.Ceiling(heightDip * scale));

        TextOptions.SetTextRenderingMode(GalleryRoot, TextRenderingMode.Grayscale);
        GalleryRoot.Measure(new Size(widthDip, heightDip));
        GalleryRoot.Arrange(new Rect(0, 0, widthDip, heightDip));
        GalleryRoot.UpdateLayout();

        var rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(GalleryRoot);
        GalleryRoot.ClearValue(TextOptions.TextRenderingModeProperty);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        Directory.CreateDirectory(Path.GetDirectoryName(pngPath)!);
        using var fs = File.Open(pngPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        encoder.Save(fs);
        ThemeManager.RestoreLiveSurface(this);
    }
}
