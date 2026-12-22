using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;

namespace Nitpick.Imaging.Tests;

/// <summary>Reads files back with an independent minimal decoder written from the PNG specification.</summary>
public sealed class PngWriterTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void WritePq_NoisyImage_DecodesToSamePixelsAndIsTaggedPq(bool withTransparency)
    {
        const int width = 37;
        const int height = 23;
        ushort[] rgba = NoiseAndGradient(width, height, withTransparency);
        using var stream = new MemoryStream();

        PngWriter.WritePq(stream, width, height, rgba, CompressionLevel.Fastest);

        Dictionary<string, byte[]> chunks = ReadChunks(stream.ToArray());
        Assert.That(chunks["cICP"], Is.EqualTo(new byte[] { 9, 16, 0, 1 }));
        Assert.That(chunks["IHDR"][8], Is.EqualTo(16));
        Assert.That(chunks["IHDR"][9], Is.EqualTo(withTransparency ? 6 : 2));
        int channels = withTransparency ? 4 : 3;
        byte[] raw = Unfilter(chunks["IDAT"], height, channels * 2);
        for (int i = 0; i < width * height * channels; i++)
        {
            ushort expected = rgba[i / channels * 4 + i % channels];
            Assert.That(BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(i * 2)), Is.EqualTo(expected), $"sample {i}");
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void WriteIndexed_FewColors_DecodesToSamePixels(bool withTransparency)
    {
        const int width = 61;
        const int height = 40;
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            int color = i * 7 % 255;
            bool isTransparent = withTransparency && i % 11 == 0;
            byte[] pixel = isTransparent ? [0, 0, 0, 0] : [(byte)color, (byte)(255 - color), (byte)(color * 3), 255];
            pixel.CopyTo(rgba, i * 4);
        }

        Assert.That(Decode(rgba, width, height), Is.EqualTo(rgba));
    }

    [Test]
    public void WriteIndexed_ManyColors_KeepsFlatAreaExactAndGradientClose()
    {
        const int width = 512;
        const int height = 300;
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte[] pixel = y < 100 ? [31, 31, 33, 255] : [(byte)(x / 2), (byte)(y - 100), (byte)(255 - x / 2), 255];
                pixel.CopyTo(rgba, (y * width + x) * 4);
            }
        }

        byte[] decoded = Decode(rgba, width, height);

        Assert.That(decoded[..(width * 100 * 4)], Is.EqualTo(rgba[..(width * 100 * 4)]), "flat area");

        // Dithering changes single pixels, but the average of a small area must stay the same. The most extreme
        // colors are an exception, because palette entries are averages and lie slightly inside the color range.
        var errors = new List<double>();
        for (int y = 104; y + 8 <= height; y += 8)
        {
            for (int x = 0; x + 8 <= width; x += 8)
            {
                for (int c = 0; c < 3; c++)
                    errors.Add(Math.Abs(Average(decoded, x, y, c) - Average(rgba, x, y, c)));
            }
        }

        Assert.That(errors.Average(), Is.LessThan(1.5));
        Assert.That(errors.Max(), Is.LessThan(16));

        static double Average(byte[] pixels, int left, int top, int channel)
        {
            double sum = 0;
            for (int i = 0; i < 64; i++)
                sum += pixels[((top + i / 8) * width + left + i % 8) * 4 + channel];
            return sum / 64;
        }
    }

    [Test]
    public void Reduce_PartlyTransparentPixels_IsRefused()
    {
        Assert.That(PaletteQuantizer.Reduce(1, 1, [255, 0, 0, 128]), Is.Null);
    }

    private static byte[] Decode(byte[] rgba, int width, int height)
    {
        using var stream = new MemoryStream();
        PngWriter.WriteIndexed(stream, PaletteQuantizer.Reduce(width, height, rgba)!, CompressionLevel.Fastest);

        Dictionary<string, byte[]> chunks = ReadChunks(stream.ToArray());
        Assert.That(chunks["IHDR"][9], Is.EqualTo(3));
        byte[] indices = Unfilter(chunks["IDAT"], height, 1);
        byte[] palette = chunks["PLTE"];
        byte[] alpha = chunks.GetValueOrDefault("tRNS", []);
        return [.. indices.SelectMany(i => new[]
        {
            palette[i * 3], palette[i * 3 + 1], palette[i * 3 + 2], i < alpha.Length ? alpha[i] : byte.MaxValue,
        })];
    }

    private static ushort[] NoiseAndGradient(int width, int height, bool withTransparency)
    {
        var random = new Random(1);
        var rgba = new ushort[width * height * 4];
        for (int i = 0; i < rgba.Length; i++)
        {
            int row = i / (width * 4);
            rgba[i] = (row % 3) switch
            {
                0 => (ushort)random.Next(65536),
                1 => (ushort)(i * 11),
                _ => (ushort)(row * 900),
            };
            if (i % 4 == 3)
                rgba[i] = withTransparency && row == 0 ? ushort.MinValue : ushort.MaxValue;
        }

        return rgba;
    }

    private static Dictionary<string, byte[]> ReadChunks(byte[] file)
    {
        var chunks = new Dictionary<string, byte[]>();
        for (int position = 8; position < file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(position));
            chunks.Add(Encoding.ASCII.GetString(file, position + 4, 4), file[(position + 8)..(position + 8 + length)]);
            position += length + 12;
        }

        return chunks;
    }

    private static byte[] Unfilter(byte[] compressed, int height, int pixelBytes)
    {
        using var zlib = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        zlib.CopyTo(decoded);
        byte[] data = decoded.ToArray();
        int stride = data.Length / height - 1;
        var raw = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            int filter = data[y * (stride + 1)];
            for (int x = 0; x < stride; x++)
            {
                int a = x >= pixelBytes ? raw[y * stride + x - pixelBytes] : 0;
                int b = y > 0 ? raw[(y - 1) * stride + x] : 0;
                int c = x >= pixelBytes && y > 0 ? raw[(y - 1) * stride + x - pixelBytes] : 0;
                int p = a + b - c;
                int predictor = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    4 => Math.Abs(p - a) <= Math.Abs(p - b) && Math.Abs(p - a) <= Math.Abs(p - c) ? a
                        : Math.Abs(p - b) <= Math.Abs(p - c) ? b : c,
                    _ => throw new InvalidDataException($"Unexpected filter {filter}"),
                };
                raw[y * stride + x] = (byte)(data[y * (stride + 1) + 1 + x] + predictor);
            }
        }

        return raw;
    }
}
