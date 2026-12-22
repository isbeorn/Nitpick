using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;
using Nitpick.Capture;
using Nitpick.Editor.Interaction;
using Nitpick.Editor.Model;
using Nitpick.Editor.Rendering;
using Nitpick.Imaging;
using Vortice.Direct2D1;
using Vortice.Direct2D1.Effects;
using Vortice.Direct3D11;
using Vortice.DirectWrite;
using Vortice.DXGI;
using Vortice.Mathematics;
using Box = Nitpick.Editor.Model.Box;

namespace Nitpick.Editor.Ui;

/// <summary>
/// The drawing surface. WPF cannot show HDR, so this is a native child window with its own half-float swap chain.
/// It forwards mouse input to the controller and never takes keyboard focus.
/// </summary>
internal sealed class EditorCanvas : HwndHost
{
    /// <summary>Milliseconds after which a frame is drawn even if the monitor does not ask for one, for example while asleep.</summary>
    private const int FrameTimeout = 100;

    /// <summary>Lets the canvas wait until the last frame is on its way to the screen, so frames never queue up.</summary>
    private const SwapChainFlags ChainFlags = SwapChainFlags.FrameLatencyWaitableObject;

    /// <summary>Space for the floating options bar. Reserved even without options, so the image does not jump.</summary>
    internal const float OptionsHeight = 52;

    internal const float HandleRadius = 5;
    internal const float ZoomStep = 1.2f;

    internal static readonly Color4 Background = new(0.014f, 0.014f, 0.016f, 1f);
    internal static readonly Color4 Accent = new(0.05f, 0.35f, 1f, 1f);

    private readonly EditorGraphics _graphics;
    private readonly AnnotationRenderer _renderer;
    private readonly EditorController _controller;
    private readonly ColorMatrix _brightness;
    private readonly ID2D1SolidColorBrush _brush;
    private readonly float _scale;

    private nint _window;
    private IDXGISwapChain3? _swapChain;
    private EventWaitHandle? _frameReady;
    private RegisteredWaitHandle? _frameWait;
    private ID2D1Bitmap1? _backBuffer;
    private ID2D1Bitmap1? _scene;
    private int _width;
    private int _height;
    private bool _drawPending;
    private bool _panning;
    private bool _mouseInside;
    private Vector2 _mouse;
    private float _white = 1;

    /// <param name="scale">Display scaling, for handles and margins.</param>
    internal EditorCanvas(EditorGraphics graphics, AnnotationRenderer renderer, EditorController controller, float scale)
    {
        _graphics = graphics;
        _renderer = renderer;
        _controller = controller;
        _scale = scale;
        _brightness = new ColorMatrix(graphics.Context);
        _brush = graphics.Context.CreateSolidColorBrush(new Color4(1f, 1f, 1f, 1f), null);
        View = new ViewTransform(EditorController.ToBox(controller.Document.Current.Crop), 12 * scale, OptionsHeight * scale);
        controller.Changed += Invalidate;
    }

    /// <summary>
    /// Raised before each frame is drawn. A mouse can report thousands of moves per second, so the toolbar
    /// follows frames instead of moves.
    /// </summary>
    internal event Action? FrameStarting;

    /// <summary>Raised after the zoom changed for any reason.</summary>
    internal event Action? ViewChanged;

    /// <summary>Raised when the canvas is clicked, so the window can take keyboard focus back from toolbar controls.</summary>
    internal event Action? Clicked;

    /// <summary>Raised on a right-click.</summary>
    internal event Action? PaletteRequested;

    /// <summary>Raised when the eyedropper picked a color.</summary>
    internal event Action<RgbColor>? ColorSampled;

    /// <summary>Returns the color the eyedropper would pick at an image position, or null outside the image.</summary>
    internal Func<Vector2, RgbColor?>? Sampler { get; set; }

    internal ViewTransform View { get; }

    /// <summary>The version of the capture shown behind the annotations.</summary>
    internal BaseImage? Image
    {
        get;
        set
        {
            field = value;
            Invalidate();
        }
    }

    /// <summary>Whether the eyedropper is active.</summary>
    internal bool IsSampling { get; private set; }

