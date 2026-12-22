using System.Runtime.InteropServices;

namespace Nitpick.App;

/// <summary>The app icon. WPF windows find it in the executable themselves.</summary>
internal static class AppIcon
{
    /// <summary>Image for notifications, which cannot use the icon in the executable.</summary>
    internal static string NotificationImage { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "nitpick.png");

    internal static Icon LoadTrayIcon() => Icon.ExtractIcon(Environment.ProcessPath!, 0, SystemInformation.SmallIconSize.Width)
        ?? throw new InvalidOperationException("The executable has no icon.");

    /// <summary>The tray icon with a red dot.</summary>
    internal static Icon CreateRecordingIcon()
    {
        using Icon icon = LoadTrayIcon();
        using Bitmap bitmap = icon.ToBitmap();
        using (Graphics graphics = Graphics.FromImage(bitmap))
        using (var brush = new SolidBrush(RecordingColors.Red))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float size = bitmap.Width * 0.6f;
            graphics.FillEllipse(brush, bitmap.Width - size, bitmap.Height - size, size - 0.5f, size - 0.5f);
        }

        // An icon made from a handle does not own it, but a copy does.
        nint handle = bitmap.GetHicon();
        using Icon temporary = Icon.FromHandle(handle);
        var copy = (Icon)temporary.Clone();
        DestroyIcon(handle);
        return copy;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);
}
