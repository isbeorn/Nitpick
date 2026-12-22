using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Nitpick.Capture;
using Nitpick.Editor.Interaction;
using Nitpick.Editor.Ui;
using Nitpick.Imaging;
using Box = Nitpick.Editor.Model.Box;

namespace Nitpick.Editor.Clips;

/// <summary>
/// The video surface: a native child window, because WPF cannot show HDR. It handles zoom, panning, and cropping
/// with the mouse, and describes what to draw. The video thread draws it.
/// </summary>
internal sealed class ClipCanvas : HwndHost
{
    /// <summary>How close to a crop handle a drag grabs it, in screen pixels at 100% scaling.</summary>
    private const float GrabDistance = 10;

    /// <summary>Shorter drags are clicks and change nothing.</summary>
    private const float DragThreshold = 4;

    private readonly int _pictureWidth;
    private readonly int _pictureHeight;

    private nint _window;
    private int _width;
    private int _height;
    private float _white = 1;
    private PixelRect _crop;
    private ToneMapSettings? _tone;
    private bool _panning;
    private Vector2 _mouse;
    private CropDrag? _drag;

    /// <param name="scale">Display scaling, for handles and margins.</param>
    internal ClipCanvas(int pictureWidth, int pictureHeight, float scale)
    {
        _pictureWidth = pictureWidth;
        _pictureHeight = pictureHeight;
        _crop = new PixelRect(0, 0, pictureWidth, pictureHeight);
        Scale = scale;
        View = new ViewTransform(EditorController.ToBox(_crop), 12 * scale, top: 0);
    }

    /// <summary>The native window exists and can be drawn into.</summary>
    internal event Action<nint>? Created;

    internal event Action<ClipScene>? SceneChanged;

    /// <summary>Raised after the zoom changed for any reason.</summary>
    internal event Action? ViewChanged;

    /// <summary>Raised when the canvas is clicked, so the window can take keyboard focus back.</summary>
    internal event Action? Clicked;

    /// <summary>The user dragged the crop.</summary>
    internal event Action<PixelRect>? CropDragged;

    internal ViewTransform View { get; }

    internal float Scale { get; set; }

    internal bool IsCropping { get; private set; }

    /// <summary>Shape that dragging keeps.</summary>
    internal CropAspect Aspect { get; set; }

    /// <summary>Changes what is shown.</summary>
    /// <param name="cropping">Shows the whole picture with the crop on it, instead of only the cropped part.</param>
    /// <param name="tone">How to tone map the video, or null to show it as it is.</param>
    internal void Update(PixelRect crop, bool cropping, ToneMapSettings? tone)
    {
        _crop = crop;
        _tone = tone;
        IsCropping = cropping;

        // Following the crop while it is dragged would move the picture under the cursor.
        Box area = cropping ? new Box(0, 0, _pictureWidth, _pictureHeight) : EditorController.ToBox(crop);
        View.SetArea(area, cropping ? EditorCanvas.OptionsHeight * Scale : 0);
        ViewChanged?.Invoke();
        PostScene();
    }

    /// <summary>Rereads the brightness of SDR white, which differs between monitors.</summary>
    /// <returns>Whether the canvas is on an HDR monitor.</returns>
    internal bool UpdateMonitor()
    {
        nint handle = MonitorFromWindow(_window, MonitorDefaultToNearest);
        MonitorInfo? monitor = MonitorEnumerator.GetMonitors().Find(m => m.Handle == handle);
        _white = monitor?.SdrWhite ?? 1;
        PostScene();
        return monitor?.ColorMode == MonitorColorMode.Hdr;
    }

    internal void Fit() => ChangeView(View.Fit);

    internal void ZoomTo(float zoom) => ChangeView(() => View.ZoomTo(zoom));

    private void ChangeView(Action change)
    {
        change();
        ViewChanged?.Invoke();
        PostScene();
    }

    private void PostScene()
    {
        if (_window == 0 || _width == 0 || _height == 0)
            return;

        SceneChanged?.Invoke(new ClipScene(
            _width, _height, View.Matrix, View.Zoom, View.Area, IsCropping ? EditorController.ToBox(_crop) : null, Scale, _white, _tone));
    }

