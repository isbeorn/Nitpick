using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Nitpick.Prototype;

/// <summary>Decodes with Windows' own PNG codec, so files are not checked by the code that wrote them.</summary>
internal static class WindowsPngDecoder
{
    /// <summary>Returns interleaved 16-bit RGBA without color conversion.</summary>
    internal static async Task<ushort[]> ReadRgba16Async(string path)
    {
        await using FileStream file = File.OpenRead(path);
        using IRandomAccessStream stream = file.AsRandomAccessStream();
        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(BitmapDecoder.PngDecoderId, stream);
        PixelDataProvider data = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Rgba16,
            BitmapAlphaMode.Straight,
            new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);
        return MemoryMarshal.Cast<byte, ushort>(data.DetachPixelData()).ToArray();
    }
}
