using System.Buffers.Binary;
using System.IO.Compression;

namespace Nitpick.Imaging;

/// <summary>
/// Writes 8-bit sRGB and 16-bit BT.2020 PQ PNG files. Windows' own encoder cannot write the <c>cICP</c> chunk
/// that marks a PNG as PQ.
/// </summary>
public static class PngWriter
{
    private const int FilterCount = 4;

    /// <summary>BT.2020 primaries, PQ transfer, RGB (identity matrix), full range.</summary>
    private static ReadOnlySpan<byte> Bt2020PqCicp => [9, 16, 0, 1];

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Writes interleaved 8-bit sRGB RGBA. Alpha is dropped when the image is fully opaque.</summary>
    public static void WriteSrgb(Stream stream, int width, int height, ReadOnlySpan<byte> rgba, CompressionLevel level)
    {
        int channels = IsOpaque(rgba) ? 3 : 4;
        var packed = new byte[checked(width * height * channels)];
        for (int source = 0, target = 0; source < rgba.Length; source += 4, target += channels)
        {
            rgba.Slice(source, channels).CopyTo(packed.AsSpan(target));
        }

        Write(stream, width, height, bitDepth: 8, channels, packed, level, "sRGB"u8, [0]);
    }

    /// <summary>
    /// Writes interleaved 8-bit sRGB RGBA with colors that can be off by <see cref="NearLosslessFilter.MaximumError"/>,
    /// which makes photos and games much smaller. Alpha is exact, and dropped when the image is fully opaque.
    /// </summary>
    public static void WriteNearLossless(Stream stream, int width, int height, byte[] rgba, CompressionLevel level)
    {
        int channels = IsOpaque(rgba) ? 3 : 4;
        WriteStart(stream, width, height, bitDepth: 8, ColorType(channels));
        WriteChunk(stream, "sRGB"u8, [0]);
        WriteEnd(stream, NearLosslessFilter.Apply(rgba, width, height, channels), level);
    }

    /// <summary>Writes an image with a palette.</summary>
    public static void WriteIndexed(Stream stream, IndexedImage image, CompressionLevel level)
    {
        const byte paletteColor = 3;
        WriteStart(stream, image.Width, image.Height, bitDepth: 8, paletteColor);
        WriteChunk(stream, "sRGB"u8, [0]);
        WriteChunk(stream, "PLTE"u8, image.Palette);
        if (image.TransparentIndex is { } transparent)
        {
            var alpha = new byte[transparent + 1];
            alpha.AsSpan(0, transparent).Fill(byte.MaxValue);
            WriteChunk(stream, "tRNS"u8, alpha);
        }

        // Neighboring palette indices are unrelated, so row filters would only hurt compression.
        var rows = new byte[image.Indices.Length + image.Height];
        for (int y = 0; y < image.Height; y++)
            image.Indices.AsSpan(y * image.Width, image.Width).CopyTo(rows.AsSpan(y * (image.Width + 1) + 1));
        WriteEnd(stream, rows, level);
    }

    /// <summary>Writes interleaved 16-bit PQ RGBA. Alpha is dropped when the image is fully opaque.</summary>
    public static void WritePq(Stream stream, int width, int height, ReadOnlySpan<ushort> rgba, CompressionLevel level)
    {
        bool opaque = true;
        for (int i = 3; i < rgba.Length && opaque; i += 4)
            opaque = rgba[i] == ushort.MaxValue;

        int channels = opaque ? 3 : 4;
        var packed = new byte[checked(width * height * channels * 2)];
        for (int source = 0, target = 0; source < rgba.Length; source += 4)
        {
            for (int c = 0; c < channels; c++, target += 2)
            {
                BinaryPrimitives.WriteUInt16BigEndian(packed.AsSpan(target), rgba[source + c]);
            }
        }

        Write(stream, width, height, bitDepth: 16, channels, packed, level, "cICP"u8, Bt2020PqCicp);
    }

    internal static int Paeth(int left, int above, int upLeft)
    {
        int estimate = left + above - upLeft;
        int toLeft = Math.Abs(estimate - left);
        int toAbove = Math.Abs(estimate - above);
        int toUpLeft = Math.Abs(estimate - upLeft);
        if (toLeft <= toAbove && toLeft <= toUpLeft)
            return left;
        return toAbove <= toUpLeft ? above : upLeft;
    }

