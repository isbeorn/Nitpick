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
                throw new FormatException($"\"{text}\" is not a valid hotkey.");
        }

        return key == Keys.None ? throw new FormatException($"\"{text}\" is not a valid hotkey.") : new Hotkey(modifiers, key);
    }

    /// <summary>
    /// Whether the key is needed for typing or navigation and has no modifier that makes it a shortcut.
    /// Registering it would take the key away from every app.
    /// </summary>
    internal bool BlocksTyping =>
        (Modifiers & ~HotkeyModifiers.Shift) == 0
        && Key is not ((>= Keys.F1 and <= Keys.F24) or Keys.PrintScreen or Keys.Pause or Keys.Scroll or >= Keys.BrowserBack and <= Keys.LaunchApplication2);

    /// <summary>Returns text that <see cref="Parse"/> understands.</summary>
    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
            parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
            parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
            parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Windows))
            parts.Add("Win");

        // Some keys have several names, and Enum.ToString does not always pick the familiar one.
        parts.Add(Key switch
        {
            Keys.PrintScreen => "PrintScreen",
            Keys.PageUp => "PageUp",
            Keys.PageDown => "PageDown",
            Keys.Enter => "Enter",
            Keys.CapsLock => "CapsLock",
            >= Keys.D0 and <= Keys.D9 => ((char)Key).ToString(),
            _ => Key.ToString(),
        });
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
