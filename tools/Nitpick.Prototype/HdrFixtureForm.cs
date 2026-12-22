using Nitpick.Imaging;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Nitpick.Prototype;

/// <summary>A half-float scRGB window like an HDR game's, showing patches of known brightness.</summary>
internal sealed class HdrFixtureForm : FixtureForm
{
    internal const int PatchSize = 120;

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext1 _context;
    private readonly IDXGISwapChain1 _swapChain;

    internal HdrFixtureForm(PixelRect bounds)
        : base(bounds)
    {
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        DoubleBuffered = false;

        D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [], out ID3D11Device? device)
            .CheckError();
        _device = device!;
        _context = _device.ImmediateContext.QueryInterface<ID3D11DeviceContext1>();
        using IDXGIFactory2 factory = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false);
        _swapChain = factory.CreateSwapChainForHwnd(_device, Handle, new SwapChainDescription1(
            (uint)bounds.Width,
            (uint)bounds.Height,
            Format.R16G16B16A16_Float,
            stereo: false,
            Usage.RenderTargetOutput,
            bufferCount: 2,
            Scaling.None,
            SwapEffect.FlipDiscard,
            AlphaMode.Ignore,
            SwapChainFlags.None));
        using IDXGISwapChain3 swapChain3 = _swapChain.QueryInterface<IDXGISwapChain3>();
        swapChain3.SetColorSpace1(ColorSpaceType.RgbFullG10NoneP709);
    }

    /// <summary>Patches from left to right, in nits per linear BT.709 channel.</summary>
    internal static IReadOnlyList<HdrPatch> Patches { get; } =
    [
        new("50 nits gray", 50, 50, 50),
        new("80 nits gray", 80, 80, 80),
        new("200 nits gray", 200, 200, 200),
        new("400 nits gray", 400, 400, 400),
        new("800 nits gray", 800, 800, 800),
        new("1500 nits gray", 1500, 1500, 1500),
        new("600 nits orange", 600, 240, 30),
        new("P3 red, outside sRGB", 245, -8.4f, -3.9f),
    ];

    internal static int PatternWidth => Patches.Count * PatchSize;

    protected override void Tick() => Render();

    protected override void OnShown(EventArgs e)
    {
        Render();
        base.OnShown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _swapChain.Dispose();
            _context.Dispose();
            _device.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Render()
    {
        using ID3D11Texture2D buffer = _swapChain.GetBuffer<ID3D11Texture2D>(0);
        using ID3D11RenderTargetView view = _device.CreateRenderTargetView(buffer);
        for (int i = 0; i < Patches.Count; i++)
        {
            HdrPatch patch = Patches[i];
            const float white = ColorMath.ScRgbWhiteNits;
            _context.ClearView(
                view,
                new Color4(patch.R / white, patch.G / white, patch.B / white, 1f),
                [new RawRect(i * PatchSize, 0, (i + 1) * PatchSize, PatchSize)]);
        }

        float heartbeat = TickCount % 2 == 0 ? 0.1f : 0.2f;
        Rectangle strip = HeartbeatArea;
        _context.ClearView(
            view,
            new Color4(heartbeat, heartbeat, heartbeat, 1f),
            [new RawRect(strip.Left, strip.Top, strip.Right, strip.Bottom)]);
        _swapChain.Present(1, PresentFlags.None).CheckError();
    }
}
