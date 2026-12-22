using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Nitpick.Imaging;

namespace Nitpick.Editor.Model;

/// <summary>An 8-bit sRGB color.</summary>
internal readonly record struct RgbColor(byte R, byte G, byte B)
{
    /// <summary>Whether dark text is easier to read on this color than white text.</summary>
    internal bool IsLight => ColorMath.Luminance(Linear(R), Linear(G), Linear(B)) > 0.4f;

    /// <summary>Decodes one channel to linear light.</summary>
    internal static float Linear(byte channel) => ColorMath.DecodeSrgb(channel / 255f);

    /// <summary>Parses <c>#RRGGBB</c>, with or without the leading <c>#</c>.</summary>
    internal static bool TryParse([NotNullWhen(true)] string? text, out RgbColor color)
    {
        color = default;
        text = text?.Trim().TrimStart('#');
        if (text?.Length != 6 || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value))
            return false;

        color = new RgbColor((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}
