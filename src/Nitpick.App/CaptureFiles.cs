using System.IO.Compression;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>Writes a capture's files. New captures and the editor share this.</summary>
internal static class CaptureFiles
{
    private const int ThumbnailWidth = 728;

    /// <summary>Writes the SDR file, and the PQ file if the settings ask for one. Removes a PQ file that is no longer wanted.</summary>
    /// <param name="sdr">8-bit sRGB RGBA.</param>
    /// <returns>Whether a PQ file exists now.</returns>
    internal static async Task<bool> WriteAsync(CaptureFileNames names, LinearImage image, byte[] sdr, AppSettings settings)
    {
        await WriteAsync(names.Sdr, stream =>
        {
            if (settings.SdrFormat == SdrFormat.Jpg)
                return JpegWriter.WriteAsync(stream, image.Width, image.Height, sdr);

            IndexedImage? reduced = settings.SdrFormat == SdrFormat.CompressedPng
                ? PaletteQuantizer.Reduce(image.Width, image.Height, sdr)
                : null;
            if (reduced is null)
                PngWriter.WriteSrgb(stream, image.Width, image.Height, sdr, CompressionLevel.Optimal);
            else
                PngWriter.WriteIndexed(stream, reduced, CompressionLevel.SmallestSize);
            return Task.CompletedTask;
        });

        PqMode mode = settings.PqFiles;
        if (mode == PqMode.Never || (mode == PqMode.Auto && !HdrContent.Analyze(image).IsHdr))
        {
            File.Delete(names.Pq);
            return false;
        }

        await WriteAsync(names.Pq, stream =>
        {
            PngWriter.WritePq(stream, image.Width, image.Height, PqRenderer.Render(image), CompressionLevel.Optimal);
            return Task.CompletedTask;
        });
        return true;
    }

    internal static Task WriteThumbnailAsync(string path, int width, int height, byte[] sdr) =>
        WriteAsync(path, stream => JpegWriter.WriteAsync(stream, width, height, sdr, ThumbnailWidth));

    /// <summary>Encodes a PNG quickly. Saved files are compressed better, because they are kept.</summary>
    internal static byte[] EncodeForClipboard(int width, int height, byte[] sdr)
    {
        using var stream = new MemoryStream();
        PngWriter.WriteSrgb(stream, width, height, sdr, CompressionLevel.Fastest);
        return stream.ToArray();
    }

    /// <summary>Writes to a temporary file first, so a crash cannot leave a partial image.</summary>
    private static async Task WriteAsync(string path, Func<Stream, Task> write)
    {
        string temporary = path + ".tmp";
        try
        {
            await using (FileStream stream = File.Create(temporary))
                await write(stream);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
