namespace Nitpick.App;

/// <summary>One command of the tray menu.</summary>
/// <param name="glyph">A character of Segoe Fluent Icons.</param>
internal sealed class TrayMenuItem(string text, string glyph, Action? action = null, Color? glyphColor = null)
    : ToolStripMenuItem(text, null, (_, _) => action?.Invoke())
{
    internal string Glyph => glyph;

    internal Color GlyphColor => glyphColor ?? ThemeColors.Text;
}
