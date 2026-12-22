namespace Nitpick.Editor.Clips;

/// <summary>Timing decisions of playback.</summary>
internal static class PlaybackSchedule
{
    /// <summary>
    /// Most frames passed over in a row. If decoding can never keep up, the picture still changes now and then.
    /// </summary>
    internal const int MaximumSkips = 8;

    /// <summary>
    /// Where playing starts: at the current frame, or at the start of the range if the current frame is outside it
    /// or is its last one.
    /// </summary>
    internal static long StartFrame(long current, ClipState range) =>
        current >= range.Start && current < range.End - 1 ? current : range.Start;

    /// <param name="clock">How far playback should be.</param>
    /// <param name="next">The decoded frame that waits to be shown, or else the frame the reader produces next.</param>
    /// <param name="end">First frame that is not played.</param>
    /// <param name="decoded">Whether <paramref name="next"/> is decoded already.</param>
    /// <param name="skipped">Frames skipped since the last one shown.</param>
    /// <returns>The action, and for <see cref="PlaybackAction.Wait"/> how long to sleep.</returns>
    internal static (PlaybackAction Action, TimeSpan Delay) Next(
        TimeSpan clock, FrameGrid frames, long next, long end, bool decoded, int skipped)
    {
        if (decoded || next >= end)
        {
            // After the last frame, playback lasts until that frame has been on screen for its time.
            TimeSpan delay = frames.TimeOf(decoded ? next : end) - clock;
            if (delay > TimeSpan.Zero)
                return (PlaybackAction.Wait, delay);

            return (decoded ? PlaybackAction.Present : PlaybackAction.Stop, TimeSpan.Zero);
        }

        bool late = clock >= frames.TimeOf(next + 1);
        return (late && skipped < MaximumSkips && next + 1 < end ? PlaybackAction.Skip : PlaybackAction.Decode, TimeSpan.Zero);
    }
}
