using System.Diagnostics.CodeAnalysis;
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
    private readonly FrameToneMapper? _mapper;
    private readonly ColorMatrix _brightness;
    private readonly ID2D1SolidColorBrush _brush;

    private PreviewSize _size;
    private ID2D1Bitmap1 _frameBitmap;

    /// <summary>The tone mapped frame, which only exists while it is shown.</summary>
    private ID3D11Texture2D? _mapped;
    private ID2D1Bitmap1? _mappedBitmap;
    private ToneMapSettings? _mappedTone;
    private IDXGISwapChain3? _swapChain;
    private EventWaitHandle? _frameReady;
    private ID2D1Bitmap1? _backBuffer;
    private ID2D1Bitmap1? _scene;
    private int _width;
    private int _height;

    /// <param name="device">From <see cref="VideoDevice.Create"/>. Released with the surface.</param>
    internal ClipSurface(ID3D11Device device, ClipInfo info, float sdrWhiteNits, PreviewSize size)
    {
        _graphics = new EditorGraphics(device);
        _info = info;
        _sdrWhiteNits = sdrWhiteNits;
        _lock = device.ImmediateContext.QueryInterface<ID3D11Multithread>();
        CreateFrame(size);
        if (info.IsHdr)
            _mapper = new FrameToneMapper(device, sdrWhiteNits);
        _brightness = new ColorMatrix(_graphics.Context);
        _brush = _graphics.Context.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f), null);
    }

    /// <summary>Where the current frame is decoded to, reduced to <see cref="Size"/>.</summary>
    internal ID3D11Texture2D Frame { get; private set; }

    /// <summary>The resolution of <see cref="Frame"/>. Changing it replaces the texture, so the frame has to be decoded again.</summary>
    internal PreviewSize Size
    {
        get => _size;
        set
        {
            ReleaseFrame();
            CreateFrame(value);
            FreeReleased();
        }
    }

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

    /// <summary>Creates a texture that can hold a frame.</summary>
    internal ID3D11Texture2D CreateTexture(PreviewSize size)
    {
        (int width, int height) = _info.SizeAt((int)size);
        return _graphics.Device.CreateTexture2D(new Texture2DDescription(
            EditorGraphics.PixelFormat, (uint)width, (uint)height, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget));
    }

    /// <summary>Frees the memory of released textures now. Direct3D would keep them until it has something else to draw.</summary>
    internal void FreeReleased() => _graphics.Device.ImmediateContext.Flush();

    /// <summary>Copies a part of a frame to memory.</summary>
    internal LinearImage Read(ID3D11Texture2D frame, PixelRect region)
    {
        _lock.Enter();
        try
        {
            return _graphics.ReadBack(frame, _sdrWhiteNits, region);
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
        ReleaseFrame();

        // Direct3D destroys objects late; without this the memory would stay in use after the window is gone.
        _graphics.Device.ImmediateContext.ClearState();
        _graphics.Device.ImmediateContext.Flush();
        _lock.Dispose();
        _graphics.Dispose();
    }

    [MemberNotNull(nameof(Frame), nameof(_frameBitmap))]
    private void CreateFrame(PreviewSize size)
    {
        _size = size;
        Frame = CreateTexture(size);
        _frameBitmap = _graphics.Wrap(Frame, BitmapOptions.None);
    }

    private void ReleaseFrame()
    {
        ReleaseMapped();
        _frameBitmap.Dispose();
        Frame.Dispose();
    }

    private void ReleaseMapped()
    {
        _mappedBitmap?.Dispose();
        _mapped?.Dispose();
        _mappedBitmap = null;
        _mapped = null;
        _mappedTone = null;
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
            if (_mapped is null)
            {
                _mapped = CreateTexture(_size);
                _mappedBitmap = _graphics.Wrap(_mapped, BitmapOptions.None);
            }

            if (hasFrame && tone != _mappedTone)
            {
                _mapper.Apply(Frame, _mapped, tone);
                _mappedTone = tone;
            }

            picture = _mappedBitmap!;
        }
        else
        {
            ReleaseMapped();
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
            var reduction = (int)_size;
            context.Transform = Matrix3x2.CreateScale(reduction) * scene.View;
            context.DrawBitmap(picture, 1f, (scene.Zoom * reduction) switch
            {
                < 1 => InterpolationMode.HighQualityCubic,
                1 => InterpolationMode.NearestNeighbor,

                // Only the pixels of the recording itself are worth seeing one by one.
                >= 2 when _size == PreviewSize.Full => InterpolationMode.NearestNeighbor,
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