    /// <summary>Shows the eyedropper until a color is picked.</summary>
    /// <param name="isPressed">Whether the mouse button is already down, so releasing it over the image picks the color.</param>
    internal void StartSampling(bool isPressed)
    {
        IsSampling = true;
        if (isPressed)
            SetCapture(_window);
        Invalidate();
    }

    internal void StopSampling()
    {
        IsSampling = false;
        Invalidate();
    }

    #region View

    internal void Fit() => ChangeView(View.Fit);

    internal void ZoomTo(float zoom) => ChangeView(() => View.ZoomTo(zoom));

    /// <summary>
    /// Schedules one redraw, however often it is called. It runs once the monitor is ready for another frame,
    /// and shows the state at that moment.
    /// </summary>
    internal void Invalidate()
    {
        if (_drawPending || _window == 0)
            return;

        _drawPending = true;
        _frameWait?.Unregister(null);
        _frameWait = ThreadPool.RegisterWaitForSingleObject(
            _frameReady!, (_, _) => Dispatcher.BeginInvoke(DrawPending), null, FrameTimeout, executeOnlyOnce: true);
    }

    /// <summary>
    /// Must not run at <see cref="DispatcherPriority.Input"/> or below: WPF holds that work back while mouse
    /// messages are waiting, which is always the case during a stroke.
    /// </summary>
    private void DrawPending()
    {
        if (_window == 0)
            return;

        if (!_controller.IsDragging)
            UpdateArea();

        // Cleared before the event, so changes made by its handlers are part of this frame or request another.
        _drawPending = false;
        FrameStarting?.Invoke();
        Draw();
    }

    /// <summary>Rereads the brightness of SDR white, which differs between monitors.</summary>
    /// <returns>Whether the canvas is on an HDR monitor.</returns>
    internal bool UpdateMonitor()
    {
        nint handle = MonitorFromWindow(_window, MonitorDefaultToNearest);
        MonitorInfo? monitor = MonitorEnumerator.GetMonitors().Find(m => m.Handle == handle);
        _white = monitor?.SdrWhite ?? 1;
        Invalidate();
        return monitor?.ColorMode == MonitorColorMode.Hdr;
    }

    private void ChangeView(Action change)
    {
        change();
        ViewChanged?.Invoke();
        Invalidate();
    }

    /// <summary>Size of one screen pixel in image pixels.</summary>
    private float PixelSize => 1 / View.Zoom;

    #endregion

    #region Window

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _window = CreateWindowEx(
            0, "static", "Nitpick canvas", WsChild | WsVisible | WsClipSiblings | SsNotify, 0, 0, 1, 1, hwndParent.Handle, 0, 0, 0);
        if (_window == 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());

        using IDXGISwapChain1 swapChain = _graphics.Dxgi.CreateSwapChainForHwnd(_graphics.Device, _window, new SwapChainDescription1(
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
        return new HandleRef(this, _window);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        _controller.Changed -= Invalidate;
        _window = 0;
        _frameWait?.Unregister(null);
        _frameReady?.Dispose();
        ReleaseBuffers();
        _swapChain?.Dispose();
        _brightness.Dispose();
        _brush.Dispose();
        DestroyWindow(hwnd.Handle);
    }

    protected override nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        handled = true;
        switch (msg)
        {
            case WmSize:
                Resize((int)lParam & 0xFFFF, (int)(lParam >> 16) & 0xFFFF);
                return 0;
            case WmPaint:
                ValidateRect(hwnd, 0);
                Draw();
                return 0;
            case WmEraseBackground:
                return 1;
            case WmSetCursor:
                SetCursor(ChooseCursor());
                return 1;
            case WmMouseMove:
                OnMouseMove(ToPoint(lParam));
                return 0;
            case WmMouseLeave:
                _mouseInside = false;
                Invalidate();
                return 0;
            case WmLeftDown:
            case WmLeftDoubleClick:
                OnLeftDown(ToPoint(lParam), msg == WmLeftDoubleClick);
                return 0;
            case WmLeftUp when IsSampling:
                ReleaseCapture();
                _mouse = ToPoint(lParam);
                if (SampleAtMouse() is { } color)
                {
                    StopSampling();
                    ColorSampled?.Invoke(color);
                }

                return 0;
            case WmLeftUp:
                _controller.PointerUp(View.ToImage(ToPoint(lParam)), IsDown(VkShift));
                ReleaseCapture();
                return 0;
            case WmRightUp when IsSampling:
                StopSampling();
                return 0;
            case WmRightUp:
                PaletteRequested?.Invoke();
                return 0;
            case WmMiddleDown:
                _panning = true;
                _mouse = ToPoint(lParam);
                SetCapture(hwnd);
                return 0;
            case WmMiddleUp:
                ReleaseCapture();
                return 0;
            case WmCaptureChanged:
                _panning = false;
                _controller.CancelDrag();
                return 0;
            case WmMouseWheel:
                OnWheel((short)(wParam >> 16) / 120f);
                return 0;
            default:
                handled = false;
                return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
        }
    }

