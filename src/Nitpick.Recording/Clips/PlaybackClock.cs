namespace Nitpick.Recording.Clips;

/// <summary>
/// Turns the occasional readings of an audio device's clock into a position that advances smoothly and never goes back.
/// Times are QPC times. Updates and reads may come from different threads.
/// </summary>
internal sealed class PlaybackClock
{
    private readonly Lock _lock = new();

    private TimeSpan _position;
    private TimeSpan _time;
    private TimeSpan _limit;
    private TimeSpan _reported;
    private bool _free;

    /// <summary>Takes a reading of the device.</summary>
    /// <param name="position">What the device has played. Zero means it has not started yet.</param>
    /// <param name="time">When that was.</param>
    /// <param name="limit">What the device has been given, which it cannot play beyond.</param>
    internal void Update(TimeSpan position, TimeSpan time, TimeSpan limit)
    {
        lock (_lock)
        {
            _position = position;
            _time = time;
            _limit = limit;
        }
    }

    /// <summary>Continues in real time without the device.</summary>
    internal void RunFreely(TimeSpan now)
    {
        lock (_lock)
        {
            _position = Read(now);
            _time = now;
            _limit = TimeSpan.MaxValue;
            _free = true;
        }
    }

    internal TimeSpan Read(TimeSpan now)
    {
        lock (_lock)
        {
            TimeSpan position = _position;
            if (_free || position > TimeSpan.Zero)
                position += now - _time;
            if (position > _limit)
                position = _limit;
            if (position > _reported)
                _reported = position;
            return _reported;
        }
    }
}
