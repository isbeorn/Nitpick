using System.Numerics;
using Microsoft.Win32.SafeHandles;
using Nitpick.Editor.Rendering;
using Nitpick.Editor.Ui;
using Nitpick.Imaging;
using Nitpick.Recording.Clips;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Box = Nitpick.Editor.Model.Box;

namespace Nitpick.Editor.Clips;

/// <summary>
/// The pictures of the clip window on the GPU: the decoded frame, its tone mapped version, and the swap chain of the
/// canvas. Everything here belongs to the video thread.
/// </summary>
internal sealed class ClipSurface : IDisposable
{
    /// <summary>Milliseconds to wait for the monitor, for example while it sleeps or the window is minimized.</summary>
    private const int FrameTimeout = 100;

    private const SwapChainFlags ChainFlags = SwapChainFlags.FrameLatencyWaitableObject;

    private readonly EditorGraphics _graphics;
    private readonly ID3D11Multithread _lock;
    private readonly ClipInfo _info;
    private readonly float _sdrWhiteNits;
    private readonly ID2D1Bitmap1 _frameBitmap;
    private readonly ID3D11Texture2D? _mapped;
    private readonly ID2D1Bitmap1? _mappedBitmap;
    private readonly FrameToneMapper? _mapper;
    private readonly ColorMatrix _brightness;
    private readonly ID2D1SolidColorBrush _brush;

    private ToneMapSettings? _mappedTone;
    private IDXGISwapChain3? _swapChain;
    private EventWaitHandle? _frameReady;
    private ID2D1Bitmap1? _backBuffer;
    private ID2D1Bitmap1? _scene;
    private int _width;
    private int _height;

