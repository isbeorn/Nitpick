using System.Runtime.InteropServices;

namespace Nitpick.App;

/// <summary>A hidden window that receives global hotkeys and owns the clipboard.</summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint NoRepeat = 0x4000;
    private static readonly nint MessageOnly = -3;

    private readonly List<CaptureCommand> _registered = [];

    internal HotkeyWindow()
    {
        CreateHandle(new CreateParams { Caption = "Nitpick hotkeys", Parent = MessageOnly });
    }

    internal event Action<CaptureCommand>? Pressed;

    /// <summary>Replaces all registered hotkeys and returns those another app already owns.</summary>
    internal List<Hotkey> Register(Dictionary<Hotkey, CaptureCommand> hotkeys)
    {
        UnregisterAll();
        var failed = new List<Hotkey>();
        foreach ((Hotkey hotkey, CaptureCommand command) in hotkeys)
        {
            // Failed registrations keep their slot so ids stay equal to list positions.
            _registered.Add(command);
            if (!RegisterHotKey(Handle, _registered.Count, (uint)hotkey.Modifiers | NoRepeat, (uint)hotkey.Key))
                failed.Add(hotkey);
        }

        return failed;
    }

    public void Dispose()
    {
        UnregisterAll();
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && (int)m.WParam is var id && id >= 1 && id <= _registered.Count)
        {
            Pressed?.Invoke(_registered[id - 1]);
            return;
        }

        base.WndProc(ref m);
    }

    private void UnregisterAll()
    {
        for (int id = 1; id <= _registered.Count; id++)
            UnregisterHotKey(Handle, id);
        _registered.Clear();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint window, int id);
}
