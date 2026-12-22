using Nitpick.Imaging;
using Nitpick.Recording.Clips;
using NUnit.Framework;
using Vortice.Direct3D11;

namespace Nitpick.Recording.Tests;

/// <summary>A temporary folder with generated recordings, written like the screen recorder writes them.</summary>
internal sealed class TestClip : IDisposable
{
    /// <summary>SDR white of the generated HDR recordings.</summary>
    internal const float White = 200;

    internal const int Width = 320;
    internal const int Height = 192;

    /// <summary>Bars of the frame number, each this wide and filling the top half.</summary>
    private const int BarWidth = Width / 8;

    internal TestClip() => Folder = Directory.CreateTempSubdirectory("nitpick-test-").FullName;

    internal string Folder { get; }

    internal string File(string name) => Path.Combine(Folder, name);

    /// <param name="paint">Fills the picture of a frame with linear colors, SDR white at 1.0.</param>
    /// <param name="sound">Gives each sample of both channels, or null for a file without sound.</param>
    internal string Write(
        string name,
        int frames,
        Action<int, LinearImage> paint,
        bool hdr = false,
        int width = Width,
        int height = Height,
        int framesPerSecond = 60,
        int bitsPerSecond = 20_000_000,
        Func<int, float>? sound = null)
    {
        string file = File(name);
        ID3D11Device device = Gpu.Device;
        var settings = new VideoSettings(VideoCodec.Hevc, width, height, framesPerSecond, hdr, bitsPerSecond);
        using var writer = new ClipWriter(file, device, settings, sound is null ? 0 : 192_000, ClipPurpose.Master);
        using var converter = new FrameConverter(device, width, height, hdr, hdr ? White / ColorMath.ScRgbWhiteNits : 1);
        using ID3D11Texture2D picture = Gpu.CreatePicture(width, height);
        using ID3D11ShaderResourceView view = device.CreateShaderResourceView(picture);
        var image = new LinearImage(width, height, White);
        int perFrame = SoundRecorder.SampleRate / framesPerSecond;
        var samples = new float[perFrame * SoundRecorder.Channels];

        for (int frame = 0; frame < frames; frame++)
        {
            paint(frame, image);
            Gpu.Upload(picture, image.Pixels);
            writer.WriteFrameWhenReady(frame, (texture, slice) => converter.Convert(view, texture, slice), CancellationToken.None);
            if (sound is null)
                continue;

            for (int i = 0; i < samples.Length; i++)
                samples[i] = sound(frame * perFrame + i / SoundRecorder.Channels);
            writer.WriteSound(samples);
        }

        writer.Complete();
        return file;
    }

    /// <summary>Paints the frame number as eight black or white bars over a gray picture.</summary>
    internal static void PaintNumber(int frame, LinearImage image)
    {
        for (int y = 0; y < image.Height; y++)
        {
            Span<Half> row = image.Row(y);
            for (int x = 0; x < image.Width; x++)
            {
                float value = y >= image.Height / 2 ? 0.2f : (frame >> (x * 8 / image.Width) & 1);
                Set(row, x, value, value, value);
            }
        }
    }

    internal static void Fill(LinearImage image, PixelRect area, float r, float g, float b)
    {
        for (int y = area.Y; y < area.Bottom; y++)
        {
            Span<Half> row = image.Row(y);
            for (int x = area.X; x < area.Right; x++)
                Set(row, x, r, g, b);
        }
    }

    internal static void Set(Span<Half> row, int x, float r, float g, float b)
    {
        row[x * 4] = (Half)r;
        row[x * 4 + 1] = (Half)g;
        row[x * 4 + 2] = (Half)b;
        row[x * 4 + 3] = Half.One;
    }

    /// <summary>Reads the number <see cref="PaintNumber"/> wrote into the next frame of a clip.</summary>
    internal static int? ReadNumber(ClipReader reader, out TimeSpan time)
    {
        using ID3D11Texture2D picture = Gpu.CreatePicture(reader.Info.Width, reader.Info.Height);
        return reader.ReadFrame(picture, out time) ? NumberIn(Gpu.Download(picture), reader.Info.Width, reader.Info.Height) : null;
    }

    internal static int NumberIn(Half[] pixels, int width, int height)
    {
        int number = 0;
        for (int bit = 0; bit < 8; bit++)
        {
            int x = bit * BarWidth * width / Width + BarWidth * width / Width / 2;
            if ((float)pixels[(height / 4 * width + x) * 4] > 0.5f)
                number |= 1 << bit;
        }

        return number;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (IOException exception)
        {
            TestContext.Out.WriteLine(exception.Message);
        }
    }
}
