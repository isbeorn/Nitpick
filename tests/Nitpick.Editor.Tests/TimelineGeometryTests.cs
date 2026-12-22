using Nitpick.Editor.Clips;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

public sealed class TimelineGeometryTests
{
    // 10 pixels per frame, from x = 12.
    private static readonly TimelineGeometry Line = new(Width: 1024, HandleWidth: 12, Frames: 100);

    [TestCase(12, 0)]
    [TestCase(21.9, 0)]
    [TestCase(22, 1)]
    [TestCase(-100, 0)]
    [TestCase(5000, 99)]
    public void FrameAt_PointOnOrBesideTheTrack_IsAFrameOfTheClip(double x, long expected) =>
        Assert.That(Line.FrameAt(x), Is.EqualTo(expected));

    [TestCase(16, 0)]
    [TestCase(18, 1)]
    [TestCase(5000, 100)]
    public void BoundaryAt_Point_SnapsToTheNearestBorderBetweenFrames(double x, long expected) =>
        Assert.That(Line.BoundaryAt(x), Is.EqualTo(expected));

    [Test]
    public void StartAtAndEndAt_DraggedPastEachOther_KeepOneFrame()
    {
        Assert.That(Line.StartAt(5000, end: 40), Is.EqualTo(39));
        Assert.That(Line.EndAt(-100, start: 40), Is.EqualTo(41));
    }

    [TestCase(300, "Track")]
    [TestCase(105, "Start")]
    [TestCase(112, "Start")]
    [TestCase(125, "Track")]
    [TestCase(522, "End")]
    [TestCase(540, "Track")]
    public void HitTest_WithATrimmedRange_FindsTheHandlesOutsideIt(double x, string expected) =>
        Assert.That(Line.HitTest(x, start: 10, end: 50).ToString(), Is.EqualTo(expected));

    [TestCase(108, "Start")]
    [TestCase(126, "End")]
    public void HitTest_HandlesCloseTogether_StillReachesBoth(double x, string expected) =>
        Assert.That(Line.HitTest(x, start: 10, end: 11).ToString(), Is.EqualTo(expected));

    [Test]
    public void ThumbnailFrame_LongClip_UsesKeyFrames()
    {
        var line = new TimelineGeometry(Width: 1224, HandleWidth: 12, Frames: 3600);

        Assert.That(line.ThumbnailCount, Is.EqualTo(10));
        for (int i = 0; i < 10; i++)
            Assert.That(line.ThumbnailFrame(i, 10, framesPerSecond: 60), Is.EqualTo(i * 360 + 180));
        Assert.That(line.ThumbnailFrame(0, 7, framesPerSecond: 60) % 60, Is.Zero);
    }

    [Test]
    public void ThumbnailFrame_ClipShorterThanAKeyFrameInterval_UsesDifferentFrames()
    {
        long[] frames = [.. Enumerable.Range(0, 4).Select(i => Line.ThumbnailFrame(i, 4, framesPerSecond: 60))];

        Assert.That(frames, Is.EqualTo(new long[] { 12, 37, 62, 87 }));
    }
}
