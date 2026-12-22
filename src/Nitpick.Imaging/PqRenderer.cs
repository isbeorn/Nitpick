namespace Nitpick.Imaging;

/// <summary>
/// Converts a master image to BT.2020 PQ with absolute brightness: 12-bit precision in 16-bit samples, because
/// PNG has no 12-bit format. The unused low bits stay zero, which makes files about a third smaller.
/// </summary>
public static class PqRenderer
{
    /// <summary>Distance between two 12-bit codes in 16-bit samples.</summary>
    private const int Step = 16;

    /// <summary>
    /// PQ code for every non-negative half-float number of nits, indexed by its bits. Avoids several
    /// double-precision powers per pixel.
    /// </summary>
    private static readonly Lazy<ushort[]> CodeByNits = new(BuildTable);

    /// <summary>Returns interleaved 16-bit RGBA.</summary>
    public static ushort[] Render(LinearImage image)
    {
        ushort[] codes = CodeByNits.Value;
        var output = new ushort[image.Pixels.Length];
        int stride = image.Width * LinearImage.Channels;
        Parallel.For(0, image.Height, y =>
        {
            ReadOnlySpan<Half> source = image.Row(y);
            Span<ushort> target = output.AsSpan(y * stride, stride);
            for (int i = 0; i < source.Length; i += LinearImage.Channels)
            {
                (float r, float g, float b) = ColorMath.Bt709ToBt2020((float)source[i], (float)source[i + 1], (float)source[i + 2]);
                target[i] = Encode(r);
                target[i + 1] = Encode(g);
                target[i + 2] = Encode(b);
                target[i + 3] = (ushort)(Math.Clamp((float)source[i + 3], 0f, 1f) * ushort.MaxValue + 0.5f);
            }
        });
        return output;

        ushort Encode(float relative) => codes[BitConverter.HalfToUInt16Bits((Half)(MathF.Max(relative, 0f) * image.SdrWhiteNits))];
    }

    private static ushort[] BuildTable()
    {
        const int highest = ushort.MaxValue / Step * Step;
        var table = new ushort[0x8000];
        for (int bits = 0; bits < table.Length; bits++)
        {
            var nits = (double)BitConverter.UInt16BitsToHalf((ushort)bits);
            double code = ColorMath.EncodePq(double.IsNaN(nits) ? 0 : nits) * ushort.MaxValue;
            table[bits] = (ushort)Math.Min(Math.Round(code / Step) * Step, highest);
        }

        return table;
    }
}
