using System.IO;
using Nitpick.Editor.Clips;
using Nitpick.Imaging;
using Nitpick.Recording.Clips;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

public sealed class ExportCacheTests
{
    private static readonly ClipEdit Edit =
        new(TimeSpan.Zero, TimeSpan.FromSeconds(3), new PixelRect(0, 0, 1920, 1080), Mute: false, ToneCurve.Exact);

    [Test]
    public void Find_SameEditAndPresetWhileTheFileExists_ReturnsIt()
    {
        string file = Path.GetTempFileName();
        try
        {
            var cache = new ExportCache();
            cache.Add(Edit, ExportPreset.Defaults[0], file);

            Assert.That(cache.Find(Edit with { }, ExportPreset.Defaults[0] with { }), Is.EqualTo(file));
            Assert.That(cache.Find(Edit with { Mute = true }, ExportPreset.Defaults[0]), Is.Null);
            Assert.That(cache.Find(Edit, ExportPreset.Defaults[0] with { MaxMegabytes = 10 }), Is.Null);

            File.Delete(file);
            Assert.That(cache.Find(Edit, ExportPreset.Defaults[0]), Is.Null);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
