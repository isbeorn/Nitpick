namespace Nitpick.App;

/// <summary>A key combination.</summary>
internal readonly record struct Hotkey(HotkeyModifiers Modifiers, Keys Key)
{
    /// <summary>Parses text such as <c>Ctrl+Shift+PrintScreen</c>.</summary>
    /// <exception cref="FormatException">The text names an unknown key or no key.</exception>
    internal static Hotkey Parse(string text)
    {
        var modifiers = HotkeyModifiers.None;
        Keys key = Keys.None;
        foreach (string part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            HotkeyModifiers modifier = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => HotkeyModifiers.Control,
                "SHIFT" => HotkeyModifiers.Shift,
                "ALT" => HotkeyModifiers.Alt,
                "WIN" or "WINDOWS" => HotkeyModifiers.Windows,
                _ => HotkeyModifiers.None,
            };
            if (modifier != HotkeyModifiers.None)
            {
                modifiers |= modifier;
                continue;
            }

            if (key != Keys.None || !TryParseKey(part, out key))
                throw new FormatException(Strings.FormatInvalidHotkey(text));
        }

        return key == Keys.None ? throw new FormatException(Strings.FormatInvalidHotkey(text)) : new Hotkey(modifiers, key);
    }

    /// <summary>
    /// Whether the key is needed for typing or navigation and has no modifier that makes it a shortcut.
    /// Registering it would take the key away from every app.
    /// </summary>
    internal bool BlocksTyping => !HelperProtocol.IsShortcut((uint)Modifiers, (uint)Key);

    /// <summary>The combination in the language of the user.</summary>
    internal string DisplayText => Join(Strings.KeyCtrl, Strings.KeyAlt, Strings.KeyShift, Strings.KeyWin, Key switch
    {
        Keys.PrintScreen => Strings.KeyPrintScreen,
        Keys.PageUp => Strings.KeyPageUp,
        Keys.PageDown => Strings.KeyPageDown,
        Keys.Enter => Strings.KeyEnter,
        Keys.CapsLock => Strings.KeyCapsLock,
        Keys.Space => Strings.KeySpace,
        Keys.Insert => Strings.KeyInsert,
        Keys.Delete => Strings.KeyDelete,
        Keys.Home => Strings.KeyHome,
        Keys.End => Strings.KeyEnd,
        Keys.Left => Strings.KeyLeft,
        Keys.Right => Strings.KeyRight,
        Keys.Up => Strings.KeyUp,
        Keys.Down => Strings.KeyDown,
        _ => KeyName,
    });

    /// <summary>Returns text that <see cref="Parse"/> understands.</summary>
    public override string ToString() => Join("Ctrl", "Alt", "Shift", "Win", KeyName);

    // Some keys have several names, and Enum.ToString does not always pick the familiar one.
    private string KeyName => Key switch
    {
        Keys.PrintScreen => "PrintScreen",
        Keys.PageUp => "PageUp",
        Keys.PageDown => "PageDown",
        Keys.Enter => "Enter",
        Keys.CapsLock => "CapsLock",
        >= Keys.D0 and <= Keys.D9 => ((char)Key).ToString(),
        _ => Key.ToString(),
    };

    private string Join(string control, string alt, string shift, string windows, string key)
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
            parts.Add(control);
        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
            parts.Add(alt);
        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
            parts.Add(shift);
        if (Modifiers.HasFlag(HotkeyModifiers.Windows))
            parts.Add(windows);
        parts.Add(key);
        return string.Join('+', parts);
    }

    private static bool TryParseKey(string name, out Keys key)
    {
        if (name.Equals("PrtScn", StringComparison.OrdinalIgnoreCase))
        {
            key = Keys.PrintScreen;
            return true;
        }

        // Enum.TryParse would read digits as raw key codes and accept lists such as "A,B".
        if (name.Length == 1 && char.IsAsciiDigit(name[0]))
        {
            key = Keys.D0 + (name[0] - '0');
            return true;
        }

        key = Keys.None;
        return name.All(char.IsAsciiLetterOrDigit)
            && !name.All(char.IsAsciiDigit)
            && Enum.TryParse(name, ignoreCase: true, out key)
            && (key & Keys.Modifiers) == 0;
    }
}
