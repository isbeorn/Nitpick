using NUnit.Framework;

namespace Nitpick.Recording.Tests;

public sealed class FramePacerTests
{
    [TestCase(60.0, 60)]
    [TestCase(59.95, 60)]
    [TestCase(60.05, 60)]
    [TestCase(30.02, 30)]
    public void Judge_ScreenAsFastAsVideo_UsesEveryFrameExceptWhenRatesDrift(double screenRate, int videoRate)
    {
        const int seconds = 100;
        List<int?> used = Simulate(screenRate, videoRate, seconds, jitterMs: 2);

        // The rates drift apart by a few frames in total. Each of those may cost one repeated or skipped frame.
        int drift = (int)Math.Ceiling(Math.Abs(screenRate - videoRate) * seconds) + 1;
        Assert.That(IrregularSteps(used, 1), Is.LessThanOrEqualTo(drift * 2));
    }

    [TestCase(120, 60, 2)]
    [TestCase(119.9, 60, 2)]
    [TestCase(60, 30, 2)]
    [TestCase(240, 60, 4)]
    public void Judge_FasterScreen_SamplesEvenly(double screenRate, int videoRate, int expectedStep)
    {
        const int seconds = 100;
        List<int?> used = Simulate(screenRate, videoRate, seconds, jitterMs: 1);

        double drift = Math.Abs(screenRate - videoRate * expectedStep) * seconds;
        Assert.That(IrregularSteps(used, expectedStep), Is.LessThanOrEqualTo((drift + 1) * 2));
    }

    [Test]
    public void Judge_SlowerScreen_RepeatsEvenly()
    {
        List<int?> used = Simulate(30, 60, 10, jitterMs: 2);

        Assert.That(used.Count(u => u is null), Is.EqualTo(used.Count / 2).Within(2));
        Assert.That(used.OfType<int>(), Is.Ordered.Ascending.And.Unique);
    }

    [Test]
    public void Judge_FrameAfterLongStill_IsPlacedAtItsTime()
    {
        var pacer = new FramePacer(60, TimeSpan.Zero);
        TimeSpan change = TimeSpan.FromSeconds(5);
        while (pacer.Judge(change) == FrameUse.Later)
            pacer.Advance(null);

        Assert.That(pacer.Judge(change), Is.EqualTo(FrameUse.Now));
        Assert.That(pacer.Next, Is.EqualTo(300).Within(1));
    }

    [Test]
    public void Judge_FrameSoonAfterUsedOne_IsSpareOnlyInsideItsPlace()
    {
        var pacer = new FramePacer(100, TimeSpan.Zero);
        pacer.Advance(TimeSpan.Zero);

        Assert.That(pacer.Judge(TimeSpan.FromMilliseconds(3)), Is.EqualTo(FrameUse.Skip));
        Assert.That(pacer.Judge(TimeSpan.FromMilliseconds(6)), Is.EqualTo(FrameUse.Spare));
        Assert.That(pacer.Judge(TimeSpan.FromMilliseconds(9)), Is.EqualTo(FrameUse.Now));
        Assert.That(pacer.Judge(TimeSpan.FromMilliseconds(17)), Is.EqualTo(FrameUse.Later));
    }

    /// <summary>Returns for each video frame which screen frame it shows, or null for a repetition.</summary>
    private static List<int?> Simulate(double screenRate, int videoRate, int seconds, double jitterMs)
    {
        var random = new Random(1);
        List<TimeSpan> times = [.. Enumerable.Range(0, (int)(screenRate * seconds))
            .Select(i => TimeSpan.FromSeconds(i / screenRate) + TimeSpan.FromMilliseconds((random.NextDouble() - 0.5) * jitterMs))];
        var pacer = new FramePacer(videoRate, TimeSpan.Zero);
        var used = new List<int?>();
        int? spare = null;
        for (int i = 0; i < times.Count; i++)
        {
            while (pacer.Judge(times[i]) == FrameUse.Later)
                Fill(spare);

            switch (pacer.Judge(times[i]))
            {
                case FrameUse.Now:
                    Fill(i);
                    break;
                case FrameUse.Spare:
                    spare = i;
                    break;
            }
        }

        return used;

        void Fill(int? frame)
        {
            used.Add(frame);
            pacer.Advance(frame is { } index ? times[index] : null);
            spare = null;
        }
    }

    private static int IrregularSteps(List<int?> used, int expectedStep) =>
        used.Zip(used.Skip(1)).Count(pair => pair.Second - pair.First != expectedStep);
}
