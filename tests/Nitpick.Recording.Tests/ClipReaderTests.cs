using System.Diagnostics;
using Nitpick.Imaging;
using Nitpick.Recording.Clips;
using NUnit.Framework;
using Vortice.Direct3D11;

namespace Nitpick.Recording.Tests;

public sealed class ClipReaderTests
{
    private const int Frames = 150;

    private TestClip _clips = null!;
    private string _numbered = null!;

    [OneTimeSetUp]
    public void WriteClip()
    {
        _ = Gpu.Device;
        _clips = new TestClip();
        _numbered = _clips.Write("numbered.mp4", Frames, TestClip.PaintNumber);
    }

    [OneTimeTearDown]
    public void Delete() => _clips?.Dispose();

    [Test]
    public void Info_Recording_DescribesIt()
    {
        using var reader = new ClipReader(Gpu.Device, _numbered, TestClip.White);

        Assert.That(reader.Info.Width, Is.EqualTo(TestClip.Width));
        Assert.That(reader.Info.Height, Is.EqualTo(TestClip.Height));
        Assert.That(reader.Info.FramesPerSecond, Is.EqualTo(60));
        Assert.That(reader.Info.Duration.TotalSeconds, Is.EqualTo(Frames / 60.0).Within(0.001));
        Assert.That(reader.Info.IsHdr, Is.False);
        Assert.That(reader.Info.HasSound, Is.False);
    }

    // Heights and widths no codec can store without rounding up, like 1080 rows.
    [TestCase(VideoCodec.Hevc)]
    [TestCase(VideoCodec.H264)]
    [TestCase(VideoCodec.Av1)]
    public void ReadFrame_SizeTheCodecRoundsUp_HasTheShownSizeAndContent(VideoCodec codec)
    {
        string source = _clips.Write($"odd-{codec}.mp4", 2, (_, image) =>
        {
            TestClip.Fill(image, new PixelRect(0, 0, image.Width, image.Height), 0, 0, 0);
            TestClip.Fill(image, new PixelRect(image.Width - 16, image.Height - 16, 16, 16), 1, 1, 1);
        }, width: 330, height: 202);
        string file = _clips.File($"odd-export-{codec}.mp4");
        ClipExporter.ExportAsync(
            source, file, TestClip.White, new ClipEdit(default, TimeOf(2), new PixelRect(0, 0, 330, 202), false, ToneCurve.Balanced),
            new ExportPreset { Codec = codec }, null, default).GetAwaiter().GetResult();

        foreach (string clip in new[] { source, file })
        {
            using var reader = new ClipReader(Gpu.Device, clip, TestClip.White);
            Assert.That((reader.Info.Width, reader.Info.Height), Is.EqualTo((330, 202)), clip);
            using ID3D11Texture2D picture = Gpu.CreatePicture(330, 202);
            Assert.That(reader.ReadFrame(picture, out _), Is.True);
            Half[] pixels = Gpu.Download(picture);
            Assert.That((float)pixels[(201 * 330 + 329) * 4], Is.GreaterThan(0.8f), clip);
            Assert.That((float)pixels[(180 * 330 + 310) * 4], Is.LessThan(0.1f), clip);
        }
    }

    // 330 by 202 pixels do not divide evenly by 3 or 4, so the last pixels stand for incomplete blocks.
    [TestCase(2, false)]
    [TestCase(3, false)]
    [TestCase(4, true)]
    public void ReadFrame_Reduced_AveragesTheFullPicture(int reduction, bool hdr)
    {
        string file = _clips.Write($"reduced-{reduction}.mp4", 1, (_, image) =>
        {
            TestClip.Fill(image, new PixelRect(0, 0, image.Width, image.Height), 0.1f, 0.2f, 0.3f);
            TestClip.Fill(image, new PixelRect(101, 51, 97, 73), 1, 0.5f, 0);
            TestClip.Fill(image, new PixelRect(image.Width - 31, image.Height - 31, 31, 31), 1, 1, 1);
        }, hdr, width: 330, height: 202);
        using var reader = new ClipReader(Gpu.Device, file, TestClip.White);
        using ID3D11Texture2D full = Gpu.CreatePicture(330, 202);
        (int width, int height) = reader.Info.SizeAt(reduction);
        using ID3D11Texture2D reduced = Gpu.CreatePicture(width, height);
        Assert.That(reader.ReadFrame(full, out _), Is.True);
        reader.Seek(default);
        Assert.That(reader.ReadFrame(reduced, out _, reduction), Is.True);

        Half[] expected = Gpu.Download(full);
        Half[] actual = Gpu.Download(reduced);
        float largestError = 0;
        for (int i = 0; i < actual.Length; i++)
        {
            (int x, int y, int channel) = (i / 4 % width, i / 4 / width, i % 4);
            float sum = 0;
            for (int block = 0; block < reduction * reduction; block++)
            {
                int column = Math.Min(x * reduction + block % reduction, 329);
                int row = Math.Min(y * reduction + block / reduction, 201);
                sum += (float)expected[(row * 330 + column) * 4 + channel];
            }

            largestError = Math.Max(largestError, Math.Abs(sum / (reduction * reduction) - (float)actual[i]));
        }

        Assert.That(largestError, Is.LessThan(0.002f));
    }

