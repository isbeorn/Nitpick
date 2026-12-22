using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Nitpick.App;

/// <summary>Tells when another window gets the focus. Belongs to the UI thread.</summary>
internal sealed class ForegroundHook : IDisposable
{
    private const uint ForegroundChanged = 3;

    /// <summary>Kept here, because Windows does not keep the delegate alive.</summary>
    private readonly WinEventHandler _handler;
    private readonly nint _hook;

    internal ForegroundHook(Action changed)
    {
        _handler = (_, _, _, _, _, _, _) => changed();
        _hook = SetWinEventHook(ForegroundChanged, ForegroundChanged, 0, _handler, 0, 0, 0);
        if (_hook == 0)
            throw new Win32Exception("Windows does not tell when the active window changes.");
    }

    public void Dispose() => UnhookWinEvent(_hook);

    private delegate void WinEventHandler(nint hook, uint type, nint window, int item, int child, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(
        uint first, uint last, nint module, WinEventHandler handler, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(nint hook);
}
