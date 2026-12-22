namespace Nitpick.App;

/// <summary>Colors of the recording indicators. They match the editor theme.</summary>
internal static class RecordingColors
{
    internal static Color Red { get; } = Color.FromArgb(0xFF, 0x3B, 0x30);

    internal static Color Bar { get; } = Color.FromArgb(0x20, 0x21, 0x24);

    internal static Color BarHover { get; } = Color.FromArgb(0x35, 0x36, 0x3A);

    internal static Color Text { get; } = Color.FromArgb(0xE8, 0xEA, 0xED);
}
