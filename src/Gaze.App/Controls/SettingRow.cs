using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Gaze.App.Controls;

/// <summary>
/// Setting row ContentControl templated in GazeControls.xaml (§5.4).
/// Uses a ControlTemplate rather than UserControl so named interactive controls
/// inside SettingRow stay in the hosting page's XAML namescope cleanly.
/// </summary>
public sealed class SettingRow : ContentControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(SettingRow),
        new PropertyMetadata("", OnMetaChanged));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(SettingRow),
        new PropertyMetadata("", OnMetaChanged));

    public static readonly DependencyProperty BadgeTextProperty = DependencyProperty.Register(
        nameof(BadgeText), typeof(string), typeof(SettingRow),
        new PropertyMetadata(null));

    static SettingRow()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SettingRow),
            new FrameworkPropertyMetadata(typeof(SettingRow)));
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string? BadgeText
    {
        get => (string?)GetValue(BadgeTextProperty);
        set => SetValue(BadgeTextProperty, value);
    }

    private static void OnMetaChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SettingRow row)
        {
            string name = string.IsNullOrWhiteSpace(row.Description)
                ? row.Title
                : $"{row.Title}. {row.Description}";
            AutomationProperties.SetName(row, name);
        }
    }
}