    private void Resize(int width, int height)
    {
        if (width == 0 || height == 0 || (width == _width && height == _height && _scene is not null))
            return;

        (_width, _height) = (width, height);
        ReleaseBuffers();
        _swapChain!.ResizeBuffers(2, (uint)width, (uint)height, Format.Unknown, ChainFlags).CheckError();
        using (ID3D11Texture2D buffer = _swapChain.GetBuffer<ID3D11Texture2D>(0))
            _backBuffer = _graphics.Wrap(buffer, BitmapOptions.Target | BitmapOptions.CannotDraw);
        (ID3D11Texture2D texture, _scene) = _graphics.CreateTarget(width, height);
        texture.Dispose();

        View.Resize(new Vector2(width, height));
        ViewChanged?.Invoke();

        // Drawn at once, because a delayed frame would flicker while the window is resized.
        Draw();
    }

    private void ReleaseBuffers()
    {
        _graphics.Context.Target = null;
        _backBuffer?.Dispose();
        _scene?.Dispose();
        _backBuffer = null;
        _scene = null;
    }

    #endregion

    #region Mouse

    private void OnLeftDown(Vector2 point, bool isDouble)
    {
        Clicked?.Invoke();
        Vector2 position = View.ToImage(point);
        if (IsSampling)
        {
            SetCapture(_window);
            _mouse = point;
            Invalidate();
            return;
        }

        // Quick separate strokes must not count as a double click.
        if (isDouble && _controller.Tool is not (EditorTool.Pencil or EditorTool.Marker))
        {
            _controller.DoubleClick(position, PixelSize);
            return;
        }

        SetCapture(_window);
        _controller.PointerDown(position, PixelSize, IsDown(VkControl), IsDown(VkShift));
    }

    private void OnMouseMove(Vector2 point)
    {
        if (!_mouseInside)
        {
            _mouseInside = true;
            var track = new TrackMouseEventInfo { Size = Marshal.SizeOf<TrackMouseEventInfo>(), Flags = TmeLeave, Window = _window };
            TrackMouseEvent(ref track);
        }

        if (_panning)
            ChangeView(() => View.Pan(point - _mouse));
        _mouse = point;
        _controller.PointerMove(View.ToImage(point), IsDown(VkShift));
        Invalidate();
    }

    private RgbColor? SampleAtMouse()
    {
        bool isInside = _mouse.X >= 0 && _mouse.Y >= 0 && _mouse.X < _width && _mouse.Y < _height;
        Vector2 position = View.ToImage(_mouse);
        return isInside && View.Area.Contains(position) ? Sampler?.Invoke(position) : null;
    }

    private void OnWheel(float steps)
    {
        if (IsDown(VkControl))
            ChangeView(() => View.ZoomTo(View.Zoom * MathF.Pow(ZoomStep, steps), _mouse));
        else
            _controller.StepSize(steps > 0 ? (int)MathF.Ceiling(steps) : (int)MathF.Floor(steps));
    }

    /// <summary>Shows everything while cropping and only the kept part otherwise.</summary>
    private void UpdateArea()
    {
        PixelRect crop = _controller.Document.Current.Crop;
        Box area = _controller.Tool == EditorTool.Crop && Image is { } image
            ? new Box(0, 0, image.Image.Width, image.Image.Height)
            : EditorController.ToBox(crop);
        if (area != View.Area)
            ChangeView(() => View.SetArea(area));
    }

