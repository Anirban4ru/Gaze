using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Gaze.App.Controls;

public partial class HotkeyRecorder : UserControl
{
    public static readonly DependencyProperty HotkeyTextProperty = DependencyProperty.Register(
        nameof(HotkeyText), typeof(string), typeof(HotkeyRecorder),
        new FrameworkPropertyMetadata("Ctrl+Alt+G", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnChanged));

    public static readonly DependencyProperty DefaultHotkeyProperty = DependencyProperty.Register(
        nameof(DefaultHotkey), typeof(string), typeof(HotkeyRecorder),
        new PropertyMetadata("Ctrl+Alt+G"));

    public static readonly DependencyProperty ErrorTextProperty = DependencyProperty.Register(
        nameof(ErrorText), typeof(string), typeof(HotkeyRecorder),
        new PropertyMetadata(null, OnChanged));

    private bool _recording;

    public event EventHandler<string>? HotkeyChanged;

    public HotkeyRecorder()
    {
        InitializeComponent();
        Loaded += (_, _) => Sync();
    }

    public string HotkeyText { get => (string)GetValue(HotkeyTextProperty); set => SetValue(HotkeyTextProperty, value); }
    public string DefaultHotkey { get => (string)GetValue(DefaultHotkeyProperty); set => SetValue(DefaultHotkeyProperty, value); }
    public string? ErrorText { get => (string?)GetValue(ErrorTextProperty); set => SetValue(ErrorTextProperty, value); }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((HotkeyRecorder)d).Sync();

    private void Sync()
    {
        ChordLabel.Text = _recording ? "Press key shortcut… (Esc cancels)" : (string.IsNullOrWhiteSpace(HotkeyText) ? "None" : HotkeyText);
        AutomationProperties.SetName(CaptureButton, $"Keyboard shortcut: {ChordLabel.Text}. Press Enter to record a new shortcut.");

        if (!string.IsNullOrWhiteSpace(ErrorText))
        {
            HintOrErrorText.Text = ErrorText;
            HintOrErrorText.SetResourceReference(TextBlock.ForegroundProperty, "StateErrorBrush");
            HintOrErrorText.Visibility = Visibility.Visible;
        }
        else if (_recording)
        {
            HintOrErrorText.Text = "Include Ctrl, Alt, or Shift plus a key. Press Esc to cancel.";
            HintOrErrorText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            HintOrErrorText.Visibility = Visibility.Visible;
        }
        else
        {
            HintOrErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private void OnStartCaptureClick(object sender, RoutedEventArgs e)
    {
        _recording = true;
        ErrorText = null;
        CaptureButton.Focus();
        Sync();
    }

    private void OnRecorderLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_recording)
        {
            _recording = false;
            Sync();
        }
    }

    private void OnResetClick(object sender, RoutedEventArgs e)
    {
        _recording = false;
        ErrorText = null;
        HotkeyText = DefaultHotkey;
        Sync();
        HotkeyChanged?.Invoke(this, DefaultHotkey);
    }

    private void OnRecorderPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_recording) return;

        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape)
        {
            _recording = false;
            Sync();
            return;
        }

        // Ignore bare modifier presses
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.None)
        {
            ErrorText = "Shortcuts must include Ctrl, Alt, or Shift.";
            Sync();
            return;
        }

        // Block dangerous Windows system shortcuts (Alt+F4, Ctrl+Alt+Del, Win+L)
        if ((mods.HasFlag(ModifierKeys.Alt) && key == Key.F4) ||
            (mods.HasFlag(ModifierKeys.Windows) && key == Key.L) ||
            (mods.HasFlag(ModifierKeys.Control) && mods.HasFlag(ModifierKeys.Alt) && key == Key.Delete))
        {
            ErrorText = "System reserved shortcuts cannot be assigned.";
            Sync();
            return;
        }

        var sb = new StringBuilder();
        if (mods.HasFlag(ModifierKeys.Control)) sb.Append("Ctrl+");
        if (mods.HasFlag(ModifierKeys.Alt)) sb.Append("Alt+");
        if (mods.HasFlag(ModifierKeys.Shift)) sb.Append("Shift+");
        if (mods.HasFlag(ModifierKeys.Windows)) sb.Append("Win+");

        string keyName = key switch
        {
            >= Key.A and <= Key.Z => key.ToString(),
            >= Key.D0 and <= Key.D9 => key.ToString()[1..],
            >= Key.F1 and <= Key.F24 => key.ToString(),
            Key.Space => "Space",
            _ => key.ToString(),
        };
        sb.Append(keyName);

        string chord = sb.ToString();
        _recording = false;
        ErrorText = null;
        HotkeyText = chord;
        Sync();
        HotkeyChanged?.Invoke(this, chord);
    }
}
