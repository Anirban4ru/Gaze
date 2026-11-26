using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Gaze.Core.Config;

/// <summary>Result of loading settings, surfacing corruption fallback so the UI can show a banner (§13.2).</summary>
public readonly record struct SettingsLoadResult(GazeSettings Settings, bool WasCorrupt, bool WasMigrated);

/// <summary>
/// Persists <see cref="GazeSettings"/> and <see cref="CalibrationProfile"/> to %LOCALAPPDATA%\GAZE\.
/// Uses atomic write (temp + replace) to prevent partial writes on crash (§3, §4.1, §13.2).
/// </summary>
public sealed class SettingsStore
{
    public const int CurrentSettingsSchemaVersion = 1;
    public const int CurrentCalibrationSchemaVersion = 1;

    private readonly object _writeSync = new();
    private readonly string _baseDir;
    private readonly string _settingsPath;
    private readonly string _calibrationPath;
    private readonly ILogger<SettingsStore> _logger;

    private static readonly Action<ILogger, Exception?> s_logSettingsCorrupt =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1001, nameof(LoadSettingsWithStatus)),
            "Settings file corrupt or unreadable; backed up to .bak and restored defaults");

    private static readonly Action<ILogger, Exception?> s_logCalibCorrupt =
        LoggerMessage.Define(LogLevel.Warning, new EventId(1002, nameof(LoadCalibration)),
            "Calibration profile corrupt or unreadable; ignored");

    private static readonly Action<ILogger, string, Exception?> s_logSaveFailed =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(1003, nameof(AtomicWrite)),
            "Failed to write configuration file {Path}");

    private static readonly Action<ILogger, Exception?> s_logDeleted =
        LoggerMessage.Define(LogLevel.Information, new EventId(1004, nameof(DeleteAllData)),
            "All GAZE user data deleted by user request");

    private static readonly JsonSerializerOptions s_opts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public SettingsStore(ILogger<SettingsStore> logger, string? baseDirectory = null)
    {
        _logger = logger;
        _baseDir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GAZE");
        Directory.CreateDirectory(_baseDir);
        _settingsPath = Path.Combine(_baseDir, "settings.json");
        _calibrationPath = Path.Combine(_baseDir, "calibration.json");
    }

    public string BaseDirectory => _baseDir;

    public GazeSettings LoadSettings() => LoadSettingsWithStatus().Settings;

    public SettingsLoadResult LoadSettingsWithStatus()
    {
        if (!File.Exists(_settingsPath))
            return new SettingsLoadResult(new GazeSettings(), WasCorrupt: false, WasMigrated: false);

        try
        {
            string json = ReadTextShared(_settingsPath);
            var settings = JsonSerializer.Deserialize<GazeSettings>(json, s_opts);
            if (settings != null)
            {
                bool migrated = settings.SchemaVersion < CurrentSettingsSchemaVersion;
                if (migrated)
                    settings.SchemaVersion = CurrentSettingsSchemaVersion;
                ClampValues(settings);
                return new SettingsLoadResult(settings, WasCorrupt: false, WasMigrated: migrated);
            }
        }
        catch (Exception ex)
        {
            s_logSettingsCorrupt(_logger, ex);
        }

        TryBackup(_settingsPath);
        return new SettingsLoadResult(new GazeSettings(), WasCorrupt: true, WasMigrated: false);
    }

    public void SaveSettings(GazeSettings settings)
    {
        ClampValues(settings);
        AtomicWrite(_settingsPath, JsonSerializer.Serialize(settings, s_opts));
    }

    public CalibrationProfile? LoadCalibration()
    {
        if (!File.Exists(_calibrationPath))
            return null;

        try
        {
            string json = ReadTextShared(_calibrationPath);
            var profile = JsonSerializer.Deserialize<CalibrationProfile>(json, s_opts);
            if (profile != null && profile.SchemaVersion <= CurrentCalibrationSchemaVersion)
                return profile;
        }
        catch (Exception ex)
        {
            s_logCalibCorrupt(_logger, ex);
        }

        TryBackup(_calibrationPath);
        return null;
    }

    public void SaveCalibration(CalibrationProfile profile)
    {
        AtomicWrite(_calibrationPath, JsonSerializer.Serialize(profile, s_opts));
    }

    public void DeleteCalibration() => TryDelete(_calibrationPath);

    public void DeleteAllData()
    {
        TryDelete(_settingsPath);
        TryDelete(_settingsPath + ".bak");
        TryDelete(_calibrationPath);
        TryDelete(_calibrationPath + ".bak");
        string logDir = Path.Combine(_baseDir, "logs");
        if (Directory.Exists(logDir))
        {
            foreach (string f in Directory.GetFiles(logDir))
                TryDelete(f);
        }
        s_logDeleted(_logger, null);
    }

    private static void ClampValues(GazeSettings s)
    {
        s.Sensitivity.LookAwayDelayMs = Math.Clamp(s.Sensitivity.LookAwayDelayMs, 200, 15000);
        s.Sensitivity.AbsentDelayMs = Math.Clamp(s.Sensitivity.AbsentDelayMs, 400, 30000);
        s.Sensitivity.ReturnConfirmMs = Math.Clamp(s.Sensitivity.ReturnConfirmMs, 200, 10000);
        s.Sensitivity.MinProtectMs = Math.Clamp(s.Sensitivity.MinProtectMs, 200, 10000);
        s.Sensitivity.MaxObservationAgeMs = Math.Clamp(s.Sensitivity.MaxObservationAgeMs, 300, 10000);
        s.Overlay.BlurIntensity = Math.Clamp(s.Overlay.BlurIntensity, 0.1f, 1.0f);
        s.Overlay.Darkening = Math.Clamp(s.Overlay.Darkening, 0.0f, 0.85f);
        s.Overlay.AnimationSpeed = Math.Clamp(s.Overlay.AnimationSpeed, 0.25f, 3.0f);
        s.Overlay.LiveFrostRefreshFps = Math.Clamp(s.Overlay.LiveFrostRefreshFps, 0, 10);
        s.System.EmergencyPauseMinutes = Math.Clamp(s.System.EmergencyPauseMinutes, 1, 120);
    }

    private void AtomicWrite(string path, string content)
    {
        lock (_writeSync)
        {
            string temp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(temp, content, System.Text.Encoding.UTF8);
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    try
                    {
                        File.Move(temp, path, overwrite: true);
                        return;
                    }
                    catch (Exception ex) when (attempt < 7 && ex is IOException or UnauthorizedAccessException)
                    {
                        Thread.Sleep(10 * (attempt + 1));
                    }
                }
                File.Move(temp, path, overwrite: true);
            }
            catch (Exception ex)
            {
                s_logSaveFailed(_logger, path, ex);
                TryDelete(temp);
                throw;
            }
            finally
            {
                TryDelete(temp);
            }
        }
    }

    private static string ReadTextShared(string path)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, System.Text.Encoding.UTF8);
                return sr.ReadToEnd();
            }
            catch (Exception ex) when (attempt < 5 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(10 * (attempt + 1));
            }
        }
        return File.ReadAllText(path, System.Text.Encoding.UTF8);
    }

    private static void TryBackup(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Copy(path, path + ".bak", overwrite: true);
        }
        catch { /* best effort */ }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { /* best effort */ }
    }
}
