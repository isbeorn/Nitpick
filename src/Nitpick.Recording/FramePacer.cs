namespace Nitpick.Recording;

/// <summary>
/// Assigns screen frames, which arrive at any rate, to the evenly spaced frames of a video. Taking whatever is on
/// screen at fixed moments would repeat and skip frames when both rates are nearly the same.
/// </summary>
internal sealed class FramePacer
{
    /// <summary>How far a screen frame may be from its place in the video, in video frames.</summary>
    private const double Tolerance = 0.6;

    /// <summary>
    /// Preferred shortest time between two used screen frames, in video frames. Below 1, so small irregularities
    /// do not skip a frame, but above 0.5, so a screen twice as fast is sampled evenly.
    /// </summary>
    private const double ShortestStep = 0.75;

    private readonly int _framesPerSecond;
    private readonly TimeSpan _start;
    private TimeSpan? _lastUsed;

    /// <param name="start">Time of the first video frame.</param>
    internal FramePacer(int framesPerSecond, TimeSpan start)
    {
        _framesPerSecond = framesPerSecond;
        _start = start;
    }

    /// <summary>The video frame to fill next.</summary>
    internal long Next { get; private set; }

    /// <summary>Screen frames shown after this moment are too late for <see cref="Next"/>.</summary>
    internal TimeSpan Deadline => _start + ToTime(Next + Tolerance);

    /// <summary>Decides about a screen frame by the time it was shown.</summary>
    internal FrameUse Judge(TimeSpan time)
    {
        if (time > Deadline)
            return FrameUse.Later;

        if (time < _start + ToTime(Next - Tolerance))
            return FrameUse.Skip;

        return _lastUsed is { } last && time - last < ToTime(ShortestStep) ? FrameUse.Spare : FrameUse.Now;
    }

    /// <summary>Moves on after <see cref="Next"/> was filled.</summary>
    /// <param name="used">Time of the screen frame that filled it, or null if the last one was repeated.</param>
    internal void Advance(TimeSpan? used)
    {
        Next++;
        _lastUsed = used ?? _lastUsed;
    }

    private TimeSpan ToTime(double frames) => TimeSpan.FromSeconds(frames / _framesPerSecond);
}