    private bool WouldGrab() => _controller.WouldGrab(View.ToImage(_mouse), PixelSize, IsDown(VkControl));

    private nint ChooseCursor()
    {
        if (IsSampling)
            return LoadCursor(0, IdcCross);
        if (_panning)
            return LoadCursor(0, IdcSizeAll);
        if (!_controller.IsDragging && WouldGrab())
            return LoadCursor(0, _controller.Tool == EditorTool.Text ? IdcIBeam : IdcSizeAll);
        return LoadCursor(0, _controller.Tool switch
        {
            EditorTool.Select => IdcArrow,
            EditorTool.Text => IdcIBeam,
            _ => IdcCross,
        });
    }

    #endregion

    #region Drawing

    private void Draw()
    {
        if (_scene is null || _backBuffer is null || Image is not { } image)
            return;

        ID2D1DeviceContext context = _graphics.Context;
        EditorState state = _controller.Document.Current;
        context.Target = _scene;
        context.BeginDraw();
        context.Transform = Matrix3x2.Identity;
        context.Clear(Background);

        Box area = View.Area;
        context.Transform = View.Matrix;
        context.PushAxisAlignedClip(new Vortice.RawRectF(area.Left, area.Top, area.Right, area.Bottom), AntialiasMode.Aliased);
        Fill(area, new Color4(0.05f, 0.05f, 0.05f, 1f));
        _renderer.Draw(state, image, View.Zoom switch
        {
            < 1 => InterpolationMode.HighQualityCubic,
            1 or >= 2 => InterpolationMode.NearestNeighbor,
            _ => InterpolationMode.Linear,
        });
        context.PopAxisAlignedClip();

        context.Transform = Matrix3x2.Identity;
        if (_controller.Tool == EditorTool.Crop)
            DrawCropFrame(EditorController.ToBox(state.Crop));
        else
            DrawSelection();
        if (IsSampling)
            DrawMagnifier(image);
        else
            DrawCursorPreview();
        context.EndDraw().CheckError();

        // On an HDR monitor SDR white is brighter than 1.0, so the finished scene is scaled as a whole.
        context.Target = _backBuffer;
        context.BeginDraw();
        _brightness.Matrix = new Matrix5x4(_white, 0, 0, 0, 0, _white, 0, 0, 0, 0, _white, 0, 0, 0, 0, 1, 0, 0, 0, 0);
        _brightness.SetInput(0, _scene, true);
        context.DrawImage(_brightness, InterpolationMode.NearestNeighbor, CompositeMode.SourceCopy);
        context.EndDraw().CheckError();
        context.Target = null;

        // Redraws while resizing do not wait for the monitor. Using up their signals here keeps the wait in step.
        while (WaitForSingleObject(_frameReady!.SafeWaitHandle, 0) == 0)
        {
        }

        _swapChain!.Present(0, PresentFlags.None).CheckError();
    }

    private void DrawSelection()
    {
        if (_controller.TextEntry is { } entry)
        {
            DrawCaret(entry);
            return;
        }

        if (_controller.Selected is not { } selected)
            return;

        // Lines and arrows show only their end points; a frame around them would be noise.
        if (selected is not ArrowAnnotation)
            Outline(ToScreen(selected.Bounds.Inflate(3 * _scale * PixelSize)), Accent, _scale);
        foreach (Vector2 handle in selected.Handles)
            DrawHandle(handle);
    }

    private void DrawCropFrame(Box crop)
    {
        var shade = new Color4(0f, 0f, 0f, 0.65f);
        Box all = ToScreen(View.Area);
        Box kept = ToScreen(crop);
        Fill(new Box(all.Left, all.Top, all.Right, kept.Top), shade);
        Fill(new Box(all.Left, kept.Bottom, all.Right, all.Bottom), shade);
        Fill(new Box(all.Left, kept.Top, kept.Left, kept.Bottom), shade);
        Fill(new Box(kept.Right, kept.Top, all.Right, kept.Bottom), shade);
        Outline(kept, new Color4(1f, 1f, 1f, 1f), _scale);
        foreach (Vector2 handle in crop.Handles)
            DrawHandle(handle);
    }

