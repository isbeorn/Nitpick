using System.Drawing;
using Nitpick.Imaging;
using Nitpick.Recording;
using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class RecordingTests
{
    private static readonly PixelRect Monitor = new(3840, -1672, 2160, 3840);

    [TestCase(true, CaptureTarget.GameMonitor)]
    [TestCase(false, CaptureTarget.DrawnRegion)]
    public void Choose_Record_IgnoresCaptureKeySettingForGames(bool fullscreenGame, object expected)
    {
        foreach (bool fullScreenInGames in new[] { true, false })
        {
            CaptureTarget target = CapturePlan.Choose(CaptureCommand.Record, fullscreenGame, fullScreenInGames, hasLastRegion: true);
            Assert.That(target, Is.EqualTo((CaptureTarget)expected));
        }
    }

    [Test]
    public void Parse_SettingsFromBeforeRecording_GetDefaults()
    {
        AppSettings settings = SettingsFile.Parse("""{ "hotkeys": { "capture": "PrintScreen" } }""");

        Assert.That(settings.Hotkeys.Record, Is.EqualTo("Ctrl+Alt+PrintScreen"));
        Assert.That(settings.Recording, Is.EqualTo(new RecordingSettings { FramesPerSecond = 60, Sound = SoundSource.App }));
        Assert.That(HotkeyMap.Build(settings.Hotkeys)[Hotkey.Parse("Ctrl+Alt+PrintScreen")], Is.EqualTo(CaptureCommand.Record));
    }

    [Test]
    public void Place_FreeArea_IsBelowIt()
    {
        var area = new PixelRect(4000, 0, 800, 600);

        Rectangle bar = RecordingBar.Place(area, Monitor, 1.25f);

        Assert.That(bar.Top, Is.GreaterThan(area.Bottom));
        Assert.That(bar.Left + bar.Width / 2, Is.EqualTo(area.X + area.Width / 2).Within(1));
    }

    [TestCase(3840, 1568, 2160, 600)]
    [TestCase(3840, -1672, 2160, 3840)]
    [TestCase(3840, 0, 192, 128)]
    [TestCase(5900, 2000, 100, 168)]
    public void Place_AreaAtMonitorEdge_StaysOnMonitor(int x, int y, int width, int height)
    {
        Rectangle bar = RecordingBar.Place(new PixelRect(x, y, width, height), Monitor, 1.5f);

        Assert.That(new Rectangle(Monitor.X, Monitor.Y, Monitor.Width, Monitor.Height).Contains(bar), bar.ToString());
    }

    [Test]
    public void Outline_AreaAtMonitorEdge_StaysOnMonitorAndOutsideArea()
    {
        PixelRect outer = RecordingFrame.Outline(new PixelRect(3840, 0, 500, 400), Monitor, 4);

        Assert.That(outer, Is.EqualTo(new PixelRect(3840, -4, 504, 408)));
    }

    [TestCase(0, "0:00")]
    [TestCase(75, "1:15")]
    [TestCase(3725, "1:02:05")]
    public void Format_Length_IsShort(int seconds, string expected)
    {
        Assert.That(RecordingBar.Format(TimeSpan.FromSeconds(seconds)), Is.EqualTo(expected));
    }
}
