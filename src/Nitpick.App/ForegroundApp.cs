using System.Runtime.InteropServices;
using Nitpick.Capture;
using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>The window the user is working in.</summary>
/// <param name="Executable">Full path, or null if Windows does not reveal it.</param>
/// <param name="Bounds">Visible bounds in physical pixels, without the invisible resize border.</param>
internal sealed record ForegroundApp(string? Executable, int ProcessId, PixelRect Bounds, bool IsFullscreen)
{
    private const int ExtendedFrameBounds = 9;
    private const int Cloaked = 14;
    private const int StyleIndex = -16;
    private const long CaptionStyle = 0x00C00000;
    private const uint QueryLimitedInformation = 0x1000;

    private static readonly string[] ShellClasses =
        ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "XamlExplorerHostIslandWindow"];

    /// <summary>Returns what identifies the foreground window and its place. Much faster than <see cref="Inspect"/>.</summary>
    internal static (nint Window, PixelRect Bounds) Peek()
    {
        nint window = GetForegroundWindow();
        return GetWindowRect(window, out Rect rect)
            ? (window, new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top))
            : (window, default);
    }

    /// <summary>Returns the foreground app, or null if the desktop or another part of the shell is active.</summary>
    internal static ForegroundApp? Inspect(IReadOnlyList<MonitorInfo> monitors)
    {
        nint window = GetForegroundWindow();
        if (window == 0 || ShellClasses.Contains(GetClass(window)))
            return null;
        if (DwmGetWindowAttribute(window, Cloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return null;
        if (DwmGetWindowAttribute(window, ExtendedFrameBounds, out Rect rect, Marshal.SizeOf<Rect>()) != 0)
            return null;

        var bounds = new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

        // With an auto-hiding taskbar a maximized window also covers its monitor, but it keeps its title bar.
        bool maximized = IsZoomed(window) && (GetWindowLongPtr(window, StyleIndex) & CaptionStyle) == CaptionStyle;
        bool covers = monitors.Any(m => bounds.Intersect(m.Bounds) == m.Bounds);
        _ = GetWindowThreadProcessId(window, out uint processId);
        return new ForegroundApp(GetExecutable(window), (int)processId, bounds, covers && !maximized);
    }

    private static unsafe string GetClass(nint window)
    {
        Span<char> buffer = stackalloc char[256];
        fixed (char* pointer = buffer)
            return new string(buffer[..GetClassName(window, pointer, buffer.Length)]);
    }

    /// <summary>Returns the full path of the app a window belongs to, or null if Windows does not reveal it.</summary>
    internal static unsafe string? GetExecutable(nint window)
    {
        _ = GetWindowThreadProcessId(window, out uint processId);
        nint process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process == 0)
            return null;

        try
        {
            Span<char> buffer = stackalloc char[1024];
            int length = buffer.Length;
            fixed (char* pointer = buffer)
                return QueryFullProcessImageName(process, 0, pointer, ref length) ? new string(buffer[..length]) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    #region Native declarations

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(nint window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static extern unsafe int GetClassName(nint window, char* name, int capacity);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out Rect value, int size);

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    private static extern unsafe bool QueryFullProcessImageName(nint process, uint flags, char* name, ref int length);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);

    #endregion
}
