using Nitpick.Editor.Clips;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

public sealed class FrameGridTests
{
    [TestCase(30)]
    [TestCase(60)]
    public void IndexOf_StartAndMiddleOfAFrame_FindsThatFrame(int framesPerSecond)
    {
        var frames = new FrameGrid(framesPerSecond, TimeSpan.FromSeconds(100));

        for (long frame = 0; frame < frames.Count; frame++)
        {
            Assert.That(frames.IndexOf(frames.TimeOf(frame)), Is.EqualTo(frame));

            // Timestamps in files are rounded, a little down or up.
            Assert.That(frames.IndexOf(frames.TimeOf(frame) - TimeSpan.FromTicks(20)), Is.EqualTo(frame));
            Assert.That(frames.SeekTime(frame), Is.GreaterThan(frames.TimeOf(frame)).And.LessThan(frames.TimeOf(frame + 1)));
        }
    }

    [Test]
    public void TimeOf_BoundaryAfterLastFrame_IsTheDurationOfTheClip()
    {
        // The end of the last frame as a file reports it, a few ticks off the exact value.
        var frames = new FrameGrid(60, TimeSpan.FromTicks(10_166_660));

        Assert.That(frames.Count, Is.EqualTo(61));
        Assert.That(frames.TimeOf(61), Is.EqualTo(frames.Duration));
        Assert.That(frames.SeekTime(60), Is.LessThan(frames.Duration));
    }
}
