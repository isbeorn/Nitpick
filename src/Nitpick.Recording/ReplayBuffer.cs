using System.Runtime.InteropServices;

namespace Nitpick.Recording;

/// <summary>
/// Keeps the last part of a recording in memory, already encoded, and saves it on request while recording continues.
/// Several recorders can fill it one after another; the gaps between them are cut out. All members are thread-safe.
/// </summary>
/// <param name="length">How much to keep. A replay can be up to half a second longer, because it starts with a key frame.</param>
public sealed class ReplayBuffer(TimeSpan length) : IDisposable
{
    /// <summary>Sound arrives after its pictures, so a replay waits for it, but not forever.</summary>
    private static readonly TimeSpan LongestSoundDelay = TimeSpan.FromSeconds(1);

    private readonly Lock _lock = new();
    private readonly ReplayMemory _memory = new();
    private readonly Queue<ReplayPacket> _video = [];
    private readonly Queue<ReplayPacket> _sound = [];

    /// <summary>Start times of the key frames in <see cref="_video"/>.</summary>
    private readonly List<long> _keys = [];

    private VideoSettings? _settings;
    private bool _hasSound;
    private byte[] _parameterSets = [];
    private bool _filling;
    private bool _disposed;

    /// <summary>Where the current recorder's time zero lies.</summary>
    private long _offset;
    private long _end;
    private long _soundEnd;

    /// <summary>How much a replay would show now.</summary>
    public TimeSpan Available
    {
        get
        {
            lock (_lock)
                return TimeSpan.FromTicks(_keys.Count == 0 ? 0 : _end - _keys[0]);
        }
    }

    /// <summary>Memory in use, in bytes. A saved file is about as large.</summary>
    public long Size
    {
        get
        {
            lock (_lock)
                return _memory.Size;
        }
    }

    /// <summary>Writes everything kept at the time of the call into an MP4 file, without encoding the video again.</summary>
    /// <returns>The length of the file.</returns>
    /// <exception cref="InvalidOperationException">Nothing was recorded yet.</exception>
    public async Task<TimeSpan> SaveAsync(string path)
    {
        List<ReplayPacket> kept = [];
        try
        {
            VideoSettings settings;
            byte[] parameterSets;
            List<ReplayPacket> video;
            long end;
            lock (_lock)
            {
                if (_video.Count == 0)
                    throw new InvalidOperationException(Strings.NothingRecorded);

                settings = _settings!;
                parameterSets = _parameterSets;
                end = _end;
                video = Keep(_video, kept);
            }

            List<ReplayPacket>? sound;
            long waitUntil = Environment.TickCount64 + (long)LongestSoundDelay.TotalMilliseconds;
            while (true)
            {
                lock (_lock)
                {
                    if (!_hasSound || !_filling || _soundEnd >= ToSamples(end) || Environment.TickCount64 > waitUntil)
                    {
                        sound = _hasSound ? Keep(_sound, kept) : null;
                        break;
                    }
                }

                await Task.Delay(20).ConfigureAwait(false);
            }

            await Task.Run(() => ReplayFile.Write(path, settings, parameterSets, video, sound)).ConfigureAwait(false);
            return TimeSpan.FromTicks(end - video[0].Start);
        }
        finally
        {
            lock (_lock)
            {
                kept.ForEach(_memory.Release);
                if (_disposed)
                    _memory.Trim();
            }
        }
    }

    /// <summary>Drops everything and gives the memory back. A replay that is being saved is still completed.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            Clear();
            _memory.Trim();
        }
    }

    #region Called by the recorder

    /// <summary>Continues the recording where the last one ended, or starts over if it has another format.</summary>
    /// <exception cref="InvalidOperationException">Another recorder still fills the buffer.</exception>
    internal void Begin(VideoSettings settings, bool hasSound)
    {
        lock (_lock)
        {
            // Frames of two recorders would not be in order, and dropping old ones relies on that.
            if (_filling)
                throw new InvalidOperationException("Another recorder still fills the replay buffer.");

            if (settings != _settings || hasSound != _hasSound)
                Clear();
            _settings = settings;
            _hasSound = hasSound;
            _offset = _end;
            _soundEnd = ToSamples(_end);
            _filling = true;
        }
    }

    /// <param name="time">Since the last call of <see cref="Begin"/>, in units of 100 ns.</param>
    internal void AddFrame(long time, long duration, ReadOnlySpan<byte> data)
    {
        bool isKey = EncodedFrame.IsKeyFrame(_settings!.Codec, data, out byte[] parameterSets);
        lock (_lock)
        {
            if (_disposed)
                return;

            long start = _offset + time;
            if (isKey && !parameterSets.AsSpan().SequenceEqual(_parameterSets))
            {
                // A file has only one header, so older frames that need another one cannot be part of it.
                Drop(start);
                _parameterSets = parameterSets;
            }

            if (isKey)
                _keys.Add(start);
            else if (_keys.Count == 0)
                return;

            _end = start + duration;
            _video.Enqueue(_memory.Store(data, start, _end, isKey));
            while (_keys.Count > 1 && _keys[1] <= _end - length.Ticks)
                Drop(_keys[1]);
        }
    }

    /// <summary>Appends samples right after the previous ones.</summary>
    internal void AddSound(ReadOnlySpan<short> samples)
    {
        lock (_lock)
        {
            if (_disposed || samples.IsEmpty)
                return;

            long end = _soundEnd + samples.Length / SoundRecorder.Channels;
            _sound.Enqueue(_memory.Store(MemoryMarshal.AsBytes(samples), _soundEnd, end, isKey: false));
            _soundEnd = end;
        }
    }

    internal void End()
    {
        lock (_lock)
            _filling = false;
    }

    #endregion

    internal static long ToSamples(long ticks) => ticks * SoundRecorder.SampleRate / TimeSpan.TicksPerSecond;

    /// <summary>Copies the list of packets and protects their content until they are released.</summary>
    private static List<ReplayPacket> Keep(Queue<ReplayPacket> packets, List<ReplayPacket> kept)
    {
        List<ReplayPacket> copy = [.. packets];
        copy.ForEach(ReplayMemory.Keep);
        kept.AddRange(copy);
        return copy;
    }

    /// <summary>Removes everything before a time.</summary>
    private void Drop(long before)
    {
        _keys.RemoveAll(key => key < before);
        while (_video.TryPeek(out ReplayPacket packet) && packet.Start < before)
            _memory.Release(_video.Dequeue());

        // A replay that waits for its last sound may still need the first one.
        long sound = ToSamples(before - LongestSoundDelay.Ticks);
        while (_sound.TryPeek(out ReplayPacket packet) && packet.End <= sound)
            _memory.Release(_sound.Dequeue());
    }

    private void Clear()
    {
        while (_video.TryDequeue(out ReplayPacket packet))
            _memory.Release(packet);
        while (_sound.TryDequeue(out ReplayPacket packet))
            _memory.Release(packet);
        _keys.Clear();
        _parameterSets = [];
    }
}
