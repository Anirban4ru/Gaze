using System.Security.Cryptography;
using System.Text.Json;

namespace Gaze.Vision.Inference;

public sealed record VerifiedModels(string YuNetPath, string LandmarkerPath, string ManifestHash);

/// <summary>
/// Validates SHA-256 checksums of bundled ONNX models against models/manifest.json before loading (§11 SEC-06).
/// </summary>
public static class ModelManifestVerifier
{
    public static VerifiedModels VerifyAndResolve(string? baseDirectory = null)
    {
        string modelsDir = LocateModelsDirectory(baseDirectory ?? AppContext.BaseDirectory);
        string manifestPath = Path.Combine(modelsDir, "manifest.json");
        if (!File.Exists(manifestPath))
            throw new FileNotFoundException("Model manifest.json missing.", manifestPath);

        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
        string manifestHash = Convert.ToHexStringLower(SHA256.HashData(manifestBytes));

        using var doc = JsonDocument.Parse(manifestBytes);
        string? yunetPath = null;
        string? landmarkPath = null;

        foreach (var model in doc.RootElement.GetProperty("models").EnumerateArray())
        {
            string role = model.GetProperty("role").GetString() ?? "";
            string file = model.GetProperty("fileName").GetString() ?? "";
            string expectedSha = model.GetProperty("sha256").GetString() ?? "";
            long expectedSize = model.GetProperty("sizeBytes").GetInt64();

            string fullPath = Path.Combine(modelsDir, file);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException($"Missing ONNX model file '{file}'.", fullPath);

            var fi = new FileInfo(fullPath);
            if (fi.Length != expectedSize)
                throw new InvalidDataException($"Model '{file}' size mismatch (expected {expectedSize}, found {fi.Length}).");

            using var fs = File.OpenRead(fullPath);
            string actualSha = Convert.ToHexString(SHA256.HashData(fs));
            if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Model '{file}' SHA-256 verification failed.");

            if (role == "face_detector") yunetPath = fullPath;
            else if (role == "face_landmarker") landmarkPath = fullPath;
        }

        if (yunetPath == null || landmarkPath == null)
            throw new InvalidDataException("Model manifest does not declare both face_detector and face_landmarker.");

        return new VerifiedModels(yunetPath, landmarkPath, manifestHash);
    }

    public static string LocateModelsDirectory(string startDir)
    {
        string direct = Path.Combine(startDir, "models");
        if (Directory.Exists(direct)) return direct;

        var dir = new DirectoryInfo(startDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, "models");
            if (File.Exists(Path.Combine(candidate, "manifest.json")))
                return candidate;
            dir = dir.Parent;
        }
        return direct;
    }
}
