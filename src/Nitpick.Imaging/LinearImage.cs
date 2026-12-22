namespace Nitpick.Imaging;

/// <summary>
/// The master image of a capture: linear BT.709 RGBA in half floats, normalized so that SDR white is 1.0
/// on every monitor. Values above 1.0 are HDR highlights and negative values are colors outside sRGB.
/// </summary>
public sealed class LinearImage
{
    public const int Channels = 4;

    /// <param name="sdrWhiteNits">Brightness that 1.0 stands for in absolute (PQ) output.</param>
    public LinearImage(int width, int height, float sdrWhiteNits)
        : this(width, height, sdrWhiteNits, new Half[checked(width * height * Channels)])
    {
    }

    public LinearImage(int width, int height, float sdrWhiteNits, Half[] pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sdrWhiteNits);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, checked(width * height * Channels));

        Width = width;
        Height = height;
        SdrWhiteNits = sdrWhiteNits;
        Pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    public float SdrWhiteNits { get; }

    /// <summary>Interleaved RGBA. Alpha is 1 where a monitor covered the pixel and 0 elsewhere.</summary>
    public Half[] Pixels { get; }

    public Span<Half> Row(int y) => Pixels.AsSpan(y * Width * Channels, Width * Channels);
}