    #region Window

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _window = CreateWindowEx(
            0, "static", "Nitpick video", WsChild | WsVisible | WsClipSiblings | SsNotify, 0, 0, 1, 1, hwndParent.Handle, 0, 0, 0);
        if (_window == 0)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());

        Created?.Invoke(_window);
        return new HandleRef(this, _window);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        _window = 0;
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
                PostScene();
                return 0;
            case WmEraseBackground:
                return 1;
            case WmSetCursor:
                SetCursor(ChooseCursor());
                return 1;
            case WmMouseMove:
                OnMouseMove(ToPoint(lParam));
                return 0;
            case WmLeftDown:
            case WmLeftDoubleClick:
                OnLeftDown(ToPoint(lParam), msg == WmLeftDoubleClick);
                return 0;
            case WmLeftUp:
                _drag = null;
                ReleaseCapture();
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

                // Still dragging means the mouse was taken away, so the drag does not count.
                if (_drag is { } drag)
                {
                    _drag = null;
                    CropDragged?.Invoke(drag.Before);
                }

                return 0;
            case WmMouseWheel:
                float steps = (short)(wParam >> 16) / 120f;
                ChangeView(() => View.ZoomTo(View.Zoom * MathF.Pow(EditorCanvas.ZoomStep, steps), _mouse));
                return 0;
            default:
                handled = false;
                return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
        }
    }

    private void Resize(int width, int height)
    {
        if (width == 0 || height == 0)
            return;

        (_width, _height) = (width, height);
        View.Resize(new Vector2(width, height));
        ViewChanged?.Invoke();
        PostScene();
    }

    #endregion

    #region Mouse

    private void OnLeftDown(Vector2 point, bool isDouble)
    {
        Clicked?.Invoke();
        if (!IsCropping)
            return;

        if (isDouble)
        {
            CropDragged?.Invoke(new PixelRect(0, 0, _pictureWidth, _pictureHeight));
            return;
        }

        Vector2 position = View.ToImage(point);
        _drag = new CropDrag(_crop, position, FindHandle(position), IsInsideMovable(position));
        SetCapture(_window);
    }

    private void OnMouseMove(Vector2 point)
    {
        if (_panning)
            ChangeView(() => View.Pan(point - _mouse));
        _mouse = point;
        if (_drag is not { } drag)
            return;

        Vector2 to = View.ToImage(point);
        if (!drag.Moved && Vector2.Distance(to, drag.Start) * View.Zoom < DragThreshold * Scale)
            return;

        drag.Moved = true;
        float? ratio = CropMath.Ratio(Aspect, _pictureWidth, _pictureHeight) ?? (IsDown(VkShift) ? 1 : null);
        PixelRect crop;
        if (drag.Handle is { } handle)
        {
            // Keeps the handle where it was grabbed, not centered on the cursor.
            Vector2 offset = EditorController.ToBox(drag.Before).Handles[handle] - drag.Start;
            crop = CropMath.Resize(drag.Before, handle, to + offset, ratio, _pictureWidth, _pictureHeight);
        }
        else if (drag.Moves)
        {
            crop = CropMath.Move(drag.Before, to - drag.Start, _pictureWidth, _pictureHeight);
        }
        else
        {
            crop = CropMath.Draw(drag.Start, to, ratio, _pictureWidth, _pictureHeight);
        }

        CropDragged?.Invoke(crop);
    }

    private int? FindHandle(Vector2 position)
    {
        IReadOnlyList<Vector2> handles = EditorController.ToBox(_crop).Handles;
        int? nearest = null;
        float distance = GrabDistance * Scale / View.Zoom;
        for (int i = 0; i < handles.Count; i++)
        {
            float d = Vector2.Distance(position, handles[i]);
            if (d <= distance)
            {
                nearest = i;
                distance = d;
            }
        }

        return nearest;
    }

    /// <summary>Whether dragging from here moves the crop. A crop of everything cannot move, so a new one is drawn.</summary>
    private bool IsInsideMovable(Vector2 position) =>
        (_crop.Width < _pictureWidth || _crop.Height < _pictureHeight) && EditorController.ToBox(_crop).Contains(position);

    private nint ChooseCursor()
    {
        if (_panning)
            return LoadCursor(0, IdcSizeAll);
        if (!IsCropping)
            return LoadCursor(0, IdcArrow);
        if (_drag is { } drag)
            return LoadCursor(0, drag.Handle is null && !drag.Moves ? IdcCross : IdcSizeAll);

        Vector2 position = View.ToImage(_mouse);
        return LoadCursor(0, FindHandle(position) is not null || IsInsideMovable(position) ? IdcSizeAll : IdcCross);
    }

    #endregion

    /// <param name="Before">The crop when the drag started.</param>
    /// <param name="Start">Where the drag started, in recording pixels.</param>
    /// <param name="Handle">The handle being dragged, or null.</param>
    /// <param name="Moves">Without a handle, whether the crop moves. Otherwise a new one is drawn.</param>
    private sealed record CropDrag(PixelRect Before, Vector2 Start, int? Handle, bool Moves)
    {
        public bool Moved { get; set; }
    }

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
    private const int WmMiddleDown = 0x0207;
    private const int WmMiddleUp = 0x0208;
    private const int WmMouseWheel = 0x020A;
    private const int WmCaptureChanged = 0x0215;
    private const int VkShift = 0x10;
    private const uint MonitorDefaultToNearest = 2;
    private const nint IdcArrow = 32512;
    private const nint IdcCross = 32515;
    private const nint IdcSizeAll = 32646;

    private static Vector2 ToPoint(nint lParam) => new((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF));

    private static bool IsDown(int key) => GetKeyState(key) < 0;

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(
        int exStyle, string className, string name, int style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);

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
    private static extern nint MonitorFromWindow(nint window, uint flags);

    #endregion
}
