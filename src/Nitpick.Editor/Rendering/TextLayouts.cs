using System.Numerics;
using Nitpick.Editor.Model;
using Vortice.DirectWrite;

namespace Nitpick.Editor.Rendering;

/// <summary>Lays out annotation text. Measuring and drawing share this, so hit areas match what is visible.</summary>
internal static class TextLayouts
{
    /// <summary>Effectively unlimited, because text only wraps at line breaks.</summary>
    private const float MaximumExtent = 100_000;

    /// <summary>A shared factory may be used from any thread.</summary>
    private static readonly IDWriteFactory Factory = DWrite.DWriteCreateFactory<IDWriteFactory>(FactoryType.Shared);

    private static readonly Lazy<IReadOnlyList<string>> Families = new(FindFamilies);

    /// <summary>Installed fonts by name, without symbol fonts.</summary>
    internal static IReadOnlyList<string> FontFamilies => Families.Value;

    /// <summary>The caller disposes the layout.</summary>
    internal static IDWriteTextLayout Create(string text, TextFont font, float size)
    {
        FontWeight weight = font.IsBold ? FontWeight.SemiBold : FontWeight.Normal;
        using IDWriteTextFormat format = Factory.CreateTextFormat(font.Family, weight, FontStyle.Normal, size);
        return Factory.CreateTextLayout(text, format, MaximumExtent, MaximumExtent);
    }

    /// <summary>Returns width and height. Empty text is one line high.</summary>
    internal static Vector2 Measure(string text, TextFont font, float size)
    {
        using IDWriteTextLayout layout = Create(text, font, size);
        TextMetrics metrics = layout.Metrics;
        return new Vector2(metrics.WidthIncludingTrailingWhitespace, metrics.Height);
    }

    /// <summary>Returns the text position closest to a point relative to the text's corner.</summary>
    internal static int HitTest(string text, TextFont font, float size, Vector2 point)
    {
        using IDWriteTextLayout layout = Create(text, font, size);
        HitTestMetrics hit = layout.HitTestPoint(point.X, point.Y, out SharpGen.Runtime.RawBool trailing, out _);
        return Math.Min((int)(hit.TextPosition + (trailing ? hit.Length : 0)), text.Length);
    }

    private static List<string> FindFamilies()
    {
        using IDWriteFontCollection fonts = Factory.GetSystemFontCollection(false);
        var names = new List<string>();
        for (uint i = 0; i < fonts.FontFamilyCount; i++)
        {
            using IDWriteFontFamily family = fonts.GetFontFamily(i);
            using IDWriteFont font = family.GetFirstMatchingFont(FontWeight.Normal, FontStretch.Normal, FontStyle.Normal);
            if (font.IsSymbolFont)
                continue;

            using IDWriteLocalizedStrings localized = family.FamilyNames;
            names.Add(localized.GetString(localized.FindLocaleName("en-us", out uint index) ? index : 0));
        }

        names.Sort(StringComparer.CurrentCultureIgnoreCase);
        return names;
    }
}
