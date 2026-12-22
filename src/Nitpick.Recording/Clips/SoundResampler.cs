using System.Numerics;

namespace Nitpick.Recording.Clips;

/// <summary>
/// Converts a stereo float stream to another sample rate with a windowed sinc filter. Every output frame depends only on
/// its own position and the input around it, so seeking gives the same samples as playing through, which the resampler
/// of Windows does not.
/// </summary>
internal sealed class SoundResampler
{
    private const int Channels = SoundRecorder.Channels;

    /// <summary>Zero crossings of the filter on each side of its center.</summary>
    private const int ZeroCrossings = 16;

    private const int BlockFrames = 4096;

    private readonly Func<Span<float>, int> _read;
    private readonly int _inputRate;
    private readonly int _outputRate;

    /// <summary>Output positions fall on this many parts of 1/<see cref="_outputRate"/> between two input frames.</summary>
    private readonly int _step;

    /// <summary>Input frames used on each side of an output position.</summary>
    private readonly int _half;

    /// <summary>One filter of 2 * <see cref="_half"/> weights for every possible position between two input frames.</summary>
    private readonly float[] _kernels;

    /// <summary>Input around the current position. <see cref="_start"/> is the input frame it begins with.</summary>
    private readonly float[] _input;

    private long _start;
    private int _count;
    private long? _end;
    private long _output;

    /// <param name="read">
    /// Delivers the input in order: fills a buffer with interleaved samples and returns the number of floats written,
    /// 0 at the end.
    /// </param>
    internal SoundResampler(int inputRate, int outputRate, Func<Span<float>, int> read)
    {
        _read = read;
        _inputRate = inputRate;
        _outputRate = outputRate;
        _step = (int)BigInteger.GreatestCommonDivisor(inputRate, outputRate);

        // Going down, the filter also has to remove what the lower rate cannot hold.
        double cutoff = Math.Min(1.0, (double)outputRate / inputRate);
        _half = (int)Math.Ceiling(ZeroCrossings / cutoff);
        _kernels = CreateKernels(outputRate / _step, _half, cutoff);
        _input = new float[(BlockFrames + 2 * _half) * Channels];
        Seek(0);
    }

    /// <summary>Continues at an output frame.</summary>
    /// <returns>The input frame the source has to continue at.</returns>
    internal long Seek(long outputFrame)
    {
        _output = outputFrame;
        _start = outputFrame * _inputRate / _outputRate - _half + 1;
        _end = null;

        // The filter reaches before the first input frame at the very start, where there is silence.
        _count = (int)Math.Max(-_start, 0);
        _input.AsSpan(0, _count * Channels).Clear();
        return Math.Max(_start, 0);
    }

    /// <summary>Fills the buffer with interleaved samples as far as possible.</summary>
    /// <returns>Number of floats written, 0 at the end.</returns>
    internal int Read(Span<float> buffer)
    {
        int taps = 2 * _half;
        int written = 0;
        for (; written + 1 < buffer.Length; written += Channels, _output++)
        {
            long position = _output * _inputRate;
            long index = position / _outputRate;
            while (_start + _count <= index + _half)
                Fill(index - _half + 1);

            if (index >= _end)
                break;

            ReadOnlySpan<float> kernel = _kernels.AsSpan((int)(position % _outputRate) / _step * taps, taps);
            ReadOnlySpan<float> source = _input.AsSpan((int)(index - _half + 1 - _start) * Channels, taps * Channels);
            float left = 0;
            float right = 0;
            for (int i = 0; i < kernel.Length; i++)
            {
                left += kernel[i] * source[2 * i];
                right += kernel[i] * source[2 * i + 1];
            }

            buffer[written] = left;
            buffer[written + 1] = right;
        }

        return written;
    }

    /// <summary>Drops the input before <paramref name="keep"/> and reads more behind the rest.</summary>
    private void Fill(long keep)
    {
        int drop = (int)Math.Clamp(keep - _start, 0, _count);
        _input.AsSpan(drop * Channels, (_count - drop) * Channels).CopyTo(_input);
        _start += drop;
        _count -= drop;

        Span<float> free = _input.AsSpan(_count * Channels);
        int read = _end is null ? _read(free) : 0;
        if (read == 0)
        {
            // Behind the input there is silence, for the filter to reach into.
            _end ??= _start + _count;
            free.Clear();
            read = free.Length;
        }

        _count += read / Channels;
    }

    private static float[] CreateKernels(int phases, int half, double cutoff)
    {
        int taps = 2 * half;
        var kernels = new float[phases * taps];
        for (int phase = 0; phase < phases; phase++)
        {
            Span<float> kernel = kernels.AsSpan(phase * taps, taps);
            float sum = 0;
            for (int i = 0; i < taps; i++)
            {
                // Distance in input frames from the output position to this weight's frame.
                double distance = i - (half - 1) - (double)phase / phases;
                double x = Math.PI * cutoff * distance;
                double sinc = x == 0 ? 1 : Math.Sin(x) / x;
                double window = 0.42 + 0.5 * Math.Cos(Math.PI * distance / half) + 0.08 * Math.Cos(2 * Math.PI * distance / half);
                kernel[i] = (float)(sinc * window);
                sum += kernel[i];
            }

            // Keeps the volume the same at every position.
            foreach (ref float weight in kernel)
                weight /= sum;
        }

        return kernels;
    }
}
