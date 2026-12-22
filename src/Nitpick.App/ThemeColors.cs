namespace Nitpick.App;

/// <summary>Colors of everything not drawn by WPF. They match <c>Theme.xaml</c> of the editor.</summary>
internal static class ThemeColors
{
    internal static Color Red { get; } = Color.FromArgb(0xFF, 0x3B, 0x30);

    internal static Color Bar { get; } = Color.FromArgb(0x20, 0x21, 0x24);

    internal static Color BarHover { get; } = Color.FromArgb(0x35, 0x36, 0x3A);

    internal static Color Line { get; } = Color.FromArgb(0x3C, 0x40, 0x43);

    internal static Color Text { get; } = Color.FromArgb(0xE8, 0xEA, 0xED);

    internal static Color Disabled { get; } = Color.FromArgb(0x6B, 0x6F, 0x75);
}
