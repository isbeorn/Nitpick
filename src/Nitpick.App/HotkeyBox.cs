using System.Windows;
using System.Windows.Input;
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Nitpick.App;

/// <summary>A button that records the next key combination pressed after a click.</summary>
internal sealed class HotkeyBox : Button
{
    private string _hotkey = "";

    public HotkeyBox()
    {
        SetResourceReference(StyleProperty, typeof(Button));
        LostKeyboardFocus += (_, _) => StopRecording();
        ShowHotkey();
    }

    /// <summary>Raised when recording starts or stops. Global hotkeys must be released meanwhile.</summary>
    internal event Action<bool>? RecordingChanged;

    /// <summary>Raised with the new combination.</summary>
    internal event Action<string>? Recorded;

    /// <summary>Raised with an explanation when a combination cannot be used.</summary>
    internal event Action<string>? Rejected;

    internal bool IsRecording { get; private set; }

    /// <summary>The combination in settings format. Empty means unassigned.</summary>
    internal string Hotkey
    {
        get => _hotkey;
        set
        {
            _hotkey = value;
            ShowHotkey();
        }
    }

    protected override void OnClick()
    {
        base.OnClick();
        if (IsRecording)
            return;

        IsRecording = true;
        Focus();
        ShowHotkey();
        RecordingChanged?.Invoke(true);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!IsRecording)
            return;

        e.Handled = true;
        if (GetKey(e) == Key.Escape)
            StopRecording();
        else
            Record(GetKey(e));
    }

    /// <summary>Windows reports PrtScn only when it is released.</summary>
    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        if (!IsRecording)
            return;

        e.Handled = true;
        if (GetKey(e) == Key.PrintScreen)
            Record(Key.PrintScreen);
    }

    private static Key GetKey(KeyEventArgs e) => e.Key == Key.System ? e.SystemKey : e.Key;

    private void Record(Key key)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin or Key.None or Key.ImeProcessed or Key.DeadCharProcessed)
            return;

        var modifiers = HotkeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            modifiers |= HotkeyModifiers.Control;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            modifiers |= HotkeyModifiers.Shift;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            modifiers |= HotkeyModifiers.Alt;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin))
            modifiers |= HotkeyModifiers.Windows;

        var hotkey = new Hotkey(modifiers, (Keys)KeyInterop.VirtualKeyFromKey(key));
        if (hotkey.BlocksTyping)
        {
            Rejected?.Invoke(Strings.FormatHotkeyBlocksTyping(hotkey.DisplayText));
            return;
        }

        _hotkey = hotkey.ToString();
        StopRecording();
        Recorded?.Invoke(_hotkey);
    }

    private void StopRecording()
    {
        if (!IsRecording)
            return;

        IsRecording = false;
        ShowHotkey();
        RecordingChanged?.Invoke(false);
    }

    private void ShowHotkey() => Content = IsRecording ? Strings.PressKeys : _hotkey.Length == 0 ? Strings.HotkeyNotSet : Nitpick.App.Hotkey.Parse(_hotkey).DisplayText;
}