    private void DrawHandle(Vector2 position)
    {
        Vector2 center = Vector2.Transform(position, View.Matrix);
        float radius = HandleRadius * _scale;
        _brush.Color = Accent;
        _graphics.Context.FillEllipse(new Ellipse(center, radius + 1.5f * _scale, radius + 1.5f * _scale), _brush);
        _brush.Color = new Color4(1f, 1f, 1f, 1f);
        _graphics.Context.FillEllipse(new Ellipse(center, radius - 0.5f * _scale, radius - 0.5f * _scale), _brush);
    }

    private void DrawCaret(TextEntry entry)
    {
        (string text, TextFont font, float size, Vector2 corner) = _controller.Document.Current.Find(entry.Id) switch
        {
            TextAnnotation t => (t.Text, t.Font, t.Size, t.Position),
            NumberAnnotation n => (n.Caption, TextFont.Default, n.CaptionSize, n.CaptionPosition),
            _ => ("", TextFont.Default, 0f, Vector2.Zero),
        };
        if (size == 0)
            return;

        using IDWriteTextLayout layout = TextLayouts.Create(text, font, size);
        HitTestMetrics caret = layout.HitTestTextPosition((uint)entry.Caret, false, out Vector2 offset);
        Vector2 top = Vector2.Transform(corner + offset, View.Matrix);
        float width = MathF.Max(2, 2 * _scale);
        var bar = new Box(top.X - width / 2, top.Y, top.X + width / 2, top.Y + caret.Height * View.Zoom);
        Fill(bar.Inflate(_scale), new Color4(0f, 0f, 0f, 0.6f));
        Fill(bar, new Color4(1f, 1f, 1f, 1f));
    }

    /// <summary>Shows the color and real size of the next stroke at the cursor.</summary>
    private void DrawCursorPreview()
    {
        if (!_mouseInside || _panning || _controller.IsDragging || _controller.TextEntry is not null)
            return;
        if (_controller.Tool is EditorTool.Select or EditorTool.Crop or EditorTool.Censor or EditorTool.Text || WouldGrab())
            return;

        ToolStyle style = _controller.Preferences.Styles[_controller.Tool];
        float diameter = _controller.Tool == EditorTool.Number ? style.Size * 1.7f : style.Size;
        float radius = MathF.Max(diameter * View.Zoom / 2, 1);
        _brush.Color = new Color4(RgbColor.Linear(style.Color.R), RgbColor.Linear(style.Color.G), RgbColor.Linear(style.Color.B), 0.7f);
        _graphics.Context.FillEllipse(new Ellipse(_mouse, radius, radius), _brush);
        _brush.Color = new Color4(0f, 0f, 0f, 0.7f);
        _graphics.Context.DrawEllipse(new Ellipse(_mouse, radius + _scale, radius + _scale), _brush, _scale);
        _brush.Color = new Color4(1f, 1f, 1f, 0.9f);
        _graphics.Context.DrawEllipse(new Ellipse(_mouse, radius + 2 * _scale, radius + 2 * _scale), _brush, _scale);
    }

