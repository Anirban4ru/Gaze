using Gaze.Core.Config;
using Windows.Devices.Enumeration;
using Windows.Media.Capture.Frames;

namespace Gaze.Vision.Camera;

public sealed record CameraDeviceDescriptor(
    string Id,
    string DisplayName,
    bool IsPureColor,
    bool HasInfrared,
    bool IsAvailable = true);

public enum CameraAccessState { Allowed, Denied, Unspecified }

/// <summary>
/// Discovers video capture devices via MediaFrameSourceGroup, strictly ranking
/// standalone pure-Color RGB cameras above compound IR+Color groups (Spike S4).
/// </summary>
public static class CameraEnumerator
{
    public static async Task<IReadOnlyList<CameraDeviceDescriptor>> ListCamerasAsync(CancellationToken ct = default)
    {
        var groups = await MediaFrameSourceGroup.FindAllAsync().AsTask(ct).ConfigureAwait(false);
        var list = new List<CameraDeviceDescriptor>(groups.Count);

        foreach (var g in groups)
        {
            bool hasColor = g.SourceInfos.Any(s => s.SourceKind == MediaFrameSourceKind.Color);
            if (!hasColor) continue;

            bool hasIr = g.SourceInfos.Any(s => s.SourceKind == MediaFrameSourceKind.Infrared || s.SourceKind == MediaFrameSourceKind.Depth);
            bool pureColor = !hasIr && g.SourceInfos.All(s => s.SourceKind == MediaFrameSourceKind.Color);
            list.Add(new CameraDeviceDescriptor(g.Id, g.DisplayName, pureColor, hasIr));
        }

        return RankDevices(list);
    }

    /// <summary>
    /// Ranks pure-Color RGB cameras ahead of compound IR+Color sensor groups (S4),
    /// then preserves ordinal stability.
    /// </summary>
    public static IReadOnlyList<CameraDeviceDescriptor> RankDevices(IEnumerable<CameraDeviceDescriptor> devices)
        => devices
            .OrderByDescending(d => d.IsPureColor)
            .ThenBy(d => d.HasInfrared)
            .ToArray();

    public static CameraAccessState CheckPrivacyPermission()
    {
        try
        {
            var access = DeviceAccessInformation.CreateFromDeviceClass(DeviceClass.VideoCapture);
            return access.CurrentStatus switch
            {
                DeviceAccessStatus.Allowed => CameraAccessState.Allowed,
                DeviceAccessStatus.DeniedByUser or DeviceAccessStatus.DeniedBySystem => CameraAccessState.Denied,
                _ => CameraAccessState.Unspecified,
            };
        }
        catch
        {
            return CameraAccessState.Unspecified;
        }
    }

    internal static MediaFrameFormat? SelectPreferredFormat(MediaFrameSource source, CameraResolution pref)
    {
        int targetHeight = pref switch
        {
            CameraResolution.Low => 360,
            CameraResolution.High => 1080,
            _ => 480, // Auto/Medium: 640x480 or 1280x720 ideal for fast CV + far-sweep
        };

        var supported = source.SupportedFormats
            .Where(f => f.VideoFormat is { Width: >= 320, Height: >= 240 } &&
                        GetSubtypePriority(f.Subtype) > 0)
            .ToList();

        if (supported.Count == 0)
            return source.SupportedFormats.Count > 0 ? source.SupportedFormats[0] : null;

        return supported
            .OrderByDescending(f => GetSubtypePriority(f.Subtype))
            .ThenBy(f => Math.Abs((int)f.VideoFormat.Height - targetHeight))
            .ThenByDescending(f => f.FrameRate.Denominator > 0 ? (double)f.FrameRate.Numerator / f.FrameRate.Denominator : 0.0)
            .First();
    }

    private static int GetSubtypePriority(string subtype)
    {
        if (string.Equals(subtype, "RGB24", StringComparison.OrdinalIgnoreCase)) return 5;
        if (string.Equals(subtype, "ARGB32", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(subtype, "BGRA8", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(subtype, "RGB32", StringComparison.OrdinalIgnoreCase)) return 4;
        if (string.Equals(subtype, "YUY2", StringComparison.OrdinalIgnoreCase)) return 3;
        if (string.Equals(subtype, "NV12", StringComparison.OrdinalIgnoreCase)) return 2;
        if (string.Equals(subtype, "MJPG", StringComparison.OrdinalIgnoreCase)) return 1;
        return 0;
    }
}
