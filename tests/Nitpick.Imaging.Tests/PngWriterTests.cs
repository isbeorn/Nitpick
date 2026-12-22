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

    [TestCase(false)]
    [TestCase(true)]
    public void WriteNearLossless_NoiseGradientsAndFlatAreas_StaysWithinTheLimit(bool withTransparency)
    {
        const int width = 97;
        const int height = 80;
        var random = new Random(1);
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte alpha = withTransparency ? (byte)random.Next(256) : byte.MaxValue;
                byte[] pixel = (y / 20) switch
                {
                    0 => [(byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), alpha],
                    1 => [(byte)(x * 2), (byte)(255 - x), (byte)(y + x), alpha],
                    2 => [(byte)random.Next(4), (byte)(252 + random.Next(4)), (byte)(x % 2 * 255), alpha],
                    _ => [31, 32, 34, 255],
                };
                pixel.CopyTo(rgba, (y * width + x) * 4);
            }
        }

        using var stream = new MemoryStream();
        PngWriter.WriteNearLossless(stream, width, height, rgba, CompressionLevel.Fastest);

        Dictionary<string, byte[]> chunks = ReadChunks(stream.ToArray());
        int channels = withTransparency ? 4 : 3;
        Assert.That(chunks["IHDR"][9], Is.EqualTo(withTransparency ? 6 : 2));
        byte[] raw = Unfilter(chunks["IDAT"], height, channels);
        int largest = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            (int pixel, int channel) = Math.DivRem(i, channels);
            int error = Math.Abs(raw[i] - rgba[pixel * 4 + channel]);
            bool insideFlatArea = pixel / width > 60 && pixel % width > 0;
            if (channel == 3 || insideFlatArea)
                Assert.That(error, Is.Zero, $"pixel {pixel}, channel {channel}");
            largest = Math.Max(largest, error);
        }

        Assert.That(largest, Is.EqualTo(2));
    }

    [TestCase(256, true)]
    [TestCase(257, false)]
    public void TryCreate_ColorCount_DecidesWhetherAPaletteFits(int colors, bool fits)
    {
        var rgba = new byte[colors * 4];
        for (int i = 0; i < colors; i++)
            new byte[] { (byte)i, (byte)(i >> 8), 7, 255 }.CopyTo(rgba, i * 4);

        Assert.That(IndexedImage.TryCreate(colors, 1, rgba) is not null, Is.EqualTo(fits));
    }

    [Test]
    public void TryCreate_PartlyTransparentPixels_IsRefused()
    {
        Assert.That(IndexedImage.TryCreate(1, 1, [255, 0, 0, 128]), Is.Null);
    }

    private static byte[] Decode(byte[] rgba, int width, int height)
    {
        using var stream = new MemoryStream();
        PngWriter.WriteIndexed(stream, IndexedImage.TryCreate(width, height, rgba)!, CompressionLevel.Fastest);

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
                    3 => (a + b) / 2,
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
