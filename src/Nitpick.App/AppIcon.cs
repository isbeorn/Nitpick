namespace Nitpick.App;

/// <summary>The app icon. WPF windows find it in the executable themselves.</summary>
internal static class AppIcon
{
    /// <summary>Image for notifications, which cannot use the icon in the executable.</summary>
    internal static string NotificationImage { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "nitpick.png");

    internal static Icon LoadTrayIcon() => Icon.ExtractIcon(Environment.ProcessPath!, 0, SystemInformation.SmallIconSize.Width)
        ?? throw new InvalidOperationException("The executable has no icon.");
}
