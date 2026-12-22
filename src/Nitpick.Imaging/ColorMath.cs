namespace Nitpick.Imaging;

/// <summary>Transfer functions and primaries conversions used by the capture pipeline.</summary>
public static class ColorMath
{
    /// <summary>Brightness in nits of scRGB 1.0 on an HDR monitor.</summary>
    public const float ScRgbWhiteNits = 80f;

    private const double PqM1 = 2610.0 / 16384;
    private const double PqM2 = 2523.0 / 4096 * 128;
    private const double PqC1 = 3424.0 / 4096;
    private const double PqC2 = 2413.0 / 4096 * 32;
    private const double PqC3 = 2392.0 / 4096 * 32;
    private const double PqPeakNits = 10000;

    /// <summary>Encodes a linear value from 0 to 1 with the sRGB curve.</summary>
    public static float EncodeSrgb(float linear) =>
        linear <= 0.0031308f ? linear * 12.92f : 1.055f * MathF.Pow(linear, 1f / 2.4f) - 0.055f;

    /// <summary>Decodes an sRGB-encoded value from 0 to 1 to linear light.</summary>
    public static float DecodeSrgb(float encoded) =>
        encoded <= 0.04045f ? encoded / 12.92f : MathF.Pow((encoded + 0.055f) / 1.055f, 2.4f);

    /// <summary>Encodes absolute brightness with the ST 2084 (PQ) curve. The result is 0 to 1.</summary>
    public static double EncodePq(double nits)
    {
        double y = Math.Pow(Math.Clamp(nits / PqPeakNits, 0, 1), PqM1);
        return Math.Pow((PqC1 + PqC2 * y) / (1 + PqC3 * y), PqM2);
    }

    /// <summary>Decodes a PQ value from 0 to 1 to nits.</summary>
    public static double DecodePq(double encoded)
    {
        double e = Math.Pow(Math.Clamp(encoded, 0, 1), 1 / PqM2);
        return PqPeakNits * Math.Pow(Math.Max(e - PqC1, 0) / (PqC2 - PqC3 * e), 1 / PqM1);
    }

    /// <summary>Relative luminance of a linear BT.709 color.</summary>
    public static float Luminance(float r, float g, float b) => 0.2126f * r + 0.7152f * g + 0.0722f * b;

    /// <summary>Converts linear BT.709 to linear BT.2020 (ITU-R BT.2087).</summary>
    public static (float R, float G, float B) Bt709ToBt2020(float r, float g, float b) =>
        (0.627404f * r + 0.329283f * g + 0.043313f * b,
         0.069097f * r + 0.919540f * g + 0.011362f * b,
         0.016391f * r + 0.088013f * g + 0.895595f * b);

    /// <summary>Converts linear BT.2020 to linear BT.709.</summary>
    public static (float R, float G, float B) Bt2020ToBt709(float r, float g, float b) =>
        (1.660491f * r - 0.587641f * g - 0.072850f * b,
         -0.124550f * r + 1.132900f * g - 0.008349f * b,
         -0.018151f * r - 0.100579f * g + 1.118730f * b);
}
