using System.Drawing;
using Nitpick.Imaging;
using Nitpick.Recording;
using Nitpick.Recording.Clips;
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

    [Test]
    public void Place_TimerOverGame_IsInUpperRightCorner()
    {
        Rectangle timer = RecordingTimer.Place(Monitor, 1.25f, "5:00 / 5:00");

        Assert.That(Monitor.Right - timer.Right, Is.EqualTo(timer.Top - Monitor.Y).And.InRange(5, 40));
        Assert.That(timer.Width, Is.InRange(100, 300));
    }

    [TestCase(0, "0:00")]
    [TestCase(75, "1:15")]
    [TestCase(3725, "1:02:05")]
    public void Format_Length_IsShort(int seconds, string expected)
    {
        Assert.That(RecordingBar.Format(TimeSpan.FromSeconds(seconds)), Is.EqualTo(expected));
    }

    [Test]
    public void Parse_Presets_KeepTheirValues()
    {
        AppSettings settings = SettingsFile.Parse("""
            { "recording": { "presets": [ { "name": "Tiny", "codec": "av1", "maxMegabytes": 8, "maxShortSide": 720 } ], "lastPreset": "Tiny" } }
            """);

        Assert.That(settings.Recording.Presets, Is.EqualTo(new[]
        {
            new ExportPreset { Name = "Tiny", Codec = VideoCodec.Av1, MaxMegabytes = 8, MaxShortSide = 720 },
        }));
    }

    [Test]
    public void Parse_PresetsStoredByFirstVersion_BecomeTheCurrentOnes()
    {
        const string stored = """
            { "recording": { "presets": [
              { "name": "Discord, 20 MB", "codec": "h264", "maxMegabytes": 20, "quality": "good", "maxShortSide": 1080, "maxFramesPerSecond": 60, "keepHdr": false },
              { "name": "Discord, 20 MB, sharper (AV1)", "codec": "av1", "maxMegabytes": 20, "quality": "good", "maxShortSide": 1440, "maxFramesPerSecond": 60, "keepHdr": false },
              { "name": "Discord Nitro Basic, 50 MB", "codec": "h264", "maxMegabytes": 50, "quality": "good", "maxShortSide": 1440, "maxFramesPerSecond": 60, "keepHdr": false },
              { "name": "High quality", "codec": "h264", "maxMegabytes": null, "quality": "best", "maxShortSide": null, "maxFramesPerSecond": 60, "keepHdr": false },
              { "name": "HDR", "codec": "hevc", "maxMegabytes": null, "quality": "best", "maxShortSide": null, "maxFramesPerSecond": 60, "keepHdr": true }
            ] } }
            """;

        Assert.That(SettingsFile.Parse(stored).Recording.OfferedPresets, Is.EqualTo(ExportPreset.Defaults));
        Assert.That(SettingsFile.Parse(stored.Replace("1440", "720")).Recording.OfferedPresets, Has.Count.EqualTo(5));
    }

    [Test]
    public void WithPresets_BuiltInOnes_AreNotStored()
    {
        var settings = new RecordingSettings { Presets = [new ExportPreset { Name = "Mine" }] };

        Assert.That(settings.WithPresets([.. ExportPreset.Defaults], "HDR").Presets, Is.Null);
    }

    [Test]
    public void ChooseRecording_Game_UsesVideosFolder()
    {
        var settings = new AppSettings { Folder = @"X:\Pictures", Recording = new RecordingSettings { Folder = @"X:\Videos" } };

        string file = CaptureFileNames.ChooseRecording(settings, "Some Game", new DateTime(2026, 5, 1, 20, 0, 0));

        Assert.That(file, Is.EqualTo(@"X:\Videos\Some Game\2026-05-01_20-00-00.mp4"));
    }
}
