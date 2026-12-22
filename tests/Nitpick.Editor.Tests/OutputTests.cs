using System.Numerics;
using Nitpick.Editor.Model;
using Nitpick.Editor.Rendering;
using Nitpick.Imaging;
using NUnit.Framework;
using Vortice.Direct3D;

namespace Nitpick.Editor.Tests;

/// <summary>What ends up in the clipboard and files, rendered with the software GPU.</summary>
public sealed class OutputTests
{
    private const int Width = 256;
    private const int Height = 64;
    private const float WhiteNits = 200;

    private static readonly RgbColor Red = new(0xFF, 0x3B, 0x30);
    private static readonly RgbColor Yellow = new(0xFF, 0xE6, 0x00);

    private EditorGraphics _graphics = null!;
    private AnnotationRenderer _renderer = null!;

    [OneTimeSetUp]
    public void CreateDevice()
    {
        _graphics = new EditorGraphics(DriverType.Warp);
        _renderer = new AnnotationRenderer(_graphics);
    }

    [OneTimeTearDown]
    public void DisposeDevice()
    {
        _renderer.Dispose();
        _graphics.Dispose();
    }

    [Test]
    public void Render_NoEdits_ReturnsIdenticalPixels()
    {
        byte[] source = Ramp();

        Assert.That(Render(source), Is.EqualTo(source));
    }

    [Test]
    public void Render_Cropped_ReturnsExactlyThatPart()
    {
        byte[] source = Ramp();
        var crop = new PixelRect(100, 10, 50, 20);

        byte[] result = Render(source, crop: crop);

        Assert.That(result, Has.Length.EqualTo(50 * 20 * 4));
        Assert.That(Pixel(result, 50, 0, 0), Is.EqualTo(Pixel(source, Width, 100, 10)));
        Assert.That(Pixel(result, 50, 49, 19), Is.EqualTo(Pixel(source, Width, 149, 29)));
    }

    [Test]
    public void Render_Annotation_HasExactColorInSdrAndPq()
    {
        var box = new ShapeAnnotation(1, Red, 2, new Box(20, 20, 60, 40), Fill: Red, ShapeKind.Rectangle);

        byte[] sdr = Render(Ramp(), items: box);
        ushort[] pq = PqRenderer.Render(RenderLinear(Ramp(), items: box));

        Assert.That(Pixel(sdr, Width, 40, 30), Is.EqualTo(new byte[] { 0xFF, 0x3B, 0x30, 255 }));
        (float r, _, _) = ColorMath.Bt2020ToBt709(Nits(pq, 0), Nits(pq, 1), Nits(pq, 2));
        Assert.That(r, Is.EqualTo(WhiteNits).Within(1).Percent, "full red is as bright as SDR white");

        static float Nits(ushort[] pixels, int channel) =>
            (float)ColorMath.DecodePq(pixels[(30 * Width + 40) * 4 + channel] / 65535.0);
    }

    [Test]
    public void Render_RectangleWithFill_ShowsBothColors()
    {
        var box = new ShapeAnnotation(1, Red, 4, new Box(20, 20, 60, 40), Fill: Yellow, ShapeKind.Rectangle);

        byte[] sdr = Render(Ramp(), items: box);

        Assert.That(Pixel(sdr, Width, 40, 30), Is.EqualTo(new byte[] { 0xFF, 0xE6, 0x00, 255 }));
        Assert.That(Pixel(sdr, Width, 40, 20), Is.EqualTo(new byte[] { 0xFF, 0x3B, 0x30, 255 }));
    }

    [Test]
    public void Render_EllipseWithFill_LeavesTheCornersOpen()
    {
        byte[] source = Ramp();
        var ellipse = new ShapeAnnotation(1, Red, 4, new Box(20, 10, 80, 50), Fill: Yellow, ShapeKind.Ellipse);

        byte[] sdr = Render(source, items: ellipse);

        Assert.That(Pixel(sdr, Width, 50, 30), Is.EqualTo(new byte[] { 0xFF, 0xE6, 0x00, 255 }), "center");
        Assert.That(Pixel(sdr, Width, 50, 10), Is.EqualTo(new byte[] { 0xFF, 0x3B, 0x30, 255 }), "top");
        Assert.That(Pixel(sdr, Width, 22, 12), Is.EqualTo(Pixel(source, Width, 22, 12)), "corner");
    }