    [Test]
    public void ReadFrame_FromStart_ReturnsEveryFrameOnce()
    {
        using var reader = new ClipReader(Gpu.Device, _numbered, TestClip.White);
        List<int> numbers = [];
        while (TestClip.ReadNumber(reader, out _) is { } number)
            numbers.Add(number);

        Assert.That(numbers, Is.EqualTo(Enumerable.Range(0, Frames)));
    }

    [Test]
    public void Seek_InAnyOrder_ContinuesWithExactlyThatFrame()
    {
        using var reader = new ClipReader(Gpu.Device, _numbered, TestClip.White);

        // Far jumps, steps forward and back, the same frame twice and frames around key frames.
        foreach (int wanted in new[] { 100, 101, 103, 103, 102, 29, 30, 31, 0, 149, 75, 76, 60, 59, 1 })
        {
            reader.Seek(TimeOf(wanted));
            Assert.That(TestClip.ReadNumber(reader, out TimeSpan time), Is.EqualTo(wanted));
            Assert.That(time.TotalSeconds, Is.EqualTo(wanted / 60.0).Within(0.001));
            Assert.That(TestClip.ReadNumber(reader, out _), Is.EqualTo(wanted == Frames - 1 ? null : wanted + 1));
        }
    }

    [Test]
    public void Seek_BetweenFrames_ShowsTheEarlierOne()
    {
        using var reader = new ClipReader(Gpu.Device, _numbered, TestClip.White);

        reader.Seek(TimeSpan.FromSeconds(40.9 / 60));
        Assert.That(TestClip.ReadNumber(reader, out _), Is.EqualTo(40));
    }

    [Test]
    public void Seek_PastTheEnd_ShowsTheLastFrame()
    {
        using var reader = new ClipReader(Gpu.Device, _numbered, TestClip.White);

        reader.Seek(TimeSpan.FromSeconds(30));
        Assert.That(TestClip.ReadNumber(reader, out _), Is.EqualTo(Frames - 1));
        Assert.That(TestClip.ReadNumber(reader, out _), Is.Null);
    }

    [Test]
    public void SkipFrame_AfterSeek_MovesOneFrame()
    {
        using var reader = new ClipReader(Gpu.Device, _numbered, TestClip.White);

        reader.Seek(TimeOf(20));
        Assert.That(reader.SkipFrame(out TimeSpan skipped), Is.True);
        Assert.That(skipped.TotalSeconds, Is.EqualTo(20 / 60.0).Within(0.001));
        Assert.That(TestClip.ReadNumber(reader, out _), Is.EqualTo(21));
    }

    [Test]
    public void ReadFrame_SdrRecording_ReturnsTheRecordedColors()
    {
        // All in the sRGB gamut and within SDR.
        (float R, float G, float B)[] colors =
            [(0, 0, 0), (1, 1, 1), (0.2f, 0.2f, 0.2f), (1, 0, 0), (0, 1, 0), (0, 0, 1), (0.5f, 0.1f, 0.8f), (0.002f, 0.004f, 0.003f)];

        AssertRoundTrip(_clips.Write("sdr.mp4", 2, (_, image) => PaintPatches(image, colors)), colors, (expected, actual) =>
        {
            float error = MathF.Abs(ColorMath.EncodeSrgb(Math.Clamp(actual, 0, 1)) - ColorMath.EncodeSrgb(expected)) * 255;
            Assert.That(error, Is.LessThanOrEqualTo(2), $"{actual} instead of {expected}");
        });
    }

