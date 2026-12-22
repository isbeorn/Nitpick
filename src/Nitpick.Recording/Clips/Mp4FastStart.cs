using System.Buffers.Binary;
using System.Text;

namespace Nitpick.Recording.Clips;

/// <summary>
/// Moves the index of an MP4 file in front of the pictures, so that players and Discord can show it while they are still
/// receiving it. The sink writer's own option for this leaves wrong positions in the index.
/// </summary>
internal static class Mp4FastStart
{
    private const int HeaderSize = 8;
    private const int BlockSize = 1 << 20;

    /// <summary>Rewrites the file in place. Does nothing if the index is in front already.</summary>
    internal static void Apply(string file, CancellationToken cancellation)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None, bufferSize: 1);
        (long pictures, long index, int length) = Find(stream);
        if (index < pictures)
            return;

        var moov = new byte[length];
        stream.Position = index;
        stream.ReadExactly(moov);

        // Everything between the two places moves back by the size of the index.
        if (!Shift(moov.AsSpan(HeaderSize), pictures, index, length))
            return;

        var block = new byte[BlockSize];
        for (long end = index; end > pictures;)
        {
            cancellation.ThrowIfCancellationRequested();
            int count = (int)Math.Min(BlockSize, end - pictures);
            end -= count;
            stream.Position = end;
            stream.ReadExactly(block, 0, count);
            stream.Position = end + length;
            stream.Write(block, 0, count);
        }

        stream.Position = pictures;
        stream.Write(moov);
    }

    /// <summary>Returns where the pictures and the index start, and the length of the index.</summary>
    private static (long Pictures, long Index, int Length) Find(FileStream stream)
    {
        long? pictures = null;
        (long Start, int Length)? index = null;
        Span<byte> header = stackalloc byte[16];
        for (long position = 0; position + HeaderSize <= stream.Length;)
        {
            stream.Position = position;
            stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            if (size == 1)
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(header[HeaderSize..]);
            if (size < HeaderSize)
                break;

            switch (Encoding.ASCII.GetString(header[4..8]))
            {
                case "mdat":
                    pictures ??= position;
                    break;
                case "moov":
                    index = (position, checked((int)size));
                    break;
            }

            position += size;
        }

        return pictures is { } start && index is { } found
            ? (start, found.Start, found.Length)
            : throw new InvalidDataException("The exported file is incomplete.");
    }

    /// <summary>
    /// Adds <paramref name="distance"/> to the chunk positions within [<paramref name="from"/>, <paramref name="until"/>).
    /// Returns false if a position no longer fits its field, which only happens near 4 GB.
    /// </summary>
    private static bool Shift(Span<byte> boxes, long from, long until, int distance)
    {
        while (boxes.Length >= HeaderSize)
        {
            int size = checked((int)BinaryPrimitives.ReadUInt32BigEndian(boxes));
            if (size < HeaderSize || size > boxes.Length)
                throw new InvalidDataException("The exported file has a damaged index.");

            Span<byte> content = boxes[HeaderSize..size];
            string type = Encoding.ASCII.GetString(boxes[4..8]);
            if (type is "trak" or "mdia" or "minf" or "stbl")
            {
                if (!Shift(content, from, until, distance))
                    return false;
            }
            else if (type is "stco" or "co64")
            {
                // Version and flags, then the number of positions.
                int count = checked((int)BinaryPrimitives.ReadUInt32BigEndian(content[4..]));
                Span<byte> entries = content[8..];
                int width = type == "stco" ? 4 : 8;
                for (int i = 0; i < count; i++)
                {
                    Span<byte> entry = entries.Slice(i * width, width);
                    long position = width == 4
                        ? BinaryPrimitives.ReadUInt32BigEndian(entry)
                        : (long)BinaryPrimitives.ReadUInt64BigEndian(entry);
                    if (position < from || position >= until)
                        continue;

                    position += distance;
                    if (width == 8)
                        BinaryPrimitives.WriteUInt64BigEndian(entry, (ulong)position);
                    else if (position <= uint.MaxValue)
                        BinaryPrimitives.WriteUInt32BigEndian(entry, (uint)position);
                    else
                        return false;
                }
            }

            boxes = boxes[size..];
        }

        return true;
    }
}
