namespace Nitpick.App;

internal static class Program
{
    /// <summary>Closes the running Nitpick instead of starting one. Used by <c>Install.ps1</c>.</summary>
    private const string ExitArgument = "--exit";

    [STAThread]
    private static void Main(string[] args)
    {
        bool exit = args.Contains(ExitArgument);
        using var single = new Mutex(initiallyOwned: true, @"Local\Nitpick", out bool isFirst);
        if (!isFirst && exit)
            HotkeyWindow.RequestExit();
        if (!isFirst || exit)
            return;

        ApplicationConfiguration.Initialize();

        // The tray app awaits before any window exists, so the context is not installed automatically yet.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            using var app = new TrayApplication();
            Application.Run(app);
        }
        catch (Exception exception)
        {
            Log.Write($"Nitpick stopped: {exception}");
            throw;
        }
    }
}
