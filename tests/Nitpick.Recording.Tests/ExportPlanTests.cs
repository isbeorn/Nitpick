using Nitpick.Imaging;
using Nitpick.Recording.Clips;
using NUnit.Framework;

namespace Nitpick.Recording.Tests;

public sealed class ExportPlanTests
{
    private static readonly ClipInfo Uhd = new(3840, 2160, 60, TimeSpan.FromSeconds(600), IsHdr: true, HasSound: true);

    [Test]
    public void Create_WithoutLimits_KeepsSizeAndRate()
    {
        ExportPlan plan = Plan(new ExportPreset());

        Assert.That((plan.Width, plan.Height, plan.FramesPerSecond), Is.EqualTo((3840, 2160, 60)));
        Assert.That(plan.Codec, Is.EqualTo(VideoCodec.H264));
        Assert.That(plan.AudioBitsPerSecond, Is.EqualTo(192_000));
    }

    [TestCase(3840, 2160, 1080, 1920, 1080)]
    [TestCase(2560, 1440, 1080, 1920, 1080)]
    [TestCase(3440, 1440, 1080, 2580, 1080)]
    [TestCase(2160, 3840, 1080, 1080, 1920)]
    [TestCase(1920, 1080, 1440, 1920, 1080)]
    [TestCase(1001, 601, 1080, 1000, 600)]
    public void Create_ShortSideLimit_ScalesDownAndNeverUp(int width, int height, int limit, int outWidth, int outHeight)
    {
        ExportPlan plan = Plan(new ExportPreset { MaxShortSide = limit }, crop: new PixelRect(0, 0, width, height));

        Assert.That((plan.Width, plan.Height), Is.EqualTo((outWidth, outHeight)));
    }

    [TestCase(1333, 777, 480)]
    [TestCase(2000, 999, 720)]
    [TestCase(555, 1555, 540)]
    public void Create_AnyCrop_GivesEvenSizesWithItsShape(int width, int height, int limit)
    {
        ExportPlan plan = Plan(new ExportPreset { MaxShortSide = limit }, crop: new PixelRect(10, 10, width, height));

        Assert.That(plan.Width % 2 + plan.Height % 2, Is.Zero);
        Assert.That((double)plan.Width / plan.Height, Is.EqualTo((double)width / height).Within(0.01));
    }

    [TestCase(100, 100, 192, 192)]
    [TestCase(96, 600, 192, 1200)]
    [TestCase(600, 64, 1200, 128)]
    public void Create_CropBelowEncoderMinimum_IsEnlargedJustEnough(int width, int height, int outWidth, int outHeight)
    {
        ExportPlan plan = Plan(new ExportPreset(), crop: new PixelRect(0, 0, width, height));

        Assert.That((plan.Width, plan.Height), Is.EqualTo((outWidth, outHeight)));
    }

    [Test]
    public void Create_ShortSideLimitBelowEncoderMinimum_StaysAtTheMinimum()
    {
        ExportPlan plan = Plan(new ExportPreset { MaxShortSide = 100 });

        Assert.That((plan.Width, plan.Height), Is.EqualTo((228, 128)));
    }

    [Test]
    public void Create_CropWiderThanH264Allows_IsScaledToFit()
    {
        ClipInfo wide = new(5120, 1440, 60, TimeSpan.FromSeconds(10), IsHdr: false, HasSound: false);
        var edit = new ClipEdit(default, wide.Duration, new PixelRect(0, 0, 5120, 1440), false, ToneCurve.Exact);

        ExportPlan h264 = ExportPlan.Create(wide, edit, new ExportPreset(), canEncodeAv1: false);
        ExportPlan hevc = ExportPlan.Create(wide, edit, new ExportPreset { Codec = VideoCodec.Hevc }, canEncodeAv1: false);

        Assert.That((h264.Width, h264.Height), Is.EqualTo((4096, 1152)));
        Assert.That((hevc.Width, hevc.Height), Is.EqualTo((5120, 1440)));
    }

    [Test]
    public void Create_CropOutsideThePicture_Throws() =>
        Assert.That(() => Plan(new ExportPreset(), crop: new PixelRect(4000, 0, 10, 10)), Throws.ArgumentException);

