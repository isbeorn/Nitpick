namespace Nitpick;

/// <summary>
/// How Nitpick tells its helper about hotkeys. Nitpick's hidden window has one property for each hotkey, whose value is
/// the hotkey's id. The helper looks up a pressed key there and posts <c>WM_HOTKEY</c>, as Windows does.
/// </summary>
internal static class HelperProtocol
{
    internal const string WindowTitle = "Nitpick hotkeys";

    /// <summary>File name of the helper.</summary>
    internal const string FileName = "Nitpick.Helper.exe";

    /// <summary>
    /// Where the helper is installed. Not where the app would be installed for all users, because removing the helper
    /// must not touch the app.
    /// </summary>
    internal static string InstallFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nitpick helper");

    internal const string InstallArgument = "--install";
    internal const string RemoveArgument = "--remove";

    private const uint Shift = 4;

    /// <summary>Keeps the names away from small numbers that other code might use.</summary>
    private const uint FirstProperty = 0x4000;

    /// <summary>The property of a hotkey. Windows accepts numbers below 0xC000 instead of a name.</summary>
    /// <param name="modifiers">Flags as in <c>RegisterHotKey</c>.</param>
    /// <param name="key">Virtual key code.</param>
    internal static nint PropertyOf(uint modifiers, uint key) => (nint)(FirstProperty | (modifiers & 0xF) << 8 | (key & 0xFF));

    /// <summary>
    /// Whether the keys can be a hotkey, unlike those needed for typing or navigation. The helper reports nothing else,
    /// so other programs cannot use it to read what is typed into administrator windows.
    /// </summary>
    /// <inheritdoc cref="PropertyOf"/>
    internal static bool IsShortcut(uint modifiers, uint key)
    {
        const uint pause = 0x13, printScreen = 0x2C, f1 = 0x70, f24 = 0x87, scroll = 0x91, browserBack = 0xA6, launchApp2 = 0xB7;
        return (modifiers & ~Shift) != 0
            || key is pause or printScreen or >= f1 and <= f24 or scroll or >= browserBack and <= launchApp2;
    }
}
