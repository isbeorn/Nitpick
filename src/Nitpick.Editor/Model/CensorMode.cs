namespace Nitpick.Editor.Model;

/// <summary>How a censored area is hidden.</summary>
internal enum CensorMode
{
    /// <summary>A solid color. The only mode that cannot be reversed.</summary>
    Solid,
    Pixelate,
    Blur,
}
