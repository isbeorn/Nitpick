using Nitpick.Recording.Clips;
using NUnit.Framework;

namespace Nitpick.Recording.Tests;

public sealed class PlaybackClockTests
{
    [Test]
    public void Read_DeviceNotStarted_StaysAtZero()
    {
        var clock = new PlaybackClock();
        clock.Update(TimeSpan.Zero, At(0), limit: At(100));

        Assert.That(clock.Read(At(30)), Is.EqualTo(TimeSpan.Zero));
    }

    [Test]
    public void Read_BetweenReadings_AdvancesUpToWhatTheDeviceWasGiven()
    {
        var clock = new PlaybackClock();
        clock.Update(At(50), At(1000), limit: At(100));

        Assert.That(clock.Read(At(1004)), Is.EqualTo(At(54)));
        Assert.That(clock.Read(At(1200)), Is.EqualTo(At(100)));
    }

    [Test]
    public void Read_ReadingBehindTheInterpolation_DoesNotGoBack()
    {
        var clock = new PlaybackClock();
        clock.Update(At(50), At(1000), limit: At(200));
        clock.Read(At(1010));
        clock.Update(At(58), At(1010), limit: At(200));

        Assert.That(clock.Read(At(1010)), Is.EqualTo(At(60)));
    }

    [Test]
    public void RunFreely_DeviceLost_ContinuesInRealTime()
    {
        var clock = new PlaybackClock();
        clock.Update(At(50), At(1000), limit: At(60));

        clock.RunFreely(At(1005));

        Assert.That(clock.Read(At(2005)), Is.EqualTo(At(1055)));
    }

    private static TimeSpan At(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
