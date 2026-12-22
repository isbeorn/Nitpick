using System.Buffers.Binary;
using Nitpick.Recording.Clips;
using NUnit.Framework;

namespace Nitpick.Recording.Tests;

public sealed class Mp4EditListTests
{
    private const int Rate = SoundRecorder.SampleRate;

    [Test]
    public void SoundOffset_EncoderDelayInEditList_MovesSoundEarlier()
    {
        long offset = OffsetOf(Movie(EditList((3000, 1024))));

        Assert.That(offset, Is.EqualTo(-1024));
    }

    [Test]
    public void SoundOffset_EmptyEditBeforeSound_MovesSoundLater()
    {
        long offset = OffsetOf(Movie(EditList((500, -1), (2500, 0))));

        Assert.That(offset, Is.EqualTo(Rate / 2));
    }

    [Test]
    public void SoundOffset_NoEditList_IsZero()
    {
        long offset = OffsetOf(Movie([]));

        Assert.That(offset, Is.Zero);
    }

    [Test]
    public void SoundOffset_OtherFormat_IsZero()
    {
        long offset = OffsetOf("RIFF\0\0\0\0WAVEfmt "u8.ToArray());

        Assert.That(offset, Is.Zero);
    }

    private static long OffsetOf(byte[] content)
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file, content);
            return Mp4EditList.SoundOffset(file, Rate);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>A file with a video track, which has an edit list of its own, and a sound track.</summary>
    private static byte[] Movie(byte[] soundEdits) =>
    [
        .. Box("ftyp", new byte[8]),
        .. Box("moov",
        [
            .. Box("mvhd", Header(1000)),
            .. Track("vide", 15360, EditList((3000, 512))),
            .. Track("soun", Rate, soundEdits),
        ]),
    ];

    private static byte[] Track(string handler, int timeScale, byte[] edits)
    {
        var hdlr = new byte[24];
        System.Text.Encoding.ASCII.GetBytes(handler, hdlr.AsSpan(8));
        return Box("trak", [.. edits, .. Box("mdia", [.. Box("mdhd", Header(timeScale)), .. Box("hdlr", hdlr)])]);
    }

    /// <summary>A version 0 movie or media header with its time scale.</summary>
    private static byte[] Header(int timeScale)
    {
        var header = new byte[24];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(12), timeScale);
        return header;
    }

    private static byte[] EditList(params (int Duration, int MediaTime)[] entries)
    {
        var list = new byte[8 + entries.Length * 12];
        BinaryPrimitives.WriteInt32BigEndian(list.AsSpan(4), entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(list.AsSpan(8 + i * 12), entries[i].Duration);
            BinaryPrimitives.WriteInt32BigEndian(list.AsSpan(12 + i * 12), entries[i].MediaTime);
            BinaryPrimitives.WriteInt32BigEndian(list.AsSpan(16 + i * 12), 0x10000);
        }

        return Box("edts", Box("elst", list));
    }

    private static byte[] Box(string type, byte[] content)
    {
        var box = new byte[8 + content.Length];
        BinaryPrimitives.WriteInt32BigEndian(box, box.Length);
        System.Text.Encoding.ASCII.GetBytes(type, box.AsSpan(4));
        content.CopyTo(box, 8);
        return box;
    }
}