    [Test]
    public void ReadFrame_HdrRecording_ReturnsTheRecordedColors()
    {
        // Including highlights up to 1500 nits and a color outside sRGB.
        (float R, float G, float B)[] colors =
            [(0, 0, 0), (1, 1, 1), (0.25f, 0.25f, 0.25f), (7.5f, 7.5f, 7.5f), (3, 0.5f, 0.2f), (-0.1f, 0.8f, 0.1f), (0, 0, 2), (0.01f, 0.01f, 0.01f)];
        string file = _clips.Write("hdr.mp4", 2, (_, image) => PaintPatches(image, colors), hdr: true);
        using (var reader = new ClipReader(Gpu.Device, file, TestClip.White))
            Assert.That(reader.Info.IsHdr, Is.True);

        // Compared as PQ values of the BT.2020 channels, which is what the file stores.
        AssertRoundTrip(file, colors, null, (expected, actual) =>
        {
            Assert.That(Pq(actual).R, Is.EqualTo(Pq(expected).R).Within(0.006), $"{actual} instead of {expected}");
            Assert.That(Pq(actual).G, Is.EqualTo(Pq(expected).G).Within(0.006), $"{actual} instead of {expected}");
            Assert.That(Pq(actual).B, Is.EqualTo(Pq(expected).B).Within(0.006), $"{actual} instead of {expected}");
        });

        static (double R, double G, double B) Pq((float R, float G, float B) color)
        {
            (float r, float g, float b) = ColorMath.Bt709ToBt2020(color.R, color.G, color.B);
            return (ColorMath.EncodePq(r * TestClip.White), ColorMath.EncodePq(g * TestClip.White), ColorMath.EncodePq(b * TestClip.White));
        }
    }

    [Test]
    public void FindPeak_HighlightInPartOfTheRange_IsFound()
    {
        // A highlight of 4 times SDR white from the second second on.
        string file = _clips.Write("peak.mp4", 240, (frame, image) =>
        {
            TestClip.Fill(image, new PixelRect(0, 0, image.Width, image.Height), 0.5f, 0.5f, 0.5f);
            if (frame >= 120)
                TestClip.Fill(image, new PixelRect(64, 64, 64, 64), 4, 4, 4);
        }, hdr: true);
        using var reader = new ClipReader(Gpu.Device, file, TestClip.White);

        Assert.That(reader.FindPeak(TimeSpan.Zero, TimeSpan.FromSeconds(4), default), Is.EqualTo(4).Within(0.1));
        Assert.That(reader.FindPeak(TimeSpan.Zero, TimeSpan.FromSeconds(1.5), default), Is.EqualTo(1));
        Assert.That(reader.FindPeak(TimeSpan.FromSeconds(2.5), TimeSpan.FromSeconds(3), default), Is.EqualTo(4).Within(0.1));
    }

    [Test]
    public void ReadFrame_H264File_IsDecoded()
    {
        string file = _clips.File("h264.mp4");
        ClipExporter.ExportAsync(
            _numbered, file, TestClip.White,
            new ClipEdit(TimeSpan.Zero, TimeOf(Frames), new PixelRect(0, 0, TestClip.Width, TestClip.Height), false, ToneCurve.Balanced),
            new ExportPreset { Codec = VideoCodec.H264 }, null, default).GetAwaiter().GetResult();
        using var reader = new ClipReader(Gpu.Device, file, TestClip.White);

        foreach (int wanted in new[] { 0, 77, 140, 12 })
        {
            reader.Seek(TimeOf(wanted));
            Assert.That(TestClip.ReadNumber(reader, out _), Is.EqualTo(wanted));
        }
    }

    private static TimeSpan TimeOf(int frame) => TimeSpan.FromTicks(frame * TimeSpan.TicksPerSecond / 60);

    /// <summary>Paints up to eight patches of 80 by 96 pixels.</summary>
    private static void PaintPatches(LinearImage image, (float R, float G, float B)[] colors)
    {
        for (int i = 0; i < colors.Length; i++)
            TestClip.Fill(image, new PixelRect(i % 4 * 80, i / 4 * 96, 80, 96), colors[i].R, colors[i].G, colors[i].B);
    }

    private static void AssertRoundTrip(
        string file,
        (float R, float G, float B)[] colors,
        Action<float, float>? channel,
        Action<(float R, float G, float B), (float R, float G, float B)>? color = null)
    {
        using var reader = new ClipReader(Gpu.Device, file, TestClip.White);
        using ID3D11Texture2D picture = Gpu.CreatePicture(TestClip.Width, TestClip.Height);
        Assert.That(reader.ReadFrame(picture, out _), Is.True);
        Half[] pixels = Gpu.Download(picture);
        Assert.Multiple(() =>
        {
            for (int i = 0; i < colors.Length; i++)
            {
                int at = ((i / 4 * 96 + 48) * TestClip.Width + i % 4 * 80 + 40) * 4;
                var actual = ((float)pixels[at], (float)pixels[at + 1], (float)pixels[at + 2]);
                channel?.Invoke(colors[i].R, actual.Item1);
                channel?.Invoke(colors[i].G, actual.Item2);
                channel?.Invoke(colors[i].B, actual.Item3);
                color?.Invoke(colors[i], actual);
            }
        });
    }
}
