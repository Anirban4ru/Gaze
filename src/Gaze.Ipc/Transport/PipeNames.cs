using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Gaze.Ipc.Transport;

/// <summary>
/// Generates per-user, per-session IPC names and user-only ACLs (§3.6, §11 SEC-06).
/// </summary>
public static class PipeNames
{
    public static string GetVisionPipeName(string? customSuffix = null) =>
        BuildName("GAZE_Vision", customSuffix);

    public static string GetUiPipeName(string? customSuffix = null) =>
        BuildName("GAZE_Ui", customSuffix);

    public static string GetPreviewRingName(string? customSuffix = null) =>
        BuildName("GAZE_Preview", customSuffix);

    private static string BuildName(string prefix, string? customSuffix)
    {
        if (!string.IsNullOrEmpty(customSuffix))
            return $"{prefix}_{customSuffix}";

        using var identity = WindowsIdentity.GetCurrent();
        string sid = identity.User?.Value ?? Environment.UserName;
        int sessionId = System.Diagnostics.Process.GetCurrentProcess().SessionId;
        // Sanitize SID dashes/characters for pipe naming
        string safeSid = sid.Replace('\\', '_').Replace('/', '_');
        return $"{prefix}_{safeSid}_{sessionId}";
    }

    /// <summary>
    /// Creates a <see cref="PipeSecurity"/> granting FullControl ONLY to the current user SID.
    /// Rejects all other local users and network access.
    /// </summary>
    public static PipeSecurity CreateCurrentUserOnlyPipeSecurity()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var userSid = identity.User ?? throw new InvalidOperationException("Current Windows user SID unavailable.");
        var ps = new PipeSecurity();
        ps.AddAccessRule(new PipeAccessRule(userSid, PipeAccessRights.FullControl, AccessControlType.Allow));
        return ps;
    }
}