    /// <summary>Shows enlarged pixels next to the cursor, with the color that would be picked in the middle.</summary>
    private void DrawMagnifier(BaseImage image)
    {
        if (SampleAtMouse() is not { } color)
            return;

        const int cells = 11;
        float cell = MathF.Round(11 * _scale);
        float side = cells * cell;
        float label = 28 * _scale;
        float gap = 18 * _scale;
        float left = _mouse.X + gap + side <= _width ? _mouse.X + gap : _mouse.X - gap - side;
        float top = _mouse.Y + gap + side + label <= _height ? _mouse.Y + gap : _mouse.Y - gap - side - label;
        var lens = new Box(left, top, left + side, top + side);
        var bar = new Box(left, top + side, left + side, top + side + label);

        ID2D1DeviceContext context = _graphics.Context;
        Fill(lens, Background);
        Vector2 position = View.ToImage(_mouse);
        var first = new Vector2(MathF.Floor(position.X) - cells / 2, MathF.Floor(position.Y) - cells / 2);
        context.PushAxisAlignedClip(new Vortice.RawRectF(lens.Left, lens.Top, lens.Right, lens.Bottom), AntialiasMode.Aliased);
        context.Transform = Matrix3x2.CreateTranslation(-first) * Matrix3x2.CreateScale(cell) * Matrix3x2.CreateTranslation(left, top);
        context.DrawBitmap(image.Bitmap, 1f, InterpolationMode.NearestNeighbor);
        context.Transform = Matrix3x2.Identity;
        context.PopAxisAlignedClip();

        var white = new Color4(1f, 1f, 1f, 1f);
        var black = new Color4(0f, 0f, 0f, 1f);
        var center = new Box(left + cells / 2 * cell, top + cells / 2 * cell, left + (cells / 2 + 1) * cell, top + (cells / 2 + 1) * cell);
        Outline(center.Inflate(_scale), black, _scale);
        Outline(center, white, _scale);

        Fill(bar, new Color4(RgbColor.Linear(color.R), RgbColor.Linear(color.G), RgbColor.Linear(color.B), 1f));
        using IDWriteTextLayout layout = TextLayouts.Create(color.ToString(), TextFont.Default, 14 * _scale);
        TextMetrics text = layout.Metrics;
        _brush.Color = color.IsLight ? black : white;
        context.DrawTextLayout(new Vector2(left + (side - text.Width) / 2, bar.Top + (label - text.Height) / 2), layout, _brush);
        Outline(new Box(left, top, bar.Right, bar.Bottom), white, _scale);
    }

    private Box ToScreen(Box box) => Box.FromPoints(
        Vector2.Transform(new Vector2(box.Left, box.Top), View.Matrix), Vector2.Transform(new Vector2(box.Right, box.Bottom), View.Matrix));

    private void Fill(Box box, Color4 color)
    {
        if (box.Width <= 0 || box.Height <= 0)
            return;

        _brush.Color = color;
        _graphics.Context.FillRectangle(new Rect(box.Left, box.Top, box.Width, box.Height), _brush);
    }

    private void Outline(Box box, Color4 color, float width)
    {
        _brush.Color = color;
        _graphics.Context.DrawRectangle(new Rect(box.Left, box.Top, box.Width, box.Height), _brush, width);
    }

    #endregion

    #region Native declarations

    private const int WsChild = 0x40000000;
    private const int WsVisible = 0x10000000;
    private const int WsClipSiblings = 0x04000000;
    private const int SsNotify = 0x100;
    private const int WmSize = 0x0005;
    private const int WmPaint = 0x000F;
    private const int WmEraseBackground = 0x0014;
    private const int WmSetCursor = 0x0020;
    private const int WmMouseMove = 0x0200;
    private const int WmLeftDown = 0x0201;
    private const int WmLeftUp = 0x0202;
    private const int WmLeftDoubleClick = 0x0203;
    private const int WmRightUp = 0x0205;
    private const int WmMiddleDown = 0x0207;
    private const int WmMiddleUp = 0x0208;
    private const int WmMouseWheel = 0x020A;
    private const int WmCaptureChanged = 0x0215;
    private const int WmMouseLeave = 0x02A3;
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const uint TmeLeave = 2;
    private const uint MonitorDefaultToNearest = 2;
    private const nint IdcArrow = 32512;
    private const nint IdcIBeam = 32513;
    private const nint IdcCross = 32515;
    private const nint IdcSizeAll = 32646;

    private static Vector2 ToPoint(nint lParam) => new((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));

    private static bool IsDown(int key) => GetKeyState(key) < 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct TrackMouseEventInfo
    {
        public int Size;
        public uint Flags;
        public nint Window;
        public uint HoverTime;
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(
        int exStyle, string className, string name, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);

    /// <summary>Unlike <see cref="WaitHandle.WaitOne()"/>, this never runs message handlers in the middle of a frame.</summary>
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);

    [DllImport("user32.dll")]
    private static extern bool ValidateRect(nint window, nint rect);

    [DllImport("user32.dll")]
    private static extern nint SetCapture(nint window);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "LoadCursorW")]
    private static extern nint LoadCursor(nint instance, nint name);

    [DllImport("user32.dll")]
    private static extern nint SetCursor(nint cursor);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int key);

    [DllImport("user32.dll")]
    private static extern bool TrackMouseEvent(ref TrackMouseEventInfo info);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    #endregion
}
