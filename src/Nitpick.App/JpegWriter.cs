using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Nitpick.App;

/// <summary>Writes JPG files with Windows' encoder.</summary>
internal static class JpegWriter
{
    private const float Quality = 0.95f;

    /// <summary><c>WICJpegYCrCbSubsampling444</c>: keeps colored text sharp.</summary>
    private const byte FullChroma = 3;

    /// <param name="rgba">8-bit sRGB pixels. Transparent areas become black.</param>
    /// <param name="maxWidth">Scales wider images down to this width.</param>
    internal static async Task WriteAsync(Stream stream, int width, int height, byte[] rgba, int maxWidth = int.MaxValue)
    {
        using var memory = new InMemoryRandomAccessStream();
        var options = new BitmapPropertySet
        {
            ["ImageQuality"] = new BitmapTypedValue(Quality, PropertyType.Single),
            ["JpegYCrCbSubsampling"] = new BitmapTypedValue(FullChroma, PropertyType.UInt8),
        };
        BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, memory, options);
        encoder.SetPixelData(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Ignore, (uint)width, (uint)height, 96, 96, rgba);
        if (width > maxWidth)
        {
            encoder.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Fant;
            encoder.BitmapTransform.ScaledWidth = (uint)maxWidth;
            encoder.BitmapTransform.ScaledHeight = (uint)Math.Max(1, (long)height * maxWidth / width);
        }

        await encoder.FlushAsync();
        memory.Seek(0);
        await memory.AsStreamForRead().CopyToAsync(stream);
    }
}
