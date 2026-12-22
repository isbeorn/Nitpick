namespace Nitpick.Editor.Clips;

/// <summary>The evenly spaced frames of a recording, for converting between frame numbers and times.</summary>
/// <param name="Duration">End of the last frame.</param>
internal readonly record struct FrameGrid(int FramesPerSecond, TimeSpan Duration)
{
    /// <summary>Number of frames, at least one.</summary>
    internal long Count => Math.Max(1, (long)Math.Round(Duration.TotalSeconds * FramesPerSecond));

    /// <summary>
    /// When a frame starts. <see cref="Count"/> gives the end of the clip, so ranges with an exclusive end work.
    /// </summary>
    internal TimeSpan TimeOf(long frame) =>
        frame >= Count ? Duration : TimeSpan.FromTicks(frame * TimeSpan.TicksPerSecond / FramesPerSecond);

    /// <summary>
    /// The middle of a frame. Seeking there finds this frame even if the timestamps in the file are rounded.
    /// </summary>
    internal TimeSpan SeekTime(long frame) => TimeSpan.FromTicks((2 * frame + 1) * TimeSpan.TicksPerSecond / (2 * FramesPerSecond));

    /// <summary>The frame that starts at a timestamp read from the file.</summary>
    internal long IndexOf(TimeSpan timestamp) =>
        Math.Clamp((long)Math.Round(timestamp.TotalSeconds * FramesPerSecond), 0, Count - 1);
}
