using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Gaze.Platform.Hotkeys;

internal readonly record struct HotkeyChord(HOT_KEY_MODIFIERS Modifiers, uint VirtualKey, string DisplayText)
{
    public static bool TryParse(string? text, out HotkeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        HOT_KEY_MODIFIERS mods = HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        uint vk = 0;

        foreach (string rawPart in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (rawPart.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    mods |= HOT_KEY_MODIFIERS.MOD_CONTROL;
                    break;
                case "ALT":
                    mods |= HOT_KEY_MODIFIERS.MOD_ALT;
                    break;
                case "SHIFT":
                    mods |= HOT_KEY_MODIFIERS.MOD_SHIFT;
                    break;
                case "WIN":
                case "WINDOWS":
                    mods |= HOT_KEY_MODIFIERS.MOD_WIN;
                    break;
                default:
                    if (rawPart.Length == 1 && char.IsAsciiLetterOrDigit(rawPart[0]))
                    {
                        vk = char.ToUpperInvariant(rawPart[0]);
                    }
                    else if (rawPart.StartsWith('F') && int.TryParse(rawPart[1..], out int fNum) && fNum is >= 1 and <= 24)
                    {
                        vk = (uint)(0x70 + fNum - 1);
                    }
                    else if (Enum.TryParse<VIRTUAL_KEY>("VK_" + rawPart.ToUpperInvariant(), out var parsedVk))
                    {
                        vk = (uint)parsedVk;
                    }
                    else
                    {
                        return false;
                    }
                    break;
            }
        }

        if (vk == 0 || (mods & ~HOT_KEY_MODIFIERS.MOD_NOREPEAT) == 0)
            return false;

        chord = new HotkeyChord(mods, vk, text.Trim());
        return true;
    }
}

public sealed record HotkeyRegistrationResult(bool Success, int Win32Error, string? ConflictMessage);

/// <summary>
/// Registers and unregisters global hotkeys on the Agent shell window (§2.6, §12).
/// Detects RegisterHotKey conflicts cleanly without crashing.
/// </summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private readonly HWND _hwnd;
    private readonly Dictionary<int, string> _registered = new();
    private bool _disposed;

    public GlobalHotkeyManager(nint shellHwnd)
    {
        _hwnd = new HWND(shellHwnd);
    }

    public HotkeyRegistrationResult Register(int id, string? chordString)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Unregister(id);

        if (string.IsNullOrWhiteSpace(chordString))
            return new HotkeyRegistrationResult(true, 0, null); // unregistered deliberately

        if (!HotkeyChord.TryParse(chordString, out var chord))
            return new HotkeyRegistrationResult(false, 0, $"Invalid hotkey format '{chordString}'.");

        bool ok = PInvoke.RegisterHotKey(_hwnd, id, chord.Modifiers, chord.VirtualKey);
        if (!ok)
        {
            int err = Marshal.GetLastWin32Error();
            return new HotkeyRegistrationResult(false, err,
                $"Hotkey '{chord.DisplayText}' could not be registered (in use by another application, Win32={err}).");
        }

        _registered[id] = chord.DisplayText;
        return new HotkeyRegistrationResult(true, 0, null);
    }

    public void Unregister(int id)
    {
        if (_registered.Remove(id))
            PInvoke.UnregisterHotKey(_hwnd, id);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (int id in _registered.Keys.ToArray())
            PInvoke.UnregisterHotKey(_hwnd, id);
        _registered.Clear();
    }
}
