namespace Nitpick.Editor.Model;

/// <summary>Typeface of a text object.</summary>
internal sealed record TextFont(string Family, bool IsBold)
{
    /// <summary>Also used for numbers and captions.</summary>
    internal static TextFont Default { get; } = new("Segoe UI", IsBold: true);
}
