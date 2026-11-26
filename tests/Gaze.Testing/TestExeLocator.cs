using System.Diagnostics;

namespace Gaze.Testing;

public static class TestExeLocator
{
    static TestExeLocator()
    {
        EnsureDotnetRoot();
    }

    public static void EnsureDotnetRoot()
    {
        string? existing = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (string.IsNullOrEmpty(existing))
        {
            string localDotnet10 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dotnet10");
            if (Directory.Exists(localDotnet10))
            {
                Environment.SetEnvironmentVariable("DOTNET_ROOT", localDotnet10);
            }
        }
    }

    public static void ConfigureProcessStart(ProcessStartInfo psi)
    {
        EnsureDotnetRoot();
        string? dotnetRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrEmpty(dotnetRoot))
        {
            psi.Environment["DOTNET_ROOT"] = dotnetRoot;
            psi.EnvironmentVariables["DOTNET_ROOT"] = dotnetRoot;
        }
    }

    public static ProcessStartInfo CreateProcessStartInfo(string fileName, string arguments = "")
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        ConfigureProcessStart(psi);
        return psi;
    }

    public static string FindGazeExe(string repoRoot, string cfg = "Release", string tfm = "net10.0-windows10.0.22621.0")
    {
        string p1 = Path.Combine(repoRoot, "src", "Gaze.App", "bin", cfg, tfm, "GAZE.exe");
        if (File.Exists(p1)) return p1;
        string p2 = Path.Combine(repoRoot, "src", "Gaze.Agent", "bin", cfg, tfm, "GAZE.exe");
        if (File.Exists(p2)) return p2;
        return p1;
    }

    public static string FindVisionExe(string repoRoot, string cfg = "Release", string tfm = "net10.0-windows10.0.22621.0")
    {
        string p1 = Path.Combine(repoRoot, "src", "Gaze.VisionHost", "bin", cfg, tfm, "GAZE.Vision.exe");
        if (File.Exists(p1)) return p1;
        string p2 = Path.Combine(repoRoot, "src", "Gaze.VisionHost", "bin", cfg, tfm, "GAZE.VisionHost.exe");
        if (File.Exists(p2)) return p2;
        return p1;
    }
}
