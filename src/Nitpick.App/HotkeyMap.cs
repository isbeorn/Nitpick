namespace Nitpick.App;

/// <summary>Turns hotkey settings into the combinations to register.</summary>
internal static class HotkeyMap
{
    /// <param name="withHindsight">Includes the key of Hindsight.</param>
    /// <exception cref="FormatException">A setting is not a valid hotkey.</exception>
    internal static Dictionary<Hotkey, CaptureCommand> Build(AppSettings app, bool withHindsight = true)
    {
        HotkeySettings settings = app.Hotkeys;
        var map = new Dictionary<Hotkey, CaptureCommand>();
        Add(settings.Capture, CaptureCommand.Automatic);
        Add(settings.AlternateCapture, CaptureCommand.Alternate);
        Add(settings.ActiveWindow, CaptureCommand.ActiveWindow);
        Add(settings.RepeatRegion, CaptureCommand.RepeatRegion);
        Add(settings.EditLast, CaptureCommand.EditLast);
        Add(settings.Record, CaptureCommand.Record);
        if (withHindsight)
            Add(settings.SaveHindsight, CaptureCommand.SaveHindsight);

        // Games use Shift and Ctrl for movement, so holding one must not block the capture key.
        if (settings.Capture.Length > 0 && Hotkey.Parse(settings.Capture) is { Modifiers: HotkeyModifiers.None } capture)
        {
            map.TryAdd(capture with { Modifiers = HotkeyModifiers.Shift }, CaptureCommand.Automatic);
            map.TryAdd(capture with { Modifiers = HotkeyModifiers.Control }, CaptureCommand.Automatic);
        }

        return map;

        void Add(string text, CaptureCommand command)
        {
            if (text.Length > 0 && !map.TryAdd(Hotkey.Parse(text), command))
                throw new FormatException(Strings.FormatHotkeyAssignedTwice(text));
        }
    }
}
