namespace Nitpick.Editor.Model;

/// <summary>The color and size a tool draws with.</summary>
internal sealed record ToolStyle(RgbColor Color, float Size)
{
    internal const float MinimumSize = 1;
    internal const float MaximumSize = 200;
}
