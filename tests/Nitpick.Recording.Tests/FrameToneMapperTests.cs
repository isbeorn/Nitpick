using Nitpick.Imaging;
using Nitpick.Recording.Clips;
using NUnit.Framework;
using Vortice.Direct3D11;

namespace Nitpick.Recording.Tests;

public sealed class FrameToneMapperTests
{
    private const int Width = 256;
    private const int Height = 128;

    [TestCase(ToneCurve.Exact, 1f, 1f, 203f)]
    [TestCase(ToneCurve.Balanced, 1f, 1f, 203f)]
    [TestCase(ToneCurve.Balanced, 2.5f, 1f, 200f)]
    [TestCase(ToneCurve.Balanced, 12f, 1f, 80f)]
    [TestCase(ToneCurve.Balanced, 4f, 0.7f, 240f)]
    [TestCase(ToneCurve.Soft, 1f, 1f, 203f)]
    [TestCase(ToneCurve.Soft, 4f, 1f, 203f)]
    [TestCase(ToneCurve.Soft, 9f, 1.4f, 203f)]
    public void Apply_VariedPicture_MatchesTheCpuRenderer(ToneCurve curve, float peak, float exposure, float white)
    {
        ID3D11Device device = Gpu.Device;
        var settings = new ToneMapSettings(curve, peak, exposure);
        LinearImage image = CreateVariedImage(white);
        using var mapper = new FrameToneMapper(device, white);
        using ID3D11Texture2D source = Gpu.CreatePicture(Width, Height);
        using ID3D11Texture2D target = Gpu.CreatePicture(Width, Height);
        Gpu.Upload(source, image.Pixels);

        mapper.Apply(source, target, settings);

        var mapped = new LinearImage(Width, Height, white, Gpu.Download(target));
        byte[] expected = SdrRenderer.Render(image, settings);
        byte[] actual = SdrRenderer.Encode(mapped);
        int worst = 0;
        for (int i = 0; i < expected.Length; i++)
            worst = Math.Max(worst, Math.Abs(expected[i] - actual[i]));
        Assert.That(worst, Is.LessThanOrEqualTo(1));
        Assert.That(mapped.Pixels.Where((_, i) => i % 4 != 3).Select(v => (float)v), Is.All.InRange(0f, 1f));
    }

    /// <summary>Brightness rising from black to far above the peaks across many hues, some outside sRGB.</summary>
    private static LinearImage CreateVariedImage(float white)
    {
        var image = new LinearImage(Width, Height, white);
        var random = new Random(1);
        for (int y = 0; y < Height; y++)
        {
            Span<Half> row = image.Row(y);
            for (int x = 0; x < Width; x++)
            {
                float brightness = MathF.Pow(x / (Width - 1f), 3) * 16;
                (float r, float g, float b) = (y * 8 / Height) switch
                {
                    0 => (1f, 1f, 1f),
                    1 => (1f, 0.05f, 0.02f),
                    2 => (-0.1f, 1f, 0.1f),
                    3 => (0.1f, 0.2f, 1f),
                    4 => (1f, 0.8f, -0.05f),
                    5 => (0.9f, 1f, 1f),
                    _ => (random.NextSingle(), random.NextSingle(), random.NextSingle()),
                };
                TestClip.Set(row, x, r * brightness, g * brightness, b * brightness);
            }
        }

        // A pixel no monitor covered stays transparent.
        image.Row(0)[3] = Half.Zero;
        return image;
    }
}
