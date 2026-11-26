using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;

namespace Gaze.Vision.Pipeline;

/// <summary>
/// Tracks detected faces across frames with IoU + centroid proximity matching, linear velocity coasting,
/// and primary-seat hysteresis (§7.4). Preserves TrackIds across brief detection drops and prevents bystanders
/// from hijacking the primary track.
/// </summary>
public sealed class PrimaryFaceTracker : IFaceTracker
{
    private sealed class TrackState
    {
        public int TrackId { get; init; }
        public NormalizedRect Box { get; set; }
        public float Vx { get; set; }
        public float Vy { get; set; }
        public float Score { get; set; }
        public bool IsPrimary { get; set; }
        public int Age { get; set; }
        public int MissedFrames { get; set; }
        public long LastSeenTicks { get; set; }
    }

    private readonly List<TrackState> _tracks = new(8);
    private int _nextTrackId = 1;
    private int? _primaryTrackId;
    private CalibrationProfile? _calibration;

    public int MaxMissedFrames { get; set; } = 4;
    public int PrimaryRetentionFrames { get; set; } = 3;

    public void SetCalibration(CalibrationProfile? calibration) => _calibration = calibration;

    public IReadOnlyList<TrackedFace> Update(IReadOnlyList<FaceDetection> detections, long timestampTicks)
    {
        // 1. Advance coasted predictions for existing tracks
        foreach (var t in _tracks)
        {
            if (t.LastSeenTicks > 0 && timestampTicks > t.LastSeenTicks)
            {
                float dt = Math.Clamp((float)(timestampTicks - t.LastSeenTicks) / TimeSpan.TicksPerSecond, 0f, 0.5f);
                float nx = Math.Clamp(t.Box.X + t.Vx * dt, 0f, 1f - t.Box.Width);
                float ny = Math.Clamp(t.Box.Y + t.Vy * dt, 0f, 1f - t.Box.Height);
                t.Box = t.Box with { X = nx, Y = ny };
            }
        }

        // 2. Greedy optimal bipartite matching between active tracks and current detections
        int trackCount = _tracks.Count;
        int detCount = detections.Count;
        bool[] trackMatched = new bool[trackCount];
        bool[] detMatched = new bool[detCount];

        if (trackCount > 0 && detCount > 0)
        {
            var pairs = new List<(int TIdx, int DIdx, float Affinity)>(trackCount * detCount);
            for (int ti = 0; ti < trackCount; ti++)
            {
                var tr = _tracks[ti];
                for (int di = 0; di < detCount; di++)
                {
                    var det = detections[di];
                    float iou = tr.Box.IntersectionOverUnion(det.Box);
                    float dx = tr.Box.CenterX - det.Box.CenterX;
                    float dy = tr.Box.CenterY - det.Box.CenterY;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float prox = Math.Max(0f, 1f - dist / 0.22f);
                    float affinity = 0.65f * iou + 0.35f * prox;

                    if (iou >= 0.12f || dist <= 0.18f)
                        pairs.Add((ti, di, affinity));
                }
            }

            pairs.Sort((a, b) => b.Affinity.CompareTo(a.Affinity));
            foreach (var (ti, di, _) in pairs)
            {
                if (trackMatched[ti] || detMatched[di]) continue;
                trackMatched[ti] = true;
                detMatched[di] = true;

                var tr = _tracks[ti];
                var det = detections[di];
                float dt = tr.LastSeenTicks > 0 && timestampTicks > tr.LastSeenTicks
                    ? Math.Max(0.01f, (float)(timestampTicks - tr.LastSeenTicks) / TimeSpan.TicksPerSecond)
                    : 0.1f;

                float instVx = (det.Box.X - tr.Box.X) / dt;
                float instVy = (det.Box.Y - tr.Box.Y) / dt;
                tr.Vx = 0.4f * instVx + 0.6f * tr.Vx;
                tr.Vy = 0.4f * instVy + 0.6f * tr.Vy;
                tr.Box = det.Box;
                tr.Score = det.Score;
                tr.Age++;
                tr.MissedFrames = 0;
                tr.LastSeenTicks = timestampTicks;
            }
        }

        // 3. Age unmatched tracks & prune stale ones
        for (int ti = _tracks.Count - 1; ti >= 0; ti--)
        {
            if (ti < trackCount && !trackMatched[ti])
            {
                _tracks[ti].MissedFrames++;
                _tracks[ti].Score *= 0.85f;
                int limit = _tracks[ti].TrackId == _primaryTrackId
                    ? Math.Max(MaxMissedFrames, PrimaryRetentionFrames)
                    : MaxMissedFrames;
                if (_tracks[ti].MissedFrames > limit)
                {
                    if (_tracks[ti].TrackId == _primaryTrackId)
                        _primaryTrackId = null;
                    _tracks.RemoveAt(ti);
                }
            }
        }

        // 4. Create tracks for unmatched detections (always start as candidate secondary unless selected below)
        for (int di = 0; di < detCount; di++)
        {
            if (detMatched[di]) continue;
            var det = detections[di];
            _tracks.Add(new TrackState
            {
                TrackId = _nextTrackId++,
                Box = det.Box,
                Score = det.Score,
                IsPrimary = false,
                Age = 1,
                MissedFrames = 0,
                LastSeenTicks = timestampTicks,
            });
        }

        // 5. Maintain primary hysteresis: keep active primary track if still alive (or within brief retention)
        TrackState? primary = _primaryTrackId.HasValue
            ? _tracks.FirstOrDefault(t => t.TrackId == _primaryTrackId.Value)
            : null;

        if (primary == null && _tracks.Count > 0)
        {
            // Only acquire a fresh non-coasted detection inside calibrated seat zone (or central face)
            primary = SelectPrimaryCandidate(_tracks);
            _primaryTrackId = primary?.TrackId;
        }

        var output = new List<TrackedFace>(_tracks.Count);
        foreach (var t in _tracks)
        {
            t.IsPrimary = primary != null && t.TrackId == primary.TrackId;
            // Only expose tracks visible on this frame (or coasted primary within 1 frame so absence isn't masked)
            if (t.MissedFrames == 0 || (t.IsPrimary && t.MissedFrames <= 1 && detCount == 0 && t.Age >= 3))
            {
                output.Add(new TrackedFace
                {
                    TrackId = t.TrackId,
                    Box = t.Box,
                    Score = t.Score,
                    IsPrimary = t.IsPrimary,
                    SizeFrac = t.Box.Height,
                    Age = t.Age,
                    MissedFrames = t.MissedFrames,
                });
            }
        }

        return output;
    }

