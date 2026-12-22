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
    public void Load_AfterRestart_KeepsOnlyUnsavedRecordings()
    {
        string folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var library = new ClipLibrary(folder);
            var info = new RecordedClip { Game = "Some Game", Time = new DateTime(2026, 5, 1, 20, 0, 0), SdrWhiteNits = 200 };
            List<RecordedClip> clips = [.. Enumerable.Range(0, 3).Select(_ => library.Prepare(info))];
            foreach (RecordedClip clip in clips)
                File.WriteAllText(clip.File, "video");
            library.Add(clips[0], TimeSpan.FromSeconds(5));
            library.Add(clips[1], TimeSpan.FromSeconds(6));
            library.SetExported(clips[1].File);

            var restarted = new ClipLibrary(folder);

            // The third one was still being recorded when the app ended.
            Assert.That(restarted.Unsaved, Is.EqualTo(new[] { clips[0] with { Length = TimeSpan.FromSeconds(5) }, clips[2] }));
            Assert.That(File.Exists(clips[1].File), Is.False);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void Load_DamagedInformation_KeepsRecording()
    {
        string folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "a.json"), "{ \"Game\"");
            File.WriteAllText(Path.Combine(folder, "a.mp4"), "video");

            Assert.That(new ClipLibrary(folder).Unsaved, Has.Count.EqualTo(1));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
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
}
