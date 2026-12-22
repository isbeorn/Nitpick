using System.IO.Compression;
using System.Runtime.InteropServices;
using Nitpick.Imaging;

namespace Nitpick.Prototype;

/// <summary>Stores master images on disk so curves can be compared again without a new capture.</summary>
internal static class RawCapture
{
    private const uint Magic = 0x3152504E; // "NPR1"

    internal static void Save(string path, LinearImage image)
    {
        using FileStream file = File.Create(path);
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Magic);
            writer.Write(image.Width);
            writer.Write(image.Height);
            writer.Write(image.SdrWhiteNits);
        }

        using var zlib = new ZLibStream(file, CompressionLevel.Fastest);
        zlib.Write(MemoryMarshal.AsBytes(image.Pixels.AsSpan()));
    }

    internal static LinearImage Load(string path)
    {
        using FileStream file = File.OpenRead(path);
        using var reader = new BinaryReader(file);
        if (reader.ReadUInt32() != Magic)
            throw new InvalidDataException($"{path} is not a raw Nitpick capture.");

        var image = new LinearImage(reader.ReadInt32(), reader.ReadInt32(), reader.ReadSingle());
        using var zlib = new ZLibStream(file, CompressionMode.Decompress);
        zlib.ReadExactly(MemoryMarshal.AsBytes(image.Pixels.AsSpan()));
        return image;
    }
}
