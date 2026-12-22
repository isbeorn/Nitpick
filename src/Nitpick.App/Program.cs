namespace Nitpick.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(initiallyOwned: true, @"Local\Nitpick", out bool isFirst);
        if (!isFirst)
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