    [TestCase(60, 60, 60)]
    [TestCase(60, 30, 30)]
    [TestCase(30, 60, 30)]
    public void Create_FrameRate_IsTheLowerOne(int clip, int preset, int expected)
    {
        ClipInfo info = Uhd with { FramesPerSecond = clip };

        ExportPlan plan = ExportPlan.Create(info, Edit(10), new ExportPreset { MaxFramesPerSecond = preset }, canEncodeAv1: false);

        Assert.That(plan.FramesPerSecond, Is.EqualTo(expected));
    }

    [Test]
    public void Create_GoodH264At1080p60_UsesAboutATenthOfABitPerPixel()
    {
        ExportPlan plan = Plan(new ExportPreset { MaxShortSide = 1080 });

        Assert.That(plan.VideoBitsPerSecond / (1920.0 * 1080 * 60), Is.EqualTo(0.1).Within(0.001));
    }

    [TestCase(VideoCodec.H264, ExportQuality.Best, 1.4)]
    [TestCase(VideoCodec.H264, ExportQuality.Small, 0.5)]
    [TestCase(VideoCodec.Hevc, ExportQuality.Good, 0.65)]
    [TestCase(VideoCodec.Av1, ExportQuality.Good, 0.55)]
    public void Create_CodecAndQuality_ScaleTheBitRate(VideoCodec codec, ExportQuality quality, double factor)
    {
        ExportPlan good = Plan(new ExportPreset { MaxShortSide = 1080 });

        ExportPlan plan = Plan(new ExportPreset { MaxShortSide = 1080, Codec = codec, Quality = quality });

        Assert.That((double)plan.VideoBitsPerSecond / good.VideoBitsPerSecond, Is.EqualTo(factor).Within(0.001));
    }

    [TestCase(VideoCodec.H264, false)]
    [TestCase(VideoCodec.Hevc, true)]
    [TestCase(VideoCodec.Av1, true)]
    public void Create_KeepHdr_NotWithH264(VideoCodec codec, bool expected)
    {
        ExportPlan plan = Plan(new ExportPreset { Codec = codec, KeepHdr = true });

        Assert.That(plan.Hdr, Is.EqualTo(expected));
    }

    [TestCase(true, false, VideoCodec.Av1)]
    [TestCase(true, true, VideoCodec.Av1)]
    [TestCase(false, false, VideoCodec.H264)]
    [TestCase(false, true, VideoCodec.Hevc)]
    public void Create_AutomaticCodec_PrefersAv1(bool canEncodeAv1, bool keepHdr, VideoCodec expected)
    {
        ExportPlan plan = Plan(new ExportPreset { KeepHdr = keepHdr }, canEncodeAv1: canEncodeAv1);

        Assert.That((plan.Codec, plan.Hdr), Is.EqualTo((expected, keepHdr)));
    }

    [Test]
    public void Create_SdrClipWithKeepHdr_StaysSdr()
    {
        ExportPlan plan = ExportPlan.Create(Uhd with { IsHdr = false }, Edit(10), new ExportPreset { KeepHdr = true }, canEncodeAv1: true);

        Assert.That(plan.Hdr, Is.False);
    }

    [TestCase(false, false)]
    [TestCase(true, true)]
    public void Create_MutedOrSilent_HasNoSound(bool hasSound, bool mute)
    {
        ExportPlan plan = ExportPlan.Create(Uhd with { HasSound = hasSound }, Edit(10) with { Mute = mute }, new ExportPreset(), canEncodeAv1: false);

        Assert.That(plan.AudioBitsPerSecond, Is.Zero);
    }

    [TestCase(5)]
    [TestCase(20)]
    [TestCase(60)]
    [TestCase(180)]
    [TestCase(600)]
    public void Create_SizeLimit_EstimateStaysBelowIt(int seconds)
    {
        foreach (ExportPreset preset in ExportPreset.Defaults.Where(p => p.MaxMegabytes is not null))
        {
            ExportPlan plan = Plan(preset, seconds, canEncodeAv1: true);

            Assert.That(plan.EstimatedBytes, Is.LessThanOrEqualTo(preset.MaxMegabytes!.Value * 1_000_000), preset.Name);
            Assert.That(plan.AudioBitsPerSecond, Is.EqualTo(128_000));
        }
    }