    /// <param name="device">From <see cref="VideoDevice.Create"/>. Released with the surface.</param>
    internal ClipSurface(ID3D11Device device, ClipInfo info, float sdrWhiteNits)
    {
        _graphics = new EditorGraphics(device);
        _info = info;
        _sdrWhiteNits = sdrWhiteNits;
        _lock = device.ImmediateContext.QueryInterface<ID3D11Multithread>();
        (Frame, _frameBitmap) = CreateFrame();
        if (info.IsHdr)
        {
            (_mapped, _mappedBitmap) = CreateFrame();
            _mapper = new FrameToneMapper(device, sdrWhiteNits);
        }

        _brightness = new ColorMatrix(_graphics.Context);
        _brush = _graphics.Context.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f), null);
    }

    /// <summary>Where the current frame is decoded to.</summary>
    internal ID3D11Texture2D Frame { get; }

    /// <summary>Must be called after <see cref="Frame"/> got new content.</summary>
    internal void FrameChanged() => _mappedTone = null;

    /// <summary>Creates the swap chain for the canvas window.</summary>
    internal void Attach(nint window)
    {
        using IDXGISwapChain1 swapChain = _graphics.Dxgi.CreateSwapChainForHwnd(_graphics.Device, window, new SwapChainDescription1(
            1,
            1,
            EditorGraphics.PixelFormat,
            stereo: false,
            Usage.RenderTargetOutput,
            bufferCount: 2,
            Scaling.None,
            SwapEffect.FlipDiscard,
            Vortice.DXGI.AlphaMode.Ignore,
            ChainFlags));
        _swapChain = swapChain.QueryInterface<IDXGISwapChain3>();
        _swapChain.SetColorSpace1(ColorSpaceType.RgbFullG10NoneP709);
        _swapChain.MaximumFrameLatency = 1;
        _frameReady = new AutoResetEvent(false);
        _frameReady.SafeWaitHandle.Dispose();
        _frameReady.SafeWaitHandle = new SafeWaitHandle(_swapChain.FrameLatencyWaitableObject, ownsHandle: true);
    }

    /// <summary>Draws and presents the canvas.</summary>
    /// <param name="hasFrame">Whether <see cref="Frame"/> holds a picture yet.</param>
    internal void Draw(ClipScene scene, bool hasFrame)
    {
        if (_swapChain is null || scene.Width <= 0 || scene.Height <= 0)
            return;

        _frameReady!.WaitOne(FrameTimeout);
        _lock.Enter();
        try
        {
            if (scene.Width != _width || scene.Height != _height)
                Resize(scene.Width, scene.Height);
            Render(scene, hasFrame);
            _swapChain.Present(0, PresentFlags.None).CheckError();
        }
        finally
        {
            _lock.Leave();
        }
    }

    /// <summary>Copies a part of <see cref="Frame"/> to memory.</summary>
    internal LinearImage Read(PixelRect region)
    {
        _lock.Enter();
        try
        {
            return _graphics.ReadBack(Frame, _sdrWhiteNits, region);
        }
        finally
        {
            _lock.Leave();
        }
    }

    public void Dispose()
    {
        ReleaseBuffers();
        _swapChain?.Dispose();
        _frameReady?.Dispose();
        _brush.Dispose();
        _brightness.Dispose();
        _mapper?.Dispose();
        _mappedBitmap?.Dispose();
        _mapped?.Dispose();
        _frameBitmap.Dispose();
        Frame.Dispose();

        // Direct3D destroys objects late; without this the memory would stay in use after the window is gone.
        _graphics.Device.ImmediateContext.ClearState();
        _graphics.Device.ImmediateContext.Flush();
        _lock.Dispose();
        _graphics.Dispose();
    }

    private (ID3D11Texture2D Texture, ID2D1Bitmap1 Bitmap) CreateFrame()
    {
        ID3D11Texture2D texture = _graphics.Device.CreateTexture2D(new Texture2DDescription(
            EditorGraphics.PixelFormat, (uint)_info.Width, (uint)_info.Height, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget));
        return (texture, _graphics.Wrap(texture, BitmapOptions.None));
    }

    private void Resize(int width, int height)
    {
        ReleaseBuffers();
        _swapChain!.ResizeBuffers(2, (uint)width, (uint)height, Format.Unknown, ChainFlags).CheckError();
        using (ID3D11Texture2D buffer = _swapChain.GetBuffer<ID3D11Texture2D>(0))
            _backBuffer = _graphics.Wrap(buffer, BitmapOptions.Target | BitmapOptions.CannotDraw);
        (ID3D11Texture2D texture, _scene) = _graphics.CreateTarget(width, height);
        texture.Dispose();
        (_width, _height) = (width, height);
    }

    private void ReleaseBuffers()
    {
        _graphics.Context.Target = null;
        _backBuffer?.Dispose();
        _scene?.Dispose();
        _backBuffer = null;
        _scene = null;
        _width = 0;
        _height = 0;
    }

    private void Render(ClipScene scene, bool hasFrame)
    {
        ID2D1Bitmap1 picture = _frameBitmap;
        if (scene.Tone is { } tone && _mapper is not null)
        {
            if (hasFrame && tone != _mappedTone)
            {
                _mapper.Apply(Frame, _mapped!, tone);
                _mappedTone = tone;
            }

            picture = _mappedBitmap!;
        }

        ID2D1DeviceContext context = _graphics.Context;
        context.Target = _scene;
        context.BeginDraw();
        context.Transform = Matrix3x2.Identity;
        context.Clear(EditorCanvas.Background);
        if (hasFrame)
        {
            Box area = scene.Area;
            context.Transform = scene.View;
            context.PushAxisAlignedClip(new Vortice.RawRectF(area.Left, area.Top, area.Right, area.Bottom), AntialiasMode.Aliased);
            context.DrawBitmap(picture, 1f, scene.Zoom switch
            {
                < 1 => InterpolationMode.HighQualityCubic,
                1 or >= 2 => InterpolationMode.NearestNeighbor,
                _ => InterpolationMode.Linear,
            });
            context.PopAxisAlignedClip();
            context.Transform = Matrix3x2.Identity;
            if (scene.Crop is { } crop)
                DrawCropFrame(scene, crop);
        }

        context.EndDraw().CheckError();

        // On an HDR monitor SDR white is brighter than 1.0, so the finished scene is scaled as a whole.
        float white = scene.White;
        context.Target = _backBuffer;
        context.BeginDraw();
        _brightness.Matrix = new Matrix5x4(white, 0, 0, 0, 0, white, 0, 0, 0, 0, white, 0, 0, 0, 0, 1, 0, 0, 0, 0);
        _brightness.SetInput(0, _scene, true);
        context.DrawImage(_brightness, InterpolationMode.NearestNeighbor, CompositeMode.SourceCopy);
        context.EndDraw().CheckError();
        context.Target = null;
    }

    private void DrawCropFrame(ClipScene scene, Box crop)
    {
        var shade = new Color4(0f, 0f, 0f, 0.65f);
        Box all = ToScreen(scene, scene.Area);
        Box kept = ToScreen(scene, crop);
        Fill(new Box(all.Left, all.Top, all.Right, kept.Top), shade);
        Fill(new Box(all.Left, kept.Bottom, all.Right, all.Bottom), shade);
        Fill(new Box(all.Left, kept.Top, kept.Left, kept.Bottom), shade);
        Fill(new Box(kept.Right, kept.Top, all.Right, kept.Bottom), shade);
        _brush.Color = new Color4(1f, 1f, 1f, 1f);
        _graphics.Context.DrawRectangle(new Rect(kept.Left, kept.Top, kept.Width, kept.Height), _brush, scene.Scale);

        float radius = EditorCanvas.HandleRadius * scene.Scale;
        foreach (Vector2 handle in crop.Handles)
        {
            Vector2 center = Vector2.Transform(handle, scene.View);
            _brush.Color = EditorCanvas.Accent;
            _graphics.Context.FillEllipse(new Ellipse(center, radius + 1.5f * scene.Scale, radius + 1.5f * scene.Scale), _brush);
            _brush.Color = new Color4(1f, 1f, 1f, 1f);
            _graphics.Context.FillEllipse(new Ellipse(center, radius - 0.5f * scene.Scale, radius - 0.5f * scene.Scale), _brush);
        }
    }

    private static Box ToScreen(ClipScene scene, Box box) => Box.FromPoints(
        Vector2.Transform(new Vector2(box.Left, box.Top), scene.View), Vector2.Transform(new Vector2(box.Right, box.Bottom), scene.View));

    private void Fill(Box box, Color4 color)
    {
        if (box.Width <= 0 || box.Height <= 0)
            return;

        _brush.Color = color;
        _graphics.Context.FillRectangle(new Rect(box.Left, box.Top, box.Width, box.Height), _brush);
    }
}
