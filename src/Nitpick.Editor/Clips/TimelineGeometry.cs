namespace Nitpick.Editor.Clips;

/// <summary>
/// Maps frames to horizontal positions on the timeline. The track leaves room for a trim handle on each side: the
/// start handle ends where the kept range begins, and the end handle begins where it ends.
/// </summary>
/// <param name="Width">Width of the whole timeline.</param>
/// <param name="Frames">Number of frames in the clip.</param>
internal readonly record struct TimelineGeometry(double Width, double HandleWidth, long Frames)
{
    /// <summary>Distance between preview pictures.</summary>
    private const double ThumbnailSpacing = 120;

    /// <summary>How far beside a handle it can still be grabbed.</summary>
    private const double Slop = 4;

    internal double Left => HandleWidth;

    internal double TrackWidth => Math.Max(Width - 2 * HandleWidth, 1);

    internal int ThumbnailCount => Math.Max(1, (int)Math.Round(TrackWidth / ThumbnailSpacing));

    /// <param name="frame">A position in frames: whole numbers are the borders between frames.</param>
    internal double ToX(double frame) => Left + frame / Frames * TrackWidth;

    /// <summary>The frame under a point.</summary>
    internal long FrameAt(double x) => Math.Clamp((long)Math.Floor(ToFrames(x)), 0, Frames - 1);

    /// <summary>The border between frames nearest to a point.</summary>
    internal long BoundaryAt(double x) => Math.Clamp((long)Math.Round(ToFrames(x)), 0, Frames);

    /// <summary>New start for a dragged start handle. At least one frame stays.</summary>
    internal long StartAt(double x, long end) => Math.Min(BoundaryAt(x), end - 1);

    /// <summary>New end for a dragged end handle. At least one frame stays.</summary>
    internal long EndAt(double x, long start) => Math.Max(BoundaryAt(x), start + 1);

    internal TimelineHit HitTest(double x, long start, long end)
    {
        double startX = ToX(start);
        double endX = ToX(end);
        bool onStart = x >= startX - HandleWidth - Slop && x <= startX + Slop;
        bool onEnd = x >= endX - Slop && x <= endX + HandleWidth + Slop;
        if (onStart && onEnd)
            return x < (startX + endX) / 2 ? TimelineHit.Start : TimelineHit.End;
        if (onStart)
            return TimelineHit.Start;
        return onEnd ? TimelineHit.End : TimelineHit.Track;
    }

    /// <summary>The frame shown by one of the preview pictures: the one in the middle of its place.</summary>
    /// <param name="framesPerSecond">
    /// Recordings have a key frame every second, which decodes much faster than any other frame. Pictures that are
    /// further apart than that use the key frame before.
    /// </param>
    internal long ThumbnailFrame(int index, int count, int framesPerSecond)
    {
        long frame = Math.Min((long)((index + 0.5) * Frames / count), Frames - 1);
        return Frames >= (long)count * framesPerSecond ? frame - frame % framesPerSecond : frame;
    }

    private double ToFrames(double x) => (x - Left) / TrackWidth * Frames;
}
