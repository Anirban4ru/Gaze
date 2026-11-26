using Microsoft.Win32;

namespace Gaze.Platform.Processes;

/// <summary>
/// Manages the per-user Windows sign-in Run registry entry for <c>GAZE.exe</c>.
/// </summary>
public static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GAZE";

    /// <summary>
    /// Enables or removes the HKCU Run entry when executing from <c>GAZE.exe</c>
    /// (no-op in isolated test runner processes unless an explicit path is supplied).
    /// </summary>
    public static void SetEnabled(bool enabled, string? executablePath = null)
    {
        string? exePath = executablePath ?? Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
            return;

        if (executablePath is null &&
            !string.Equals(Path.GetFileName(exePath), "GAZE.exe", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? (enabled ? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true) : null);

        if (key is null)
            return;

        if (enabled)
        {
            key.SetValue(ValueName, $"\"{exePath}\"", RegistryValueKind.String);
        }
        else if (key.GetValue(ValueName) is not null)
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
