using Nitpick.Imaging;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Nitpick.Editor.Rendering;

/// <summary>The GPU device of one editor window. Everything here belongs to the editor thread.</summary>
internal sealed class EditorGraphics : IDisposable
{
    internal const Format PixelFormat = Format.R16G16B16A16_Float;

    private readonly ID2D1Factory1 _factory = D2D1.D2D1CreateFactory<ID2D1Factory1>(FactoryType.SingleThreaded, DebugLevel.None);
    private readonly ID2D1Device _direct2D;

    /// <param name="driver"><see cref="DriverType.Warp"/> renders without a GPU, for tests.</param>
    internal EditorGraphics(DriverType driver = DriverType.Hardware)
        : this(CreateDevice(driver))
    {
    }

    /// <summary>Draws on a device someone else created. It is released with this object.</summary>
    /// <param name="device">A device with BGRA support.</param>
    internal EditorGraphics(ID3D11Device device)
    {
        Device = device;
        using IDXGIDevice dxgiDevice = Device.QueryInterface<IDXGIDevice>();
        _direct2D = _factory.CreateDevice(dxgiDevice);
        Context = _direct2D.CreateDeviceContext(DeviceContextOptions.None);
        Context.SetDpi(96, 96);
        Context.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
        RoundStroke = _factory.CreateStrokeStyle(new StrokeStyleProperties1
        {
            StartCap = CapStyle.Round,
            EndCap = CapStyle.Round,
            LineJoin = LineJoin.Round,
            MiterLimit = 10,
        });
    }

    internal ID3D11Device Device { get; }

    internal ID2D1DeviceContext Context { get; }

    internal IDXGIFactory2 Dxgi { get; } = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false);

    /// <summary>Round ends and corners.</summary>
    internal ID2D1StrokeStyle RoundStroke { get; }

    public void Dispose()
    {
        RoundStroke.Dispose();
        Context.Dispose();
        _direct2D.Dispose();
        _factory.Dispose();
        Dxgi.Dispose();
        Device.Dispose();
    }

    internal ID2D1PathGeometry CreatePath() => _factory.CreatePathGeometry();

    internal unsafe ID2D1Bitmap1 Upload(LinearImage image)
    {
        var description = new Texture2DDescription(PixelFormat, (uint)image.Width, (uint)image.Height, 1, 1, BindFlags.ShaderResource);
        fixed (Half* pixels = image.Pixels)
        {
            var data = new SubresourceData((nint)pixels, (uint)(image.Width * LinearImage.Channels * sizeof(Half)));
            using ID3D11Texture2D texture = Device.CreateTexture2D(description, data);
            return Wrap(texture, BitmapOptions.None);
        }
    }

    /// <summary>Creates a texture Direct2D can draw to and read from.</summary>
    internal (ID3D11Texture2D Texture, ID2D1Bitmap1 Bitmap) CreateTarget(int width, int height)
    {
        ID3D11Texture2D texture = Device.CreateTexture2D(new Texture2DDescription(
            PixelFormat, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget));
        return (texture, Wrap(texture, BitmapOptions.Target));
    }

    internal ID2D1Bitmap1 Wrap(ID3D11Texture2D texture, BitmapOptions options)
    {
        using IDXGISurface surface = texture.QueryInterface<IDXGISurface>();
        var format = new PixelFormat(PixelFormat, Vortice.DCommon.AlphaMode.Premultiplied);
        return Context.CreateBitmapFromDxgiSurface(surface, new BitmapProperties1(format, 96, 96, options));
    }

    /// <summary>Copies a texture to memory.</summary>
    /// <param name="region">The part to copy, or null for all of it.</param>
    internal unsafe LinearImage ReadBack(ID3D11Texture2D texture, float sdrWhiteNits, PixelRect? region = null)
    {
        Texture2DDescription description = texture.Description;
        PixelRect area = region ?? new PixelRect(0, 0, (int)description.Width, (int)description.Height);
        description.Width = (uint)area.Width;
        description.Height = (uint)area.Height;
        description.BindFlags = BindFlags.None;
        description.MiscFlags = ResourceOptionFlags.None;
        description.Usage = ResourceUsage.Staging;
        description.CPUAccessFlags = CpuAccessFlags.Read;
        using ID3D11Texture2D staging = Device.CreateTexture2D(description);
        ID3D11DeviceContext context = Device.ImmediateContext;
        context.CopySubresourceRegion(staging, 0, 0, 0, 0, texture, 0, new Vortice.Mathematics.Box(area.X, area.Y, 0, area.Right, area.Bottom, 1));

        var image = new LinearImage(area.Width, area.Height, sdrWhiteNits);
        MappedSubresource mapped = context.Map(staging, 0, MapMode.Read);
        try
        {
            nint data = mapped.DataPointer;
            var pitch = (int)mapped.RowPitch;
            Parallel.For(0, image.Height, y =>
            {
                Span<Half> row = image.Row(y);
                new ReadOnlySpan<Half>((byte*)data + (nint)y * pitch, row.Length).CopyTo(row);
            });
        }
        finally
        {
            context.Unmap(staging, 0);
        }

        return image;
    }

    private static ID3D11Device CreateDevice(DriverType driver)
    {
        D3D11.D3D11CreateDevice((IDXGIAdapter?)null, driver, DeviceCreationFlags.BgraSupport, [], out ID3D11Device? device).CheckError();
        return device!;
    }
}
