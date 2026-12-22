using System.Runtime.InteropServices;

namespace Nitpick.App;

/// <summary>
/// A hidden window that receives global hotkeys and owns the clipboard. It also publishes the hotkeys for the helper
/// that catches them over administrator windows.
/// </summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint NoRepeat = 0x4000;
    private static readonly nint MessageOnly = -3;

    private readonly List<(Hotkey Hotkey, CaptureCommand Command)> _registered = [];

    internal HotkeyWindow()
    {
        CreateHandle(new CreateParams { Caption = HelperProtocol.WindowTitle, Parent = MessageOnly });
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
            _registered.Add((hotkey, command));
            if (!RegisterHotKey(Handle, _registered.Count, (uint)hotkey.Modifiers | NoRepeat, (uint)hotkey.Key))
                failed.Add(hotkey);
            else if (hotkey != new Hotkey(HotkeyModifiers.None, Keys.PrintScreen) || !PrintScreenKey.OpensSnippingTool)
                SetProp(Handle, PropertyOf(hotkey), _registered.Count);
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
            Pressed?.Invoke(_registered[id - 1].Command);
            return;
        }

        base.WndProc(ref m);
    }

    private void UnregisterAll()
    {
        for (int id = 1; id <= _registered.Count; id++)
        {
            UnregisterHotKey(Handle, id);
            RemoveProp(Handle, PropertyOf(_registered[id - 1].Hotkey));
        }

        _registered.Clear();
    }

    private static nint PropertyOf(Hotkey hotkey) => HelperProtocol.PropertyOf((uint)hotkey.Modifiers, (uint)hotkey.Key);

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll", EntryPoint = "SetPropW")]
    private static extern bool SetProp(nint window, nint name, nint value);

    [DllImport("user32.dll", EntryPoint = "RemovePropW")]
    private static extern nint RemoveProp(nint window, nint name);
}
