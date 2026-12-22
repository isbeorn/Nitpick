namespace Nitpick.Recording;

/// <summary>
/// Places timestamped sound packets of several tracks on one sample timeline and mixes them. Packets and reads may come
/// from different threads. Only what has not been read yet is kept, and parts without sound take no memory.
/// </summary>
/// <remarks>Positions are in frames (one sample per channel) since QPC time zero.</remarks>
internal sealed class SoundTimeline
{
    /// <summary>How far a timestamp may be off the end of the previous packet and still continue it.</summary>
    private const int JitterFrames = SoundRecorder.SampleRate / 100;

    /// <summary>The same for timestamps the caller had to guess, which include its own delay.</summary>
    private const int EstimateJitterFrames = SoundRecorder.SampleRate / 5;

    private readonly Lock _lock = new();
    private readonly Track[] _tracks;

    private TimeSpan? _start;
    private long _readFrames;

    internal SoundTimeline(int trackCount)
    {
        _tracks = new Track[trackCount];
        for (int i = 0; i < trackCount; i++)
            _tracks[i] = new Track();
    }

    /// <summary>Adds a packet of interleaved samples.</summary>
    /// <param name="time">QPC time of the first frame.</param>
    /// <param name="estimated">The time was not measured by the device.</param>
    internal void Add(int track, TimeSpan time, ReadOnlySpan<float> samples, bool estimated = false)
    {
        float[] copy = samples.ToArray();
        int frames = copy.Length / SoundRecorder.Channels;
        lock (_lock)
        {
            long position = Place(_tracks[track], time, frames, estimated);
            if (position + frames <= ReadEnd)
                return;

            _tracks[track].Segments.Add(new Segment(position, frames, copy));
        }
    }

    /// <summary>Adds a silent packet. It stores nothing but lets the next packet continue after it.</summary>
    internal void AddSilence(int track, TimeSpan time, int frames, bool estimated = false)
    {
        lock (_lock)
            Place(_tracks[track], time, frames, estimated);
    }

    /// <summary>Mixes and removes everything from the previous read's end up to <paramref name="until"/>.</summary>
    /// <param name="start">Start of the recording. Only the value of the first call counts.</param>
    internal float[] Read(TimeSpan start, TimeSpan until)
    {
        lock (_lock)
        {
            TimeSpan origin = _start ??= start;

            // Lengths are floored from the start of the recording, not per call, so that they never drift.
            long frames = Math.Max(ToFrame(until - origin) - _readFrames, 0);
            long from = ToFrame(origin) + _readFrames;
            long to = from + frames;
            _readFrames += frames;

            var mix = new float[checked((int)(frames * SoundRecorder.Channels))];
            foreach (Track track in _tracks)
                track.MixAndRemove(mix, from, to);

            foreach (ref float sample in mix.AsSpan())
                sample = Math.Clamp(sample, -1f, 1f);

            return mix;
        }
    }

    private static long ToFrame(TimeSpan time)
    {
        // Split so that the multiplication cannot overflow after a long uptime.
        (long seconds, long ticks) = Math.DivRem(time.Ticks, TimeSpan.TicksPerSecond);
        return seconds * SoundRecorder.SampleRate + ticks * SoundRecorder.SampleRate / TimeSpan.TicksPerSecond;
    }

    /// <summary>The first frame that has not been returned yet.</summary>
    private long ReadEnd => _start is TimeSpan start ? ToFrame(start) + _readFrames : long.MinValue;

    private long Place(Track track, TimeSpan time, int frames, bool estimated)
    {
        long position = ToFrame(time);
        int tolerance = estimated ? EstimateJitterFrames : JitterFrames;
        if (track.End is long end && Math.Abs(position - end) <= tolerance)
            position = end;
        else if (position + frames <= ReadEnd)
            return position; // Too late to be heard, so it must not drop anything that is still buffered.
        else
            track.Truncate(position);

        track.End = position + frames;
        return position;
    }

    private readonly record struct Segment(long Start, int Frames, float[] Samples)
    {
        public long End => Start + Frames;
    }

    private sealed class Track
    {
        /// <summary>Ordered by start and never overlapping.</summary>
        public List<Segment> Segments { get; } = [];

        /// <summary>Where the last packet ended, silent or not.</summary>
        public long? End { get; set; }

        /// <summary>Drops everything at or after <paramref name="position"/>, so that the newer packet wins an overlap.</summary>
        public void Truncate(long position)
        {
            while (Segments.Count > 0 && Segments[^1].Start >= position)
                Segments.RemoveAt(Segments.Count - 1);

            if (Segments.Count > 0 && Segments[^1].End > position)
                Segments[^1] = Segments[^1] with { Frames = (int)(position - Segments[^1].Start) };
        }

        public void MixAndRemove(float[] mix, long from, long to)
        {
            int consumed = 0;
            foreach (Segment segment in Segments)
            {
                if (segment.Start >= to)
                    break;

                long first = Math.Max(segment.Start, from);
                long last = Math.Min(segment.End, to);
                if (last > first)
                {
                    int count = (int)(last - first) * SoundRecorder.Channels;
                    ReadOnlySpan<float> source = segment.Samples.AsSpan((int)(first - segment.Start) * SoundRecorder.Channels, count);
                    Span<float> target = mix.AsSpan((int)(first - from) * SoundRecorder.Channels, count);
                    for (int i = 0; i < count; i++)
                        target[i] += source[i];
                }

                if (segment.End <= to)
                    consumed++;
            }

            Segments.RemoveRange(0, consumed);
        }
    }
}
