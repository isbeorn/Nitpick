using Microsoft.Win32.SafeHandles;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;

namespace Nitpick.Editor.Rendering;

/// <summary>Shows half-float pictures in a native window, which WPF cannot do.</summary>
internal sealed class CanvasSwapChain : IDisposable
{
    /// <summary>Lets the canvas wait until the last frame is on its way to the screen, so frames never queue up.</summary>
    private const SwapChainFlags Flags = SwapChainFlags.FrameLatencyWaitableObject;

    private readonly EditorGraphics _graphics;
    private readonly IDXGISwapChain3 _swapChain;
    private readonly IDCompositionDevice _composition;
    private readonly IDCompositionTarget _target;
    private readonly IDCompositionVisual _visual;

    /// <param name="window">Can belong to another thread of this process.</param>
    internal CanvasSwapChain(EditorGraphics graphics, nint window)
    {
        _graphics = graphics;

        // A canvas that draws directly to the screen can turn on variable refresh rate. The refresh rate then follows
        // the mouse, which makes OLED monitors flicker. A surface that can be transparent always goes through the
        // desktop compositor, even though the picture leaves nothing transparent.
        using (IDXGISwapChain1 swapChain = graphics.Dxgi.CreateSwapChainForComposition(graphics.Device, new SwapChainDescription1(
            1,
            1,
            EditorGraphics.PixelFormat,
            stereo: false,
            Usage.RenderTargetOutput,
            bufferCount: 2,
            Scaling.Stretch,
            SwapEffect.FlipDiscard,
            AlphaMode.Premultiplied,
            Flags)))
        {
            _swapChain = swapChain.QueryInterface<IDXGISwapChain3>();
        }

        _swapChain.SetColorSpace1(ColorSpaceType.RgbFullG10NoneP709);
        _swapChain.MaximumFrameLatency = 1;
        FrameReady = new AutoResetEvent(false);
        FrameReady.SafeWaitHandle.Dispose();
        FrameReady.SafeWaitHandle = new SafeWaitHandle(_swapChain.FrameLatencyWaitableObject, ownsHandle: true);

        using (IDXGIDevice device = graphics.Device.QueryInterface<IDXGIDevice>())
            _composition = DComp.DCompositionCreateDevice<IDCompositionDevice>(device);
        _composition.CreateTargetForHwnd(window, topmost: true, out _target).CheckError();
        _composition.CreateVisual(out _visual).CheckError();
        _visual.SetContent(_swapChain).CheckError();
        _target.SetRoot(_visual).CheckError();
        _composition.Commit().CheckError();
    }

    /// <summary>Signaled when the monitor is ready for another frame.</summary>
    internal EventWaitHandle FrameReady { get; }

    /// <summary>What <see cref="Present"/> shows next, or null before the first <see cref="Resize"/>.</summary>
    internal ID2D1Bitmap1? BackBuffer { get; private set; }

    internal void Resize(int width, int height)
    {
        ReleaseBuffer();
        _swapChain.ResizeBuffers(2, (uint)width, (uint)height, Format.Unknown, Flags).CheckError();
        using ID3D11Texture2D buffer = _swapChain.GetBuffer<ID3D11Texture2D>(0);
        BackBuffer = _graphics.Wrap(buffer, BitmapOptions.Target | BitmapOptions.CannotDraw);
    }

    internal void Present() => _swapChain.Present(0, PresentFlags.None).CheckError();

    public void Dispose()
    {
        ReleaseBuffer();
        FrameReady.Dispose();
        _visual.Dispose();
        _target.Dispose();
        _composition.Dispose();
        _swapChain.Dispose();
    }

    private void ReleaseBuffer()
    {
        _graphics.Context.Target = null;
        BackBuffer?.Dispose();
        BackBuffer = null;
    }
}