    [Test]
    public void Render_Marker_KeepsBlackTextBlackAndTintsWhite()
    {
        byte[] source = Ramp();
        var marker = new StrokeAnnotation(1, Yellow, 20, [new Vector2(-20, 32), new Vector2(300, 32)], IsMarker: true);

        byte[] result = Render(source, items: marker);

        Assert.That(Pixel(result, Width, 0, 32), Is.EqualTo(new byte[] { 0, 0, 0, 255 }));
        Assert.That(Pixel(result, Width, 255, 32), Is.EqualTo(new byte[] { 0xFF, 0xE6, 0x00, 255 }));
        Assert.That(Pixel(result, Width, 255, 5), Is.EqualTo(new byte[] { 255, 255, 255, 255 }), "outside the stroke");
    }

    [TestCase(CensorMode.Solid)]
    [TestCase(CensorMode.Pixelate)]
    [TestCase(CensorMode.Blur)]
    public void Render_CensoredArea_DoesNotDependOnFineDetail(object mode)
    {
        // Both images have the same averages per 16 x 16 block but completely different pixels.
        byte[] stripes = Fill((x, _) => x % 2 == 0 ? (byte)255 : (byte)0);
        byte[] inverted = Fill((x, _) => x % 2 == 0 ? (byte)0 : (byte)255);
        var censor = new CensorAnnotation(1, new RgbColor(0, 0, 0), 16, new Box(16.3f, 16.2f, 111.6f, 47.7f), (CensorMode)mode);

        byte[] first = Render(stripes, items: censor);
        byte[] second = Render(inverted, items: censor);

        for (int y = 16; y < 48; y++)
        {
            for (int x = 16; x < 112; x++)
                Assert.That(Pixel(first, Width, x, y), Is.EqualTo(Pixel(second, Width, x, y)), $"at {x},{y}");
        }

        Assert.That(Pixel(first, Width, 15, 30), Is.Not.EqualTo(Pixel(second, Width, 15, 30)), "outside is untouched");
    }

    [Test]
    public void Render_OverTransparentCorner_KeepsAnnotationColorAtSoftEdges()
    {
        var line = new ArrowAnnotation(1, Red, 6, new Vector2(20, 12), new Vector2(200, 50));

        byte[] result = Render(new byte[Width * Height * 4], items: line);

        bool anySoft = false;
        for (int i = 0; i < result.Length; i += 4)
        {
            if (result[i + 3] is < 40 or 255)
                continue;
            anySoft = true;
            Assert.That(result[i], Is.EqualTo(0xFF).Within(3));
            Assert.That(result[i + 1], Is.EqualTo(0x3B).Within(3));
        }

        Assert.That(anySoft, Is.True);
    }

    #region Helpers

    private static byte[] Ramp() => Fill((x, _) => (byte)x);

    private static byte[] Fill(Func<int, int, byte> gray)
    {
        var rgba = new byte[Width * Height * 4];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = rgba[i + 1] = rgba[i + 2] = gray(i / 4 % Width, i / 4 / Width);
            rgba[i + 3] = 255;
        }

        return rgba;
    }

    private byte[] Render(byte[] source, PixelRect? crop = null, params Annotation[] items) =>
        SdrRenderer.Encode(RenderLinear(source, crop, items));

    private LinearImage RenderLinear(byte[] source, PixelRect? crop = null, params Annotation[] items)
    {
        using var image = new BaseImage(_graphics, SdrRenderer.Decode(Width, Height, source, WhiteNits));
        return _renderer.Render(new EditorState([.. items], crop ?? new PixelRect(0, 0, Width, Height), new ToneMapSettings(ToneCurve.Exact)), image);
    }

    private static byte[] Pixel(byte[] rgba, int width, int x, int y) => rgba[((y * width + x) * 4)..((y * width + x) * 4 + 4)];

    #endregion
}
