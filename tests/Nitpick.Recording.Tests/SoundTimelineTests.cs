using NUnit.Framework;

namespace Nitpick.Recording.Tests;

public sealed class SoundTimelineTests
{
    private const int Rate = SoundRecorder.SampleRate;

    private static readonly TimeSpan Start = TimeSpan.FromHours(700);

    [Test]
    public void Read_PacketsWithJitteringTimes_JoinsThemSeamlessly()
    {
        var timeline = new SoundTimeline(1);
        for (int i = 0; i < 100; i++)
            timeline.Add(0, At(i * 10 + (i % 3 - 1) * 3), Constant(480, 0.5f));

        float[] sound = timeline.Read(Start, At(900));

        Assert.That(sound[(20 * Rate / 1000 * 2)..], Is.All.EqualTo(0.5f));
    }

    [Test]
    public void Read_GapBetweenPackets_IsSilentAndKeepsLaterTimes()
    {
        var timeline = new SoundTimeline(1);
        timeline.Add(0, At(0), Constant(480, 0.5f));
        timeline.Add(0, At(500), Constant(480, 0.25f));

        float[] sound = timeline.Read(Start, At(1000));

        Assert.That(sound, Has.Length.EqualTo(Rate * 2));
        Assert.That(sound[..960], Is.All.EqualTo(0.5f));
        Assert.That(sound[960..Rate], Is.All.Zero);
        Assert.That(sound[Rate..(Rate + 960)], Is.All.EqualTo(0.25f));
    }

    [Test]
    public void Read_TwoTracks_AddsAndLimits()
    {
        var timeline = new SoundTimeline(2);
        timeline.Add(0, At(0), Constant(960, 0.75f));
        timeline.Add(1, At(10), Constant(480, 0.75f));

        float[] sound = timeline.Read(Start, At(20));

        Assert.That(sound[..960], Is.All.EqualTo(0.75f));
        Assert.That(sound[960..], Is.All.EqualTo(1f));
    }

    [Test]
    public void Read_ManyUnevenCalls_ReturnsExactTotal()
    {
        var timeline = new SoundTimeline(1);
        long total = 0;
        for (double ms = 0; ms <= 60000; ms += 16.6667)
            total += timeline.Read(Start, At(ms)).Length;
        total += timeline.Read(Start, At(60000)).Length;

        Assert.That(total, Is.EqualTo(60L * Rate * 2));
    }

    private static TimeSpan At(double milliseconds) => Start + TimeSpan.FromMilliseconds(milliseconds);

    private static float[] Constant(int frames, float value) => [.. Enumerable.Repeat(value, frames * SoundRecorder.Channels)];
}