    private static bool IsOpaque(ReadOnlySpan<byte> rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] != byte.MaxValue)
                return false;
        }

        return true;
    }

    /// <summary>What PNG calls RGB and RGBA.</summary>
    private static byte ColorType(int channels) => channels == 3 ? (byte)2 : (byte)6;

    private static void Write(
        Stream stream,
        int width,
        int height,
        int bitDepth,
        int channels,
        byte[] packed,
        CompressionLevel level,
        ReadOnlySpan<byte> colorChunk,
        ReadOnlySpan<byte> colorData)
    {
        WriteStart(stream, width, height, bitDepth, ColorType(channels));
        WriteChunk(stream, colorChunk, colorData);
        WriteEnd(stream, Filter(packed, height, channels * bitDepth / 8), level);
    }

    private static void WriteStart(Stream stream, int width, int height, int bitDepth, byte colorType)
    {
        stream.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);

        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = (byte)bitDepth;
        header[9] = colorType;
        header[10..].Clear();
        WriteChunk(stream, "IHDR"u8, header);
    }

    /// <param name="rows">Pixel rows, each starting with its filter type.</param>
    private static void WriteEnd(Stream stream, byte[] rows, CompressionLevel level)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, level, leaveOpen: true))
        {
            zlib.Write(rows);
        }

        WriteChunk(stream, "IDAT"u8, compressed.GetBuffer().AsSpan(0, checked((int)compressed.Length)));
        WriteChunk(stream, "IEND"u8, []);
    }

    /// <summary>Picks a filter per row by the smallest sum of absolute differences.</summary>
    private static byte[] Filter(byte[] packed, int height, int pixelBytes)
    {
        int stride = packed.Length / height;
        var output = new byte[packed.Length + height];
        Parallel.For(0, height, () => new byte[FilterCount * stride], (y, _, scratch) =>
        {
            ReadOnlySpan<byte> row = packed.AsSpan(y * stride, stride);
            ReadOnlySpan<byte> above = y > 0 ? packed.AsSpan((y - 1) * stride, stride) : new byte[stride];
            Span<byte> sub = scratch.AsSpan(0, stride);
            Span<byte> up = scratch.AsSpan(stride, stride);
            Span<byte> paeth = scratch.AsSpan(2 * stride, stride);
            long subCost = 0, upCost = 0, paethCost = 0, noneCost = 0;
            for (int i = 0; i < stride; i++)
            {
                int left = i >= pixelBytes ? row[i - pixelBytes] : 0;
                int upLeft = i >= pixelBytes ? above[i - pixelBytes] : 0;
                sub[i] = (byte)(row[i] - left);
                up[i] = (byte)(row[i] - above[i]);
                paeth[i] = (byte)(row[i] - Paeth(left, above[i], upLeft));
                noneCost += Math.Abs((int)(sbyte)row[i]);
                subCost += Math.Abs((int)(sbyte)sub[i]);
                upCost += Math.Abs((int)(sbyte)up[i]);
                paethCost += Math.Abs((int)(sbyte)paeth[i]);
            }

            long best = Math.Min(Math.Min(noneCost, subCost), Math.Min(upCost, paethCost));
            Span<byte> target = output.AsSpan(y * (stride + 1), stride + 1);
            if (best == upCost)
                Emit(target, 2, up);
            else if (best == subCost)
                Emit(target, 1, sub);
            else if (best == paethCost)
                Emit(target, 4, paeth);
            else
                Emit(target, 0, row);
            return scratch;
        }, _ => { });
        return output;

        static void Emit(Span<byte> target, byte type, ReadOnlySpan<byte> data)
        {
            target[0] = type;
            data.CopyTo(target[1..]);
        }
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        stream.Write(word);
        stream.Write(type);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~UpdateCrc(UpdateCrc(uint.MaxValue, type), data));
        stream.Write(word);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
            crc = CrcTable[(byte)(crc ^ value)] ^ (crc >> 8);
        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < table.Length; n++)
        {
            uint value = n;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            table[n] = value;
        }

        return table;
    }
}