    [Test]
    public void Create_GenerousSizeLimit_UsesNoMoreThanBestQuality()
    {
        ExportPlan best = Plan(new ExportPreset { Quality = ExportQuality.Best, MaxShortSide = 1080 }, seconds: 2);

        ExportPlan limited = Plan(new ExportPreset { MaxMegabytes = 500, MaxShortSide = 1080 }, seconds: 2);

        Assert.That(limited.VideoBitsPerSecond, Is.EqualTo(best.VideoBitsPerSecond));
    }

    [TestCase(10, 1080, 60)]
    [TestCase(30, 900, 60)]
    [TestCase(60, 720, 60)]
    [TestCase(90, 720, 30)]
    [TestCase(180, 480, 30)]
    public void Create_LongerClipInto20Megabytes_StepsDownInSizeThenRate(int seconds, int height, int rate)
    {
        ExportPlan plan = Plan(new ExportPreset { MaxMegabytes = 20, MaxShortSide = 1080 }, seconds);

        Assert.That((plan.Height, plan.FramesPerSecond), Is.EqualTo((height, rate)));
    }

    [Test]
    public void Create_EfficientCodec_KeepsMoreResolutionThanH264()
    {
        ExportPlan h264 = Plan(new ExportPreset { MaxMegabytes = 20 }, seconds: 30);

        ExportPlan av1 = Plan(new ExportPreset { MaxMegabytes = 20, Codec = VideoCodec.Av1 }, seconds: 30);

        Assert.That(av1.Height, Is.GreaterThan(h264.Height));
    }

    [Test]
    public void Create_TooLongToEverFit_ReportsTheSizeItWouldBe()
    {
        ExportPlan plan = Plan(new ExportPreset { MaxMegabytes = 1 }, seconds: 600);

        Assert.That(plan.EstimatedBytes, Is.GreaterThan(1_000_000));
        Assert.That((plan.Height, plan.FramesPerSecond), Is.EqualTo((480, 30)));
    }

    [Test]
    public void Create_Trimmed_EstimatesOnlyThePartKept()
    {
        var preset = new ExportPreset { MaxShortSide = 1080 };
        ExportPlan whole = ExportPlan.Create(Uhd, Edit(100), preset, canEncodeAv1: false);

        ExportPlan part = ExportPlan.Create(Uhd, Edit(100) with { Start = TimeSpan.FromSeconds(75) }, preset, canEncodeAv1: false);

        Assert.That((double)part.EstimatedBytes / whole.EstimatedBytes, Is.EqualTo(0.25).Within(0.01));
    }

    [Test]
    public void Create_LoweredBudget_LowersTheBitRateEvenWhenBestQualityFits()
    {
        var preset = new ExportPreset { MaxMegabytes = 500, MaxShortSide = 1080 };
        ExportPlan full = ExportPlan.Create(Uhd, Edit(2), preset, canEncodeAv1: false);

        ExportPlan lowered = ExportPlan.Create(Uhd, Edit(2), preset, canEncodeAv1: false, 0.5);

        Assert.That(lowered.VideoBitsPerSecond, Is.EqualTo(full.VideoBitsPerSecond / 2).Within(1));
    }

    private static ClipEdit Edit(int seconds) =>
        new(default, TimeSpan.FromSeconds(seconds), new PixelRect(0, 0, 3840, 2160), false, ToneCurve.Balanced);

    private static ExportPlan Plan(ExportPreset preset, int seconds = 10, PixelRect? crop = null, bool canEncodeAv1 = false)
    {
        ClipInfo clip = crop is { Width: > 0 } part && (part.Width > 3840 || part.Height > 2160)
            ? Uhd with { Width = part.Width, Height = part.Height }
            : Uhd;
        return ExportPlan.Create(clip, Edit(seconds) with { Crop = crop ?? new PixelRect(0, 0, 3840, 2160) }, preset, canEncodeAv1);
    }
}
