using System.Buffers.Binary;

namespace Nitpick.Recording.Clips;

/// <summary>
/// Reads where the sound of an MP4 file starts on the movie's timeline. Its edit list says so, which Media Foundation
/// ignores: without it the sound of files from other encoders is late by the delay of the AAC encoder.
/// </summary>
internal static class Mp4EditList
{
    private const int HeaderSize = 8;

    /// <summary>
    /// Samples to add to the time Media Foundation reports for the first audio track. 0 for files without an edit list,
    /// such as the recordings, and for files that are not MP4.
    /// </summary>
    internal static long SoundOffset(string file, int sampleRate)
    {
        using FileStream stream = File.OpenRead(file);
        ReadOnlySpan<byte> movie = ReadMovieBox(stream);

        uint movieScale = 0;
        ReadOnlySpan<byte> sound = default;
        while (TryReadBox(ref movie, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> content))
        {
            if (type.SequenceEqual("mvhd"u8))
                movieScale = TimeScale(content);
            else if (type.SequenceEqual("trak"u8) && sound.IsEmpty && IsSound(content))
                sound = content;
        }

        uint mediaScale = TimeScale(Find(Find(sound, "mdia"u8), "mdhd"u8));
        ReadOnlySpan<byte> list = Find(Find(sound, "edts"u8), "elst"u8);
        if (list.Length < 8 || movieScale == 0 || mediaScale == 0)
            return 0;

        bool wide = list[0] == 1;
        int entrySize = wide ? 20 : 12;
        uint count = BinaryPrimitives.ReadUInt32BigEndian(list[4..]);
        ulong empty = 0;
        for (ReadOnlySpan<byte> entry = list[8..]; count > 0 && entry.Length >= entrySize; entry = entry[entrySize..], count--)
        {
            ulong duration = wide ? BinaryPrimitives.ReadUInt64BigEndian(entry) : BinaryPrimitives.ReadUInt32BigEndian(entry);
            long mediaTime = wide
                ? BinaryPrimitives.ReadInt64BigEndian(entry[8..])
                : BinaryPrimitives.ReadInt32BigEndian(entry[4..]);

            // -1 marks an empty edit, which delays everything after it.
            if (mediaTime == -1)
                empty += duration;
            else
                return Scale(empty, sampleRate, movieScale) - Scale((ulong)mediaTime, sampleRate, mediaScale);
        }

        return 0;

        static long Scale(ulong time, int rate, uint scale) => (long)Math.Round((double)time * rate / scale);
    }

    /// <summary>The content of the top-level movie box, empty if there is none.</summary>
    private static byte[] ReadMovieBox(Stream stream)
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        for (long position = 0; position + HeaderSize <= stream.Length;)
        {
            stream.Position = position;
            stream.ReadExactly(header);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            bool isMovie = header[4..].SequenceEqual("moov"u8);
            int headerSize = HeaderSize;
            if (size == 1 && position + 2 * HeaderSize <= stream.Length)
            {
                stream.ReadExactly(header);
                size = BinaryPrimitives.ReadInt64BigEndian(header);
                headerSize += HeaderSize;
            }
            else if (size == 0)
            {
                size = stream.Length - position;
            }

            if (size < headerSize || size > stream.Length - position)
                break;

            if (isMovie)
            {
                var content = new byte[size - headerSize];
                stream.ReadExactly(content);
                return content;
            }

            position += size;
        }

        return [];
    }

    /// <summary>Takes the first box off a sequence of boxes. Boxes inside a movie box never need 64-bit sizes.</summary>
    private static bool TryReadBox(scoped ref ReadOnlySpan<byte> boxes, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> content)
    {
        type = content = default;
        if (boxes.Length < HeaderSize)
            return false;

        uint size = BinaryPrimitives.ReadUInt32BigEndian(boxes);
        if (size < HeaderSize || size > boxes.Length)
            return false;

        type = boxes[4..HeaderSize];
        content = boxes[HeaderSize..(int)size];
        boxes = boxes[(int)size..];
        return true;
    }

    private static ReadOnlySpan<byte> Find(ReadOnlySpan<byte> boxes, ReadOnlySpan<byte> wanted)
    {
        while (TryReadBox(ref boxes, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> content))
        {
            if (type.SequenceEqual(wanted))
                return content;
        }

        return default;
    }

    private static bool IsSound(ReadOnlySpan<byte> track)
    {
        ReadOnlySpan<byte> handler = Find(Find(track, "mdia"u8), "hdlr"u8);
        return handler.Length >= 12 && handler[8..12].SequenceEqual("soun"u8);
    }

    /// <summary>Units per second of a movie or media header box. Both have the same layout up to it.</summary>
    private static uint TimeScale(ReadOnlySpan<byte> header)
    {
        int offset = !header.IsEmpty && header[0] == 1 ? 20 : 12;
        return header.Length >= offset + 4 ? BinaryPrimitives.ReadUInt32BigEndian(header[offset..]) : 0;
    }
}
