using Nitpick.Capture;
using Nitpick.Imaging;
using NUnit.Framework;

namespace Nitpick.Recording.Tests;

public sealed class RecordingAreaTests
{
    private static readonly PixelRect Left = new(0, 0, 3840, 2160);
    private static readonly PixelRect Right = new(3840, -1672, 2160, 3840);

    [Test]
    public void Fit_WholeMonitor_IsUnchanged()
    {
        Assert.That(RecordingArea.Fit(Right, Right), Is.EqualTo(Right));
    }

    [Test]
    public void Fit_OddSizeAcrossMonitors_IsCutToMonitorAndEven()
    {
        PixelRect fitted = RecordingArea.Fit(new PixelRect(3001, 101, 1500, 777), Left);

        Assert.That(fitted, Is.EqualTo(new PixelRect(3001, 101, 838, 776)));
    }

    [TestCase(1000, 1000)]
    [TestCase(0, 0)]
    [TestCase(3830, 2150)]
    public void Fit_TinyArea_GrowsAroundItInsideMonitor(int x, int y)
    {
        var tiny = new PixelRect(x, y, 10, 10);

        PixelRect fitted = RecordingArea.Fit(tiny, Left);

        Assert.That((fitted.Width, fitted.Height), Is.EqualTo((192, 128)));
        Assert.That(fitted.Intersect(Left), Is.EqualTo(fitted));
        Assert.That(fitted.Intersect(tiny), Is.EqualTo(tiny));
    }

    [Test]
    public void ChooseMonitor_AreaAcrossTwo_TakesTheOneShowingMore()
    {
        MonitorInfo left = CreateMonitor(Left);
        MonitorInfo right = CreateMonitor(Right);

        Assert.That(RecordingArea.ChooseMonitor([left, right], new PixelRect(3700, 0, 500, 500)), Is.SameAs(right));
        Assert.That(RecordingArea.ChooseMonitor([left, right], new PixelRect(3400, 0, 500, 500)), Is.SameAs(left));
    }

    private static MonitorInfo CreateMonitor(PixelRect bounds) => new(0, "", "", bounds, 0, MonitorColorMode.Sdr, 80, 270);
}
