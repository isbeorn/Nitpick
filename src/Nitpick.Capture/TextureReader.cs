using Nitpick.Imaging;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nitpick.Capture;

/// <summary>Copies captured GPU textures to memory as upright linear half floats.</summary>
internal static class TextureReader
{
    private static readonly Half[] LinearByByte = [.. Enumerable.Range(0, 256).Select(v => (Half)ColorMath.DecodeSrgb(v / 255f))];

    /// <param name="rotationDegrees">Rotation still to be applied to the texture to make it upright.</param>
    internal static unsafe MonitorFrame Read(
        ID3D11Device device, ID3D11Texture2D texture, MonitorInfo monitor, int rotationDegrees)
    {
        Texture2DDescription description = texture.Description;
        bool isFloat = description.Format == Format.R16G16B16A16_Float;
        if (!isFloat && description.Format != Format.B8G8R8A8_UNorm)
        {
            throw new NotSupportedException($"Captured frame has unexpected format {description.Format}.");
        }

        (int width, int height) = (monitor.Bounds.Width, monitor.Bounds.Height);
        (int sourceWidth, int sourceHeight) = rotationDegrees is 90 or 270 ? (height, width) : (width, height);
        if (description.Width < sourceWidth || description.Height < sourceHeight)
        {
            throw new InvalidOperationException(
                $"Captured frame is {description.Width}x{description.Height}, expected {sourceWidth}x{sourceHeight}. The display mode changed.");
        }

        description.BindFlags = BindFlags.None;
        description.MiscFlags = ResourceOptionFlags.None;
        description.Usage = ResourceUsage.Staging;
        description.CPUAccessFlags = CpuAccessFlags.Read;
        using ID3D11Texture2D staging = device.CreateTexture2D(description);
        ID3D11DeviceContext context = device.ImmediateContext;
        context.CopyResource(staging, texture);

        var pixels = new Half[checked(width * height * LinearImage.Channels)];
        MappedSubresource mapped = context.Map(staging, 0, MapMode.Read);
        try
        {
            nint data = mapped.DataPointer;
            var pitch = (int)mapped.RowPitch;
            Parallel.For(0, height, y =>
            {
                Span<Half> target = pixels.AsSpan(y * width * LinearImage.Channels, width * LinearImage.Channels);
                if (isFloat && rotationDegrees == 0)
                {
                    new ReadOnlySpan<Half>((byte*)data + y * pitch, target.Length).CopyTo(target);
                    return;
                }

                for (int x = 0; x < width; x++)
                {
                    (int sx, int sy) = rotationDegrees switch
                    {
                        90 => (y, width - 1 - x),
                        180 => (width - 1 - x, height - 1 - y),
                        270 => (height - 1 - y, x),
                        _ => (x, y),
                    };
                    Span<Half> pixel = target.Slice(x * LinearImage.Channels, LinearImage.Channels);
                    byte* row = (byte*)data + sy * pitch;
                    if (isFloat)
                    {
                        new ReadOnlySpan<Half>(row + sx * 8, 4).CopyTo(pixel);
                    }
                    else
                    {
                        byte* bgra = row + sx * 4;
                        pixel[0] = LinearByByte[bgra[2]];
                        pixel[1] = LinearByByte[bgra[1]];
                        pixel[2] = LinearByByte[bgra[0]];
                        pixel[3] = Half.One;
                    }
                }
            });
        }
        finally
        {
            context.Unmap(staging, 0);
        }

        // 8-bit frames are display-referred, so SDR white is 1.0 whatever mode the monitor is in.
        return new MonitorFrame(monitor.Bounds, isFloat ? monitor.SdrWhite : 1f, pixels);
    }
}