    private TrackState? SelectPrimaryCandidate(List<TrackState> tracks)
    {
        TrackState? best = null;
        float bestRank = float.NegativeInfinity;

        bool hasCal = _calibration is { IsValid: true } && _calibration.SeatZone.Width > 0.01f;
        float targetX = hasCal ? _calibration!.SeatZone.CenterX : 0.50f;
        float targetY = hasCal ? _calibration!.SeatZone.CenterY : 0.48f;
        float seatTolX = hasCal ? MathF.Max(0.22f, _calibration!.SeatZone.Width * 1.15f) : 0.42f;
        float seatTolY = hasCal ? MathF.Max(0.22f, _calibration!.SeatZone.Height * 1.15f) : 0.42f;

        foreach (var t in tracks)
        {
            if (t.MissedFrames > 0) continue;
            float dx = MathF.Abs(t.Box.CenterX - targetX);
            float dy = MathF.Abs(t.Box.CenterY - targetY);

            if (hasCal && (dx > seatTolX || dy > seatTolY))
                continue; // Bystander outside calibrated seat zone cannot steal primary slot

            if (hasCal && _calibration!.FaceScaleRange.Max > _calibration.FaceScaleRange.Min)
            {
                float minH = _calibration.FaceScaleRange.Min * 0.55f;
                float maxH = _calibration.FaceScaleRange.Max * 1.65f;
                if (t.Box.Height < minH || t.Box.Height > maxH)
                    continue;
            }

            float centrality = 1f - MathF.Min(1f, MathF.Sqrt(dx * dx + dy * dy));
            float rank = t.Box.Height * 1.5f + centrality * 0.7f + t.Score * 0.5f;
            if (rank > bestRank)
            {
                bestRank = rank;
                best = t;
            }
        }

        return best;
    }

    public void Reset()
    {
        _tracks.Clear();
        _primaryTrackId = null;
    }
}
