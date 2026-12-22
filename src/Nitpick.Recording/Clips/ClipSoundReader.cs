namespace Nitpick.Recording.Clips;

/// <summary>Decodes the sound of a recording as interleaved 48 kHz stereo floats. Use from one thread at a time.</summary>
public sealed class ClipSoundReader : IDisposable
{
    private readonly SoundDecoder _decoder;

    /// <summary>Only for files with another sample rate than the recordings.</summary>
    private readonly SoundResampler? _resampler;

    /// <exception cref="InvalidOperationException">The file has no sound.</exception>
    public ClipSoundReader(string file)
    {
        _decoder = new SoundDecoder(file);
        if (_decoder.SampleRate != SoundRecorder.SampleRate)
            _resampler = new SoundResampler(_decoder.SampleRate, SoundRecorder.SampleRate, _decoder.Read);
    }

    /// <summary>Makes <see cref="Read"/> continue with exactly the sample at <paramref name="time"/>.</summary>
    public void Seek(TimeSpan time)
    {
        // Rounded, because a sample's time in 100 ns units is slightly off.
        long frame = (long)Math.Round(Math.Max(time.TotalSeconds, 0) * SoundRecorder.SampleRate);
        _decoder.Seek(_resampler?.Seek(frame) ?? frame);
    }

    /// <summary>Fills the buffer as far as possible.</summary>
    /// <returns>Number of floats written, a multiple of 2. 0 at the end.</returns>
    public int Read(Span<float> buffer) => _resampler?.Read(buffer) ?? _decoder.Read(buffer);

    public void Dispose() => _decoder.Dispose();
}
