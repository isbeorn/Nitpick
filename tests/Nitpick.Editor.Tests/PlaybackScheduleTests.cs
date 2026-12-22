using Nitpick.Editor.Clips;
using Nitpick.Imaging;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

public sealed class PlaybackScheduleTests
{
    // 10 frames per second, so frame n is due at n * 100 ms.
    private static readonly FrameGrid Frames = new(10, TimeSpan.FromSeconds(10));

    [TestCase(10, 10)]
    [TestCase(30, 30)]
    [TestCase(48, 48)]
    [TestCase(49, 10, Description = "The last frame of the range")]
    [TestCase(5, 10, Description = "Before the range")]
    [TestCase(80, 10, Description = "After the range")]
    public void StartFrame_PlaysFromTheCurrentFrameOnlyInsideTheRange(long current, long expected)
    {
        var range = new ClipState(10, 50, new PixelRect(0, 0, 100, 100), Mute: false);

        Assert.That(PlaybackSchedule.StartFrame(current, range), Is.EqualTo(expected));
    }

    [Test]
    public void Next_DecodedFrameNotDueYet_WaitsUntilItIs()
    {
        var step = PlaybackSchedule.Next(TimeSpan.FromMilliseconds(470), Frames, next: 5, end: 50, decoded: true, skipped: 0);

        Assert.That(step, Is.EqualTo((PlaybackAction.Wait, TimeSpan.FromMilliseconds(30))));
    }

    [Test]
    public void Next_DecodedFrameOverdue_ShowsIt()
    {
        var step = PlaybackSchedule.Next(TimeSpan.FromMilliseconds(900), Frames, next: 5, end: 50, decoded: true, skipped: 0);

        Assert.That(step.Action, Is.EqualTo(PlaybackAction.Present));
    }

    [TestCase(599, "Decode", Description = "Frame 5 can still be shown in its time")]
    [TestCase(600, "Skip", Description = "The time of frame 5 is over")]
    public void Next_NothingDecoded_SkipsOnlyFramesWhoseTimeIsOver(int clock, string expected)
    {
        var step = PlaybackSchedule.Next(TimeSpan.FromMilliseconds(clock), Frames, next: 5, end: 50, decoded: false, skipped: 0);

        Assert.That(step.Action.ToString(), Is.EqualTo(expected));
    }

    [Test]
    public void Next_FarBehind_StillShowsAFrameNowAndThen()
    {
        var step = PlaybackSchedule.Next(
            TimeSpan.FromSeconds(9), Frames, next: 5, end: 50, decoded: false, skipped: PlaybackSchedule.MaximumSkips);

        Assert.That(step.Action, Is.EqualTo(PlaybackAction.Decode));
    }

    [Test]
    public void Next_LastFrameOfTheRangeLate_IsNotSkipped()
    {
        var step = PlaybackSchedule.Next(TimeSpan.FromSeconds(9), Frames, next: 49, end: 50, decoded: false, skipped: 0);

        Assert.That(step.Action, Is.EqualTo(PlaybackAction.Decode));
    }

    [Test]
    public void Next_AfterTheLastFrame_StopsOnlyWhenItsTimeIsOver()
    {
        var during = PlaybackSchedule.Next(TimeSpan.FromMilliseconds(4950), Frames, next: 50, end: 50, decoded: false, skipped: 0);
        var after = PlaybackSchedule.Next(TimeSpan.FromSeconds(5), Frames, next: 50, end: 50, decoded: false, skipped: 0);

        Assert.That(during, Is.EqualTo((PlaybackAction.Wait, TimeSpan.FromMilliseconds(50))));
        Assert.That(after.Action, Is.EqualTo(PlaybackAction.Stop));
    }
}
