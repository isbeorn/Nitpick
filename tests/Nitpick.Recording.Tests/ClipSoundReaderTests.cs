using Nitpick.Recording.Clips;
using NUnit.Framework;

namespace Nitpick.Recording.Tests;

public sealed class ClipSoundReaderTests
{
    private const int Rate = SoundRecorder.SampleRate;
    private const int Frames = Rate * 2;

    /// <summary>Clicks of the recording, in samples.</summary>
    private static readonly int[] Clicks = [1000, 48000, 70001];

    private string _folder = "";
    private string _clicks = "";
    private string _noise = "";
    private string _ramp = "";

    [OneTimeSetUp]
    public void WriteFiles()
    {
        _folder = Directory.CreateTempSubdirectory("nitpick-sound-").FullName;
        _clicks = Path.Combine(_folder, "clicks.mp4");
        _noise = Path.Combine(_folder, "noise.mp4");
        _ramp = Path.Combine(_folder, "ramp.wav");

        var clicks = new float[Frames * 2];
        foreach (int click in Clicks)
            clicks[click * 2] = clicks[click * 2 + 1] = 0.9f;
        SoundTestFiles.WriteRecording(_clicks, clicks, seconds: 2);

        var random = new Random(1);
        var noise = new float[Frames * 2];
        for (int i = 0; i < noise.Length; i++)
            noise[i] = (random.NextSingle() - 0.5f) * 0.5f;
        SoundTestFiles.WriteRecording(_noise, noise, seconds: 2);

        var ramp = new float[Frames * 2];
        for (int i = 0; i < Frames; i++)
            (ramp[2 * i], ramp[2 * i + 1]) = (Ramp(i), -Ramp(i));
        SoundTestFiles.WriteWave(_ramp, Rate, 2, ramp);
    }

    [OneTimeTearDown]
    public void DeleteFiles() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void Read_Recording_HasClicksAtTheirTimes()
    {
        using var reader = new ClipSoundReader(_clicks);

        float[] sound = ReadToEnd(reader);

        foreach (int click in Clicks)
            Assert.That(Loudest(sound, click - 2000, click + 2000), Is.EqualTo(click));
    }

    [TestCase(1)]
    [TestCase(1023)]
    [TestCase(47999)]
    [TestCase(70001)]
    [TestCase(95000)]
    public void Seek_Recording_ReturnsTheSameSamplesAsPlayingThrough(int sample)
    {
        using var reader = new ClipSoundReader(_noise);
        float[] all = ReadToEnd(reader);

        reader.Seek(TimeOf(sample));
        float[] part = ReadSome(reader, 3000);

        Assert.That(part, Is.EqualTo(all.AsSpan(sample * 2, part.Length).ToArray()).AsCollection);
        Assert.That(part, Has.Length.EqualTo(Math.Min(6000, all.Length - sample * 2)));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(12345)]
    [TestCase(95999)]
    public void Seek_Wave_StartsAtExactlyThatSample(int sample)
    {
        using var reader = new ClipSoundReader(_ramp);

        reader.Seek(TimeOf(sample));
        float[] rest = ReadToEnd(reader);

        Assert.That(rest, Has.Length.EqualTo((Frames - sample) * 2));
        Assert.That((rest[0], rest[1]), Is.EqualTo((Ramp(sample), -Ramp(sample))));
    }

    [Test]
    public void Read_PastTheEnd_ReturnsNothingUntilSeekingBack()
    {
        using var reader = new ClipSoundReader(_noise);
        var buffer = new float[64];

        ReadToEnd(reader);
        int atEnd = reader.Read(buffer);
        reader.Seek(TimeSpan.FromSeconds(60));
        int afterEnd = reader.Read(buffer);
        reader.Seek(TimeSpan.FromSeconds(1));
        int back = reader.Read(buffer);

        Assert.That((atEnd, afterEnd, back), Is.EqualTo((0, 0, 64)));
    }

    [Test]
    public void Read_Mono44100_GivesStereo48000WithoutShiftingTheSound()
    {
        const int InputRate = 44100;
        string file = Path.Combine(_folder, "mono.wav");
        var input = new float[InputRate];
        for (int i = 0; i < input.Length; i++)
            input[i] = 0.5f * MathF.Sin(2 * MathF.PI * 1000 * i / InputRate);
        SoundTestFiles.WriteWave(file, InputRate, 1, input);
        using var reader = new ClipSoundReader(file);

        float[] sound = ReadToEnd(reader);
        reader.Seek(TimeOf(30001));
        float[] part = ReadSome(reader, 2000);

        Assert.That(sound, Has.Length.EqualTo(Rate * 2));
        for (int i = 100; i < Rate - 100; i++)
        {
            float expected = 0.5f * MathF.Sin(2 * MathF.PI * 1000 * i / Rate);
            Assert.That(sound[2 * i], Is.EqualTo(expected).Within(0.001f), $"sample {i}");
            Assert.That(sound[2 * i + 1], Is.EqualTo(sound[2 * i]), $"sample {i}");
        }

        Assert.That(part, Is.EqualTo(sound.AsSpan(30001 * 2, part.Length).ToArray()).AsCollection);
    }

    [Test]
    public void Constructor_RecordingWithoutSound_ThrowsInvalidOperationException()
    {
        string file = Path.Combine(_folder, "silent.mp4");
        SoundTestFiles.WriteRecording(file, sound: null, seconds: 0.2);

        Assert.That(() => new ClipSoundReader(file), Throws.InvalidOperationException);
    }

    private static float Ramp(int sample) => sample / (float)(1 << 20);

    private static TimeSpan TimeOf(int sample) => TimeSpan.FromTicks(sample * TimeSpan.TicksPerSecond / Rate);

    private static float[] ReadToEnd(ClipSoundReader reader)
    {
        var all = new List<float>();
        var buffer = new float[4000];
        while (reader.Read(buffer) is int count and > 0)
            all.AddRange(buffer.AsSpan(0, count));
        return [.. all];
    }

    /// <summary>Reads up to the given number of samples.</summary>
    private static float[] ReadSome(ClipSoundReader reader, int frames)
    {
        var buffer = new float[frames * 2];
        int filled = 0;
        while (filled < buffer.Length && reader.Read(buffer.AsSpan(filled)) is int count and > 0)
            filled += count;
        return buffer[..filled];
    }

    private static int Loudest(float[] sound, int from, int to)
    {
        int loudest = from = Math.Max(from, 0);
        for (int i = from; i < Math.Min(to, sound.Length / 2); i++)
        {
            if (Math.Abs(sound[2 * i]) > Math.Abs(sound[2 * loudest]))
                loudest = i;
        }

        return loudest;
    }
}
