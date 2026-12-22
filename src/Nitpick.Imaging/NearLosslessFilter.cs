using System.Runtime.InteropServices;

namespace Nitpick.Imaging;

/// <summary>
/// Filters PNG rows like a lossless encoder, but rounds the differences between neighboring pixels, which then compress
/// much better. Differences refer to the rounded neighbors, so errors never add up.
/// </summary>
internal static class NearLosslessFilter
{
    /// <summary>How far a color channel may be off. Rounding becomes visible above this in smooth areas.</summary>
    internal const int MaximumError = 2;

    private const int Step = 2 * MaximumError + 1;
    private const int FilterCount = 5;
    private const int AlphaChannel = 3;

    /// <param name="rgba">8-bit sRGB RGBA.</param>
    /// <param name="channels">3 to leave out alpha, or 4. Alpha stays exact.</param>
    /// <returns>Pixel rows, each starting with its filter type.</returns>
    internal static byte[] Apply(byte[] rgba, int width, int height, int channels)
    {
        int stride = width * channels;
        var output = new byte[checked((stride + 1) * height)];
        var above = new byte[stride];
        var flat = new bool[width];
        Candidate[] candidates = [.. Enumerable.Range(0, FilterCount).Select(filter => new Candidate(filter, stride))];
        int y = 0;
        Action<int> encode = i => candidates[i].Encode(rgba.AsSpan(y * width * 4, width * 4), above, flat, channels);
        for (; y < height; y++)
        {
            FindFlatPixels(rgba, width, y, flat);
            Parallel.For(0, FilterCount, encode);

            Candidate best = candidates.MinBy(candidate => candidate.Cost)!;
            Span<byte> target = output.AsSpan(y * (stride + 1), stride + 1);
            target[0] = (byte)best.Filter;
            best.Differences.CopyTo(target[1..]);
            (above, best.Decoded) = (best.Decoded, above);
        }

        return output;
    }

    /// <summary>Finds pixels inside areas of a single color. They stay exact, which costs almost nothing.</summary>
    private static void FindFlatPixels(byte[] rgba, int width, int y, bool[] flat)
    {
        if (y == 0)
            return;

        ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(rgba);
        ReadOnlySpan<uint> above = pixels.Slice((y - 1) * width, width);
        ReadOnlySpan<uint> row = pixels.Slice(y * width, width);
        for (int x = 1; x < width; x++)
            flat[x] = row[x] == row[x - 1] && row[x] == above[x];
    }

    /// <summary>One row, encoded with one of the filters that PNG offers.</summary>
    private sealed class Candidate(int filter, int stride)
    {
        internal int Filter { get; } = filter;

        internal byte[] Differences { get; } = new byte[stride];

        /// <summary>The row as a viewer will show it.</summary>
        internal byte[] Decoded { get; set; } = new byte[stride];

        /// <summary>Sum of absolute differences. The smallest one usually compresses best.</summary>
        internal long Cost { get; private set; }

        internal void Encode(ReadOnlySpan<byte> rgba, byte[] above, bool[] flat, int channels)
        {
            byte[] differences = Differences;
            byte[] decoded = Decoded;
            long cost = 0;
            for (int i = 0; i < decoded.Length; i++)
            {
                (int x, int channel) = Math.DivRem(i, channels);
                int left = x > 0 ? decoded[i - channels] : 0;
                int upLeft = x > 0 ? above[i - channels] : 0;
                int predicted = Filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => above[i],
                    3 => (left + above[i]) / 2,
                    _ => PngWriter.Paeth(left, above[i], upLeft),
                };

                int difference = rgba[x * 4 + channel] - predicted;
                if (channel != AlphaChannel && !flat[x])
                {
                    int rounded = (difference + Math.Sign(difference) * MaximumError) / Step * Step;
                    if (predicted + rounded is >= 0 and <= byte.MaxValue)
                        difference = rounded;
                }

                decoded[i] = (byte)(predicted + difference);
                differences[i] = (byte)difference;
                cost += Math.Abs((int)(sbyte)difference);
            }

            Cost = cost;
        }
    }
}
