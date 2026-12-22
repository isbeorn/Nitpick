using Nitpick.Imaging;

namespace Nitpick.App;

internal static class PixelRectExtensions
{
    internal static bool Contains(this PixelRect rect, Point point) =>
        point.X >= rect.X && point.X < rect.Right && point.Y >= rect.Y && point.Y < rect.Bottom;
}
